using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal;
using Plataforma.Compartido;
using Plataforma.Compartido.Modulos;
using Plataforma.Pruebas.Integracion.Core;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// Anfitrión de sucursal con Kestrel real en <c>https://127.0.0.1:0</c> y la configuración HTTPS de verdad (<c>ServidorWeb.ConfigurarHttps</c>,
/// por <see cref="AnfitrionSucursal.Construir"/>), sobre la misma base y con el mismo reloj que un <see cref="EscenarioDeSesion"/> ya creado
/// (IT-842; modelo: <c>TopesDeCuerpoConKestrelPruebas</c>). TestServer no tiene conexión TLS ni certificado de cliente: aquí sí.
/// Los certificados se generan en memoria al correr (ECDSA P-256 o RSA 2048), nunca literales; el PFX del servidor vive en una carpeta
/// temporal que se borra al terminar. Lo usan IT-843 a IT-847 solo para leer: si una necesita cambiarlo, se detiene y avisa.
/// </summary>
public sealed class MontajeConCertificadoDeCliente : IAsyncDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly WebApplication _aplicacion;
    private readonly DirectoryInfo _carpeta;
    private readonly X509Certificate2 _deServidor;

    private MontajeConCertificadoDeCliente(WebApplication aplicacion, DirectoryInfo carpeta, X509Certificate2 deServidor, Uri direccion)
    {
        _aplicacion = aplicacion;
        _carpeta = carpeta;
        _deServidor = deServidor;
        Direccion = direccion;
    }

    /// <summary>Dirección <c>https://127.0.0.1:puerto</c> de Kestrel.</summary>
    public Uri Direccion { get; }

    public IServiceProvider Servicios => _aplicacion.Services;

    /// <summary>Levanta Kestrel sobre la base del escenario (ya migrada), con su reloj y con un certificado de servidor efímero.</summary>
    public static async Task<MontajeConCertificadoDeCliente> CrearAsync(EscenarioDeSesion escenario, string rutaMigraciones)
    {
        ArgumentNullException.ThrowIfNull(escenario);
        var carpeta = Directory.CreateTempSubdirectory("plataforma-it842-");
        X509Certificate2? deServidor = null;
        WebApplication? aplicacion = null;
        try
        {
            deServidor = NuevoCertificado("CN=127.0.0.1", rsa: true);
            var contrasena = "p-" + Guid.NewGuid().ToString("N");
            var pfx = Path.Combine(carpeta.FullName, "servidor.pfx");
            await File.WriteAllBytesAsync(pfx, deServidor.Export(X509ContentType.Pfx, contrasena));

            var constructor = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Pruebas" });
            constructor.WebHost.UseSetting("urls", "https://127.0.0.1:0");
            constructor.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Plataforma:BaseDatos:CadenaConexion"] = escenario.Cadena,
                ["Plataforma:Migraciones:Ruta"] = rutaMigraciones,
                ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
                ["Plataforma:Https:Certificado"] = pfx,
                ["Plataforma:Https:Contrasena"] = contrasena,
                ["Plataforma:Sesion:IteracionesContrasena"] = "1000",
                ["Plataforma:Sesion:LongitudMinimaContrasena"] = "6",
                ["Plataforma:Sesion:LongitudMaximaContrasena"] = "200",
                ["Plataforma:Dispositivo:Desarrollo:Token"] = EscenarioDeSesion.TokenDeDispositivo,
                ["Plataforma:Dispositivo:Desarrollo:SucursalId"] = EscenarioDeSesion.SucursalId.ToString(),
                ["Plataforma:Dispositivo:Desarrollo:DispositivoId"] = EscenarioDeSesion.DispositivoId.ToString(),
            });

            // El último módulo se envuelve para registrar el reloj del escenario después del reloj del sistema que registra el anfitrión.
            var modulos = ModulosDeSucursal.Todos.ToList();
            modulos[^1] = new ConRelojDelEscenario(modulos[^1], escenario.Reloj);
            aplicacion = AnfitrionSucursal.Construir(constructor, modulos);
            await aplicacion.StartAsync();
            var direccion = aplicacion.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
            return new MontajeConCertificadoDeCliente(aplicacion, carpeta, deServidor, new Uri(direccion));
        }
        catch
        {
            if (aplicacion is not null)
            {
                await aplicacion.DisposeAsync();
            }

            deServidor?.Dispose();
            carpeta.Delete(recursive: true);
            throw;
        }
    }

    /// <summary>
    /// Un certificado autofirmado nuevo, con su llave privada, ECDSA P-256 o RSA 2048. Pasa por PKCS#12 para que la llave no sea efímera
    /// (Windows no presenta en TLS un certificado con llave efímera).
    /// </summary>
    public static X509Certificate2 NuevoCertificado(string sujeto = "CN=PC ficticia", bool rsa = false)
    {
        var desde = DateTimeOffset.UtcNow.AddDays(-1);
        var hasta = DateTimeOffset.UtcNow.AddDays(30);
        X509Certificate2 efimero;
        if (rsa)
        {
            using var clave = RSA.Create(2048);
            efimero = new CertificateRequest(sujeto, clave, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1).CreateSelfSigned(desde, hasta);
        }
        else
        {
            using var clave = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            efimero = new CertificateRequest(sujeto, clave, HashAlgorithmName.SHA256).CreateSelfSigned(desde, hasta);
        }

        using (efimero)
        {
            return X509CertificateLoader.LoadPkcs12(efimero.Export(X509ContentType.Pfx), null, X509KeyStorageFlags.Exportable);
        }
    }

    /// <summary>La huella que se registra en <c>syn_dispositivo.huella</c>, calculada aquí por su cuenta: SHA-256 de los bytes del certificado.</summary>
    public static string HuellaHexadecimal(X509Certificate2 certificado)
    {
        ArgumentNullException.ThrowIfNull(certificado);
        return Convert.ToHexString(SHA256.HashData(certificado.RawData));
    }

    /// <summary>
    /// Un cliente HTTPS nuevo (una conexión TLS propia), con o sin certificado de cliente. Solo confía en el certificado de servidor de este
    /// montaje.
    /// </summary>
    public HttpClient Cliente(X509Certificate2? certificado)
    {
        var manejador = new SocketsHttpHandler { UseCookies = false };
        var esperado = _deServidor.RawData;
        manejador.SslOptions.RemoteCertificateValidationCallback = (_, recibido, _, _) => recibido is not null && recibido.GetRawCertData().AsSpan().SequenceEqual(esperado);
        if (certificado is not null)
        {
            manejador.SslOptions.ClientCertificates = [certificado];
            manejador.SslOptions.LocalCertificateSelectionCallback = (_, _, _, _, _) => certificado;
        }

        return new HttpClient(manejador) { BaseAddress = Direccion, Timeout = TimeSpan.FromSeconds(60) };
    }

    /// <summary>Envía una petición por Kestrel con el certificado, la terminal, el token, el cuerpo y los encabezados que se den.</summary>
    public async Task<RespuestaHttp> EnviarAsync(
        HttpMethod metodo,
        string ruta,
        X509Certificate2? certificado,
        string? token,
        string? dispositivo = null,
        object? cuerpo = null,
        params (string Nombre, string Valor)[] cabeceras)
    {
        using var cliente = Cliente(certificado);
        using var peticion = new HttpRequestMessage(metodo, ruta);
        if (cuerpo is not null)
        {
            peticion.Content = JsonContent.Create(cuerpo, options: Json);
        }

        if (dispositivo is not null)
        {
            peticion.Headers.TryAddWithoutValidation("X-Dispositivo", dispositivo == EscenarioDeSesion.LaDeDesarrollo ? EscenarioDeSesion.TokenDeDispositivo : dispositivo);
        }

        if (token is not null)
        {
            peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        }

        foreach (var (nombre, valor) in cabeceras)
        {
            peticion.Headers.TryAddWithoutValidation(nombre, valor);
        }

        var respuesta = await cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        JsonElement? json = respuesta.Content.Headers.ContentType?.MediaType == "application/json" && texto.Length > 0 ? JsonElement.Parse(texto) : null;
        ClienteHttpDePrueba.AssertSinDatosSensibles(texto);
        return new RespuestaHttp(respuesta.StatusCode, texto, json, respuesta);
    }

    public async ValueTask DisposeAsync()
    {
        await _aplicacion.StopAsync();
        await _aplicacion.DisposeAsync();
        _deServidor.Dispose();
        _carpeta.Refresh();
        if (_carpeta.Exists)
        {
            _carpeta.Delete(recursive: true);
        }
    }

    /// <summary>El módulo real, con el reloj del escenario registrado al final: la sesión se valida con la misma hora con la que se abrió.</summary>
    private sealed class ConRelojDelEscenario(IModulo interno, IReloj reloj) : IModulo
    {
        public ModuloDeclaracion Declaracion => interno.Declaracion;

        public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
        {
            interno.RegistrarServicios(servicios, configuracion);
            servicios.AddSingleton(reloj);
        }

        public void MapearRutas(IEndpointRouteBuilder grupo) => interno.MapearRutas(grupo);
    }
}
