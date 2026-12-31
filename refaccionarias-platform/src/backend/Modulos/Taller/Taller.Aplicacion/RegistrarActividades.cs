using System.Data.Common;
using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// Actividades del trabajo, sus tramos, incidencias, terminar el trabajo y cancelar una línea de mano de obra (SPEC-TAL-003 §6.1 puntos 2, 4, 7 y 8; IT-530, OC-15). Cada operación es una
/// transacción en el orden del modelo común E: la orden (<c>FOR UPDATE</c>) siempre primero, sus líneas por número, luego la actividad y sus tramos; al final renglones, bitácora y eventos.
/// Un técnico tiene una sola actividad corriendo (N5): la validación previa y la llave única <c>en_curso_tecnico</c> de la base. La hora es la del servidor (<see cref="IReloj"/>).
/// Sin <c>tal.orden.consultar_todas</c>, el mecánico actúa solo en sus actividades (las de su técnico); en las demás, 404.
/// </summary>
public sealed class RegistrarActividades(
    IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, ConsultarOrdenes consulta, RegistroDeTaller registro, IReloj reloj, EsperaDeRefacciones espera,
    AlcanceDelTecnico alcance, IPermisos permisos, IUsuarios usuarios, IArchivosVinculados archivos, IGeneradorIdentificador identificadores)
{
    public const string MotivoSinConsumo = "Sin consumo al terminar el trabajo";

    private const string ColumnasDeActividad =
        "a.id, a.orden_id, a.orden_linea_id, a.clase, a.descripcion, a.tecnico_id, t.usuario_id, a.estado, a.tiempo_estimado_min, a.inicio, a.fin, a.minutos_reales, a.observaciones, a.archivos, "
        + "a.motivo_cancelacion, a.version";

    private const string DeActividad = "FROM tal_actividad a INNER JOIN tal_tecnico t ON t.id = a.tecnico_id";

    private sealed record FilaActividad(
        Guid Id, Guid OrdenId, Guid? LineaId, string Clase, string Descripcion, Guid TecnicoId, Guid UsuarioId, string Estado, int? Estimado, DateTimeOffset? Inicio, DateTimeOffset? Fin, int Minutos,
        string? Observaciones, string? Archivos, string? MotivoCancelacion, int Version);

    private static FilaActividad LeerActividad(DbDataReader l) => new(
        l.GetGuid(0), l.GetGuid(1), Utiles.GuidONulo(l, 2), l.GetString(3), l.GetString(4), l.GetGuid(5), l.GetGuid(6), l.GetString(7), l.IsDBNull(8) ? null : l.GetInt32(8),
        ComandosSql.FechaONula(l, 9), ComandosSql.FechaONula(l, 10), l.GetInt32(11), Utiles.TextoONulo(l, 12), Utiles.TextoONulo(l, 13), Utiles.TextoONulo(l, 14), l.GetInt32(15));

    private sealed record FilaTramo(Guid Id, Guid ActividadId, Guid TecnicoId, DateTimeOffset Inicio, DateTimeOffset? Fin, string? MotivoPausa, string? Corregido, int Version);

    private const string ColumnasDeTramo = "id, actividad_id, tecnico_id, inicio, fin, motivo_pausa, corregido_motivo, version";

    private static FilaTramo LeerTramo(DbDataReader l) => new(
        l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), ComandosSql.Fecha(l, 3), ComandosSql.FechaONula(l, 4), Utiles.TextoONulo(l, 5), Utiles.TextoONulo(l, 6), l.GetInt32(7));

    private void RequerirTransaccion()
    {
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("La operación se ejecuta dentro de la transacción de la operación.");
        }
    }

    // ---------- Consultas ----------

    /// <summary>Las actividades de la orden con sus tramos, en orden de creación. Nulo si la orden no existe para el usuario (alcance del técnico).</summary>
    public async Task<IReadOnlyList<ActividadDto>?> ListarAsync(Guid ordenId, CancellationToken ct)
    {
        var actor = Actor.De(contexto.SesionRequerida);
        if (await consulta.CargarAsync(ordenId, bloquear: false, ct) is null)
        {
            return null;
        }

        var filas = await sql.ListarAsync(
            $"SELECT {ColumnasDeActividad} {DeActividad} WHERE a.orden_id = @o AND a.empresa_id = @e AND a.sucursal_id = @s ORDER BY a.creado_en, a.id", LeerActividad, ct,
            ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        return await DtosAsync(actor, filas, ct);
    }

    /// <summary>«Mis trabajos»: las actividades sin terminar del técnico del usuario (o las del estado pedido), con folio, unidad, promesa y refacciones pendientes de su orden.</summary>
    public async Task<PaginaDeDatos<MiActividadDto>> MiasAsync(string? estado, ParametrosDePagina pagina, CancellationToken ct)
    {
        var actor = Actor.De(contexto.SesionRequerida);
        var estados = estado is null ? [Actividades.Pendiente, Actividades.EnCurso, Actividades.Pausada] : new[] { estado };
        var enLista = string.Join(", ", estados.Select((_, i) => $"@st{i}"));
        (string, object?)[] k = [("@usr", actor.UsuarioId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), .. estados.Select((v, i) => ($"@st{i}", (object?)v))];
        const string Desde = "FROM tal_actividad a INNER JOIN tal_tecnico t ON t.id = a.tecnico_id INNER JOIN tal_orden o ON o.id = a.orden_id "
            + "WHERE t.usuario_id = @usr AND a.clase <> 'incidencia' AND a.empresa_id = @e AND a.sucursal_id = @s AND o.empresa_id = @e AND o.sucursal_id = @s";
        var total = (int)await sql.ContarAsync($"SELECT COUNT(*) {Desde} AND a.estado IN ({enLista})", ct, k);
        const string Orden = "ORDER BY a.estado = 'en_curso' DESC, o.fecha_prometida IS NULL, o.fecha_prometida, a.creado_en, a.id";
        // IT-1207: primero se elige la página y solo para esas filas se calculan el tramo abierto y las refacciones pendientes. Los índices de tramos y de líneas se fijan: sin estadísticas
        // al día MySQL recorre todos los tramos, o todas las líneas de la empresa, en cada actividad.
        var filas = await sql.ListarAsync(
            "SELECT a.id, a.orden_id, o.folio, o.unidad_identificador, o.unidad_descripcion, a.clase, a.descripcion, a.estado, o.estado, o.fecha_prometida, a.tiempo_estimado_min, a.minutos_reales, "
            + "(SELECT MIN(r.inicio) FROM tal_actividad_tramo r FORCE INDEX (ix_tal_actividad_tramo_actividad_id_inicio) WHERE r.actividad_id = a.id AND r.fin IS NULL), "
            + "(SELECT COUNT(*) FROM tal_orden_linea l FORCE INDEX (ix_tal_orden_linea_orden_id_estado) WHERE l.orden_id = a.orden_id AND l.tipo = 'refaccion' AND l.estado = 'autorizada' "
            + "AND l.cantidad_autorizada - l.cantidad_consumida - l.cantidad_no_requerida > 0 AND l.empresa_id = @e AND l.sucursal_id = @s), a.version "
            + $"FROM (SELECT a.id {Desde} AND a.estado IN ({enLista}) {Orden} LIMIT @tomar OFFSET @saltar) p "
            + "INNER JOIN tal_actividad a ON a.id = p.id INNER JOIN tal_orden o ON o.id = a.orden_id "
            + $"WHERE a.empresa_id = @e AND a.sucursal_id = @s AND o.empresa_id = @e AND o.sucursal_id = @s {Orden}",
            l => new MiActividadDto(
                l.GetGuid(0), l.GetGuid(1), l.GetString(2), new UnidadDeSurtido(l.GetString(3), l.GetString(4)), l.GetString(5), l.GetString(6), Actividades.EstadoApi(l.GetString(7)),
                EstadosDeOrden.ACamelCase(l.GetString(8)), ComandosSql.FechaONula(l, 9), l.IsDBNull(10) ? null : l.GetInt32(10), l.GetInt32(11), ComandosSql.FechaONula(l, 12),
                (int)l.GetInt64(13), l.GetInt32(14)),
            ct, [.. k, ("@tomar", pagina.Tamano), ("@saltar", pagina.Saltar)]);
        return new PaginaDeDatos<MiActividadDto>(filas, pagina.Pagina, pagina.Tamano, total);
    }

    // ---------- Crear ----------

    public async Task<Resultado<ActividadRespuesta>> CrearAsync(Guid ordenId, CrearActividadPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var descripcion = Utiles.Limpio(p.Descripcion);
        var errores = new List<DetalleError>();
        if (p.ActividadId is null || p.ActividadId == Guid.Empty)
        {
            errores.Add(new DetalleError("actividadId", "Es obligatorio: el identificador de la actividad, generado por la terminal."));
        }

        if (p.Clase is null || !Actividades.ClasesQueSeCrean.Contains(p.Clase))
        {
            errores.Add(new DetalleError("clase", "Debe ser diagnostico, trabajo o retrabajo; la incidencia tiene su propia ruta."));
        }

        if (descripcion is null || descripcion.Length > Actividades.DescripcionMaxima)
        {
            errores.Add(new DetalleError("descripcion", $"Es obligatoria, hasta {Actividades.DescripcionMaxima} caracteres."));
        }

        if (p.TecnicoId is null || p.TecnicoId == Guid.Empty)
        {
            errores.Add(new DetalleError("tecnicoId", "Es obligatorio."));
        }

        if (p.TiempoEstimadoMin is < 0)
        {
            errores.Add(new DetalleError("tiempoEstimadoMin", "No puede ser negativo."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<ActividadRespuesta>(ErroresTaller.DatosInvalidos(errores));
        }

        var clase = p.Clase!;
        if (Actividades.ExigeAdministrar(clase) && !await permisos.TieneAsync(PermisosDeTaller.AsignacionAdministrar, ct))
        {
            return Resultado.Fallo<ActividadRespuesta>(new ErrorRegla(ErroresTaller.CodigoPermisoDenegado, "Crear un trabajo o un retrabajo exige además administrar asignaciones."));
        }

        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        if (orden is null)
        {
            return Resultado.Fallo<ActividadRespuesta>(ErroresTaller.NoExiste("La orden"));
        }

        var actividadId = p.ActividadId!.Value;
        if (await CargarAsync(actor, actividadId, bloquear: false, ct) is { } repetida)
        {
            return Resultado.Fallo<ActividadRespuesta>(ErroresTaller.ActividadRepetida(repetida.OrdenId == ordenId ? (await DtosAsync(actor, [repetida], ct))[0] : null));
        }

        if (!Actividades.AdmiteEnOrden(orden.Estado, clase))
        {
            return Resultado.Fallo<ActividadRespuesta>(ErroresTaller.EstadoNoAdmitido(orden.Estado));
        }

        if (p.LineaId is { } lineaId)
        {
            var lineas = await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: true, ct);
            if (lineas.FirstOrDefault(l => l.Id == lineaId) is not { Estado: AutorizacionesDelCliente.Autorizada })
            {
                return Resultado.Fallo<ActividadRespuesta>(ErroresTaller.LineaNoAutorizada());
            }
        }

        // El técnico: de la sucursal, activo y con asignación vigente en la orden. El mecánico acotado solo crea las suyas.
        var tecnicos = await sql.ListarAsync(
            "SELECT usuario_id, activo FROM tal_tecnico WHERE id = @t AND empresa_id = @e AND sucursal_id = @s FOR SHARE", l => (Usuario: l.GetGuid(0), Activo: l.GetBoolean(1)), ct,
            ("@t", p.TecnicoId!.Value), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        var tecnico = tecnicos.Primero();
        if (tecnicos.Count == 0 || (!await alcance.VeTodasAsync(ct) && tecnico.Usuario != actor.UsuarioId))
        {
            return Resultado.Fallo<ActividadRespuesta>(ErroresTaller.NoExiste("El técnico"));
        }

        if (!tecnico.Activo)
        {
            return Resultado.Fallo<ActividadRespuesta>(ErroresTaller.TecnicoNoActivo());
        }

        if (!await AsignadoAsync(actor, ordenId, p.TecnicoId!.Value, ct))
        {
            return Resultado.Fallo<ActividadRespuesta>(ErroresTaller.NoAsignado());
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        await InsertarAsync(actor, ahora, actividadId, ordenId, p.LineaId, clase, descripcion!, p.TecnicoId!.Value, Actividades.Pendiente, p.TiempoEstimadoMin, null, null, ct);
        return Resultado.Correcto(await CerrarAsync(
            actor, orden, actividadId, null, ahora, "actividad_registrada", new { actividadId, clase, lineaId = p.LineaId, tecnicoId = p.TecnicoId }, null, EventosDeTaller.ActividadRegistrada,
            null, ct));
    }

    // ---------- Iniciar, pausar, terminar, cancelar ----------

    public async Task<Resultado<ActividadRespuesta>> IniciarAsync(Guid ordenId, Guid actividadId, CancellationToken ct)
    {
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var (orden, actividad, error) = await AbrirAsync(actor, ordenId, actividadId, Actividades.Iniciar, ct);
        if (error is not null)
        {
            return Resultado.Fallo<ActividadRespuesta>(error);
        }

        if (Actividades.ExigeResponsableConBahia(actividad!.Clase) && await sql.ContarAsync(
            "SELECT COUNT(*) FROM tal_asignacion WHERE orden_id = @o AND papel = 'responsable' AND hasta IS NULL AND bahia_id IS NOT NULL AND empresa_id = @e AND sucursal_id = @s", ct,
            ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)) == 0)
        {
            return Resultado.Fallo<ActividadRespuesta>(ErroresTaller.SinResponsableConBahia());
        }

        // N5: una sola actividad corriendo por técnico. La validación da el 409 con los datos de la otra; la llave única de la base deja pasar un solo inicio aunque dos aparatos lleguen a la vez.
        if (await OtraEnCursoAsync(actor, actividad.TecnicoId, actividadId, ct) is { } otra)
        {
            return Resultado.Fallo<ActividadRespuesta>(ErroresTaller.OtraActividadEnCurso(otra.Id, otra.Folio, otra.Descripcion));
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        try
        {
            _ = await sql.EjecutarAsync(
                $"UPDATE tal_actividad SET estado = 'en_curso', inicio = COALESCE(inicio, @ahora), {Utiles.AsignacionDeCambio} WHERE id = @a AND estado IN ('pendiente', 'pausada') AND empresa_id = @e AND sucursal_id = @s",
                ct, Utiles.Origen(actor, ahora).Con(("@a", actividadId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            // Otro aparato inició otra actividad del mismo técnico en este instante: se repite entera y la segunda vuelta responde 409 con esa actividad.
            throw new OperacionGanadaPorOtraException("El técnico ya inició otra actividad.", ex);
        }

        var tramoId = identificadores.Nuevo();
        _ = await sql.EjecutarAsync(
            $"INSERT INTO tal_actividad_tramo (id, empresa_id, sucursal_id, actividad_id, tecnico_id, inicio, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @a, @t, @ahora, {Utiles.ValoresDeCreacion})", ct,
            Utiles.Origen(actor, ahora).Con(("@id", tramoId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@a", actividadId), ("@t", actividad.TecnicoId)));

        var cambio = Actividades.PasaAEnProceso(orden!.Estado, actividad.Clase) ? EstadosDeOrden.EnProceso : null;
        return await TerminarAccionAsync(actor, orden, actividad, tramoId, ahora, "actividad_iniciada", new { actividadId, tramoId, reanuda = actividad.Estado == Actividades.Pausada }, null, cambio, ct);
    }

    public async Task<Resultado<ActividadRespuesta>> PausarAsync(Guid ordenId, Guid actividadId, MotivoDeActividadPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var motivo = Utiles.Limpio(p.Motivo);
        if (motivo is null || motivo.Length > Actividades.MotivoMaximo)
        {
            return Resultado.Fallo<ActividadRespuesta>(ErroresTaller.DatoInvalido("motivo", $"Es obligatorio, hasta {Actividades.MotivoMaximo} caracteres."));
        }

        var (orden, actividad, error) = await AbrirAsync(actor, ordenId, actividadId, Actividades.Pausar, ct);
        if (error is not null)
        {
            return Resultado.Fallo<ActividadRespuesta>(error);
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        var tramoId = await CerrarTramoAsync(actor, actividadId, ahora, motivo, ct);
        await GuardarEstadoAsync(actor, actividadId, Actividades.Pausada, ahora, fin: false, observaciones: null, archivosJson: null, motivoCancelacion: null, ct);
        return await TerminarAccionAsync(actor, orden!, actividad!, tramoId, ahora, "actividad_pausada", new { actividadId, tramoId }, motivo, null, ct);
    }

    public async Task<Resultado<ActividadRespuesta>> TerminarAsync(Guid ordenId, Guid actividadId, TerminarActividadPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var observaciones = Utiles.Limpio(p.Observaciones);
        if (observaciones is { Length: > Actividades.ObservacionesMaximas })
        {
            return Resultado.Fallo<ActividadRespuesta>(ErroresTaller.DatoInvalido("observaciones", $"Admite hasta {Actividades.ObservacionesMaximas} caracteres."));
        }

        var (orden, actividad, error) = await AbrirAsync(actor, ordenId, actividadId, Actividades.Terminar, ct);
        if (error is not null)
        {
            return Resultado.Fallo<ActividadRespuesta>(error);
        }

        // La línea de mano de obra: lineaRealizada es obligatorio para decidir si queda hecha (no hay mano de obra realizada a medias).
        FilaLinea? linea = null;
        if (actividad!.LineaId is { } lineaId)
        {
            linea = (await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: true, ct)).FirstOrDefault(l => l.Id == lineaId);
            if (linea is { Tipo: LineasDeOrden.ManoObra, Estado: AutorizacionesDelCliente.Autorizada } && p.LineaRealizada is null)
            {
                return Resultado.Fallo<ActividadRespuesta>(ErroresTaller.DatoInvalido("lineaRealizada", "Es obligatorio: ¿quedó hecho el trabajo de la línea?"));
            }
        }

        var archivoIds = (p.ArchivoIds ?? []).Distinct().ToList();
        if (await ArchivosInvalidosAsync(ordenId, archivoIds, ct))
        {
            return Resultado.Fallo<ActividadRespuesta>(ErroresTaller.ArchivoInvalido("archivoIds"));
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        var tramoId = actividad.Estado == Actividades.EnCurso ? await CerrarTramoAsync(actor, actividadId, ahora, null, ct) : (Guid?)null;
        await GuardarEstadoAsync(
            actor, actividadId, Actividades.Terminada, ahora, fin: true, observaciones, archivoIds.Count == 0 ? null : JsonSerializer.Serialize(archivoIds), motivoCancelacion: null, ct);

        // Línea de mano de obra realizada: si no quedan otras actividades abiertas de esa línea, pasa a realizada con lo consumido igual a lo autorizado (§6.1 punto 8).
        var lineaRealizada = false;
        if (linea is { Tipo: LineasDeOrden.ManoObra, Estado: AutorizacionesDelCliente.Autorizada } && p.LineaRealizada == true
            && await sql.ContarAsync(
                "SELECT COUNT(*) FROM tal_actividad WHERE orden_linea_id = @l AND id <> @a AND estado IN ('pendiente', 'en_curso', 'pausada') AND empresa_id = @e AND sucursal_id = @s", ct,
                ("@l", linea.Id), ("@a", actividadId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)) == 0)
        {
            lineaRealizada = await sql.EjecutarAsync(
                $"UPDATE tal_orden_linea SET estado = 'realizada', cantidad_consumida = cantidad_autorizada, {Utiles.AsignacionDeCambio} WHERE id = @l AND estado = 'autorizada' AND empresa_id = @e AND sucursal_id = @s",
                ct, Utiles.Origen(actor, ahora).Con(("@l", linea.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId))) == 1;
        }

        return await TerminarAccionAsync(
            actor, orden!, actividad, tramoId, ahora, "actividad_terminada", new { actividadId, tramoId, lineaId = actividad.LineaId, lineaRealizada, archivos = archivoIds.Count }, null, null, ct);
    }

    public async Task<Resultado<ActividadRespuesta>> CancelarAsync(Guid ordenId, Guid actividadId, MotivoDeActividadPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var motivo = Utiles.Limpio(p.Motivo);
        if (motivo is null || motivo.Length > Actividades.MotivoMaximo)
        {
            return Resultado.Fallo<ActividadRespuesta>(ErroresTaller.DatoInvalido("motivo", $"Es obligatorio, hasta {Actividades.MotivoMaximo} caracteres."));
        }

        var (orden, actividad, error) = await AbrirAsync(actor, ordenId, actividadId, Actividades.Cancelar, ct);
        if (error is not null)
        {
            return Resultado.Fallo<ActividadRespuesta>(error);
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        var tramoId = actividad!.Estado == Actividades.EnCurso ? await CerrarTramoAsync(actor, actividadId, ahora, null, ct) : (Guid?)null;
        await GuardarEstadoAsync(actor, actividadId, Actividades.Cancelada, ahora, fin: true, observaciones: null, archivosJson: null, motivoCancelacion: motivo, ct);
        return await TerminarAccionAsync(actor, orden!, actividad, tramoId, ahora, "actividad_cancelada", new { actividadId, tramoId }, motivo, null, ct);
    }

    // ---------- Corregir un tramo ----------

    public async Task<Resultado<ActividadRespuesta>> CorregirTramoAsync(Guid ordenId, Guid actividadId, Guid tramoId, CorregirTramoPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var motivo = Utiles.Limpio(p.Motivo);
        var ahora = Utiles.Truncar(reloj.Ahora);
        var errores = new List<DetalleError>();
        if (p.Inicio is null)
        {
            errores.Add(new DetalleError("inicio", "Es obligatorio."));
        }

        if (p.Fin is null)
        {
            errores.Add(new DetalleError("fin", "Es obligatorio: un tramo se corrige cerrado."));
        }

        if (p.Inicio is { } i0 && p.Fin is { } f0 && (Utiles.Truncar(f0) < Utiles.Truncar(i0) || Utiles.Truncar(f0) > ahora))
        {
            errores.Add(new DetalleError("fin", "Debe ser posterior al inicio y no estar en el futuro."));
        }

        if (motivo is null || motivo.Length > Actividades.MotivoMaximo)
        {
            errores.Add(new DetalleError("motivo", $"Es obligatorio, hasta {Actividades.MotivoMaximo} caracteres."));
        }

        if (p.Version is null)
        {
            errores.Add(new DetalleError("version", "Es obligatoria: la del tramo que se consultó."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<ActividadRespuesta>(ErroresTaller.DatosInvalidos(errores));
        }

        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        var actividad = orden is null ? null : await CargarAsync(actor, actividadId, bloquear: true, ct);
        if (orden is null || actividad is null || actividad.OrdenId != ordenId)
        {
            return Resultado.Fallo<ActividadRespuesta>(ErroresTaller.NoExiste(orden is null ? "La orden" : "La actividad"));
        }

        if (EstadosDeOrden.EsFinal(orden.Estado))
        {
            return Resultado.Fallo<ActividadRespuesta>(ErroresTaller.EstadoNoAdmitido(orden.Estado));
        }

        var tramo = await sql.PrimeroAsync(
            $"SELECT {ColumnasDeTramo} FROM tal_actividad_tramo WHERE id = @t AND actividad_id = @a AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", LeerTramo, ct,
            ("@t", tramoId), ("@a", actividadId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        if (tramo is null)
        {
            return Resultado.Fallo<ActividadRespuesta>(ErroresTaller.NoExiste("El tramo"));
        }

        if (tramo.Version != p.Version)
        {
            return Resultado.Fallo<ActividadRespuesta>(ErroresTaller.VersionObsoleta("El tramo"));
        }

        var inicio = Utiles.Truncar(p.Inicio!.Value);
        var fin = Utiles.Truncar(p.Fin!.Value);
        if (await sql.ContarAsync(
            "SELECT COUNT(*) FROM tal_actividad_tramo WHERE tecnico_id = @t AND id <> @id AND inicio < @fin AND COALESCE(fin, @ahora) > @ini AND empresa_id = @e AND sucursal_id = @s", ct,
            ("@t", tramo.TecnicoId), ("@id", tramoId), ("@fin", fin), ("@ini", inicio), ("@ahora", ahora), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)) > 0)
        {
            return Resultado.Fallo<ActividadRespuesta>(ErroresTaller.Traslape());
        }

        _ = await sql.EjecutarAsync(
            $"UPDATE tal_actividad_tramo SET inicio = @ini, fin = @fin, corregido_motivo = @m, {Utiles.AsignacionDeCambio} WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(("@ini", inicio), ("@fin", fin), ("@m", motivo), ("@id", tramoId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));

        // Un tramo olvidado abierto queda cerrado: la actividad que corría pasa a pausada. Los minutos y el inicio (y el fin de una terminada) se recalculan con los tramos.
        var estado = tramo.Fin is null && actividad.Estado == Actividades.EnCurso ? Actividades.Pausada : actividad.Estado;
        var minutos = await MinutosAsync(actor, actividadId, ct);
        _ = await sql.EjecutarAsync(
            "UPDATE tal_actividad SET estado = @st, minutos_reales = @min, inicio = (SELECT MIN(r.inicio) FROM tal_actividad_tramo r WHERE r.actividad_id = @a), "
            + "fin = IF(@st IN ('terminada', 'cancelada'), (SELECT MAX(r.fin) FROM tal_actividad_tramo r WHERE r.actividad_id = @a), fin), "
            + $"{Utiles.AsignacionDeCambio} WHERE id = @a AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(("@st", estado), ("@min", minutos), ("@a", actividadId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        await registro.BitacoraAsync(
            "tal_actividad_tramo", tramoId, "corregir",
            new Dictionary<string, object?> { ["inicio"] = tramo.Inicio, ["fin"] = tramo.Fin, ["minutosReales"] = actividad.Minutos, ["estado"] = Actividades.EstadoApi(actividad.Estado) },
            new Dictionary<string, object?> { ["inicio"] = inicio, ["fin"] = fin, ["minutosReales"] = minutos, ["estado"] = Actividades.EstadoApi(estado), ["motivo"] = motivo }, ct);
        return await TerminarAccionAsync(
            actor, orden, actividad, tramoId, ahora, "tramo_corregido", new { actividadId, tramoId, inicioAnterior = tramo.Inicio, finAnterior = tramo.Fin, inicio, fin }, motivo, null, ct);
    }

    // ---------- Incidencias ----------

    public async Task<Resultado<ActividadRespuesta>> IncidenciaAsync(Guid ordenId, IncidenciaPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var descripcion = Utiles.Limpio(p.Descripcion);
        var errores = new List<DetalleError>();
        if (p.ActividadId is null || p.ActividadId == Guid.Empty)
        {
            errores.Add(new DetalleError("actividadId", "Es obligatorio: el identificador de la incidencia, generado por la terminal."));
        }

        if (descripcion is null || descripcion.Length > Actividades.DescripcionMaxima)
        {
            errores.Add(new DetalleError("descripcion", $"Es obligatoria, hasta {Actividades.DescripcionMaxima} caracteres."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<ActividadRespuesta>(ErroresTaller.DatosInvalidos(errores));
        }

        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        if (orden is null)
        {
            return Resultado.Fallo<ActividadRespuesta>(ErroresTaller.NoExiste("La orden"));
        }

        var actividadId = p.ActividadId!.Value;
        if (await CargarAsync(actor, actividadId, bloquear: false, ct) is { } repetida)
        {
            return Resultado.Fallo<ActividadRespuesta>(ErroresTaller.ActividadRepetida(repetida.OrdenId == ordenId ? (await DtosAsync(actor, [repetida], ct))[0] : null));
        }

        if (!Actividades.AdmiteEnOrden(orden.Estado, Actividades.Diagnostico))
        {
            return Resultado.Fallo<ActividadRespuesta>(ErroresTaller.EstadoNoAdmitido(orden.Estado));
        }

        // El técnico de la incidencia: el del usuario si está asignado a la orden; si no (el jefe la reporta), el responsable vigente, o el de diagnóstico.
        var tecnicoId = (await sql.ListarAsync(
            "SELECT a.tecnico_id FROM tal_asignacion a JOIN tal_tecnico t ON t.id = a.tecnico_id WHERE a.orden_id = @o AND a.hasta IS NULL AND a.empresa_id = @e AND a.sucursal_id = @s "
            + "ORDER BY t.usuario_id = @usr DESC, a.papel = 'responsable' DESC, a.papel = 'diagnostico' DESC, a.desde LIMIT 1", l => (Guid?)l.GetGuid(0), ct,
            ("@o", ordenId), ("@usr", actor.UsuarioId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId))).Primero();
        if (tecnicoId is null)
        {
            return Resultado.Fallo<ActividadRespuesta>(ErroresTaller.SinResponsableConBahia());
        }

        var archivoIds = (p.ArchivoIds ?? []).Distinct().ToList();
        if (await ArchivosInvalidosAsync(ordenId, archivoIds, ct))
        {
            return Resultado.Fallo<ActividadRespuesta>(ErroresTaller.ArchivoInvalido("archivoIds"));
        }

        // Nace terminada y con cero minutos; no cuenta para las condiciones de cierre.
        var ahora = Utiles.Truncar(reloj.Ahora);
        await InsertarAsync(
            actor, ahora, actividadId, ordenId, null, Actividades.Incidencia, descripcion!, tecnicoId.Value, Actividades.Terminada, null, ahora,
            archivoIds.Count == 0 ? null : JsonSerializer.Serialize(archivoIds), ct);
        return Resultado.Correcto(await CerrarAsync(
            actor, orden, actividadId, null, ahora, "incidencia_registrada", new { actividadId, tecnicoId, archivos = archivoIds.Count }, null, EventosDeTaller.ActividadRegistrada, null, ct));
    }

    // ---------- Terminar el trabajo ----------

    public async Task<Resultado<TerminarTrabajoRespuesta>> TerminarTrabajoAsync(Guid ordenId, TerminarTrabajoPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        if (p.Version is null)
        {
            return Resultado.Fallo<TerminarTrabajoRespuesta>(ErroresTaller.DatoInvalido("version", "Es obligatoria: la de la orden que se consultó."));
        }

        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        if (orden is null)
        {
            return Resultado.Fallo<TerminarTrabajoRespuesta>(ErroresTaller.NoExiste("La orden"));
        }

        if (p.Version != orden.Version)
        {
            return Resultado.Fallo<TerminarTrabajoRespuesta>(ErroresTaller.VersionObsoleta("La orden"));
        }

        // El responsable o el jefe (quien ve todas las órdenes).
        if (!await alcance.PuedeTerminarTrabajoAsync(ordenId, ct))
        {
            return Resultado.Fallo<TerminarTrabajoRespuesta>(new ErrorRegla(ErroresTaller.CodigoPermisoDenegado, "Termina el trabajo el técnico responsable de la orden o el jefe de taller."));
        }

        if (!Refacciones.AdmiteSurtir(orden.Estado))
        {
            return Resultado.Fallo<TerminarTrabajoRespuesta>(ErroresTaller.EstadoNoAdmitido(orden.Estado));
        }

        var lineas = await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: true, ct);
        var actividades = await sql.ListarAsync(
            "SELECT id, estado FROM tal_actividad WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s ORDER BY creado_en, id", l => (Id: l.GetGuid(0), Estado: l.GetString(1)), ct,
            ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        var faltas = Actividades.FaltasParaTerminar(
            actividades, lineas.Select(l => (l.Id, l.Tipo, l.Estado, SurtidoDeOrden.Pendiente(l.Autorizada, l.Consumida, l.NoRequerida))), orden.ComplementarioPendiente);
        if (faltas.Count > 0)
        {
            return Resultado.Fallo<TerminarTrabajoRespuesta>(ErroresTaller.Incompleto(faltas));
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        var dominio = await EscrituraDePresupuesto.DominioAsync(registro, actor, orden, ct);
        var cambio = dominio.CambiarEstado(EstadosDeOrden.EnControlCalidad, "terminar_trabajo", Contexto(actor, ahora, new { lineas = lineas.Count }, null));
        if (!cambio.EsCorrecto)
        {
            return Resultado.Fallo<TerminarTrabajoRespuesta>(cambio.Error!);
        }

        // Refacciones con consumo y conceptos: realizada; refacciones sin consumo: cancelada con su motivo. La condición repite la regla: nada pendiente.
        var resultado = new List<LineaTerminadaDto>();
        foreach (var l in lineas.Where(l => l.Estado == AutorizacionesDelCliente.Autorizada && l.Tipo is LineasDeOrden.Refaccion or LineasDeOrden.Concepto))
        {
            var cancela = l.Tipo == LineasDeOrden.Refaccion && l.Consumida == 0m;
            var sentencia = l.Tipo == LineasDeOrden.Concepto
                ? $"UPDATE tal_orden_linea SET estado = 'realizada', cantidad_consumida = cantidad_autorizada, {Utiles.AsignacionDeCambio} WHERE id = @l AND estado = 'autorizada' AND empresa_id = @e AND sucursal_id = @s"
                : $"UPDATE tal_orden_linea SET estado = @st, motivo_cancelacion = IF(@st = 'cancelada', COALESCE(no_requerida_motivo, @mc), motivo_cancelacion), {Utiles.AsignacionDeCambio} "
                    + "WHERE id = @l AND estado = 'autorizada' AND cantidad_consumida + cantidad_no_requerida = cantidad_autorizada AND empresa_id = @e AND sucursal_id = @s";
            var estado = cancela ? LineasDeOrden.Cancelada : Refacciones.Realizada;
            if (await sql.EjecutarAsync(sentencia, ct, Utiles.Origen(actor, ahora).Con(("@st", estado), ("@mc", MotivoSinConsumo), ("@l", l.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId))) != 1)
            {
                return Resultado.Fallo<TerminarTrabajoRespuesta>(ErroresTaller.Incompleto([new FaltaParaTerminar("refaccion-pendiente", [l.Id], null)]));
            }

            resultado.Add(new LineaTerminadaDto(l.Id, estado));
        }

        await EscrituraDePresupuesto.CerrarAsync(sql, registro, actor, orden, dominio, ahora, ct);
        await registro.EventoAsync(actor, EventosDeTaller.OrdenActualizada, AbrirOrden.CuerpoDeEvento((await consulta.ObtenerAsync(ordenId, ct, conAlcance: false))!), ct);
        return Resultado.Correcto(new TerminarTrabajoRespuesta(resultado, EstadosDeOrden.ACamelCase(dominio.Estado!), orden.Version + 1));
    }

    // ---------- Cancelar una línea de mano de obra ----------

    public async Task<Resultado<CancelarLineaRespuesta>> CancelarLineaAsync(Guid ordenId, Guid lineaId, CancelarLineaPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var motivo = Utiles.Limpio(p.Motivo);
        var errores = new List<DetalleError>();
        if (motivo is null || motivo.Length > Refacciones.MotivoMaximo)
        {
            errores.Add(new DetalleError("motivo", $"Es obligatorio, hasta {Refacciones.MotivoMaximo} caracteres."));
        }

        if (p.Version is null)
        {
            errores.Add(new DetalleError("version", "Es obligatoria: la de la orden que se consultó."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<CancelarLineaRespuesta>(ErroresTaller.DatosInvalidos(errores));
        }

        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        if (orden is null)
        {
            return Resultado.Fallo<CancelarLineaRespuesta>(ErroresTaller.NoExiste("La orden"));
        }

        if (p.Version != orden.Version)
        {
            return Resultado.Fallo<CancelarLineaRespuesta>(ErroresTaller.VersionObsoleta("La orden"));
        }

        if (!Refacciones.AdmiteSurtir(orden.Estado))
        {
            return Resultado.Fallo<CancelarLineaRespuesta>(ErroresTaller.EstadoNoAdmitido(orden.Estado));
        }

        var lineas = await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: true, ct);
        if (lineas.FirstOrDefault(l => l.Id == lineaId) is not { } linea)
        {
            return Resultado.Fallo<CancelarLineaRespuesta>(ErroresTaller.NoExiste("La línea"));
        }

        if (linea is not { Tipo: LineasDeOrden.ManoObra, Estado: AutorizacionesDelCliente.Autorizada })
        {
            return Resultado.Fallo<CancelarLineaRespuesta>(ErroresTaller.NoEsManoDeObraAutorizada());
        }

        var actividades = await sql.ListarAsync(
            "SELECT id, estado FROM tal_actividad WHERE orden_linea_id = @l AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", l => (Id: l.GetGuid(0), Estado: l.GetString(1)), ct,
            ("@l", lineaId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        if (actividades.Any(a => a.Estado == Actividades.Terminada))
        {
            return Resultado.Fallo<CancelarLineaRespuesta>(ErroresTaller.ConTrabajoHecho());
        }

        if (actividades.Where(a => Actividades.EstaAbierta(a.Estado)).Select(a => a.Id).ToList() is { Count: > 0 } abiertas)
        {
            return Resultado.Fallo<CancelarLineaRespuesta>(ErroresTaller.ConActividadAbierta(abiertas));
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        _ = await sql.EjecutarAsync(
            $"UPDATE tal_orden_linea SET estado = 'cancelada', motivo_cancelacion = @m, {Utiles.AsignacionDeCambio} WHERE id = @l AND estado = 'autorizada' AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(("@m", motivo), ("@l", lineaId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        var dominio = await EscrituraDePresupuesto.DominioAsync(registro, actor, orden, ct);
        dominio.Registrar("linea_cancelada", Contexto(actor, ahora, new { lineaId }, motivo));
        _ = await espera.RevisarAsync(actor, ordenId, dominio, ahora, ct);
        await EscrituraDePresupuesto.CerrarAsync(sql, registro, actor, orden, dominio, ahora, ct);
        await registro.BitacoraAsync(
            "tal_orden_linea", lineaId, "cancelar", new Dictionary<string, object?> { ["estado"] = linea.Estado }, new Dictionary<string, object?> { ["estado"] = LineasDeOrden.Cancelada, ["motivo"] = motivo }, ct);
        await registro.EventoAsync(actor, EventosDeTaller.OrdenActualizada, AbrirOrden.CuerpoDeEvento((await consulta.ObtenerAsync(ordenId, ct, conAlcance: false))!), ct);
        return Resultado.Correcto(new CancelarLineaRespuesta(lineaId, LineasDeOrden.Cancelada, motivo, EstadosDeOrden.ACamelCase(dominio.Estado!), orden.Version + 1));
    }

    // ---------- Comunes ----------

    private static ContextoDeCambio Contexto(Actor actor, DateTimeOffset ahora, object detalle, string? nota) =>
        new(actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime, nota, JsonSerializer.Serialize(detalle));

    private Task<FilaActividad?> CargarAsync(Actor actor, Guid id, bool bloquear, CancellationToken ct) => sql.PrimeroAsync(
        $"SELECT {ColumnasDeActividad} {DeActividad} WHERE a.id = @a AND a.empresa_id = @e AND a.sucursal_id = @s{(bloquear ? " FOR UPDATE OF a" : string.Empty)}", LeerActividad, ct,
        ("@a", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));

    /// <summary>
    /// Lo común de las cuatro acciones: la orden bloqueada (con el alcance), la actividad bloqueada y suya (el mecánico acotado, solo las de su técnico), el estado de la orden y la transición.
    /// </summary>
    private async Task<(FilaDeOrden? Orden, FilaActividad? Actividad, ErrorRegla? Error)> AbrirAsync(Actor actor, Guid ordenId, Guid actividadId, string accion, CancellationToken ct)
    {
        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        if (orden is null)
        {
            return (null, null, ErroresTaller.NoExiste("La orden"));
        }

        var actividad = await CargarAsync(actor, actividadId, bloquear: true, ct);
        if (actividad is null || actividad.OrdenId != ordenId || actividad.Clase == Actividades.Incidencia
            || (!await alcance.VeTodasAsync(ct) && actividad.UsuarioId != actor.UsuarioId))
        {
            return (null, null, ErroresTaller.NoExiste("La actividad"));
        }

        if (!Actividades.AdmiteEnOrden(orden.Estado, actividad.Clase))
        {
            return (null, null, ErroresTaller.EstadoNoAdmitido(orden.Estado));
        }

        return Actividades.AdmiteAccion(actividad.Estado, accion) ? (orden, actividad, null) : (null, null, ErroresTaller.TransicionDeActividad(actividad.Estado, accion));
    }

    private async Task<(Guid Id, string Folio, string Descripcion)?> OtraEnCursoAsync(Actor actor, Guid tecnicoId, Guid actividadId, CancellationToken ct) =>
        (await sql.ListarAsync(
            "SELECT a.id, o.folio, a.descripcion FROM tal_actividad a JOIN tal_orden o ON o.id = a.orden_id WHERE a.tecnico_id = @t AND a.estado = 'en_curso' AND a.id <> @a "
            + "AND a.empresa_id = @e AND a.sucursal_id = @s LIMIT 1", l => ((Guid Id, string Folio, string Descripcion)?)(l.GetGuid(0), l.GetString(1), l.GetString(2)), ct,
            ("@t", tecnicoId), ("@a", actividadId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId))).Primero();

    private async Task<bool> AsignadoAsync(Actor actor, Guid ordenId, Guid tecnicoId, CancellationToken ct) =>
        await sql.ContarAsync(
            "SELECT COUNT(*) FROM tal_asignacion WHERE orden_id = @o AND tecnico_id = @t AND hasta IS NULL AND empresa_id = @e AND sucursal_id = @s", ct,
            ("@o", ordenId), ("@t", tecnicoId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)) > 0;

    /// <summary>Un archivo que no es de la entidad <c>tal_orden_proceso</c> de esta orden es 422 <c>tal.archivo.no_valido</c>.</summary>
    private async Task<bool> ArchivosInvalidosAsync(Guid ordenId, List<Guid> archivoIds, CancellationToken ct) =>
        archivoIds.Count > 0 && (await archivos.ObtenerAsync(ArchivosDeProceso.NombreDeEntidad, ordenId, archivoIds, ct)).Count != archivoIds.Count;

    private async Task InsertarAsync(
        Actor actor, DateTimeOffset ahora, Guid id, Guid ordenId, Guid? lineaId, string clase, string descripcion, Guid tecnicoId, string estado, int? estimado, DateTimeOffset? inicioYFin,
        string? archivosJson, CancellationToken ct)
    {
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO tal_actividad (id, empresa_id, sucursal_id, orden_id, orden_linea_id, clase, descripcion, tecnico_id, estado, tiempo_estimado_min, inicio, fin, archivos, "
                + $"{Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @o, @l, @c, @d, @t, @st, @est, @if, @if, @arch, {Utiles.ValoresDeCreacion})", ct,
                Utiles.Origen(actor, ahora).Con(
                    ("@id", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@o", ordenId), ("@l", lineaId), ("@c", clase), ("@d", descripcion), ("@t", tecnicoId), ("@st", estado),
                    ("@est", estimado), ("@if", inicioYFin), ("@arch", archivosJson)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            throw new OperacionGanadaPorOtraException("Otra petición registró esta actividad.", ex);
        }
    }

    /// <summary>Cierra el tramo abierto de la actividad con la hora del servidor y devuelve su identificador.</summary>
    private async Task<Guid?> CerrarTramoAsync(Actor actor, Guid actividadId, DateTimeOffset ahora, string? motivoPausa, CancellationToken ct)
    {
        var abierto = (await sql.ListarAsync(
            "SELECT id FROM tal_actividad_tramo WHERE actividad_id = @a AND fin IS NULL AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", l => (Guid?)l.GetGuid(0), ct,
            ("@a", actividadId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId))).Primero();
        if (abierto is { } id)
        {
            _ = await sql.EjecutarAsync(
                $"UPDATE tal_actividad_tramo SET fin = GREATEST(inicio, @ahora), motivo_pausa = @m, {Utiles.AsignacionDeCambio} WHERE id = @t AND empresa_id = @e AND sucursal_id = @s", ct,
                Utiles.Origen(actor, ahora).Con(("@m", motivoPausa), ("@t", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        }

        return abierto;
    }

    private async Task<int> MinutosAsync(Actor actor, Guid actividadId, CancellationToken ct) =>
        Actividades.MinutosReales(await sql.ListarAsync(
            "SELECT inicio, fin FROM tal_actividad_tramo WHERE actividad_id = @a AND fin IS NOT NULL AND empresa_id = @e AND sucursal_id = @s",
            l => (ComandosSql.Fecha(l, 0).UtcDateTime, ComandosSql.Fecha(l, 1).UtcDateTime), ct, ("@a", actividadId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));

    private async Task GuardarEstadoAsync(
        Actor actor, Guid actividadId, string estado, DateTimeOffset ahora, bool fin, string? observaciones, string? archivosJson, string? motivoCancelacion, CancellationToken ct)
    {
        var minutos = await MinutosAsync(actor, actividadId, ct);
        _ = await sql.EjecutarAsync(
            $"UPDATE tal_actividad SET estado = @st, minutos_reales = @min, fin = IF(@fin, @ahora, fin), observaciones = COALESCE(@obs, observaciones), archivos = COALESCE(@arch, archivos), "
            + $"motivo_cancelacion = COALESCE(@mc, motivo_cancelacion), {Utiles.AsignacionDeCambio} WHERE id = @a AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(
                ("@st", estado), ("@min", minutos), ("@fin", fin), ("@obs", observaciones), ("@arch", archivosJson), ("@mc", motivoCancelacion), ("@a", actividadId), ("@e", actor.EmpresaId),
                ("@s", actor.SucursalId)));
    }

    /// <summary>Cierre de las acciones: renglón (y cambio de estado de la orden si toca), versión de la orden, <c>tal.actividad.actualizada</c> y, si cambió el estado, <c>tal.orden.actualizada</c>.</summary>
    private async Task<Resultado<ActividadRespuesta>> TerminarAccionAsync(
        Actor actor, FilaDeOrden orden, FilaActividad actividad, Guid? tramoId, DateTimeOffset ahora, string accion, object detalle, string? nota, string? estadoNuevo, CancellationToken ct) =>
        Resultado.Correcto(await CerrarAsync(actor, orden, actividad.Id, tramoId, ahora, accion, detalle, nota, EventosDeTaller.ActividadActualizada, estadoNuevo, ct));

    private async Task<ActividadRespuesta> CerrarAsync(
        Actor actor, FilaDeOrden orden, Guid actividadId, Guid? tramoId, DateTimeOffset ahora, string accion, object detalle, string? nota, string evento, string? estadoNuevo, CancellationToken ct)
    {
        var dominio = await EscrituraDePresupuesto.DominioAsync(registro, actor, orden, ct);
        dominio.Registrar(accion, Contexto(actor, ahora, detalle, nota));
        if (estadoNuevo is not null)
        {
            var cambio = dominio.CambiarEstado(estadoNuevo, "iniciar_trabajo", Contexto(actor, ahora, new { actividadId }, null));
            if (!cambio.EsCorrecto)
            {
                throw new InvalidOperationException(cambio.Error!.Mensaje);
            }
        }

        await EscrituraDePresupuesto.CerrarAsync(sql, registro, actor, orden, dominio, ahora, ct);
        var dto = (await DtosAsync(actor, [(await CargarAsync(actor, actividadId, bloquear: false, ct))!], ct))[0];
        var tramo = tramoId is { } t ? dto.Tramos.FirstOrDefault(x => x.Id == t) : null;
        await registro.EventoAsync(actor, evento, new { actividad = dto, tramo, folio = orden.Folio }, ct);
        if (dominio.Estado != orden.Estado)
        {
            await registro.EventoAsync(actor, EventosDeTaller.OrdenActualizada, AbrirOrden.CuerpoDeEvento((await consulta.ObtenerAsync(orden.Id, ct, conAlcance: false))!), ct);
        }

        return new ActividadRespuesta(dto, EstadosDeOrden.ACamelCase(dominio.Estado!), orden.Version + 1);
    }

    private async Task<IReadOnlyList<ActividadDto>> DtosAsync(Actor actor, IReadOnlyList<FilaActividad> filas, CancellationToken ct)
    {
        if (filas.Count == 0)
        {
            return [];
        }

        var ids = filas.Select(f => f.Id).ToList();
        var enLista = string.Join(", ", ids.Select((_, i) => $"@a{i}"));
        var tramos = (await sql.ListarAsync(
            $"SELECT {ColumnasDeTramo} FROM tal_actividad_tramo WHERE actividad_id IN ({enLista}) AND empresa_id = @e AND sucursal_id = @s ORDER BY inicio, id", LeerTramo, ct,
            [("@e", actor.EmpresaId), ("@s", actor.SucursalId), .. ids.Select((id, i) => ($"@a{i}", (object?)id))])).ToLookup(t => t.ActividadId);
        var nombres = await usuarios.ObtenerAsync(filas.Select(f => f.UsuarioId).Distinct(), ct);
        return [.. filas.Select(f =>
        {
            var propios = tramos[f.Id].ToList();
            return new ActividadDto(
                f.Id, f.OrdenId, f.LineaId, f.Clase, f.Descripcion, new ReferenciaDeTercero(f.TecnicoId, nombres.TryGetValue(f.UsuarioId, out var u) ? u.Nombre : string.Empty),
                Actividades.EstadoApi(f.Estado), f.Estimado, f.Inicio, f.Fin, f.Minutos, propios.FirstOrDefault(t => t.Fin is null)?.Inicio, f.Observaciones,
                f.Archivos is { } json ? JsonSerializer.Deserialize<List<Guid>>(json) ?? [] : [], f.MotivoCancelacion,
                [.. propios.Select(t => new TramoDto(t.Id, t.Inicio, t.Fin, t.MotivoPausa, t.Corregido, t.Version))], f.Version);
        })];
    }
}

/// <summary>El primer elemento de una lista leída, o el valor por omisión (CA1826).</summary>
internal static class ListasLeidas
{
    public static T? Primero<T>(this IReadOnlyList<T> lista) => lista.Count == 0 ? default : lista[0];
}
