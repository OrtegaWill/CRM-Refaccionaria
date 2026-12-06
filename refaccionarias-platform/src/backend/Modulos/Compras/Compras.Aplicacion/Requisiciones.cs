using System.Data.Common;
using System.Text.Json.Serialization;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Compras.Contratos;
using Plataforma.Compras.Dominio;
using Plataforma.Core.Contratos;

namespace Plataforma.Compras.Aplicacion;

public sealed record LineaDeRequisicionNueva(Guid? LineaId, Guid? ConceptoId, decimal? Cantidad, string? FechaRequerida, string? Nota);

public sealed record PeticionDeRequisicion(Guid? RequisicionId, string? Area, string? Observaciones, IReadOnlyList<LineaDeRequisicionNueva>? Lineas);

public sealed record CambioDeRequisicion(string? Area, string? Observaciones, IReadOnlyList<LineaDeRequisicionNueva>? Lineas, int? Version);

public sealed record AccionDeRequisicion(Guid? MotivoId, int? Version);

public sealed record FiltroDeRequisiciones(string? Estado, Guid? ConceptoId, DateTimeOffset? Desde, DateTimeOffset? Hasta, bool Pendientes);

/// <summary>Sin costos: una requisición nunca los lleva (SPEC-COM-002 §5.1).</summary>
public sealed record LineaDeRequisicionDto(Guid Id, Guid ConceptoId, string Codigo, string Nombre, decimal Cantidad, decimal Atendida, decimal Pendiente, string? FechaRequerida, string? Nota);

public sealed record RequisicionDto(
    Guid Id, string Folio, string? Area, string Estado, IReadOnlyList<LineaDeRequisicionDto> Lineas, PersonaDto Solicitante, DateTimeOffset CreadoEn, int Version,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Observaciones = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Motivo = null);

internal sealed record RequisicionFila(
    Guid Id, string Folio, string? Area, string? Observaciones, string? EstadoAccion, string? Motivo, string Huella, int Version, Guid CreadoPor, DateTimeOffset CreadoEn);

internal sealed record LineaDeRequisicionFila(Guid Id, int Orden, Guid ConceptoId, decimal Cantidad, DateOnly? FechaRequerida, string? Nota);

/// <summary>
/// Requisición de compra (SPEC-COM-002 §5.1, FR-COM-006, US-COM-010): alta, cambio, consulta, cancelar (quien la pidió) y rechazar (el comprador). Sin costos y sin aprobación previa (DN-04).
/// El estado se deriva de lo que atienden las órdenes (C3); la acción que la termina es lo único guardado. Repetir <c>requisicionId</c> con el mismo contenido devuelve lo guardado; con otro, 409.
/// </summary>
public sealed class AdministrarRequisiciones(
    IConexionOperacion operacion, ComandosSql sql, IConceptos conceptos, IUsuarios usuarios, IPermisos permisos, IMotivos motivos, FoliosDeCompras folios, RegistroDeCambios registro, IReloj reloj)
{
    public const string TipoDeMotivoDeCancelacion = "cancelacionRequisicion";
    public const string TipoDeMotivoDeRechazo = "rechazoRequisicion";

    private const string Seleccion =
        "SELECT id, folio, area, observaciones, estado_accion, motivo, huella, version, creado_por, creado_en FROM com_requisicion r ";

    private static RequisicionFila Mapa(DbDataReader l) =>
        new(l.GetGuid(0), l.GetString(1), Lectura.TextoONulo(l, 2), Lectura.TextoONulo(l, 3), Lectura.TextoONulo(l, 4), Lectura.TextoONulo(l, 5), l.GetString(6), l.GetInt32(7), l.GetGuid(8), ComandosSql.Fecha(l, 9));

    private async Task<bool> PuedeLeerAsync(CancellationToken ct) =>
        await permisos.TieneAsync(PermisosDeCompras.RequisicionRegistrar, ct) || await permisos.TieneAsync(PermisosDeCompras.CompraRegistrar, ct);

    /// <summary>
    /// Lo que las órdenes de compra no canceladas ya atienden, por línea de requisición (SPEC-COM-002 §5.1, IT-404): Σ cantidades de <c>com_orden_linea</c> que la citan, de órdenes que no estén
    /// <c>cancelada</c> (un borrador cuenta: ya está pedida). Atender de más no se impide; el pendiente nunca baja de cero.
    /// </summary>
    private async Task<IReadOnlyDictionary<Guid, decimal>> LoAtendidoAsync(SesionActual sesion, IReadOnlyCollection<Guid> requisicionIds, CancellationToken ct)
    {
        if (requisicionIds.Count == 0)
        {
            return new Dictionary<Guid, decimal>();
        }

        var parametros = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
        parametros.AddRange(requisicionIds.Select((id, i) => ("@r" + i, (object?)id)));
        var filas = await sql.ListarAsync(
            "SELECT ol.requisicion_linea_id, SUM(ol.cantidad) FROM com_orden_linea ol JOIN com_orden o ON o.id = ol.orden_id JOIN com_requisicion_linea rl ON rl.id = ol.requisicion_linea_id "
            + "WHERE ol.empresa_id = @e AND ol.sucursal_id = @s AND o.empresa_id = @e AND o.sucursal_id = @s AND rl.empresa_id = @e AND rl.sucursal_id = @s AND o.estado <> 'cancelada' AND rl.requisicion_id IN ("
            + Utiles.Parametros("@r", requisicionIds.Count) + ") GROUP BY ol.requisicion_linea_id",
            l => (Linea: l.GetGuid(0), Cantidad: l.GetDecimal(1)), ct, [.. parametros]);
        return filas.ToDictionary(f => f.Linea, f => f.Cantidad);
    }

    // ---- lecturas ----

    private async Task<IReadOnlyList<RequisicionDto>> ComoDtosAsync(SesionActual sesion, IReadOnlyList<RequisicionFila> filas, CancellationToken ct)
    {
        if (filas.Count == 0)
        {
            return [];
        }

        var ids = filas.Select(f => f.Id).ToList();
        var parametros = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
        parametros.AddRange(ids.Select((id, i) => ("@r" + i, (object?)id)));
        var lineas = await sql.ListarAsync(
            "SELECT requisicion_id, id, orden, concepto_id, cantidad, fecha_requerida, nota FROM com_requisicion_linea WHERE empresa_id = @e AND sucursal_id = @s AND requisicion_id IN ("
            + Utiles.Parametros("@r", ids.Count) + ") ORDER BY requisicion_id, orden",
            l => (RequisicionId: l.GetGuid(0), Linea: new LineaDeRequisicionFila(l.GetGuid(1), l.GetInt32(2), l.GetGuid(3), l.GetDecimal(4), l.IsDBNull(5) ? null : DateOnly.FromDateTime(l.GetDateTime(5)), Lectura.TextoONulo(l, 6))), ct,
            [.. parametros]);
        var atendido = await LoAtendidoAsync(sesion, ids, ct);
        var nombres = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, [.. lineas.Select(l => l.Linea.ConceptoId).Distinct()], ct);
        var personas = await usuarios.ObtenerAsync(filas.Select(f => f.CreadoPor).Distinct(), ct);
        return
        [
            .. filas.Select(f =>
            {
                var propias = lineas.Where(l => l.RequisicionId == f.Id && nombres.ContainsKey(l.Linea.ConceptoId)).Select(l => l.Linea).ToList();
                var dtos = propias.Select(l =>
                {
                    var c = nombres[l.ConceptoId];
                    var a = atendido.GetValueOrDefault(l.Id);
                    return new LineaDeRequisicionDto(
                        l.Id, l.ConceptoId, c.Codigo, c.Nombre, l.Cantidad, a, ReglasDeRequisicion.Pendiente(l.Cantidad, a), l.FechaRequerida?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), l.Nota);
                }).ToList();
                var estado = ReglasDeRequisicion.EstadoDerivado(f.EstadoAccion, [.. propias.Select(l => (l.Cantidad, atendido.GetValueOrDefault(l.Id)))]);
                return new RequisicionDto(f.Id, f.Folio, f.Area, estado, dtos, Utiles.Persona(personas, f.CreadoPor), f.CreadoEn, f.Version, f.Observaciones, f.Motivo);
            }),
        ];
    }

    private async Task<Resultado<RequisicionDto>> CargarAsync(SesionActual sesion, Guid id, CancellationToken ct)
    {
        var f = await sql.PrimeroAsync(Seleccion + "WHERE r.id = @id AND r.empresa_id = @e AND r.sucursal_id = @s", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return f is null ? Resultado.Fallo<RequisicionDto>(ErroresCompras.NoExiste()) : Resultado.Correcto((await ComoDtosAsync(sesion, [f], ct)).Single());
    }

    public async Task<Resultado<RequisicionDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return !await PuedeLeerAsync(ct) ? Resultado.Fallo<RequisicionDto>(ErroresCompras.PermisoDenegado()) : await CargarAsync(sesion, id, ct);
    }

    public async Task<Resultado<PaginaDeDatos<RequisicionDto>>> ListarAsync(SesionActual sesion, FiltroDeRequisiciones filtro, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        if (!await PuedeLeerAsync(ct))
        {
            return Resultado.Fallo<PaginaDeDatos<RequisicionDto>>(ErroresCompras.PermisoDenegado());
        }

        if (filtro.Estado is not null and not (ReglasDeRequisicion.Registrada or ReglasDeRequisicion.EnAtencion or ReglasDeRequisicion.Atendida or ReglasDeRequisicion.Cancelada or ReglasDeRequisicion.Rechazada))
        {
            return Resultado.Fallo<PaginaDeDatos<RequisicionDto>>(ErroresCompras.DatoInvalido("estado", "Estado no válido."));
        }

        var where = " WHERE r.empresa_id = @e AND r.sucursal_id = @s";
        var parametros = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };

        // Lo atendido de cada línea, en SQL: las órdenes no canceladas que la citan (el mismo criterio que LoAtendidoAsync). Atendida: ninguna línea con pendiente; en atención: algo atendido sin estar atendida.
        const string Atendido =
            "COALESCE((SELECT SUM(ol.cantidad) FROM com_orden_linea ol JOIN com_orden o ON o.id = ol.orden_id WHERE ol.requisicion_linea_id = x.id AND o.estado <> 'cancelada' AND o.empresa_id = @e AND o.sucursal_id = @s), 0)";
        const string ConPendiente = "EXISTS (SELECT 1 FROM com_requisicion_linea x WHERE x.requisicion_id = r.id AND x.cantidad > " + Atendido + ")";
        const string ConAtendido = "EXISTS (SELECT 1 FROM com_requisicion_linea x WHERE x.requisicion_id = r.id AND " + Atendido + " > 0)";
        switch (filtro.Estado)
        {
            case ReglasDeRequisicion.Cancelada or ReglasDeRequisicion.Rechazada:
                where += " AND r.estado_accion = @est";
                parametros.Add(("@est", filtro.Estado));
                break;
            case ReglasDeRequisicion.Registrada:
                where += " AND r.estado_accion IS NULL AND NOT " + ConAtendido;
                break;
            case ReglasDeRequisicion.EnAtencion:
                where += " AND r.estado_accion IS NULL AND " + ConAtendido + " AND " + ConPendiente;
                break;
            case ReglasDeRequisicion.Atendida:
                where += " AND r.estado_accion IS NULL AND NOT " + ConPendiente;
                break;
        }

        if (filtro.Pendientes)
        {
            where += " AND r.estado_accion IS NULL AND " + ConPendiente;
        }

        if (filtro.ConceptoId is { } con)
        {
            where += " AND EXISTS (SELECT 1 FROM com_requisicion_linea x WHERE x.requisicion_id = r.id AND x.concepto_id = @con)";
            parametros.Add(("@con", con));
        }

        if (filtro.Desde is { } a)
        {
            where += " AND r.creado_en >= @desde";
            parametros.Add(("@desde", Utiles.Truncar(a)));
        }

        if (filtro.Hasta is { } b)
        {
            where += " AND r.creado_en <= @hasta";
            parametros.Add(("@hasta", Utiles.Truncar(b)));
        }

        var p = parametros.ToArray();
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM com_requisicion r" + where, ct, p);
        var ids = await sql.ListarAsync("SELECT r.id FROM com_requisicion r" + where + " ORDER BY r.creado_en DESC, r.id DESC LIMIT @n OFFSET @o", l => l.GetGuid(0), ct, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        IReadOnlyList<RequisicionFila> filas = [];
        if (ids.Count > 0)
        {
            var delaPagina = await sql.ListarAsync(
                Seleccion + "WHERE r.empresa_id = @e AND r.sucursal_id = @s AND r.id IN (" + Utiles.Parametros("@i", ids.Count) + ")", Mapa, ct,
                [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), .. ids.Select((id, i) => ("@i" + i, (object?)id))]);
            var porId = delaPagina.ToDictionary(f => f.Id);
            filas = [.. ids.Where(porId.ContainsKey).Select(id => porId[id])];
        }

        return Resultado.Correcto(new PaginaDeDatos<RequisicionDto>(await ComoDtosAsync(sesion, filas, ct), pagina.Pagina, pagina.Tamano, total));
    }

    // ---- validación ----

    private sealed record LineaValida(Guid Id, Guid ConceptoId, decimal Cantidad, DateOnly? FechaRequerida, string? Nota);

    private static DateOnly? Fecha(string campo, string? texto, List<DetalleError> errores)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        var inicio = texto.Trim().Length >= 10 ? texto.Trim()[..10] : texto.Trim();
        if (DateOnly.TryParseExact(inicio, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var f))
        {
            return f;
        }

        errores.Add(new DetalleError(campo, "Debe ser una fecha en formato AAAA-MM-DD."));
        return null;
    }

    private async Task<(IReadOnlyList<LineaValida>? Lineas, ErrorRegla? Error)> ValidarLineasAsync(SesionActual sesion, IReadOnlyList<LineaDeRequisicionNueva>? datos, List<DetalleError> errores, CancellationToken ct)
    {
        if (datos is not { Count: > 0 })
        {
            return (null, errores.Count > 0 ? ErroresCompras.DatosInvalidos(errores) : ErroresCompras.RequisicionSinLineas());
        }

        var lineas = new List<LineaValida>();
        for (var i = 0; i < datos.Count; i++)
        {
            var l = datos[i];
            var id = Validacion.Identificador($"lineas[{i}].lineaId", l.LineaId, errores);
            var concepto = Validacion.Identificador($"lineas[{i}].conceptoId", l.ConceptoId, errores);
            var cantidad = Validacion.CantidadPositiva($"lineas[{i}].cantidad", l.Cantidad, errores);
            var fecha = Fecha($"lineas[{i}].fechaRequerida", l.FechaRequerida, errores);
            var nota = Validacion.TextoOpcional($"lineas[{i}].nota", l.Nota, 300, errores);
            lineas.Add(new LineaValida(id, concepto, cantidad, fecha, nota));
        }

        if (lineas.Where(l => l.Id != Guid.Empty).GroupBy(l => l.Id).Any(g => g.Count() > 1))
        {
            errores.Add(new DetalleError("lineas", "Hay un lineaId repetido."));
        }

        if (errores.Count > 0)
        {
            return (null, ErroresCompras.DatosInvalidos(errores));
        }

        var resumenes = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, [.. lineas.Select(l => l.ConceptoId).Distinct()], ct);
        for (var i = 0; i < lineas.Count; i++)
        {
            if (!resumenes.TryGetValue(lineas[i].ConceptoId, out var c))
            {
                return (null, ErroresCompras.DatoInvalido($"lineas[{i}].conceptoId", "El concepto no existe."));
            }

            if (c.Estado != "activo")
            {
                return (null, ErroresCompras.ConceptoInactivo());
            }

            if (!c.ManejaExistencias)
            {
                return (null, ErroresCompras.SinExistencias());
            }
        }

        return (lineas, null);
    }

    private async Task<ErrorRegla?> InsertarLineasAsync(SesionActual sesion, Guid requisicionId, IReadOnlyList<LineaValida> lineas, DateTimeOffset ahora, CancellationToken ct)
    {
        for (var i = 0; i < lineas.Count; i++)
        {
            var l = lineas[i];
            try
            {
                _ = await sql.EjecutarAsync(
                    "INSERT INTO com_requisicion_linea (id, empresa_id, sucursal_id, requisicion_id, orden, concepto_id, cantidad, fecha_requerida, nota, creado_en) VALUES (@id, @e, @s, @r, @o, @k, @q, @f, @n, @ahora)",
                    ct, ("@id", l.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@r", requisicionId), ("@o", i + 1), ("@k", l.ConceptoId), ("@q", l.Cantidad),
                    ("@f", l.FechaRequerida?.ToDateTime(TimeOnly.MinValue)), ("@n", l.Nota), ("@ahora", ahora));
            }
            catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
            {
                return ErroresCompras.LineaYaUsada($"lineas[{i}].lineaId");
            }
        }

        return null;
    }

    private static string HuellaDe(Guid? id, string? area, string? observaciones, IReadOnlyList<LineaDeRequisicionNueva>? lineas) =>
        Utiles.Huella(
            "requisicion|" + id + "|" + (area?.Trim() ?? string.Empty) + "|" + (observaciones?.Trim() ?? string.Empty) + "|"
            + string.Join(';', (lineas ?? []).Select(l => $"{l.LineaId}:{l.ConceptoId}:{(l.Cantidad is { } c ? Utiles.Texto(c) : "-")}:{l.FechaRequerida?.Trim()}:{l.Nota?.Trim()}")));

    private static object CuerpoDeEvento(Guid id, string folio, string? area, string? observaciones, string estado, int version, IReadOnlyList<LineaValida> lineas, string? motivo = null) =>
        new
        {
            requisicionId = id,
            folio,
            area,
            observaciones,
            estado,
            motivo,
            version,
            lineas = lineas.Select(l => new { lineaId = l.Id, conceptoId = l.ConceptoId, cantidad = l.Cantidad, fechaRequerida = l.FechaRequerida?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), nota = l.Nota }),
        };

    private static Dictionary<string, object?> ValoresDe(string? area, string? observaciones, IReadOnlyList<LineaValida> lineas) =>
        new()
        {
            ["area"] = area,
            ["observaciones"] = observaciones,
            ["lineas"] = lineas.Select(l => new Dictionary<string, object?> { ["lineaId"] = l.Id, ["conceptoId"] = l.ConceptoId, ["cantidad"] = l.Cantidad, ["fechaRequerida"] = l.FechaRequerida?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), ["nota"] = l.Nota }).ToList(),
        };

    private async Task<IReadOnlyList<LineaValida>> LineasActualesAsync(SesionActual sesion, Guid id, CancellationToken ct) =>
        await sql.ListarAsync(
            "SELECT id, concepto_id, cantidad, fecha_requerida, nota FROM com_requisicion_linea WHERE requisicion_id = @r AND empresa_id = @e AND sucursal_id = @s ORDER BY orden",
            l => new LineaValida(l.GetGuid(0), l.GetGuid(1), l.GetDecimal(2), l.IsDBNull(3) ? null : DateOnly.FromDateTime(l.GetDateTime(3)), Lectura.TextoONulo(l, 4)), ct,
            ("@r", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));

    // ---- alta ----

    public Task<Resultado<RequisicionDto>> CrearAsync(SesionActual sesion, PeticionDeRequisicion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                var errores = new List<DetalleError>();
                var id = Validacion.Identificador("requisicionId", datos.RequisicionId, errores);
                var area = Validacion.TextoOpcional("area", datos.Area, 100, errores);
                var observaciones = Validacion.Observaciones("observaciones", datos.Observaciones, 1000, errores);
                var huella = HuellaDe(datos.RequisicionId, datos.Area, datos.Observaciones, datos.Lineas);

                if (id != Guid.Empty)
                {
                    var existente = await sql.PrimeroAsync(
                        "SELECT id, huella FROM com_requisicion WHERE id = @id AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", l => new HuellaDeFila(l.GetGuid(0), l.GetString(1)), ct,
                        ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                    if (existente is not null)
                    {
                        return existente.Huella != huella ? Resultado.Fallo<RequisicionDto>(ErroresCompras.RequisicionYaRegistrada(id)) : await CargarAsync(sesion, id, ct);
                    }
                }

                var (lineas, falloDeLineas) = await ValidarLineasAsync(sesion, datos.Lineas, errores, ct);
                if (falloDeLineas is not null)
                {
                    return Resultado.Fallo<RequisicionDto>(falloDeLineas);
                }

                var folio = await folios.SiguienteAsync(sesion.SucursalId, FoliosDeCompras.Requisicion, ct);
                if (!folio.EsCorrecto)
                {
                    return Resultado.Fallo<RequisicionDto>(folio.Error!);
                }

                var actor = Actor.De(sesion);
                var ahora = Utiles.Truncar(reloj.Ahora);
                try
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO com_requisicion (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, area, observaciones, huella, " + Utiles.ColumnasDeCreacion
                        + ") VALUES (@id, @e, @s, @fs, @fn, @folio, @a, @obs, @h, " + Utiles.ValoresDeCreacion + ")",
                        ct,
                        Utiles.Origen(actor, ahora).Con(
                            ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@fs", folio.Valor.Prefijo), ("@fn", folio.Valor.Numero), ("@folio", folio.Valor.Texto), ("@a", area), ("@obs", observaciones), ("@h", huella)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<RequisicionDto>(new ErrorRegla(Reintento.CodigoReintentable, "Otra operación registró la misma requisición a la vez: vuelva a enviarla."));
                }

                if (await InsertarLineasAsync(sesion, id, lineas!, ahora, ct) is { } lineaUsada)
                {
                    return Resultado.Fallo<RequisicionDto>(lineaUsada);
                }

                await registro.BitacoraAsync("com_requisicion", id, "registrar", null, new Dictionary<string, object?> { ["folio"] = folio.Valor.Texto }.Concat(ValoresDe(area, observaciones, lineas!)).ToDictionary(k => k.Key, k => k.Value), ct);
                await registro.EventoAsync(actor, EventosDeCompras.RequisicionRegistrada, CuerpoDeEvento(id, folio.Valor.Texto, area, observaciones, ReglasDeRequisicion.Registrada, 1, lineas!), ct);
                return await CargarAsync(sesion, id, ct);
            },
            cancelacion);
    }

    // ---- cambio ----

    public Task<Resultado<RequisicionDto>> CambiarAsync(SesionActual sesion, Guid id, CambioDeRequisicion datos, IReadOnlySet<string> campos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(campos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                var errores = new List<DetalleError>();
                if (datos.Version is null)
                {
                    errores.Add(new DetalleError("version", "Es obligatoria."));
                }

                if (campos.Contains("lineas") && datos.Lineas is null)
                {
                    errores.Add(new DetalleError("lineas", "No puede ser nulo."));
                }

                var actual = await sql.PrimeroAsync(Seleccion + "WHERE r.id = @id AND r.empresa_id = @e AND r.sucursal_id = @s FOR UPDATE", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                if (actual is null)
                {
                    return Resultado.Fallo<RequisicionDto>(ErroresCompras.NoExiste());
                }

                var area = campos.Contains("area") ? Validacion.TextoOpcional("area", datos.Area, 100, errores) : actual.Area;
                var observaciones = campos.Contains("observaciones") ? Validacion.Observaciones("observaciones", datos.Observaciones, 1000, errores) : actual.Observaciones;
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<RequisicionDto>(ErroresCompras.DatosInvalidos(errores));
                }

                if (actual.Version != datos.Version)
                {
                    return Resultado.Fallo<RequisicionDto>(ErroresCompras.VersionObsoleta());
                }

                var anteriores = await LineasActualesAsync(sesion, id, ct);
                var estado = ReglasDeRequisicion.EstadoDerivado(actual.EstadoAccion, [.. anteriores.Select(l => (l.Cantidad, 0m))]);
                var atendido = await LoAtendidoAsync(sesion, [id], ct);
                if (atendido.Count > 0)
                {
                    estado = ReglasDeRequisicion.EstadoDerivado(actual.EstadoAccion, [.. anteriores.Select(l => (l.Cantidad, atendido.GetValueOrDefault(l.Id)))]);
                }

                if (!ReglasDeRequisicion.AdmiteAccion(estado))
                {
                    return Resultado.Fallo<RequisicionDto>(ErroresCompras.RequisicionEstadoNoValido(estado));
                }

                IReadOnlyList<LineaValida> lineas = anteriores;
                if (campos.Contains("lineas"))
                {
                    var (validas, falloDeLineas) = await ValidarLineasAsync(sesion, datos.Lineas, errores, ct);
                    if (falloDeLineas is not null)
                    {
                        return Resultado.Fallo<RequisicionDto>(falloDeLineas);
                    }

                    lineas = validas!;
                }

                var actor = Actor.De(sesion);
                var ahora = Utiles.Truncar(reloj.Ahora);
                _ = await sql.EjecutarAsync(
                    "UPDATE com_requisicion SET area = @a, observaciones = @obs, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", ct,
                    Utiles.Origen(actor, ahora).Con(("@a", area), ("@obs", observaciones), ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
                if (campos.Contains("lineas"))
                {
                    // Sin atender ninguna otra tabla apunta a las líneas: se reemplazan completas.
                    _ = await sql.EjecutarAsync("DELETE FROM com_requisicion_linea WHERE requisicion_id = @r AND empresa_id = @e AND sucursal_id = @s", ct, ("@r", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                    if (await InsertarLineasAsync(sesion, id, lineas, ahora, ct) is { } lineaUsada)
                    {
                        return Resultado.Fallo<RequisicionDto>(lineaUsada);
                    }
                }

                await registro.BitacoraAsync("com_requisicion", id, "actualizar", ValoresDe(actual.Area, actual.Observaciones, anteriores), ValoresDe(area, observaciones, lineas), ct);
                await registro.EventoAsync(actor, EventosDeCompras.RequisicionActualizada, CuerpoDeEvento(id, actual.Folio, area, observaciones, ReglasDeRequisicion.Registrada, actual.Version + 1, lineas), ct);
                return await CargarAsync(sesion, id, ct);
            },
            cancelacion);
    }

    // ---- cancelar y rechazar ----

    public Task<Resultado<RequisicionDto>> CancelarAsync(SesionActual sesion, Guid id, AccionDeRequisicion datos, CancellationToken cancelacion) =>
        TerminarAsync(sesion, id, datos, ReglasDeRequisicion.Cancelada, cancelacion);

    public Task<Resultado<RequisicionDto>> RechazarAsync(SesionActual sesion, Guid id, AccionDeRequisicion datos, CancellationToken cancelacion) =>
        TerminarAsync(sesion, id, datos, ReglasDeRequisicion.Rechazada, cancelacion);

    private Task<Resultado<RequisicionDto>> TerminarAsync(SesionActual sesion, Guid id, AccionDeRequisicion datos, string nuevo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                var tipo = nuevo == ReglasDeRequisicion.Cancelada ? TipoDeMotivoDeCancelacion : TipoDeMotivoDeRechazo;
                var errores = new List<DetalleError>();
                var motivoId = Validacion.Identificador("motivoId", datos.MotivoId, errores);
                if (motivoId != Guid.Empty && !await motivos.ExisteActivoDeTipoAsync(sesion.EmpresaId, motivoId, tipo, ct))
                {
                    errores.Add(new DetalleError("motivoId", $"No es un motivo activo del tipo {tipo} del catálogo."));
                }

                if (datos.Version is null)
                {
                    errores.Add(new DetalleError("version", "Es obligatoria."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<RequisicionDto>(ErroresCompras.DatosInvalidos(errores));
                }

                var actual = await sql.PrimeroAsync(Seleccion + "WHERE r.id = @id AND r.empresa_id = @e AND r.sucursal_id = @s FOR UPDATE", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                if (actual is null)
                {
                    return Resultado.Fallo<RequisicionDto>(ErroresCompras.NoExiste());
                }

                if (actual.Version != datos.Version)
                {
                    return Resultado.Fallo<RequisicionDto>(ErroresCompras.VersionObsoleta());
                }

                var anteriores = await LineasActualesAsync(sesion, id, ct);
                var atendido = await LoAtendidoAsync(sesion, [id], ct);
                var estado = ReglasDeRequisicion.EstadoDerivado(actual.EstadoAccion, [.. anteriores.Select(l => (l.Cantidad, atendido.GetValueOrDefault(l.Id)))]);
                if (!ReglasDeRequisicion.AdmiteAccion(estado))
                {
                    return Resultado.Fallo<RequisicionDto>(ErroresCompras.RequisicionEstadoNoValido(estado));
                }

                var descripcion = await motivos.DescripcionAsync(sesion.EmpresaId, motivoId, ct);
                var actor = Actor.De(sesion);
                var ahora = Utiles.Truncar(reloj.Ahora);
                _ = await sql.EjecutarAsync(
                    "UPDATE com_requisicion SET estado_accion = @est, motivo_id = @mid, motivo = @mot, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", ct,
                    Utiles.Origen(actor, ahora).Con(("@est", nuevo), ("@mid", motivoId), ("@mot", descripcion), ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
                var accion = nuevo == ReglasDeRequisicion.Cancelada ? "cancelar" : "rechazar";
                await registro.BitacoraAsync(
                    "com_requisicion", id, accion, new Dictionary<string, object?> { ["estado"] = estado },
                    new Dictionary<string, object?> { ["estado"] = nuevo, ["motivoId"] = motivoId, ["motivo"] = descripcion, ["folio"] = actual.Folio }, ct);
                await registro.EventoAsync(
                    actor, nuevo == ReglasDeRequisicion.Cancelada ? EventosDeCompras.RequisicionCancelada : EventosDeCompras.RequisicionRechazada,
                    CuerpoDeEvento(id, actual.Folio, actual.Area, actual.Observaciones, nuevo, actual.Version + 1, anteriores, descripcion), ct);
                return await CargarAsync(sesion, id, ct);
            },
            cancelacion);
    }
}
