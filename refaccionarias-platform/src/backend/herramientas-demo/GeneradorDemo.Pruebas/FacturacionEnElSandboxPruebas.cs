using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MySqlConnector;
using Xunit;

namespace Plataforma.Herramientas.GeneradorDemo.Pruebas;

/// <summary>
/// IT-591 (DEC-271): con la base de la demo recién generada, una venta se timbra en el sandbox de CFDI Express, con el servidor configurado como lo deja el instalador de la
/// demo (adaptador activo, ambiente <c>test</c>, sin llave en la configuración). <b>Solo corre en una PC con la llave</b>: sin <c>PLATAFORMA_SANDBOX_CFDIEXPRESS_LLAVE</c> (ruta del
/// archivo con la llave <c>sk_test_</c>) y <c>PLATAFORMA_SANDBOX_CFDIEXPRESS_URL</c> no hace nada; la CI no las tiene. La llave entra como la captura el dueño (<c>PUT /fis/emisor/proveedor</c>,
/// se guarda cifrada en la base desechable) y nunca se imprime. Lo que el dueño hará en pantalla se hace aquí por las mismas rutas; los dos pasos que hoy no tienen ruta ni pantalla
/// (proveedor del emisor e id del emisor en el proveedor desde la pantalla) se marcan como «sustituto».
/// </summary>
[Collection("GeneradorDemo")]
public sealed class FacturacionEnElSandboxPruebas
{
    private const string VariableDeLlave = "PLATAFORMA_SANDBOX_CFDIEXPRESS_LLAVE";
    private const string VariableDeUrl = "PLATAFORMA_SANDBOX_CFDIEXPRESS_URL";

    [Fact(Timeout = 900_000)]
    public async Task IT_591_Con_la_base_demo_generada_una_venta_por_receptor_se_timbra_en_el_sandbox()
    {
        if (Environment.GetEnvironmentVariable(VariableDeLlave) is not { Length: > 0 } ruta || !Uri.TryCreate(Environment.GetEnvironmentVariable(VariableDeUrl), UriKind.Absolute, out var url))
        {
            return;
        }

        var llave = (await File.ReadAllTextAsync(ruta)).Trim();
        Assert.StartsWith("sk_test_", llave, StringComparison.Ordinal);

        var mysql = new MySqlDeLasPruebas();
        await mysql.InitializeAsync();
        var baseDemo = await mysql.CrearBaseAsync("sandbox");
        var salida = Directory.CreateTempSubdirectory("demo-sandbox-").FullName;
        var llaveMaestra = Path.Combine(salida, "llave-maestra.bin");
        try
        {
            // 1. La base de la demo, generada como en regenerar-demo.sh (un día de historial que termina ayer, en la zona de la sucursal).
            var zona = TimeZoneInfo.FindSystemTimeZoneById("America/Mexico_City");
            var ayer = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zona).DateTime).AddDays(-1);
            var texto = new StringWriter();
            var codigo = await new Generador(new Opciones(baseDemo, 42, 1, ayer, "propuesta", Path.Combine(salida, "gen"), false, null), mysql.Cadena, texto, texto).EjecutarAsync();
            Assert.True(codigo == CodigosDeSalida.Correcto, texto.ToString());

            // 2. El servidor con la configuración que deja el instalador de la demo (instalador/linux/lib/comun.sh, fiscal_demo) y su propia llave maestra.
            Plataforma.Fiscal.Aplicacion.ProtectorDeSecretos.CrearArchivoDeLlave(llaveMaestra);
            var cadena = mysql.CadenaDe(baseDemo);
            await using var servidor = new ServidorDeLaDemo(cadena, Generador.BuscarMigraciones()!, llaveMaestra, url);
            var http = servidor.CreateClient();
            var secretos = new Secretos();
            secretos.Agregar(llave);
            using var registro = new RegistroDeGeneracion(Path.Combine(salida, "sandbox.log"), secretos);
            var reloj = new RelojDeGeneracion(DateTimeOffset.UtcNow);
            var api = new ClienteDeApi(http, reloj, registro, secretos, 591);
            var c = new ContextoDeGeneracion(new Opciones(baseDemo, 591, 1, ayer, "propuesta", salida, true, null), servidor.Services, api, reloj, registro, secretos) { Cadena = cadena };
            await PreparacionDeSesion.PrepararAsync(c, CancellationToken.None);

            // 3. Lo que hace el dueño en Configuración fiscal: certificado (aquí uno generado para el RFC del emisor de pruebas; el dueño sube el CSD de pruebas del SAT) y proveedor.
            var emisor = DatosDeLaDemo.Actual.Terceros.GetProperty("fiscal").GetProperty("emisor");
            var rfc = emisor.GetProperty("rfc").GetString()!;
            var subido = await SubirCertificadoAsync(http, c.Admin, rfc);
            Assert.True(subido.IsSuccessStatusCode, await subido.Content.ReadAsStringAsync());
            var merchant = await EmisorEnElSandboxAsync(url, llave, rfc, emisor.GetProperty("codigoPostal").GetString()!);
            var proveedor = await api.EnviarAsync(
                HttpMethod.Put, "fis.proveedor", "/fis/emisor/proveedor",
                new { proveedor = "cfdiexpress", ambiente = "pruebas", credencial = new { llaveApi = llave }, emisorEnProveedor = merchant }, c.Admin, Guid.NewGuid().ToString(), exigirExito: false);
            Assert.True(proveedor.Correcta, proveedor.CodigoDeError);
            var prueba = await api.EnviarAsync(HttpMethod.Post, "fis.proveedor.probar", "/fis/emisor/proveedor/probar", new { ambiente = "pruebas" }, c.Admin, exigirExito: false);
            Assert.True(prueba.TextoDe("resultado") == "correcta", prueba.Texto);
            // Sustituto: ninguna ruta escribe fis_emisor.proveedor (Modulos/Fiscal/LEEME.md); hasta que exista, se fija aquí.
            await EjecutarAsync(cadena, "UPDATE fis_emisor SET proveedor = 'cfdiexpress'");

            // 4. Una venta de ayer facturada a cada receptor fiscal de la demo (los datos de Datos/terceros.json): todas deben quedar timbradas.
            var receptores = await ListarAsync(cadena, "SELECT BIN_TO_UUID(tercero_id), rfc FROM fis_receptor ORDER BY rfc", l => (Tercero: Guid.Parse(l.GetString(0)), Rfc: l.GetString(1)));
            Assert.Equal(4, receptores.Count);
            var ventas = await ListarAsync(
                cadena, "SELECT BIN_TO_UUID(id) FROM ven_documento WHERE estado = 'confirmado' AND origen_tipo IS NULL AND importe_pagado = total ORDER BY creado_en LIMIT 12", l => Guid.Parse(l.GetString(0)));
            var siguiente = 0;
            var comprobantes = new List<(Guid Id, string Rfc)>();
            for (var i = 0; i < receptores.Count; i++)
            {
                // La primera venta de las que siguen que se pueda facturar (una devuelta por completo no se factura).
                Respuesta revision;
                Guid venta;
                do
                {
                    Assert.True(siguiente < ventas.Count, receptores[i].Rfc + ": no quedó una venta facturable");
                    venta = ventas[siguiente++];
                    revision = await RevisarAsync(api, c.Admin, venta, receptores[i].Tercero, i);
                }
                while (revision.Cuerpo is { } cuerpo && !cuerpo.GetProperty("puedeFacturar").GetBoolean()
                    && cuerpo.GetProperty("impedimentos").EnumerateArray().Any(x => x.GetProperty("codigo").GetString() == "fis.documento.devuelto_por_completo"));
                Assert.True(revision.Correcta && revision.Cuerpo!.Value.GetProperty("puedeFacturar").GetBoolean(), receptores[i].Rfc + ": " + revision.Texto);
                var r = revision.Cuerpo!.Value;
                var id = Guid.CreateVersion7();
                var solicitud = await api.EnviarAsync(
                    HttpMethod.Post, "fis.facturar." + i, "/fis/comprobantes",
                    new
                    {
                        comprobanteId = id,
                        documentoId = venta,
                        receptorTerceroId = receptores[i].Tercero,
                        usoCfdi = "G03",
                        formaPago = r.GetProperty("formaPago").GetString(),
                        versionDocumento = r.GetProperty("version").GetInt32(),
                        versionReceptor = r.GetProperty("receptor").GetProperty("version").GetInt32(),
                    },
                    c.Admin, Guid.NewGuid().ToString(), exigirExito: false);
                Assert.True(solicitud.Estado == HttpStatusCode.Created, receptores[i].Rfc + ": " + solicitud.Texto);
                comprobantes.Add((id, receptores[i].Rfc));
            }

            // La cola del servidor (cada 5 s) los manda al sandbox; el sandbox puede contestar «stamping» y terminar después.
            foreach (var (id, rfcReceptor) in comprobantes)
            {
                var estado = string.Empty;
                for (var vuelta = 0; vuelta < 40 && estado != "timbrado"; vuelta++)
                {
                    await Task.Delay(TimeSpan.FromSeconds(3));
                    estado = (await ListarAsync(cadena, $"SELECT estado FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')", l => l.GetString(0)))[0];
                    await EjecutarAsync(cadena, "UPDATE fis_cola SET proximo_en = '2000-01-01' WHERE estado IN ('pendiente', 'porConfirmar')");
                }

                var bitacora = await ListarAsync(
                    cadena, $"SELECT CONCAT(resultado, ':', COALESCE(codigo, ''), ':', LEFT(COALESCE(mensaje, ''), 300)) FROM fis_bitacora WHERE comprobante_id = UUID_TO_BIN('{id}') ORDER BY creado_en DESC", l => l.GetString(0));
                Assert.True(estado == "timbrado", $"{rfcReceptor}: quedó en {estado}. Bitácora: {string.Join(" | ", bitacora)}");
                var xml = await api.EnviarAsync(HttpMethod.Get, "fis.xml", $"/fis/comprobantes/{id}/xml", null, c.Admin, exigirExito: false);
                Assert.True(xml.Estado == HttpStatusCode.OK, rfcReceptor + ": sin XML timbrado");
                Assert.Contains("TimbreFiscalDigital", xml.Texto, StringComparison.Ordinal);
                Assert.Contains($"LugarExpedicion=\"{emisor.GetProperty("codigoPostal").GetString()}\"", xml.Texto, StringComparison.Ordinal);
            }

            // Nada de la llave quedó en el registro de la prueba ni en claro en la base.
            Assert.DoesNotContain(llave, await File.ReadAllTextAsync(Path.Combine(salida, "sandbox.log")), StringComparison.Ordinal);
            Assert.Equal(0, await mysql.EscalarAsync(baseDemo, $"SELECT COUNT(*) FROM fis_credencial WHERE emisor_en_proveedor LIKE '%sk_test_%'"));
        }
        finally
        {
            await mysql.DisposeAsync();
            if (Directory.Exists(salida))
            {
                Directory.Delete(salida, true);
            }
        }
    }

    /// <summary>Revisa la factura; con pago mixto (tarjeta y efectivo) la pantalla pide elegir la forma y aquí se toma la primera opción que ofrece el servidor.</summary>
    private static async Task<Respuesta> RevisarAsync(ClienteDeApi api, SesionDeApi admin, Guid venta, Guid receptor, int i)
    {
        var revision = await api.EnviarAsync(
            HttpMethod.Post, "fis.revisar." + i, "/fis/comprobantes/revisar", new { documentoId = venta, receptorTerceroId = receptor, usoCfdi = "G03" }, admin, exigirExito: false);
        if (revision.Cuerpo is { } previa && previa.GetProperty("impedimentos").EnumerateArray().FirstOrDefault(x => x.GetProperty("codigo").GetString() == "fis.forma_pago.requerida") is { ValueKind: JsonValueKind.Object } forma)
        {
            revision = await api.EnviarAsync(
                HttpMethod.Post, "fis.revisar.forma." + i, "/fis/comprobantes/revisar",
                new { documentoId = venta, receptorTerceroId = receptor, usoCfdi = "G03", formaPago = forma.GetProperty("opciones")[0].GetString() }, admin, exigirExito: false);
        }

        return revision;
    }

    /// <summary>El id del emisor de pruebas ya dado de alta en la cuenta del sandbox, por su RFC; también comprueba que su código postal es el de la sucursal de la demo.</summary>
    private static async Task<string> EmisorEnElSandboxAsync(Uri url, string llave, string rfc, string codigoPostal)
    {
        using var cliente = new HttpClient { BaseAddress = url, Timeout = TimeSpan.FromSeconds(30) };
        using var p = new HttpRequestMessage(HttpMethod.Get, "v1/merchants?limit=100");
        p.Headers.Authorization = new AuthenticationHeaderValue("Bearer", llave);
        using var r = await cliente.SendAsync(p);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        using var json = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        var m = json.RootElement.GetProperty("data").EnumerateArray()
            .Single(x => x.GetProperty("livemode").ValueKind == JsonValueKind.False && x.GetProperty("archivedAt").ValueKind == JsonValueKind.Null && x.GetProperty("rfc").GetString() == rfc);
        Assert.Equal(codigoPostal, m.GetProperty("zip").GetString());
        return m.GetProperty("id").GetString()!;
    }

    /// <summary>Un certificado de sello generado en memoria para el RFC (como los de las pruebas de FIS): el proveedor sella, así que solo se exige que exista uno activo.</summary>
    private static async Task<HttpResponseMessage> SubirCertificadoAsync(HttpClient http, SesionDeApi sesion, string rfc)
    {
        const string contrasena = "prueba-it591";
        using var rsa = RSA.Create(2048);
        var nombre = new X500DistinguishedNameBuilder();
        nombre.AddOrganizationName("CERTIFICADO DE PRUEBA");
        nombre.Add("2.5.4.45", rfc + " / XXXX000000XXXXXX00");
        var titular = nombre.Build();
        var ahora = DateTimeOffset.UtcNow;
        using var certificado = new CertificateRequest(titular, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .Create(titular, X509SignatureGenerator.CreateForRSA(rsa, RSASignaturePadding.Pkcs1), ahora.AddDays(-1), ahora.AddYears(1), Encoding.ASCII.GetBytes("30001000000500000591"));
        using var forma = new MultipartFormDataContent();
        forma.Add(new ByteArrayContent(certificado.RawData), "cer", "prueba.cer");
        forma.Add(new ByteArrayContent(rsa.ExportEncryptedPkcs8PrivateKey(contrasena, new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 2000))), "key", "prueba.key");
        forma.Add(new StringContent(contrasena), "contrasena");
        forma.Add(new StringContent("true"), "esDeSello");
        using var peticion = new HttpRequestMessage(HttpMethod.Post, ClienteDeApi.Base + "/fis/emisor/certificados") { Content = forma };
        peticion.Headers.TryAddWithoutValidation("X-Dispositivo", sesion.Pc.Id.ToString());
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + sesion.Acceso);
        peticion.Headers.TryAddWithoutValidation("Idempotency-Key", Guid.NewGuid().ToString());
        return await http.SendAsync(peticion);
    }

    private static async Task EjecutarAsync(string cadena, string sql)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand(sql, conexion);
        _ = await comando.ExecuteNonQueryAsync();
    }

    private static async Task<List<T>> ListarAsync<T>(string cadena, string sql, Func<MySqlDataReader, T> leer)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand(sql, conexion);
        await using var lector = await comando.ExecuteReaderAsync();
        var filas = new List<T>();
        while (await lector.ReadAsync())
        {
            filas.Add(leer(lector));
        }

        return filas;
    }

    /// <summary>
    /// El servidor real en proceso con lo que el instalador de la demo le da (IT-591): el adaptador de CFDI Express activo en <c>test</c>, sin <c>ArchivoDeLlave</c> (la llave sale de la
    /// credencial cifrada), la cola fiscal encendida y el reloj del sistema. Las demás tareas, apagadas.
    /// </summary>
    private sealed class ServidorDeLaDemo(string cadena, string migraciones, string llaveMaestra, Uri url) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            var valores = new Dictionary<string, string?>
            {
                ["Plataforma:BaseDatos:CadenaConexion"] = cadena,
                ["Plataforma:BaseDatos:CadenaConexionMigrar"] = string.Empty,
                ["Plataforma:BaseDatos:CadenaConexionOperar"] = string.Empty,
                ["Plataforma:Migraciones:Ruta"] = migraciones,
                ["Plataforma:Migraciones:EjecutarAlArrancar"] = "true",
                ["Plataforma:Secretos:ArchivoDeLlave"] = llaveMaestra,
                ["Plataforma:Sincronizacion:Enlace:Url"] = string.Empty,
                ["Plataforma:Dispositivo:Desarrollo:Token"] = string.Empty,
                ["Plataforma:Ventas:TareasProgramadas"] = "false",
                ["Plataforma:Inventarios:TareasProgramadas"] = "false",
                ["Plataforma:Crm:TareasProgramadas"] = "false",
                ["Plataforma:Finanzas:TareasProgramadas"] = "false",
                ["Plataforma:Fiscal:TareasProgramadas"] = "true",
                ["Plataforma:Fiscal:CfdiExpress:Activo"] = "true",
                ["Plataforma:Fiscal:CfdiExpress:Ambiente"] = "test",
                ["Plataforma:Fiscal:CfdiExpress:UrlBase"] = url.ToString(),
                ["Plataforma:Fiscal:CfdiExpress:VigenciaClaveHoras"] = "72",
            };
            builder.UseEnvironment(AnfitrionDeGeneracion.Entorno);
            builder.UseContentRoot(AppContext.BaseDirectory);
            foreach (var (clave, valor) in valores)
            {
                builder.UseSetting(clave, valor);
            }

            builder.ConfigureAppConfiguration(c =>
            {
                c.Sources.Clear();
                c.AddInMemoryCollection(valores);
            });
            builder.ConfigureLogging(l => l.ClearProviders());
        }
    }
}
