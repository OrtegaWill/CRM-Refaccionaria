using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion.Comprobantes;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Plataforma.Fiscal.Contratos;
using Plataforma.Fiscal.Dominio.Armado;
using Plataforma.Fiscal.Dominio.Xml;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Fiscal.Aplicacion.NotasDeCredito;

/// <summary>Cómo terminó una devolución en una vuelta: egreso creado, en espera (no se escribió nada) u otra vuelta lo creó al mismo tiempo.</summary>
public enum ResultadoDeNotaDeCredito
{
    Emitida,
    EnEspera,
    Carrera,
}

/// <summary>Por qué una devolución todavía no puede tener su egreso; son los valores de <c>motivo</c> de <c>fis.nota_credito.en_espera</c> (enmienda de DEC-195).</summary>
internal static class MotivosDeEspera
{
    public const string FacturaNoTimbrada = "facturaNoTimbrada";
    public const string CancelacionEnCurso = "cancelacionEnCurso";
    public const string SustitucionEnCurso = "sustitucionEnCurso";
    public const string ConfiguracionIncompleta = "configuracionIncompleta";
    public const string FormaNoDefinida = "formaNoDefinida";
    public const string TopeExcedido = "topeExcedido";
    public const string ImporteCero = "importeCero";
    public const string ClavesIncompletas = "clavesIncompletas";
    public const string Preparacion = "preparacion";
}

/// <summary>Un intento de egreso: cómo terminó, el comprobante si nació y, si esperó, el error que lo explica (la tarea solo cuenta; el reintento lo responde).</summary>
internal sealed record IntentoDeNotaDeCredito(ResultadoDeNotaDeCredito Resultado, Guid? ComprobanteId = null, ErrorRegla? Causa = null);

/// <summary>El egreso fallido que una persona vuelve a pedir: identificador nuevo de la terminal, motivo y sesión (enmienda de DEC-195).</summary>
internal sealed record ReintentoPedido(SesionActual Sesion, Guid OrigenId, Guid NuevoId, string Motivo);

/// <summary>Lo que hizo una vuelta: cuántas devoluciones se revisaron y qué pasó con cada una.</summary>
public sealed record VueltaDeNotasDeCredito(int Revisadas, int Emitidas, int EnEspera, int Carreras);

/// <summary>
/// Nota de crédito por devolución (SPEC-FIS-001 §6.1 punto 13, BR-FIS-003). Sin sesión: busca devoluciones de documentos amparados por un comprobante <c>timbrado</c> y crea un egreso
/// por devolución, en una transacción cada uno. La llave única <c>devolucion_activa</c> impide dos egresos aunque la tarea corra dos veces. La devolución de VEN no espera a FIS: aquí solo
/// se lee VEN por su contrato (C1) y nunca se escribe en sus tablas.
/// </summary>
public sealed class EmisionDeNotasDeCredito(
    IConexionOperacion operacion,
    ComandosSql sql,
    IReloj reloj,
    IGeneradorIdentificador identificadores,
    IFolios folios,
    IEventos eventos,
    IParametros parametros,
    RegistroFiscal registro,
    IDocumentosParaIntegracion documentos,
    ConsultaDeCatalogos catalogos,
    AdministrarCertificados certificados,
    IEnumerable<IProveedorTimbrado> proveedores)
{
    public const string TipoDeFolio = "fis.egreso";
    public const string Tipo = "egreso";
    public const string TipoDeComprobante = "E";
    public const string FormaDeLaFactura = "factura";
    public const string TareaDeRevision = "fis.notaDeCredito.revision";

    /// <summary>La relectura de devoluciones y de facturas recién timbradas (punto 13).</summary>
    public static readonly TimeSpan Ventana = TimeSpan.FromHours(24);

    private const int Lote = 200;
    private const string PuntoDeGuardado = "fis_egreso";
    private static readonly JsonSerializerOptions OpcionesEvento = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Una vuelta de todas las sucursales con emisor. Sin candidatas no escribe nada. Completa: además de las últimas 24 horas, todas las devoluciones de documentos
    /// amparados por un comprobante timbrado; así ninguna que esperó más de un día (F13, forma, cancelación, certificado, tarea detenida) queda fuera (punto 13). La tarea la pide al
    /// arrancar su primera vuelta y una vez al día.
    /// </summary>
    public async Task<VueltaDeNotasDeCredito> EmitirPendientesAsync(CancellationToken cancelacion) => await EmitirPendientesAsync(false, cancelacion);

    public async Task<VueltaDeNotasDeCredito> EmitirPendientesAsync(bool completa, CancellationToken cancelacion)
    {
        var total = new VueltaDeNotasDeCredito(0, 0, 0, 0);
        foreach (var (empresa, sucursal) in await SucursalesAsync(cancelacion))
        {
            var v = await EmitirDeSucursalAsync(empresa, sucursal, completa, cancelacion);
            total = new VueltaDeNotasDeCredito(total.Revisadas + v.Revisadas, total.Emitidas + v.Emitidas, total.EnEspera + v.EnEspera, total.Carreras + v.Carreras);
        }

        return total;
    }

    public async Task<VueltaDeNotasDeCredito> EmitirDeSucursalAsync(Guid empresaId, Guid sucursalId, bool completa, CancellationToken cancelacion)
    {
        Auditar(empresaId, sucursalId);
        var configuracion = await ConfiguracionAsync(sucursalId, cancelacion);
        if (configuracion is null)
        {
            // F13 sin responder: no se emite nada (DEC-098).
            return new VueltaDeNotasDeCredito(0, 0, 0, 0);
        }

        var candidatas = await CandidatasAsync(empresaId, sucursalId, completa, cancelacion);
        int emitidas = 0, espera = 0, carreras = 0;
        foreach (var devolucion in candidatas)
        {
            Auditar(empresaId, sucursalId);
            var r = await operacion.EjecutarAsync(
                async ct => Resultado.Correcto(await EmitirAsync(empresaId, sucursalId, devolucion, configuracion, null, ct)), cancelacion);
            // Solo la llave única es carrera; cualquier otra falla deja la devolución en espera para la siguiente vuelta.
            var resultado = r.EsCorrecto ? r.Valor.Resultado : ResultadoDeNotaDeCredito.EnEspera;
            switch (resultado)
            {
                case ResultadoDeNotaDeCredito.Emitida:
                    emitidas++;
                    break;
                case ResultadoDeNotaDeCredito.Carrera:
                    carreras++;
                    break;
                default:
                    espera++;
                    break;
            }
        }

        return new VueltaDeNotasDeCredito(candidatas.Count, emitidas, espera, carreras);
    }

    /// <summary>
    /// Revisión diaria (punto 13): por documento amparado por un comprobante timbrado, lo devuelto contra la suma de sus egresos vivos. Devuelve el texto para la bitácora de tareas.
    /// </summary>
    public async Task<string> RevisarDiferenciasAsync(CancellationToken cancelacion)
    {
        var textos = new List<string>();
        int conDiferencia = 0, reintentables = 0;
        foreach (var (empresa, sucursal) in await SucursalesAsync(cancelacion))
        {
            var es = new (string, object?)[] { ("@e", empresa), ("@s", sucursal) };
            var amparados = await sql.ListarAsync(
                "SELECT d.documento_venta_id, d.documento_folio FROM fis_comprobante_documento d JOIN fis_comprobante c ON c.id = d.comprobante_id " +
                "WHERE d.empresa_id = @e AND d.sucursal_id = @s AND d.ampara_activo IS NOT NULL AND c.estado = 'timbrado' ORDER BY d.documento_venta_id",
                l => (Documento: l.GetGuid(0), Folio: l.GetString(1)), cancelacion, es);
            var egresos = (await sql.ListarAsync(
                    "SELECT d.documento_venta_id, SUM(d.total) FROM fis_comprobante_documento d JOIN fis_comprobante c ON c.id = d.comprobante_id " +
                    "WHERE d.empresa_id = @e AND d.sucursal_id = @s AND d.papel = 'corrige' AND d.activo = 1 AND c.tipo = 'egreso' " +
                    "AND c.estado NOT IN ('rechazado', 'descartado', 'cancelado') GROUP BY d.documento_venta_id",
                    l => (Documento: l.GetGuid(0), Total: l.GetDecimal(1)), cancelacion, es))
                .ToDictionary(x => x.Documento, x => x.Total);
            var conEgresoVivo = (await sql.ListarAsync(
                    "SELECT d.devolucion_id FROM fis_comprobante_documento d JOIN fis_comprobante c ON c.id = d.comprobante_id " +
                    "WHERE d.empresa_id = @e AND d.sucursal_id = @s AND d.papel = 'corrige' AND d.activo = 1 AND c.estado NOT IN ('rechazado', 'descartado', 'cancelado')",
                    l => l.GetGuid(0), cancelacion, es))
                .ToHashSet();
            var porRehacer = (await sql.ListarAsync(
                    "SELECT d.devolucion_id FROM fis_comprobante c JOIN fis_comprobante_documento d ON d.comprobante_id = c.id " +
                    "WHERE c.empresa_id = @e AND c.sucursal_id = @s AND " + ReintentarNotaDeCredito.CondicionReintentable,
                    l => l.GetGuid(0), cancelacion, es))
                .ToHashSet();
            foreach (var lote in amparados.Chunk(500))
            {
                var devoluciones = (await documentos.DevolucionesAsync(empresa, sucursal, [.. lote.Select(a => a.Documento)], cancelacion))
                    .ToLookup(d => d.DocumentoId);
                foreach (var a in lote)
                {
                    var d = devoluciones[a.Documento].Sum(x => x.Importe);
                    var n = egresos.GetValueOrDefault(a.Documento);
                    if (d != n)
                    {
                        textos.Add(string.Create(CultureInfo.InvariantCulture, $"{a.Folio} devuelto {d:0.00} egresos {n:0.00}"));
                        var sinEgreso = devoluciones[a.Documento].Where(x => x.Importe != 0m && !conEgresoVivo.Contains(x.Id)).ToList();
                        conDiferencia += sinEgreso.Count;
                        reintentables += sinEgreso.Count(x => porRehacer.Contains(x.Id));
                    }
                }
            }
        }

        if (reintentables > 0)
        {
            // Primero: la bitácora de tareas conserva solo los primeros 500 caracteres.
            textos.Insert(0, string.Create(CultureInfo.InvariantCulture, $"devoluciones con diferencia: {conDiferencia}, reintentables: {reintentables}"));
        }

        return textos.Count == 0 ? "sin diferencias" : string.Join("; ", textos);
    }

    private Task<IReadOnlyList<(Guid Empresa, Guid Sucursal)>> SucursalesAsync(CancellationToken cancelacion) =>
        sql.ListarAsync(
            "SELECT s.empresa_id, s.sucursal_id FROM fis_sucursal s JOIN fis_emisor m ON m.empresa_id = s.empresa_id ORDER BY s.empresa_id, s.sucursal_id",
            l => (l.GetGuid(0), l.GetGuid(1)), cancelacion);

    private void Auditar(Guid empresaId, Guid sucursalId)
    {
        operacion.Auditoria.EmpresaId = empresaId;
        operacion.Auditoria.SucursalId = sucursalId;
        operacion.Auditoria.UsuarioId = null;
        operacion.Auditoria.DispositivoId = null;
    }

    /// <summary>Los tres valores de F13 [CONT]; nulo si falta alguno.</summary>
    internal async Task<ConfiguracionDeEgreso?> ConfiguracionAsync(Guid sucursalId, CancellationToken ct)
    {
        var relacion = await ParametroAsync(ParametrosDeFiscal.EgresoTipoRelacion, sucursalId, ct);
        var uso = await ParametroAsync(ParametrosDeFiscal.EgresoUsoCfdi, sucursalId, ct);
        var forma = await ParametroAsync(ParametrosDeFiscal.EgresoFormaPago, sucursalId, ct);
        return string.IsNullOrWhiteSpace(relacion) || string.IsNullOrWhiteSpace(uso) || !string.Equals(forma, FormaDeLaFactura, StringComparison.Ordinal)
            ? null
            : new ConfiguracionDeEgreso(relacion.Trim(), uso.Trim());
    }

    private async Task<string?> ParametroAsync(string codigo, Guid sucursalId, CancellationToken ct) =>
        (await parametros.ObtenerAsync(codigo, sucursalId, ct)) is { EsCorrecto: true } p ? p.Valor.Valor : null;

    /// <summary>Devoluciones de las últimas 24 horas y las de documentos cuyo comprobante se timbró en ese lapso, sin las que ya tienen egreso, en orden de registro.</summary>
    private async Task<List<DevolucionDeDocumento>> CandidatasAsync(Guid empresaId, Guid sucursalId, bool completa, CancellationToken ct)
    {
        var desde = Utiles.Truncar(reloj.Ahora) - Ventana;
        var todas = new Dictionary<Guid, DevolucionDeDocumento>();
        Guid? despues = null;
        while (true)
        {
            var lote = await documentos.DevolucionesDesdeAsync(empresaId, sucursalId, desde, despues, Lote, ct);
            foreach (var d in lote)
            {
                todas[d.Id] = d;
            }

            if (lote.Count < Lote)
            {
                break;
            }

            despues = lote[^1].Id;
        }

        var timbrados = await sql.ListarAsync(
            "SELECT DISTINCT d.documento_venta_id FROM fis_comprobante c JOIN fis_comprobante_documento d ON d.comprobante_id = c.id " +
            "WHERE c.empresa_id = @e AND c.sucursal_id = @s AND c.tipo IN ('ingreso', 'global') AND c.estado = 'timbrado' AND (@completa OR c.timbrado_en >= @desde) AND d.ampara_activo IS NOT NULL",
            l => l.GetGuid(0), ct, ("@e", empresaId), ("@s", sucursalId), ("@desde", desde), ("@completa", completa));
        foreach (var lote in timbrados.Chunk(500))
        {
            foreach (var d in await documentos.DevolucionesAsync(empresaId, sucursalId, lote, ct))
            {
                todas[d.Id] = d;
            }
        }

        if (todas.Count == 0)
        {
            return [];
        }

        var conEgreso = new HashSet<Guid>();
        foreach (var lote in todas.Keys.Chunk(500))
        {
            var nombres = lote.Select((_, i) => "@d" + i.ToString(CultureInfo.InvariantCulture)).ToList();
            conEgreso.UnionWith(await sql.ListarAsync(
                $"SELECT devolucion_id FROM fis_comprobante_documento WHERE empresa_id = @e AND sucursal_id = @s AND papel = 'corrige' AND devolucion_id IN ({string.Join(", ", nombres)})",
                l => l.GetGuid(0), ct, [("@e", empresaId), ("@s", sucursalId), .. lote.Select((id, i) => (nombres[i], (object?)id))]));
        }

        return [.. todas.Values.Where(d => !conEgreso.Contains(d.Id)).OrderBy(d => d.CreadoEn).ThenBy(d => d.Id)];
    }

    /// <summary>
    /// El único armado de un egreso, para la tarea (sin <paramref name="reintento"/>) y para <see cref="ReintentarNotaDeCredito"/>. Corre dentro de la transacción de quien lo llama; si no
    /// resulta <c>Emitida</c> no deja nada escrito. Sin <paramref name="configuracion"/> (F13) espera.
    /// </summary>
    internal async Task<IntentoDeNotaDeCredito> EmitirAsync(
        Guid empresaId, Guid sucursalId, DevolucionDeDocumento devolucion, ConfiguracionDeEgreso? configuracion, ReintentoPedido? reintento, CancellationToken ct)
    {
        var es = new (string, object?)[] { ("@e", empresaId), ("@s", sucursalId) };

        // Un egreso en 0.00 no se da por válido (DEC-179).
        var lineasDevueltas = devolucion.Lineas.Where(l => l.Importe != 0m).ToList();
        if (devolucion.Importe <= 0m || lineasDevueltas.Count == 0)
        {
            return Espera(MotivosDeEspera.ImporteCero);
        }

        // ---------- la factura que ampara el documento ----------
        var factura = Utiles.Primero(await sql.ListarAsync(
            "SELECT c.id, c.tipo, c.estado, c.uuid, c.receptor_tercero_id, c.receptor_rfc, c.receptor_nombre, c.receptor_regimen, c.receptor_codigo_postal, c.uso_cfdi, c.forma_pago, " +
            "d.documento_folio, d.total FROM fis_comprobante_documento d JOIN fis_comprobante c ON c.id = d.comprobante_id WHERE d.empresa_id = @e AND d.sucursal_id = @s AND d.ampara_activo = @doc",
            l => new FacturaLeida(
                l.GetGuid(0), l.GetString(1), l.GetString(2), Utiles.TextoONulo(l, 3), Utiles.GuidONulo(l, 4), l.GetString(5), l.GetString(6), l.GetString(7), l.GetString(8), l.GetString(9),
                Utiles.TextoONulo(l, 10), l.GetString(11), l.GetDecimal(12)),
            ct, [.. es, ("@doc", devolucion.DocumentoId)]));

        // Sin factura, o sin timbrar, o con cancelación en curso: espera (punto 13). Una factura emitida después arrastra la devolución (F6).
        if (factura is null || !string.Equals(factura.Estado, "timbrado", StringComparison.Ordinal) || factura.Uuid is null)
        {
            return Espera(MotivoDeLaBase(factura?.Estado));
        }

        // Con una sustitución en curso, espera su resultado.
        if (await sql.ContarAsync("SELECT COUNT(*) FROM fis_comprobante WHERE empresa_id = @e AND sucursal_id = @s AND sustituto_vivo = @c", ct, [.. es, ("@c", factura.Id)]) > 0)
        {
            return Espera(MotivosDeEspera.SustitucionEnCurso);
        }

        if (configuracion is null)
        {
            return Espera(MotivosDeEspera.ConfiguracionIncompleta);
        }

        // Tope: los egresos vivos del documento más este no pasan del total amparado.
        var yaEmitido = Convert.ToDecimal(
            await sql.EscalarAsync(
                "SELECT COALESCE(SUM(d.total), 0) FROM fis_comprobante_documento d JOIN fis_comprobante c ON c.id = d.comprobante_id WHERE d.empresa_id = @e AND d.sucursal_id = @s " +
                "AND d.documento_venta_id = @doc AND d.papel = 'corrige' AND d.activo = 1 AND c.estado NOT IN ('rechazado', 'descartado', 'cancelado')",
                ct, [.. es, ("@doc", devolucion.DocumentoId)]),
            CultureInfo.InvariantCulture);
        if (yaEmitido + devolucion.Importe > factura.TotalDocumento)
        {
            return Espera(MotivosDeEspera.TopeExcedido);
        }

        if (factura.FormaPago is null || string.Equals(factura.FormaPago, SolicitarComprobante.FormaPorDefinir, StringComparison.Ordinal))
        {
            // F13: una factura sin forma definida (no pagada) espera la respuesta del contador.
            return Espera(MotivosDeEspera.FormaNoDefinida);
        }

        // ---------- emisor, sucursal, proveedor, catálogo y certificado ----------
        var emisor = Utiles.Primero(await sql.ListarAsync(
            "SELECT rfc, nombre, regimen_fiscal, ambiente, proveedor FROM fis_emisor WHERE empresa_id = @e",
            l => new EmisorLeido(l.GetString(0), l.GetString(1), l.GetString(2), l.GetString(3), Utiles.TextoONulo(l, 4)), ct, ("@e", empresaId)));
        var sucursal = Utiles.Primero(await sql.ListarAsync(
            "SELECT codigo_postal, zona_horaria FROM fis_sucursal WHERE empresa_id = @e AND sucursal_id = @s", l => Tuple.Create(l.GetString(0), l.GetString(1)), ct, es));
        if (emisor is null)
        {
            return Falta(ErroresFiscales.EmisorIncompleto());
        }

        if (emisor.Proveedor is null || !proveedores.Any(x => string.Equals(x.Clave, emisor.Proveedor, StringComparison.Ordinal)))
        {
            return Falta(ErroresFiscales.ProveedorNoConfigurado());
        }

        if (sucursal is null || ZonasHorarias.Buscar(sucursal.Item2) is not { } zona)
        {
            return Falta(ErroresFiscales.EnEsperaPorPreparacion(new Faltante("sucursal", "Capture el código postal y la zona horaria fiscales de la sucursal.")));
        }

        var version = await catalogos.VigenteAsync(ct);
        if (version is null)
        {
            return Falta(ErroresFiscales.CatalogoNoCargado());
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        var local = TimeZoneInfo.ConvertTime(ahora, zona).DateTime;
        var fecha = new DateTime(local.Year, local.Month, local.Day, local.Hour, local.Minute, local.Second, DateTimeKind.Unspecified);
        var dia = DateOnly.FromDateTime(fecha);
        var esGlobal = string.Equals(factura.Tipo, "global", StringComparison.Ordinal);
        var uso = esGlobal ? factura.UsoCfdi : configuracion.UsoCfdi;
        if ((await catalogos.EvaluarUnaAsync(version.Id, CatalogosDelSat.UsoCfdi, uso, dia, ct)).Estado != EstadoDeClave.Vigente
            || (await catalogos.EvaluarUnaAsync(version.Id, CatalogosDelSat.TipoRelacion, configuracion.TipoRelacion, dia, ct)).Estado != EstadoDeClave.Vigente)
        {
            // El uso o el tipo de relación configurados no están vigentes en el catálogo cargado.
            return Espera(MotivosDeEspera.ConfiguracionIncompleta);
        }

        var lineas = esGlobal
            ? await LineasDeGlobalAsync(empresaId, sucursalId, factura.Id, devolucion, lineasDevueltas, ct)
            : await LineasDeFacturaAsync(empresaId, sucursalId, factura.Id, lineasDevueltas, ct);
        if (lineas is null)
        {
            return Espera(MotivosDeEspera.ClavesIncompletas);
        }

        var certificado = Utiles.Primero(await sql.ListarAsync(
            "SELECT id, numero, certificado FROM fis_certificado WHERE empresa_id = @e AND estado = 'activo'",
            l => Tuple.Create(l.GetGuid(0), l.GetString(1), Utiles.Bytes(l, 2)), ct, ("@e", empresaId)));
        // Modo «sella el proveedor» (SPEC-FIS-002 §6.1; IT-592): solicitud JSON a la ruta de notas de crédito, sin la llave del certificado.
        var sellaElProveedor = proveedores.First(x => string.Equals(x.Clave, emisor.Proveedor, StringComparison.Ordinal)).Capacidades is { SellaElEmisor: false };
        var llave = sellaElProveedor ? Resultado.Correcto(Array.Empty<byte>()) : await certificados.LlaveActivaAsync(empresaId, ct);
        if ((certificado is null && !sellaElProveedor) || !llave.EsCorrecto)
        {
            return Falta(ErroresFiscales.CertificadoNoDisponible());
        }

        var tope = await TopeDeCentavosAsync(sucursalId, ct);

        // ---------- folio interno, armado y sello ----------
        var transaccion = operacion.Transaccion!;
        await transaccion.SaveAsync(PuntoDeGuardado, ct);
        var folio = await folios.SiguienteAsync(sucursalId, TipoDeFolio, ct);
        if (!folio.EsCorrecto)
        {
            CryptographicOperations.ZeroMemory(llave.Valor);
            await transaccion.RollbackAsync(PuntoDeGuardado, ct);
            return Falta(folio.Error!);
        }

        var serie = folio.Valor.Prefijo;
        var numeroDeFolio = folio.Valor.Texto.StartsWith(serie, StringComparison.Ordinal) ? folio.Valor.Texto[serie.Length..].TrimStart('-') : folio.Valor.Texto;
        var encabezado = new EncabezadoDeComprobante(
            TipoDeComprobante, serie, numeroDeFolio, fecha, factura.FormaPago, SolicitarComprobante.MetodoContado, sucursal.Item1, ValoresDeLaGlobal.Exportacion,
            new Emisor(emisor.Rfc, emisor.Nombre, emisor.Regimen),
            new Receptor(factura.ReceptorRfc, factura.ReceptorNombre, factura.ReceptorCodigoPostal, factura.ReceptorRegimen, uso),
            new Relacionados(configuracion.TipoRelacion, [factura.Uuid]), null);
        var armado = ArmadorDeEgreso.Armar(encabezado, lineas, devolucion.Importe, tope);
        if (armado.Comprobante is not { } comprobante)
        {
            CryptographicOperations.ZeroMemory(llave.Valor);
            await transaccion.RollbackAsync(PuntoDeGuardado, ct);
            return Falta(ErroresFiscales.DeArmado(armado.Error!.Codigo, armado.Error.Mensaje));
        }

        byte[] xml;
        if (sellaElProveedor)
        {
            var solicitud = ConvertidorDeSolicitud.Convertir(comprobante, await EmisorEnProveedor.LeerAsync(sql, empresaId, emisor.Proveedor, emisor.Ambiente, ct));
            if (solicitud.Error is { } errorDeSolicitud)
            {
                await transaccion.RollbackAsync(PuntoDeGuardado, ct);
                return Falta(ErroresFiscales.DeArmado(errorDeSolicitud.Codigo, errorDeSolicitud.Mensaje));
            }

            xml = solicitud.Bytes!;
        }
        else
        {
            var sellado = SolicitarComprobante.Sellar(comprobante, certificado!.Item3, llave.Valor);
            if (sellado.Sellado is null)
            {
                await transaccion.RollbackAsync(PuntoDeGuardado, ct);
                return Falta(ErroresFiscales.DeArmado(sellado.Errores[0].Codigo, sellado.Errores[0].Mensaje));
            }

            xml = Encoding.UTF8.GetBytes(sellado.Sellado.Xml);
        }

        var sha = SHA256.HashData(xml);
        var id = reintento?.NuevoId ?? identificadores.Nuevo();
        var origen = reintento is null ? [("@ahora", ahora), ("@u", null), ("@dsp", null)] : Utiles.Origen(reintento.Sesion, ahora);

        // ---------- escritura ----------
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO fis_comprobante (id, empresa_id, sucursal_id, tipo, estado, requiere_atencion, ambiente, proveedor, serie, folio, fecha, zona_horaria, emisor_rfc, emisor_nombre, emisor_regimen, " +
                "lugar_expedicion, receptor_tercero_id, receptor_rfc, receptor_nombre, receptor_regimen, receptor_codigo_postal, uso_cfdi, forma_pago, metodo_pago, moneda, subtotal, descuento, impuestos, total, " +
                "ajuste_total, certificado_id, certificado_numero, catalogo_version_id, armado_numero, reintento_de_id, creado_en, creado_por, dispositivo_id, version) VALUES (@id, @e, @s, @tipo, 'pendiente', 0, @amb, @prov, " +
                "@serie, @folio, @fecha, @zona, @erfc, @enom, @ereg, @lugar, @rter, @rrfc, @rnom, @rreg, @rcp, @uso, @forma, @metodo, @moneda, @sub, @desc, @imp, @total, @ajuste, @cert, @certnum, @cat, 1, @reintentoDe, " +
                "@ahora, @u, @dsp, 1)",
                ct,
                [.. origen, .. es, ("@id", id), ("@tipo", Tipo), ("@amb", emisor.Ambiente), ("@prov", emisor.Proveedor), ("@serie", serie), ("@folio", numeroDeFolio), ("@fecha", fecha),
                    ("@zona", sucursal.Item2), ("@erfc", emisor.Rfc), ("@enom", comprobante.Encabezado.Emisor.Nombre), ("@ereg", emisor.Regimen), ("@lugar", sucursal.Item1),
                    ("@rter", factura.ReceptorTerceroId), ("@rrfc", factura.ReceptorRfc), ("@rnom", comprobante.Encabezado.Receptor.Nombre), ("@rreg", factura.ReceptorRegimen),
                    ("@rcp", factura.ReceptorCodigoPostal), ("@uso", uso), ("@forma", factura.FormaPago), ("@metodo", SolicitarComprobante.MetodoContado), ("@moneda", FormatoFiscal.Moneda),
                    ("@sub", comprobante.SubTotal), ("@desc", comprobante.Descuento ?? 0m), ("@imp", comprobante.TotalImpuestosTrasladados ?? 0m), ("@total", comprobante.Total),
                    ("@ajuste", comprobante.AjusteTotal), ("@cert", certificado?.Item1), ("@certnum", certificado?.Item2), ("@cat", version.Id), ("@reintentoDe", reintento?.OrigenId)]);
            _ = await sql.EjecutarAsync(
                "INSERT INTO fis_comprobante_documento (id, empresa_id, sucursal_id, comprobante_id, documento_venta_id, documento_folio, papel, devolucion_id, total, activo, creado_en, creado_por, " +
                "dispositivo_id, version) VALUES (@id, @e, @s, @c, @d, @dfolio, 'corrige', @dev, @total, 1, @ahora, @u, @dsp, 1)",
                ct,
                [.. origen, .. es, ("@id", identificadores.Nuevo()), ("@c", id), ("@d", devolucion.DocumentoId), ("@dfolio", factura.DocumentoFolio), ("@dev", devolucion.Id),
                    ("@total", devolucion.Importe)]);
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            // Otra vuelta o persona creó el egreso de esta devolución (llaves devolucion_activa y reintento_de_id): se revierte el folio y lo escrito, y no se insiste.
            await transaccion.RollbackAsync(PuntoDeGuardado, ct);
            return new IntentoDeNotaDeCredito(ResultadoDeNotaDeCredito.Carrera);
        }

        _ = await sql.EjecutarAsync(
            "INSERT INTO fis_comprobante_relacion (id, empresa_id, sucursal_id, comprobante_id, relacionado_id, uuid_relacionado, tipo_relacion, creado_en, creado_por, dispositivo_id) " +
            "VALUES (@id, @e, @s, @c, @r, @uuid, @tipo, @ahora, @u, @dsp)",
            ct, [.. origen, .. es, ("@id", identificadores.Nuevo()), ("@c", id), ("@r", factura.Id), ("@uuid", factura.Uuid), ("@tipo", configuracion.TipoRelacion)]);

        // Carrera con «Cancelar» y «Sustituir» (punto 13, IT-119): la llave de la relación espera a quien bloqueó la factura. Se relee con bloqueo compartido: si ya no está timbrada o tiene
        // un sustituto vivo, se revierte el egreso y la devolución espera.
        var estadoAhora = await sql.EscalarAsync("SELECT estado FROM fis_comprobante WHERE id = @c AND empresa_id = @e AND sucursal_id = @s FOR SHARE", ct, [.. es, ("@c", factura.Id)]) as string;
        var sustitutos = await sql.ContarAsync(
            "SELECT COUNT(*) FROM fis_comprobante WHERE sustituye_a_id = @c AND empresa_id = @e AND sucursal_id = @s AND estado NOT IN ('rechazado', 'descartado', 'cancelado') FOR SHARE",
            ct, [.. es, ("@c", factura.Id)]);
        if (!string.Equals(estadoAhora, "timbrado", StringComparison.Ordinal) || sustitutos > 0)
        {
            await transaccion.RollbackAsync(PuntoDeGuardado, ct);
            return Espera(string.Equals(estadoAhora, "timbrado", StringComparison.Ordinal) ? MotivosDeEspera.SustitucionEnCurso : MotivoDeLaBase(estadoAhora));
        }

        await InsertarConceptosAsync(origen, es, id, devolucion.DocumentoId, lineasDevueltas, comprobante, ct);
        _ = await sql.EjecutarAsync(
            "INSERT INTO fis_comprobante_xml (id, empresa_id, sucursal_id, comprobante_id, tipo, numero, contenido, sha256, creado_en, creado_por, dispositivo_id) " +
            "VALUES (@id, @e, @s, @c, @tipoxml, 1, @x, @sha, @ahora, @u, @dsp)",
            ct, [.. origen, .. es, ("@id", identificadores.Nuevo()), ("@c", id), ("@tipoxml", sellaElProveedor ? "solicitud" : "sellado"), ("@x", xml), ("@sha", sha)]);
        _ = await sql.EjecutarAsync(
            "INSERT INTO fis_cola (id, empresa_id, sucursal_id, operacion, comprobante_id, estado, intentos, proximo_en, creado_en, creado_por, dispositivo_id, version) " +
            "VALUES (@id, @e, @s, 'timbrar', @c, 'pendiente', 0, @ahora, @ahora, @u, @dsp, 1)",
            ct, [.. origen, .. es, ("@id", identificadores.Nuevo()), ("@c", id)]);
        var operacionDeBitacora = reintento is null ? "solicitar" : "reintentar";
        _ = await sql.EjecutarAsync(
            "INSERT INTO fis_bitacora (id, empresa_id, sucursal_id, comprobante_id, operacion, resultado, mensaje, referencia, xml_sha256, creado_en, creado_por, dispositivo_id) " +
            "VALUES (@id, @e, @s, @c, @op, 'pendiente', @motivo, @ref, @sha, @ahora, @u, @dsp)",
            ct, [.. origen, .. es, ("@id", identificadores.Nuevo()), ("@c", id), ("@op", operacionDeBitacora), ("@motivo", reintento?.Motivo), ("@ref", ReferenciaDeEnvio.De(id).Valor), ("@sha", sha)]);
        var nuevos = new Dictionary<string, object?>
        {
            ["tipo"] = Tipo,
            ["documentoId"] = devolucion.DocumentoId,
            ["devolucionId"] = devolucion.Id,
            ["relacionadoId"] = factura.Id,
            ["serie"] = serie,
            ["folio"] = numeroDeFolio,
            ["receptorRfc"] = factura.ReceptorRfc,
            ["total"] = comprobante.Total,
            ["estado"] = "pendiente",
        };
        if (reintento is not null)
        {
            nuevos["reintentoDeId"] = reintento.OrigenId;
            nuevos["motivo"] = reintento.Motivo;
        }

        await registro.BitacoraAsync("fis_comprobante", id, operacionDeBitacora, null, nuevos, ct);
        var cuerpo = CuerpoRegistrado(id, serie, numeroDeFolio, fecha, emisor, factura, uso, comprobante, devolucion, configuracion.TipoRelacion);
        cuerpo = await Plataforma.Fiscal.Aplicacion.Sincronizacion.TablasDeFiscalReplicadas.ConFilasAsync(
            sql, empresaId, sucursalId, id, EventosFiscales.Registrado, reintento is null ? cuerpo : ConReintento(cuerpo, reintento.OrigenId), ct);
        _ = await eventos.PublicarAsync(
            new EventoNuevo(empresaId, sucursalId, EventosFiscales.Registrado, EventosFiscales.Version, cuerpo, ahora),
            ct);
        return new IntentoDeNotaDeCredito(ResultadoDeNotaDeCredito.Emitida, id);
    }

    private static IntentoDeNotaDeCredito Espera(string motivo) => new(ResultadoDeNotaDeCredito.EnEspera, Causa: ErroresFiscales.NotaDeCreditoEnEspera(motivo));

    private static IntentoDeNotaDeCredito Falta(ErrorRegla causa) => new(ResultadoDeNotaDeCredito.EnEspera, Causa: causa);

    /// <summary>La factura que ampara no está lista: en cancelación, o simplemente sin timbrar.</summary>
    private static string MotivoDeLaBase(string? estado) =>
        string.Equals(estado, "cancelacionEnProceso", StringComparison.Ordinal) ? MotivosDeEspera.CancelacionEnCurso : MotivosDeEspera.FacturaNoTimbrada;

    /// <summary>El cuerpo de <c>fis.comprobante.registrado</c> con el campo aditivo <c>reintentoDeId</c>; los egresos de la tarea no lo llevan.</summary>
    private static string ConReintento(string cuerpo, Guid reintentoDeId)
    {
        var objeto = JsonNode.Parse(cuerpo)!.AsObject();
        objeto["reintentoDeId"] = reintentoDeId;
        return objeto.ToJsonString(OpcionesEvento);
    }

    /// <summary>Factura individual: cada línea devuelta toma clave, unidad, descripción, identificación, objeto e impuestos de su concepto en la factura. Nulo si falta alguno.</summary>
    private async Task<IReadOnlyList<LineaParaNotaDeCredito>?> LineasDeFacturaAsync(
        Guid empresaId, Guid sucursalId, Guid facturaId, List<LineaDevueltaDeDocumento> devueltas, CancellationToken ct)
    {
        var es = new (string, object?)[] { ("@e", empresaId), ("@s", sucursalId), ("@c", facturaId) };
        var conceptos = await sql.ListarAsync(
            "SELECT id, documento_linea_id, clave_producto, no_identificacion, clave_unidad, unidad, descripcion, objeto_impuesto FROM fis_comprobante_concepto " +
            "WHERE empresa_id = @e AND sucursal_id = @s AND comprobante_id = @c AND documento_linea_id IS NOT NULL ORDER BY numero",
            l => new ConceptoLeido(l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetString(3), l.GetString(4), Utiles.TextoONulo(l, 5), l.GetString(6), l.GetString(7)), ct, es);
        var impuestos = (await sql.ListarAsync(
                "SELECT i.concepto_id, i.impuesto_sat, i.tipo_factor, i.tasa_o_cuota FROM fis_comprobante_impuesto i JOIN fis_comprobante_concepto k ON k.id = i.concepto_id " +
                "WHERE k.empresa_id = @e AND k.sucursal_id = @s AND k.comprobante_id = @c ORDER BY i.concepto_id, i.numero",
                l => (Concepto: l.GetGuid(0), Impuesto: new ImpuestoDeLinea(l.GetString(1), l.GetString(2), l.IsDBNull(3) ? 0m : l.GetDecimal(3) * 100m, 0m)), ct, es))
            .ToLookup(x => x.Concepto, x => x.Impuesto);
        var lineas = new List<LineaParaNotaDeCredito>();
        foreach (var d in devueltas)
        {
            if (conceptos.FirstOrDefault(k => k.LineaId == d.LineaId) is not { } k)
            {
                return null;
            }

            lineas.Add(new LineaParaNotaDeCredito(
                k.ClaveProducto, string.IsNullOrEmpty(k.NoIdentificacion) ? null : k.NoIdentificacion, k.ClaveUnidad, k.Unidad, k.Descripcion, d.Cantidad, d.Importe, k.ObjetoImpuesto,
                [.. impuestos[k.Id]]));
        }

        return lineas;
    }

    /// <summary>
    /// Global (S4 caso I, F6): un concepto por línea devuelta con cantidad 1 y la clave, unidad, descripción e identificación del concepto de la venta en la global; los impuestos de la línea
    /// por la correspondencia de <c>fis_impuesto</c>, como al armar la global. Nulo si falta alguno.
    /// </summary>
    private async Task<IReadOnlyList<LineaParaNotaDeCredito>?> LineasDeGlobalAsync(
        Guid empresaId, Guid sucursalId, Guid globalId, DevolucionDeDocumento devolucion, List<LineaDevueltaDeDocumento> devueltas, CancellationToken ct)
    {
        var concepto = Utiles.Primero(await sql.ListarAsync(
            "SELECT id, documento_id, clave_producto, no_identificacion, clave_unidad, unidad, descripcion, objeto_impuesto FROM fis_comprobante_concepto " +
            "WHERE empresa_id = @e AND sucursal_id = @s AND comprobante_id = @c AND documento_id = @d ORDER BY numero LIMIT 1",
            l => new ConceptoLeido(l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetString(3), l.GetString(4), Utiles.TextoONulo(l, 5), l.GetString(6), l.GetString(7)), ct,
            ("@e", empresaId), ("@s", sucursalId), ("@c", globalId), ("@d", devolucion.DocumentoId)));
        if (concepto is null)
        {
            return null;
        }

        var correspondencias = await sql.ListarAsync(
            "SELECT impuesto_clave, tasa, impuesto_sat, tipo_factor FROM fis_impuesto WHERE empresa_id = @e",
            l => (Clave: l.GetString(0), Tasa: l.GetDecimal(1), Sat: l.GetString(2), Factor: l.GetString(3)), ct, ("@e", empresaId));
        var lineas = new List<LineaParaNotaDeCredito>();
        foreach (var d in devueltas)
        {
            var traslados = new List<ImpuestoDeLinea>();
            foreach (var i in d.Impuestos)
            {
                var c = correspondencias.FirstOrDefault(x => string.Equals(x.Clave, i.Clave, StringComparison.Ordinal) && x.Tasa == i.Tasa);
                if (c == default)
                {
                    return null;
                }

                traslados.Add(new ImpuestoDeLinea(c.Sat, c.Factor, i.Tasa, i.Monto));
            }

            lineas.Add(new LineaParaNotaDeCredito(
                concepto.ClaveProducto, string.IsNullOrEmpty(concepto.NoIdentificacion) ? null : concepto.NoIdentificacion, concepto.ClaveUnidad, concepto.Unidad, concepto.Descripcion, 1m, d.Importe,
                concepto.ObjetoImpuesto, traslados));
        }

        return lineas;
    }

    private async Task<int?> TopeDeCentavosAsync(Guid sucursalId, CancellationToken ct)
    {
        var valor = await ParametroAsync(ParametrosDeFiscal.AjusteCentavosMaximo, sucursalId, ct);
        return decimal.TryParse(valor, NumberStyles.Number, CultureInfo.InvariantCulture, out var pesos) && pesos >= 0
            ? (int)decimal.Round(pesos * 100m, 0, MidpointRounding.ToZero)
            : null;
    }

    private async Task InsertarConceptosAsync(
        (string, object?)[] origen, (string, object?)[] es, Guid comprobanteId, Guid documentoId, List<LineaDevueltaDeDocumento> devueltas, Dominio.Armado.Comprobante comprobante, CancellationToken ct)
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
                [.. origen, .. es, ("@id", conceptoId), ("@c", comprobanteId), ("@n", n + 1), ("@linea", devueltas[n].LineaId), ("@doc", documentoId), ("@clave", c.ClaveProdServ),
                    ("@noid", c.NoIdentificacion ?? string.Empty), ("@cant", c.Cantidad), ("@cu", c.ClaveUnidad), ("@unidad", c.Unidad), ("@descr", c.Descripcion), ("@vu", c.ValorUnitario),
                    ("@importe", c.Importe), ("@descuento", descuento), ("@base", c.Importe - descuento), ("@objeto", c.ObjetoImp), ("@ajuste", c.Ajuste)]);
            for (var i = 0; i < c.Traslados.Count; i++)
            {
                var t = c.Traslados[i];
                _ = await sql.EjecutarAsync(
                    "INSERT INTO fis_comprobante_impuesto (id, empresa_id, sucursal_id, concepto_id, numero, base, impuesto_sat, tipo_factor, tasa_o_cuota, importe, creado_en, creado_por, dispositivo_id) " +
                    "VALUES (@id, @e, @s, @k, @n, @base, @imp, @factor, @tasa, @importe, @ahora, @u, @dsp)",
                    ct, [.. origen, .. es, ("@id", identificadores.Nuevo()), ("@k", conceptoId), ("@n", i + 1), ("@base", t.Base), ("@imp", t.Impuesto), ("@factor", t.TipoFactor), ("@tasa", t.Tasa),
                        ("@importe", t.Importe)]);
            }
        }
    }

    private static string CuerpoRegistrado(
        Guid id, string serie, string folio, DateTime fecha, EmisorLeido emisor, FacturaLeida factura, string uso, Dominio.Armado.Comprobante c, DevolucionDeDocumento devolucion, string tipoRelacion) =>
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
                receptor = new { rfc = factura.ReceptorRfc, nombre = factura.ReceptorNombre, regimenFiscal = factura.ReceptorRegimen, codigoPostal = factura.ReceptorCodigoPostal },
                usoCfdi = uso,
                formaPago = factura.FormaPago,
                metodoPago = SolicitarComprobante.MetodoContado,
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
                documentos = new[] { new { documentoId = devolucion.DocumentoId, papel = "corrige", devolucionId = devolucion.Id, total = devolucion.Importe } },
                relaciones = new[] { new { comprobanteId = factura.Id, uuid = factura.Uuid, tipoRelacion } },
                version = 1,
            },
            OpcionesEvento);

    internal sealed record ConfiguracionDeEgreso(string TipoRelacion, string UsoCfdi);

    private sealed record EmisorLeido(string Rfc, string Nombre, string Regimen, string Ambiente, string? Proveedor);

    private sealed record FacturaLeida(
        Guid Id, string Tipo, string Estado, string? Uuid, Guid? ReceptorTerceroId, string ReceptorRfc, string ReceptorNombre, string ReceptorRegimen, string ReceptorCodigoPostal, string UsoCfdi,
        string? FormaPago, string DocumentoFolio, decimal TotalDocumento);

    private sealed record ConceptoLeido(Guid Id, Guid LineaId, string ClaveProducto, string NoIdentificacion, string ClaveUnidad, string? Unidad, string Descripcion, string ObjetoImpuesto);
}

/// <summary>La cola avisa que atendió algo (por ejemplo, un timbrado): la tarea de notas de crédito no espera al siguiente minuto (punto 13).</summary>
public sealed class SenalDeTimbrado : IDisposable
{
    private readonly SemaphoreSlim senal = new(0, 1);

    public void Avisar()
    {
        try
        {
            senal.Release();
        }
        catch (SemaphoreFullException)
        {
            // Ya había un aviso pendiente: basta con uno.
        }
    }

    /// <summary>Verdadero si llegó un aviso antes de <paramref name="espera"/>.</summary>
    public Task<bool> EsperarAsync(TimeSpan espera, CancellationToken cancelacion) => senal.WaitAsync(espera, cancelacion);

    public void Dispose() => senal.Dispose();
}
