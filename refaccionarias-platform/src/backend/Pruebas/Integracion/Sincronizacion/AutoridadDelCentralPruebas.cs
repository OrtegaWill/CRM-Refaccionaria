using System.Collections.Concurrent;
using System.Formats.Asn1;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Infraestructura;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// CA-15 y CA-17 (SPEC-INS-002 §7, IT-1265): en quién confía el cliente del enlace. Con conexión TLS real a un servidor de prueba en este
/// equipo; autoridades, certificados y llaves nacen al correr. No toca ningún almacén de certificados ni usa base de datos.
/// </summary>
public sealed class AutoridadDelCentralPruebas : IDisposable
{
    // Literales propios (L4): el nombre que escriben los instaladores en el entorno del servicio.
    private const string ClaveDelArchivo = "Plataforma:Sincronizacion:AutoridadDelCentral";
    private const string Central = "localhost";
    private const string Respuesta = "respuesta-de-prueba-1265";

    private readonly DirectoryInfo _carpeta = Directory.CreateTempSubdirectory("it1265-");

    private string Archivo => Path.Combine(_carpeta.FullName, "autoridad-central.crt");

    public void Dispose() => _carpeta.Delete(recursive: true);

    [Fact(Timeout = 60_000)]
    public async Task CA_15a_sin_archivo_valida_como_el_sistema_y_con_el_archivo_llega_al_central()
    {
        using var autoridad = new Autoridad(Restriccion([Central], null));
        await using var servidor = new ServidorDePrueba(autoridad.Emitir(Central, dns: Central));

        await using (var antes = new Sucursal(Archivo))
        {
            await RechazaElCertificadoAsync(antes, servidor.Url(Central));
        }

        Guardar(autoridad.Certificado);
        await using var despues = new Sucursal(Archivo);
        await LlegaAsync(despues, servidor.Url(Central));
    }

    [Fact(Timeout = 60_000)]
    public async Task CA_15b_sin_ip_admitida_rechaza_otro_nombre_y_cualquier_ip()
    {
        using var autoridad = new Autoridad(Restriccion(["central.it1265.test"], null));
        Guardar(autoridad.Certificado);
        await using var sucursal = new Sucursal(Archivo);

        await using var otroNombre = new ServidorDePrueba(autoridad.Emitir("localhost", dns: "localhost"));
        await RechazaElCertificadoAsync(sucursal, otroNombre.Url("localhost"));
        await using var ipv4 = new ServidorDePrueba(autoridad.Emitir("central.it1265.test", dns: "central.it1265.test", ip: IPAddress.Loopback));
        await RechazaElCertificadoAsync(sucursal, ipv4.Url("127.0.0.1"));
        await using var ipv6 = new ServidorDePrueba(autoridad.Emitir("central.it1265.test", dns: "central.it1265.test", ip: IPAddress.IPv6Loopback), IPAddress.IPv6Loopback);
        await RechazaElCertificadoAsync(sucursal, ipv6.Url("[::1]"));
    }

    [Fact(Timeout = 60_000)]
    public async Task CA_15b_con_ip_admitida_acepta_solo_esa()
    {
        var admitida = IPAddress.Parse("127.0.0.2");
        var otra = IPAddress.Parse("127.0.0.3");
        using var autoridad = new Autoridad(Restriccion([Central], admitida));
        Guardar(autoridad.Certificado);
        await using var sucursal = new Sucursal(Archivo);

        await using var esa = new ServidorDePrueba(autoridad.Emitir(Central, dns: Central, ip: admitida), admitida);
        await LlegaAsync(sucursal, esa.Url("127.0.0.2"));
        await using var ajena = new ServidorDePrueba(autoridad.Emitir(Central, dns: Central, ip: otra), otra);
        await RechazaElCertificadoAsync(sucursal, ajena.Url("127.0.0.3"));
        await using var ipv6 = new ServidorDePrueba(autoridad.Emitir(Central, dns: Central, ip: IPAddress.IPv6Loopback), IPAddress.IPv6Loopback);
        await RechazaElCertificadoAsync(sucursal, ipv6.Url("[::1]"));
    }

    [Fact(Timeout = 60_000)]
    public async Task CA_15c_con_el_archivo_solo_cuentan_sus_autoridades()
    {
        using var propia = new Autoridad(Restriccion([Central], null));
        using var ajena = new Autoridad(Restriccion([Central], null));
        Guardar(propia.Certificado);
        await using var sucursal = new Sucursal(Archivo);
        await using var servidor = new ServidorDePrueba(ajena.Emitir(Central, dns: Central));
        await RechazaElCertificadoAsync(sucursal, servidor.Url(Central));

        // La raíz ajena instalada de verdad en el almacén del sistema la prueban los guiones del instalador; aquí, que la política no lo consulta.
        var politica = Assert.IsType<X509ChainPolicy>(Politica(sucursal));
        Assert.Equal(X509ChainTrustMode.CustomRootTrust, politica.TrustMode);
        Assert.Equal(propia.Certificado.Thumbprint, Assert.Single(politica.CustomTrustStore).Thumbprint);
        Assert.Equal(X509VerificationFlags.NoFlag, politica.VerificationFlags);
        Assert.Null(((SocketsHttpHandler)sucursal.Manejador).SslOptions.RemoteCertificateValidationCallback);
    }

    [Fact(Timeout = 60_000)]
    public async Task CA_15_con_el_archivo_rechaza_un_certificado_vencido_o_de_otro_nombre()
    {
        using var autoridad = new Autoridad(Restriccion([Central], null));
        Guardar(autoridad.Certificado);
        await using var sucursal = new Sucursal(Archivo);
        await using var vencido = new ServidorDePrueba(autoridad.Emitir(Central, dns: Central, vence: DateTimeOffset.UtcNow.AddHours(-1)));
        await RechazaElCertificadoAsync(sucursal, vencido.Url(Central));
        await using var otro = new ServidorDePrueba(autoridad.Emitir("sub.localhost", dns: "sub.localhost"));
        await RechazaElCertificadoAsync(sucursal, otro.Url(Central));
    }

    [Fact(Timeout = 60_000)]
    public async Task IT_1265_con_dos_autoridades_acepta_las_dos_durante_la_rotacion()
    {
        using var vigente = new Autoridad(Restriccion([Central], null));
        using var siguiente = new Autoridad(Restriccion([Central], null));
        Guardar(vigente.Certificado, siguiente.Certificado);
        await using var sucursal = new Sucursal(Archivo);
        await using var antes = new ServidorDePrueba(vigente.Emitir(Central, dns: Central));
        await using var despues = new ServidorDePrueba(siguiente.Emitir(Central, dns: Central));
        await LlegaAsync(sucursal, antes.Url(Central));
        await LlegaAsync(sucursal, despues.Url(Central));
    }

    [Theory(Timeout = 60_000)]
    [InlineData("vacio")]
    [InlineData("texto")]
    [InlineData("cortado")]
    [InlineData("base64 que no es certificado")]
    [InlineData("no es autoridad")]
    [InlineData("autoridad y algo mas")]
    [InlineData("tres autoridades")]
    [InlineData("carpeta")]
    public async Task IT_1265_con_el_archivo_danado_no_llama_al_central_y_lo_registra(string caso)
    {
        using var autoridad = new Autoridad(Restriccion([Central], null));
        using var hoja = autoridad.Emitir(Central, dns: Central);
        var bueno = autoridad.Certificado.ExportCertificatePem();
        if (caso == "carpeta")
        {
            _ = Directory.CreateDirectory(Archivo);
        }
        else
        {
            await File.WriteAllTextAsync(Archivo, caso switch
            {
                "vacio" => "",
                "texto" => "esto no es un certificado",
                "cortado" => bueno[..(bueno.Length / 2)],
                "base64 que no es certificado" => new string(PemEncoding.Write("CERTIFICATE", [1, 2, 3, 4])),
                "no es autoridad" => hoja.ExportCertificatePem(),
                "autoridad y algo mas" => bueno + "\nalgo mas\n",
                _ => string.Join('\n', bueno, bueno, bueno),
            });
        }

        await using var servidor = new ServidorDePrueba(autoridad.Emitir(Central, dns: Central));
        await using var sucursal = new Sucursal(Archivo);
        _ = await Assert.ThrowsAsync<CentralNoDisponibleException>(() => sucursal.LlamarAsync(servidor.Url(Central)));
        _ = await Assert.ThrowsAsync<CentralNoDisponibleException>(() => sucursal.LlamarAsync(servidor.Url(Central)));

        Assert.Equal(0, servidor.Conexiones);
        Assert.Equal(2, sucursal.Errores.Count(e => e.Contains(Archivo, StringComparison.Ordinal)));
    }

    [Theory(Timeout = 60_000)]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("no-existe")]
    public async Task IT_1265_sin_archivo_no_hay_politica_propia(string? valor)
    {
        await using var sucursal = new Sucursal(valor == "no-existe" ? Path.Combine(_carpeta.FullName, "nada", "autoridad-central.crt") : valor);
        Assert.Null(Politica(sucursal));
        Assert.Null(((SocketsHttpHandler)sucursal.Manejador).SslOptions.RemoteCertificateValidationCallback);
        Assert.Empty(sucursal.Errores);
    }

    private static X509ChainPolicy? Politica(Sucursal sucursal) => Assert.IsType<SocketsHttpHandler>(sucursal.Manejador).SslOptions.CertificateChainPolicy;

    private void Guardar(params X509Certificate2[] autoridades) => File.WriteAllText(Archivo, string.Join('\n', autoridades.Select(a => a.ExportCertificatePem())) + "\n");

    private static async Task LlegaAsync(Sucursal sucursal, Uri url)
    {
        var respuesta = await sucursal.LlamarAsync(url);
        Assert.Equal(200, respuesta.Estado);
        Assert.Equal(Respuesta, respuesta.Cuerpo);
    }

    /// <summary>Un rechazo solo cuenta si es del certificado: sin red o sin puerto no prueba nada.</summary>
    private static async Task RechazaElCertificadoAsync(Sucursal sucursal, Uri url)
    {
        var error = await Assert.ThrowsAsync<CentralNoDisponibleException>(() => sucursal.LlamarAsync(url));
        var http = Assert.IsType<HttpRequestException>(error.InnerException);
        Assert.Equal(HttpRequestError.SecureConnectionError, http.HttpRequestError);
        _ = Assert.IsType<AuthenticationException>(http.InnerException);
    }

    /// <summary>nameConstraints crítica: solo esos nombres y, si se da, solo esa IPv4; sin ella, todas las IPv4 e IPv6 excluidas.</summary>
    private static X509Extension Restriccion(string[] nombres, IPAddress? ip)
    {
        var asn = new AsnWriter(AsnEncodingRules.DER);
        void Nombre(int etiqueta, byte[] valor)
        {
            using (asn.PushSequence())
            {
                asn.WriteOctetString(valor, new Asn1Tag(TagClass.ContextSpecific, etiqueta));
            }
        }

        using (asn.PushSequence())
        {
            using (asn.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0)))
            {
                foreach (var nombre in nombres)
                {
                    Nombre(2, System.Text.Encoding.ASCII.GetBytes(nombre));
                }

                if (ip is not null)
                {
                    Nombre(7, [.. ip.GetAddressBytes(), 255, 255, 255, 255]);
                }
            }

            if (ip is null)
            {
                using (asn.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 1)))
                {
                    Nombre(7, new byte[8]);
                    Nombre(7, new byte[32]);
                }
            }
        }

        return new X509Extension("2.5.29.30", asn.Encode(), critical: true);
    }

    /// <summary>La sucursal con su registro de producción: solo cambian la configuración y a dónde va la bitácora técnica.</summary>
    private sealed class Sucursal : IAsyncDisposable
    {
        private readonly ServiceProvider _servicios;

        public Sucursal(string? archivo)
        {
            var configuracion = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [ClaveDelArchivo] = archivo }).Build();
            var servicios = new ServiceCollection();
            _ = servicios.AddSingleton<IConfiguration>(configuracion);
            _ = servicios.AddLogging(b => b.AddProvider(new Anotador(Errores)));
            _servicios = servicios.AgregarInfraestructuraDeSincronizacion().BuildServiceProvider();
        }

        public ConcurrentQueue<string> Errores { get; } = new();

        public HttpMessageHandler Manejador => _servicios.GetRequiredService<IManejadorDelCentral>().Manejador;

        public async Task<RespuestaDelCentral> LlamarAsync(Uri url)
        {
            await using var ambito = _servicios.CreateAsyncScope();
            return await ambito.ServiceProvider.GetRequiredService<IClienteDelCentral>().LlamarAsync(url, "latido", null, "{}", CancellationToken.None);
        }

        public ValueTask DisposeAsync() => _servicios.DisposeAsync();
    }

    private sealed class Anotador(ConcurrentQueue<string> errores) : ILoggerProvider, ILogger
    {
        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                errores.Enqueue(formatter(state, exception));
            }
        }

        public void Dispose()
        {
            // Nada propio que soltar.
        }
    }

    private sealed class Autoridad : IDisposable
    {
        private readonly ECDsa _llave = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        public Autoridad(X509Extension restriccion)
        {
            var peticion = new CertificateRequest("CN=Autoridad de prueba " + Guid.NewGuid().ToString("N"), _llave, HashAlgorithmName.SHA256);
            peticion.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
            peticion.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
            peticion.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(peticion.PublicKey, false));
            peticion.CertificateExtensions.Add(restriccion);
            Certificado = peticion.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-2), DateTimeOffset.UtcNow.AddDays(2));
        }

        public X509Certificate2 Certificado { get; }

        public X509Certificate2 Emitir(string cn, string dns, IPAddress? ip = null, DateTimeOffset? vence = null)
        {
            using var llave = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var peticion = new CertificateRequest("CN=" + cn, llave, HashAlgorithmName.SHA256);
            var nombres = new SubjectAlternativeNameBuilder();
            nombres.AddDnsName(dns);
            if (ip is not null)
            {
                nombres.AddIpAddress(ip);
            }

            peticion.CertificateExtensions.Add(nombres.Build());
            peticion.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
            peticion.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
            using var publico = peticion.Create(Certificado, DateTimeOffset.UtcNow.AddDays(-1), vence ?? DateTimeOffset.UtcNow.AddDays(1), RandomNumberGenerator.GetBytes(12));
            using var conLlave = publico.CopyWithPrivateKey(llave);

            // Schannel (Windows) no admite la llave efímera: se pasa por PFX en memoria.
            return X509CertificateLoader.LoadPkcs12(conLlave.Export(X509ContentType.Pfx), null);
        }

        public void Dispose()
        {
            Certificado.Dispose();
            _llave.Dispose();
        }
    }

    /// <summary>Servidor HTTPS mínimo: contesta lo mismo a todo y cuenta las conexiones que le llegan.</summary>
    private sealed class ServidorDePrueba : IAsyncDisposable
    {
        private readonly TcpListener _escucha;
        private readonly X509Certificate2 _certificado;
        private readonly Task _atencion;
        private int _conexiones;

        public ServidorDePrueba(X509Certificate2 certificado, IPAddress? ip = null)
        {
            _certificado = certificado;
            _escucha = new TcpListener(ip ?? IPAddress.Loopback, 0);
            _escucha.Start();
            _atencion = AtenderAsync();
        }

        public int Conexiones => Volatile.Read(ref _conexiones);

        public Uri Url(string anfitrion) => new($"https://{anfitrion}:{((IPEndPoint)_escucha.LocalEndpoint).Port}");

        public async ValueTask DisposeAsync()
        {
            _escucha.Stop();
            await _atencion;
            _certificado.Dispose();
        }

        private async Task AtenderAsync()
        {
            while (true)
            {
                try
                {
                    using var conexion = await _escucha.AcceptTcpClientAsync();
                    _ = Interlocked.Increment(ref _conexiones);
                    await using var tls = new SslStream(conexion.GetStream());
                    await tls.AuthenticateAsServerAsync(_certificado);
                    await LeerPeticionAsync(tls);
                    await tls.WriteAsync(System.Text.Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {Respuesta.Length}\r\nConnection: close\r\n\r\n{Respuesta}"));
                    await tls.ShutdownAsync();
                }
                catch (Exception ex) when (ex is IOException or AuthenticationException)
                {
                    // El cliente rechazó el certificado y cerró: se mide en el cliente.
                }
                catch (Exception ex) when (ex is SocketException or ObjectDisposedException or InvalidOperationException)
                {
                    return;
                }
            }
        }

        /// <summary>Lee hasta el último trozo del cuerpo (el cliente lo manda por trozos) para no cerrar con datos sin leer.</summary>
        private static async Task LeerPeticionAsync(SslStream tls)
        {
            var leido = new List<byte>();
            var trozo = new byte[4096];
            int n;
            while ((n = await tls.ReadAsync(trozo)) > 0)
            {
                leido.AddRange(trozo.AsSpan(0, n));
                var texto = System.Text.Encoding.Latin1.GetString([.. leido]);
                var fin = texto.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                if (fin < 0)
                {
                    continue;
                }

                var largo = System.Text.RegularExpressions.Regex.Match(texto[..fin], @"(?i)content-length:\s*(\d+)");
                if (largo.Success && leido.Count >= fin + 4 + int.Parse(largo.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture))
                {
                    return;
                }
            }
        }
    }
}
