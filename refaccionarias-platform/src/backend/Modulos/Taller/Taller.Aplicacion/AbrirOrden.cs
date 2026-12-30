using Plataforma.Automotriz.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// Abrir una orden de servicio (SPEC-TAL-001 §6.1 punto 4, «Abrir»; AC-TAL-01 y 02; BR-TAL-001 y 020). Las validaciones van en el orden de la especificación y el folio se toma al final,
/// cuando nada puede fallar por datos: un fallo no deja orden ni consume folio. Una sola transacción, que abre la ruta (o el filtro de idempotencia).
/// </summary>
public sealed class AbrirOrden(
    IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, ITerceros terceros, IUnidades unidades, IFolios folios, IIntegracionOpcional<ICompatibilidad> compatibilidad,
    ReglasDeRecepcion reglas, ConsultarOrdenes consulta, RegistroDeTaller registro, IReloj reloj, IGeneradorIdentificador identificadores)
{
    public const string TipoDeFolio = "tal.orden";
    public const int MotivoMaximo = 2000;

    public async Task<Resultado<OrdenDetalle>> EjecutarAsync(AbrirOrdenPeticion peticion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("Abrir una orden se ejecuta dentro de la transacción de la operación.");
        }

        var actor = Actor.De(contexto.SesionRequerida);
        var forma = ValidarForma(peticion);
        if (forma.Count > 0)
        {
            return Resultado.Fallo<OrdenDetalle>(ErroresTaller.DatosInvalidos(forma));
        }

        var recepcion = peticion.Recepcion ?? new RecepcionPeticion(null, null, null, null, null, null, null, null);
        var existente = await sql.ListarAsync(
            "SELECT folio FROM tal_orden WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", l => l.GetString(0), cancelacion, ("@i", peticion.OrdenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        if (existente.Count > 0)
        {
            return Resultado.Fallo<OrdenDetalle>(ErroresTaller.YaAbierta(peticion.OrdenId, existente[0]));
        }

        // 1. Cliente (BR-TAL-001, BR-TER-002).
        var cliente = await terceros.ObtenerAsync(actor.EmpresaId, peticion.ClienteId!.Value, cancelacion);
        if (cliente is null || cliente.Estado != "activo" || cliente.EsPublicoGeneral || !cliente.Roles.Contains("cliente"))
        {
            return Resultado.Fallo<OrdenDetalle>(ErroresTaller.Cliente());
        }

        if (cliente.BloqueadoVentas)
        {
            return Resultado.Fallo<OrdenDetalle>(ErroresTaller.ClienteEstaBloqueado());
        }

        // 2. Unidad (BR-TER-004): la de otra empresa no existe para quien pregunta.
        var unidad = await unidades.ObtenerAsync(actor.EmpresaId, peticion.UnidadId!.Value, cancelacion);
        if (unidad is null || unidad.Estado == "baja")
        {
            return Resultado.Fallo<OrdenDetalle>(ErroresTaller.Unidad());
        }

        if (unidad.PropietarioActualId != cliente.Id)
        {
            var propietario = await terceros.ObtenerAsync(actor.EmpresaId, unidad.PropietarioActualId, cancelacion);
            return Resultado.Fallo<OrdenDetalle>(ErroresTaller.OtroPropietario(unidad.PropietarioActualId, propietario?.Nombre));
        }

        // 3. Campos obligatorios del tipo de unidad y puntos obligatorios de la lista.
        var validada = await reglas.ValidarAsync(actor.EmpresaId, unidad.TipoUnidadId, Utiles.Limpio(peticion.Sintomas), peticion.FechaPrometida, recepcion, null, cancelacion);
        if (!validada.EsCorrecto)
        {
            return Resultado.Fallo<OrdenDetalle>(validada.Error!);
        }

        var lista = validada.Valor;

        // 4. Lectura menor que la última: con nota procede y la nota queda en la bitácora.
        var nota = Utiles.Limpio(recepcion.LecturaMenorNota);
        var esMenor = recepcion.LecturaUso is { } lectura && unidad.LecturaUso is { } ultima && lectura < ultima;
        if (esMenor && nota is null)
        {
            return Resultado.Fallo<OrdenDetalle>(ErroresTaller.LecturaMenorQueLaUltima(unidad.LecturaUso!.Value));
        }

        // 5. Otra orden abierta de la unidad. Se lee con FOR UPDATE como pide la especificación, pero la base trabaja en READ COMMITTED (ADR-014): sin una fila que bloquear no hay bloqueo de
        // huecos y dos aperturas a la vez no se verían. El cierre real está abajo, después del folio (ver «Segunda lectura»).
        var abiertas = await AbiertasAsync(actor, unidad.Id, cancelacion);
        if (abiertas.Count > 0 && peticion.ConfirmarOrdenAbierta != true)
        {
            return Resultado.Fallo<OrdenDetalle>(ErroresTaller.ConOrdenAbierta(abiertas));
        }

        // 6. Cita: en T1 no se crean citas (OC-21), así que una cita no nula no es válida.
        if (peticion.CitaId is not null)
        {
            return Resultado.Fallo<OrdenDetalle>(ErroresTaller.Cita());
        }

        // Copia del vehículo (solo con AUT): nada se inventa si falta.
        string? vehiculo = null;
        string? placa = null;
        string? serie = null;
        if (await compatibilidad.ObtenerAsync(cancelacion) is { } aut && await aut.ConfiguracionDeUnidadAsync(unidad.Id, cancelacion) is { } configuracion)
        {
            vehiculo = await aut.DescribirConfiguracionAsync(configuracion.ConfiguracionId, cancelacion);
            placa = configuracion.Placa;
            serie = configuracion.NumeroSerie;
        }

        if (recepcion.LecturaUso is { } nueva)
        {
            var guardada = await unidades.RegistrarLecturaAsync(actor.EmpresaId, unidad.Id, nueva, permitirMenor: esMenor, cancelacion);
            if (!guardada.EsCorrecto)
            {
                return Resultado.Fallo<OrdenDetalle>(guardada.Error!);
            }
        }

        // El folio, al final: después de esto solo quedan escrituras que no fallan por datos.
        var folio = await folios.SiguienteAsync(actor.SucursalId, TipoDeFolio, cancelacion);
        if (!folio.EsCorrecto)
        {
            return Resultado.Fallo<OrdenDetalle>(folio.Error!);
        }

        // Segunda lectura: la fila del contador de folios queda bloqueada hasta confirmar, así que quien llega después espera aquí y ve lo que el primero confirmó. Si la orden abierta
        // aparece ahora, la operación entera se revierte (el folio no se consume) y responde 409.
        if (peticion.ConfirmarOrdenAbierta != true && await AbiertasAsync(actor, unidad.Id, cancelacion) is { Count: > 0 } aparecidas)
        {
            return Resultado.Fallo<OrdenDetalle>(ErroresTaller.ConOrdenAbierta(aparecidas));
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        var origen = Utiles.Origen(actor, ahora);
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO tal_orden (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, tipo, estado, estado_desde, cliente_id, cliente_nombre, unidad_id, unidad_tipo_id, unidad_identificador, "
                + "unidad_descripcion, unidad_vehiculo, unidad_placa, unidad_numero_serie, cita_id, motivo_ingreso, sintomas, asesor_id, fecha_prometida, complementario_pendiente, sin_aceptacion, "
                + $"{Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @serie, @numero, @folio, 'cliente', 'recibida', @ahora, @cli, @nombre, @un, @tipo, @ident, @desc, @veh, @placa, @ser, NULL, @motivo, @sint, @u, @prom, 0, 1, {Utiles.ValoresDeCreacion})",
                cancelacion,
                origen.Con(
                    ("@id", peticion.OrdenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@serie", folio.Valor.Prefijo), ("@numero", folio.Valor.Numero), ("@folio", folio.Valor.Texto),
                    ("@cli", cliente.Id), ("@nombre", Corto(cliente.Nombre, 200)), ("@un", unidad.Id), ("@tipo", unidad.TipoUnidadId), ("@ident", Corto(unidad.Identificador, 50)),
                    ("@desc", Corto(unidad.Descripcion, 200)), ("@veh", vehiculo is null ? null : Corto(vehiculo, 300)), ("@placa", placa is null ? null : Corto(placa, 50)), ("@ser", serie is null ? null : Corto(serie, 50)),
                    ("@motivo", peticion.MotivoIngreso!.Trim()), ("@sint", Utiles.Limpio(peticion.Sintomas)), ("@prom", peticion.FechaPrometida is { } p ? Utiles.Truncar(p) : null)));
        }
        catch (Exception ex) when (Plataforma.Compartido.Rutas.RespuestasApi.EsLlaveRepetida(ex))
        {
            // Otra petición con el mismo ordenId se confirmó mientras esta trabajaba: esta aborta entera (sin folio consumido) y su dueño la repite.
            throw new OperacionGanadaPorOtraException("Otra petición abrió esta orden.", ex);
        }

        await GuardarRecepcionAsync(actor, peticion.OrdenId, unidad, recepcion, lista, nota, origen, cancelacion);

        if (peticion.BorradorId is { } borrador)
        {
            _ = await sql.EjecutarAsync(
                "DELETE FROM tal_recepcion_borrador WHERE id = @b AND empresa_id = @e AND sucursal_id = @s AND usuario_id = @u", cancelacion,
                ("@b", borrador), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@u", actor.UsuarioId));
        }

        var dominio = Orden.Nueva();
        var detalle = System.Text.Json.JsonSerializer.Serialize(new { folio = folio.Valor.Texto, lecturaMenorNota = nota, ordenesAbiertasConfirmadas = abiertas.Count });
        var cambio = dominio.CambiarEstado(EstadosDeOrden.Recibida, "abrir", new ContextoDeCambio(actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime, nota, detalle));
        if (!cambio.EsCorrecto)
        {
            return Resultado.Fallo<OrdenDetalle>(cambio.Error!);
        }

        await registro.RenglonesAsync(actor, peticion.OrdenId, dominio, cancelacion);
        var guardada2 = (await consulta.ObtenerAsync(peticion.OrdenId, cancelacion, conAlcance: false))!;
        await registro.BitacoraAsync("tal_orden", guardada2.Id, "abrir", null, ResumenDeBitacora(guardada2, nota), cancelacion);
        await registro.EventoAsync(actor, EventosDeTaller.OrdenAbierta, CuerpoDeEvento(guardada2), cancelacion);
        return Resultado.Correcto(guardada2);
    }

    /// <summary>El cuerpo completo del evento de la orden (<c>tal.orden.abierta</c> y <c>tal.orden.actualizada</c>; SPEC-TAL-001 §6.1 punto 5).</summary>
    public static object CuerpoDeEvento(OrdenDetalle o) => new
    {
        ordenId = o.Id,
        folio = o.Folio,
        tipo = o.Tipo,
        estado = o.Estado,
        clienteId = o.Cliente.Id,
        clienteNombre = o.Cliente.Nombre,
        unidad = o.Unidad,
        citaId = o.CitaId,
        motivoIngreso = o.MotivoIngreso,
        sintomas = o.Sintomas,
        asesorId = o.Asesor?.Id,
        fechaPrometida = o.FechaPrometida,
        sinAceptacion = o.SinAceptacion,
        recepcion = o.Recepcion is null ? null : new
        {
            o.Recepcion.LecturaUso,
            o.Recepcion.MedidaUso,
            o.Recepcion.NivelCombustible,
            o.Recepcion.Condiciones,
            o.Recepcion.Observaciones,
            o.Recepcion.ListaId,
            respuestas = o.Recepcion.Respuestas,
            pertenencias = o.Recepcion.Pertenencias,
            o.Recepcion.AceptacionNombre,
            o.Recepcion.SinAceptacionMotivo,
        },
        version = o.Version,
        creadoEn = o.CreadoEn,
    };

    public static IReadOnlyDictionary<string, object?> ResumenDeBitacora(OrdenDetalle o, string? nota) => new Dictionary<string, object?>
    {
        ["folio"] = o.Folio,
        ["estado"] = o.Estado,
        ["clienteId"] = o.Cliente.Id,
        ["unidadId"] = o.Unidad.Id,
        ["sinAceptacion"] = o.SinAceptacion,
        ["lecturaMenorNota"] = nota,
        ["version"] = o.Version,
    };

    private async Task<IReadOnlyList<object>> AbiertasAsync(Actor actor, Guid unidadId, CancellationToken cancelacion) =>
        [.. (await sql.ListarAsync(
            "SELECT id, folio, estado FROM tal_orden WHERE empresa_id = @e AND sucursal_id = @s AND unidad_id = @u AND estado NOT IN ('entregada', 'cancelada') ORDER BY creado_en, id FOR UPDATE",
            l => (Id: l.GetGuid(0), Folio: l.GetString(1), Estado: l.GetString(2)), cancelacion, ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@u", unidadId)))
            .Select(a => (object)new { id = a.Id, folio = a.Folio, estado = EstadosDeOrden.ACamelCase(a.Estado) })];

    private static string Corto(string t, int max) => t.Length <= max ? t : t[..max];

    private static List<DetalleError> ValidarForma(AbrirOrdenPeticion p)
    {
        var e = new List<DetalleError>();
        if (p.OrdenId == Guid.Empty)
        {
            e.Add(new DetalleError("ordenId", "Es obligatorio: lo genera la terminal."));
        }

        if (p.ClienteId is null || p.ClienteId == Guid.Empty)
        {
            e.Add(new DetalleError("clienteId", "Es obligatorio."));
        }

        if (p.UnidadId is null || p.UnidadId == Guid.Empty)
        {
            e.Add(new DetalleError("unidadId", "Es obligatoria."));
        }

        if (string.IsNullOrWhiteSpace(p.MotivoIngreso) || p.MotivoIngreso.Trim().Length > MotivoMaximo)
        {
            e.Add(new DetalleError("motivoIngreso", $"Es obligatorio y admite hasta {MotivoMaximo} caracteres."));
        }

        if (p.Sintomas is { Length: > MotivoMaximo })
        {
            e.Add(new DetalleError("sintomas", $"Admite hasta {MotivoMaximo} caracteres."));
        }

        e.AddRange(ReglasDeRecepcion.ValidarForma(p.Recepcion ?? new RecepcionPeticion(null, null, null, null, null, null, null, null)));
        return e;
    }

    /// <summary>Inserta la recepción, sus respuestas con copia del texto del punto y las pertenencias.</summary>
    private async Task GuardarRecepcionAsync(
        Actor actor, Guid ordenId, UnidadResumen unidad, RecepcionPeticion r, ListaResuelta? lista, string? nota, (string, object?)[] origen, CancellationToken cancelacion)
    {
        _ = await sql.EjecutarAsync(
            "INSERT INTO tal_recepcion (id, empresa_id, sucursal_id, orden_id, lectura_uso, medida_uso, lectura_anterior, lectura_menor_nota, nivel_combustible, condiciones, observaciones, recibio_id, recibida_en, "
            + $"lista_id, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @o, @lec, @medida, @ant, @nota, @comb, @cond, @obs, @u, @ahora, @lista, {Utiles.ValoresDeCreacion})",
            cancelacion,
            origen.Con(
                ("@id", identificadores.Nuevo()), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@o", ordenId), ("@lec", r.LecturaUso), ("@medida", unidad.MedidaUso), ("@ant", unidad.LecturaUso),
                ("@nota", nota), ("@comb", r.NivelCombustible), ("@cond", Utiles.Limpio(r.Condiciones)), ("@obs", Utiles.Limpio(r.Observaciones)), ("@lista", lista?.Id)));
        await GuardarRespuestasAsync(actor, ordenId, lista, r.Respuestas ?? [], [], origen, cancelacion);
        await GuardarPertenenciasAsync(actor, ordenId, r.Pertenencias ?? [], [], origen, cancelacion);
    }

    /// <summary>
    /// Escribe el conjunto de respuestas: lo que ya había se actualiza (conserva la copia del texto del punto) o se marca sin respuesta si ya no viene; lo nuevo se inserta con la copia
    /// del texto actual del punto (una lista que cambia después no altera lo firmado; criterio 10).
    /// </summary>
    internal async Task GuardarRespuestasAsync(
        Actor actor, Guid ordenId, ListaResuelta? lista, IReadOnlyList<RespuestaPeticion> nuevas, IReadOnlyList<RespuestaGuardada> existentes, (string, object?)[] origen, CancellationToken cancelacion)
    {
        var porPunto = nuevas.Where(x => x.PuntoId is not null).ToDictionary(x => x.PuntoId!.Value);
        foreach (var anterior in existentes)
        {
            var viene = porPunto.TryGetValue(anterior.PuntoId, out var x);
            _ = await sql.EjecutarAsync(
                $"UPDATE tal_verificacion_respuesta SET respuesta = @r, nota = @n, {Utiles.AsignacionDeCambio} WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s AND momento = 'ingreso' AND ronda = 1 AND punto_id = @p",
                cancelacion, origen.Con(("@r", viene ? Utiles.Limpio(x!.Respuesta) : null), ("@n", viene ? Utiles.Limpio(x!.Nota) : null), ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@p", anterior.PuntoId)));
        }

        var yaGuardados = existentes.Select(x => x.PuntoId).ToHashSet();
        foreach (var x in porPunto.Values.Where(x => !yaGuardados.Contains(x.PuntoId!.Value)))
        {
            // IT-1241: sin lista, o con un punto que no es de ella, no hay de dónde copiar el texto. Se lanza (422 y la transacción se revierte) porque «Editar recepción» sin listaId no lo valida antes.
            var punto = lista?.Puntos.FirstOrDefault(p => p.Id == x.PuntoId)
                ?? throw new ReglaDeDominioException(lista is null
                    ? ErroresTaller.DatoInvalido("recepcion.listaId", "Es obligatoria cuando se mandan respuestas.")
                    : ErroresTaller.DatoInvalido($"recepcion.respuestas[{x.PuntoId}]", "El punto no es de la lista."));
            _ = await sql.EjecutarAsync(
                "INSERT INTO tal_verificacion_respuesta (id, empresa_id, sucursal_id, orden_id, momento, punto_id, numero, punto_texto, tipo_respuesta, obligatorio, respuesta, nota, ronda, "
                + $"{Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @o, 'ingreso', @p, @num, @texto, @tipo, @obl, @r, @n, 1, {Utiles.ValoresDeCreacion})",
                cancelacion,
                origen.Con(
                    ("@id", identificadores.Nuevo()), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@o", ordenId), ("@p", punto.Id), ("@num", punto.Numero), ("@texto", punto.Texto),
                    ("@tipo", punto.TipoRespuesta), ("@obl", punto.Obligatorio), ("@r", Utiles.Limpio(x.Respuesta)), ("@n", Utiles.Limpio(x.Nota))));
        }
    }

    /// <summary>
    /// Escribe las pertenencias y daños: una igual (clase y descripción) a una vigente se conserva, una nueva se agrega con el número siguiente y una vigente que ya no viene se marca retirada, no se
    /// borra.
    /// </summary>
    internal async Task GuardarPertenenciasAsync(
        Actor actor, Guid ordenId, IReadOnlyList<PertenenciaPeticion> nuevas, IReadOnlyList<PertenenciaGuardada> existentes, (string, object?)[] origen, CancellationToken cancelacion)
    {
        var porAgregar = nuevas.Select(n => (Clase: n.Clase!, Descripcion: n.Descripcion!.Trim())).ToList();
        foreach (var anterior in existentes.Where(x => !x.Retirada))
        {
            var igual = porAgregar.FindIndex(n => n.Clase == anterior.Clase && n.Descripcion == anterior.Descripcion);
            if (igual >= 0)
            {
                porAgregar.RemoveAt(igual);
                continue;
            }

            _ = await sql.EjecutarAsync(
                $"UPDATE tal_pertenencia SET retirada = 1, {Utiles.AsignacionDeCambio} WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s AND numero = @n", cancelacion,
                origen.Con(("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@n", anterior.Numero)));
        }

        var numero = existentes.Count == 0 ? 0 : existentes.Max(x => x.Numero);
        foreach (var (clase, descripcion) in porAgregar)
        {
            _ = await sql.EjecutarAsync(
                $"INSERT INTO tal_pertenencia (id, empresa_id, sucursal_id, orden_id, numero, clase, descripcion, retirada, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @o, @n, @c, @d, 0, {Utiles.ValoresDeCreacion})",
                cancelacion, origen.Con(("@id", identificadores.Nuevo()), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@o", ordenId), ("@n", ++numero), ("@c", clase), ("@d", descripcion)));
        }
    }
}
