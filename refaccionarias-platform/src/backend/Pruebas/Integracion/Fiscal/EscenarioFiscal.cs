using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Fiscal.Aplicacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>Un certificado y su llave inventados, generados al correr la prueba: ninguno vive en el repositorio.</summary>
internal sealed record ParDePrueba(byte[] Cer, byte[] Key, byte[] LlaveEnClaro, byte[] ExponentePrivado, string Numero);

/// <summary>Una fila de un catálogo inventado de la prueba.</summary>
internal sealed record FilaDePrueba(string Clave, string Descripcion, string Desde = "", string Hasta = "", params string[] Atributos);

/// <summary>
/// Escenario de la configuración de FIS (SPEC-FIS-001 §6.1 puntos 6, 14 y 15). Todo es inventado: las claves de los catálogos no son claves del SAT, el RFC no es de nadie y el certificado se
/// genera aquí. Reloj controlado (2026-11-30 12:00 UTC). La llave maestra vive en una carpeta temporal que se borra al terminar.
/// </summary>
internal sealed class EscenarioFiscal : IDisposable
{
    public const string Rfc = "AAA010101AAA";
    public const string ContrasenaDeLlave = "frase-inventada-de-llave-7391";
    public const string Emisor = "fis.emisor.administrar";
    public const string Claves = "fis.clave.administrar";
    public const string Facturar = "fis.factura.emitir";
    public const string Consultar = "fis.comprobante.consultar";

    private readonly string _carpeta;

    private EscenarioFiscal(EscenarioDeSesion e, string carpeta, string? llaveMaestra, string admin)
    {
        E = e;
        _carpeta = carpeta;
        LlaveMaestra = llaveMaestra;
        Admin = admin;
    }

    public EscenarioDeSesion E { get; }

    public string? LlaveMaestra { get; }

    public string Admin { get; }

    public static async Task<EscenarioFiscal> CrearAsync(MySqlDesechable mysql, string migraciones, bool conLlaveMaestra = true, bool conCatalogos = true,
        Action<Microsoft.Extensions.DependencyInjection.IServiceCollection>? servicios = null, IReadOnlyDictionary<string, string?>? ajustes = null)
    {
        var carpeta = Directory.CreateTempSubdirectory("fis-integracion").FullName;
        var ruta = Path.Combine(carpeta, "datos-protegidos.clave");
        if (conLlaveMaestra)
        {
            ProtectorDeSecretos.CrearArchivoDeLlave(ruta);
        }

        var configuracion = new Dictionary<string, string?>
        {
            ["Plataforma:Sesion:VidaAccesoMinutos"] = "100000",
            ["Plataforma:Sesion:VidaRenovacionMinutos"] = "200000",
            [ProtectorDeSecretos.ClaveDeConfiguracion] = ruta,
        };
        foreach (var (clave, valor) in ajustes ?? new Dictionary<string, string?>())
        {
            configuracion[clave] = valor;
        }

        var e = await EscenarioDeSesion.CrearAsync(mysql, migraciones, configuracion, servicios: servicios);
        var admin = await UsuarioAsync(e, "fiscal", Emisor, Claves, Facturar, Consultar);
        var f = new EscenarioFiscal(e, carpeta, conLlaveMaestra ? ruta : null, admin);
        if (conCatalogos)
        {
            var r = await f.CargarAsync(Zip("original-uno"));
            Assert.True(r.EsCorrecto, r.Error?.Mensaje);
        }

        return f;
    }

    public static async Task<string> UsuarioAsync(EscenarioDeSesion e, string nombre, params string[] permisos)
    {
        _ = await e.CrearUsuarioConRolAsync(nombre, permisos);
        return await e.TokenDeAsync(nombre);
    }

    public Task<Resultado<ResultadoDeCarga>> CargarAsync(byte[] zip, Action<int>? alTerminarLote = null) =>
        E.EnOperacionAsync(s => s.GetRequiredService<CargadorDeCatalogos>().CargarAsync(new MemoryStream(zip), alTerminarLote, CancellationToken.None));

    // ---------- catálogos inventados ----------

    public static Dictionary<string, (string[] Atributos, List<FilaDePrueba> Filas)> CatalogosInventados()
    {
        var catalogos = CatalogosDelSat.Todos.ToDictionary(c => c, _ => (Atributos: Array.Empty<string>(), Filas: new List<FilaDePrueba> { new("X-1", "Valor inventado") }), StringComparer.Ordinal);
        catalogos["c_RegimenFiscal"] = (["fisica", "moral"], [new("R-PM", "Régimen inventado moral", "", "", "0", "1"), new("R-PF", "Régimen inventado físico", "", "", "1", "0")]);
        catalogos["c_UsoCFDI"] = (["fisica", "moral", "regimenes"], [new("U-01", "Uso inventado", "", "", "1", "1", "R-PM,R-PF"), new("U-02", "Uso solo físico", "", "", "1", "0", "R-PF")]);
        catalogos["c_CodigoPostal"] = ([], [new("00001", "Código inventado")]);
        catalogos["c_ClaveProdServ"] = ([], [new("PS-VIG", "Producto vigente", "2022-01-01"), new("PS-CAT", "Producto de categoría"), new("PS-VENC", "Producto vencido", "2022-01-01", "2026-11-29"),
            new("PS-HOY", "Vence hoy", "", "2026-11-30"), new("PS-FUT", "Todavía no vige", "2026-12-01")]);
        catalogos["c_ClaveUnidad"] = ([], [new("UN-1", "Unidad inventada")]);
        catalogos["c_ObjetoImp"] = ([], [new("O-1", "Objeto inventado")]);
        catalogos["c_Impuesto"] = ([], [new("I-1", "Impuesto inventado")]);
        catalogos["c_TipoFactor"] = ([], [new("Tasa", "Tasa"), new("Exento", "Exento")]);
        catalogos["c_FormaPago"] = ([], [new("FP-1", "Forma inventada")]);
        return catalogos;
    }

    /// <summary>El ZIP del formato de <c>CargadorDeCatalogos</c>, escrito aquí con literales propios (L4). <paramref name="original"/> decide el SHA-256 del archivo original.</summary>
    public static byte[] Zip(string original, Action<Dictionary<string, (string[] Atributos, List<FilaDePrueba> Filas)>>? cambiar = null, bool dañarSha = false)
    {
        var catalogos = CatalogosInventados();
        cambiar?.Invoke(catalogos);
        using var memoria = new MemoryStream();
        using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
        {
            var manifiesto = new List<object>();
            foreach (var (nombre, (atributos, filas)) in catalogos)
            {
                var csv = new StringBuilder(string.Join(',', new[] { "clave", "descripcion", "vigente_desde", "vigente_hasta" }.Concat(atributos))).Append('\n');
                foreach (var f in filas)
                {
                    _ = csv.AppendJoin(',', new[] { f.Clave, f.Descripcion, f.Desde, f.Hasta }.Concat(f.Atributos).Select(c => "\"" + c.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"")).Append('\n');
                }

                var bytes = Encoding.UTF8.GetBytes(csv.ToString());
                using (var salida = zip.CreateEntry(nombre + ".csv").Open())
                {
                    salida.Write(bytes);
                }

                manifiesto.Add(new { catalogo = nombre, archivo = nombre + ".csv", filas = filas.Count, sha256 = dañarSha ? new string('0', 64) : Convert.ToHexString(SHA256.HashData(bytes)) });
            }

            using var m = zip.CreateEntry("manifiesto.json").Open();
            m.Write(JsonSerializer.SerializeToUtf8Bytes(new { archivoOriginal = "catalogo-inventado.xls", sha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(original))), publicadoEn = "2026-11-20", catalogos = manifiesto }));
        }

        return memoria.ToArray();
    }

    // ---------- certificado ----------

    public static ParDePrueba Par(string rfc = Rfc, string numero = "30001000000500000001")
    {
        using var rsa = RSA.Create(2048);
        var nombre = new X500DistinguishedNameBuilder();
        nombre.AddOrganizationName("EMPRESA INVENTADA");
        nombre.Add("2.5.4.45", rfc + " / XXXX000000XXXXXX00");
        var titular = nombre.Build();
        var peticion = new CertificateRequest(titular, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var ahora = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
        using var certificado = peticion.Create(titular, X509SignatureGenerator.CreateForRSA(rsa, RSASignaturePadding.Pkcs1), ahora.AddYears(-1), ahora.AddYears(3), Encoding.ASCII.GetBytes(numero));
        return new ParDePrueba(
            certificado.RawData, rsa.ExportEncryptedPkcs8PrivateKey(ContrasenaDeLlave, new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 2000)),
            rsa.ExportPkcs8PrivateKey(), rsa.ExportParameters(true).D!, numero);
    }

    /// <summary>El envío de los archivos como lo hace la pantalla: un solo <c>multipart</c>. La frontera es fija para que repetir el envío sea byte por byte el mismo.</summary>
    public async Task<RespuestaHttp> SubirAsync(ParDePrueba par, string? token = null, string contrasena = ContrasenaDeLlave, string? clave = null, bool esDeSello = true)
    {
        using var contenido = new MultipartFormDataContent("frontera-de-prueba-it064");
        var cer = new ByteArrayContent(par.Cer);
        cer.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        var key = new ByteArrayContent(par.Key);
        key.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        contenido.Add(cer, "cer", "inventado.cer");
        contenido.Add(key, "key", "inventado.key");
        contenido.Add(new StringContent(contrasena), "contrasena");
        contenido.Add(new StringContent(esDeSello ? "true" : "false"), "esDeSello");
        using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/v1/fis/emisor/certificados") { Content = contenido };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + (token ?? Admin));
        if (clave is not null)
        {
            peticion.Headers.TryAddWithoutValidation("Idempotency-Key", clave);
        }

        var respuesta = await E.Cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        JsonElement? json = texto.StartsWith('{') ? JsonElement.Parse(texto) : null;
        return new RespuestaHttp(respuesta.StatusCode, texto, json, respuesta);
    }

    public async Task<RespuestaHttp> GuardarEmisorAsync(string rfc = Rfc, int? version = null) =>
        await E.ReemplazarAsync("/api/v1/fis/emisor", Admin, new { rfc, nombre = "Empresa Inventada", regimenFiscal = "R-PM", ambiente = "pruebas", version });

    public async Task EmisorOkAsync()
    {
        var r = await GuardarEmisorAsync();
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
    }

    public static string Hex(byte[] bytes) => Convert.ToHexString(bytes);

    public static string Id(Guid id) => id.ToString("D", CultureInfo.InvariantCulture);

    public void Dispose()
    {
        E.Dispose();
        Directory.Delete(_carpeta, recursive: true);
    }
}
