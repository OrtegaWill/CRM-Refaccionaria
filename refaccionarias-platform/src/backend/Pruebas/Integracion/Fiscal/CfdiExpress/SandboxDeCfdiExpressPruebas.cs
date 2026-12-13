using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Plataforma.Compartido;
using Plataforma.Fiscal.Aplicacion.NotasDeCredito;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Plataforma.Fiscal.Aplicacion.Proveedores.CfdiExpress;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal.CfdiExpress;

/// <summary>
/// IT-592 (SPEC-FIS-002 §10, certificación en el sandbox): factura global, factura, sustitución, cancelación y nota de crédito a través del sistema (rutas, cola y adaptador real) contra el sandbox de
/// CFDI Express. <b>Solo corre en una PC con la llave</b>: sin <c>PLATAFORMA_SANDBOX_CFDIEXPRESS_LLAVE</c> (ruta del archivo con la llave <c>sk_test_</c>) y
/// <c>PLATAFORMA_SANDBOX_CFDIEXPRESS_URL</c> no hace nada; la CI no las tiene. La llave se lee del archivo y entra al sistema por <c>PUT /emisor/proveedor</c> (se guarda cifrada); nunca se
/// imprime. El emisor es el de pruebas ya dado de alta en la cuenta del sandbox (se lee de <c>GET /v1/merchants</c>; no se da de alta nada); el receptor, el de pruebas público del SAT.
/// Nada de las respuestas se guarda fuera de la base desechable.
/// </summary>
public sealed class SandboxDeCfdiExpressPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string VariableDeLlave = "PLATAFORMA_SANDBOX_CFDIEXPRESS_LLAVE";
    private const string VariableDeUrl = "PLATAFORMA_SANDBOX_CFDIEXPRESS_URL";

    // Receptor de pruebas público (ejemplo del esquema del proveedor y del SAT): no es un contribuyente real.
    private const string ReceptorRfc = "EKU9003173C9";
    private const string ReceptorNombre = "ESCUELA KEMPER URGATE";
    private const string ReceptorCp = "42501";

    private sealed record EmisorDelSandbox(string Id, string Rfc, string Nombre, string Regimen, string Cp);

    private static async Task<EmisorDelSandbox> EmisorAsync(Uri url, string llave)
    {
        using var http = new HttpClient { BaseAddress = url, Timeout = TimeSpan.FromSeconds(30) };
        using var p = new HttpRequestMessage(HttpMethod.Get, "v1/merchants?limit=100");
        p.Headers.Authorization = new AuthenticationHeaderValue("Bearer", llave);
        using var r = await http.SendAsync(p);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        using var json = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        var m = json.RootElement.GetProperty("data").EnumerateArray()
            .First(x => x.GetProperty("livemode").ValueKind == JsonValueKind.False && x.GetProperty("archivedAt").ValueKind == JsonValueKind.Null);
        return new EmisorDelSandbox(
            m.GetProperty("id").GetString()!, m.GetProperty("rfc").GetString()!, m.GetProperty("legalName").GetString()!, m.GetProperty("regimenFiscal").GetString()!, m.GetProperty("zip").GetString()!);
    }

    [Fact(Timeout = 600_000)]
    public async Task IT592_global_factura_sustitucion_cancelacion_y_nota_de_credito_timbran_en_el_sandbox_a_traves_del_sistema()
    {
        if (Environment.GetEnvironmentVariable(VariableDeLlave) is not { Length: > 0 } ruta || !Uri.TryCreate(Environment.GetEnvironmentVariable(VariableDeUrl), UriKind.Absolute, out var url))
        {
            return;
        }

        var llave = (await File.ReadAllTextAsync(ruta)).Trim();
        Assert.StartsWith("sk_test_", llave, StringComparison.Ordinal);
        var emisor = await EmisorAsync(url, llave);

        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto, s =>
        {
            s.RemoveAll<IProveedorTimbrado>();
            s.AddSingleton<IPagosRecibidosDeDocumento, PagosEnEfectivo>();
            s.AddSingleton<IComprobanteGuardado, ComprobanteGuardadoEnSql>();
            s.AddSingleton<IFuenteDeLlave, LlaveDeLaCredencial>();
            s.AddSingleton<IProveedorTimbrado>(p => new AdaptadorDeCfdiExpress(
                new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(10) },
                new OpcionesDeCfdiExpress(url, string.Empty, OpcionesDeCfdiExpress.AmbienteDePruebas, TimeSpan.FromHours(72), TimeSpan.FromMinutes(10)),
                p.GetRequiredService<IReloj>(), p.GetRequiredService<IComprobanteGuardado>(), p.GetRequiredService<ILogger<AdaptadorDeCfdiExpress>>(), p.GetRequiredService<IFuenteDeLlave>()));
        });
        var e = m.E;

        // El sandbox acepta la fecha hasta 70 h atrás: el reloj de la prueba se pone en el presente.
        e.Reloj.Ahora = DateTimeOffset.UtcNow.AddMinutes(-15);
        var empresa = EscenarioDeSesion.EmpresaId;
        await e.EjecutarAsync(
            $"UPDATE fis_emisor SET rfc = '{emisor.Rfc}', nombre = '{emisor.Nombre.Replace("'", "''", StringComparison.Ordinal)}', regimen_fiscal = '{emisor.Regimen}', ambiente = 'pruebas', proveedor = 'cfdiexpress' WHERE empresa_id = UUID_TO_BIN('{empresa}')");
        // El proveedor pone como lugar de expedición el código postal del emisor dado de alta en él: la sucursal se configura con ese mismo (con RFC genérico, CFDI40149 exige que coincidan).
        await e.EjecutarAsync($"UPDATE fis_sucursal SET codigo_postal = '{emisor.Cp}' WHERE empresa_id = UUID_TO_BIN('{empresa}')");
        await e.EjecutarAsync($"UPDATE fis_receptor SET rfc = '{ReceptorRfc}', nombre = '{ReceptorNombre}', regimen_fiscal = '601', codigo_postal = '{ReceptorCp}' WHERE empresa_id = UUID_TO_BIN('{empresa}')");

        // La llave y el emisor en el proveedor entran por la ruta de la pantalla (se guarda cifrada).
        var guardada = await e.EnviarAsync(
            HttpMethod.Put, "/api/v1/fis/emisor/proveedor", m.F.Admin,
            new { proveedor = "cfdiexpress", ambiente = "pruebas", credencial = new { llaveApi = llave }, emisorEnProveedor = emisor.Id }, EscenarioDeSesion.LaDeDesarrollo, ("Idempotency-Key", Guid.NewGuid().ToString()));
        Assert.True(guardada.Estado == HttpStatusCode.OK, guardada.Texto);

        // ---------- factura global del día anterior (en la zona de la sucursal, Ciudad de México) ----------
        var ayer = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-6)).AddDays(-1);
        var presente = e.Reloj.Ahora;
        e.Reloj.Ahora = new DateTimeOffset(ayer.ToDateTime(new TimeOnly(18, 0)), TimeSpan.Zero);
        await m.VentaCobradaAsync();
        e.Reloj.Ahora = presente;
        var serieGlobal = await e.PublicarAsync("/api/v1/core/series", m.T.Admin, new { tipoDocumento = "fis.global", prefijo = "S1G-", siguiente = 1, longitud = 6 });
        Assert.True(serieGlobal.Estado == HttpStatusCode.Created, serieGlobal.Texto);
        await e.ParametroAsync(m.T.Admin, "fis.global_periodicidad", "empresa", "diaria");
        var quienGlobal = await EscenarioFiscal.UsuarioAsync(e, "global", "fis.global.emitir", "fis.comprobante.consultar");
        var dia = ayer.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var propuesta = await e.ObtenerAsync($"/api/v1/fis/globales/propuesta?desde={dia}&hasta={dia}", quienGlobal);
        Assert.True(propuesta.Estado == HttpStatusCode.OK && propuesta.Cuerpo.GetProperty("cerrado").GetBoolean(), propuesta.Texto);
        var global = Guid.CreateVersion7();
        var g = await e.ConClaveAsync(
            HttpMethod.Post, "/api/v1/fis/globales", quienGlobal,
            new { globalId = global, desde = dia, hasta = dia, totalEsperado = propuesta.Cuerpo.GetProperty("total").GetDecimal(), documentosEsperados = propuesta.Cuerpo.GetProperty("documentos").GetInt32() },
            Guid.NewGuid().ToString());
        Assert.True(g.Estado is HttpStatusCode.OK or HttpStatusCode.Created, g.Texto);
        await HastaAsync(m, global, "timbrado");

        // ---------- factura de ingreso ----------
        var (documento, factura) = await TimbrarFacturaAsync(m);
        Assert.Matches("^[0-9A-Fa-f-]{36}$", await m.UuidAsync(factura));

        // ---------- sustitución (relación 04) y cancelación del original con motivo 01 ----------
        var cancela = await EscenarioFiscal.UsuarioAsync(e, "cancela", "fis.factura.cancelar", "fis.comprobante.consultar");
        var sustituto = Guid.CreateVersion7();
        var s = await e.ConClaveAsync(
            HttpMethod.Post, $"/api/v1/fis/comprobantes/{factura}/sustituir", cancela,
            new { comprobanteId = sustituto, usoCfdi = "G03", formaPago = "01", observaciones = "Sustitución en el sandbox", version = await VersionAsync(m, factura) }, Guid.NewGuid().ToString());
        Assert.True(s.Estado is HttpStatusCode.OK or HttpStatusCode.Created, s.Texto);
        await HastaAsync(m, sustituto, "timbrado");
        await HastaAsync(m, factura, "cancelado");

        // ---------- cancelación con motivo 02 ----------
        var (_, otra) = await TimbrarFacturaAsync(m);
        var c = await e.ConClaveAsync(
            HttpMethod.Post, $"/api/v1/fis/comprobantes/{otra}/cancelar", cancela,
            new { cancelacionId = Guid.CreateVersion7(), motivo = "02", observaciones = "Cancelada en el sandbox", version = await VersionAsync(m, otra) }, Guid.NewGuid().ToString());
        Assert.True(c.Estado == HttpStatusCode.OK, c.Texto);
        await HastaAsync(m, otra, "cancelado");

        // ---------- nota de crédito por devolución de una venta facturada ----------
        var cajero = await EscenarioCatalogo.UsuarioAsync(e, "cajero", [.. EscenarioVentas.Todos, "ven.venta.cancelar", "ven.devolucion.registrar"]);
        var gerente = await EscenarioCatalogo.UsuarioAsync(e, "gerente", ["ven.cancelacion.autorizar", "ven.devolucion.autorizar", "ven.devolucion.autorizar_fuera_de_plazo"]);
        var adminFin = await e.UsuarioFinAsync("adminfin");
        await e.SerieAsync(m.T.Admin, "ven.devolucion");
        var serie = await e.PublicarAsync("/api/v1/core/series", m.T.Admin, new { tipoDocumento = "fis.egreso", prefijo = "S1H-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        var devolver = EscenarioVentas.NuevoId();
        await e.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{devolver}'), UUID_TO_BIN('{empresa}'), 'DEVOL', 'Motivo DEVOL', 'devolucionVenta', 1, UTC_TIMESTAMP(3))");
        await e.ParametroAsync(m.T.Admin, "fis.egreso_tipo_relacion", "empresa", "01");
        await e.ParametroAsync(m.T.Admin, "fis.egreso_uso_cfdi", "empresa", "G03");
        await e.ParametroAsync(m.T.Admin, "fis.egreso_forma_pago", "empresa", "factura");
        var correcciones = new MundoDeCorrecciones(e, m.T, cajero, gerente, adminFin, EscenarioVentas.NuevoId(), devolver);
        var (vendida, facturada) = await TimbrarFacturaAsync(m);
        var linea = await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM ven_documento_linea WHERE documento_id = UUID_TO_BIN('{vendida}')");
        var devuelta = await correcciones.DevolverAutorizadaAsync(vendida, [EscenarioCorrecciones.Linea(linea, 1m)], devolucionId: EscenarioVentas.NuevoId());
        Assert.True(devuelta.Estado == HttpStatusCode.Created, devuelta.Texto);
        Assert.Equal(1, (await e.EnOperacionAsync(x => x.GetRequiredService<EmisionDeNotasDeCredito>().EmitirPendientesAsync(false, CancellationToken.None))).Emitidas);
        var egreso = Guid.Parse(await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM fis_comprobante WHERE tipo = 'egreso'"));
        await HastaAsync(m, egreso, "timbrado");
        Assert.Equal("solicitud:1", await e.ConsultarEscalarAsync<string>($"SELECT GROUP_CONCAT(CONCAT(tipo, ':', numero)) FROM fis_comprobante_xml WHERE comprobante_id = UUID_TO_BIN('{egreso}') AND tipo <> 'timbrado'"));
        _ = documento;
        _ = facturada;
    }

    private static Task<int> VersionAsync(MundoDeTimbrado m, Guid comprobante) =>
        m.E.ConsultarEscalarAsync<int>($"SELECT version FROM fis_comprobante WHERE id = UUID_TO_BIN('{comprobante}')");

    private static async Task<(string Documento, Guid Comprobante)> TimbrarFacturaAsync(MundoDeTimbrado m)
    {
        var documento = await m.VentaCobradaAsync();
        var id = Guid.CreateVersion7();
        var r = await m.FacturarAsync(documento, id);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        await HastaAsync(m, id, "timbrado");
        return (documento, id);
    }

    /// <summary>Corre la cola hasta que el comprobante llegue al estado (el sandbox puede contestar 202 «stamping»); sin él, falla con el estado y el último error de la cola.</summary>
    private static async Task HastaAsync(MundoDeTimbrado m, Guid comprobante, string estado)
    {
        for (var vuelta = 0; vuelta < 12; vuelta++)
        {
            _ = await m.ProcesarAsync();
            if (await m.EstadoAsync(comprobante) == estado)
            {
                return;
            }

            await Task.Delay(TimeSpan.FromSeconds(3));
            await m.E.EjecutarAsync("UPDATE fis_cola SET proximo_en = '2000-01-01' WHERE estado IN ('pendiente', 'porConfirmar')");
        }

        var cola = await m.E.ConsultarEscalarAsync<string>(
            $"SELECT COALESCE(GROUP_CONCAT(CONCAT(operacion, ':', estado, ':', COALESCE(ultima_falla, '')) SEPARATOR ' | '), '') FROM fis_cola WHERE comprobante_id = UUID_TO_BIN('{comprobante}')");
        var bitacora = await m.E.ConsultarEscalarAsync<string>(
            $"SELECT COALESCE(GROUP_CONCAT(CONCAT(resultado, ':', COALESCE(codigo, ''), ':', LEFT(COALESCE(mensaje, ''), 200)) ORDER BY creado_en DESC SEPARATOR ' | '), '') FROM fis_bitacora WHERE comprobante_id = UUID_TO_BIN('{comprobante}')");
        Assert.Fail($"El comprobante quedó en {await m.EstadoAsync(comprobante)}, no en {estado}. Cola: {cola}. Bitácora: {bitacora}");
    }
}
