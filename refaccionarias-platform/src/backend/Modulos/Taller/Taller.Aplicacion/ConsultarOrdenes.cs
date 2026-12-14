using System.Text.Json;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;

namespace Plataforma.Taller.Aplicacion;

/// <summary>La fila de <c>tal_orden</c> que usan las operaciones, con lo que hace falta para decidir sin volver a leer.</summary>
public sealed record FilaDeOrden(
    Guid Id, string Folio, string Tipo, string Estado, DateTimeOffset EstadoDesde, Guid ClienteId, string ClienteNombre, Guid UnidadId, Guid UnidadTipoId, string UnidadIdentificador,
    string UnidadDescripcion, string? UnidadVehiculo, string? UnidadPlaca, string? UnidadNumeroSerie, Guid? CitaId, string MotivoIngreso, string? Sintomas, Guid AsesorId, DateTimeOffset? FechaPrometida,
    bool ComplementarioPendiente, bool SinAceptacion, DateTimeOffset CreadoEn, int Version, DateTimeOffset? CanceladaEn = null, string? MotivoCancelacion = null,
    Guid? CancelacionAutorizacionId = null);

/// <summary>La recepción guardada, en crudo (sin nombres ni huella).</summary>
public sealed record FilaDeRecepcion(
    Guid Id, decimal? LecturaUso, string MedidaUso, decimal? LecturaAnterior, string? LecturaMenorNota, string? NivelCombustible, string? Condiciones, string? Observaciones, Guid RecibioId,
    DateTimeOffset RecibidaEn, Guid? ListaId, Guid? AceptacionArchivoId, string? AceptacionNombre, DateTimeOffset? AceptacionMomento, string? AceptacionHuella, string? SinAceptacionMotivo);

/// <summary>Lee órdenes y su recepción. Toda lectura lleva la empresa y la sucursal de la sesión (BR-CORE-001 y 002): una orden de otra sucursal no existe para quien pregunta.</summary>
public sealed class ConsultarOrdenes(ComandosSql sql, IContextoOperacion contexto, IUsuarios usuarios, IPermisos permisos, AlcanceDelTecnico alcance)
{
    public const string ColumnasDeOrden =
        "id, folio, tipo, estado, estado_desde, cliente_id, cliente_nombre, unidad_id, unidad_tipo_id, unidad_identificador, unidad_descripcion, unidad_vehiculo, unidad_placa, unidad_numero_serie, cita_id, "
        + "motivo_ingreso, sintomas, asesor_id, fecha_prometida, complementario_pendiente, sin_aceptacion, creado_en, version, "
        + "cancelada_en, motivo_cancelacion, cancelacion_autorizacion_id";

    public static FilaDeOrden Fila(System.Data.Common.DbDataReader l) => new(
        l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetString(3), ComandosSql.Fecha(l, 4), l.GetGuid(5), l.GetString(6), l.GetGuid(7), l.GetGuid(8), l.GetString(9), l.GetString(10),
        Utiles.TextoONulo(l, 11), Utiles.TextoONulo(l, 12), Utiles.TextoONulo(l, 13), Utiles.GuidONulo(l, 14), l.GetString(15), Utiles.TextoONulo(l, 16), l.GetGuid(17), ComandosSql.FechaONula(l, 18),
        l.GetBoolean(19), l.GetBoolean(20), ComandosSql.Fecha(l, 21), l.GetInt32(22), ComandosSql.FechaONula(l, 23), Utiles.TextoONulo(l, 24), Utiles.GuidONulo(l, 25));

    /// <summary>
    /// La orden de la sucursal de la sesión; con <paramref name="bloquear"/> la toma con <c>FOR UPDATE</c> (modelo común E). Con <paramref name="conAlcance"/> (lo normal) una orden donde el mecánico
    /// no tiene asignación vigente no existe para él (<see cref="AlcanceDelTecnico"/>); solo se apaga para leer lo que la misma operación acaba de escribir.
    /// </summary>
    public async Task<FilaDeOrden?> CargarAsync(Guid id, bool bloquear, CancellationToken cancelacion, bool conAlcance = true)
    {
        var sesion = contexto.SesionRequerida;
        var fila = await sql.PrimeroAsync(
            $"SELECT {ColumnasDeOrden} FROM tal_orden WHERE id = @i AND empresa_id = @e AND sucursal_id = @s{(bloquear ? " FOR UPDATE" : string.Empty)}", Fila, cancelacion,
            ("@i", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return fila is not null && conAlcance && !await alcance.PuedeAsync(id, cancelacion) ? null : fila;
    }

    public async Task<FilaDeRecepcion?> CargarRecepcionAsync(Guid ordenId, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        return await sql.PrimeroAsync(
            "SELECT id, lectura_uso, medida_uso, lectura_anterior, lectura_menor_nota, nivel_combustible, condiciones, observaciones, recibio_id, recibida_en, lista_id, aceptacion_archivo_id, "
            + "aceptacion_nombre, aceptacion_momento, aceptacion_huella, sin_aceptacion_motivo FROM tal_recepcion WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s",
            l => new FilaDeRecepcion(
                l.GetGuid(0), Utiles.DecimalONulo(l, 1), l.GetString(2), Utiles.DecimalONulo(l, 3), Utiles.TextoONulo(l, 4), Utiles.TextoONulo(l, 5), Utiles.TextoONulo(l, 6), Utiles.TextoONulo(l, 7),
                l.GetGuid(8), ComandosSql.Fecha(l, 9), Utiles.GuidONulo(l, 10), Utiles.GuidONulo(l, 11), Utiles.TextoONulo(l, 12), ComandosSql.FechaONula(l, 13), Utiles.TextoONulo(l, 14), Utiles.TextoONulo(l, 15)),
            cancelacion, ("@o", ordenId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
    }

    public async Task<IReadOnlyList<RespuestaGuardada>> CargarRespuestasAsync(Guid ordenId, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        return await sql.ListarAsync(
            "SELECT punto_id, numero, punto_texto, tipo_respuesta, obligatorio, respuesta, nota FROM tal_verificacion_respuesta WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s AND momento = 'ingreso' AND ronda = 1 ORDER BY numero, punto_id",
            l => new RespuestaGuardada(l.GetGuid(0), l.GetInt32(1), l.GetString(2), l.GetString(3), l.GetBoolean(4), Utiles.TextoONulo(l, 5), Utiles.TextoONulo(l, 6)), cancelacion,
            ("@o", ordenId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
    }

    public async Task<IReadOnlyList<PertenenciaGuardada>> CargarPertenenciasAsync(Guid ordenId, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        return await sql.ListarAsync(
            "SELECT numero, clase, descripcion, retirada FROM tal_pertenencia WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s ORDER BY numero",
            l => new PertenenciaGuardada(l.GetInt32(0), l.GetString(1), l.GetString(2), l.GetBoolean(3)), cancelacion, ("@o", ordenId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
    }

    /// <summary>El contenido que fija la huella, con lo guardado ahora.</summary>
    public static ContenidoDeRecepcion Contenido(FilaDeOrden o, FilaDeRecepcion r, IReadOnlyList<RespuestaGuardada> respuestas, IReadOnlyList<PertenenciaGuardada> pertenencias) =>
        new(o.MotivoIngreso, o.Sintomas, r.LecturaUso, r.MedidaUso, r.LecturaMenorNota, r.NivelCombustible, r.Condiciones, r.Observaciones, r.ListaId, respuestas, pertenencias);

    public async Task<RecepcionDatos?> ObtenerRecepcionAsync(FilaDeOrden orden, CancellationToken cancelacion)
    {
        var r = await CargarRecepcionAsync(orden.Id, cancelacion);
        if (r is null)
        {
            return null;
        }

        var respuestas = await CargarRespuestasAsync(orden.Id, cancelacion);
        var pertenencias = await CargarPertenenciasAsync(orden.Id, cancelacion);
        var nombres = await usuarios.ObtenerAsync([r.RecibioId], cancelacion);
        return new RecepcionDatos(
            r.LecturaUso, r.MedidaUso, r.LecturaAnterior, r.LecturaMenorNota, r.NivelCombustible, r.Condiciones, r.Observaciones, r.ListaId,
            [.. respuestas.Select(x => new RespuestaGuardadaDto(x.PuntoId, x.Numero, x.Texto, x.TipoRespuesta, x.Obligatorio, x.Respuesta, x.Nota))],
            [.. pertenencias.Select(x => new PertenenciaGuardadaDto(x.Numero, x.Clase, x.Descripcion, x.Retirada))],
            nombres.TryGetValue(r.RecibioId, out var u) ? new ReferenciaDeTercero(u.Id, u.Nombre) : new ReferenciaDeTercero(r.RecibioId, string.Empty), r.RecibidaEn, r.AceptacionArchivoId, r.AceptacionNombre,
            r.AceptacionMomento, r.SinAceptacionMotivo, HuellaDeRecepcion.Calcular(Contenido(orden, r, respuestas, pertenencias)), orden.Version);
    }

    public async Task<OrdenDetalle?> ObtenerAsync(Guid id, CancellationToken cancelacion, bool conAlcance = true)
    {
        var orden = await CargarAsync(id, bloquear: false, cancelacion, conAlcance);
        return orden is null ? null : await ADetalleAsync(orden, cancelacion);
    }

    public async Task<OrdenDetalle> ADetalleAsync(FilaDeOrden o, CancellationToken cancelacion)
    {
        var recepcion = await ObtenerRecepcionAsync(o, cancelacion);
        var nombres = await usuarios.ObtenerAsync([o.AsesorId], cancelacion);
        var puedeAbrir = await permisos.TieneAsync(PermisosDeTaller.OrdenAbrir, cancelacion);
        var abierta = !EstadosDeOrden.EsFinal(o.Estado);
        var puedeAsignar = EstadosDeOrden.AdmiteAsignacion(o.Estado) && await permisos.TieneAsync(PermisosDeTaller.AsignacionAdministrar, cancelacion);
        var sinFirma = recepcion?.AceptacionArchivoId is null;
        var acciones = new List<string>();
        if (puedeAbrir && abierta && sinFirma && o.Estado is EstadosDeOrden.Recibida or EstadosDeOrden.EnDiagnostico)
        {
            acciones.Add("editarRecepcion");
        }

        if (puedeAbrir && abierta && sinFirma)
        {
            acciones.Add("aceptar");
        }

        if (puedeAsignar)
        {
            acciones.Add("asignar");
        }

        // SPEC-TAL-003 §10: el estado y el permiso de cada ruta; lo que depende de la línea o de la actividad lo valida la operación.
        var surte = Refacciones.AdmiteSurtir(o.Estado);
        if (surte && await permisos.TieneAsync(PermisosDeTaller.RefaccionSolicitar, cancelacion))
        {
            acciones.Add("solicitarSurtido");
            acciones.Add("completarReservas");
        }

        if (surte && await permisos.TieneAsync(PermisosDeTaller.RefaccionEntregar, cancelacion))
        {
            acciones.Add("entregarRefaccion");
        }

        // En control de calidad solo se devuelve sin reposición.
        if (Refacciones.AdmiteDevolver(o.Estado, reponer: false) && await permisos.TieneAsync(PermisosDeTaller.RefaccionDevolver, cancelacion))
        {
            acciones.Add("devolverRefaccion");
        }

        if (surte && await permisos.TieneAsync(PermisosDeTaller.PresupuestoElaborar, cancelacion))
        {
            acciones.Add("ajustarRequerido");
            acciones.Add("sustituir");
            acciones.Add("cancelarLinea");
        }

        // La clase diagnóstico (y la incidencia) son las que admiten más estados: también en diagnóstico.
        if (Actividades.AdmiteEnOrden(o.Estado, Actividades.Diagnostico) && await permisos.TieneAsync(PermisosDeTaller.ActividadRegistrar, cancelacion))
        {
            acciones.Add("registrarActividad");
        }

        // Fila 12: solo desde en proceso, y solo el responsable o el jefe.
        if (TransicionesDeOrden.Existe(o.Estado, EstadosDeOrden.EnControlCalidad) && await permisos.TieneAsync(PermisosDeTaller.ActividadRegistrar, cancelacion)
            && await alcance.PuedeTerminarTrabajoAsync(o.Id, cancelacion))
        {
            acciones.Add("terminarTrabajo");
        }

        // OC-16: cancelar (filas 19 a 21) y clasificar lo que no regresa; la actividad iniciada la valida la operación.
        if (Cancelacion.AdmiteCancelar(o.Estado) && await permisos.TieneAsync(PermisosDeTaller.OrdenCancelar, cancelacion))
        {
            acciones.Add("cancelar");
            if (Cancelacion.AdmiteClasificar(o.Estado))
            {
                acciones.Add("clasificarConsumo");
            }
        }

        // OC-17: el control de calidad; la revisión independiente (BR-TAL-018) la valida la operación.
        if (Calidad.AdmiteRevisar(o.Estado) && await permisos.TieneAsync(PermisosDeTaller.CalidadLiberar, cancelacion))
        {
            acciones.Add("registrarCalidad");
        }

        // OC-18: el cierre técnico principal; sus condiciones las dice GET …/condiciones-cierre y las valida la operación.
        if (Cierre.AdmiteCerrar(o.Estado) && await permisos.TieneAsync(PermisosDeTaller.OrdenCerrar, cancelacion))
        {
            acciones.Add("cerrar");
        }

        // OC-18b: el cobro complementario de lo no cobrado; el nuevo cierre (fila 17) depende del documento en VEN y lo decide la operación.
        if (Cierre.AdmiteComplementario(o.Estado) && await permisos.TieneAsync(PermisosDeTaller.OrdenCerrar, cancelacion))
        {
            acciones.Add("cobroComplementario");
        }

        // OC-19a: pasar a crédito y entregar; el saldo y la condición de pago los decide la operación con VEN.
        if (Entrega.AdmiteEntregar(o.Estado) && await permisos.TieneAsync(PermisosDeTaller.OrdenEntregar, cancelacion))
        {
            acciones.Add("pasarACredito");
            acciones.Add("entregar");
        }

        // OC-19b: la pieza que vuelve después del cierre; el tope (consumida − cobrada + devuelta en VEN) lo valida la operación.
        if (Reingresos.AdmiteReingresar(o.Estado) && await permisos.TieneAsync(PermisosDeTaller.RefaccionDevolver, cancelacion))
        {
            acciones.Add("reingresar");
        }

        return new OrdenDetalle(
            o.Id, o.Folio, o.Tipo, EstadosDeOrden.ACamelCase(o.Estado), o.EstadoDesde, new ReferenciaDeTercero(o.ClienteId, o.ClienteNombre),
            new UnidadDeOrden(o.UnidadId, o.UnidadTipoId, o.UnidadIdentificador, o.UnidadDescripcion, o.UnidadVehiculo, o.UnidadPlaca, o.UnidadNumeroSerie), o.CitaId, o.MotivoIngreso, o.Sintomas,
            nombres.TryGetValue(o.AsesorId, out var a) ? new ReferenciaDeTercero(a.Id, a.Nombre) : null, o.FechaPrometida, o.ComplementarioPendiente, o.SinAceptacion, recepcion,
            abierta && o.SinAceptacion ? ["sinAceptacion"] : [], acciones, o.Version, o.CreadoEn,
            o.CanceladaEn is { } en ? new CancelacionDeOrden(o.MotivoCancelacion ?? string.Empty, o.CancelacionAutorizacionId, en) : null);
    }

    public async Task<PaginaDeDatos<OrdenResumen>> ListarAsync(FiltroDeOrdenes f, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var donde = "WHERE empresa_id = @e AND sucursal_id = @s";
        var p = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
        if (Utiles.Limpio(f.Q) is { } q)
        {
            donde += " AND (folio LIKE @q OR cliente_nombre LIKE @q OR unidad_identificador LIKE @q OR unidad_placa LIKE @q OR unidad_numero_serie LIKE @q)";
            p.Add(("@q", "%" + Utiles.EscaparLike(q) + "%"));
        }

        if (f.Estado is { } estado)
        {
            donde += " AND estado = @estado";
            p.Add(("@estado", estado));
        }

        if (f.Abiertas is { } abiertas)
        {
            donde += abiertas ? " AND estado NOT IN ('entregada', 'cancelada')" : " AND estado IN ('entregada', 'cancelada')";
        }

        if (f.ClienteId is { } c)
        {
            donde += " AND cliente_id = @c";
            p.Add(("@c", c));
        }

        if (f.UnidadId is { } u)
        {
            donde += " AND unidad_id = @u";
            p.Add(("@u", u));
        }

        if (f.TecnicoId is { } tecnico)
        {
            donde += " AND id IN (SELECT a.orden_id FROM tal_asignacion a WHERE a.hasta IS NULL AND a.tecnico_id = @tec AND a.empresa_id = @e AND a.sucursal_id = @s)";
            p.Add(("@tec", tecnico));
        }

        if (await alcance.RestriccionAsync("id", cancelacion) is { } acotada)
        {
            donde += " AND " + acotada.Condicion;
            p.AddRange(acotada.Parametros);
        }

        if (f.Desde is { } d)
        {
            donde += " AND creado_en >= @d";
            p.Add(("@d", d));
        }

        if (f.Hasta is { } h)
        {
            donde += " AND creado_en < @h";
            p.Add(("@h", h));
        }

        var total = (int)await sql.ContarAsync($"SELECT COUNT(*) FROM tal_orden {donde}", cancelacion, [.. p]);
        var sentido = f.Ascendente ? "ASC" : "DESC";
        p.Add(("@saltar", pagina.Saltar));
        p.Add(("@tomar", pagina.Tamano));
        var filas = await sql.ListarAsync(
            $"SELECT id, folio, estado, cliente_id, cliente_nombre, unidad_identificador, unidad_descripcion, unidad_placa, motivo_ingreso, sin_aceptacion, creado_en FROM tal_orden {donde} ORDER BY creado_en {sentido}, id {sentido} LIMIT @tomar OFFSET @saltar",
            l => new OrdenResumen(
                l.GetGuid(0), l.GetString(1), EstadosDeOrden.ACamelCase(l.GetString(2)), new ReferenciaDeTercero(l.GetGuid(3), l.GetString(4)),
                new UnidadDeResumen(l.GetString(5), Utiles.TextoONulo(l, 6), Utiles.TextoONulo(l, 7)), l.GetString(8), l.GetBoolean(9), ComandosSql.Fecha(l, 10)),
            cancelacion, [.. p]);
        return new PaginaDeDatos<OrdenResumen>(filas, pagina.Pagina, pagina.Tamano, total);
    }

    public async Task<PaginaDeDatos<RenglonDeBitacora>?> BitacoraAsync(Guid ordenId, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        if (await CargarAsync(ordenId, bloquear: false, cancelacion) is null)
        {
            return null;
        }

        (string, object?)[] k = [("@o", ordenId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)];
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM tal_orden_evento WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s", cancelacion, k);
        var filas = await sql.ListarAsync(
            "SELECT numero, momento, accion, estado_anterior, estado_nuevo, usuario_id, nota, detalle FROM tal_orden_evento WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s ORDER BY numero LIMIT @tomar OFFSET @saltar",
            l => (Numero: l.GetInt32(0), Momento: ComandosSql.Fecha(l, 1), Accion: l.GetString(2), Anterior: Utiles.TextoONulo(l, 3), Nuevo: Utiles.TextoONulo(l, 4), Usuario: Utiles.GuidONulo(l, 5), Nota: Utiles.TextoONulo(l, 6),
                Detalle: Utiles.TextoONulo(l, 7)),
            cancelacion, [.. k, ("@tomar", pagina.Tamano), ("@saltar", pagina.Saltar)]);
        var nombres = await usuarios.ObtenerAsync(filas.Where(x => x.Usuario is not null).Select(x => x.Usuario!.Value).Distinct(), cancelacion);
        return new PaginaDeDatos<RenglonDeBitacora>(
            [.. filas.Select(x => new RenglonDeBitacora(
                x.Numero, x.Momento, x.Accion, x.Anterior is null ? null : EstadosDeOrden.ACamelCase(x.Anterior), x.Nuevo is null ? null : EstadosDeOrden.ACamelCase(x.Nuevo),
                x.Usuario is { } id && nombres.TryGetValue(id, out var u) ? u.Nombre : null, x.Nota, x.Detalle is null ? null : JsonElement.Parse(x.Detalle)))],
            pagina.Pagina, pagina.Tamano, total);
    }
}
