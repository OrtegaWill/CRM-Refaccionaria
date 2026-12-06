using System.Data.Common;
using System.Globalization;
using System.Text.Json.Serialization;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Compras.Contratos;
using Plataforma.Compras.Dominio;
using Plataforma.Core.Contratos;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Compras.Aplicacion;

public sealed record LineaDeCotizacionNueva(Guid? LineaId, Guid? ConceptoId, decimal? Cantidad, decimal? CostoUnitario, Guid? RequisicionLineaId);

public sealed record PeticionDeCotizacion(
    Guid? CotizacionId, Guid? ProveedorId, Guid? RequisicionId, string? ReferenciaProveedor, string? Fecha, string? VigenteHasta, int? PlazoEntregaDias, IReadOnlyList<LineaDeCotizacionNueva>? Lineas);

public sealed record AccionDeCotizacion(int? Version);

public sealed record FiltroDeCotizaciones(Guid? ProveedorId, Guid? RequisicionId, Guid? ConceptoId, bool Vigentes);

/// <summary>El costo solo sale con <c>cat.costo.consultar</c>: sin él el campo se omite.</summary>
public sealed record LineaDeCotizacionDto(
    Guid Id, Guid ConceptoId, string Codigo, string Nombre, decimal Cantidad, Guid? RequisicionLineaId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CostoUnitario = null);

public sealed record CotizacionDto(
    Guid Id, ProveedorDto Proveedor, Guid? RequisicionId, string? ReferenciaProveedor, string Fecha, string? VigenteHasta, int? PlazoEntregaDias, string Moneda, bool Descartada, bool Vencida,
    IReadOnlyList<LineaDeCotizacionDto> Lineas, PersonaDto Registro, DateTimeOffset CreadoEn, int Version);

/// <summary>Un renglón de la comparación: una línea de una cotización. <c>MenorCosto</c> y <c>MenorPlazo</c> solo marcan; el sistema no elige (DN-05).</summary>
public sealed record RenglonDeComparacionDto(
    Guid ConceptoId, string Codigo, string Nombre, ProveedorDto Proveedor, Guid CotizacionId, decimal CostoUnitario, int? PlazoEntregaDias, string? VigenteHasta, bool MenorCosto, bool MenorPlazo);

public sealed record ComparacionDto(IReadOnlyList<RenglonDeComparacionDto> Renglones, IReadOnlyList<RenglonDeComparacionDto> Vencidas);

internal sealed record CotizacionFila(
    Guid Id, Guid ProveedorId, Guid? RequisicionId, string? Referencia, DateOnly Fecha, DateOnly? VigenteHasta, int? Plazo, string Moneda, bool Descartada, string Huella, int Version, Guid CreadoPor, DateTimeOffset CreadoEn);

/// <summary>
/// Cotización de proveedor y su comparación (SPEC-COM-002 §5.2, FR-COM-007, US-COM-011; DN-05). Costos sin impuestos y solo MXN (DN-23). No se edita: se descarta y se registra otra.
/// Todo exige <c>com.compra.registrar</c> (la ruta) y <c>cat.costo.consultar</c> (aquí), salvo descartar, que solo pide el primero y no devuelve costos sin el segundo. Repetir
/// <c>cotizacionId</c> con el mismo contenido devuelve lo guardado; con otro, 409. «Hoy» para vencer una cotización es la fecha local de la sucursal.
/// </summary>
public sealed class AdministrarCotizaciones(
    IConexionOperacion operacion, ComandosSql sql, IConceptos conceptos, ITerceros terceros, IUsuarios usuarios, IPermisos permisos, IZonaDeLaSucursal zona, RegistroDeCambios registro, IReloj reloj)
{
    private const string Seleccion =
        "SELECT id, proveedor_id, requisicion_id, referencia_proveedor, fecha, vigente_hasta, plazo_entrega_dias, moneda, descartada, huella, version, creado_por, creado_en FROM com_cotizacion_proveedor c ";

    private static DateOnly Dia(DbDataReader l, int i) => DateOnly.FromDateTime(l.GetDateTime(i));

    private static CotizacionFila Mapa(DbDataReader l) =>
        new(
            l.GetGuid(0), l.GetGuid(1), Lectura.GuidONulo(l, 2), Lectura.TextoONulo(l, 3), Dia(l, 4), l.IsDBNull(5) ? null : Dia(l, 5), l.IsDBNull(6) ? null : l.GetInt32(6), l.GetString(7),
            l.GetBoolean(8), l.GetString(9), l.GetInt32(10), l.GetGuid(11), ComandosSql.Fecha(l, 12));

    private static string Texto(DateOnly? f) => f?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty;

    private async Task<bool> PuedeVerCostoAsync(CancellationToken ct) => await permisos.TieneAsync(PermisosDeCatalogo.CostoConsultar, ct);

    /// <summary>Escribir un costo exige <c>cat.costo.consultar</c>: la ruta lo comprueba antes de leer el cuerpo, para que quien no lo tiene reciba 403 y no 400.</summary>
    public async Task<ErrorRegla?> ExigirCostoAsync(CancellationToken ct) => await PuedeVerCostoAsync(ct) ? null : ErroresCompras.PermisoDenegado();

    private async Task<DateOnly> HoyAsync(CancellationToken ct) => await zona.FechaLocalAsync(reloj.Ahora, ct);

    // ---- lecturas ----

    private async Task<IReadOnlyList<CotizacionDto>> ComoDtosAsync(SesionActual sesion, IReadOnlyList<CotizacionFila> filas, bool verCosto, CancellationToken ct)
    {
        if (filas.Count == 0)
        {
            return [];
        }

        var ids = filas.Select(f => f.Id).ToList();
        var parametros = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
        parametros.AddRange(ids.Select((id, i) => ("@c" + i, (object?)id)));
        var lineas = await sql.ListarAsync(
            "SELECT cotizacion_id, id, concepto_id, cantidad, costo_unitario, requisicion_linea_id FROM com_cotizacion_proveedor_linea WHERE empresa_id = @e AND sucursal_id = @s AND cotizacion_id IN ("
            + Utiles.Parametros("@c", ids.Count) + ") ORDER BY cotizacion_id, orden",
            l => (CotizacionId: l.GetGuid(0), Id: l.GetGuid(1), ConceptoId: l.GetGuid(2), Cantidad: l.GetDecimal(3), Costo: l.GetDecimal(4), Requisicion: Lectura.GuidONulo(l, 5)), ct, [.. parametros]);
        var nombres = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, [.. lineas.Select(l => l.ConceptoId).Distinct()], ct);
        var personas = await usuarios.ObtenerAsync(filas.Select(f => f.CreadoPor).Distinct(), ct);
        var proveedores = new Dictionary<Guid, ProveedorDto>();
        foreach (var id in filas.Select(f => f.ProveedorId).Distinct())
        {
            proveedores[id] = new ProveedorDto(id, (await terceros.ObtenerAsync(sesion.EmpresaId, id, ct))?.Nombre ?? string.Empty);
        }

        var hoy = await HoyAsync(ct);
        return
        [
            .. filas.Select(f => new CotizacionDto(
                f.Id, proveedores[f.ProveedorId], f.RequisicionId, f.Referencia, Texto(f.Fecha), f.VigenteHasta is { } v ? Texto(v) : null, f.Plazo, f.Moneda, f.Descartada, ReglasDeCotizacion.EstaVencida(f.VigenteHasta, hoy),
                [.. lineas.Where(l => l.CotizacionId == f.Id && nombres.ContainsKey(l.ConceptoId)).Select(l => new LineaDeCotizacionDto(
                    l.Id, l.ConceptoId, nombres[l.ConceptoId].Codigo, nombres[l.ConceptoId].Nombre, l.Cantidad, l.Requisicion, verCosto ? l.Costo : null))],
                Utiles.Persona(personas, f.CreadoPor), f.CreadoEn, f.Version)),
        ];
    }

    private async Task<Resultado<CotizacionDto>> CargarAsync(SesionActual sesion, Guid id, bool verCosto, CancellationToken ct)
    {
        var f = await sql.PrimeroAsync(Seleccion + "WHERE c.id = @id AND c.empresa_id = @e AND c.sucursal_id = @s", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return f is null ? Resultado.Fallo<CotizacionDto>(ErroresCompras.NoExiste()) : Resultado.Correcto((await ComoDtosAsync(sesion, [f], verCosto, ct)).Single());
    }

    public async Task<Resultado<CotizacionDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return !await PuedeVerCostoAsync(ct) ? Resultado.Fallo<CotizacionDto>(ErroresCompras.PermisoDenegado()) : await CargarAsync(sesion, id, true, ct);
    }

    public async Task<Resultado<PaginaDeDatos<CotizacionDto>>> ListarAsync(SesionActual sesion, FiltroDeCotizaciones filtro, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        if (!await PuedeVerCostoAsync(ct))
        {
            return Resultado.Fallo<PaginaDeDatos<CotizacionDto>>(ErroresCompras.PermisoDenegado());
        }

        var where = " WHERE c.empresa_id = @e AND c.sucursal_id = @s";
        var parametros = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
        if (filtro.ProveedorId is { } prov)
        {
            where += " AND c.proveedor_id = @prov";
            parametros.Add(("@prov", prov));
        }

        if (filtro.RequisicionId is { } req)
        {
            where += " AND c.requisicion_id = @req";
            parametros.Add(("@req", req));
        }

        if (filtro.ConceptoId is { } con)
        {
            where += " AND EXISTS (SELECT 1 FROM com_cotizacion_proveedor_linea x WHERE x.cotizacion_id = c.id AND x.concepto_id = @con)";
            parametros.Add(("@con", con));
        }

        if (filtro.Vigentes)
        {
            where += " AND c.descartada = 0 AND (c.vigente_hasta IS NULL OR c.vigente_hasta >= @hoy)";
            parametros.Add(("@hoy", (await HoyAsync(ct)).ToDateTime(TimeOnly.MinValue)));
        }

        var p = parametros.ToArray();
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM com_cotizacion_proveedor c" + where, ct, p);
        var ids = await sql.ListarAsync("SELECT c.id FROM com_cotizacion_proveedor c" + where + " ORDER BY c.creado_en DESC, c.id DESC LIMIT @n OFFSET @o", l => l.GetGuid(0), ct, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        IReadOnlyList<CotizacionFila> filas = [];
        if (ids.Count > 0)
        {
            var delaPagina = await sql.ListarAsync(
                Seleccion + "WHERE c.empresa_id = @e AND c.sucursal_id = @s AND c.id IN (" + Utiles.Parametros("@i", ids.Count) + ")", Mapa, ct,
                [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), .. ids.Select((id, i) => ("@i" + i, (object?)id))]);
            var porId = delaPagina.ToDictionary(f => f.Id);
            filas = [.. ids.Where(porId.ContainsKey).Select(id => porId[id])];
        }

        return Resultado.Correcto(new PaginaDeDatos<CotizacionDto>(await ComoDtosAsync(sesion, filas, true, ct), pagina.Pagina, pagina.Tamano, total));
    }

    /// <summary>
    /// Comparación por requisición o por concepto (al menos uno; con los dos, ambos filtros). Un renglón por línea de cotización no descartada y vigente, agrupados por concepto con el menor costo
    /// primero; las vencidas van aparte y sin marcas. Solo marca: no elige (DN-05).
    /// </summary>
    public async Task<Resultado<ComparacionDto>> CompararAsync(SesionActual sesion, Guid? requisicionId, Guid? conceptoId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (!await PuedeVerCostoAsync(ct))
        {
            return Resultado.Fallo<ComparacionDto>(ErroresCompras.PermisoDenegado());
        }

        if (requisicionId is null && conceptoId is null)
        {
            return Resultado.Fallo<ComparacionDto>(ErroresCompras.DatoInvalido("requisicionId", "Indique requisicionId o conceptoId."));
        }

        if (requisicionId is { } r && await sql.ContarAsync("SELECT COUNT(*) FROM com_requisicion WHERE id = @r AND empresa_id = @e AND sucursal_id = @s", ct, ("@r", r), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) == 0)
        {
            return Resultado.Fallo<ComparacionDto>(ErroresCompras.NoExiste());
        }

        var where = " WHERE c.empresa_id = @e AND c.sucursal_id = @s AND c.descartada = 0";
        var parametros = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
        if (requisicionId is { } req)
        {
            where += " AND c.requisicion_id = @req";
            parametros.Add(("@req", req));
        }

        if (conceptoId is { } con)
        {
            where += " AND l.concepto_id = @con";
            parametros.Add(("@con", con));
        }

        var filas = await sql.ListarAsync(
            "SELECT c.id, c.proveedor_id, c.plazo_entrega_dias, c.vigente_hasta, l.concepto_id, l.costo_unitario FROM com_cotizacion_proveedor c JOIN com_cotizacion_proveedor_linea l ON l.cotizacion_id = c.id"
            + where + " ORDER BY l.concepto_id, l.costo_unitario, c.creado_en, c.id, l.orden",
            l => (CotizacionId: l.GetGuid(0), ProveedorId: l.GetGuid(1), Plazo: l.IsDBNull(2) ? (int?)null : l.GetInt32(2), Vigente: l.IsDBNull(3) ? (DateOnly?)null : Dia(l, 3), ConceptoId: l.GetGuid(4), Costo: l.GetDecimal(5)), ct,
            [.. parametros]);
        var hoy = await HoyAsync(ct);
        var nombres = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, [.. filas.Select(f => f.ConceptoId).Distinct()], ct);
        var proveedores = new Dictionary<Guid, ProveedorDto>();
        foreach (var id in filas.Select(f => f.ProveedorId).Distinct())
        {
            proveedores[id] = new ProveedorDto(id, (await terceros.ObtenerAsync(sesion.EmpresaId, id, ct))?.Nombre ?? string.Empty);
        }

        var renglones = new List<RenglonDeComparacionDto>();
        var vencidas = new List<RenglonDeComparacionDto>();
        foreach (var grupo in filas.Where(f => nombres.ContainsKey(f.ConceptoId)).GroupBy(f => f.ConceptoId))
        {
            var c = nombres[grupo.Key];
            var vigentes = grupo.Where(f => !ReglasDeCotizacion.EstaVencida(f.Vigente, hoy)).ToList();
            var marcas = ReglasDeCotizacion.Marcar([.. vigentes.Select(f => (f.Costo, f.Plazo))]);
            for (var i = 0; i < vigentes.Count; i++)
            {
                var f = vigentes[i];
                renglones.Add(new RenglonDeComparacionDto(f.ConceptoId, c.Codigo, c.Nombre, proveedores[f.ProveedorId], f.CotizacionId, f.Costo, f.Plazo, f.Vigente is { } v ? Texto(v) : null, marcas[i].MenorCosto, marcas[i].MenorPlazo));
            }

            vencidas.AddRange(grupo.Where(f => ReglasDeCotizacion.EstaVencida(f.Vigente, hoy))
                .Select(f => new RenglonDeComparacionDto(f.ConceptoId, c.Codigo, c.Nombre, proveedores[f.ProveedorId], f.CotizacionId, f.Costo, f.Plazo, Texto(f.Vigente), false, false)));
        }

        return Resultado.Correcto(new ComparacionDto(renglones, vencidas));
    }

    // ---- validación ----

    private sealed record LineaValida(Guid Id, Guid ConceptoId, decimal Cantidad, decimal Costo, Guid? RequisicionLineaId);

    private static DateOnly? Fecha(string campo, string? texto, List<DetalleError> errores)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        var inicio = texto.Trim().Length >= 10 ? texto.Trim()[..10] : texto.Trim();
        if (DateOnly.TryParseExact(inicio, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f))
        {
            return f;
        }

        errores.Add(new DetalleError(campo, "Debe ser una fecha en formato AAAA-MM-DD."));
        return null;
    }

    private async Task<ErrorRegla?> ValidarProveedorAsync(SesionActual sesion, Guid proveedorId, CancellationToken ct)
    {
        var t = await terceros.ObtenerAsync(sesion.EmpresaId, proveedorId, ct);
        return t is null || t.Estado != "activo" || !t.Roles.Contains("proveedor") ? ErroresCompras.ProveedorNoValido() : t.BloqueadoCompras ? ErroresCompras.ProveedorBloqueado() : null;
    }

    private async Task<(IReadOnlyList<LineaValida>? Lineas, ErrorRegla? Error)> ValidarLineasAsync(
        SesionActual sesion, Guid? requisicionId, IReadOnlyList<LineaDeCotizacionNueva>? datos, List<DetalleError> errores, CancellationToken ct)
    {
        if (datos is not { Count: > 0 })
        {
            errores.Add(new DetalleError("lineas", "Se necesita al menos una línea."));
            return (null, ErroresCompras.DatosInvalidos(errores));
        }

        var lineas = new List<LineaValida>();
        for (var i = 0; i < datos.Count; i++)
        {
            var l = datos[i];
            var id = Validacion.Identificador($"lineas[{i}].lineaId", l.LineaId, errores);
            var concepto = Validacion.Identificador($"lineas[{i}].conceptoId", l.ConceptoId, errores);
            var cantidad = Validacion.CantidadPositiva($"lineas[{i}].cantidad", l.Cantidad, errores);
            var costo = Validacion.Costo($"lineas[{i}].costoUnitario", l.CostoUnitario, errores);
            lineas.Add(new LineaValida(id, concepto, cantidad, costo, l.RequisicionLineaId));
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
        }

        // Una línea de requisición citada debe existir en la requisición indicada, de esta sucursal y del mismo concepto.
        var citadas = lineas.Where(l => l.RequisicionLineaId is not null).ToList();
        if (citadas.Count > 0)
        {
            if (requisicionId is not { } req)
            {
                return (null, ErroresCompras.DatoInvalido("requisicionId", "Es obligatorio cuando una línea cita una línea de requisición."));
            }

            var propias = (await sql.ListarAsync(
                "SELECT id, concepto_id FROM com_requisicion_linea WHERE requisicion_id = @r AND empresa_id = @e AND sucursal_id = @s", l => (Id: l.GetGuid(0), Concepto: l.GetGuid(1)), ct,
                ("@r", req), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId))).ToDictionary(x => x.Id, x => x.Concepto);
            for (var i = 0; i < lineas.Count; i++)
            {
                if (lineas[i].RequisicionLineaId is { } rl && (!propias.TryGetValue(rl, out var concepto) || concepto != lineas[i].ConceptoId))
                {
                    return (null, ErroresCompras.DatoInvalido($"lineas[{i}].requisicionLineaId", "No es una línea de esa requisición para el mismo concepto."));
                }
            }
        }

        return (lineas, null);
    }

    private static string HuellaDe(PeticionDeCotizacion d) =>
        Utiles.Huella(
            "cotizacion|" + d.CotizacionId + "|" + d.ProveedorId + "|" + d.RequisicionId + "|" + (d.ReferenciaProveedor?.Trim() ?? string.Empty) + "|" + d.Fecha?.Trim() + "|" + d.VigenteHasta?.Trim() + "|"
            + (d.PlazoEntregaDias?.ToString(CultureInfo.InvariantCulture) ?? "-") + "|"
            + string.Join(';', (d.Lineas ?? []).Select(l => $"{l.LineaId}:{l.ConceptoId}:{(l.Cantidad is { } c ? Utiles.Texto(c) : "-")}:{(l.CostoUnitario is { } k ? Utiles.Texto(k) : "-")}:{l.RequisicionLineaId}")));

    private static Dictionary<string, object?> ValoresDe(IReadOnlyList<LineaValida> lineas) =>
        new()
        {
            ["lineas"] = lineas.Select(l => new Dictionary<string, object?>
            {
                ["lineaId"] = l.Id,
                ["conceptoId"] = l.ConceptoId,
                ["cantidad"] = l.Cantidad,
                [CamposDeCostoEnBitacora.CostoUnitario] = l.Costo,
                ["requisicionLineaId"] = l.RequisicionLineaId,
            }).ToList(),
        };

    // ---- alta ----

    public Task<Resultado<CotizacionDto>> CrearAsync(SesionActual sesion, PeticionDeCotizacion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                // Escribir un costo exige cat.costo.consultar (antes que todo, también para repetir una petición).
                if (!await PuedeVerCostoAsync(ct))
                {
                    return Resultado.Fallo<CotizacionDto>(ErroresCompras.PermisoDenegado());
                }

                var errores = new List<DetalleError>();
                var id = Validacion.Identificador("cotizacionId", datos.CotizacionId, errores);
                var proveedorId = Validacion.Identificador("proveedorId", datos.ProveedorId, errores);
                var referencia = Validacion.TextoOpcional("referenciaProveedor", datos.ReferenciaProveedor, 60, errores);
                var fecha = Fecha("fecha", datos.Fecha, errores);
                if (fecha is null && errores.All(e => e.Campo != "fecha"))
                {
                    errores.Add(new DetalleError("fecha", "Es obligatoria."));
                }

                var vigenteHasta = Fecha("vigenteHasta", datos.VigenteHasta, errores);
                if (datos.PlazoEntregaDias is < 0)
                {
                    errores.Add(new DetalleError("plazoEntregaDias", "No puede ser negativo."));
                }

                var huella = HuellaDe(datos);
                if (id != Guid.Empty)
                {
                    var existente = await sql.PrimeroAsync(
                        "SELECT id, huella FROM com_cotizacion_proveedor WHERE id = @id AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", l => new HuellaDeFila(l.GetGuid(0), l.GetString(1)), ct,
                        ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                    if (existente is not null)
                    {
                        return existente.Huella != huella ? Resultado.Fallo<CotizacionDto>(ErroresCompras.CotizacionYaRegistrada(id)) : await CargarAsync(sesion, id, true, ct);
                    }
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<CotizacionDto>(ErroresCompras.DatosInvalidos(errores));
                }

                if (await ValidarProveedorAsync(sesion, proveedorId, ct) is { } falloProveedor)
                {
                    return Resultado.Fallo<CotizacionDto>(falloProveedor);
                }

                if (datos.RequisicionId is { } r && await sql.ContarAsync("SELECT COUNT(*) FROM com_requisicion WHERE id = @r AND empresa_id = @e AND sucursal_id = @s", ct, ("@r", r), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) == 0)
                {
                    return Resultado.Fallo<CotizacionDto>(ErroresCompras.DatoInvalido("requisicionId", "La requisición no existe en esta sucursal."));
                }

                var (lineas, falloDeLineas) = await ValidarLineasAsync(sesion, datos.RequisicionId, datos.Lineas, errores, ct);
                if (falloDeLineas is not null)
                {
                    return Resultado.Fallo<CotizacionDto>(falloDeLineas);
                }

                var actor = Actor.De(sesion);
                var ahora = Utiles.Truncar(reloj.Ahora);
                try
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO com_cotizacion_proveedor (id, empresa_id, sucursal_id, proveedor_id, requisicion_id, referencia_proveedor, fecha, vigente_hasta, plazo_entrega_dias, moneda, huella, " + Utiles.ColumnasDeCreacion
                        + ") VALUES (@id, @e, @s, @prov, @req, @ref, @fecha, @vig, @plazo, 'MXN', @h, " + Utiles.ValoresDeCreacion + ")",
                        ct,
                        Utiles.Origen(actor, ahora).Con(
                            ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@prov", proveedorId), ("@req", datos.RequisicionId), ("@ref", referencia), ("@fecha", fecha!.Value.ToDateTime(TimeOnly.MinValue)),
                            ("@vig", vigenteHasta?.ToDateTime(TimeOnly.MinValue)), ("@plazo", datos.PlazoEntregaDias), ("@h", huella)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<CotizacionDto>(new ErrorRegla(Reintento.CodigoReintentable, "Otra operación registró la misma cotización a la vez: vuelva a enviarla."));
                }

                for (var i = 0; i < lineas!.Count; i++)
                {
                    var l = lineas[i];
                    try
                    {
                        _ = await sql.EjecutarAsync(
                            "INSERT INTO com_cotizacion_proveedor_linea (id, empresa_id, sucursal_id, cotizacion_id, orden, concepto_id, cantidad, costo_unitario, requisicion_linea_id, creado_en) VALUES (@id, @e, @s, @c, @o, @k, @q, @costo, @rl, @ahora)",
                            ct, ("@id", l.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@c", id), ("@o", i + 1), ("@k", l.ConceptoId), ("@q", l.Cantidad), ("@costo", l.Costo), ("@rl", l.RequisicionLineaId), ("@ahora", ahora));
                    }
                    catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                    {
                        return Resultado.Fallo<CotizacionDto>(ErroresCompras.LineaYaUsada($"lineas[{i}].lineaId"));
                    }
                }

                var nuevos = new Dictionary<string, object?>
                {
                    ["proveedorId"] = proveedorId,
                    ["requisicionId"] = datos.RequisicionId,
                    ["referenciaProveedor"] = referencia,
                    ["fecha"] = Texto(fecha),
                    ["vigenteHasta"] = vigenteHasta is null ? null : Texto(vigenteHasta),
                    ["plazoEntregaDias"] = datos.PlazoEntregaDias,
                };
                foreach (var par in ValoresDe(lineas))
                {
                    nuevos[par.Key] = par.Value;
                }

                await registro.BitacoraAsync("com_cotizacion_proveedor", id, "registrar", null, nuevos, ct);
                await registro.EventoAsync(
                    actor, EventosDeCompras.CotizacionProveedorRegistrada,
                    new
                    {
                        cotizacionId = id,
                        proveedorId,
                        requisicionId = datos.RequisicionId,
                        referenciaProveedor = referencia,
                        fecha = Texto(fecha),
                        vigenteHasta = vigenteHasta is null ? null : Texto(vigenteHasta),
                        plazoEntregaDias = datos.PlazoEntregaDias,
                        moneda = "MXN",
                        version = 1,
                        lineas = lineas.Select(l => new { lineaId = l.Id, conceptoId = l.ConceptoId, cantidad = l.Cantidad, costoUnitario = l.Costo, requisicionLineaId = l.RequisicionLineaId }),
                    }, ct);
                return await CargarAsync(sesion, id, true, ct);
            },
            cancelacion);
    }

    // ---- descartar ----

    public Task<Resultado<CotizacionDto>> DescartarAsync(SesionActual sesion, Guid id, AccionDeCotizacion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                if (datos.Version is null)
                {
                    return Resultado.Fallo<CotizacionDto>(ErroresCompras.DatoInvalido("version", "Es obligatoria."));
                }

                var actual = await sql.PrimeroAsync(Seleccion + "WHERE c.id = @id AND c.empresa_id = @e AND c.sucursal_id = @s FOR UPDATE", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                if (actual is null)
                {
                    return Resultado.Fallo<CotizacionDto>(ErroresCompras.NoExiste());
                }

                if (actual.Version != datos.Version)
                {
                    return Resultado.Fallo<CotizacionDto>(ErroresCompras.VersionObsoleta());
                }

                if (actual.Descartada)
                {
                    return Resultado.Fallo<CotizacionDto>(ErroresCompras.CotizacionEstadoNoValido("descartada"));
                }

                var actor = Actor.De(sesion);
                var ahora = Utiles.Truncar(reloj.Ahora);
                _ = await sql.EjecutarAsync(
                    "UPDATE com_cotizacion_proveedor SET descartada = 1, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", ct,
                    Utiles.Origen(actor, ahora).Con(("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
                await registro.BitacoraAsync("com_cotizacion_proveedor", id, "descartar", new Dictionary<string, object?> { ["descartada"] = false }, new Dictionary<string, object?> { ["descartada"] = true }, ct);
                await registro.EventoAsync(
                    actor, EventosDeCompras.CotizacionProveedorDescartada, new { cotizacionId = id, proveedorId = actual.ProveedorId, requisicionId = actual.RequisicionId, descartada = true, version = actual.Version + 1 }, ct);
                return await CargarAsync(sesion, id, await PuedeVerCostoAsync(ct), ct);
            },
            cancelacion);
    }
}
