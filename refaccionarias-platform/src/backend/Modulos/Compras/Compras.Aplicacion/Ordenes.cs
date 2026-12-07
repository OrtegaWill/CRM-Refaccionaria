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
using Plataforma.Inventarios.Contratos;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Compras.Aplicacion;

public sealed record LineaDeOrdenNueva(Guid? LineaId, Guid? ConceptoId, decimal? Cantidad, decimal? CostoUnitario, Guid? RequisicionLineaId, Guid? CotizacionLineaId);

public sealed record PeticionDeOrden(
    Guid? OrdenId, Guid? ProveedorId, Guid? CotizacionId, Guid? AlmacenId, string? FechaEntregaEsperada, string? Observaciones, IReadOnlyList<LineaDeOrdenNueva>? Lineas);

public sealed record CambioDeOrden(
    Guid? ProveedorId, Guid? CotizacionId, Guid? AlmacenId, string? FechaEntregaEsperada, string? Observaciones, IReadOnlyList<LineaDeOrdenNueva>? Lineas, int? Version);

/// <summary><see cref="AutorizacionId"/> es la de la solicitud que otra persona resolvió, cuando la confirmación pasó del límite de quien confirma (428).</summary>
public sealed record ConfirmacionDeOrden(int? Version, Guid? AutorizacionId);

public sealed record EnvioDeOrden(int? Version);

/// <summary>Cancelar y cerrar piden un motivo del catálogo de CORE (<c>cancelacionOrden</c> y <c>cierreOrden</c>; ninguno se siembra, DN-07).</summary>
public sealed record AccionDeOrden(Guid? MotivoId, int? Version);

public sealed record FiltroDeOrdenes(string? Estado, Guid? ProveedorId, string? Folio, Guid? RequisicionId, DateTimeOffset? Desde, DateTimeOffset? Hasta);

/// <summary>El costo y el importe solo salen con <c>cat.costo.consultar</c>: sin él el campo se omite.</summary>
public sealed record LineaDeOrdenDto(
    Guid Id, Guid ConceptoId, string Codigo, string Nombre, UnidadDto Unidad, decimal Cantidad, decimal Recibida, decimal Pendiente, Guid? RequisicionLineaId, Guid? CotizacionLineaId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CostoUnitario = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Importe = null);

/// <summary>Quién autorizó la orden y cuándo. <c>Id</c> es la autorización de CORE; nulo cuando el importe cupo en el límite de quien la confirmó.</summary>
public sealed record AutorizacionDeOrdenDto(Guid? Id, PersonaDto AutorizadoPor, DateTimeOffset Fecha);

public sealed record OrdenDto(
    Guid Id, string Folio, string Estado, string? EstadoRecepcion, ProveedorDto Proveedor, Guid? CotizacionId, Guid? AlmacenId, string? FechaEntregaEsperada, string? Observaciones, string Moneda,
    IReadOnlyList<LineaDeOrdenDto> Lineas, AutorizacionDeOrdenDto? Autorizacion, Guid? CompraId, string? CompraFolio, string? Motivo, int Version, PersonaDto CreadoPor, DateTimeOffset CreadoEn,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? ImporteTotal = null);

internal sealed record OrdenFila(
    Guid Id, string Folio, string FolioSerie, long FolioNumero, Guid ProveedorId, Guid? CotizacionId, Guid? AlmacenId, DateOnly? FechaEntregaEsperada, string? Observaciones, decimal ImporteTotal, string Moneda,
    string Estado, Guid? AutorizacionId, string? HuellaAutorizada, Guid? AutorizadoPor, DateTimeOffset? AutorizadoEn, Guid? CompraId, string? Motivo, string Huella, int Version, Guid CreadoPor, DateTimeOffset CreadoEn);

internal sealed record LineaDeOrdenFila(Guid Id, int Orden, Guid ConceptoId, decimal Cantidad, decimal Costo, decimal Importe, Guid? RequisicionLineaId, Guid? CotizacionLineaId);

/// <summary>
/// Orden de compra (SPEC-COM-002 §5.3, FR-COM-008, BR-COM-004, US-COM-012 y 016): alta en <c>borrador</c>, cambio, confirmar (con el límite del usuario en <c>com.compra.autorizar</c> y, si se pasa, 428),
/// enviar (crea la compra), cancelar y cerrar. Costos sin impuestos y solo MXN (DN-03, DN-23). La orden NO mueve inventario: la recepción es la de SPEC-COM-001 contra la compra que nace al enviar.
/// Escribir o ver un costo exige <c>cat.costo.consultar</c>. Repetir <c>ordenId</c> con el mismo contenido devuelve lo guardado; con otro, 409. Orden de bloqueos: la orden, luego su compra.
/// </summary>
public sealed class AdministrarOrdenes(
    IConexionOperacion operacion, ComandosSql sql, IConceptos conceptos, ITerceros terceros, IUsuarios usuarios, IPermisos permisos, IMotivos motivos, IAutorizaciones autorizaciones, FoliosDeCompras folios,
    AdministrarCompras compras, IIntegracionOpcional<IAlmacenes> almacenesDeInv, RegistroDeCambios registro, IGeneradorIdentificador identificadores, IReloj reloj)
{
    public const string TipoDeMotivoDeCancelacion = "cancelacionOrden";
    public const string TipoDeMotivoDeCierre = "cierreOrden";
    public const string DocumentoDeAutorizacion = "com.orden";

    private const string Moneda = "MXN";

    private const string Seleccion =
        "SELECT id, folio, folio_serie, folio_numero, proveedor_id, cotizacion_id, almacen_id, fecha_entrega_esperada, observaciones, importe_total, moneda, estado, autorizacion_id, huella_autorizada, autorizado_por, "
        + "autorizado_en, compra_id, motivo, huella, version, creado_por, creado_en FROM com_orden o ";

    private static OrdenFila Mapa(DbDataReader l) =>
        new(
            l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetInt64(3), l.GetGuid(4), Lectura.GuidONulo(l, 5), Lectura.GuidONulo(l, 6), l.IsDBNull(7) ? null : DateOnly.FromDateTime(l.GetDateTime(7)), Lectura.TextoONulo(l, 8),
            l.GetDecimal(9), l.GetString(10), l.GetString(11), Lectura.GuidONulo(l, 12), Lectura.TextoONulo(l, 13), Lectura.GuidONulo(l, 14), l.IsDBNull(15) ? null : ComandosSql.Fecha(l, 15), Lectura.GuidONulo(l, 16),
            Lectura.TextoONulo(l, 17), l.GetString(18), l.GetInt32(19), l.GetGuid(20), ComandosSql.Fecha(l, 21));

    private static string? Texto(DateOnly? f) => f?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private async Task<bool> PuedeVerCostoAsync(CancellationToken ct) => await permisos.TieneAsync(PermisosDeCatalogo.CostoConsultar, ct);

    /// <summary>Escribir un costo o ver el importe que se autoriza exige <c>cat.costo.consultar</c>: la ruta lo comprueba antes de leer el cuerpo, para que quien no lo tiene reciba 403 y no 400.</summary>
    public async Task<ErrorRegla?> ExigirCostoAsync(CancellationToken ct) => await PuedeVerCostoAsync(ct) ? null : ErroresCompras.PermisoDenegado();

    // ---- lecturas ----

    private async Task<IReadOnlyList<OrdenDto>> ComoDtosAsync(SesionActual sesion, IReadOnlyList<OrdenFila> filas, bool verCosto, CancellationToken ct)
    {
        if (filas.Count == 0)
        {
            return [];
        }

        var ids = filas.Select(f => f.Id).ToList();
        var parametros = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
        parametros.AddRange(ids.Select((id, i) => ("@o" + i, (object?)id)));
        var lineas = await sql.ListarAsync(
            "SELECT orden_id, id, orden, concepto_id, cantidad, costo_unitario, importe, requisicion_linea_id, cotizacion_linea_id FROM com_orden_linea WHERE empresa_id = @e AND sucursal_id = @s AND orden_id IN ("
            + Utiles.Parametros("@o", ids.Count) + ") ORDER BY orden_id, orden",
            l => (OrdenId: l.GetGuid(0), Linea: new LineaDeOrdenFila(l.GetGuid(1), l.GetInt32(2), l.GetGuid(3), l.GetDecimal(4), l.GetDecimal(5), l.GetDecimal(6), Lectura.GuidONulo(l, 7), Lectura.GuidONulo(l, 8))), ct,
            [.. parametros]);

        // La compra de cada orden enviada: su folio, su estado y lo recibido por línea (la línea de la compra tiene el mismo número de orden que la de la orden).
        var deCompra = filas.Where(f => f.CompraId is not null).Select(f => f.CompraId!.Value).ToList();
        var compraPorId = new Dictionary<Guid, (string Folio, string Estado)>();
        var recibido = new Dictionary<(Guid Compra, int Orden), decimal>();
        if (deCompra.Count > 0)
        {
            var pc = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
            pc.AddRange(deCompra.Select((id, i) => ("@c" + i, (object?)id)));
            foreach (var c in await sql.ListarAsync(
                "SELECT id, folio, estado FROM com_compra WHERE empresa_id = @e AND sucursal_id = @s AND id IN (" + Utiles.Parametros("@c", deCompra.Count) + ")", l => (Id: l.GetGuid(0), Folio: l.GetString(1), Estado: l.GetString(2)), ct, [.. pc]))
            {
                compraPorId[c.Id] = (c.Folio, c.Estado);
            }

            foreach (var r in await sql.ListarAsync(
                "SELECT cl.compra_id, cl.orden, COALESCE(SUM(rl.cantidad_recibida), 0) FROM com_recepcion_linea rl JOIN com_compra_linea cl ON cl.id = rl.compra_linea_id WHERE rl.empresa_id = @e AND rl.sucursal_id = @s AND cl.compra_id IN ("
                + Utiles.Parametros("@c", deCompra.Count) + ") GROUP BY cl.compra_id, cl.orden", l => (Compra: l.GetGuid(0), Orden: l.GetInt32(1), Recibida: l.GetDecimal(2)), ct, [.. pc]))
            {
                recibido[(r.Compra, r.Orden)] = r.Recibida;
            }
        }

        var nombres = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, [.. lineas.Select(l => l.Linea.ConceptoId).Distinct()], ct);
        var personas = await usuarios.ObtenerAsync([.. filas.Select(f => f.CreadoPor).Concat(filas.Where(f => f.AutorizadoPor is not null).Select(f => f.AutorizadoPor!.Value)).Distinct()], ct);
        var proveedores = new Dictionary<Guid, ProveedorDto>();
        foreach (var id in filas.Select(f => f.ProveedorId).Distinct())
        {
            proveedores[id] = new ProveedorDto(id, (await terceros.ObtenerAsync(sesion.EmpresaId, id, ct))?.Nombre ?? string.Empty);
        }

        return
        [
            .. filas.Select(f =>
            {
                var compra = f.CompraId is { } cid && compraPorId.TryGetValue(cid, out var c) ? c : ((string Folio, string Estado)?)null;
                return new OrdenDto(
                    f.Id, f.Folio, f.Estado, f.Estado is ReglasDeOrden.Enviada or ReglasDeOrden.Cerrada && compra is { } cc ? ReglasDeOrden.EstadoDeRecepcion(cc.Estado) : null, proveedores[f.ProveedorId], f.CotizacionId, f.AlmacenId,
                    Texto(f.FechaEntregaEsperada), f.Observaciones, f.Moneda,
                    [.. lineas.Where(l => l.OrdenId == f.Id && nombres.ContainsKey(l.Linea.ConceptoId)).Select(l =>
                    {
                        var n = nombres[l.Linea.ConceptoId];
                        var r = f.CompraId is { } k ? recibido.GetValueOrDefault((k, l.Linea.Orden)) : 0m;
                        return new LineaDeOrdenDto(
                            l.Linea.Id, l.Linea.ConceptoId, n.Codigo, n.Nombre, new UnidadDto(n.UnidadMedidaId, n.UnidadClave, n.UnidadNombre), l.Linea.Cantidad, r, ReglasDeCompra.Pendiente(l.Linea.Cantidad, r),
                            l.Linea.RequisicionLineaId, l.Linea.CotizacionLineaId, verCosto ? l.Linea.Costo : null, verCosto ? l.Linea.Importe : null);
                    })],
                    f.AutorizadoPor is { } quien && f.AutorizadoEn is { } cuando ? new AutorizacionDeOrdenDto(f.AutorizacionId, Utiles.Persona(personas, quien), cuando) : null,
                    f.CompraId, compra?.Folio, f.Motivo, f.Version, Utiles.Persona(personas, f.CreadoPor), f.CreadoEn, verCosto ? f.ImporteTotal : null);
            }),
        ];
    }

    private async Task<Resultado<OrdenDto>> CargarAsync(SesionActual sesion, Guid id, CancellationToken ct)
    {
        var f = await sql.PrimeroAsync(Seleccion + "WHERE o.id = @id AND o.empresa_id = @e AND o.sucursal_id = @s", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return f is null ? Resultado.Fallo<OrdenDto>(ErroresCompras.NoExiste()) : Resultado.Correcto((await ComoDtosAsync(sesion, [f], await PuedeVerCostoAsync(ct), ct)).Single());
    }

    public async Task<Resultado<OrdenDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return await CargarAsync(sesion, id, ct);
    }

    public async Task<Resultado<PaginaDeDatos<OrdenDto>>> ListarAsync(SesionActual sesion, FiltroDeOrdenes filtro, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        if (filtro.Estado is not null and not (ReglasDeOrden.Borrador or ReglasDeOrden.Autorizada or ReglasDeOrden.Enviada or ReglasDeOrden.Cancelada or ReglasDeOrden.Cerrada))
        {
            return Resultado.Fallo<PaginaDeDatos<OrdenDto>>(ErroresCompras.DatoInvalido("estado", "Estado no válido."));
        }

        var where = " WHERE o.empresa_id = @e AND o.sucursal_id = @s";
        var parametros = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
        void Condicion(string texto, string nombre, object? valor)
        {
            where += " AND " + texto;
            parametros.Add((nombre, valor));
        }

        if (filtro.Estado is not null)
        {
            Condicion("o.estado = @est", "@est", filtro.Estado);
        }

        if (filtro.ProveedorId is { } prov)
        {
            Condicion("o.proveedor_id = @prov", "@prov", prov);
        }

        if (filtro.Folio is not null)
        {
            Condicion("o.folio = @folio", "@folio", filtro.Folio);
        }

        if (filtro.RequisicionId is { } req)
        {
            Condicion(
                "EXISTS (SELECT 1 FROM com_orden_linea x JOIN com_requisicion_linea rl ON rl.id = x.requisicion_linea_id WHERE x.orden_id = o.id AND rl.requisicion_id = @req AND rl.empresa_id = @e AND rl.sucursal_id = @s)",
                "@req", req);
        }

        if (filtro.Desde is { } a)
        {
            Condicion("o.creado_en >= @desde", "@desde", Utiles.Truncar(a));
        }

        if (filtro.Hasta is { } b)
        {
            Condicion("o.creado_en <= @hasta", "@hasta", Utiles.Truncar(b));
        }

        var p = parametros.ToArray();
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM com_orden o" + where, ct, p);
        var ids = await sql.ListarAsync("SELECT o.id FROM com_orden o" + where + " ORDER BY o.creado_en DESC, o.id DESC LIMIT @n OFFSET @o", l => l.GetGuid(0), ct, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        IReadOnlyList<OrdenFila> filas = [];
        if (ids.Count > 0)
        {
            var delaPagina = await sql.ListarAsync(
                Seleccion + "WHERE o.empresa_id = @e AND o.sucursal_id = @s AND o.id IN (" + Utiles.Parametros("@i", ids.Count) + ")", Mapa, ct,
                [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), .. ids.Select((id, i) => ("@i" + i, (object?)id))]);
            var porId = delaPagina.ToDictionary(f => f.Id);
            filas = [.. ids.Where(porId.ContainsKey).Select(id => porId[id])];
        }

        return Resultado.Correcto(new PaginaDeDatos<OrdenDto>(await ComoDtosAsync(sesion, filas, await PuedeVerCostoAsync(ct), ct), pagina.Pagina, pagina.Tamano, total));
    }

    // ---- validación ----

    private sealed record LineaValida(Guid Id, Guid ConceptoId, decimal Cantidad, decimal Costo, Guid? RequisicionLineaId, Guid? CotizacionLineaId);

    private static LineaValida Convertir(LineaDeOrdenFila l) => new(l.Id, l.ConceptoId, l.Cantidad, l.Costo, l.RequisicionLineaId, l.CotizacionLineaId);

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

    /// <summary>El almacén de la orden, si se indica, existe, es de la sucursal y está activo. Sin INV no hay contra qué comprobarlo.</summary>
    private async Task<ErrorRegla?> ValidarAlmacenAsync(Guid? almacenId, CancellationToken ct)
    {
        if (almacenId is not { } id || await almacenesDeInv.ObtenerAsync(ct) is not { } inv)
        {
            return null;
        }

        return await inv.ObtenerAsync(id, ct) is { Activo: true } ? null : ErroresCompras.AlmacenNoValido("almacenId", "No es un almacén activo de esta sucursal.");
    }

    private async Task<ErrorRegla?> ValidarCotizacionAsync(SesionActual sesion, Guid? cotizacionId, CancellationToken ct) =>
        cotizacionId is { } c && await sql.ContarAsync("SELECT COUNT(*) FROM com_cotizacion_proveedor WHERE id = @c AND empresa_id = @e AND sucursal_id = @s", ct, ("@c", c), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) == 0
            ? ErroresCompras.DatoInvalido("cotizacionId", "La cotización no existe en esta sucursal.")
            : null;

    private async Task<(IReadOnlyList<LineaValida>? Lineas, ErrorRegla? Error)> ValidarLineasAsync(
        SesionActual sesion, Guid? cotizacionId, IReadOnlyList<LineaDeOrdenNueva>? datos, List<DetalleError> errores, CancellationToken ct)
    {
        if (datos is not { Count: > 0 })
        {
            return (null, errores.Count > 0 ? ErroresCompras.DatosInvalidos(errores) : ErroresCompras.OrdenSinLineas());
        }

        var lineas = new List<LineaValida>();
        for (var i = 0; i < datos.Count; i++)
        {
            var l = datos[i];
            var id = Validacion.Identificador($"lineas[{i}].lineaId", l.LineaId, errores);
            var concepto = Validacion.Identificador($"lineas[{i}].conceptoId", l.ConceptoId, errores);
            var cantidad = Validacion.CantidadPositiva($"lineas[{i}].cantidad", l.Cantidad, errores);
            var costo = Validacion.Costo($"lineas[{i}].costoUnitario", l.CostoUnitario, errores);
            lineas.Add(new LineaValida(id, concepto, cantidad, costo, l.RequisicionLineaId, l.CotizacionLineaId));
        }

        if (lineas.Where(l => l.Id != Guid.Empty).GroupBy(l => l.Id).Any(g => g.Count() > 1))
        {
            errores.Add(new DetalleError("lineas", "Hay un lineaId repetido."));
        }

        if (errores.Count == 0)
        {
            Validacion.Importes([.. lineas.Select(l => ReglasDeCompra.ImporteDeLinea(l.Cantidad, l.Costo))], errores);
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

        // Las líneas citadas existen en la sucursal y son del mismo concepto (SPEC-COM-002 §5.3). La de cotización, además, de la cotización indicada.
        var deRequisicion = lineas.Where(l => l.RequisicionLineaId is not null).Select(l => l.RequisicionLineaId!.Value).Distinct().ToList();
        var requisicionLineas = new Dictionary<Guid, Guid>();
        if (deRequisicion.Count > 0)
        {
            var p = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
            p.AddRange(deRequisicion.Select((id, i) => ("@r" + i, (object?)id)));
            requisicionLineas = (await sql.ListarAsync(
                "SELECT id, concepto_id FROM com_requisicion_linea WHERE empresa_id = @e AND sucursal_id = @s AND id IN (" + Utiles.Parametros("@r", deRequisicion.Count) + ")", l => (Id: l.GetGuid(0), Concepto: l.GetGuid(1)), ct, [.. p]))
                .ToDictionary(x => x.Id, x => x.Concepto);
        }

        var deCotizacion = lineas.Where(l => l.CotizacionLineaId is not null).Select(l => l.CotizacionLineaId!.Value).Distinct().ToList();
        var cotizacionLineas = new Dictionary<Guid, (Guid Concepto, Guid Cotizacion)>();
        if (deCotizacion.Count > 0)
        {
            var p = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
            p.AddRange(deCotizacion.Select((id, i) => ("@k" + i, (object?)id)));
            cotizacionLineas = (await sql.ListarAsync(
                "SELECT id, concepto_id, cotizacion_id FROM com_cotizacion_proveedor_linea WHERE empresa_id = @e AND sucursal_id = @s AND id IN (" + Utiles.Parametros("@k", deCotizacion.Count) + ")",
                l => (Id: l.GetGuid(0), Concepto: l.GetGuid(1), Cotizacion: l.GetGuid(2)), ct, [.. p])).ToDictionary(x => x.Id, x => (x.Concepto, x.Cotizacion));
        }

        for (var i = 0; i < lineas.Count; i++)
        {
            if (lineas[i].RequisicionLineaId is { } rl && (!requisicionLineas.TryGetValue(rl, out var cr) || cr != lineas[i].ConceptoId))
            {
                return (null, ErroresCompras.OrdenLineaNoValida($"lineas[{i}].requisicionLineaId", "No es una línea de requisición de esta sucursal para el mismo concepto."));
            }

            if (lineas[i].CotizacionLineaId is { } kl)
            {
                if (!cotizacionLineas.TryGetValue(kl, out var ck) || ck.Concepto != lineas[i].ConceptoId || (cotizacionId is { } cot && ck.Cotizacion != cot))
                {
                    return (null, ErroresCompras.OrdenLineaNoValida($"lineas[{i}].cotizacionLineaId", "No es una línea de la cotización indicada de esta sucursal para el mismo concepto."));
                }

                if (cotizacionId is null)
                {
                    return (null, ErroresCompras.DatoInvalido("cotizacionId", "Es obligatorio cuando una línea cita una línea de cotización."));
                }
            }
        }

        return (lineas, null);
    }

    private static string HuellaDe(PeticionDeOrden d) =>
        Utiles.Huella(
            "orden|" + d.OrdenId + "|" + d.ProveedorId + "|" + d.CotizacionId + "|" + d.AlmacenId + "|" + (d.FechaEntregaEsperada?.Trim() ?? string.Empty) + "|" + (d.Observaciones?.Trim() ?? string.Empty) + "|"
            + string.Join(';', (d.Lineas ?? []).Select(l => $"{l.LineaId}:{l.ConceptoId}:{(l.Cantidad is { } c ? Utiles.Texto(c) : "-")}:{(l.CostoUnitario is { } k ? Utiles.Texto(k) : "-")}:{l.RequisicionLineaId}:{l.CotizacionLineaId}")));

    /// <summary>
    /// Lo que respalda una autorización (BR-COM-004, RP-COM-01): la orden, su versión, el proveedor, las líneas y el importe. Cambiar cualquiera, importe incluido, es otra huella y otra autorización.
    /// </summary>
    private static string HuellaDeAutorizacion(Guid ordenId, int version, Guid proveedorId, decimal importeTotal, IReadOnlyList<LineaValida> lineas) =>
        Utiles.Huella(
            "com.orden|" + ordenId + "|" + version.ToString(CultureInfo.InvariantCulture) + "|" + proveedorId + "|" + Utiles.Texto(importeTotal) + "|"
            + string.Join(';', lineas.Select(l => $"{l.Id}:{l.ConceptoId}:{Utiles.Texto(l.Cantidad)}:{Utiles.Texto(l.Costo)}")));

    private static object CuerpoDeEvento(OrdenFila f, string estado, int version, IReadOnlyList<LineaValida> lineas, Guid? autorizacionId = null, Guid? compraId = null) =>
        new
        {
            ordenId = f.Id,
            folio = f.Folio,
            folioSerie = f.FolioSerie,
            folioNumero = f.FolioNumero,
            proveedorId = f.ProveedorId,
            cotizacionId = f.CotizacionId,
            almacenId = f.AlmacenId,
            fechaEntregaEsperada = Texto(f.FechaEntregaEsperada),
            estado,
            importeTotal = f.ImporteTotal,
            moneda = f.Moneda,
            observaciones = f.Observaciones,
            autorizacionId,
            compraId,
            version,
            creadoEn = f.CreadoEn,
            lineas = lineas.Select(l => new
            {
                lineaId = l.Id,
                conceptoId = l.ConceptoId,
                cantidad = l.Cantidad,
                costoUnitario = l.Costo,
                importe = ReglasDeCompra.ImporteDeLinea(l.Cantidad, l.Costo),
                requisicionLineaId = l.RequisicionLineaId,
                cotizacionLineaId = l.CotizacionLineaId,
            }),
        };

    /// <summary>Un lado de la bitácora (BR-CORE-003). Los nombres de los campos de costo son los de <see cref="CamposDeCostoEnBitacora"/>, que la consulta oculta sin <c>cat.costo.consultar</c>.</summary>
    private static Dictionary<string, object?> ValoresDeCambio(
        Guid proveedorId, Guid? cotizacionId, Guid? almacenId, DateOnly? fechaEntrega, string? observaciones, string estado, decimal total, IReadOnlyList<LineaValida> deEsteLado, IReadOnlyList<LineaValida> delOtro)
    {
        var otras = delOtro.ToHashSet();
        return new Dictionary<string, object?>
        {
            ["estado"] = estado,
            ["proveedorId"] = proveedorId,
            ["cotizacionId"] = cotizacionId,
            ["almacenId"] = almacenId,
            ["fechaEntregaEsperada"] = Texto(fechaEntrega),
            ["observaciones"] = observaciones,
            ["lineas"] = deEsteLado.Count,
            [CamposDeCostoEnBitacora.ImporteTotal] = total,
            ["lineasCambiadas"] = deEsteLado.Where(l => !otras.Contains(l)).Select(l => new Dictionary<string, object?>
            {
                ["lineaId"] = l.Id,
                ["conceptoId"] = l.ConceptoId,
                ["cantidad"] = l.Cantidad,
                [CamposDeCostoEnBitacora.CostoUnitario] = l.Costo,
                [CamposDeCostoEnBitacora.Importe] = ReglasDeCompra.ImporteDeLinea(l.Cantidad, l.Costo),
                ["requisicionLineaId"] = l.RequisicionLineaId,
                ["cotizacionLineaId"] = l.CotizacionLineaId,
            }).ToList(),
        };
    }

    private async Task<IReadOnlyList<LineaDeOrdenFila>> LineasAsync(SesionActual sesion, Guid ordenId, CancellationToken ct) =>
        await sql.ListarAsync(
            "SELECT id, orden, concepto_id, cantidad, costo_unitario, importe, requisicion_linea_id, cotizacion_linea_id FROM com_orden_linea WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s ORDER BY orden",
            l => new LineaDeOrdenFila(l.GetGuid(0), l.GetInt32(1), l.GetGuid(2), l.GetDecimal(3), l.GetDecimal(4), l.GetDecimal(5), Lectura.GuidONulo(l, 6), Lectura.GuidONulo(l, 7)), ct,
            ("@o", ordenId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));

    private async Task<ErrorRegla?> InsertarLineasAsync(SesionActual sesion, Guid ordenId, IReadOnlyList<LineaValida> lineas, DateTimeOffset ahora, CancellationToken ct)
    {
        for (var i = 0; i < lineas.Count; i++)
        {
            var l = lineas[i];
            try
            {
                _ = await sql.EjecutarAsync(
                    "INSERT INTO com_orden_linea (id, empresa_id, sucursal_id, orden_id, orden, concepto_id, cantidad, costo_unitario, importe, requisicion_linea_id, cotizacion_linea_id, creado_en) "
                    + "VALUES (@id, @e, @s, @o, @n, @k, @q, @cu, @i, @rl, @cl, @ahora)",
                    ct, ("@id", l.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@o", ordenId), ("@n", i + 1), ("@k", l.ConceptoId), ("@q", l.Cantidad), ("@cu", l.Costo),
                    ("@i", ReglasDeCompra.ImporteDeLinea(l.Cantidad, l.Costo)), ("@rl", l.RequisicionLineaId), ("@cl", l.CotizacionLineaId), ("@ahora", ahora));
            }
            catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
            {
                return ErroresCompras.LineaYaUsada($"lineas[{i}].lineaId");
            }
        }

        return null;
    }

    // ---- alta ----

    public Task<Resultado<OrdenDto>> CrearAsync(SesionActual sesion, PeticionDeOrden datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                if (!await PuedeVerCostoAsync(ct))
                {
                    return Resultado.Fallo<OrdenDto>(ErroresCompras.PermisoDenegado());
                }

                var errores = new List<DetalleError>();
                var id = Validacion.Identificador("ordenId", datos.OrdenId, errores);
                var proveedorId = Validacion.Identificador("proveedorId", datos.ProveedorId, errores);
                var fechaEntrega = Fecha("fechaEntregaEsperada", datos.FechaEntregaEsperada, errores);
                var observaciones = Validacion.Observaciones("observaciones", datos.Observaciones, 1000, errores);
                var huella = HuellaDe(datos);

                if (id != Guid.Empty)
                {
                    var existente = await sql.PrimeroAsync(
                        "SELECT id, huella FROM com_orden WHERE id = @id AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", l => new HuellaDeFila(l.GetGuid(0), l.GetString(1)), ct,
                        ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                    if (existente is not null)
                    {
                        return existente.Huella != huella ? Resultado.Fallo<OrdenDto>(ErroresCompras.OrdenYaRegistrada(id)) : await CargarAsync(sesion, id, ct);
                    }
                }

                var (lineas, falloDeLineas) = await ValidarLineasAsync(sesion, datos.CotizacionId, datos.Lineas, errores, ct);
                if (falloDeLineas is not null)
                {
                    return Resultado.Fallo<OrdenDto>(falloDeLineas);
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<OrdenDto>(ErroresCompras.DatosInvalidos(errores));
                }

                if (await ValidarProveedorAsync(sesion, proveedorId, ct) is { } malProveedor)
                {
                    return Resultado.Fallo<OrdenDto>(malProveedor);
                }

                if (await ValidarCotizacionAsync(sesion, datos.CotizacionId, ct) is { } malaCotizacion)
                {
                    return Resultado.Fallo<OrdenDto>(malaCotizacion);
                }

                if (await ValidarAlmacenAsync(datos.AlmacenId, ct) is { } malAlmacen)
                {
                    return Resultado.Fallo<OrdenDto>(malAlmacen);
                }

                var folio = await folios.SiguienteAsync(sesion.SucursalId, FoliosDeCompras.Orden, ct);
                if (!folio.EsCorrecto)
                {
                    return Resultado.Fallo<OrdenDto>(folio.Error!);
                }

                var actor = Actor.De(sesion);
                var ahora = Utiles.Truncar(reloj.Ahora);
                var total = lineas!.Sum(l => ReglasDeCompra.ImporteDeLinea(l.Cantidad, l.Costo));
                try
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO com_orden (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, proveedor_id, cotizacion_id, almacen_id, fecha_entrega_esperada, observaciones, importe_total, moneda, estado, huella, "
                        + Utiles.ColumnasDeCreacion + ") VALUES (@id, @e, @s, @fs, @fn, @folio, @p, @cot, @a, @fe, @obs, @t, @m, 'borrador', @h, " + Utiles.ValoresDeCreacion + ")",
                        ct,
                        Utiles.Origen(actor, ahora).Con(
                            ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@fs", folio.Valor.Prefijo), ("@fn", folio.Valor.Numero), ("@folio", folio.Valor.Texto), ("@p", proveedorId),
                            ("@cot", datos.CotizacionId), ("@a", datos.AlmacenId), ("@fe", fechaEntrega?.ToDateTime(TimeOnly.MinValue)), ("@obs", observaciones), ("@t", total), ("@m", Moneda), ("@h", huella)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<OrdenDto>(new ErrorRegla(Reintento.CodigoReintentable, "Otra operación registró la misma orden a la vez: vuelva a enviarla."));
                }

                if (await InsertarLineasAsync(sesion, id, lineas!, ahora, ct) is { } lineaUsada)
                {
                    return Resultado.Fallo<OrdenDto>(lineaUsada);
                }

                var fila = new OrdenFila(
                    id, folio.Valor.Texto, folio.Valor.Prefijo, folio.Valor.Numero, proveedorId, datos.CotizacionId, datos.AlmacenId, fechaEntrega, observaciones, total, Moneda, ReglasDeOrden.Borrador, null, null, null, null, null, null,
                    huella, 1, actor.UsuarioId, ahora);
                await registro.BitacoraAsync("com_orden", id, "registrar", null, ValoresDeCambio(proveedorId, datos.CotizacionId, datos.AlmacenId, fechaEntrega, observaciones, ReglasDeOrden.Borrador, total, lineas!, []), ct);
                await registro.EventoAsync(actor, EventosDeCompras.OrdenRegistrada, CuerpoDeEvento(fila, ReglasDeOrden.Borrador, 1, lineas!), ct);
                return await CargarAsync(sesion, id, ct);
            },
            cancelacion);
    }

    // ---- cambio ----

    public Task<Resultado<OrdenDto>> CambiarAsync(SesionActual sesion, Guid id, CambioDeOrden datos, IReadOnlySet<string> campos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(campos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                if (!await PuedeVerCostoAsync(ct))
                {
                    return Resultado.Fallo<OrdenDto>(ErroresCompras.PermisoDenegado());
                }

                var errores = new List<DetalleError>();
                if (datos.Version is null)
                {
                    errores.Add(new DetalleError("version", "Es obligatoria."));
                }

                if (campos.Contains("proveedorId") && datos.ProveedorId is null)
                {
                    errores.Add(new DetalleError("proveedorId", "No puede ser nulo."));
                }

                if (campos.Contains("lineas") && datos.Lineas is null)
                {
                    errores.Add(new DetalleError("lineas", "No puede ser nulo."));
                }

                var orden = await sql.PrimeroAsync(Seleccion + "WHERE o.id = @id AND o.empresa_id = @e AND o.sucursal_id = @s FOR UPDATE", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                if (orden is null)
                {
                    return Resultado.Fallo<OrdenDto>(ErroresCompras.NoExiste());
                }

                var proveedorId = campos.Contains("proveedorId") && datos.ProveedorId is { } pv ? Validacion.Identificador("proveedorId", pv, errores) : orden.ProveedorId;
                var cotizacionId = campos.Contains("cotizacionId") ? datos.CotizacionId : orden.CotizacionId;
                var almacenId = campos.Contains("almacenId") ? datos.AlmacenId : orden.AlmacenId;
                var fechaEntrega = campos.Contains("fechaEntregaEsperada") ? Fecha("fechaEntregaEsperada", datos.FechaEntregaEsperada, errores) : orden.FechaEntregaEsperada;
                var observaciones = campos.Contains("observaciones") ? Validacion.Observaciones("observaciones", datos.Observaciones, 1000, errores) : orden.Observaciones;
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<OrdenDto>(ErroresCompras.DatosInvalidos(errores));
                }

                if (orden.Version != datos.Version)
                {
                    return Resultado.Fallo<OrdenDto>(ErroresCompras.VersionObsoleta());
                }

                // RP-COM-03: una orden enviada, cancelada o cerrada no se edita.
                if (!ReglasDeOrden.AdmiteCambio(orden.Estado))
                {
                    return Resultado.Fallo<OrdenDto>(ErroresCompras.OrdenEstadoNoValido(orden.Estado, orden.CompraId));
                }

                var lineasActuales = (await LineasAsync(sesion, id, ct)).Select(Convertir).ToList();
                IReadOnlyList<LineaValida> lineas = lineasActuales;
                if (campos.Contains("lineas") || cotizacionId != orden.CotizacionId)
                {
                    var (validas, falloDeLineas) = await ValidarLineasAsync(sesion, cotizacionId, campos.Contains("lineas") ? datos.Lineas : [.. lineasActuales.Select(l => new LineaDeOrdenNueva(l.Id, l.ConceptoId, l.Cantidad, l.Costo, l.RequisicionLineaId, l.CotizacionLineaId))], errores, ct);
                    if (falloDeLineas is not null)
                    {
                        return Resultado.Fallo<OrdenDto>(falloDeLineas);
                    }

                    lineas = validas!;
                }

                if (proveedorId != orden.ProveedorId && await ValidarProveedorAsync(sesion, proveedorId, ct) is { } malProveedor)
                {
                    return Resultado.Fallo<OrdenDto>(malProveedor);
                }

                if (cotizacionId != orden.CotizacionId && await ValidarCotizacionAsync(sesion, cotizacionId, ct) is { } malaCotizacion)
                {
                    return Resultado.Fallo<OrdenDto>(malaCotizacion);
                }

                // Solo el almacén que cambia: uno ya guardado que se desactivó después no impide editar lo demás.
                if (almacenId != orden.AlmacenId && await ValidarAlmacenAsync(almacenId, ct) is { } malAlmacen)
                {
                    return Resultado.Fallo<OrdenDto>(malAlmacen);
                }

                var actor = Actor.De(sesion);
                var ahora = Utiles.Truncar(reloj.Ahora);
                var total = lineas.Sum(l => ReglasDeCompra.ImporteDeLinea(l.Cantidad, l.Costo));

                // RP-COM-02: una orden autorizada que cambia vuelve a borrador y pierde la autorización (la solicitud de CORE ya se consumió y no sirve para otra huella).
                _ = await sql.EjecutarAsync(
                    "UPDATE com_orden SET proveedor_id = @p, cotizacion_id = @cot, almacen_id = @a, fecha_entrega_esperada = @fe, observaciones = @obs, importe_total = @t, estado = 'borrador', autorizacion_id = NULL, huella_autorizada = NULL, "
                    + "autorizado_por = NULL, autorizado_en = NULL, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", ct,
                    Utiles.Origen(actor, ahora).Con(
                        ("@p", proveedorId), ("@cot", cotizacionId), ("@a", almacenId), ("@fe", fechaEntrega?.ToDateTime(TimeOnly.MinValue)), ("@obs", observaciones), ("@t", total), ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
                if (campos.Contains("lineas"))
                {
                    // Sin enviar ninguna otra tabla apunta a las líneas: se reemplazan completas.
                    _ = await sql.EjecutarAsync("DELETE FROM com_orden_linea WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s", ct, ("@o", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                    if (await InsertarLineasAsync(sesion, id, lineas, ahora, ct) is { } lineaUsada)
                    {
                        return Resultado.Fallo<OrdenDto>(lineaUsada);
                    }
                }

                await registro.BitacoraAsync(
                    "com_orden", id, "actualizar",
                    ValoresDeCambio(orden.ProveedorId, orden.CotizacionId, orden.AlmacenId, orden.FechaEntregaEsperada, orden.Observaciones, orden.Estado, orden.ImporteTotal, lineasActuales, lineas),
                    ValoresDeCambio(proveedorId, cotizacionId, almacenId, fechaEntrega, observaciones, ReglasDeOrden.Borrador, total, lineas, lineasActuales), ct);
                var fila = orden with { ProveedorId = proveedorId, CotizacionId = cotizacionId, AlmacenId = almacenId, FechaEntregaEsperada = fechaEntrega, Observaciones = observaciones, ImporteTotal = total };
                await registro.EventoAsync(actor, EventosDeCompras.OrdenActualizada, CuerpoDeEvento(fila, ReglasDeOrden.Borrador, orden.Version + 1, lineas), ct);
                return await CargarAsync(sesion, id, ct);
            },
            cancelacion);
    }

    // ---- confirmar (BR-COM-004) ----

    public Task<Resultado<OrdenDto>> ConfirmarAsync(SesionActual sesion, Guid id, ConfirmacionDeOrden datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                // El 428 lleva el importe de la orden: quien no puede ver costos no confirma.
                if (!await PuedeVerCostoAsync(ct))
                {
                    return Resultado.Fallo<OrdenDto>(ErroresCompras.PermisoDenegado());
                }

                if (datos.Version is null)
                {
                    return Resultado.Fallo<OrdenDto>(ErroresCompras.DatoInvalido("version", "Es obligatoria."));
                }

                var orden = await sql.PrimeroAsync(Seleccion + "WHERE o.id = @id AND o.empresa_id = @e AND o.sucursal_id = @s FOR UPDATE", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                if (orden is null)
                {
                    return Resultado.Fallo<OrdenDto>(ErroresCompras.NoExiste());
                }

                if (orden.Version != datos.Version)
                {
                    return Resultado.Fallo<OrdenDto>(ErroresCompras.VersionObsoleta());
                }

                if (orden.Estado != ReglasDeOrden.Borrador)
                {
                    return Resultado.Fallo<OrdenDto>(ErroresCompras.OrdenEstadoNoValido(orden.Estado, orden.CompraId));
                }

                if (await ValidarProveedorAsync(sesion, orden.ProveedorId, ct) is { } malProveedor)
                {
                    return Resultado.Fallo<OrdenDto>(malProveedor);
                }

                var lineas = (await LineasAsync(sesion, id, ct)).Select(Convertir).ToList();
                var total = orden.ImporteTotal;

                // El límite del usuario en com.compra.autorizar: sin el permiso es 0 (DN-02: nada se inventa); un permiso sin tope (límite nulo) no pide autorización.
                var concedido = (await permisos.DeLaSesionAsync(ct)).De(PermisosDeCompras.CompraAutorizar);
                var limite = concedido is null ? 0m : concedido.Limite;
                var huella = HuellaDeAutorizacion(orden.Id, orden.Version, orden.ProveedorId, total, lineas);
                Guid? autorizacionId = null;
                Guid autorizadoPor = sesion.UsuarioId;
                DateTimeOffset autorizadoEn = Utiles.Truncar(reloj.Ahora);
                if (!ReglasDeOrden.CabeEnElLimite(total, limite))
                {
                    var nombreDeProveedor = (await terceros.ObtenerAsync(sesion.EmpresaId, orden.ProveedorId, ct))?.Nombre ?? string.Empty;
                    var autorizada = await autorizaciones.ExigirAsync(
                        new PeticionDeAutorizacion(
                            PermisosDeCompras.CompraAutorizar, DocumentoDeAutorizacion, Utiles.IdentificadorDe(DocumentoDeAutorizacion + "|" + huella), total, UnidadDeValor.Importe, limite ?? 0m, false, datos.AutorizacionId, null,
                            "Autorizar orden de compra por encima de su límite", [new DetalleDeAutorizacion("Orden", orden.Folio), new DetalleDeAutorizacion("Proveedor", nombreDeProveedor)]),
                        ct);
                    if (!autorizada.EsCorrecto)
                    {
                        return Resultado.Fallo<OrdenDto>(autorizada.Error!);
                    }

                    autorizacionId = autorizada.Valor;
                    var resolucion = await autorizaciones.ResolucionAsync(autorizada.Valor, ct);
                    if (resolucion is not null)
                    {
                        autorizadoPor = resolucion.AutorizadorId;
                        autorizadoEn = Utiles.Truncar(resolucion.ResueltaEn);
                    }
                }

                var actor = Actor.De(sesion);
                var ahora = Utiles.Truncar(reloj.Ahora);
                _ = await sql.EjecutarAsync(
                    "UPDATE com_orden SET estado = 'autorizada', autorizacion_id = @aut, huella_autorizada = @h, autorizado_por = @por, autorizado_en = @en, " + Utiles.AsignacionDeCambio
                    + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", ct,
                    Utiles.Origen(actor, ahora).Con(("@aut", autorizacionId), ("@h", huella), ("@por", autorizadoPor), ("@en", autorizadoEn), ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
                await registro.BitacoraAsync(
                    "com_orden", id, "autorizar", new Dictionary<string, object?> { ["estado"] = orden.Estado },
                    new Dictionary<string, object?>
                    {
                        ["estado"] = ReglasDeOrden.Autorizada,
                        ["folio"] = orden.Folio,
                        [CamposDeCostoEnBitacora.ImporteTotal] = total,
                        ["autorizadoPor"] = autorizadoPor,
                        ["porLimiteDelUsuario"] = autorizacionId is null,
                    },
                    ct, autorizacionId);
                await registro.EventoAsync(actor, EventosDeCompras.OrdenAutorizada, CuerpoDeEvento(orden, ReglasDeOrden.Autorizada, orden.Version + 1, lineas, autorizacionId), ct);
                return await CargarAsync(sesion, id, ct);
            },
            cancelacion);
    }

    // ---- enviar (crea la compra) ----

    public Task<Resultado<OrdenDto>> EnviarAsync(SesionActual sesion, Guid id, EnvioDeOrden datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                if (datos.Version is null)
                {
                    return Resultado.Fallo<OrdenDto>(ErroresCompras.DatoInvalido("version", "Es obligatoria."));
                }

                var orden = await sql.PrimeroAsync(Seleccion + "WHERE o.id = @id AND o.empresa_id = @e AND o.sucursal_id = @s FOR UPDATE", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                if (orden is null)
                {
                    return Resultado.Fallo<OrdenDto>(ErroresCompras.NoExiste());
                }

                if (orden.Version != datos.Version)
                {
                    return Resultado.Fallo<OrdenDto>(ErroresCompras.VersionObsoleta());
                }

                // Enviar repetido sobre una orden ya enviada: 422 con la compra que ya nació (SPEC-COM-002 §8).
                if (orden.Estado != ReglasDeOrden.Autorizada)
                {
                    return Resultado.Fallo<OrdenDto>(ErroresCompras.OrdenEstadoNoValido(orden.Estado, orden.CompraId));
                }

                if (await ValidarProveedorAsync(sesion, orden.ProveedorId, ct) is { } malProveedor)
                {
                    return Resultado.Fallo<OrdenDto>(malProveedor);
                }

                var lineas = (await LineasAsync(sesion, id, ct)).Select(Convertir).ToList();
                var folio = await folios.SiguienteAsync(sesion.SucursalId, FoliosDeCompras.Compra, ct);
                if (!folio.EsCorrecto)
                {
                    return Resultado.Fallo<OrdenDto>(folio.Error!);
                }

                var actor = Actor.De(sesion);
                var ahora = Utiles.Truncar(reloj.Ahora);
                var compraId = identificadores.Nuevo();
                try
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO com_compra (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, proveedor_id, documento_proveedor, fecha_documento, almacen_id, estado, importe_total, moneda, observaciones, huella, orden_id, "
                        + Utiles.ColumnasDeCreacion + ") VALUES (@id, @e, @s, @fs, @fn, @folio, @p, NULL, NULL, @a, 'registrada', @t, @m, @obs, @h, @o, " + Utiles.ValoresDeCreacion + ")",
                        ct,
                        Utiles.Origen(actor, ahora).Con(
                            ("@id", compraId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@fs", folio.Valor.Prefijo), ("@fn", folio.Valor.Numero), ("@folio", folio.Valor.Texto), ("@p", orden.ProveedorId),
                            ("@a", orden.AlmacenId), ("@t", orden.ImporteTotal), ("@m", orden.Moneda), ("@obs", orden.Observaciones), ("@h", Utiles.Huella("compra-de-orden|" + id)), ("@o", id)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<OrdenDto>(new ErrorRegla(Reintento.CodigoReintentable, "Otra operación envió la misma orden a la vez: vuelva a enviarla."));
                }

                var lineasDeCompra = new List<Guid>();
                for (var i = 0; i < lineas.Count; i++)
                {
                    var l = lineas[i];
                    var lineaId = identificadores.Nuevo();
                    lineasDeCompra.Add(lineaId);
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO com_compra_linea (id, empresa_id, sucursal_id, compra_id, orden, concepto_id, cantidad, costo_unitario, importe, producto_proveedor_id, creado_en) VALUES (@id, @e, @s, @c, @o, @k, @q, @cu, @i, NULL, @ahora)",
                        ct, ("@id", lineaId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@c", compraId), ("@o", i + 1), ("@k", l.ConceptoId), ("@q", l.Cantidad), ("@cu", l.Costo),
                        ("@i", ReglasDeCompra.ImporteDeLinea(l.Cantidad, l.Costo)), ("@ahora", ahora));
                }

                _ = await sql.EjecutarAsync(
                    "UPDATE com_orden SET estado = 'enviada', compra_id = @c, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", ct,
                    Utiles.Origen(actor, ahora).Con(("@c", compraId), ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
                await registro.BitacoraAsync(
                    "com_orden", id, "enviar", new Dictionary<string, object?> { ["estado"] = orden.Estado },
                    new Dictionary<string, object?> { ["estado"] = ReglasDeOrden.Enviada, ["folio"] = orden.Folio, ["compraId"] = compraId, ["compraFolio"] = folio.Valor.Texto }, ct);
                await registro.BitacoraAsync(
                    "com_compra", compraId, "registrar", null,
                    new Dictionary<string, object?> { ["folio"] = folio.Valor.Texto, ["proveedorId"] = orden.ProveedorId, ["ordenId"] = id, ["lineas"] = lineas.Count, [CamposDeCostoEnBitacora.ImporteTotal] = orden.ImporteTotal }, ct);
                await registro.EventoAsync(actor, EventosDeCompras.OrdenEnviada, CuerpoDeEvento(orden, ReglasDeOrden.Enviada, orden.Version + 1, lineas, orden.AutorizacionId, compraId), ct);
                await registro.EventoAsync(
                    actor, EventosDeCompras.CompraRegistrada,
                    new
                    {
                        compraId,
                        folio = folio.Valor.Texto,
                        folioSerie = folio.Valor.Prefijo,
                        folioNumero = folio.Valor.Numero,
                        proveedorId = orden.ProveedorId,
                        documentoProveedor = (string?)null,
                        fechaDocumento = (string?)null,
                        almacenId = orden.AlmacenId,
                        estado = ReglasDeCompra.Registrada,
                        importeTotal = orden.ImporteTotal,
                        moneda = orden.Moneda,
                        observaciones = orden.Observaciones,
                        ordenId = id,
                        version = 1,
                        creadoEn = ahora,
                        lineas = lineas.Select((l, i) => new { lineaId = lineasDeCompra[i], conceptoId = l.ConceptoId, cantidad = l.Cantidad, costoUnitario = l.Costo, importe = ReglasDeCompra.ImporteDeLinea(l.Cantidad, l.Costo), productoProveedorId = (Guid?)null }),
                    }, ct);
                return await CargarAsync(sesion, id, ct);
            },
            cancelacion);
    }

    // ---- cancelar y cerrar ----

    public Task<Resultado<OrdenDto>> CancelarAsync(SesionActual sesion, Guid id, AccionDeOrden datos, CancellationToken cancelacion) =>
        TerminarAsync(sesion, id, datos, ReglasDeOrden.Cancelada, cancelacion);

    public Task<Resultado<OrdenDto>> CerrarAsync(SesionActual sesion, Guid id, AccionDeOrden datos, CancellationToken cancelacion) =>
        TerminarAsync(sesion, id, datos, ReglasDeOrden.Cerrada, cancelacion);

    private Task<Resultado<OrdenDto>> TerminarAsync(SesionActual sesion, Guid id, AccionDeOrden datos, string nuevo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                var tipo = nuevo == ReglasDeOrden.Cancelada ? TipoDeMotivoDeCancelacion : TipoDeMotivoDeCierre;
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
                    return Resultado.Fallo<OrdenDto>(ErroresCompras.DatosInvalidos(errores));
                }

                var orden = await sql.PrimeroAsync(Seleccion + "WHERE o.id = @id AND o.empresa_id = @e AND o.sucursal_id = @s FOR UPDATE", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                if (orden is null)
                {
                    return Resultado.Fallo<OrdenDto>(ErroresCompras.NoExiste());
                }

                if (orden.Version != datos.Version)
                {
                    return Resultado.Fallo<OrdenDto>(ErroresCompras.VersionObsoleta());
                }

                var cancelar = nuevo == ReglasDeOrden.Cancelada;
                if (cancelar ? !ReglasDeOrden.AdmiteCancelar(orden.Estado) : orden.Estado != ReglasDeOrden.Enviada)
                {
                    return Resultado.Fallo<OrdenDto>(ErroresCompras.OrdenEstadoNoValido(orden.Estado, orden.CompraId));
                }

                var descripcion = await motivos.DescripcionAsync(sesion.EmpresaId, motivoId, ct) ?? tipo;

                // Una orden enviada tiene compra: se bloquea después de la orden (nadie bloquea en el otro sentido) y se cancela o cierra con ella, en la misma transacción.
                if (orden.CompraId is { } compraId)
                {
                    var compra = await ConsultasDeCompra.BloquearAsync(sql, sesion, compraId, ct);
                    if (compra is null)
                    {
                        return Resultado.Fallo<OrdenDto>(ErroresCompras.NoExiste());
                    }

                    if (cancelar)
                    {
                        if (await sql.ContarAsync("SELECT COUNT(*) FROM com_recepcion WHERE compra_id = @c AND empresa_id = @e AND sucursal_id = @s", ct, ("@c", compraId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) > 0)
                        {
                            return Resultado.Fallo<OrdenDto>(ErroresCompras.OrdenConRecepciones());
                        }
                    }
                    else if (compra.Estado != ReglasDeCompra.Parcial)
                    {
                        return Resultado.Fallo<OrdenDto>(ErroresCompras.OrdenEstadoNoValido(orden.Estado, compraId));
                    }

                    var accion = new AccionDeCompra(descripcion, compra.Version);
                    var deCompra = cancelar ? await compras.CancelarDeOrdenAsync(sesion, compraId, accion, ct) : await compras.CerrarDeOrdenAsync(sesion, compraId, accion, ct);
                    if (!deCompra.EsCorrecto)
                    {
                        return Resultado.Fallo<OrdenDto>(deCompra.Error!);
                    }
                }

                var lineas = (await LineasAsync(sesion, id, ct)).Select(Convertir).ToList();
                var actor = Actor.De(sesion);
                var ahora = Utiles.Truncar(reloj.Ahora);
                _ = await sql.EjecutarAsync(
                    "UPDATE com_orden SET estado = @est, motivo_id = @mid, motivo = @mot, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", ct,
                    Utiles.Origen(actor, ahora).Con(("@est", nuevo), ("@mid", motivoId), ("@mot", descripcion), ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
                await registro.BitacoraAsync(
                    "com_orden", id, cancelar ? "cancelar" : "cerrar", new Dictionary<string, object?> { ["estado"] = orden.Estado },
                    new Dictionary<string, object?> { ["estado"] = nuevo, ["motivoId"] = motivoId, ["motivo"] = descripcion, ["folio"] = orden.Folio, ["compraId"] = orden.CompraId }, ct);
                await registro.EventoAsync(
                    actor, cancelar ? EventosDeCompras.OrdenCancelada : EventosDeCompras.OrdenCerrada, CuerpoDeEvento(orden, nuevo, orden.Version + 1, lineas, orden.AutorizacionId, orden.CompraId), ct);
                return await CargarAsync(sesion, id, ct);
            },
            cancelacion);
    }
}
