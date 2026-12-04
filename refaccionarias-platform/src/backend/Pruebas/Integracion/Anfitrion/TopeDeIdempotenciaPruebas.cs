using System.Net;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal.Idempotencia;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Anfitrion;

/// <summary>
/// IT-088 (SPEC-CORE-002 §5.1; ADR-011): con <c>Idempotency-Key</c>, el cuerpo admitido es el que declara la ruta, no 1 MB. La pantalla siempre manda la clave al importar.
/// </summary>
public sealed class TopeDeIdempotenciaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    [Fact(Timeout = 180_000)]
    public async Task IT_088_una_importacion_mayor_de_1_MB_con_clave_de_idempotencia_entra_y_su_reintento_devuelve_lo_guardado()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var admin = await e.UsuarioAsync("admin");
        _ = await e.UnidadAsync(admin, "PZA");
        var csv = Encoding.UTF8.GetBytes("codigo,nombre,tipo,unidad,descripcion\nMP-1,Pieza de prueba,producto,PZA," + new string('x', 1_300_000) + "\n");

        var (estado, texto, repetida) = await ImportarAsync(e, admin, csv, "clave-grande-1");
        Assert.True(estado == HttpStatusCode.Created, $"{(int)estado} {texto[..Math.Min(texto.Length, 300)]}");
        Assert.False(repetida);

        var reintento = await ImportarAsync(e, admin, csv, "clave-grande-1");
        Assert.Equal((HttpStatusCode.Created, texto, true), reintento);
    }

    [Fact(Timeout = 180_000)]
    public async Task IT_088_las_rutas_de_carga_declaran_su_tope_y_el_filtro_corta_en_el_declarado_sin_ejecutar()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var rutas = e.Servicios.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(r => r.Metadata.GetMetadata<MetadatoIdempotente>() is not null && r.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Contains("POST"))
            .ToDictionary(r => r.RoutePattern.RawText!.Replace("//", "/", StringComparison.Ordinal), r => r.Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize);
        Assert.Equal(5_246_976, rutas["/api/v1/cat/importaciones"]);
        Assert.Equal(2_101_248, rutas["/api/v1/inv/aperturas"]);
        Assert.Equal(16_777_216, rutas["/api/v1/aut/versiones"]);
        Assert.Equal(200_704, rutas["/api/v1/fis/emisor/certificados"]);

        _ = await e.UsuarioAsync("admin");
        var usuario = Guid.Parse(await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario LIMIT 1"));

        Assert.Equal((200, 3_000_000L), await InvocarAsync(e, usuario, "clave-en-el-tope", tope: 3_000_000, tamano: 3_000_000));
        Assert.Equal((413, -1L), await InvocarAsync(e, usuario, "clave-un-byte-mas", tope: 3_000_000, tamano: 3_000_001));
        Assert.Equal((413, -1L), await InvocarAsync(e, usuario, "clave-tope-chico", tope: 200_704, tamano: 200_705));
        Assert.Equal(1, await e.ContarAsync("core_idempotencia"));
    }

    /// <returns>El código y los bytes que leyó la operación desde memoria; -1 si no se ejecutó.</returns>
    private static Task<(int Estado, long Leidos)> InvocarAsync(EscenarioDeSesion e, Guid usuario, string clave, long tope, int tamano)
    {
        var sesion = new SesionActual(Guid.NewGuid(), usuario, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), false);
        return e.EnOperacionAsync(async servicios =>
        {
            var leidos = -1L;
            using var entrada = new MemoryStream(new byte[tamano]);
            using var respuesta = new MemoryStream();
            var contexto = new DefaultHttpContext { RequestServices = servicios };
            contexto.Request.Method = HttpMethods.Post;
            contexto.Request.Path = "/prueba/tope";
            contexto.Request.Headers["Idempotency-Key"] = clave;
            contexto.Request.Body = entrada;
            contexto.Response.Body = respuesta;
            contexto.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new MetadatoIdempotente(), new RequestSizeLimitAttribute(tope)), "prueba"));

            await new IdempotenciaMiddleware(c =>
            {
                leidos = Assert.IsType<MemoryStream>(c.Request.Body).Length;
                return Task.CompletedTask;
            }).InvokeAsync(
                contexto, servicios.GetRequiredService<IConexionOperacion>(), servicios.GetRequiredService<ComandosSql>(), new Sesion(sesion),
                servicios.GetRequiredService<IReloj>(), servicios.GetRequiredService<IGeneradorIdentificador>());
            return (contexto.Response.StatusCode, leidos);
        });
    }

    private sealed record Sesion(SesionActual? Actual) : IContextoOperacion
    {
        SesionActual? IContextoOperacion.Sesion => Actual;
    }

    private static async Task<(HttpStatusCode Estado, string Texto, bool Repetida)> ImportarAsync(EscenarioDeSesion e, string token, byte[] csv, string clave)
    {
        using var contenido = new MultipartFormDataContent { { new ByteArrayContent(csv), "archivo", "grande.csv" }, { new StringContent("true"), "simular" } };
        using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/v1/cat/importaciones") { Content = contenido };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.Add("Idempotency-Key", clave);
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        using var respuesta = await e.Cliente.SendAsync(peticion);
        return (respuesta.StatusCode, await respuesta.Content.ReadAsStringAsync(), respuesta.Headers.Contains("Idempotency-Replayed"));
    }
}
