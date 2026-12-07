using System.Globalization;
using System.Text.Json.Serialization;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Compras.Contratos;
using Plataforma.Compras.Dominio;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Compras.Aplicacion;

public sealed record OrigenDeDocumentoPedido(string? Tipo, Guid? Id);

/// <summary>
/// Cuerpo de <c>POST /com/documentos-proveedor</c> (SPEC-COM-002 §5.4). Las fechas viajan <c>yyyy-MM-dd</c>. <c>subtotal</c> e <c>impuestos</c> son lo que dice el documento; el sistema no calcula impuestos (DN-10).
/// <see cref="AutorizacionId"/> es la de la diferencia fuera de tolerancia, cuando otra persona la resolvió (428).
/// </summary>
public sealed record PeticionDeDocumentoProveedor(
    Guid? DocumentoId, string? Tipo, Guid? ProveedorId, string? FolioProveedor, string? FechaDocumento, string? Vence, decimal? Subtotal, decimal? Impuestos,
    IReadOnlyList<OrigenDeDocumentoPedido>? Origenes, string? Observaciones, Guid? AutorizacionId);

public sealed record CancelacionDeDocumentoProveedor(Guid? MotivoId, int? Version);

public sealed record OrigenDeDocumentoDto(string Tipo, Guid Id, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? ImporteReferencia);

public sealed record DocumentoProveedorDto(
    Guid Id, string Tipo, ProveedorDto Proveedor, string FolioProveedor, string FechaDocumento,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Vence,
    decimal Subtotal, decimal Impuestos, decimal Total,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? ImporteReferencia, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Diferencia,
    string Moneda, IReadOnlyList<OrigenDeDocumentoDto> Origenes, string? Observaciones,
    Guid? AutorizacionId, Guid? PorPagarId, string Estado, string? Motivo, int Version, PersonaDto CreadoPor, DateTimeOffset CreadoEn);

public sealed record FiltroDeDocumentosProveedor(Guid? ProveedorId, string? Tipo, string? Estado, DateTimeOffset? Desde, DateTimeOffset? Hasta);

public sealed record RecepcionSinDocumentoDto(Guid Id, string Folio, Guid CompraId, string CompraFolio, ProveedorDto Proveedor, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? ImporteRecibido, DateTimeOffset CreadoEn);

/// <summary>
/// Documento del proveedor (SPEC-COM-002 §5.4; FR-FIN-007 lado COM; DN-09 a DN-14; RP-COM-04 a 06). La factura liga recepciones y la nota de crédito liga devoluciones, todas del mismo proveedor y sin documento vigente.
/// Una sola transacción: bloquea las compras de los orígenes por identificador (el mismo orden que recepción y devolución), valida, calcula la diferencia contra lo recibido o devuelto, exige autorización si pasa
/// de la tolerancia, guarda y, con FIN habilitado, llama a <see cref="IPorPagar"/> (la transacción es de COM; un fallo de FIN la revierte entera). Orden de bloqueos: compras por id, luego (en FIN) el candado del proveedor.
/// </summary>
public sealed class AdministrarDocumentosProveedor(
    IConexionOperacion operacion, ComandosSql sql, ITerceros terceros, IUsuarios usuarios, IPermisos permisos, IMotivos motivos, IAutorizaciones autorizaciones, IParametros parametros,
    IIntegracionOpcional<IPorPagar> porPagar, RegistroDeCambios registro, IReloj reloj)
{
    public const string TipoDeMotivoDeCancelacion = "cancelacionDocumentoProveedor";
    public const string DocumentoDeAutorizacion = "com.documento_proveedor";
    public const string OrigenEnFin = "com.documento_proveedor";
    private const string Moneda = "MXN";

    private const string Seleccion =
        "SELECT d.id, d.tipo, d.proveedor_id, d.folio_proveedor, d.fecha_documento, d.vence, d.subtotal, d.impuestos, d.total, d.importe_referencia, d.diferencia, d.moneda, d.observaciones, d.autorizacion_id, "
        + "d.por_pagar_id, d.estado, d.motivo, d.huella, d.version, d.creado_por, d.creado_en FROM com_documento_proveedor d ";

    private sealed record Fila(
        Guid Id, string Tipo, Guid ProveedorId, string Folio, DateOnly Fecha, DateOnly? Vence, decimal Subtotal, decimal Impuestos, decimal Total, decimal ImporteReferencia, decimal Diferencia, string Moneda,
        string? Observaciones, Guid? AutorizacionId, Guid? PorPagarId, string Estado, string? Motivo, string Huella, int Version, Guid CreadoPor, DateTimeOffset CreadoEn);

    private static Fila Mapa(System.Data.Common.DbDataReader l) =>
        new(
            l.GetGuid(0), l.GetString(1), l.GetGuid(2), l.GetString(3), DateOnly.FromDateTime(l.GetDateTime(4)), l.IsDBNull(5) ? null : DateOnly.FromDateTime(l.GetDateTime(5)), l.GetDecimal(6), l.GetDecimal(7),
            l.GetDecimal(8), l.GetDecimal(9), l.GetDecimal(10), l.GetString(11), Lectura.TextoONulo(l, 12), Lectura.GuidONulo(l, 13), Lectura.GuidONulo(l, 14), l.GetString(15), Lectura.TextoONulo(l, 16),
            l.GetString(17), l.GetInt32(18), l.GetGuid(19), ComandosSql.Fecha(l, 20));

    private sealed record Origen(string Tipo, Guid Id, Guid CompraId, decimal Importe);

    private static string Texto(DateOnly f) => f.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Huella(PeticionDeDocumentoProveedor d) =>
        Utiles.Huella(
            "documento-proveedor|" + d.DocumentoId + "|" + d.Tipo + "|" + d.ProveedorId + "|" + d.FolioProveedor?.Trim() + "|" + d.FechaDocumento + "|" + d.Vence + "|"
            + (d.Subtotal is { } s ? Utiles.Texto(s) : "-") + "|" + (d.Impuestos is { } i ? Utiles.Texto(i) : "-") + "|" + (d.Observaciones?.Trim() ?? string.Empty) + "|"
            + string.Join(';', (d.Origenes ?? []).OrderBy(o => o.Tipo, StringComparer.Ordinal).ThenBy(o => o.Id).Select(o => o.Tipo + ":" + o.Id)));

    /// <summary>Lo que respalda la autorización de la diferencia: proveedor, tipo, folio, subtotal, impuestos y orígenes (RP-COM-05, DEC-125). Lo ya autorizado no vale para otro documento.</summary>
    private static string HuellaDeAutorizacion(Guid proveedorId, string tipo, string folio, decimal subtotal, decimal impuestos, IReadOnlyList<Origen> origenes) =>
        Utiles.Huella(
            "documento-proveedor-diferencia|" + proveedorId + "|" + tipo + "|" + folio + "|" + Utiles.Texto(subtotal) + "|" + Utiles.Texto(impuestos) + "|"
            + string.Join(';', origenes.OrderBy(o => o.Tipo, StringComparer.Ordinal).ThenBy(o => o.Id).Select(o => o.Tipo + ":" + o.Id)));

    private async Task<bool> PuedeLeerAsync(CancellationToken ct) =>
        await permisos.TieneAsync(PermisosDeCompras.DocumentoProveedorRegistrar, ct) || await permisos.TieneAsync(PermisosDeFinanzas.CxpAdministrar, ct);

    private static DateOnly? Fecha(string campo, string? texto, bool obligatoria, List<DetalleError> errores)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            if (obligatoria)
            {
                errores.Add(new DetalleError(campo, "Es obligatoria."));
            }

            return null;
        }

        if (DateOnly.TryParseExact(texto.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f))
        {
            return f;
        }

        errores.Add(new DetalleError(campo, "Debe ser una fecha yyyy-MM-dd."));
        return null;
    }

    private static decimal Importe(string campo, decimal? valor, bool positivo, List<DetalleError> errores)
    {
        if (valor is not { } v)
        {
            errores.Add(new DetalleError(campo, "Es obligatorio."));
            return 0m;
        }

        if (positivo ? v <= 0 : v < 0)
        {
            errores.Add(new DetalleError(campo, positivo ? "Debe ser mayor que cero." : "No puede ser negativo."));
        }
        else if (!ReglasDeDocumentoProveedor.TieneDosDecimales(v))
        {
            errores.Add(new DetalleError(campo, "Admite como máximo dos decimales."));
        }
        else if (v > Validacion.ImporteMaximo / 2)
        {
            errores.Add(new DetalleError(campo, "Es demasiado grande."));
        }

        return v;
    }

    private async Task<ErrorRegla?> ValidarProveedorAsync(SesionActual sesion, Guid proveedorId, CancellationToken ct)
    {
        var t = await terceros.ObtenerAsync(sesion.EmpresaId, proveedorId, ct);
        return t is null || t.Estado != "activo" || !t.Roles.Contains("proveedor") ? ErroresCompras.ProveedorNoValido() : t.BloqueadoCompras ? ErroresCompras.ProveedorBloqueado() : null;
    }

    // ---- lectura ----

    private async Task<DocumentoProveedorDto> ComoDtoAsync(SesionActual sesion, Fila f, CancellationToken ct)
    {
        var verCosto = await permisos.TieneAsync(PermisosDeCatalogo.CostoConsultar, ct);
        var origenes = await sql.ListarAsync(
            "SELECT origen_tipo, origen_id, importe_referencia FROM com_documento_proveedor_origen WHERE documento_id = @d AND empresa_id = @e AND sucursal_id = @s ORDER BY origen_id",
            l => new OrigenDeDocumentoDto(l.GetString(0), l.GetGuid(1), verCosto ? l.GetDecimal(2) : null), ct, ("@d", f.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        var personas = await usuarios.ObtenerAsync([f.CreadoPor], ct);
        var nombre = (await terceros.ObtenerAsync(sesion.EmpresaId, f.ProveedorId, ct))?.Nombre ?? string.Empty;
        return new DocumentoProveedorDto(
            f.Id, f.Tipo, new ProveedorDto(f.ProveedorId, nombre), f.Folio, Texto(f.Fecha), f.Vence is { } v ? Texto(v) : null, f.Subtotal, f.Impuestos, f.Total, verCosto ? f.ImporteReferencia : null, verCosto ? f.Diferencia : null, f.Moneda,
            origenes, f.Observaciones, f.AutorizacionId, f.PorPagarId, f.Estado, f.Motivo, f.Version, Utiles.Persona(personas, f.CreadoPor), f.CreadoEn);
    }

    public async Task<Resultado<DocumentoProveedorDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (!await PuedeLeerAsync(ct))
        {
            return Resultado.Fallo<DocumentoProveedorDto>(ErroresCompras.PermisoDenegado());
        }

        var f = await sql.PrimeroAsync(Seleccion + "WHERE d.id = @id AND d.empresa_id = @e AND d.sucursal_id = @s", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return f is null ? Resultado.Fallo<DocumentoProveedorDto>(ErroresCompras.NoExiste()) : Resultado.Correcto(await ComoDtoAsync(sesion, f, ct));
    }

    public async Task<Resultado<PaginaDeDatos<DocumentoProveedorDto>>> ListarAsync(SesionActual sesion, FiltroDeDocumentosProveedor filtro, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        if (!await PuedeLeerAsync(ct))
        {
            return Resultado.Fallo<PaginaDeDatos<DocumentoProveedorDto>>(ErroresCompras.PermisoDenegado());
        }

        if (filtro.Tipo is not null && !ReglasDeDocumentoProveedor.EsTipo(filtro.Tipo))
        {
            return Resultado.Fallo<PaginaDeDatos<DocumentoProveedorDto>>(ErroresCompras.DatoInvalido("tipo", "Debe ser factura o notaCredito."));
        }

        if (filtro.Estado is not null and not (ReglasDeDocumentoProveedor.Vigente or ReglasDeDocumentoProveedor.Cancelado))
        {
            return Resultado.Fallo<PaginaDeDatos<DocumentoProveedorDto>>(ErroresCompras.DatoInvalido("estado", "Debe ser vigente o cancelado."));
        }

        var where = " WHERE d.empresa_id = @e AND d.sucursal_id = @s";
        var p = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
        void Condicion(string texto, string nombre, object? valor)
        {
            where += " AND " + texto;
            p.Add((nombre, valor));
        }

        if (filtro.ProveedorId is { } prov)
        {
            Condicion("d.proveedor_id = @prov", "@prov", prov);
        }

        if (filtro.Tipo is not null)
        {
            Condicion("d.tipo = @tipo", "@tipo", filtro.Tipo);
        }

        if (filtro.Estado is not null)
        {
            Condicion("d.estado = @est", "@est", filtro.Estado);
        }

        if (filtro.Desde is { } a)
        {
            Condicion("d.creado_en >= @desde", "@desde", Utiles.Truncar(a));
        }

        if (filtro.Hasta is { } b)
        {
            Condicion("d.creado_en <= @hasta", "@hasta", Utiles.Truncar(b));
        }

        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM com_documento_proveedor d" + where, ct, [.. p]);
        var filas = await sql.ListarAsync(Seleccion + where + " ORDER BY d.creado_en DESC, d.id DESC LIMIT @n OFFSET @o", Mapa, ct, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        var datos = new List<DocumentoProveedorDto>();
        foreach (var f in filas)
        {
            datos.Add(await ComoDtoAsync(sesion, f, ct));
        }

        return Resultado.Correcto(new PaginaDeDatos<DocumentoProveedorDto>(datos, pagina.Pagina, pagina.Tamano, total));
    }

    /// <summary>Las recepciones (no correctivas) de la sucursal que aún no están en un documento vigente, con lo recibido menos lo corregido: lo que la interfaz ofrece al capturar una factura.</summary>
    public async Task<Resultado<PaginaDeDatos<RecepcionSinDocumentoDto>>> ListarRecepcionesSinDocumentoAsync(SesionActual sesion, Guid? proveedorId, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (!await PuedeLeerAsync(ct))
        {
            return Resultado.Fallo<PaginaDeDatos<RecepcionSinDocumentoDto>>(ErroresCompras.PermisoDenegado());
        }

        var where =
            " FROM com_recepcion r JOIN com_compra c ON c.id = r.compra_id WHERE r.empresa_id = @e AND r.sucursal_id = @s AND r.tipo = 'recepcion' "
            + "AND NOT EXISTS (SELECT 1 FROM com_documento_proveedor_origen o WHERE o.origen_tipo = 'com.recepcion' AND o.origen_id = r.id AND o.vigente = 1)";
        var p = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
        if (proveedorId is { } prov)
        {
            where += " AND c.proveedor_id = @prov";
            p.Add(("@prov", prov));
        }

        var total = (int)await sql.ContarAsync("SELECT COUNT(*)" + where, ct, [.. p]);
        var filas = await sql.ListarAsync(
            "SELECT r.id, r.folio, c.id, c.folio, c.proveedor_id, r.creado_en" + where + " ORDER BY r.creado_en DESC, r.id DESC LIMIT @n OFFSET @o",
            l => (Id: l.GetGuid(0), Folio: l.GetString(1), CompraId: l.GetGuid(2), CompraFolio: l.GetString(3), Proveedor: l.GetGuid(4), Creado: ComandosSql.Fecha(l, 5)), ct, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        var datos = new List<RecepcionSinDocumentoDto>();
        var verCosto = await permisos.TieneAsync(PermisosDeCatalogo.CostoConsultar, ct);
        var nombres = new Dictionary<Guid, string>();
        foreach (var f in filas)
        {
            if (!nombres.TryGetValue(f.Proveedor, out var nombre))
            {
                nombre = (await terceros.ObtenerAsync(sesion.EmpresaId, f.Proveedor, ct))?.Nombre ?? string.Empty;
                nombres[f.Proveedor] = nombre;
            }

            datos.Add(new RecepcionSinDocumentoDto(f.Id, f.Folio, f.CompraId, f.CompraFolio, new ProveedorDto(f.Proveedor, nombre), verCosto ? await ImporteDeRecepcionAsync(sesion, f.Id, ct) : null, f.Creado));
        }

        return Resultado.Correcto(new PaginaDeDatos<RecepcionSinDocumentoDto>(datos, pagina.Pagina, pagina.Tamano, total));
    }

    /// <summary>Lo recibido de una recepción menos lo corregido, a costo de compra: lo que se compara contra el subtotal de la factura.</summary>
    private async Task<decimal> ImporteDeRecepcionAsync(SesionActual sesion, Guid recepcionId, CancellationToken ct)
    {
        var originales = await LineasDeRecepcionBase.OriginalesAsync(sql, sesion, recepcionId, ct);
        var acumulados = await LineasDeRecepcionBase.AcumuladosAsync(sql, sesion, [.. originales.Select(o => o.Id)], ct);
        return originales.Sum(o => ReglasDeCompra.ImporteDeLinea(o.Recibida + acumulados[o.Id].CorregidaRecibida, o.Costo));
    }

    /// <summary>Lo devuelto de una devolución a costo de la recepción (el <c>importeAFavor</c> de E1).</summary>
    private async Task<decimal> ImporteDeDevolucionAsync(SesionActual sesion, Guid devolucionId, CancellationToken ct) =>
        (await sql.ListarAsync(
            "SELECT cantidad, costo_recepcion FROM com_devolucion_linea WHERE devolucion_id = @d AND empresa_id = @e AND sucursal_id = @s",
            l => ReglasDeCompra.ImporteDeLinea(l.GetDecimal(0), l.GetDecimal(1)), ct, ("@d", devolucionId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId))).Sum();

    // ---- registrar ----

    public Task<Resultado<DocumentoProveedorDto>> RegistrarAsync(SesionActual sesion, PeticionDeDocumentoProveedor datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(operacion, ct => RegistrarDentroAsync(sesion, datos, ct), cancelacion);
    }

    private async Task<Resultado<DocumentoProveedorDto>> RegistrarDentroAsync(SesionActual sesion, PeticionDeDocumentoProveedor datos, CancellationToken ct)
    {
        if (!await permisos.TieneAsync(PermisosDeCompras.DocumentoProveedorRegistrar, ct))
        {
            return Resultado.Fallo<DocumentoProveedorDto>(ErroresCompras.PermisoDenegado());
        }

        var errores = new List<DetalleError>();
        var id = Validacion.Identificador("documentoId", datos.DocumentoId, errores);
        var tipo = datos.Tipo;
        if (!ReglasDeDocumentoProveedor.EsTipo(tipo))
        {
            errores.Add(new DetalleError("tipo", "Debe ser factura o notaCredito."));
        }

        var proveedorId = Validacion.Identificador("proveedorId", datos.ProveedorId, errores);
        var folio = Validacion.Texto("folioProveedor", datos.FolioProveedor, 50, errores);
        var fecha = Fecha("fechaDocumento", datos.FechaDocumento, true, errores);
        var vence = Fecha("vence", datos.Vence, tipo == ReglasDeDocumentoProveedor.Factura, errores);
        if (tipo == ReglasDeDocumentoProveedor.NotaCredito && datos.Vence is not null)
        {
            errores.Add(new DetalleError("vence", "Una nota de crédito no lleva vencimiento."));
        }

        if (fecha is { } fd && vence is { } vc && vc < fd)
        {
            errores.Add(new DetalleError("vence", "No puede ser anterior a la fecha del documento."));
        }

        var subtotal = Importe("subtotal", datos.Subtotal, true, errores);
        var impuestos = Importe("impuestos", datos.Impuestos, false, errores);
        var observaciones = Validacion.Observaciones("observaciones", datos.Observaciones, 1000, errores);
        if (datos.Origenes is not { Count: > 0 })
        {
            errores.Add(new DetalleError("origenes", "Debe citar al menos un origen."));
        }
        else
        {
            for (var i = 0; i < datos.Origenes.Count; i++)
            {
                if (datos.Origenes[i].Id is not { } oid || oid == Guid.Empty)
                {
                    errores.Add(new DetalleError($"origenes[{i}].id", "Es obligatorio."));
                }
            }

            if (datos.Origenes.Where(o => o.Id is not null).GroupBy(o => (o.Tipo, o.Id)).Any(g => g.Count() > 1))
            {
                errores.Add(new DetalleError("origenes", "Un origen no puede repetirse."));
            }
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<DocumentoProveedorDto>(ErroresCompras.DatosInvalidos(errores));
        }

        var huellaDePeticion = Huella(datos);
        var existente = (await sql.ListarAsync(
            "SELECT id, huella FROM com_documento_proveedor WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", l => (Id: l.GetGuid(0), Huella: l.GetString(1)), ct,
            ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId))).SingleOrDefault();
        if (existente != default)
        {
            return existente.Huella == huellaDePeticion ? await ObtenerSinPermisoAsync(sesion, id, ct) : Resultado.Fallo<DocumentoProveedorDto>(ErroresCompras.DocumentoYaRegistrado(id));
        }

        if (await ValidarProveedorAsync(sesion, proveedorId, ct) is { } malProveedor)
        {
            return Resultado.Fallo<DocumentoProveedorDto>(malProveedor);
        }

        var tipoDeOrigen = ReglasDeDocumentoProveedor.OrigenDe(tipo!);
        var origenes = new List<Origen>();
        for (var i = 0; i < datos.Origenes!.Count; i++)
        {
            var o = datos.Origenes[i];
            if (o.Tipo != tipoDeOrigen)
            {
                return Resultado.Fallo<DocumentoProveedorDto>(ErroresCompras.DocumentoOrigenNoValido($"origenes[{i}].tipo", tipo == ReglasDeDocumentoProveedor.Factura ? "Una factura liga recepciones." : "Una nota de crédito liga devoluciones."));
            }

            var compraId = tipoDeOrigen == ReglasDeDocumentoProveedor.OrigenRecepcion
                ? (await sql.ListarAsync(
                    "SELECT compra_id FROM com_recepcion WHERE id = @id AND tipo = 'recepcion' AND empresa_id = @e AND sucursal_id = @s", l => l.GetGuid(0), ct,
                    ("@id", o.Id!.Value), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId))).Cast<Guid?>().SingleOrDefault()
                : (await sql.ListarAsync(
                    "SELECT r.compra_id FROM com_devolucion d JOIN com_recepcion r ON r.id = d.recepcion_id WHERE d.id = @id AND d.empresa_id = @e AND d.sucursal_id = @s", l => l.GetGuid(0), ct,
                    ("@id", o.Id!.Value), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId))).Cast<Guid?>().SingleOrDefault();
            if (compraId is null)
            {
                return Resultado.Fallo<DocumentoProveedorDto>(ErroresCompras.DocumentoOrigenNoValido($"origenes[{i}].id", "No existe en esta sucursal o no se puede documentar."));
            }

            origenes.Add(new Origen(tipoDeOrigen, o.Id.Value, compraId.Value, 0m));
        }

        // Las compras de los orígenes, por identificador (el orden de recepción y devolución, COM-001): dos documentos que ligan lo mismo se serializan aquí.
        foreach (var compraId in origenes.Select(o => o.CompraId).Distinct().Order())
        {
            var compra = await ConsultasDeCompra.BloquearAsync(sql, sesion, compraId, ct);
            if (compra is null || compra.ProveedorId != proveedorId)
            {
                var campo = origenes.FindIndex(o => o.CompraId == compraId);
                return Resultado.Fallo<DocumentoProveedorDto>(ErroresCompras.DocumentoOrigenNoValido($"origenes[{campo}].id", "Es de otro proveedor."));
            }
        }

        foreach (var o in origenes)
        {
            var ya = (await sql.ListarAsync(
                "SELECT documento_id FROM com_documento_proveedor_origen WHERE origen_tipo = @t AND origen_id = @o AND vigente = 1 AND empresa_id = @e", l => l.GetGuid(0), ct,
                ("@t", o.Tipo), ("@o", o.Id), ("@e", sesion.EmpresaId))).Cast<Guid?>().FirstOrDefault();
            if (ya is { } documentoExistente)
            {
                return Resultado.Fallo<DocumentoProveedorDto>(ErroresCompras.DocumentoOrigenYaDocumentado(documentoExistente));
            }
        }

        var repetido = (await sql.ListarAsync(
            "SELECT id FROM com_documento_proveedor WHERE empresa_id = @e AND proveedor_id = @p AND tipo = @t AND folio_vigente = @f", l => l.GetGuid(0), ct,
            ("@e", sesion.EmpresaId), ("@p", proveedorId), ("@t", tipo), ("@f", folio))).Cast<Guid?>().FirstOrDefault();
        if (repetido is { } documentoRepetido)
        {
            return Resultado.Fallo<DocumentoProveedorDto>(ErroresCompras.DocumentoRepetido(documentoRepetido));
        }

        // Lo recibido (menos correcciones) o lo devuelto, a costo de compra, de cada origen.
        var conImporte = new List<Origen>();
        foreach (var o in origenes)
        {
            var importe = o.Tipo == ReglasDeDocumentoProveedor.OrigenRecepcion ? await ImporteDeRecepcionAsync(sesion, o.Id, ct) : await ImporteDeDevolucionAsync(sesion, o.Id, ct);
            conImporte.Add(o with { Importe = importe });
        }

        var referencia = conImporte.Sum(o => o.Importe);
        var diferencia = ReglasDeDocumentoProveedor.Diferencia(subtotal, referencia);
        var tolerancia = await parametros.ObtenerAsync(ParametrosDeCompras.ToleranciaDocumentoProveedor, ct);
        var limite = tolerancia.EsCorrecto ? tolerancia.Valor.Numero : 0m;
        Guid? autorizacionId = null;
        if (ReglasDeDocumentoProveedor.FueraDeTolerancia(diferencia, limite))
        {
            var huellaAut = HuellaDeAutorizacion(proveedorId, tipo!, folio, subtotal, impuestos, conImporte);
            var nombreDeProveedor = (await terceros.ObtenerAsync(sesion.EmpresaId, proveedorId, ct))?.Nombre ?? string.Empty;
            var autorizada = await autorizaciones.ExigirAsync(
                new PeticionDeAutorizacion(
                    PermisosDeCompras.DocumentoProveedorAutorizarDiferencia, DocumentoDeAutorizacion, Utiles.IdentificadorDe(DocumentoDeAutorizacion + "|" + huellaAut), Math.Abs(diferencia), UnidadDeValor.Importe, 0m, true,
                    datos.AutorizacionId, null, "Autorizar la diferencia del documento del proveedor",
                    [new DetalleDeAutorizacion("Tipo", tipo!), new DetalleDeAutorizacion("Folio del proveedor", folio), new DetalleDeAutorizacion("Proveedor", nombreDeProveedor)]),
                ct);
            if (!autorizada.EsCorrecto)
            {
                return Resultado.Fallo<DocumentoProveedorDto>(autorizada.Error!);
            }

            autorizacionId = autorizada.Valor;
        }

        var total = subtotal + impuestos;
        Guid? porPagarId = null;
        if (await porPagar.ObtenerAsync(ct) is { } fin)
        {
            var origenFin = new OrigenDeOperacion(OrigenEnFin, id);
            if (tipo == ReglasDeDocumentoProveedor.Factura)
            {
                var r = await fin.RegistrarDocumentoAsync(proveedorId, origenFin, folio, fecha!.Value, vence!.Value, total, Moneda, ct);
                if (!r.EsCorrecto)
                {
                    return Resultado.Fallo<DocumentoProveedorDto>(r.Error!);
                }

                porPagarId = r.Valor.DocumentoPorPagarId;
            }
            else
            {
                var r = await fin.RegistrarSaldoFavorAsync(proveedorId, origenFin, total, ct);
                if (!r.EsCorrecto)
                {
                    return Resultado.Fallo<DocumentoProveedorDto>(r.Error!);
                }

                porPagarId = r.Valor.SaldoFavorId;
            }
        }

        var actor = Actor.De(sesion);
        var ahora = Utiles.Truncar(reloj.Ahora);
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO com_documento_proveedor (id, empresa_id, sucursal_id, tipo, proveedor_id, folio_proveedor, fecha_documento, vence, subtotal, impuestos, total, importe_referencia, diferencia, moneda, observaciones, "
                + "autorizacion_id, por_pagar_id, estado, huella, " + Utiles.ColumnasDeCreacion + ") VALUES (@id, @e, @s, @t, @p, @f, @fd, @v, @sub, @imp, @tot, @ref, @dif, @m, @obs, @aut, @pp, 'vigente', @h, "
                + Utiles.ValoresDeCreacion + ")",
                ct,
                Utiles.Origen(actor, ahora).Con(
                    ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@t", tipo), ("@p", proveedorId), ("@f", folio), ("@fd", fecha!.Value.ToDateTime(TimeOnly.MinValue)),
                    ("@v", vence?.ToDateTime(TimeOnly.MinValue)), ("@sub", subtotal), ("@imp", impuestos), ("@tot", total), ("@ref", referencia), ("@dif", diferencia), ("@m", Moneda), ("@obs", observaciones),
                    ("@aut", autorizacionId), ("@pp", porPagarId), ("@h", huellaDePeticion)));
            foreach (var o in conImporte)
            {
                _ = await sql.EjecutarAsync(
                    "INSERT INTO com_documento_proveedor_origen (id, empresa_id, sucursal_id, documento_id, origen_tipo, origen_id, importe_referencia, vigente, creado_en) VALUES (@oid, @e, @s, @d, @t, @o, @i, 1, @ahora)",
                    ct, ("@oid", Guid.CreateVersion7()), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@d", id), ("@t", o.Tipo), ("@o", o.Id), ("@i", o.Importe), ("@ahora", ahora));
            }
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            return Resultado.Fallo<DocumentoProveedorDto>(new ErrorRegla(Reintento.CodigoReintentable, "Otra operación registró el mismo documento a la vez: vuelva a enviarlo."));
        }

        await registro.BitacoraAsync(
            "com_documento_proveedor", id, "registrar", null,
            new Dictionary<string, object?>
            {
                ["tipo"] = tipo,
                ["folioProveedor"] = folio,
                ["proveedorId"] = proveedorId,
                ["subtotal"] = subtotal,
                ["impuestos"] = impuestos,
                ["total"] = total,
                [CamposDeCostoEnBitacora.ImporteReferenciaDeDocumento] = referencia,
                [CamposDeCostoEnBitacora.DiferenciaDeDocumento] = diferencia,
                ["origenes"] = conImporte.Select(o => o.Tipo + ":" + o.Id).ToList(),
                ["porPagarId"] = porPagarId,
            },
            ct, autorizacionId);
        await registro.EventoAsync(
            actor, EventosDeCompras.DocumentoProveedorRegistrado,
            new
            {
                documentoId = id,
                tipo,
                proveedorId,
                folioProveedor = folio,
                fechaDocumento = Texto(fecha!.Value),
                vence = vence is { } v ? Texto(v) : null,
                subtotal,
                impuestos,
                total,
                importeReferencia = referencia,
                diferencia,
                origenes = conImporte.Select(o => new { tipo = o.Tipo, id = o.Id, importeReferencia = o.Importe }).ToList(),
                autorizacionId,
                porPagarId,
                estado = ReglasDeDocumentoProveedor.Vigente,
                version = 1,
            },
            ct);
        return await ObtenerSinPermisoAsync(sesion, id, ct);
    }

    private async Task<Resultado<DocumentoProveedorDto>> ObtenerSinPermisoAsync(SesionActual sesion, Guid id, CancellationToken ct)
    {
        var f = await sql.PrimeroAsync(Seleccion + "WHERE d.id = @id AND d.empresa_id = @e AND d.sucursal_id = @s", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return f is null ? Resultado.Fallo<DocumentoProveedorDto>(ErroresCompras.NoExiste()) : Resultado.Correcto(await ComoDtoAsync(sesion, f, ct));
    }

    // ---- cancelar ----

    public Task<Resultado<DocumentoProveedorDto>> CancelarAsync(SesionActual sesion, Guid id, CancelacionDeDocumentoProveedor datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                if (!await permisos.TieneAsync(PermisosDeCompras.DocumentoProveedorRegistrar, ct))
                {
                    return Resultado.Fallo<DocumentoProveedorDto>(ErroresCompras.PermisoDenegado());
                }

                var errores = new List<DetalleError>();
                var motivoId = Validacion.Identificador("motivoId", datos.MotivoId, errores);
                if (datos.Version is null)
                {
                    errores.Add(new DetalleError("version", "Es obligatoria."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<DocumentoProveedorDto>(ErroresCompras.DatosInvalidos(errores));
                }

                if (!await motivos.ExisteActivoDeTipoAsync(sesion.EmpresaId, motivoId, TipoDeMotivoDeCancelacion, ct))
                {
                    return Resultado.Fallo<DocumentoProveedorDto>(ErroresCompras.DatoInvalido("motivoId", "No es un motivo activo del tipo cancelacionDocumentoProveedor del catálogo."));
                }

                // Mismo orden que registrar: primero las compras de los orígenes (los orígenes de un documento no cambian), después el documento.
                var origenes = await sql.ListarAsync(
                    "SELECT origen_tipo, origen_id FROM com_documento_proveedor_origen WHERE documento_id = @d AND empresa_id = @e AND sucursal_id = @s", l => (Tipo: l.GetString(0), Id: l.GetGuid(1)), ct,
                    ("@d", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                if (origenes.Count == 0)
                {
                    return Resultado.Fallo<DocumentoProveedorDto>(ErroresCompras.NoExiste());
                }

                var compras = new List<Guid>();
                foreach (var o in origenes)
                {
                    var compra = o.Tipo == ReglasDeDocumentoProveedor.OrigenRecepcion
                        ? await sql.ListarAsync("SELECT compra_id FROM com_recepcion WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", l => l.GetGuid(0), ct, ("@id", o.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId))
                        : await sql.ListarAsync(
                            "SELECT r.compra_id FROM com_devolucion d JOIN com_recepcion r ON r.id = d.recepcion_id WHERE d.id = @id AND d.empresa_id = @e AND d.sucursal_id = @s", l => l.GetGuid(0), ct,
                            ("@id", o.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                    compras.AddRange(compra);
                }

                foreach (var compraId in compras.Distinct().Order())
                {
                    _ = await ConsultasDeCompra.BloquearAsync(sql, sesion, compraId, ct);
                }

                var documento = await sql.PrimeroAsync(Seleccion + "WHERE d.id = @id AND d.empresa_id = @e AND d.sucursal_id = @s FOR UPDATE", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                if (documento is null)
                {
                    return Resultado.Fallo<DocumentoProveedorDto>(ErroresCompras.NoExiste());
                }

                if (documento.Version != datos.Version)
                {
                    return Resultado.Fallo<DocumentoProveedorDto>(ErroresCompras.VersionObsoleta());
                }

                if (documento.Estado != ReglasDeDocumentoProveedor.Vigente)
                {
                    return Resultado.Fallo<DocumentoProveedorDto>(ErroresCompras.DocumentoEstadoNoValido(documento.Estado));
                }

                // RP-COM-06: solo si FIN acepta cancelar (sin pagos ni aplicaciones). Un documento sin adeudo en FIN (FIN estaba deshabilitado al registrar) se cancela sin llamarlo.
                if (documento.PorPagarId is not null)
                {
                    if (await porPagar.ObtenerAsync(ct) is not { } fin)
                    {
                        return Resultado.Fallo<DocumentoProveedorDto>(ErroresCompras.DocumentoFinNoDisponible());
                    }

                    var cancelado = await fin.CancelarAsync(new OrigenDeOperacion(OrigenEnFin, id), ct);
                    if (!cancelado.EsCorrecto)
                    {
                        return Resultado.Fallo<DocumentoProveedorDto>(cancelado.Error!.Codigo == "fin.por_pagar.con_aplicaciones" ? ErroresCompras.DocumentoConPagos() : cancelado.Error);
                    }
                }

                var descripcion = await motivos.DescripcionAsync(sesion.EmpresaId, motivoId, ct) ?? TipoDeMotivoDeCancelacion;
                var actor = Actor.De(sesion);
                var ahora = Utiles.Truncar(reloj.Ahora);
                _ = await sql.EjecutarAsync(
                    "UPDATE com_documento_proveedor SET estado = 'cancelado', motivo_id = @mid, motivo = @mot, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", ct,
                    Utiles.Origen(actor, ahora).Con(("@mid", motivoId), ("@mot", descripcion), ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
                _ = await sql.EjecutarAsync("UPDATE com_documento_proveedor_origen SET vigente = NULL WHERE documento_id = @id AND empresa_id = @e AND sucursal_id = @s", ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                await registro.BitacoraAsync(
                    "com_documento_proveedor", id, "cancelar", new Dictionary<string, object?> { ["estado"] = documento.Estado },
                    new Dictionary<string, object?> { ["estado"] = ReglasDeDocumentoProveedor.Cancelado, ["motivoId"] = motivoId, ["motivo"] = descripcion, ["folioProveedor"] = documento.Folio, ["porPagarId"] = documento.PorPagarId }, ct);
                await registro.EventoAsync(
                    actor, EventosDeCompras.DocumentoProveedorCancelado,
                    new { documentoId = id, tipo = documento.Tipo, proveedorId = documento.ProveedorId, folioProveedor = documento.Folio, porPagarId = documento.PorPagarId, motivoId, estado = ReglasDeDocumentoProveedor.Cancelado, version = documento.Version + 1 }, ct);
                return await ObtenerSinPermisoAsync(sesion, id, ct);
            },
            cancelacion);
    }
}
