using System.Data.Common;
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

public sealed record LineaDeCompraNueva(Guid? LineaId, Guid? ConceptoId, decimal? Cantidad, decimal? CostoUnitario, Guid? ProductoProveedorId);

/// <summary><see cref="AutorizacionId"/> viaja en la raíz: es la de la recepción inmediata, si recibe de más (DEC-145 punto 1).</summary>
public sealed record PeticionDeCompra(
    Guid? CompraId, Guid? ProveedorId, string? DocumentoProveedor, string? FechaDocumento, Guid? AlmacenId, string? Observaciones, IReadOnlyList<LineaDeCompraNueva>? Lineas, PeticionDeRecepcion? RecepcionInmediata,
    Guid? AutorizacionId = null);

public sealed record CambioDeCompra(Guid? ProveedorId, string? DocumentoProveedor, string? FechaDocumento, Guid? AlmacenId, string? Observaciones, IReadOnlyList<LineaDeCompraNueva>? Lineas, int? Version);

public sealed record AccionDeCompra(string? Motivo, int? Version);

public sealed record FiltroDeCompras(string? Folio, Guid? ProveedorId, string? Estado, string? Documento, Guid? ConceptoId, bool PendientesDeRecibir, DateTimeOffset? Desde, DateTimeOffset? Hasta);

public sealed record LineaDeCompraDto(
    Guid Id, Guid ConceptoId, string Codigo, string Nombre, UnidadDto Unidad, decimal Cantidad, decimal Recibida, decimal Danada, decimal Pendiente,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CostoUnitario,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Importe, Guid? ProductoProveedorId);

public sealed record CompraDto(
    Guid Id, string Folio, string Estado, ProveedorDto Proveedor, string? DocumentoProveedor, string? FechaDocumento, Guid? AlmacenId, string? Observaciones, string Moneda, IReadOnlyList<LineaDeCompraDto> Lineas,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? ImporteTotal, int Version, PersonaDto CreadoPor, DateTimeOffset CreadoEn,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RecepcionDto? Recepcion = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DanadosDestino = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? OrdenId = null);

internal sealed record CompraFila(
    Guid Id, string Folio, Guid ProveedorId, string? DocumentoProveedor, DateOnly? FechaDocumento, Guid? AlmacenId, string Estado, decimal ImporteTotal, string Moneda, string? Observaciones, string Huella, int Version,
    Guid CreadoPor, DateTimeOffset CreadoEn, Guid? OrdenId = null);

internal sealed record HuellaDeFila(Guid Id, string Huella);

internal sealed record Referencia(Guid Id, string Folio);

internal sealed record FolioPartes(string Serie, long Numero);

internal sealed record Recibido(Guid Linea, decimal Recibida, decimal Danada);

internal sealed record LineaDeCompraFila(Guid Id, int Orden, Guid ConceptoId, decimal Cantidad, decimal Costo, decimal Importe, Guid? ProductoProveedorId);

internal static class ConsultasDeCompra
{
    public const string Seleccion =
        "SELECT id, folio, proveedor_id, documento_proveedor, fecha_documento, almacen_id, estado, importe_total, moneda, observaciones, huella, version, creado_por, creado_en, orden_id FROM com_compra c ";

    public static CompraFila Mapa(DbDataReader l) =>
        new(l.GetGuid(0), l.GetString(1), l.GetGuid(2), Lectura.TextoONulo(l, 3), l.IsDBNull(4) ? null : DateOnly.FromDateTime(l.GetDateTime(4)), Lectura.GuidONulo(l, 5), l.GetString(6), l.GetDecimal(7), l.GetString(8),
            Lectura.TextoONulo(l, 9), l.GetString(10), l.GetInt32(11), l.GetGuid(12), ComandosSql.Fecha(l, 13), Lectura.GuidONulo(l, 14));

    /// <summary>La fila de la compra con <c>FOR UPDATE</c>: el primer bloqueo de toda operación sobre ella. Nulo si no existe en la empresa y la sucursal de la sesión.</summary>
    public static Task<CompraFila?> BloquearAsync(ComandosSql sql, SesionActual sesion, Guid id, CancellationToken ct) =>
        sql.PrimeroAsync(Seleccion + "WHERE c.id = @id AND c.empresa_id = @e AND c.sucursal_id = @s FOR UPDATE", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));

    public static Task<IReadOnlyList<LineaDeCompraFila>> LineasAsync(ComandosSql sql, SesionActual sesion, Guid compraId, CancellationToken ct) =>
        sql.ListarAsync(
            "SELECT id, orden, concepto_id, cantidad, costo_unitario, importe, producto_proveedor_id FROM com_compra_linea WHERE compra_id = @c AND empresa_id = @e AND sucursal_id = @s ORDER BY orden",
            l => new LineaDeCompraFila(l.GetGuid(0), l.GetInt32(1), l.GetGuid(2), l.GetDecimal(3), l.GetDecimal(4), l.GetDecimal(5), Lectura.GuidONulo(l, 6)), ct,
            ("@c", compraId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
}

/// <summary>
/// Compras (SPEC-COM-001 §5.1, FR-COM-002): crear (con recepción inmediata opcional en la misma transacción), consultar, editar mientras esté <c>registrada</c> y sin recepciones, cancelar y cerrar. Escribir un costo
/// exige <c>cat.costo.consultar</c>; sin él, ningún costo sale. El estado se deriva de las recepciones. Repetir <c>compraId</c> con el mismo contenido devuelve lo guardado; con otro, 409.
/// </summary>
public sealed class AdministrarCompras(
    IConexionOperacion operacion, ComandosSql sql, IConceptos conceptos, ITerceros terceros, IUsuarios usuarios, IPermisos permisos, FoliosDeCompras folios, RecibirCompras recibir,
    IIntegracionOpcional<IAlmacenes> almacenesDeInv, IParametros parametrosDeCore, RegistroDeCambios registro, IReloj reloj)
{
    private const string MonedaDeE1 = "MXN";

    private static readonly string[] CamposObligatorios = ["proveedorId", "documentoProveedor", "lineas"];

    private async Task<bool> PuedeLeerAsync(CancellationToken ct) =>
        await permisos.TieneAsync(PermisosDeCompras.CompraRegistrar, ct) || await permisos.TieneAsync(PermisosDeCompras.RecepcionRegistrar, ct);

    // ---- lecturas ----

    private async Task<IReadOnlyList<CompraDto>> ComoDtosAsync(SesionActual sesion, IReadOnlyList<CompraFila> filas, CancellationToken ct)
    {
        if (filas.Count == 0)
        {
            return [];
        }

        var ids = filas.Select(f => f.Id).ToList();
        var parametros = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
        parametros.AddRange(ids.Select((id, i) => ("@c" + i, (object?)id)));
        var lineas = await sql.ListarAsync(
            "SELECT compra_id, id, orden, concepto_id, cantidad, costo_unitario, importe, producto_proveedor_id FROM com_compra_linea WHERE empresa_id = @e AND sucursal_id = @s AND compra_id IN ("
            + Utiles.Parametros("@c", ids.Count) + ") ORDER BY compra_id, orden",
            l => (CompraId: l.GetGuid(0), Linea: new LineaDeCompraFila(l.GetGuid(1), l.GetInt32(2), l.GetGuid(3), l.GetDecimal(4), l.GetDecimal(5), l.GetDecimal(6), Lectura.GuidONulo(l, 7))), ct, [.. parametros]);
        var recibido = (await sql.ListarAsync(
            "SELECT cl.compra_id, rl.compra_linea_id, COALESCE(SUM(rl.cantidad_recibida), 0), COALESCE(SUM(rl.cantidad_danada), 0) FROM com_recepcion_linea rl JOIN com_compra_linea cl ON cl.id = rl.compra_linea_id "
            + "WHERE rl.empresa_id = @e AND rl.sucursal_id = @s AND cl.compra_id IN (" + Utiles.Parametros("@c", ids.Count) + ") GROUP BY cl.compra_id, rl.compra_linea_id",
            l => new Recibido(l.GetGuid(1), l.GetDecimal(2), l.GetDecimal(3)), ct, [.. parametros])).ToDictionary(r => r.Linea);
        var nombres = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, [.. lineas.Select(l => l.Linea.ConceptoId).Distinct()], ct);
        var personas = await usuarios.ObtenerAsync(filas.Select(f => f.CreadoPor).Distinct(), ct);
        var proveedores = new Dictionary<Guid, ProveedorDto>();
        foreach (var id in filas.Select(f => f.ProveedorId).Distinct())
        {
            proveedores[id] = new ProveedorDto(id, (await terceros.ObtenerAsync(sesion.EmpresaId, id, ct))?.Nombre ?? string.Empty);
        }

        var verCosto = await permisos.TieneAsync(PermisosDeCatalogo.CostoConsultar, ct);
        return
        [
            .. filas.Select(f => new CompraDto(
                f.Id, f.Folio, f.Estado, proveedores[f.ProveedorId], f.DocumentoProveedor, f.FechaDocumento?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), f.AlmacenId, f.Observaciones, f.Moneda,
                [.. lineas.Where(l => l.CompraId == f.Id && nombres.ContainsKey(l.Linea.ConceptoId)).Select(l =>
                {
                    var c = nombres[l.Linea.ConceptoId];
                    var r = recibido.GetValueOrDefault(l.Linea.Id);
                    return new LineaDeCompraDto(
                        l.Linea.Id, l.Linea.ConceptoId, c.Codigo, c.Nombre, new UnidadDto(c.UnidadMedidaId, c.UnidadClave, c.UnidadNombre), l.Linea.Cantidad, r?.Recibida ?? 0m, r?.Danada ?? 0m,
                        ReglasDeCompra.Pendiente(l.Linea.Cantidad, r?.Recibida ?? 0m), verCosto ? l.Linea.Costo : null, verCosto ? l.Linea.Importe : null, l.Linea.ProductoProveedorId);
                })],
                verCosto ? f.ImporteTotal : null, f.Version, Utiles.Persona(personas, f.CreadoPor), f.CreadoEn, OrdenId: f.OrdenId)),
        ];
    }

    public async Task<Resultado<CompraDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (!await PuedeLeerAsync(ct))
        {
            return Resultado.Fallo<CompraDto>(ErroresCompras.PermisoDenegado());
        }

        var compra = await CargarAsync(sesion, id, ct);
        if (!compra.EsCorrecto)
        {
            return compra;
        }

        // Solo el detalle: quien recibe necesita saber si lo dañado cuenta para el exceso (C-02, DEC-216) y no puede leer los parámetros. El mismo criterio que la recepción.
        var danados = await parametrosDeCore.ObtenerAsync(ParametrosDeCompras.DanadosDestino, ct);
        return Resultado.Correcto(compra.Valor with { DanadosDestino = danados.EsCorrecto && danados.Valor.Valor == "noVendible" ? "noVendible" : "soloDiferencia" });
    }

    private async Task<Resultado<CompraDto>> CargarAsync(SesionActual sesion, Guid id, CancellationToken ct)
    {
        var f = await sql.PrimeroAsync(ConsultasDeCompra.Seleccion + "WHERE c.id = @id AND c.empresa_id = @e AND c.sucursal_id = @s", ConsultasDeCompra.Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return f is null ? Resultado.Fallo<CompraDto>(ErroresCompras.NoExiste()) : Resultado.Correcto((await ComoDtosAsync(sesion, [f], ct)).Single());
    }

    public async Task<Resultado<PaginaDeDatos<CompraDto>>> ListarAsync(SesionActual sesion, FiltroDeCompras filtro, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        if (!await PuedeLeerAsync(ct))
        {
            return Resultado.Fallo<PaginaDeDatos<CompraDto>>(ErroresCompras.PermisoDenegado());
        }

        if (filtro.Estado is not null and not (ReglasDeCompra.Registrada or ReglasDeCompra.Parcial or ReglasDeCompra.Recibida or ReglasDeCompra.Cerrada or ReglasDeCompra.Cancelada))
        {
            return Resultado.Fallo<PaginaDeDatos<CompraDto>>(ErroresCompras.DatoInvalido("estado", "Estado no válido."));
        }

        // Solo las condiciones que vienen: así el conteo y la página usan los índices de empresa, sucursal y fecha sin evaluar filtros vacíos fila por fila.
        var where = " WHERE c.empresa_id = @e AND c.sucursal_id = @s";
        var parametros = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
        void Condicion(string texto, string nombre, object? valor)
        {
            where += " AND " + texto;
            parametros.Add((nombre, valor));
        }

        if (filtro.Folio is not null)
        {
            Condicion("c.folio = @folio", "@folio", filtro.Folio);
        }

        if (filtro.ProveedorId is { } prov)
        {
            Condicion("c.proveedor_id = @prov", "@prov", prov);
        }

        if (filtro.Estado is not null)
        {
            Condicion("c.estado = @est", "@est", filtro.Estado);
        }

        if (filtro.Documento is { Length: > 0 } d)
        {
            Condicion("c.documento_proveedor LIKE @doc", "@doc", "%" + Utiles.EscaparLike(d) + "%");
        }

        if (filtro.ConceptoId is { } con)
        {
            Condicion("EXISTS (SELECT 1 FROM com_compra_linea x WHERE x.compra_id = c.id AND x.concepto_id = @con)", "@con", con);
        }

        if (filtro.PendientesDeRecibir)
        {
            where += " AND c.estado IN ('registrada', 'parcial')";
        }

        if (filtro.Desde is { } a)
        {
            Condicion("c.creado_en >= @desde", "@desde", Utiles.Truncar(a));
        }

        if (filtro.Hasta is { } b)
        {
            Condicion("c.creado_en <= @hasta", "@hasta", Utiles.Truncar(b));
        }

        var p = parametros.ToArray();
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM com_compra c" + where, ct, p);
        var orden = filtro.PendientesDeRecibir ? "c.creado_en ASC, c.id ASC" : "c.creado_en DESC, c.id DESC";
        // Unión diferida: primero solo los identificadores de la página, recorriendo el índice que cubre el filtro y el orden; después las filas completas de esos pocos.
        var ids = await sql.ListarAsync("SELECT c.id FROM com_compra c" + where + " ORDER BY " + orden + " LIMIT @n OFFSET @o", l => l.GetGuid(0), ct, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        IReadOnlyList<CompraFila> filas = [];
        if (ids.Count > 0)
        {
            var delaPagina = await sql.ListarAsync(
                ConsultasDeCompra.Seleccion + "WHERE c.empresa_id = @e AND c.sucursal_id = @s AND c.id IN (" + Utiles.Parametros("@i", ids.Count) + ")", ConsultasDeCompra.Mapa, ct,
                [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), .. ids.Select((id, i) => ("@i" + i, (object?)id))]);
            var porId = delaPagina.ToDictionary(f => f.Id);
            filas = [.. ids.Where(porId.ContainsKey).Select(id => porId[id])];
        }

        return Resultado.Correcto(new PaginaDeDatos<CompraDto>(await ComoDtosAsync(sesion, filas, ct), pagina.Pagina, pagina.Tamano, total));
    }

    // ---- validación común de crear y editar ----

    private sealed record LineaValida(Guid Id, Guid ConceptoId, decimal Cantidad, decimal Costo, Guid? ProductoProveedorId);

    private async Task<(IReadOnlyList<LineaValida>? Lineas, ErrorRegla? Error)> ValidarLineasAsync(SesionActual sesion, Guid proveedorId, IReadOnlyList<LineaDeCompraNueva>? datos, List<DetalleError> errores, CancellationToken ct)
    {
        if (datos is not { Count: > 0 })
        {
            return (null, errores.Count > 0 ? ErroresCompras.DatosInvalidos(errores) : ErroresCompras.CompraSinLineas());
        }

        var lineas = new List<LineaValida>();
        for (var i = 0; i < datos.Count; i++)
        {
            var l = datos[i];
            var id = Validacion.Identificador($"lineas[{i}].lineaId", l.LineaId, errores);
            var concepto = Validacion.Identificador($"lineas[{i}].conceptoId", l.ConceptoId, errores);
            var cantidad = Validacion.CantidadPositiva($"lineas[{i}].cantidad", l.Cantidad, errores);
            var costo = Validacion.Costo($"lineas[{i}].costoUnitario", l.CostoUnitario, errores);
            lineas.Add(new LineaValida(id, concepto, cantidad, costo, l.ProductoProveedorId));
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

        return await ValidarProductosAsync(sesion, proveedorId, lineas, ct) is { } malProducto ? (null, malProducto) : (lineas, null);
    }

    private async Task<ErrorRegla?> ValidarProductosAsync(SesionActual sesion, Guid proveedorId, IReadOnlyList<LineaValida> lineas, CancellationToken ct)
    {
        foreach (var l in lineas.Where(l => l.ProductoProveedorId is not null))
        {
            if (await sql.ContarAsync(
                "SELECT COUNT(*) FROM com_producto_proveedor WHERE id = @p AND empresa_id = @e AND proveedor_id = @prov AND concepto_id = @c", ct,
                ("@p", l.ProductoProveedorId), ("@e", sesion.EmpresaId), ("@prov", proveedorId), ("@c", l.ConceptoId)) == 0)
            {
                return ErroresCompras.DatoInvalido("lineas.productoProveedorId", "No es un producto de este proveedor para ese concepto.");
            }
        }

        return null;
    }

    /// <summary>El almacén de la compra, si se indica, existe, es de la sucursal y está activo. Sin INV no hay contra qué comprobarlo.</summary>
    private async Task<ErrorRegla?> ValidarAlmacenAsync(Guid? almacenId, CancellationToken ct)
    {
        if (almacenId is not { } id || await almacenesDeInv.ObtenerAsync(ct) is not { } inv)
        {
            return null;
        }

        return await inv.ObtenerAsync(id, ct) is { Activo: true } ? null : ErroresCompras.AlmacenNoValido("almacenId", "No es un almacén activo de esta sucursal.");
    }

    private async Task<ErrorRegla?> ValidarProveedorAsync(SesionActual sesion, Guid proveedorId, CancellationToken ct)
    {
        var t = await terceros.ObtenerAsync(sesion.EmpresaId, proveedorId, ct);
        return t is null || t.Estado != "activo" || !t.Roles.Contains("proveedor") ? ErroresCompras.ProveedorNoValido() : t.BloqueadoCompras ? ErroresCompras.ProveedorBloqueado() : null;
    }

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

    private async Task<ErrorRegla?> DocumentoRepetidoAsync(SesionActual sesion, Guid proveedorId, string documento, Guid? excepto, CancellationToken ct)
    {
        var repetida = await sql.PrimeroAsync(
            "SELECT id, folio FROM com_compra WHERE empresa_id = @e AND sucursal_id = @s AND proveedor_id = @p AND documento_vigente = @d AND (@x IS NULL OR id <> @x)", l => new Referencia(l.GetGuid(0), l.GetString(1)), ct,
            ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@p", proveedorId), ("@d", documento), ("@x", excepto));
        return repetida is null ? null : ErroresCompras.CompraDocumentoRepetido(repetida.Id, repetida.Folio);
    }

    private static string HuellaDeCompra(PeticionDeCompra d, PeticionDeRecepcion? recepcion) =>
        Utiles.Huella(
            "compra|" + d.CompraId + "|" + d.ProveedorId + "|" + (d.DocumentoProveedor?.Trim() ?? string.Empty) + "|" + (d.FechaDocumento?.Trim() ?? string.Empty) + "|" + d.AlmacenId + "|" + (d.Observaciones?.Trim() ?? string.Empty) + "|"
            + string.Join(';', (d.Lineas ?? []).Select(l => $"{l.LineaId}:{l.ConceptoId}:{(l.Cantidad is { } c ? Utiles.Texto(c) : "-")}:{(l.CostoUnitario is { } k ? Utiles.Texto(k) : "-")}:{l.ProductoProveedorId}"))
            + "|" + (recepcion is null ? "-" : recepcion.RecepcionId + ":" + recepcion.AlmacenId + ":" + (recepcion.Observaciones?.Trim() ?? string.Empty) + ":"
                + string.Join(';', (recepcion.Lineas ?? []).Select(l => $"{l.RecepcionLineaId}:{l.CompraLineaId}:{(l.CantidadRecibida is { } r ? Utiles.Texto(r) : "-")}:{(l.CantidadDanada is { } x ? Utiles.Texto(x) : "-")}:{l.AlmacenDanadosId}"))));

    private static object CuerpoDeEvento(CompraFila f, string estado, int version, IReadOnlyList<LineaValida> lineas, string folioSerie, long folioNumero) =>
        new
        {
            compraId = f.Id,
            folio = f.Folio,
            folioSerie,
            folioNumero,
            proveedorId = f.ProveedorId,
            documentoProveedor = f.DocumentoProveedor,
            fechaDocumento = f.FechaDocumento?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            almacenId = f.AlmacenId,
            estado,
            importeTotal = f.ImporteTotal,
            moneda = f.Moneda,
            observaciones = f.Observaciones,
            version,
            creadoEn = f.CreadoEn,
            lineas = lineas.Select(l => new { lineaId = l.Id, conceptoId = l.ConceptoId, cantidad = l.Cantidad, costoUnitario = l.Costo, importe = ReglasDeCompra.ImporteDeLinea(l.Cantidad, l.Costo), productoProveedorId = l.ProductoProveedorId }),
        };

    // ---- crear ----

    public Task<Resultado<CompraDto>> CrearAsync(SesionActual sesion, PeticionDeCompra datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                // Escribir un costo exige cat.costo.consultar; recibir en el mismo acto, el permiso de recepción.
                if (!await permisos.TieneAsync(PermisosDeCatalogo.CostoConsultar, ct) || (datos.RecepcionInmediata is not null && !await permisos.TieneAsync(PermisosDeCompras.RecepcionRegistrar, ct)))
                {
                    return Resultado.Fallo<CompraDto>(ErroresCompras.PermisoDenegado());
                }

                var errores = new List<DetalleError>();
                var compraId = Validacion.Identificador("compraId", datos.CompraId, errores);
                var proveedorId = Validacion.Identificador("proveedorId", datos.ProveedorId, errores);
                var documento = Validacion.Texto("documentoProveedor", datos.DocumentoProveedor, 50, errores);
                var fecha = Fecha("fechaDocumento", datos.FechaDocumento, errores);
                var observaciones = Validacion.Observaciones("observaciones", datos.Observaciones, 1000, errores);
                var huella = HuellaDeCompra(datos, datos.RecepcionInmediata);

                if (compraId != Guid.Empty)
                {
                    var existente = await sql.PrimeroAsync(
                        "SELECT id, huella FROM com_compra WHERE id = @id AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", l => new HuellaDeFila(l.GetGuid(0), l.GetString(1)), ct,
                        ("@id", compraId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                    if (existente is not null)
                    {
                        if (existente.Huella != huella)
                        {
                            return Resultado.Fallo<CompraDto>(ErroresCompras.CompraYaRegistrada(compraId));
                        }

                        var igual = await CargarAsync(sesion, compraId, ct);
                        return datos.RecepcionInmediata?.RecepcionId is { } rid && igual.EsCorrecto
                            ? Resultado.Correcto(igual.Valor with { Recepcion = (await recibir.ObtenerPorIdAsync(sesion, rid, ct)).Valor })
                            : igual;
                    }
                }

                var (lineas, falloDeLineas) = await ValidarLineasAsync(sesion, proveedorId, datos.Lineas, errores, ct);
                if (falloDeLineas is not null)
                {
                    return Resultado.Fallo<CompraDto>(falloDeLineas);
                }

                if (await ValidarProveedorAsync(sesion, proveedorId, ct) is { } malProveedor)
                {
                    return Resultado.Fallo<CompraDto>(malProveedor);
                }

                if (await ValidarAlmacenAsync(datos.AlmacenId, ct) is { } malAlmacen)
                {
                    return Resultado.Fallo<CompraDto>(malAlmacen);
                }

                if (await DocumentoRepetidoAsync(sesion, proveedorId, documento, null, ct) is { } repetido)
                {
                    return Resultado.Fallo<CompraDto>(repetido);
                }

                var folio = await folios.SiguienteAsync(sesion.SucursalId, FoliosDeCompras.Compra, ct);
                if (!folio.EsCorrecto)
                {
                    return Resultado.Fallo<CompraDto>(folio.Error!);
                }

                var actor = Actor.De(sesion);
                var ahora = Utiles.Truncar(reloj.Ahora);
                var total = lineas!.Sum(l => ReglasDeCompra.ImporteDeLinea(l.Cantidad, l.Costo));
                try
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO com_compra (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, proveedor_id, documento_proveedor, fecha_documento, almacen_id, estado, importe_total, moneda, observaciones, huella, "
                        + Utiles.ColumnasDeCreacion + ") VALUES (@id, @e, @s, @fs, @fn, @folio, @p, @d, @f, @a, 'registrada', @t, @m, @obs, @h, " + Utiles.ValoresDeCreacion + ")",
                        ct,
                        Utiles.Origen(actor, ahora).Con(
                            ("@id", compraId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@fs", folio.Valor.Prefijo), ("@fn", folio.Valor.Numero), ("@folio", folio.Valor.Texto), ("@p", proveedorId), ("@d", documento),
                            ("@f", fecha?.ToDateTime(TimeOnly.MinValue)), ("@a", datos.AlmacenId), ("@t", total), ("@m", MonedaDeE1), ("@obs", observaciones), ("@h", huella)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    // Otra petición con el mismo identificador o el mismo documento ganó la carrera: esta se revierte completa (sin folio consumido) y se puede reenviar.
                    return Resultado.Fallo<CompraDto>(new ErrorRegla(Reintento.CodigoReintentable, "Otra operación registró la misma compra a la vez: vuelva a enviarla."));
                }

                if (await InsertarLineasAsync(sesion, compraId, lineas!, ahora, ct) is { } lineaUsada)
                {
                    return Resultado.Fallo<CompraDto>(lineaUsada);
                }

                var fila = new CompraFila(compraId, folio.Valor.Texto, proveedorId, documento, fecha, datos.AlmacenId, ReglasDeCompra.Registrada, total, MonedaDeE1, observaciones, huella, 1, actor.UsuarioId, ahora);
                await registro.BitacoraAsync(
                    "com_compra", compraId, "registrar", null,
                    new Dictionary<string, object?> { ["folio"] = folio.Valor.Texto, ["proveedorId"] = proveedorId, ["documentoProveedor"] = documento, ["lineas"] = lineas!.Count, ["recepcionInmediata"] = datos.RecepcionInmediata is not null }, ct);
                await registro.EventoAsync(actor, EventosDeCompras.CompraRegistrada, CuerpoDeEvento(fila, ReglasDeCompra.Registrada, 1, lineas!, folio.Valor.Prefijo, folio.Valor.Numero), ct);

                RecepcionDto? recepcion = null;
                if (datos.RecepcionInmediata is { } inmediata)
                {
                    var filasDeLinea = lineas!.Select((l, i) => new LineaDeCompraFila(l.Id, i + 1, l.ConceptoId, l.Cantidad, l.Costo, ReglasDeCompra.ImporteDeLinea(l.Cantidad, l.Costo), l.ProductoProveedorId)).ToList();
                    var recibida = await recibir.AplicarAsync(sesion, fila, filasDeLinea, inmediata, datos.AutorizacionId, ct);
                    if (!recibida.EsCorrecto)
                    {
                        return Resultado.Fallo<CompraDto>(recibida.Error!);
                    }

                    recepcion = recibida.Valor;
                }

                var dto = await CargarAsync(sesion, compraId, ct);
                return recepcion is null ? dto : Resultado.Correcto(dto.Valor with { Recepcion = recepcion });
            },
            cancelacion);
    }

    private async Task<ErrorRegla?> InsertarLineasAsync(SesionActual sesion, Guid compraId, IReadOnlyList<LineaValida> lineas, DateTimeOffset ahora, CancellationToken ct)
    {
        for (var i = 0; i < lineas.Count; i++)
        {
            var l = lineas[i];
            try
            {
                _ = await sql.EjecutarAsync(
                    "INSERT INTO com_compra_linea (id, empresa_id, sucursal_id, compra_id, orden, concepto_id, cantidad, costo_unitario, importe, producto_proveedor_id, creado_en) VALUES (@id, @e, @s, @c, @o, @k, @q, @cu, @i, @pp, @ahora)",
                    ct, ("@id", l.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@c", compraId), ("@o", i + 1), ("@k", l.ConceptoId), ("@q", l.Cantidad), ("@cu", l.Costo),
                    ("@i", ReglasDeCompra.ImporteDeLinea(l.Cantidad, l.Costo)), ("@pp", l.ProductoProveedorId), ("@ahora", ahora));
            }
            catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
            {
                return ErroresCompras.LineaYaUsada($"lineas[{i}].lineaId");
            }
        }

        return null;
    }

    // ---- editar ----

    public Task<Resultado<CompraDto>> CambiarAsync(SesionActual sesion, Guid id, CambioDeCompra datos, IReadOnlySet<string> campos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(campos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                if (!await permisos.TieneAsync(PermisosDeCatalogo.CostoConsultar, ct))
                {
                    return Resultado.Fallo<CompraDto>(ErroresCompras.PermisoDenegado());
                }

                var errores = new List<DetalleError>();
                if (datos.Version is null)
                {
                    errores.Add(new DetalleError("version", "Es obligatoria."));
                }

                foreach (var obligatorio in CamposObligatorios)
                {
                    if (campos.Contains(obligatorio) && (obligatorio switch { "proveedorId" => datos.ProveedorId is null, "documentoProveedor" => datos.DocumentoProveedor is null, _ => datos.Lineas is null }))
                    {
                        errores.Add(new DetalleError(obligatorio, "No puede ser nulo."));
                    }
                }

                var compra = await ConsultasDeCompra.BloquearAsync(sql, sesion, id, ct);
                if (compra is null)
                {
                    return Resultado.Fallo<CompraDto>(ErroresCompras.NoExiste());
                }

                // RP-COM-03: la compra de una orden no se edita por esta ruta; se cambia la orden antes de enviarla.
                if (compra.OrdenId is { } deOrden)
                {
                    return Resultado.Fallo<CompraDto>(ErroresCompras.CompraDeOrden(deOrden));
                }

                var proveedorId = campos.Contains("proveedorId") && datos.ProveedorId is { } pv ? Validacion.Identificador("proveedorId", pv, errores) : compra.ProveedorId;
                var documento = campos.Contains("documentoProveedor") && datos.DocumentoProveedor is not null ? Validacion.Texto("documentoProveedor", datos.DocumentoProveedor, 50, errores) : compra.DocumentoProveedor!;
                var fecha = campos.Contains("fechaDocumento") ? Fecha("fechaDocumento", datos.FechaDocumento, errores) : compra.FechaDocumento;
                var observaciones = campos.Contains("observaciones") ? Validacion.Observaciones("observaciones", datos.Observaciones, 1000, errores) : compra.Observaciones;
                var almacenId = campos.Contains("almacenId") ? datos.AlmacenId : compra.AlmacenId;
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<CompraDto>(ErroresCompras.DatosInvalidos(errores));
                }

                if (compra.Version != datos.Version)
                {
                    return Resultado.Fallo<CompraDto>(ErroresCompras.VersionObsoleta());
                }

                if (await sql.ContarAsync("SELECT COUNT(*) FROM com_recepcion WHERE compra_id = @c AND empresa_id = @e AND sucursal_id = @s", ct, ("@c", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) > 0)
                {
                    return Resultado.Fallo<CompraDto>(ErroresCompras.CompraConRecepciones());
                }

                if (compra.Estado != ReglasDeCompra.Registrada)
                {
                    return Resultado.Fallo<CompraDto>(ErroresCompras.CompraTransicion(compra.Estado));
                }

                var lineasActuales = await ConsultasDeCompra.LineasAsync(sql, sesion, id, ct);
                IReadOnlyList<LineaValida> lineas;
                if (campos.Contains("lineas"))
                {
                    var (validas, falloDeLineas) = await ValidarLineasAsync(sesion, proveedorId, datos.Lineas, errores, ct);
                    if (falloDeLineas is not null)
                    {
                        return Resultado.Fallo<CompraDto>(falloDeLineas);
                    }

                    lineas = validas!;
                }
                else
                {
                    lineas = [.. lineasActuales.Select(l => new LineaValida(l.Id, l.ConceptoId, l.Cantidad, l.Costo, l.ProductoProveedorId))];
                }

                if (proveedorId != compra.ProveedorId && await ValidarProveedorAsync(sesion, proveedorId, ct) is { } malProveedor)
                {
                    return Resultado.Fallo<CompraDto>(malProveedor);
                }

                // Las líneas que se conservan traen el producto del proveedor anterior: se revalidan contra el nuevo.
                if (!campos.Contains("lineas") && proveedorId != compra.ProveedorId && await ValidarProductosAsync(sesion, proveedorId, lineas, ct) is { } malProducto)
                {
                    return Resultado.Fallo<CompraDto>(malProducto);
                }

                // Solo el almacén que cambia: uno ya guardado que se desactivó después no impide editar lo demás.
                if (almacenId != compra.AlmacenId && await ValidarAlmacenAsync(almacenId, ct) is { } malAlmacen)
                {
                    return Resultado.Fallo<CompraDto>(malAlmacen);
                }

                if ((proveedorId != compra.ProveedorId || documento != compra.DocumentoProveedor) && await DocumentoRepetidoAsync(sesion, proveedorId, documento, id, ct) is { } repetido)
                {
                    return Resultado.Fallo<CompraDto>(repetido);
                }

                var actor = Actor.De(sesion);
                var ahora = Utiles.Truncar(reloj.Ahora);
                var total = lineas.Sum(l => ReglasDeCompra.ImporteDeLinea(l.Cantidad, l.Costo));
                try
                {
                    _ = await sql.EjecutarAsync(
                        "UPDATE com_compra SET proveedor_id = @p, documento_proveedor = @d, fecha_documento = @f, almacen_id = @a, observaciones = @obs, importe_total = @t, " + Utiles.AsignacionDeCambio
                        + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", ct,
                        Utiles.Origen(actor, ahora).Con(("@p", proveedorId), ("@d", documento), ("@f", fecha?.ToDateTime(TimeOnly.MinValue)), ("@a", almacenId), ("@obs", observaciones), ("@t", total), ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<CompraDto>(await DocumentoRepetidoAsync(sesion, proveedorId, documento, id, ct) ?? new ErrorRegla(Reintento.CodigoReintentable, "Otra operación cambió la compra a la vez: vuelva a enviarla."));
                }

                if (campos.Contains("lineas"))
                {
                    // Sin recepciones ninguna otra tabla apunta a las líneas: se reemplazan completas.
                    _ = await sql.EjecutarAsync("DELETE FROM com_compra_linea WHERE compra_id = @c AND empresa_id = @e AND sucursal_id = @s", ct, ("@c", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                    if (await InsertarLineasAsync(sesion, id, lineas, ahora, ct) is { } lineaUsada)
                    {
                        return Resultado.Fallo<CompraDto>(lineaUsada);
                    }
                }

                var anteriores = lineasActuales.Select(l => new LineaValida(l.Id, l.ConceptoId, l.Cantidad, l.Costo, l.ProductoProveedorId)).ToList();
                await registro.BitacoraAsync(
                    "com_compra", id, "actualizar",
                    ValoresDeCambio(compra.ProveedorId, compra.DocumentoProveedor!, compra.FechaDocumento, compra.AlmacenId, compra.Observaciones, compra.ImporteTotal, anteriores, lineas),
                    ValoresDeCambio(proveedorId, documento, fecha, almacenId, observaciones, total, lineas, anteriores), ct);
                var fila = compra with { ProveedorId = proveedorId, DocumentoProveedor = documento, FechaDocumento = fecha, AlmacenId = almacenId, Observaciones = observaciones, ImporteTotal = total };
                var folioPartes = await sql.PrimeroAsync("SELECT folio_serie, folio_numero FROM com_compra WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", l => new FolioPartes(l.GetString(0), l.GetInt64(1)), ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                await registro.EventoAsync(actor, EventosDeCompras.CompraActualizada, CuerpoDeEvento(fila, ReglasDeCompra.Registrada, compra.Version + 1, lineas, folioPartes!.Serie, folioPartes.Numero), ct);
                return await CargarAsync(sesion, id, ct);
            },
            cancelacion);
    }

    /// <summary>
    /// Un lado de la bitácora del cambio (BR-CORE-003): los datos de la compra, el importe total y las líneas que no están igual en el otro lado (cambiadas, quitadas o nuevas). Los nombres de los
    /// campos de costo son los de <see cref="CamposDeCostoEnBitacora"/>, que la consulta oculta sin <c>cat.costo.consultar</c>.
    /// </summary>
    private static Dictionary<string, object?> ValoresDeCambio(
        Guid proveedorId, string documento, DateOnly? fecha, Guid? almacenId, string? observaciones, decimal total, IReadOnlyList<LineaValida> deEsteLado, IReadOnlyList<LineaValida> delOtro)
    {
        var otras = delOtro.ToHashSet();
        return new Dictionary<string, object?>
        {
            ["proveedorId"] = proveedorId,
            ["documentoProveedor"] = documento,
            ["fechaDocumento"] = fecha?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            ["almacenId"] = almacenId,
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
                ["productoProveedorId"] = l.ProductoProveedorId,
            }).ToList(),
        };
    }

    // ---- cancelar y cerrar ----

    public Task<Resultado<CompraDto>> CancelarAsync(SesionActual sesion, Guid id, AccionDeCompra datos, CancellationToken cancelacion) =>
        CambiarEstadoAsync(sesion, id, datos, ReglasDeCompra.Cancelada, false, cancelacion);

    public Task<Resultado<CompraDto>> CerrarAsync(SesionActual sesion, Guid id, AccionDeCompra datos, CancellationToken cancelacion) =>
        CambiarEstadoAsync(sesion, id, datos, ReglasDeCompra.Cerrada, false, cancelacion);

    /// <summary>Cancelar o cerrar la compra de una orden: solo lo hace la orden, dentro de su misma transacción (SPEC-COM-002 §5.3). Por la ruta de compras se niega (<c>com.compra.de_orden</c>).</summary>
    internal Task<Resultado<CompraDto>> CancelarDeOrdenAsync(SesionActual sesion, Guid id, AccionDeCompra datos, CancellationToken cancelacion) =>
        CambiarEstadoAsync(sesion, id, datos, ReglasDeCompra.Cancelada, true, cancelacion);

    internal Task<Resultado<CompraDto>> CerrarDeOrdenAsync(SesionActual sesion, Guid id, AccionDeCompra datos, CancellationToken cancelacion) =>
        CambiarEstadoAsync(sesion, id, datos, ReglasDeCompra.Cerrada, true, cancelacion);

    private Task<Resultado<CompraDto>> CambiarEstadoAsync(SesionActual sesion, Guid id, AccionDeCompra datos, string nuevo, bool deLaOrden, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                var errores = new List<DetalleError>();
                var motivo = Validacion.Texto("motivo", datos.Motivo, 300, errores);
                if (datos.Version is null)
                {
                    errores.Add(new DetalleError("version", "Es obligatoria."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<CompraDto>(ErroresCompras.DatosInvalidos(errores));
                }

                var compra = await ConsultasDeCompra.BloquearAsync(sql, sesion, id, ct);
                if (compra is null)
                {
                    return Resultado.Fallo<CompraDto>(ErroresCompras.NoExiste());
                }

                if (compra.OrdenId is { } deOrden && !deLaOrden)
                {
                    return Resultado.Fallo<CompraDto>(ErroresCompras.CompraDeOrden(deOrden));
                }

                if (compra.Version != datos.Version)
                {
                    return Resultado.Fallo<CompraDto>(ErroresCompras.VersionObsoleta());
                }

                var conRecepciones = await sql.ContarAsync("SELECT COUNT(*) FROM com_recepcion WHERE compra_id = @c AND empresa_id = @e AND sucursal_id = @s", ct, ("@c", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) > 0;
                if (nuevo == ReglasDeCompra.Cancelada)
                {
                    if (conRecepciones)
                    {
                        return Resultado.Fallo<CompraDto>(ErroresCompras.CompraConRecepciones());
                    }

                    if (compra.Estado != ReglasDeCompra.Registrada)
                    {
                        return Resultado.Fallo<CompraDto>(ErroresCompras.CompraTransicion(compra.Estado));
                    }
                }
                else if (compra.Estado != ReglasDeCompra.Parcial)
                {
                    return Resultado.Fallo<CompraDto>(ErroresCompras.CompraTransicion(compra.Estado));
                }

                var actor = Actor.De(sesion);
                var ahora = Utiles.Truncar(reloj.Ahora);
                var columna = nuevo == ReglasDeCompra.Cancelada ? "cancelada_motivo" : "cerrada_motivo";
                _ = await sql.EjecutarAsync(
                    $"UPDATE com_compra SET estado = @est, {columna} = @mot, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", ct,
                    Utiles.Origen(actor, ahora).Con(("@est", nuevo), ("@mot", motivo), ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
                await registro.BitacoraAsync(
                    "com_compra", id, nuevo == ReglasDeCompra.Cancelada ? "cancelar" : "cerrar", new Dictionary<string, object?> { ["estado"] = compra.Estado },
                    new Dictionary<string, object?> { ["estado"] = nuevo, ["motivo"] = motivo, ["folio"] = compra.Folio }, ct);
                await registro.EventoAsync(
                    actor, nuevo == ReglasDeCompra.Cancelada ? EventosDeCompras.CompraCancelada : EventosDeCompras.CompraCerrada,
                    new { compraId = id, folio = compra.Folio, proveedorId = compra.ProveedorId, estado = nuevo, motivo, version = compra.Version + 1 }, ct);
                return await CargarAsync(sesion, id, ct);
            },
            cancelacion);
    }
}
