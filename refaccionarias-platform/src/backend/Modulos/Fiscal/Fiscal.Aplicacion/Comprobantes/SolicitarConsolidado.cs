using System.Security.Cryptography;
using System.Text;
using Plataforma.Compartido;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Plataforma.Fiscal.Contratos;
using Plataforma.Fiscal.Dominio.Armado;
using Plataforma.Fiscal.Dominio.Xml;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Fiscal.Aplicacion.Comprobantes;

/// <summary>Cuerpo de <c>POST /comprobantes/consolidado</c> (SPEC-VEN-004 §5; IT-613).</summary>
public sealed record PeticionDeConsolidado(Guid? ComprobanteId, Guid? ClienteId, IReadOnlyList<Guid>? DocumentoIds, string? UsoCfdi, string? FormaPago);

/// <summary>
/// Factura consolidada (SPEC-VEN-004 §4 a §8, US-VEN-030b, FR-FIS-012; BR-FIS-002): un solo <c>ingreso</c> con las líneas de varios documentos del mismo cliente y una fila <c>ampara</c> por
/// documento, en <b>una</b> transacción. Cada documento pasa las reglas de la factura individual; las devoluciones anteriores siguen F6 (se factura completo y cada devolución saca su
/// egreso sobre este comprobante). Si uno falla no se crea nada ni se gasta folio. Sin campos fiscales por unidad (DV2-18).
/// </summary>
public sealed partial class SolicitarComprobante
{
    /// <summary>Tope técnico de documentos por consolidado (IT-613 D4): sin valor de negocio, acota el armado y la validación del XML.</summary>
    public const int MaximoDeDocumentos = 100;

    private const string PuntoDeGuardadoConsolidado = "fis_consolidado";

    public async Task<Resultado<ResultadoDeSolicitud>> SolicitarConsolidadoAsync(SesionActual sesion, PeticionDeConsolidado p, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(p);
        var errores = new List<DetalleError>();
        if (p.ComprobanteId is not { } comprobanteId || comprobanteId == Guid.Empty)
        {
            errores.Add(new DetalleError("comprobanteId", "Es obligatorio."));
        }

        if (p.ClienteId is not { } clienteId || clienteId == Guid.Empty)
        {
            errores.Add(new DetalleError("clienteId", "Es obligatorio."));
        }

        if (p.DocumentoIds is not { Count: > 0 } ids)
        {
            errores.Add(new DetalleError("documentoIds", "Es obligatorio y lleva al menos un documento."));
        }
        else if (ids.Any(i => i == Guid.Empty) || ids.Distinct().Count() != ids.Count)
        {
            errores.Add(new DetalleError("documentoIds", "Cada documento va una sola vez y con identificador."));
        }
        else if (ids.Count > MaximoDeDocumentos)
        {
            errores.Add(new DetalleError("documentoIds", $"Como máximo {MaximoDeDocumentos} documentos por comprobante."));
        }

        if (string.IsNullOrWhiteSpace(p.UsoCfdi))
        {
            errores.Add(new DetalleError("usoCfdi", "Es obligatorio."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.DatosInvalidos(errores));
        }

        var documentoIds = p.DocumentoIds!;
        var r = await operacion.EjecutarAsync(ct => ConsolidarEnTransaccionAsync(sesion, p, p.ComprobanteId!.Value, p.ClienteId!.Value, documentoIds, ct), cancelacion);
        if (r.EsCorrecto || r.Error!.Codigo != Carrera)
        {
            return r;
        }

        // Otra petición ganó la llave única de algún documento (BR-FIS-002) o el identificador: se responde con lo que quedó confirmado.
        return await ConsolidadoExistenteAsync(sesion, p.ComprobanteId!.Value, documentoIds, cancelacion)
            ?? Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.YaAmparado(null));
    }

    private async Task<Resultado<ResultadoDeSolicitud>> ConsolidarEnTransaccionAsync(
        SesionActual sesion, PeticionDeConsolidado p, Guid comprobanteId, Guid clienteId, IReadOnlyList<Guid> documentoIds, CancellationToken ct)
    {
        if (await ConsolidadoExistenteAsync(sesion, comprobanteId, documentoIds, ct) is { } existente)
        {
            return existente;
        }

        // ---------- preparación ----------
        var emisor = Utiles.Primero(await sql.ListarAsync(
            "SELECT rfc, nombre, regimen_fiscal, ambiente, proveedor FROM fis_emisor WHERE empresa_id = @e",
            l => new EmisorLeido(l.GetString(0), l.GetString(1), l.GetString(2), l.GetString(3), Utiles.TextoONulo(l, 4)), ct, ("@e", sesion.EmpresaId)));
        var sucursal = Utiles.Primero(await sql.ListarAsync(
            "SELECT codigo_postal, zona_horaria FROM fis_sucursal WHERE empresa_id = @e AND sucursal_id = @s",
            l => Tuple.Create(l.GetString(0), l.GetString(1)), ct, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
        if (emisor is null || sucursal is null)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.EmisorIncompleto());
        }

        if (emisor.Proveedor is null || !proveedores.Any(x => string.Equals(x.Clave, emisor.Proveedor, StringComparison.Ordinal)))
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.ProveedorNoConfigurado());
        }

        var version = await catalogos.VigenteAsync(ct);
        if (version is null)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.CatalogoNoCargado());
        }

        // ---------- cada documento, con las reglas de la factura individual ----------
        var facturarCredito = (await parametros.ObtenerAsync(ParametrosDeFiscal.FacturarCredito, ct)) is { EsCorrecto: true } fc && fc.Valor.EsVerdadero;
        var integrados = new List<DocumentoParaIntegracion>();
        foreach (var documentoId in documentoIds)
        {
            var integrado = await documentos.ObtenerAsync(sesion.EmpresaId, sesion.SucursalId, documentoId, ct);
            if (integrado is null)
            {
                return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.NoExiste("Documento"));
            }

            var doc = integrado.Documento;
            if (doc.Cliente.Id != clienteId)
            {
                return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.OtroCliente(documentoId));
            }

            if (await lectura.QuienAmparaAsync(sesion.EmpresaId, sesion.SucursalId, documentoId, ct) is { } amparaId)
            {
                var vivo = await lectura.ObtenerAsync(sesion.EmpresaId, sesion.SucursalId, amparaId, ct);
                return Resultado.Fallo<ResultadoDeSolicitud>(vivo is not null && !string.Equals(vivo.Tipo, Tipo, StringComparison.Ordinal)
                    ? ErroresFiscales.EnFacturaGlobal(documentoId)
                    : ErroresFiscales.YaAmparado(vivo));
            }

            if (ValidarDocumento(doc) is { } errorDeDocumento)
            {
                return Resultado.Fallo<ResultadoDeSolicitud>(errorDeDocumento);
            }

            if (doc.ACredito && !facturarCredito)
            {
                return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.CreditoNoHabilitado());
            }

            integrados.Add(integrado);
        }

        if (integrados.Select(i => i.Documento.PreciosConImpuesto).Distinct().Count() > 1)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.DatoInvalido("documentoIds", "Los documentos no expresan sus precios igual (con y sin impuesto): facture por separado."));
        }

        // ---------- receptor: el cliente, con sus datos fiscales (BR-FIS-001: la venta no se bloquea, solo esta factura) ----------
        var receptor = await EsPublicoEnGeneralAsync(sesion.EmpresaId, clienteId, ct)
            ? null
            : Utiles.Primero(await sql.ListarAsync(
                "SELECT rfc, nombre, regimen_fiscal, codigo_postal, version FROM fis_receptor WHERE empresa_id = @e AND tercero_id = @t",
                l => new ReceptorLeido(l.GetString(0), l.GetString(1), l.GetString(2), l.GetString(3), l.GetInt32(4)), ct, ("@e", sesion.EmpresaId), ("@t", clienteId)));
        if (receptor is null)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.ReceptorSinDatos());
        }

        // ---------- fecha local de expedición ----------
        var ahora = Utiles.Truncar(reloj.Ahora);
        if (ZonasHorarias.Buscar(sucursal.Item2) is not { } zona)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.EmisorIncompleto());
        }

        var local = TimeZoneInfo.ConvertTime(ahora, zona).DateTime;
        var fecha = new DateTime(local.Year, local.Month, local.Day, local.Hour, local.Minute, local.Second, DateTimeKind.Unspecified);
        var dia = DateOnly.FromDateTime(fecha);

        // ---------- claves por línea y forma de pago, documento por documento ----------
        var lineas = new List<LineaParaFactura>();
        var origenes = new List<(Guid DocumentoId, Guid LineaId)>();
        FormaElegida? formaComun = null;
        foreach (var integrado in integrados)
        {
            var doc = integrado.Documento;
            var preparadas = await PrepararLineasAsync(sesion.EmpresaId, doc, version.Id, dia, ct);
            if (!preparadas.EsCorrecto)
            {
                return Resultado.Fallo<ResultadoDeSolicitud>(preparadas.Error!);
            }

            lineas.AddRange(preparadas.Valor);
            origenes.AddRange(doc.Lineas.Select(l => (doc.Id, l.Id)));

            // D1: la pareja forma y método se resuelve por documento; si no coincide en todos, no se inventa una regla fiscal.
            var forma = await FormaDePagoAsync(sesion, integrado, p.FormaPago, ct);
            if (!forma.EsCorrecto)
            {
                return Resultado.Fallo<ResultadoDeSolicitud>(forma.Error!);
            }

            if (formaComun is not null && formaComun != forma.Valor)
            {
                return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.FormaPagoDistinta());
            }

            formaComun = forma.Valor;
        }

        var uso = await catalogos.EvaluarUnaAsync(version.Id, CatalogosDelSat.UsoCfdi, p.UsoCfdi!, dia, ct);
        if (uso.Estado != EstadoDeClave.Vigente)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.DatoInvalido("usoCfdi", "No existe o no está vigente en el catálogo cargado."));
        }

        // ---------- certificado ----------
        var certificado = Utiles.Primero(await sql.ListarAsync(
            "SELECT id, numero, certificado FROM fis_certificado WHERE empresa_id = @e AND estado = 'activo'",
            l => Tuple.Create(l.GetGuid(0), l.GetString(1), Utiles.Bytes(l, 2)), ct, ("@e", sesion.EmpresaId)));
        var capacidades = proveedores.First(x => string.Equals(x.Clave, emisor.Proveedor, StringComparison.Ordinal)).Capacidades;
        var sellaElProveedor = !capacidades.SellaElEmisor;
        var llave = sellaElProveedor ? Resultado.Correcto(Array.Empty<byte>()) : await certificados.LlaveActivaAsync(sesion.EmpresaId, ct);
        if ((certificado is null && !sellaElProveedor) || !llave.EsCorrecto)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.CertificadoNoDisponible());
        }

        var tope = await TopeDeCentavosAsync(ct);
        var totalDeDocumentos = integrados.Sum(i => i.Documento.Total);

        // ---------- folio interno, armado y sello (un rechazo de aquí en adelante vuelve al punto de guardado: ni folio ni filas) ----------
        var transaccion = operacion.Transaccion!;
        await transaccion.SaveAsync(PuntoDeGuardadoConsolidado, ct);
        async Task<Resultado<ResultadoDeSolicitud>> Revertir(ErrorRegla error)
        {
            await transaccion.RollbackAsync(PuntoDeGuardadoConsolidado, ct);
            return Resultado.Fallo<ResultadoDeSolicitud>(error);
        }

        var folio = await folios.SiguienteAsync(sesion.SucursalId, TipoDeFolio, ct);
        if (!folio.EsCorrecto)
        {
            return await Revertir(folio.Error!);
        }

        var serie = folio.Valor.Prefijo;
        var numeroDeFolio = folio.Valor.Texto.StartsWith(serie, StringComparison.Ordinal) ? folio.Valor.Texto[serie.Length..].TrimStart('-') : folio.Valor.Texto;
        var encabezado = new EncabezadoDeComprobante(
            ValoresDeLaGlobal.TipoDeComprobante, serie, numeroDeFolio, fecha, formaComun!.Forma, formaComun.Metodo, sucursal.Item1, ValoresDeLaGlobal.Exportacion,
            new Emisor(emisor.Rfc, emisor.Nombre, emisor.Regimen), new Receptor(receptor.Rfc, receptor.Nombre, receptor.CodigoPostal, receptor.Regimen, p.UsoCfdi!), null, null);
        var armado = ArmadorDeIngreso.Armar(encabezado, lineas, totalDeDocumentos, integrados[0].Documento.PreciosConImpuesto, tope, capacidades.DescuentoPorConcepto);
        if (armado.Error is { } errorDeArmado)
        {
            return await Revertir(errorDeArmado.Codigo == ErroresFiscales.CodigoNoCuadra
                ? ErroresFiscales.NoCuadra(errorDeArmado.Mensaje, totalDeDocumentos)
                : ErroresFiscales.DeArmado(errorDeArmado.Codigo, errorDeArmado.Mensaje));
        }

        var comprobante = armado.Comprobante!;
        byte[] xml;
        if (sellaElProveedor)
        {
            var solicitud = ConvertidorDeSolicitud.Convertir(comprobante, await EmisorEnProveedor.LeerAsync(sql, sesion.EmpresaId, emisor.Proveedor, emisor.Ambiente, ct));
            if (solicitud.Error is { } errorDeSolicitud)
            {
                return await Revertir(ErroresFiscales.DeArmado(errorDeSolicitud.Codigo, errorDeSolicitud.Mensaje));
            }

            xml = solicitud.Bytes!;
        }
        else
        {
            var sellado = Sellar(comprobante, certificado!.Item3, llave.Valor);
            if (sellado.Sellado is null)
            {
                return await Revertir(ErroresFiscales.DeArmado(sellado.Errores[0].Codigo, sellado.Errores[0].Mensaje));
            }

            xml = Encoding.UTF8.GetBytes(sellado.Sellado.Xml);
        }

        var sha = SHA256.HashData(xml);

        // ---------- escritura ----------
        var origen = Utiles.Origen(sesion, ahora);
        var es = new (string, object?)[] { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO fis_comprobante (id, empresa_id, sucursal_id, tipo, estado, requiere_atencion, ambiente, proveedor, serie, folio, fecha, zona_horaria, emisor_rfc, emisor_nombre, emisor_regimen, " +
                "lugar_expedicion, receptor_tercero_id, receptor_rfc, receptor_nombre, receptor_regimen, receptor_codigo_postal, uso_cfdi, forma_pago, metodo_pago, moneda, subtotal, descuento, impuestos, total, " +
                "ajuste_total, certificado_id, certificado_numero, catalogo_version_id, armado_numero, creado_en, creado_por, dispositivo_id, version) VALUES (@id, @e, @s, @tipo, 'pendiente', 0, " +
                "@amb, @prov, @serie, @folio, @fecha, @zona, @erfc, @enom, @ereg, @lugar, @rter, @rrfc, @rnom, @rreg, @rcp, @uso, @forma, @metodo, @moneda, @sub, @desc, @imp, @total, @ajuste, @cert, @certnum, @cat, 1, " +
                "@ahora, @u, @dsp, 1)",
                ct,
                [.. origen, .. es, ("@id", comprobanteId), ("@tipo", Tipo), ("@amb", emisor.Ambiente), ("@prov", emisor.Proveedor), ("@serie", serie), ("@folio", numeroDeFolio), ("@fecha", fecha),
                    ("@zona", sucursal.Item2), ("@erfc", emisor.Rfc), ("@enom", comprobante.Encabezado.Emisor.Nombre), ("@ereg", emisor.Regimen), ("@lugar", sucursal.Item1), ("@rter", clienteId),
                    ("@rrfc", receptor.Rfc), ("@rnom", comprobante.Encabezado.Receptor.Nombre), ("@rreg", receptor.Regimen), ("@rcp", receptor.CodigoPostal), ("@uso", p.UsoCfdi), ("@forma", formaComun.Forma),
                    ("@metodo", formaComun.Metodo), ("@moneda", FormatoFiscal.Moneda), ("@sub", comprobante.SubTotal), ("@desc", comprobante.Descuento ?? 0m),
                    ("@imp", comprobante.TotalImpuestosTrasladados ?? 0m), ("@total", comprobante.Total), ("@ajuste", comprobante.AjusteTotal), ("@cert", certificado?.Item1), ("@certnum", certificado?.Item2),
                    ("@cat", version.Id)]);

            // En orden de identificador: dos consolidados que comparten documentos toman las llaves únicas en el mismo orden.
            foreach (var doc in integrados.Select(i => i.Documento).OrderBy(d => d.Id))
            {
                _ = await sql.EjecutarAsync(
                    "INSERT INTO fis_comprobante_documento (id, empresa_id, sucursal_id, comprobante_id, documento_venta_id, documento_folio, papel, total, activo, creado_en, creado_por, dispositivo_id, version) " +
                    "VALUES (@id, @e, @s, @c, @d, @dfolio, 'ampara', @total, 1, @ahora, @u, @dsp, 1)",
                    ct, [.. origen, .. es, ("@id", identificadores.Nuevo()), ("@c", comprobanteId), ("@d", doc.Id), ("@dfolio", doc.Folio), ("@total", doc.Total)]);
            }
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            return await Revertir(new ErrorRegla(Carrera, "Otra petición facturó alguno de los documentos al mismo tiempo."));
        }

        await InsertarConceptosAsync(origen, es, comprobanteId, origenes, comprobante, ct);
        _ = await sql.EjecutarAsync(
            "INSERT INTO fis_comprobante_xml (id, empresa_id, sucursal_id, comprobante_id, tipo, numero, contenido, sha256, creado_en, creado_por, dispositivo_id) " +
            "VALUES (@id, @e, @s, @c, @tipoxml, 1, @x, @sha, @ahora, @u, @dsp)",
            ct, [.. origen, .. es, ("@id", identificadores.Nuevo()), ("@c", comprobanteId), ("@tipoxml", sellaElProveedor ? "solicitud" : "sellado"), ("@x", xml), ("@sha", sha)]);
        _ = await sql.EjecutarAsync(
            "INSERT INTO fis_cola (id, empresa_id, sucursal_id, operacion, comprobante_id, estado, intentos, proximo_en, creado_en, creado_por, dispositivo_id, version) " +
            "VALUES (@id, @e, @s, 'timbrar', @c, 'pendiente', 0, @ahora, @ahora, @u, @dsp, 1)",
            ct, [.. origen, .. es, ("@id", identificadores.Nuevo()), ("@c", comprobanteId)]);
        _ = await sql.EjecutarAsync(
            "INSERT INTO fis_bitacora (id, empresa_id, sucursal_id, comprobante_id, operacion, resultado, referencia, xml_sha256, creado_en, creado_por, dispositivo_id) " +
            "VALUES (@id, @e, @s, @c, 'solicitar', 'pendiente', @ref, @sha, @ahora, @u, @dsp)",
            ct, [.. origen, .. es, ("@id", identificadores.Nuevo()), ("@c", comprobanteId), ("@ref", ReferenciaDeEnvio.De(comprobanteId).Valor), ("@sha", sha)]);
        await registro.BitacoraAsync("fis_comprobante", comprobanteId, "solicitarConsolidado", null, new Dictionary<string, object?>
        {
            ["documentoIds"] = documentoIds,
            ["serie"] = serie,
            ["folio"] = numeroDeFolio,
            ["receptorRfc"] = receptor.Rfc,
            ["total"] = comprobante.Total,
            ["estado"] = "pendiente",
        }, ct);
        _ = await eventos.PublicarAsync(
            new EventoNuevo(sesion.EmpresaId, sesion.SucursalId, EventosFiscales.Registrado, EventosFiscales.Version, await Plataforma.Fiscal.Aplicacion.Sincronizacion.TablasDeFiscalReplicadas.ConFilasAsync(
                sql, sesion.EmpresaId, sesion.SucursalId, comprobanteId, EventosFiscales.Registrado, CuerpoRegistrado(comprobanteId, serie, numeroDeFolio, fecha, emisor, receptor, p.UsoCfdi!,
                formaComun, comprobante, [.. integrados.Select(i => (object)new { documentoId = i.Documento.Id, papel = "ampara", total = i.Documento.Total })], null), ct), ahora),
            ct);

        // Carrera con la cancelación de alguna venta (como en la individual): después de insertar y antes de confirmar, se relee cada documento.
        foreach (var integrado in integrados)
        {
            var releido = await documentos.ObtenerAsync(sesion.EmpresaId, sesion.SucursalId, integrado.Documento.Id, ct);
            if (releido is null || string.Equals(releido.Documento.Estado, "cancelado", StringComparison.Ordinal))
            {
                return await Revertir(ErroresFiscales.DocumentoCancelado());
            }

            if (releido.Documento.Version != integrado.Documento.Version)
            {
                return await Revertir(ErroresFiscales.VersionObsoleta("Documento"));
            }
        }

        var dto = await lectura.ObtenerAsync(sesion.EmpresaId, sesion.SucursalId, comprobanteId, ct);
        return Resultado.Correcto(new ResultadoDeSolicitud(false, dto!));
    }

    /// <summary>
    /// Repetir la petición: el mismo <c>comprobanteId</c> con los mismos documentos amparados → 200 <c>yaExistia</c>; con otros, o si el identificador es de otro comprobante,
    /// 409 <c>fis.comprobante.ya_registrado</c>. Nulo si el identificador no se ha usado.
    /// </summary>
    private async Task<Resultado<ResultadoDeSolicitud>?> ConsolidadoExistenteAsync(SesionActual sesion, Guid comprobanteId, IReadOnlyList<Guid> documentoIds, CancellationToken ct)
    {
        var mismoId = await lectura.ObtenerAsync(sesion.EmpresaId, sesion.SucursalId, comprobanteId, ct);
        if (mismoId is not null)
        {
            var suyos = mismoId.Documentos.Where(d => string.Equals(d.Papel, "ampara", StringComparison.Ordinal)).Select(d => d.DocumentoId).ToHashSet();
            return string.Equals(mismoId.Tipo, Tipo, StringComparison.Ordinal) && suyos.SetEquals(documentoIds)
                ? Resultado.Correcto(new ResultadoDeSolicitud(true, mismoId))
                : Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.ComprobanteYaRegistrado());
        }

        return await sql.ContarAsync("SELECT COUNT(*) FROM fis_comprobante WHERE id = @i AND empresa_id = @e", ct, ("@i", comprobanteId), ("@e", sesion.EmpresaId)) > 0
            ? Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.ComprobanteYaRegistrado())
            : null;
    }
}
