using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Plataforma.Anfitrion.Sucursal;
using Plataforma.Compartido;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Sincronizacion;
using Plataforma.Sincronizacion.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// IT-847 (ADR-018, decisión 9; DEC-314, decisión 4; enmienda de SPEC-SYN-001 §8; CA-314-12 parte del servidor y CA-314-13): el certificado del
/// servidor se renueva sin reiniciar. Kestrel real en <c>127.0.0.1:0</c>; la autoridad y los certificados se generan en memoria al correr y
/// el PFX vive en una carpeta temporal que se borra al terminar. Datos ficticios.
/// </summary>
public sealed class RenovacionDelCertificadoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Estado = "/api/v1/core/respaldos/estado";
    private const string Permisos = "/api/v1/core/sesiones/permisos";
    private static readonly TimeSpan Limite = TimeSpan.FromSeconds(10);

    // ---- certificados ----

    private sealed class Autoridad : IDisposable
    {
        private readonly RSA _clave = RSA.Create(2048);

        public Autoridad()
        {
            var peticion = new CertificateRequest("CN=Autoridad ficticia", _clave, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            peticion.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
            Certificado = peticion.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-2), DateTimeOffset.UtcNow.AddDays(3650));
        }

        public X509Certificate2 Certificado { get; }

        /// <summary>Un certificado de servidor con llave privada, emitido por la autoridad, que vence en los días dados.</summary>
        public X509Certificate2 Emitir(int dias)
        {
            using var clave = RSA.Create(2048);
            var peticion = new CertificateRequest("CN=127.0.0.1", clave, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var serie = RandomNumberGenerator.GetBytes(8);
            using var sinLlave = peticion.Create(Certificado, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(dias), serie);
            using var conLlave = sinLlave.CopyWithPrivateKey(clave);
            return X509CertificateLoader.LoadPkcs12(conLlave.Export(X509ContentType.Pfx), null, X509KeyStorageFlags.Exportable);
        }

        public void Dispose()
        {
            Certificado.Dispose();
            _clave.Dispose();
        }
    }

    private static byte[] Pfx(X509Certificate2 certificado, string contrasena) => certificado.Export(X509ContentType.Pfx, contrasena);

    /// <summary>Como lo hará la tarea de IT-848: se escribe en un temporal de la misma carpeta y se renombra encima del archivo.</summary>
    private static void Reemplazar(string pfx, byte[] contenido)
    {
        var temporal = pfx + ".nuevo";
        File.WriteAllBytes(temporal, contenido);
        File.Move(temporal, pfx, overwrite: true);
    }

    // ---- montaje ----

    private sealed class Montaje : IAsyncDisposable
    {
        private readonly WebApplication _aplicacion;
        private readonly DirectoryInfo _carpeta;
        private readonly X509Certificate2 _autoridad;

        private Montaje(WebApplication aplicacion, DirectoryInfo carpeta, X509Certificate2 autoridad, Uri direccion, string pfx, string contrasena, ProveedorRegistroCapturado registro)
        {
            _aplicacion = aplicacion;
            _carpeta = carpeta;
            _autoridad = autoridad;
            Direccion = direccion;
            Pfx = pfx;
            Contrasena = contrasena;
            Registro = registro;
        }

        public Uri Direccion { get; }

        public string Pfx { get; }

        public string Contrasena { get; }

        public ProveedorRegistroCapturado Registro { get; }

        public int Advertencias => Registro.Lineas.Count(l => l.Nivel == LogLevel.Warning && l.Categoria.Contains("CertificadoDelServidor", StringComparison.Ordinal));

        public static async Task<Montaje> CrearAsync(EscenarioDeSesion escenario, string rutaMigraciones, Autoridad autoridad, X509Certificate2 inicial)
        {
            var carpeta = Directory.CreateTempSubdirectory("plataforma-it847-");
            WebApplication? aplicacion = null;
            try
            {
                var contrasena = "p-" + Guid.NewGuid().ToString("N");
                var pfx = Path.Combine(carpeta.FullName, "servidor.pfx");
                await File.WriteAllBytesAsync(pfx, Pfx(inicial, contrasena));
                var registro = new ProveedorRegistroCapturado();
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
                var modulos = ModulosDeSucursal.Todos.ToList();
                modulos[^1] = new ConRelojDelEscenario(modulos[^1], escenario.Reloj, registro);
                aplicacion = AnfitrionSucursal.Construir(constructor, modulos);
                await aplicacion.StartAsync();
                var direccion = aplicacion.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
                return new Montaje(aplicacion, carpeta, X509CertificateLoader.LoadCertificate(autoridad.Certificado.RawData), new Uri(direccion), pfx, contrasena, registro);
            }
            catch
            {
                if (aplicacion is not null)
                {
                    await aplicacion.DisposeAsync();
                }

                carpeta.Delete(recursive: true);
                throw;
            }
        }

        public IServiceProvider Servicios => _aplicacion.Services;

        /// <summary>Un cliente con conexión propia que solo confía en la autoridad de la prueba y anota la huella del certificado que el servidor presentó.</summary>
        public (HttpClient Cliente, Func<string?> Entregado) Cliente(X509Certificate2? certificado = null)
        {
            string? entregado = null;
            var manejador = new SocketsHttpHandler { UseCookies = false };
            manejador.SslOptions.RemoteCertificateValidationCallback = (_, recibido, _, _) =>
            {
                if (recibido is null)
                {
                    return false;
                }

                entregado = Convert.ToHexString(SHA256.HashData(recibido.GetRawCertData()));
                using var cadena = new X509Chain();
                cadena.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
                cadena.ChainPolicy.CustomTrustStore.Add(_autoridad);
                cadena.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
                return cadena.Build(new X509Certificate2(recibido));
            };
            if (certificado is not null)
            {
                manejador.SslOptions.ClientCertificates = [certificado];
                manejador.SslOptions.LocalCertificateSelectionCallback = (_, _, _, _, _) => certificado;
            }

            return (new HttpClient(manejador) { BaseAddress = Direccion, Timeout = TimeSpan.FromSeconds(30) }, () => entregado);
        }

        /// <summary>GET por una conexión nueva (o la del cliente dado): estado, cuerpo y huella del certificado de servidor presentado.</summary>
        public async Task<(HttpStatusCode Estado, JsonElement? Cuerpo, string? Entregado)> ObtenerAsync(
            string ruta, string token, X509Certificate2? clienteCert = null, bool terminalDeDesarrollo = true)
        {
            var (cliente, entregado) = Cliente(clienteCert);
            using (cliente)
            {
                try
                {
                    return await EnviarAsync(cliente, entregado, ruta, token, terminalDeDesarrollo);
                }
                catch (HttpRequestException)
                {
                    // Sin certificado de servidor no hay apretón de manos: se devuelve como estado 0, para que falle la aserción y no el transporte.
                    return (0, null, entregado());
                }
            }
        }

        public static async Task<(HttpStatusCode Estado, JsonElement? Cuerpo, string? Entregado)> EnviarAsync(
            HttpClient cliente, Func<string?> entregado, string ruta, string token, bool terminalDeDesarrollo = true)
        {
            using var peticion = new HttpRequestMessage(HttpMethod.Get, ruta);
            peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
            if (terminalDeDesarrollo)
            {
                peticion.Headers.TryAddWithoutValidation("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
            }

            using var respuesta = await cliente.SendAsync(peticion);
            var texto = await respuesta.Content.ReadAsStringAsync();
            JsonElement? json = respuesta.Content.Headers.ContentType?.MediaType == "application/json" && texto.Length > 0 ? JsonElement.Parse(texto) : null;
            return (respuesta.StatusCode, json, entregado());
        }

        /// <summary>Conexiones nuevas, una tras otra, hasta que el servidor presente ese certificado o se acabe el tiempo.</summary>
        public async Task<bool> EntregaAsync(X509Certificate2 esperado, string token, TimeSpan limite)
        {
            var huella = HuellaDe(esperado);
            var reloj = System.Diagnostics.Stopwatch.StartNew();
            while (reloj.Elapsed < limite)
            {
                if ((await ObtenerAsync(Estado, token)).Entregado == huella)
                {
                    return true;
                }

                await Task.Delay(200);
            }

            return false;
        }

        public async Task<bool> EsperarAdvertenciaAsync(int antes, TimeSpan limite)
        {
            var reloj = System.Diagnostics.Stopwatch.StartNew();
            while (reloj.Elapsed < limite)
            {
                if (Advertencias > antes)
                {
                    return true;
                }

                await Task.Delay(100);
            }

            return false;
        }

        public async ValueTask DisposeAsync()
        {
            await _aplicacion.StopAsync();
            await _aplicacion.DisposeAsync();
            _autoridad.Dispose();
            _carpeta.Refresh();
            if (_carpeta.Exists)
            {
                _carpeta.Delete(recursive: true);
            }
        }

        private sealed class ConRelojDelEscenario(IModulo interno, IReloj reloj, ILoggerProvider registro) : IModulo
        {
            public ModuloDeclaracion Declaracion => interno.Declaracion;

            public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
            {
                interno.RegistrarServicios(servicios, configuracion);
                servicios.AddSingleton(reloj);
                // Después de que el anfitrión vacía los proveedores de registro: así la prueba lee lo que el servidor registra.
                servicios.AddSingleton(registro);
            }

            public void MapearRutas(IEndpointRouteBuilder grupo) => interno.MapearRutas(grupo);
        }
    }

    private static string HuellaDe(X509Certificate2 certificado) => Convert.ToHexString(SHA256.HashData(certificado.RawData));

    private static DateTimeOffset VenceUtc(X509Certificate2 certificado) => new DateTimeOffset(certificado.NotAfter).ToUniversalTime();

    private static async Task<string> TokenAsync(EscenarioDeSesion e) =>
        (await e.AdministradorConSesionAsync("admin-cert", null, PermisosDeCore.RespaldoConsultar, PermisosDeSincronizacion.DispositivoAdministrar)).Token;

    private static async Task<DateTimeOffset?> FechaPublicadaAsync(Montaje m, string token)
    {
        var r = await m.ObtenerAsync(Estado, token);
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        return r.Cuerpo!.Value.GetProperty("certificado").GetProperty("venceEn").GetDateTimeOffset();
    }

    // ---- pruebas ----

    [Fact(Timeout = 180_000)]
    public async Task CA_314_12_el_archivo_renovado_se_sirve_en_la_conexion_nueva_sin_reiniciar_y_el_estado_publica_su_fecha()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var autoridad = new Autoridad();
        using var a = autoridad.Emitir(59);
        using var b = autoridad.Emitir(730);
        await using var m = await Montaje.CrearAsync(e, RutaDeMigracionesDelProducto, autoridad, a);
        var token = await TokenAsync(e);
        var (pc, acceso) = await PcConSesionAsync(e, token);
        using (pc)
        {
            using var equipo = MontajeConCertificadoDeCliente.NuevoCertificado();
            await e.EjecutarAsync($"UPDATE syn_dispositivo SET huella = UNHEX('{MontajeConCertificadoDeCliente.HuellaHexadecimal(equipo)}'), proteccion = 'software' WHERE id = UUID_TO_BIN('{pc.Id}')");

            var antes = await m.ObtenerAsync(Estado, token);
            Assert.Equal(HttpStatusCode.OK, antes.Estado);
            Assert.Equal(HuellaDe(a), antes.Entregado);
            Assert.Equal(VenceUtc(a), antes.Cuerpo!.Value.GetProperty("certificado").GetProperty("venceEn").GetDateTimeOffset());
            Assert.Equal(HttpStatusCode.OK, (await m.ObtenerAsync(Permisos, acceso, equipo, terminalDeDesarrollo: false)).Estado);

            // Una conexión abierta antes del cambio (punto 4 de los criterios) sigue funcionando con la sesión de siempre.
            var (viva, vivaEntregado) = m.Cliente(equipo);
            using (viva)
            {
                Assert.Equal(HttpStatusCode.OK, (await Montaje.EnviarAsync(viva, vivaEntregado, Permisos, acceso, terminalDeDesarrollo: false)).Estado);

                Reemplazar(m.Pfx, Pfx(b, m.Contrasena));

                Assert.True(await m.EntregaAsync(b, token, Limite), "CA-314-12: la conexión nueva debía entregar el certificado B antes de 10 s, sin reiniciar");
                Assert.Equal(VenceUtc(b), await FechaPublicadaAsync(m, token));
                Assert.Equal(VenceUtc(b), m.Servicios.GetRequiredService<IVigenciaDelCertificado>().VenceEn);
                Assert.Equal(HttpStatusCode.OK, (await Montaje.EnviarAsync(viva, vivaEntregado, Permisos, acceso, terminalDeDesarrollo: false)).Estado);
            }

            // La huella del equipo no depende del certificado del servidor: con él renovado, el equipo sigue entrando.
            var despues = await m.ObtenerAsync(Permisos, acceso, equipo, terminalDeDesarrollo: false);
            Assert.Equal(HttpStatusCode.OK, despues.Estado);
            Assert.Equal(HuellaDe(b), despues.Entregado);
        }
    }

    [Fact(Timeout = 180_000)]
    public async Task CA_314_13_un_archivo_danado_o_con_otra_contrasena_no_reemplaza_al_vigente_y_queda_la_advertencia()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var autoridad = new Autoridad();
        using var a = autoridad.Emitir(59);
        using var otro = autoridad.Emitir(730);
        await using var m = await Montaje.CrearAsync(e, RutaDeMigracionesDelProducto, autoridad, a);
        var token = await TokenAsync(e);
        var publicada = VenceUtc(a);

        var antes = m.Advertencias;
        Reemplazar(m.Pfx, RandomNumberGenerator.GetBytes(2048));
        Assert.True(await m.EsperarAdvertenciaAsync(antes, Limite), "CA-314-13: el archivo dañado debía dejar una advertencia en el registro");
        Assert.Equal(HuellaDe(a), (await m.ObtenerAsync(Estado, token)).Entregado);
        Assert.Equal(publicada, await FechaPublicadaAsync(m, token));

        await Task.Delay(1500);
        antes = m.Advertencias;
        var otraContrasena = "otra-" + Guid.NewGuid().ToString("N");
        Reemplazar(m.Pfx, Pfx(otro, otraContrasena));
        Assert.True(await m.EsperarAdvertenciaAsync(antes, Limite), "CA-314-13: el archivo con otra contraseña debía dejar una advertencia");
        Assert.Equal(HuellaDe(a), (await m.ObtenerAsync(Estado, token)).Entregado);
        Assert.Equal(publicada, await FechaPublicadaAsync(m, token));
        Assert.Equal(publicada, m.Servicios.GetRequiredService<IVigenciaDelCertificado>().VenceEn);

        // El registro no lleva ninguna contraseña ni el contenido del archivo.
        foreach (var linea in m.Registro.Lineas.Where(l => l.Categoria.Contains("CertificadoDelServidor", StringComparison.Ordinal)))
        {
            Assert.DoesNotContain(m.Contrasena, linea.Mensaje, StringComparison.Ordinal);
            Assert.DoesNotContain(otraContrasena, linea.Mensaje, StringComparison.Ordinal);
        }

        // Cuando el archivo bueno llega, se vuelve a intentar y se adopta.
        Reemplazar(m.Pfx, Pfx(otro, m.Contrasena));
        Assert.True(await m.EntregaAsync(otro, token, Limite), "tras los fallos, el siguiente cambio válido debía adoptarse");
    }

    [Fact(Timeout = 180_000)]
    public async Task CA_314_13_un_certificado_valido_que_vence_antes_que_el_vigente_no_se_adopta()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var autoridad = new Autoridad();
        using var a = autoridad.Emitir(59);
        using var anterior = autoridad.Emitir(20);
        await using var m = await Montaje.CrearAsync(e, RutaDeMigracionesDelProducto, autoridad, a);
        var token = await TokenAsync(e);

        var antes = m.Advertencias;
        Reemplazar(m.Pfx, Pfx(anterior, m.Contrasena));

        Assert.True(await m.EsperarAdvertenciaAsync(antes, Limite), "el PFX que vence antes debía rechazarse con una advertencia");
        Assert.Equal(HuellaDe(a), (await m.ObtenerAsync(Estado, token)).Entregado);
        Assert.Equal(VenceUtc(a), await FechaPublicadaAsync(m, token));
    }

    private static async Task<(PcDePrueba Pc, string Acceso)> PcConSesionAsync(EscenarioDeSesion e, string admin)
    {
        var pc = await e.NuevaPcActivaAsync(admin, "Caja 1");
        await e.CrearUsuarioConRolAsync("cajera", []);
        var (acceso, _) = await e.SesionConPcAsync("cajera", pc);
        return (pc, acceso);
    }
}
