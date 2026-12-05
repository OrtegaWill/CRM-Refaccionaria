using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal;
using Plataforma.Compartido;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Transversales;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// Aviso de vencimiento del certificado del servidor (IT-268; DEC-212, N-04, y DEC-214; enmienda de SPEC-CORE-002 §5.1): el estado del
/// respaldo trae <c>certificado</c>, rojo si ya venció, amarillo si faltan 30 días o menos y verde en otro caso.
/// </summary>
public sealed class VigenciaDelCertificadoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/core/respaldos/estado";

    private sealed class CertificadoDePrueba : IVigenciaDelCertificado
    {
        public DateTimeOffset? VenceEn { get; set; }
    }

    private async Task<(EscenarioDeSesion E, CertificadoDePrueba Certificado)> EscenarioAsync()
    {
        var certificado = new CertificadoDePrueba();
        var e = await EscenarioTransversal.CrearAsync(MySql, RutaDeMigracionesDelProducto, servicios: s => s.AddSingleton<IVigenciaDelCertificado>(certificado));
        return (e, certificado);
    }

    [Fact(Timeout = 120_000)]
    public async Task N04_el_semaforo_del_certificado_cambia_a_los_30_dias_y_al_vencer()
    {
        var (e, certificado) = await EscenarioAsync();
        using var _e = e;
        var (_, _, token) = await e.AdminCore002Async();
        var ahora = e.Reloj.Ahora;

        (TimeSpan Faltan, int Dias, string Semaforo)[] casos =
        [
            (TimeSpan.FromDays(730), 730, "verde"),
            (TimeSpan.FromDays(31), 31, "verde"),
            (TimeSpan.FromDays(30) + TimeSpan.FromSeconds(1), 31, "verde"),
            (TimeSpan.FromDays(30), 30, "amarillo"),
            (TimeSpan.FromDays(29), 29, "amarillo"),
            (TimeSpan.FromHours(1), 1, "amarillo"),
            (TimeSpan.Zero, 0, "amarillo"),
            (TimeSpan.FromSeconds(-1), -1, "rojo"),
            (TimeSpan.FromDays(-10), -10, "rojo"),
        ];

        foreach (var (faltan, dias, semaforo) in casos)
        {
            certificado.VenceEn = ahora + faltan;
            var respuesta = await e.ObtenerAsync(Ruta, token);
            Assert.Equal(HttpStatusCode.OK, respuesta.Estado);
            var c = respuesta.Cuerpo.GetProperty("certificado");
            Assert.Equal(ahora + faltan, c.GetProperty("venceEn").GetDateTimeOffset());
            Assert.Equal((faltan, dias, semaforo), (faltan, c.GetProperty("diasRestantes").GetInt32(), c.GetProperty("semaforo").GetString()));
            // El semáforo del respaldo no depende del certificado: sin respaldos sigue en rojo.
            Assert.Equal("rojo", respuesta.Propiedad("semaforo"));
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task N04_sin_certificado_propio_el_campo_viaja_nulo()
    {
        using var e = await EscenarioTransversal.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (_, _, token) = await e.AdminCore002Async();

        var respuesta = await e.ObtenerAsync(Ruta, token);

        Assert.Equal(HttpStatusCode.OK, respuesta.Estado);
        Assert.Equal(JsonValueKind.Null, respuesta.Cuerpo.GetProperty("certificado").ValueKind);
    }

    [Fact(Timeout = 120_000)]
    public async Task N04_sin_el_permiso_del_respaldo_no_se_ve_el_vencimiento_del_certificado()
    {
        var (e, certificado) = await EscenarioAsync();
        using var _e = e;
        certificado.VenceEn = e.Reloj.Ahora.AddDays(3);
        _ = await e.AdminCore002Async();
        var (_, sinPermiso) = await e.UsuarioSinPermisosConSesionAsync();

        var negado = await e.ObtenerAsync(Ruta, sinPermiso);
        var anonimo = await e.ObtenerAsync(Ruta, null);

        Assert.Equal(HttpStatusCode.Forbidden, negado.Estado);
        Assert.Equal(HttpStatusCode.Unauthorized, anonimo.Estado);
        foreach (var texto in new[] { negado.Texto, anonimo.Texto })
        {
            Assert.DoesNotContain("certificado", texto, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("venceEn", texto, StringComparison.OrdinalIgnoreCase);
        }
    }

    // Las dos que siguen arman el anfitrión sin módulos ni base: comprueban de dónde sale la fecha.

    [Fact(Timeout = 120_000)]
    public async Task N04_el_anfitrion_publica_el_vencimiento_del_certificado_con_el_que_sirve_https()
    {
        var carpeta = Directory.CreateTempSubdirectory("plataforma-certificado-");
        try
        {
            var vence = new DateTimeOffset(2027, 3, 15, 18, 30, 0, TimeSpan.Zero);
            using var clave = RSA.Create(2048);
            var peticion = new CertificateRequest("CN=localhost", clave, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var certificado = peticion.CreateSelfSigned(vence.AddDays(-730), vence);
            var contrasena = "p-" + Guid.NewGuid().ToString("N");
            var pfx = Path.Combine(carpeta.FullName, "prueba.pfx");
            await File.WriteAllBytesAsync(pfx, certificado.Export(X509ContentType.Pfx, contrasena));

            await using var aplicacion = Anfitrion(new() { ["Plataforma:Https:Certificado"] = pfx, ["Plataforma:Https:Contrasena"] = contrasena });

            Assert.Equal(vence, aplicacion.Services.GetRequiredService<IVigenciaDelCertificado>().VenceEn);
        }
        finally
        {
            carpeta.Delete(recursive: true);
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task N04_el_anfitrion_sin_certificado_configurado_no_publica_vencimiento()
    {
        await using var aplicacion = Anfitrion([]);

        Assert.Null(aplicacion.Services.GetRequiredService<IVigenciaDelCertificado>().VenceEn);
    }

    private static WebApplication Anfitrion(Dictionary<string, string?> ajustes)
    {
        ajustes["Plataforma:Migraciones:EjecutarAlArrancar"] = "false";
        var constructor = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Pruebas" });
        constructor.Configuration.AddInMemoryCollection(ajustes);
        return AnfitrionSucursal.Construir(constructor, []);
    }
}
