// Servidor de prueba de la fase 0 de la autorización por equipo físico (DEC-314).
// Solo dice qué certificado de cliente recibió en la conexión TLS. No tiene base de datos ni datos reales.
// Todos los certificados y llaves se crean al ejecutar, en la carpeta de datos (fuera del repositorio).
using System.Collections.Concurrent;
using System.Formats.Asn1;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Fase0;
using Microsoft.AspNetCore.Connections.Features;
using Microsoft.AspNetCore.Server.Kestrel.Https;

var op = Opciones.Leer(args);
if (op is null) { Opciones.Ayuda(); return 2; }

var certs = new Certificados(op);

switch (op.Comando)
{
    case "renovar":
        certs.AsegurarAutoridad();
        certs.EmitirServidor();
        Console.WriteLine("Certificado del servidor renovado. Si el servidor está corriendo, lo toma solo en unos segundos.");
        return 0;
    case "borrar-datos":
        if (Directory.Exists(op.Datos)) Directory.Delete(op.Datos, recursive: true);
        Console.WriteLine($"Carpeta de datos borrada: {op.Datos}");
        return 0;
    case "servir":
        break;
    default:
        Opciones.Ayuda();
        return 2;
}

certs.AsegurarAutoridad();
if (!File.Exists(certs.ArchivoServidor)) certs.EmitirServidor();
var actual = new CertificadoActual(certs.ArchivoServidor);
if (!actual.Recargar()) { Console.Error.WriteLine("No se pudo abrir el certificado del servidor."); return 1; }

var revocadas = new Revocadas(Path.Combine(op.Datos, "revocadas.txt"));
var moviles = new ConcurrentDictionary<string, Descarga>();

var builder = WebApplication.CreateSlimBuilder();
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.WebHost.ConfigureKestrel(k =>
{
    k.AddServerHeader = false;
    void Https(Microsoft.AspNetCore.Server.Kestrel.Core.ListenOptions lo) => lo.UseHttps(new HttpsConnectionAdapterOptions
    {
        // Se elige en cada conexión: así se cambia el certificado sin reiniciar.
        ServerCertificateSelector = (_, _) => actual.Certificado,
        // Pide el certificado y deja pasar a quien no lo tiene.
        ClientCertificateMode = ClientCertificateMode.AllowCertificate,
        // Acepta cualquier certificado en TLS (autofirmados incluidos): quién entra lo decide la huella.
        ClientCertificateValidation = (_, _, _) => true,
        CheckCertificateRevocation = false,
        SslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
    });
    if (op.SoloLocal)
    {
        k.Listen(IPAddress.Loopback, op.Puerto, Https);
        k.Listen(IPAddress.Loopback, op.PuertoHttp);
    }
    else
    {
        k.ListenAnyIP(op.Puerto, Https);
        k.ListenAnyIP(op.PuertoHttp);
    }
});

var app = builder.Build();
var json = new JsonSerializerOptions { WriteIndented = true };

// Registro de cada petición y corte por huella revocada, en cada petición (no solo al conectar).
app.Use(async (ctx, next) =>
{
    var c = ctx.Connection.ClientCertificate;
    var h = c is null ? null : Huella.De(c);
    Console.WriteLine($"{DateTime.Now:HH:mm:ss} {ctx.Connection.RemoteIpAddress} conexion={ctx.Connection.Id} " +
                      $"{ctx.Request.Method} {ctx.Request.Scheme}://{ctx.Request.Host}{ctx.Request.Path} " +
                      $"certificado={(h is null ? "ninguno" : h[..16] + "…")}");
    ctx.Response.Headers.CacheControl = "no-store";
    if (!ctx.Request.IsHttps)
    {
        var p = ctx.Request.Path.Value ?? "/";
        if (!(p == "/" || p.StartsWith("/confianza", StringComparison.Ordinal) || p.StartsWith("/api/", StringComparison.Ordinal)))
        { ctx.Response.StatusCode = 404; return; }
    }
    if (ctx.Request.Path.StartsWithSegments("/api/admin") && !EsLocal(ctx))
    { ctx.Response.StatusCode = 403; await ctx.Response.WriteAsync("Solo desde la misma computadora del servidor (127.0.0.1)."); return; }
    if (ctx.Request.IsHttps && h is not null && revocadas.Contiene(h))
    {
        Console.WriteLine($"          -> 403 huella revocada en la conexion {ctx.Connection.Id}");
        ctx.Response.StatusCode = 403;
        if (ctx.Request.Path.StartsWithSegments("/api"))
            await ctx.Response.WriteAsJsonAsync(new { resultado = "revocado", huella = h, conexion = ctx.Connection.Id }, json);
        else
        {
            ctx.Response.ContentType = "text/html; charset=utf-8";
            await ctx.Response.WriteAsync(Paginas.Revocado(h, ctx.Connection.Id));
        }
        return;
    }
    await next();
});

// ---- HTTPS: lo que ve el equipo ----
app.MapGet("/", (HttpContext ctx) =>
    ctx.Request.IsHttps
        ? Results.Content(Paginas.Inicio(Info(ctx)), "text/html; charset=utf-8")
        : Results.Redirect("/confianza"));

app.MapGet("/api/yo", (HttpContext ctx) => Results.Json(Info(ctx), json));

app.MapPost("/revocar-esta", (HttpContext ctx) =>
{
    var c = ctx.Connection.ClientCertificate;
    if (!ctx.Request.IsHttps || c is null) return Results.Json(new { resultado = "sin certificado: no hay nada que revocar" }, json, statusCode: 400);
    var h = Huella.De(c);
    revocadas.Agregar(h);
    return Results.Json(new { resultado = "revocada", huella = h, conexion = ctx.Connection.Id }, json);
});

app.MapGet("/movil/descarga/{ficha}", (string ficha, HttpContext ctx) =>
{
    if (!ctx.Request.IsHttps) return Results.NotFound();
    if (!moviles.TryRemove(ficha, out var d) || d.Expira < DateTime.UtcNow)
        return Results.Text("Esta descarga ya se usó o venció. Emite otra con emitir-movil.", statusCode: 410);
    Console.WriteLine($"          -> se entregó el archivo del móvil {d.Huella[..16]}… (ya no se puede volver a descargar)");
    return Results.File(d.Bytes, "application/x-pkcs12", "equipo-prueba.p12");
});

// ---- HTTP: solo la confianza (certificado PÚBLICO) y la administración local ----
app.MapGet("/confianza", () => Results.Content(Paginas.Confianza(certs.CertificadoDeConfianza(), op.Modo), "text/html; charset=utf-8"));
app.MapGet("/confianza/certificado.cer", () =>
    Results.File(certs.CertificadoDeConfianza().RawData, "application/x-x509-ca-cert", "fase0-confianza.cer"));

app.MapGet("/api/admin/estado", () => Results.Json(new
{
    modo = op.Modo,
    servidor = DatosCert(actual.Certificado),
    confianza = DatosCert(certs.CertificadoDeConfianza()),
    revocadas = revocadas.Todas(),
    descargasPendientes = moviles.Count,
}, json));

app.MapPost("/api/admin/revocar", (HttpContext ctx) =>
{
    var h = Huella.Normalizar(ctx.Request.Query["huella"]);
    if (h is null) return Results.BadRequest("Falta ?huella= (64 caracteres hexadecimales).");
    revocadas.Agregar(h);
    return Results.Json(new { resultado = "revocada", huella = h }, json);
});

app.MapPost("/api/admin/reactivar", (HttpContext ctx) =>
{
    var q = ctx.Request.Query["huella"].ToString();
    if (string.IsNullOrEmpty(q) || q == "todas") { revocadas.Vaciar(); return Results.Json(new { resultado = "lista de revocadas vacía" }, json); }
    var h = Huella.Normalizar(q);
    if (h is null) return Results.BadRequest("Huella no válida.");
    revocadas.Quitar(h);
    return Results.Json(new { resultado = "reactivada", huella = h }, json);
});

app.MapPost("/api/admin/renovar", (HttpContext ctx) =>
{
    if (int.TryParse(ctx.Request.Query["dias"], out var dias) && dias > 0) op.DiasServidor = dias;
    certs.EmitirServidor();
    var ok = actual.Recargar();
    return Results.Json(new { resultado = ok ? "renovado" : "no se pudo cargar; sigue el anterior", servidor = DatosCert(actual.Certificado) }, json);
});

app.MapPost("/api/admin/movil", (HttpContext ctx) =>
{
    var plataforma = ctx.Request.Query["plataforma"].ToString().ToLowerInvariant();
    if (plataforma is not ("ios" or "android")) return Results.BadRequest("plataforma=ios o plataforma=android");
    var (bytes, huella, contrasena) = Certificados.EmitirMovil(plataforma);
    var ficha = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
    moviles[ficha] = new Descarga(bytes, DateTime.UtcNow.AddMinutes(5), huella);
    var direcciones = Certificados.NombresDelServidor(op).Dns.Concat(Certificados.NombresDelServidor(op).Ips.Select(i => i.ToString()))
        .Where(n => n is not ("localhost" or "127.0.0.1"))
        .Select(n => $"https://{n}:{op.Puerto}/movil/descarga/{ficha}").ToArray();
    // La contraseña se devuelve una sola vez y no se guarda en ningún lado.
    return Results.Json(new { plataforma, contrasena, huella, venceLaDescarga = "5 minutos, un solo uso", direcciones }, json);
});

Console.WriteLine();
Console.WriteLine("=== Servidor de prueba de la fase 0 ===");
Console.WriteLine($"Modo: {op.Modo}   Carpeta de datos: {op.Datos}");
Console.WriteLine($"Certificado del servidor: {Huella.ConDosPuntos(Huella.De(actual.Certificado))}");
Console.WriteLine($"Certificado de CONFIANZA (el que se instala en los equipos), huella SHA-256:");
Console.WriteLine($"  {Huella.ConDosPuntos(Huella.De(certs.CertificadoDeConfianza()))}");
var nombres = Certificados.NombresDelServidor(op);
foreach (var n in nombres.Dns.Concat(nombres.Ips.Select(i => i.ToString())))
    Console.WriteLine($"  Abrir en el equipo: https://{n}:{op.Puerto}/     confianza: http://{n}:{op.PuertoHttp}/confianza");
Console.WriteLine("Para detener: Ctrl+C");
Console.WriteLine();

// Revisa cada 2 segundos si el archivo del certificado del servidor cambió (renovación sin reinicio).
using var vigia = new Timer(_ => actual.RecargarSiCambio(), null, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2));
app.Run();
return 0;

static bool EsLocal(HttpContext ctx) => ctx.Connection.RemoteIpAddress is { } ip && IPAddress.IsLoopback(ip);

object Info(HttpContext ctx)
{
    var c = ctx.Connection.ClientCertificate;
    var tls = ctx.Features.Get<ITlsHandshakeFeature>();
    return new
    {
        certificado = c is not null,
        resultado = c is null ? "sin certificado" : "certificado recibido",
        huella = c is null ? null : Huella.De(c),
        huellaConDosPuntos = c is null ? null : Huella.ConDosPuntos(Huella.De(c)),
        sujeto = c?.Subject,
        emisor = c?.Issuer,
        venceUtc = c?.NotAfter.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss"),
        conexion = ctx.Connection.Id,
        tls = tls?.Protocol.ToString(),
        ipCliente = ctx.Connection.RemoteIpAddress?.ToString(),
        direccionUsada = ctx.Request.Host.ToString(),
        navegador = ctx.Request.Headers.UserAgent.ToString(),
        hora = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
        servidor = DatosCert(actual.Certificado),
    };
}

static object DatosCert(X509Certificate2 c) => new
{
    huella = Huella.De(c),
    sujeto = c.Subject,
    emisor = c.Issuer,
    serie = c.SerialNumber,
    desdeUtc = c.NotBefore.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss"),
    venceUtc = c.NotAfter.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss"),
};

namespace Fase0
{
    record Descarga(byte[] Bytes, DateTime Expira, string Huella);

    sealed class Opciones
    {
        public string Comando = "servir";
        public string Modo = "autoridad";
        public int Puerto = 8443;
        public int PuertoHttp = 8080;
        public bool SoloLocal;
        public int DiasServidor = 730;
        public string Datos = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "fase0-equipo");
        public List<string> Nombres = [];

        public static Opciones? Leer(string[] a)
        {
            var o = new Opciones();
            var i = 0;
            if (a.Length > 0 && !a[0].StartsWith("--", StringComparison.Ordinal)) o.Comando = a[i++];
            for (; i < a.Length; i++)
            {
                string Sig() => i + 1 < a.Length ? a[++i] : throw new ArgumentException($"Falta el valor de {a[i]}");
                switch (a[i])
                {
                    case "--modo": o.Modo = Sig(); break;
                    case "--puerto": o.Puerto = int.Parse(Sig()); break;
                    case "--puerto-http": o.PuertoHttp = int.Parse(Sig()); break;
                    case "--solo-local": o.SoloLocal = true; break;
                    case "--dias": o.DiasServidor = int.Parse(Sig()); break;
                    case "--datos": o.Datos = Path.GetFullPath(Sig()); break;
                    case "--nombres": o.Nombres.AddRange(Sig().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)); break;
                    case "--ayuda" or "-h" or "--help": return null;
                    default: Console.Error.WriteLine($"Opción desconocida: {a[i]}"); return null;
                }
            }
            if (o.Modo is not ("autoridad" or "autofirmado")) { Console.Error.WriteLine("--modo debe ser autoridad o autofirmado"); return null; }
            return o;
        }

        public static void Ayuda() => Console.WriteLine("""
            Uso: dotnet run -- [servir|renovar|borrar-datos] [opciones]
              servir        arranca el servidor de prueba (por omisión)
              renovar       emite un certificado nuevo del servidor; el servidor en marcha lo toma sin reiniciar
              borrar-datos  borra la carpeta de datos (llaves y certificados de prueba)
            Opciones:
              --modo autoridad|autofirmado   B: autoridad local sin vencimiento con límite de nombres (por omisión)
                                             A: certificado del servidor autofirmado que vence en 9999
              --puerto 8443 --puerto-http 8080
              --nombres nombre1,nombre2      nombres extra del servidor (además del nombre del equipo e IPs)
              --dias 730                     vigencia del certificado del servidor en modo autoridad
              --solo-local                   escucha solo en 127.0.0.1
              --datos carpeta                dónde se guardan las llaves de prueba
            """);
    }

    static class Huella
    {
        public static string De(X509Certificate2 c) => Convert.ToHexString(SHA256.HashData(c.RawData));
        public static string ConDosPuntos(string h) => string.Join(':', Enumerable.Range(0, h.Length / 2).Select(i => h.Substring(i * 2, 2)));
        public static string? Normalizar(string? s)
        {
            var h = (s ?? "").Replace(":", "").Replace(" ", "").ToUpperInvariant();
            return h.Length == 64 && h.All(Uri.IsHexDigit) ? h : null;
        }
    }

    sealed class Revocadas(string archivo)
    {
        readonly ConcurrentDictionary<string, byte> _lista = new(
            (File.Exists(archivo) ? File.ReadAllLines(archivo) : []).Select(Huella.Normalizar).OfType<string>().Select(h => KeyValuePair.Create(h, (byte)0)));
        public bool Contiene(string h) => _lista.ContainsKey(h);
        public string[] Todas() => [.. _lista.Keys];
        public void Agregar(string h) { _lista[h] = 0; Guardar(); Console.WriteLine($"          -> huella revocada: {h}"); }
        public void Quitar(string h) { _lista.TryRemove(h, out _); Guardar(); }
        public void Vaciar() { _lista.Clear(); Guardar(); }
        void Guardar() { lock (this) File.WriteAllLines(archivo, _lista.Keys); }
    }

    /// <summary>El certificado del servidor en uso. Se recarga al cambiar el archivo; si el nuevo no abre, sigue el anterior.</summary>
    sealed class CertificadoActual(string archivo)
    {
        volatile X509Certificate2? _cert;
        DateTime _marca;
        public X509Certificate2 Certificado => _cert!;

        public bool Recargar()
        {
            try
            {
                var marca = File.GetLastWriteTimeUtc(archivo);
                var flags = OperatingSystem.IsLinux() ? X509KeyStorageFlags.EphemeralKeySet : X509KeyStorageFlags.UserKeySet;
                var nuevo = X509CertificateLoader.LoadPkcs12FromFile(archivo, null, flags);
                if (!nuevo.HasPrivateKey) throw new CryptographicException("el archivo no trae la llave");
                _cert = nuevo;
                _marca = marca;
                Console.WriteLine($"{DateTime.Now:HH:mm:ss} certificado del servidor en uso: serie {nuevo.SerialNumber}, vence {nuevo.NotAfter:yyyy-MM-dd}");
                return true;
            }
            catch (Exception e)
            {
                _marca = File.Exists(archivo) ? File.GetLastWriteTimeUtc(archivo) : _marca;
                Console.WriteLine($"{DateTime.Now:HH:mm:ss} AVISO: no se pudo abrir el certificado nuevo ({e.Message}); sigue el anterior.");
                return false;
            }
        }

        public void RecargarSiCambio()
        {
            if (File.Exists(archivo) && File.GetLastWriteTimeUtc(archivo) != _marca) Recargar();
        }
    }

    sealed class Certificados(Opciones op)
    {
        static readonly DateTimeOffset NoVence = new(9999, 12, 31, 23, 59, 59, TimeSpan.Zero);
        // Rangos privados que la autoridad local puede firmar (límite de nombres).
        static readonly (byte[] Red, byte[] Mascara)[] RangosPermitidos =
        [
            ([10, 0, 0, 0], [255, 0, 0, 0]),
            ([172, 16, 0, 0], [255, 240, 0, 0]),
            ([192, 168, 0, 0], [255, 255, 0, 0]),
            ([127, 0, 0, 0], [255, 0, 0, 0]),
        ];

        string Carpeta => Path.Combine(op.Datos, op.Modo == "autoridad" ? "modo-b-autoridad" : "modo-a-autofirmado");
        public string ArchivoServidor => Path.Combine(Carpeta, "servidor.pfx");
        string ArchivoAutoridad => Path.Combine(Carpeta, "autoridad.pfx");

        public X509Certificate2 CertificadoDeConfianza()
        {
            // Solo la parte pública (.cer), nunca la llave.
            var archivo = op.Modo == "autoridad" ? ArchivoAutoridad : ArchivoServidor;
            return X509CertificateLoader.LoadCertificateFromFile(Path.ChangeExtension(archivo, ".cer"));
        }

        // Para firmar basta una llave efímera (macOS no las admite).
        static X509KeyStorageFlags Banderas() => OperatingSystem.IsMacOS() ? X509KeyStorageFlags.Exportable : X509KeyStorageFlags.EphemeralKeySet;

        public static (List<string> Dns, List<IPAddress> Ips) NombresDelServidor(Opciones op)
        {
            var host = Dns.GetHostName().Split('.')[0].ToLowerInvariant();
            var dns = new List<string> { "localhost", host, host + ".local" };
            dns.AddRange(op.Nombres.Select(n => n.ToLowerInvariant()));
            var ips = new List<IPAddress> { IPAddress.Loopback };
            if (!op.SoloLocal)
                ips.AddRange(NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up)
                    .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                    .Select(u => u.Address)
                    .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a) && EnRangoPermitido(a)));
            return ([.. dns.Distinct()], [.. ips.Distinct()]);
        }

        static bool EnRangoPermitido(IPAddress a)
        {
            var b = a.GetAddressBytes();
            return RangosPermitidos.Any(r => Enumerable.Range(0, 4).All(i => (b[i] & r.Mascara[i]) == r.Red[i]));
        }

        public void AsegurarAutoridad()
        {
            Directory.CreateDirectory(Carpeta);
            if (op.Modo != "autoridad" || File.Exists(ArchivoAutoridad)) return;
            var (dns, _) = NombresDelServidor(op);
            using var llave = RSA.Create(2048);
            var req = new CertificateRequest("CN=Fase0 autoridad local de prueba, O=Plataforma-Fase0", llave, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            req.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
            req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
            req.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(req.PublicKey, false));
            req.CertificateExtensions.Add(LimiteDeNombres(dns));
            using var ca = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), NoVence);
            Escribir(ArchivoAutoridad, ca.Export(X509ContentType.Pkcs12));
            Escribir(Path.ChangeExtension(ArchivoAutoridad, ".cer"), ca.RawData);
            Console.WriteLine($"Autoridad local creada (vence {NoVence:yyyy-MM-dd}); nombres permitidos: {string.Join(", ", dns)} y redes privadas.");
        }

        /// <summary>NameConstraints (RFC 5280 §4.2.1.10), crítica: solo nombres del servidor y redes privadas IPv4.</summary>
        static X509Extension LimiteDeNombres(IEnumerable<string> dns)
        {
            var w = new AsnWriter(AsnEncodingRules.DER);
            w.PushSequence();
            var permitidos = new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true);
            w.PushSequence(permitidos);
            foreach (var n in dns)
            {
                w.PushSequence();
                w.WriteCharacterString(UniversalTagNumber.IA5String, n, new Asn1Tag(TagClass.ContextSpecific, 2));
                w.PopSequence();
            }
            foreach (var (red, mascara) in RangosPermitidos)
            {
                w.PushSequence();
                w.WriteOctetString([.. red, .. mascara], new Asn1Tag(TagClass.ContextSpecific, 7));
                w.PopSequence();
            }
            w.PopSequence(permitidos);
            w.PopSequence();
            return new X509Extension("2.5.29.30", w.Encode(), critical: true);
        }

        public void EmitirServidor()
        {
            Directory.CreateDirectory(Carpeta);
            var (dns, ips) = NombresDelServidor(op);
            using var llave = RSA.Create(2048);
            var host = dns[1];
            var req = new CertificateRequest($"CN={host}, O=Plataforma-Fase0", llave, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var san = new SubjectAlternativeNameBuilder();
            dns.ForEach(san.AddDnsName);
            ips.ForEach(san.AddIpAddress);
            req.CertificateExtensions.Add(san.Build());
            req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
            req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
            req.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(req.PublicKey, false));
            var desde = DateTimeOffset.UtcNow.AddMinutes(-10);
            X509Certificate2 cert;
            if (op.Modo == "autoridad")
            {
                using var ca = X509CertificateLoader.LoadPkcs12FromFile(ArchivoAutoridad, null, Banderas());
                req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
                req.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(ca, true, false));
                var serie = RandomNumberGenerator.GetBytes(16);
                serie[0] &= 0x7F;
                using var publico = req.Create(ca, desde, desde.AddDays(op.DiasServidor), serie);
                cert = publico.CopyWithPrivateKey(llave);
            }
            else
            {
                cert = req.CreateSelfSigned(desde, NoVence);
            }
            var vence = cert.NotAfter;
            using (cert)
            {
                Escribir(Path.ChangeExtension(ArchivoServidor, ".cer"), cert.RawData);
                Escribir(ArchivoServidor, cert.Export(X509ContentType.Pkcs12)); // al final: el servidor vigila este archivo
            }
            Console.WriteLine($"Certificado del servidor emitido ({op.Modo}), vence {vence:yyyy-MM-dd}; nombres: {string.Join(", ", dns.Concat(ips.Select(i => i.ToString())))}");
        }

        /// <summary>Certificado de prueba de un teléfono: RSA 2048, .p12 con 3DES. Vive solo en memoria.</summary>
        public static (byte[] Bytes, string Huella, string Contrasena) EmitirMovil(string plataforma)
        {
            using var llave = RSA.Create(2048);
            var corto = Convert.ToHexString(RandomNumberGenerator.GetBytes(3));
            var req = new CertificateRequest($"CN=Movil-{plataforma}-{corto}, O=Plataforma-Equipos", llave, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
            req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
            req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.2")], false));
            using var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-10), NoVence);
            var contrasena = RandomNumberGenerator.GetString("ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789", 16);
            var bytes = cert.ExportPkcs12(Pkcs12ExportPbeParameters.Pkcs12TripleDesSha1, contrasena);
            return (bytes, Huella.De(cert), contrasena);
        }

        static void Escribir(string archivo, byte[] bytes)
        {
            var tmp = archivo + ".tmp";
            File.WriteAllBytes(tmp, bytes);
            File.Move(tmp, archivo, overwrite: true);
        }
    }

    static class Paginas
    {
        static string E(string? s) => WebUtility.HtmlEncode(s ?? "");

        const string Estilo = """
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <style>
            body{font-family:system-ui,sans-serif;margin:1.2rem;max-width:52rem;line-height:1.4}
            .caja{padding:1rem;border-radius:.6rem;margin:.8rem 0;font-size:1.3rem;font-weight:600}
            .si{background:#d8f5dd;color:#0b5a1c}.no{background:#eee;color:#333}.mal{background:#fbd9d9;color:#7a0b0b}
            code{word-break:break-all;font-size:.95rem}td{padding:.2rem .6rem;vertical-align:top}
            button{font-size:1rem;padding:.6rem 1rem;margin:.3rem .3rem .3rem 0}pre{white-space:pre-wrap;background:#f6f6f6;padding:.6rem}
            </style>
            """;

        public static string Inicio(object info)
        {
            var d = JsonSerializer.SerializeToElement(info);
            string V(string k) => d.TryGetProperty(k, out var v) && v.ValueKind != JsonValueKind.Null ? v.ToString() : "";
            var hay = d.GetProperty("certificado").GetBoolean();
            var srv = d.GetProperty("servidor");
            var sb = new StringBuilder();
            sb.Append($"<!doctype html><html lang=es><head><meta charset=utf-8><title>Fase 0</title>{Estilo}</head><body>");
            sb.Append("<h1>Prueba de la fase 0</h1>");
            sb.Append(hay
                ? "<div class='caja si'>CERTIFICADO RECIBIDO</div>"
                : "<div class='caja no'>SIN CERTIFICADO (el navegador no mandó ninguno)</div>");
            sb.Append("<table>");
            if (hay)
            {
                sb.Append($"<tr><td>Huella SHA-256</td><td><code>{E(V("huellaConDosPuntos"))}</code></td></tr>");
                sb.Append($"<tr><td>Primeros 8</td><td><b style='font-size:1.4rem'>{E(V("huella")[..8])}</b> (anótalos)</td></tr>");
                sb.Append($"<tr><td>Sujeto</td><td>{E(V("sujeto"))}</td></tr>");
                sb.Append($"<tr><td>Vence</td><td>{E(V("venceUtc"))}</td></tr>");
            }
            sb.Append($"<tr><td>Dirección usada</td><td>{E(V("direccionUsada"))}</td></tr>");
            sb.Append($"<tr><td>TLS</td><td>{E(V("tls"))}</td></tr>");
            sb.Append($"<tr><td>Conexión</td><td>{E(V("conexion"))}</td></tr>");
            sb.Append($"<tr><td>Hora</td><td>{E(V("hora"))}</td></tr>");
            sb.Append($"<tr><td>Certificado del servidor</td><td>serie {E(srv.GetProperty("serie").GetString())}, vence {E(srv.GetProperty("venceUtc").GetString())}</td></tr>");
            sb.Append("</table>");
            sb.Append("<button onclick='repetir()'>Repetir en la misma conexión</button>");
            if (hay) sb.Append("<button onclick='revocar()'>Revocar mi certificado y probar la siguiente petición</button>");
            sb.Append("<pre id=salida></pre>");
            sb.Append("""
                <script>
                const out = document.getElementById('salida');
                async function yo(){ const r = await fetch('/api/yo',{cache:'no-store'}); return [r.status, await r.json()]; }
                async function repetir(){ const [s,j] = await yo(); out.textContent = 'Estado ' + s + '  conexión ' + j.conexion + '\n' + (j.resultado||'') + ' ' + (j.huella||''); }
                async function revocar(){
                  const r1 = await fetch('/revocar-esta',{method:'POST'}); const j1 = await r1.json();
                  const [s2,j2] = await yo();
                  out.textContent = 'Revocar: estado ' + r1.status + ', conexión ' + j1.conexion +
                    '\nPetición siguiente: estado ' + s2 + ' (' + (j2.resultado||'') + '), conexión ' + j2.conexion +
                    '\n' + (s2 === 403 ? 'PASA: se cortó.' : 'FALLA: no se cortó.') +
                    (j1.conexion === j2.conexion ? '  Misma conexión.' : '  OJO: el navegador usó otra conexión.');
                }
                </script></body></html>
                """);
            return sb.ToString();
        }

        public static string Revocado(string huella, string conexion) =>
            $"<!doctype html><html lang=es><head><meta charset=utf-8><title>Revocado</title>{Estilo}</head><body>" +
            $"<div class='caja mal'>403: ESTE CERTIFICADO ESTÁ REVOCADO</div><p>Huella <code>{E(Huella.ConDosPuntos(huella))}</code></p>" +
            $"<p>Conexión {E(conexion)}. Para volver a probar, en la computadora del servidor ejecuta <code>reactivar</code> (ver GUIA.md).</p></body></html>";

        public static string Confianza(X509Certificate2 c, string modo) =>
            $"<!doctype html><html lang=es><head><meta charset=utf-8><title>Confianza</title>{Estilo}</head><body>" +
            "<h1>Certificado de confianza de la prueba</h1>" +
            $"<p>Modo: <b>{E(modo)}</b>. Es solo el certificado <b>público</b>; no lleva llave.</p>" +
            $"<p>Huella SHA-256 (debe ser igual a la que muestra la ventana del servidor):</p><p><code>{E(Huella.ConDosPuntos(Huella.De(c)))}</code></p>" +
            $"<p>Primeros 8: <b style='font-size:1.4rem'>{E(Huella.De(c)[..8])}</b></p>" +
            "<p><a href='/confianza/certificado.cer' style='font-size:1.3rem'>Descargar el certificado de confianza</a></p>" +
            $"<p>Vence: {c.NotAfter.ToUniversalTime():yyyy-MM-dd}</p></body></html>";
    }
}
