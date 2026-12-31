using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion.Globales;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Plataforma.Fiscal.Contratos;
using Plataforma.Fiscal.Dominio.Armado;
using Plataforma.Fiscal.Dominio.Xml;
using Plataforma.Terceros.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Fiscal.Aplicacion.Comprobantes;

/// <summary>Cuerpo de <c>POST /comprobantes</c> (SPEC-FIS-001 §6.1 punto 6).</summary>
public sealed record PeticionDeComprobante(Guid? ComprobanteId, Guid? DocumentoId, Guid? ReceptorTerceroId, string? UsoCfdi, string? FormaPago, int? VersionDocumento, int? VersionReceptor);

/// <summary>201 con el comprobante nuevo, o 200 con <see cref="YaExistia"/> si el documento ya estaba amparado para el mismo receptor (AC-FIS-01).</summary>
public sealed record ResultadoDeSolicitud(bool YaExistia, ComprobanteDto Comprobante);

/// <summary>
/// Facturar un documento de venta (SPEC-FIS-001 §6.1 puntos 6, 8, 9 y 11; BR-FIS-001 y BR-FIS-002). En <b>una</b> transacción: valida, copia, pide folio, arma, sella, guarda el XML
/// <c>sellado</c> número 1, inserta documentos, cola, bitácoras y el evento <c>fis.comprobante.registrado</c>. No llama al proveedor ni necesita internet: responde de inmediato.
/// La venta no se entera: no escribe en tablas de otro módulo.
/// </summary>
public sealed partial class SolicitarComprobante(
    IConexionOperacion operacion,
    ComandosSql sql,
    IReloj reloj,
    IGeneradorIdentificador identificadores,
    IFolios folios,
    IEventos eventos,
    IParametros parametros,
    RegistroFiscal registro,
    IDocumentosParaIntegracion documentos,
    IEnumerable<IPagosRecibidosDeDocumento> pagos,
    IConceptos conceptos,
    ConsultaDeCatalogos catalogos,
    AdministrarCertificados certificados,
    IEnumerable<IProveedorTimbrado> proveedores,
    LecturaDeComprobantes lectura,
    ITerceros terceros)
{
    public const string TipoDeFolio = "fis.ingreso";
    public const string Tipo = "ingreso";
    public const string MetodoContado = "PUE";
    public const string MetodoCredito = "PPD";
    public const string FormaPorDefinir = "99";

    private static readonly JsonSerializerOptions OpcionesEvento = new(JsonSerializerDefaults.Web);

    public async Task<Resultado<ResultadoDeSolicitud>> SolicitarAsync(SesionActual sesion, PeticionDeComprobante p, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(p);
        var errores = new List<DetalleError>();
        if (p.ComprobanteId is not { } comprobanteId || comprobanteId == Guid.Empty)
        {
            errores.Add(new DetalleError("comprobanteId", "Es obligatorio."));
        }

        if (p.DocumentoId is not { } documentoId || documentoId == Guid.Empty)
        {
            errores.Add(new DetalleError("documentoId", "Es obligatorio."));
        }

        if (string.IsNullOrWhiteSpace(p.UsoCfdi))
        {
            errores.Add(new DetalleError("usoCfdi", "Es obligatorio."));
        }

        if (p.VersionDocumento is null)
        {
            errores.Add(new DetalleError("versionDocumento", "Es obligatorio."));
        }

        if (p.VersionReceptor is null)
        {
            errores.Add(new DetalleError("versionReceptor", "Es obligatorio."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.DatosInvalidos(errores));
        }

        var r = await operacion.EjecutarAsync(ct => SolicitarEnTransaccionAsync(sesion, p, p.ComprobanteId!.Value, p.DocumentoId!.Value, ct), cancelacion);
        if (r.EsCorrecto || r.Error!.Codigo != Carrera)
        {
            return r;
        }

        // Otra petición ganó la llave única (BR-FIS-002) o el identificador: se responde con lo que quedó confirmado, sin insistir.
        return await ExistenteAsync(sesion, p.ComprobanteId!.Value, p.DocumentoId!.Value, p.ReceptorTerceroId, cancelacion)
            ?? Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.YaAmparado(null));
    }

    internal const string Carrera = "fis.interno.carrera";

    /// <summary>Relación del sustituto con el original (S3, pregunta 42; S9): citada en el punto 13 y comprobada contra el catálogo cargado.</summary>
    internal const string RelacionDeSustitucion = "04";

    /// <summary>
    /// El sustituto de <c>POST /comprobantes/{id}/sustituir</c> (punto 13): otro <c>ingreso</c> de la misma venta, con documento <c>sustituye</c>, <c>sustituye_a_id</c> y relación 04 al folio fiscal
    /// del original. Lo llama <see cref="SustituirComprobante"/> dentro de su transacción, con el original ya bloqueado y validado; el original no se toca aquí.
    /// </summary>
    internal Task<Resultado<ResultadoDeSolicitud>> SustitutoEnTransaccionAsync(SesionActual sesion, PeticionDeComprobante p, Sustitucion sustitucion, CancellationToken ct) =>
        SolicitarEnTransaccionAsync(sesion, p, p.ComprobanteId!.Value, p.DocumentoId!.Value, ct, sustitucion);
    private const string PuntoDeGuardado = "fis_solicitar";

    private async Task<Resultado<ResultadoDeSolicitud>> SolicitarEnTransaccionAsync(
        SesionActual sesion, PeticionDeComprobante p, Guid comprobanteId, Guid documentoId, CancellationToken ct, Sustitucion? sustitucion = null)
    {
        // El sustituto no pasa por «ya existía»: el original sigue amparando el documento hasta el acuse (punto 13).
        var existente = sustitucion is null ? await ExistenteAsync(sesion, comprobanteId, documentoId, p.ReceptorTerceroId, ct) : null;
        if (existente is not null)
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

        // ---------- documento y receptor ----------
        var integrado = await documentos.ObtenerAsync(sesion.EmpresaId, sesion.SucursalId, documentoId, ct);
        if (integrado is null)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.NoExiste("Documento"));
        }

        var doc = integrado.Documento;
        if (p.VersionDocumento is { } versionDocumento && doc.Version != versionDocumento)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.VersionObsoleta("Documento"));
        }

        var errorDeDocumento = ValidarDocumento(doc);
        if (errorDeDocumento is not null)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(errorDeDocumento);
        }

        var facturarCredito = (await parametros.ObtenerAsync(ParametrosDeFiscal.FacturarCredito, ct)) is { EsCorrecto: true } fc && fc.Valor.EsVerdadero;
        if (doc.ACredito && !facturarCredito)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.CreditoNoHabilitado());
        }

        var elegido = await ReceptorDelDocumentoAsync(sesion.EmpresaId, doc.Cliente.Id, p.ReceptorTerceroId, ct);
        if (!elegido.EsCorrecto)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(elegido.Error!);
        }

        var receptorTerceroId = elegido.Valor;
        var receptor = await EsPublicoEnGeneralAsync(sesion.EmpresaId, receptorTerceroId, ct)
            ? null
            : Utiles.Primero(await sql.ListarAsync(
                "SELECT rfc, nombre, regimen_fiscal, codigo_postal, version FROM fis_receptor WHERE empresa_id = @e AND tercero_id = @t",
                l => new ReceptorLeido(l.GetString(0), l.GetString(1), l.GetString(2), l.GetString(3), l.GetInt32(4)), ct, ("@e", sesion.EmpresaId), ("@t", receptorTerceroId)));
        if (receptor is null)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.ReceptorSinDatos());
        }

        if (p.VersionReceptor is { } versionReceptor && receptor.Version != versionReceptor)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.VersionObsoleta("Receptor"));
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

        // ---------- claves por línea (punto 9) ----------
        var preparadas = await PrepararLineasAsync(sesion.EmpresaId, doc, version.Id, dia, ct);
        if (!preparadas.EsCorrecto)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(preparadas.Error!);
        }

        var uso = await catalogos.EvaluarUnaAsync(version.Id, CatalogosDelSat.UsoCfdi, p.UsoCfdi!, dia, ct);
        if (uso.Estado != EstadoDeClave.Vigente)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.DatoInvalido("usoCfdi", "No existe o no está vigente en el catálogo cargado."));
        }

        // ---------- forma y método (punto 11) ----------
        var forma = await FormaDePagoAsync(sesion, integrado, p.FormaPago, ct);
        if (!forma.EsCorrecto)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(forma.Error!);
        }

        // ---------- certificado ----------
        var certificado = Utiles.Primero(await sql.ListarAsync(
            "SELECT id, numero, certificado FROM fis_certificado WHERE empresa_id = @e AND estado = 'activo'",
            l => Tuple.Create(l.GetGuid(0), l.GetString(1), Utiles.Bytes(l, 2)), ct, ("@e", sesion.EmpresaId)));

        // Modo «sella el proveedor» (SPEC-FIS-002 §6.1): no se sella y el CSD vive en el proveedor, así que no se exige certificado local ni se toca la llave (IT-594); si hay
        // uno activo, se anota. Con sello propio se exigen los dos. Armado a precio neto si no hay descuento por concepto.
        var capacidades = proveedores.First(x => string.Equals(x.Clave, emisor.Proveedor, StringComparison.Ordinal)).Capacidades;
        var sellaElProveedor = !capacidades.SellaElEmisor;
        var llave = sellaElProveedor ? Resultado.Correcto(Array.Empty<byte>()) : await certificados.LlaveActivaAsync(sesion.EmpresaId, ct);
        if ((certificado is null && !sellaElProveedor) || !llave.EsCorrecto)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.CertificadoNoDisponible());
        }

        var tope = await TopeDeCentavosAsync(ct);
        if (sustitucion is not null && (await catalogos.EvaluarUnaAsync(version.Id, CatalogosDelSat.TipoRelacion, RelacionDeSustitucion, dia, ct)).Estado != EstadoDeClave.Vigente)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.DatoInvalido("tipoRelacion", "La relación 04 (sustitución) no existe o no está vigente en el catálogo cargado."));
        }

        var relacionados = sustitucion is null ? null : new Relacionados(RelacionDeSustitucion, [sustitucion.OriginalUuid]);
        var papel = sustitucion is null ? "ampara" : "sustituye";

        // ---------- folio interno, armado y sello ----------
        // La petición suele llegar ya dentro de la transacción de la idempotencia, y entonces perder la carrera no revierte nada: sin este punto de guardado, el folio
        // gastado y el comprobante a medias seguirían en la transacción y la respuesta «ya existía» los confirmaría (CP-FIS-60).
        var transaccion = operacion.Transaccion!;
        await transaccion.SaveAsync(PuntoDeGuardado, ct);
        var folio = await folios.SiguienteAsync(sesion.SucursalId, TipoDeFolio, ct);
        if (!folio.EsCorrecto)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(folio.Error!);
        }

        var serie = folio.Valor.Prefijo;
        var numeroDeFolio = folio.Valor.Texto.StartsWith(serie, StringComparison.Ordinal) ? folio.Valor.Texto[serie.Length..].TrimStart('-') : folio.Valor.Texto;
        var encabezado = new EncabezadoDeComprobante(
            ValoresDeLaGlobal.TipoDeComprobante, serie, numeroDeFolio, fecha, forma.Valor.Forma, forma.Valor.Metodo, sucursal.Item1, ValoresDeLaGlobal.Exportacion,
            new Emisor(emisor.Rfc, emisor.Nombre, emisor.Regimen), new Receptor(receptor.Rfc, receptor.Nombre, receptor.CodigoPostal, receptor.Regimen, p.UsoCfdi!), relacionados, null);
        var armado = ArmadorDeIngreso.Armar(encabezado, preparadas.Valor, doc.Total, doc.PreciosConImpuesto, tope, capacidades.DescuentoPorConcepto);
        if (armado.Error is { } errorDeArmado)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(errorDeArmado.Codigo == ErroresFiscales.CodigoNoCuadra
                ? ErroresFiscales.NoCuadra(errorDeArmado.Mensaje, doc.Total)
                : ErroresFiscales.DeArmado(errorDeArmado.Codigo, errorDeArmado.Mensaje));
        }

        var comprobante = armado.Comprobante!;
        byte[] xml;
        if (sellaElProveedor)
        {
            var solicitud = ConvertidorDeSolicitud.Convertir(comprobante, await EmisorEnProveedor.LeerAsync(sql, sesion.EmpresaId, emisor.Proveedor, emisor.Ambiente, ct));
            if (solicitud.Error is { } errorDeSolicitud)
            {
                return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.DeArmado(errorDeSolicitud.Codigo, errorDeSolicitud.Mensaje));
            }

            xml = solicitud.Bytes!;
        }
        else
        {
            var sellado = Sellar(comprobante, certificado!.Item3, llave.Valor);
            if (sellado.Sellado is null)
            {
                return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.DeArmado(sellado.Errores[0].Codigo, sellado.Errores[0].Mensaje));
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
                "ajuste_total, certificado_id, certificado_numero, catalogo_version_id, armado_numero, sustituye_a_id, creado_en, creado_por, dispositivo_id, version) VALUES (@id, @e, @s, @tipo, 'pendiente', 0, " +
                "@amb, @prov, @serie, @folio, @fecha, @zona, @erfc, @enom, @ereg, @lugar, @rter, @rrfc, @rnom, @rreg, @rcp, @uso, @forma, @metodo, @moneda, @sub, @desc, @imp, @total, @ajuste, @cert, @certnum, @cat, 1, @sust, " +
                "@ahora, @u, @dsp, 1)",
                ct,
                [.. origen, .. es, ("@id", comprobanteId), ("@tipo", Tipo), ("@amb", emisor.Ambiente), ("@prov", emisor.Proveedor), ("@serie", serie), ("@folio", numeroDeFolio), ("@fecha", fecha),
                    ("@zona", sucursal.Item2), ("@erfc", emisor.Rfc), ("@enom", comprobante.Encabezado.Emisor.Nombre), ("@ereg", emisor.Regimen), ("@lugar", sucursal.Item1), ("@rter", receptorTerceroId),
                    ("@rrfc", receptor.Rfc), ("@rnom", comprobante.Encabezado.Receptor.Nombre), ("@rreg", receptor.Regimen), ("@rcp", receptor.CodigoPostal), ("@uso", p.UsoCfdi), ("@forma", forma.Valor.Forma),
                    ("@metodo", forma.Valor.Metodo), ("@moneda", FormatoFiscal.Moneda), ("@sub", comprobante.SubTotal), ("@desc", comprobante.Descuento ?? 0m),
                    ("@imp", comprobante.TotalImpuestosTrasladados ?? 0m), ("@total", comprobante.Total), ("@ajuste", comprobante.AjusteTotal), ("@cert", certificado?.Item1), ("@certnum", certificado?.Item2),
                    ("@cat", version.Id), ("@sust", sustitucion?.OriginalId)]);
            _ = await sql.EjecutarAsync(
                "INSERT INTO fis_comprobante_documento (id, empresa_id, sucursal_id, comprobante_id, documento_venta_id, documento_folio, papel, total, activo, creado_en, creado_por, dispositivo_id, version) " +
                "VALUES (@id, @e, @s, @c, @d, @dfolio, @papel, @total, 1, @ahora, @u, @dsp, 1)",
                ct, [.. origen, .. es, ("@id", identificadores.Nuevo()), ("@c", comprobanteId), ("@d", documentoId), ("@dfolio", doc.Folio), ("@papel", papel), ("@total", doc.Total)]);
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            await transaccion.RollbackAsync(PuntoDeGuardado, ct);
            return Resultado.Fallo<ResultadoDeSolicitud>(new ErrorRegla(Carrera, "Otra petición facturó el documento al mismo tiempo."));
        }

        await InsertarConceptosAsync(origen, es, comprobanteId, [.. doc.Lineas.Select(l => (doc.Id, l.Id))], comprobante, ct);
        if (sustitucion is not null)
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO fis_comprobante_relacion (id, empresa_id, sucursal_id, comprobante_id, relacionado_id, uuid_relacionado, tipo_relacion, creado_en, creado_por, dispositivo_id) " +
                "VALUES (@id, @e, @s, @c, @r, @uuid, @tipo, @ahora, @u, @dsp)",
                ct, [.. origen, .. es, ("@id", identificadores.Nuevo()), ("@c", comprobanteId), ("@r", sustitucion.OriginalId), ("@uuid", sustitucion.OriginalUuid), ("@tipo", RelacionDeSustitucion)]);
        }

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
        await registro.BitacoraAsync("fis_comprobante", comprobanteId, "solicitar", null, new Dictionary<string, object?>
        {
            ["documentoId"] = documentoId,
            ["serie"] = serie,
            ["folio"] = numeroDeFolio,
            ["receptorRfc"] = receptor.Rfc,
            ["total"] = comprobante.Total,
            ["estado"] = "pendiente",
            ["sustituyeA"] = sustitucion?.OriginalId,
        }, ct);
        _ = await eventos.PublicarAsync(
            new EventoNuevo(sesion.EmpresaId, sesion.SucursalId, EventosFiscales.Registrado, EventosFiscales.Version, await Plataforma.Fiscal.Aplicacion.Sincronizacion.TablasDeFiscalReplicadas.ConFilasAsync(
                sql, sesion.EmpresaId, sesion.SucursalId, comprobanteId, EventosFiscales.Registrado, CuerpoRegistrado(comprobanteId, serie, numeroDeFolio, fecha, emisor, receptor, p.UsoCfdi!,
                forma.Valor, comprobante, [new { documentoId, papel, total = doc.Total }], sustitucion), ct), ahora),
            ct);

        // Carrera con la cancelación de la venta (punto 7, mutación 8): después de insertar y antes de confirmar, se relee el documento.
        var releido = await documentos.ObtenerAsync(sesion.EmpresaId, sesion.SucursalId, documentoId, ct);
        if (releido is null || string.Equals(releido.Documento.Estado, "cancelado", StringComparison.Ordinal))
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.DocumentoCancelado());
        }

        if (releido.Documento.Version != doc.Version)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.VersionObsoleta("Documento"));
        }

        var dto = await lectura.ObtenerAsync(sesion.EmpresaId, sesion.SucursalId, comprobanteId, ct);
        return Resultado.Correcto(new ResultadoDeSolicitud(false, dto!));
    }

    /// <summary>
    /// Lo ya confirmado: el mismo <c>comprobanteId</c> o el documento ya amparado. Mismo documento y mismo receptor → 200 <c>yaExistia</c> (AC-FIS-01); amparado por otro receptor o por
    /// una global → 409 <c>BR-FIS-002</c>; el identificador usado con otro documento → 409 <c>fis.comprobante.ya_registrado</c>.
    /// </summary>
    private async Task<Resultado<ResultadoDeSolicitud>?> ExistenteAsync(SesionActual sesion, Guid comprobanteId, Guid documentoId, Guid? receptorPedido, CancellationToken ct)
    {
        var mismoId = await lectura.ObtenerAsync(sesion.EmpresaId, sesion.SucursalId, comprobanteId, ct);
        if (mismoId is not null)
        {
            if (mismoId.Documentos.FirstOrDefault(d => d.DocumentoId == documentoId) is not { } suyo)
            {
                return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.ComprobanteYaRegistrado());
            }

            if (receptorPedido is null || mismoId.Receptor.TerceroId == receptorPedido)
            {
                return Resultado.Correcto(new ResultadoDeSolicitud(true, mismoId));
            }

            // Pedido para otro receptor (F15): no es «ya existía».
            return Resultado.Fallo<ResultadoDeSolicitud>(suyo.Activo ? ErroresFiscales.YaAmparado(mismoId) : ErroresFiscales.ComprobanteYaRegistrado());
        }

        if (await sql.ContarAsync("SELECT COUNT(*) FROM fis_comprobante WHERE id = @i AND empresa_id = @e", ct, ("@i", comprobanteId), ("@e", sesion.EmpresaId)) > 0)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.ComprobanteYaRegistrado());
        }

        if (await lectura.QuienAmparaAsync(sesion.EmpresaId, sesion.SucursalId, documentoId, ct) is not { } amparaId)
        {
            return null;
        }

        var vivo = (await lectura.ObtenerAsync(sesion.EmpresaId, sesion.SucursalId, amparaId, ct))!;
        var mismoReceptor = string.Equals(vivo.Tipo, Tipo, StringComparison.Ordinal) && (receptorPedido is null || vivo.Receptor.TerceroId == receptorPedido);
        return mismoReceptor ? Resultado.Correcto(new ResultadoDeSolicitud(true, vivo)) : Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.YaAmparado(vivo));
    }

    /// <summary>
    /// A quién se factura (F15): al cliente del documento; solo si ese cliente es el «público en general», al tercero que lo pide. Nombrar otro en una venta nominal es
    /// <c>fis.receptor.no_es_el_cliente</c>; un tercero que no es de la empresa, 404 (BR-CORE-001). Solo lee: no crea el «público en general».
    /// </summary>
    private async Task<Resultado<Guid>> ReceptorDelDocumentoAsync(Guid empresaId, Guid clienteId, Guid? pedido, CancellationToken ct)
    {
        if (pedido is not { } otro || otro == clienteId)
        {
            return Resultado.Correcto(clienteId);
        }

        if (await terceros.ObtenerAsync(empresaId, clienteId, ct) is not { EsPublicoGeneral: true })
        {
            return Resultado.Fallo<Guid>(ErroresFiscales.ReceptorNoEsElCliente());
        }

        return await terceros.ObtenerAsync(empresaId, otro, ct) is { EsPublicoGeneral: false }
            ? Resultado.Correcto(otro)
            : Resultado.Fallo<Guid>(ErroresFiscales.NoExiste("Tercero"));
    }

    /// <summary>El «público en general» nunca tiene datos fiscales, aunque quede una fila suya en <c>fis_receptor</c> de antes (A-P3, DEC-209; BR-FIS-001).</summary>
    private async Task<bool> EsPublicoEnGeneralAsync(Guid empresaId, Guid terceroId, CancellationToken ct) =>
        await terceros.ObtenerAsync(empresaId, terceroId, ct) is { EsPublicoGeneral: true };

    private static ErrorRegla? ValidarDocumento(DocumentoVentaDetalle doc)
    {
        if (string.Equals(doc.Estado, "cancelado", StringComparison.Ordinal))
        {
            return ErroresFiscales.DocumentoCancelado();
        }

        if (doc.Devuelto.Total)
        {
            return ErroresFiscales.DevueltoPorCompleto();
        }

        if (!string.Equals(doc.Moneda, FormatoFiscal.Moneda, StringComparison.Ordinal))
        {
            return ErroresFiscales.MonedaNoAdmitida();
        }

        return !doc.ACredito && doc.SaldoPorPagar > 0 ? ErroresFiscales.PendienteDeCobro() : null;
    }

    private async Task<Resultado<IReadOnlyList<LineaParaFactura>>> PrepararLineasAsync(Guid empresaId, DocumentoVentaDetalle doc, Guid versionId, DateOnly dia, CancellationToken ct)
    {
        var claves = await sql.ListarAsync(
            "SELECT concepto_id, categoria_id, clave_producto, clave_unidad, objeto_impuesto FROM fis_clave_concepto WHERE empresa_id = @e",
            l => new ClaveLeida(Utiles.GuidONulo(l, 0), Utiles.GuidONulo(l, 1), l.GetString(2), Utiles.TextoONulo(l, 3), Utiles.TextoONulo(l, 4)), ct, ("@e", empresaId));
        var unidades = (await sql.ListarAsync("SELECT unidad_clave, clave_unidad FROM fis_unidad WHERE empresa_id = @e", l => Tuple.Create(l.GetString(0), l.GetString(1)), ct, ("@e", empresaId)))
            .ToDictionary(t => t.Item1, t => t.Item2, StringComparer.Ordinal);
        var impuestos = await sql.ListarAsync(
            "SELECT impuesto_clave, tasa, impuesto_sat, tipo_factor FROM fis_impuesto WHERE empresa_id = @e",
            l => Tuple.Create(l.GetString(0), l.GetDecimal(1), l.GetString(2), l.GetString(3)), ct, ("@e", empresaId));
        var resumen = await conceptos.ObtenerVariosAsync(empresaId, [.. doc.Lineas.Select(l => l.ConceptoId).Distinct()], ct);

        var faltan = new List<object>();
        var lineas = new List<LineaParaFactura>();
        for (var n = 0; n < doc.Lineas.Count; n++)
        {
            var l = doc.Lineas[n];
            var propia = claves.FirstOrDefault(c => c.ConceptoId == l.ConceptoId);
            var categoriaId = resumen.TryGetValue(l.ConceptoId, out var r) ? r.CategoriaId : null;
            var deCategoria = categoriaId is null ? null : claves.FirstOrDefault(c => c.CategoriaId == categoriaId);
            var rige = propia ?? deCategoria;
            var claveUnidad = rige?.ClaveUnidad ?? unidades.GetValueOrDefault(l.Unidad.Clave);
            var traslados = new List<ImpuestoDeLinea>();
            var sinImpuesto = new List<string>();
            foreach (var i in l.Impuestos)
            {
                var c = impuestos.FirstOrDefault(x => string.Equals(x.Item1, i.Clave, StringComparison.Ordinal) && x.Item2 == i.Tasa);
                if (c is null)
                {
                    sinImpuesto.Add(i.Clave);
                    continue;
                }

                traslados.Add(new ImpuestoDeLinea(c.Item3, c.Item4, i.Tasa, i.Monto));
            }

            var objeto = l.Impuestos.Count > 0 ? "02" : rige?.ObjetoImpuesto;
            var campos = new List<string>();
            if (rige is null)
            {
                campos.Add("claveProducto");
            }

            if (claveUnidad is null)
            {
                campos.Add("claveUnidad");
            }

            if (objeto is null)
            {
                campos.Add("objetoImpuesto");
            }

            campos.AddRange(sinImpuesto.Select(c => "impuesto:" + c));
            if (campos.Count == 0)
            {
                // Una sola conexión por operación: las consultas van una tras otra.
                var vigentes = new[]
                {
                    await catalogos.EvaluarUnaAsync(versionId, CatalogosDelSat.ClaveProdServ, rige!.ClaveProducto, dia, ct),
                    await catalogos.EvaluarUnaAsync(versionId, CatalogosDelSat.ClaveUnidad, claveUnidad!, dia, ct),
                };
                if (vigentes[0].Estado != EstadoDeClave.Vigente)
                {
                    campos.Add("claveProducto");
                }

                if (vigentes[1].Estado != EstadoDeClave.Vigente)
                {
                    campos.Add("claveUnidad");
                }
            }

            if (campos.Count > 0)
            {
                faltan.Add(new { linea = n + 1, conceptoId = l.ConceptoId, codigo = l.Codigo, faltan = campos });
                continue;
            }

            lineas.Add(new LineaParaFactura(rige!.ClaveProducto, l.Codigo, claveUnidad!, l.Unidad.Nombre, DescripcionConUnidad.Componer(l.Descripcion, doc.Unidad?.Identificador, doc.Unidad?.Descripcion), l.Cantidad, l.Base, l.Descuento.Monto, objeto!, traslados));
        }

        return faltan.Count > 0
            ? Resultado.Fallo<IReadOnlyList<LineaParaFactura>>(ErroresFiscales.ClavesFaltantes(faltan))
            : Resultado.Correcto<IReadOnlyList<LineaParaFactura>>(lineas);
    }

    /// <summary>
    /// Punto 11. Crédito habilitado: <c>PPD</c> y <c>99</c>. Contado pagado: <c>PUE</c> y la forma que cubrió el mayor importe (<see cref="MedirFormasAsync"/>). Con empate la elige la
    /// persona entre las empatadas, sin desempate silencioso (DEC-354); sin pagos conocidos, entre las configuradas. Pedir otra forma, o una sin empate, se rechaza.
    /// </summary>
    internal async Task<Resultado<FormaElegida>> FormaDePagoAsync(SesionActual sesion, DocumentoParaIntegracion integrado, string? pedida, CancellationToken ct)
    {
        if (integrado.Documento.ACredito)
        {
            return Resultado.Correcto(new FormaElegida(FormaPorDefinir, MetodoCredito));
        }

        var medidas = await MedirFormasAsync(sesion, integrado, ct);
        if (!medidas.EsCorrecto)
        {
            return Resultado.Fallo<FormaElegida>(medidas.Error!);
        }

        var (ganadoras, configuradas) = (medidas.Valor.Ganadoras, medidas.Valor.Configuradas);
        if (ganadoras.Count == 0)
        {
            return pedida is not null && configuradas.Contains(pedida, StringComparer.Ordinal)
                ? Resultado.Correcto(new FormaElegida(pedida, MetodoContado))
                : Resultado.Fallo<FormaElegida>(ErroresFiscales.FormaPagoRequerida(configuradas));
        }

        if (ganadoras is [var unica])
        {
            return pedida is null || string.Equals(pedida, unica, StringComparison.Ordinal)
                ? Resultado.Correcto(new FormaElegida(unica, MetodoContado))
                : Resultado.Fallo<FormaElegida>(ErroresFiscales.FormaPagoSeleccionNoValida(ganadoras));
        }

        if (pedida is null)
        {
            return Resultado.Fallo<FormaElegida>(ErroresFiscales.FormaPagoEmpate(ganadoras));
        }

        return ganadoras.Contains(pedida, StringComparer.Ordinal)
            ? Resultado.Correcto(new FormaElegida(pedida, MetodoContado))
            : Resultado.Fallo<FormaElegida>(ErroresFiscales.FormaPagoSeleccionNoValida(ganadoras));
    }

    /// <summary>
    /// Las claves que cubrieron el mayor importe de una venta: los pagos de C2, el saldo a favor y los anticipos de C1 sumados por clave del SAT según <c>fis_forma_pago</c>. La
    /// tarjeta histórica sin clave configurada no se convierte: queda entre crédito y débito, si están vigentes en el catálogo cargado (DEC-354 punto 5).
    /// </summary>
    internal async Task<Resultado<FormasMedidas>> MedirFormasAsync(SesionActual sesion, DocumentoParaIntegracion integrado, CancellationToken ct)
    {
        var correspondencias = await sql.ListarAsync(
            "SELECT origen, forma_clave, clave_sat FROM fis_forma_pago WHERE empresa_id = @e", l => Tuple.Create(l.GetString(0), l.GetString(1), l.GetString(2)), ct, ("@e", sesion.EmpresaId));
        string? Sat(string origen, string forma) => correspondencias.FirstOrDefault(c => c.Item1 == origen && c.Item2 == forma)?.Item3;

        var sumas = new Dictionary<string, decimal>(StringComparer.Ordinal);
        var sinCorrespondencia = new List<object>();
        var tarjetaSinClave = 0m;
        void Sumar(string origen, string forma, decimal importe)
        {
            if (importe <= 0)
            {
                return;
            }

            if (Sat(origen, forma) is { } clave)
            {
                sumas[clave] = sumas.GetValueOrDefault(clave) + importe;
            }
            else if (origen == "forma" && forma == ReglasDeFormaDePago.TarjetaHistorica)
            {
                tarjetaSinClave += importe;
            }
            else
            {
                sinCorrespondencia.Add(new { origen, forma });
            }
        }

        foreach (var fuente in pagos)
        {
            foreach (var pago in await fuente.PorDocumentosAsync(sesion.EmpresaId, sesion.SucursalId, [integrado.Documento.Id], ct))
            {
                Sumar("forma", pago.FormaPagoId, pago.ImporteNeto);
            }
        }

        Sumar("saldoFavor", string.Empty, integrado.ImporteSaldoFavor);
        Sumar("anticipo", string.Empty, integrado.ImporteAnticipos);

        var candidatas = new List<string>();
        if (tarjetaSinClave > 0)
        {
            var version = await catalogos.VigenteAsync(ct);
            foreach (var clave in version is null ? [] : ReglasDeFormaDePago.ClavesDeTarjetaHistorica)
            {
                if ((await catalogos.EvaluarUnaAsync(version!.Id, CatalogosDelSat.FormaPago, clave, integrado.FechaLocal, ct)).Estado == EstadoDeClave.Vigente)
                {
                    candidatas.Add(clave);
                }
            }

            if (candidatas.Count == 0)
            {
                sinCorrespondencia.Add(new { origen = "forma", forma = ReglasDeFormaDePago.TarjetaHistorica });
            }
        }

        if (sinCorrespondencia.Count > 0)
        {
            return Resultado.Fallo<FormasMedidas>(ErroresFiscales.ClavesFaltantes(sinCorrespondencia));
        }

        return Resultado.Correcto(new FormasMedidas(
            ReglasDeFormaDePago.Ganadoras(sumas, tarjetaSinClave, candidatas),
            [.. correspondencias.Select(c => c.Item3).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)]));
    }

    /// <summary><c>fis.ajuste_centavos_maximo</c> en pesos; vacío o ilegible: sin ajuste (null).</summary>
    private async Task<int?> TopeDeCentavosAsync(CancellationToken ct)
    {
        var valor = await parametros.ObtenerAsync(ParametrosDeFiscal.AjusteCentavosMaximo, ct);
        return valor.EsCorrecto && decimal.TryParse(valor.Valor.Valor, NumberStyles.Number, CultureInfo.InvariantCulture, out var pesos) && pesos >= 0
            ? (int)decimal.Round(pesos * 100m, 0, MidpointRounding.ToZero)
            : null;
    }

    /// <summary>Sella con el certificado y la llave activos; también lo usa la cola al volver a armar. Borra la llave al terminar.</summary>
    internal static ResultadoDeSellado Sellar(Dominio.Armado.Comprobante comprobante, byte[] certificadoDer, byte[] llavePkcs8)
    {
        try
        {
            using var publico = X509CertificateLoader.LoadCertificate(certificadoDer);
            using var rsa = RSA.Create();
            rsa.ImportPkcs8PrivateKey(llavePkcs8, out _);
            using var conLlave = publico.CopyWithPrivateKey(rsa);
            return Sellador.Sellar(comprobante, conLlave);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(llavePkcs8);
        }
    }

    /// <summary>Un concepto por línea, en el orden del armado; <paramref name="lineas"/> dice de qué documento y línea sale cada uno (también en el consolidado, IT-613).</summary>
    private async Task InsertarConceptosAsync(
        (string, object?)[] origen, (string, object?)[] es, Guid comprobanteId, List<(Guid DocumentoId, Guid LineaId)> lineas, Dominio.Armado.Comprobante comprobante, CancellationToken ct)
    {
        for (var n = 0; n < comprobante.Conceptos.Count; n++)
        {
            var c = comprobante.Conceptos[n];
            var conceptoId = identificadores.Nuevo();
            var descuento = c.Descuento ?? 0m;
            _ = await sql.EjecutarAsync(
                "INSERT INTO fis_comprobante_concepto (id, empresa_id, sucursal_id, comprobante_id, numero, documento_linea_id, documento_id, clave_producto, no_identificacion, cantidad, clave_unidad, unidad, " +
                "descripcion, valor_unitario, importe, descuento, base, objeto_impuesto, ajuste, creado_en, creado_por, dispositivo_id) VALUES (@id, @e, @s, @c, @n, @linea, @doc, @clave, @noid, @cant, @cu, " +
                "@unidad, @descr, @vu, @importe, @descuento, @base, @objeto, @ajuste, @ahora, @u, @dsp)",
                ct,
                [.. origen, .. es, ("@id", conceptoId), ("@c", comprobanteId), ("@n", n + 1), ("@linea", lineas[n].LineaId), ("@doc", lineas[n].DocumentoId), ("@clave", c.ClaveProdServ), ("@noid", c.NoIdentificacion ?? string.Empty),
                    ("@cant", c.Cantidad), ("@cu", c.ClaveUnidad), ("@unidad", c.Unidad), ("@descr", c.Descripcion), ("@vu", c.ValorUnitario), ("@importe", c.Importe), ("@descuento", descuento),
                    ("@base", c.Importe - descuento), ("@objeto", c.ObjetoImp), ("@ajuste", c.Ajuste)]);
            for (var i = 0; i < c.Traslados.Count; i++)
            {
                var t = c.Traslados[i];
                _ = await sql.EjecutarAsync(
                    "INSERT INTO fis_comprobante_impuesto (id, empresa_id, sucursal_id, concepto_id, numero, base, impuesto_sat, tipo_factor, tasa_o_cuota, importe, creado_en, creado_por, dispositivo_id) " +
                    "VALUES (@id, @e, @s, @k, @n, @base, @imp, @factor, @tasa, @importe, @ahora, @u, @dsp)",
                    ct, [.. origen, .. es, ("@id", identificadores.Nuevo()), ("@k", conceptoId), ("@n", i + 1), ("@base", t.Base), ("@imp", t.Impuesto), ("@factor", t.TipoFactor), ("@tasa", t.Tasa), ("@importe", t.Importe)]);
            }
        }
    }

    private static string CuerpoRegistrado(
        Guid id, string serie, string folio, DateTime fecha, EmisorLeido emisor, ReceptorLeido receptor, string uso, FormaElegida forma, Dominio.Armado.Comprobante c, IReadOnlyList<object> documentos,
        Sustitucion? sustitucion) =>
        JsonSerializer.Serialize(
            new
            {
                comprobanteId = id,
                tipo = Tipo,
                estado = "pendiente",
                ambiente = emisor.Ambiente,
                serie,
                folio,
                fecha = fecha.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
                emisor = new { rfc = emisor.Rfc, nombre = emisor.Nombre, regimenFiscal = emisor.Regimen },
                receptor = new { rfc = receptor.Rfc, nombre = receptor.Nombre, regimenFiscal = receptor.Regimen, codigoPostal = receptor.CodigoPostal },
                usoCfdi = uso,
                formaPago = forma.Forma,
                metodoPago = forma.Metodo,
                moneda = FormatoFiscal.Moneda,
                subtotal = c.SubTotal,
                descuento = c.Descuento ?? 0m,
                impuestos = c.TotalImpuestosTrasladados ?? 0m,
                total = c.Total,
                conceptos = c.Conceptos.Select((k, n) => new
                {
                    numero = n + 1,
                    claveProdServ = k.ClaveProdServ,
                    cantidad = k.Cantidad,
                    claveUnidad = k.ClaveUnidad,
                    descripcion = k.Descripcion,
                    valorUnitario = k.ValorUnitario,
                    importe = k.Importe,
                    descuento = k.Descuento ?? 0m,
                    objetoImp = k.ObjetoImp,
                    impuestos = k.Traslados.Select(t => new { impuesto = t.Impuesto, tipoFactor = t.TipoFactor, tasaOCuota = t.Tasa, @base = t.Base, importe = t.Importe }),
                }),
                documentos,
                relaciones = sustitucion is null ? [] : new object[] { new { comprobanteId = sustitucion.OriginalId, uuid = sustitucion.OriginalUuid, tipoRelacion = RelacionDeSustitucion } },
                version = 1,
            },
            OpcionesEvento);

    private sealed record EmisorLeido(string Rfc, string Nombre, string Regimen, string Ambiente, string? Proveedor);

    private sealed record ReceptorLeido(string Rfc, string Nombre, string Regimen, string CodigoPostal, int Version);

    private sealed record ClaveLeida(Guid? ConceptoId, Guid? CategoriaId, string ClaveProducto, string? ClaveUnidad, string? ObjetoImpuesto);

    internal sealed record FormaElegida(string Forma, string Metodo);

    /// <summary><see cref="Ganadoras"/> vacía: no se conocen los pagos; <see cref="Configuradas"/> son las claves de <c>fis_forma_pago</c> de la empresa.</summary>
    internal sealed record FormasMedidas(IReadOnlyList<string> Ganadoras, IReadOnlyList<string> Configuradas);

    internal sealed record Sustitucion(Guid OriginalId, string OriginalUuid);
}
