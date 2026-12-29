// IT-1271: servidor TLS y cliente de prueba. No es producto.
//   servir  <carpeta>                          un puerto por caso del plan, en IPv4 e IPv6 locales
//   cliente <carpeta> <fase> <salida> [local]  fases: sin, enlace, almacen, cruzado. «local»: conecta los nombres a 127.0.0.1 sin DNS ni hosts
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;

var carpeta = args[1];
var plan = File.ReadAllLines(Path.Combine(carpeta, "plan.tsv")).Select(l => l.Split('\t'))
    .Select(c => new Caso(c[0], c[1], c[2], new Uri(c[3]), c[4], c[5])).ToArray();
return args[0] == "servir" ? await ServirAsync() : await ProbarAsync(args[2], args[3], args.Length > 4 && args[4] == "local");

async Task<int> ServirAsync()
{
    var tareas = new List<Task>();
    foreach (var caso in plan)
    {
        using var pem = X509Certificate2.CreateFromPemFile(Path.Combine(carpeta, caso.Id + ".crt"), Path.Combine(carpeta, caso.Id + ".key"));
        var certificado = X509CertificateLoader.LoadPkcs12(pem.Export(X509ContentType.Pfx), null);   // Schannel no admite la llave efímera del PEM
        foreach (var ip in caso.Destino.Host == "[::1]" ? new[] { IPAddress.IPv6Loopback } : [IPAddress.Loopback, IPAddress.Parse("127.0.0.2"), IPAddress.Parse("127.0.0.3")])
        {
            var escucha = new TcpListener(ip, caso.Destino.Port);
            escucha.Start();
            tareas.Add(AtenderAsync(escucha, certificado));
        }
    }

    Console.WriteLine("LISTO");
    await Task.WhenAll(tareas);
    return 0;
}

static async Task AtenderAsync(TcpListener escucha, X509Certificate2 certificado)
{
    while (true)
    {
        var conexion = await escucha.AcceptTcpClientAsync();
        _ = Task.Run(async () =>
        {
            try
            {
                using (conexion)
                await using (var tls = new SslStream(conexion.GetStream()))
                {
                    await tls.AuthenticateAsServerAsync(certificado);
                    await tls.ReadAtLeastAsync(new byte[4096], 1);
                    await tls.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 6\r\nConnection: close\r\n\r\nit1271"u8.ToArray());
                    await tls.ShutdownAsync();
                }
            }
            catch (Exception ex) when (ex is IOException or AuthenticationException or SocketException)
            {
                // El cliente rechazó el certificado y cerró: es lo que se mide, y se mide en el cliente.
            }
        });
    }
}

async Task<int> ProbarAsync(string fase, string salida, bool local)
{
    using var yo = WindowsIdentity.GetCurrent();
    var lineas = new List<string> { $"#\t{fase}\t{yo.Name}\t{yo.User}\t{RuntimeInformation.FrameworkDescription}\t{RuntimeInformation.OSDescription}" };
    foreach (var caso in plan.Where(c => fase != "cruzado" || c.Autoridad == "libre"))
    {
        var raiz = fase switch { "enlace" => caso.Autoridad, "cruzado" => "sinip", _ => null };
        // El veredicto sale del manejador tal como iría en producción. La segunda conexión solo lee el motivo: su función devuelve
        // lo mismo que la validación normal, así que debe coincidir.
        var observado = await LlamarAsync(caso.Destino, Manejador(raiz, local));
        var motivo = "";
        var conMotivo = Manejador(raiz, local);
        conMotivo.SslOptions.RemoteCertificateValidationCallback = (_, _, cadena, errores) =>
        {
            motivo = errores + " [" + string.Join(", ", (cadena?.ChainStatus ?? []).Select(s => s.Status.ToString()).Distinct()) + "]";
            return errores == SslPolicyErrors.None;
        };
        var segunda = await LlamarAsync(caso.Destino, conMotivo);
        if (segunda != observado)
        {
            observado = $"error: difieren las dos conexiones ({observado} / {segunda})";
        }

        lineas.Add(string.Join('\t', fase, caso.Id, caso.Grupo, caso.Autoridad, caso.Esperado, observado, motivo, caso.Descripcion));
    }

    // Se escribe aparte y se mueve: quien espera nunca lee un archivo a medias.
    await File.WriteAllLinesAsync(salida + ".tmp", lineas);
    File.Move(salida + ".tmp", salida, overwrite: true);
    return 0;
}

SocketsHttpHandler Manejador(string? raiz, bool local)
{
    var manejador = new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.GZip };   // como Enlace.cs
    if (raiz is not null)
    {
        var politica = new X509ChainPolicy
        {
            TrustMode = X509ChainTrustMode.CustomRootTrust,
            RevocationMode = X509RevocationMode.NoCheck,   // lo que ya usa SocketsHttpHandler sin política propia; X509ChainPolicy nace en Online
        };
        politica.CustomTrustStore.Add(X509CertificateLoader.LoadCertificateFromFile(Path.Combine(carpeta, $"ca-{raiz}.crt")));
        manejador.SslOptions.CertificateChainPolicy = politica;
    }

    if (local)
    {
        manejador.UseProxy = false;
        manejador.ConnectCallback = async (contexto, cancelacion) =>
        {
            var destino = IPAddress.TryParse(contexto.DnsEndPoint.Host, out var ip) ? ip : IPAddress.Loopback;
            var enchufe = new Socket(SocketType.Stream, ProtocolType.Tcp);
            await enchufe.ConnectAsync(destino, contexto.DnsEndPoint.Port, cancelacion);
            return new NetworkStream(enchufe, ownsSocket: true);
        };
    }

    return manejador;
}

static async Task<string> LlamarAsync(Uri destino, SocketsHttpHandler manejador)
{
    try
    {
        using var http = new HttpClient(manejador) { Timeout = TimeSpan.FromSeconds(60) };
        return await http.GetStringAsync(destino) == "it1271" ? "acepta" : "error: respuesta inesperada";
    }
    catch (HttpRequestException ex) when (ex.HttpRequestError == HttpRequestError.SecureConnectionError && ex.InnerException is AuthenticationException)
    {
        return "rechaza";
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
    {
        return "error: " + ex.Message.ReplaceLineEndings(" ");   // no es un rechazo del certificado
    }
}

internal sealed record Caso(string Id, string Grupo, string Autoridad, Uri Destino, string Esperado, string Descripcion);
