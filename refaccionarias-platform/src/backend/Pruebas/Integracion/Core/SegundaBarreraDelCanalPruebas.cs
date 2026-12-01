using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Plataforma.Anfitrion.Sucursal.Canal;
using Plataforma.Compartido.Modulos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// Segunda barrera del canal de peticiones (arquitectura-core §3; SPEC-CORE-001 §6, punto 2; DEC-076 A): el arranque ya impide que
/// exista una ruta sin su acceso declarado, y si aun así una llegara al canal, no se ejecuta. Se prueba inyectando en el canal un
/// endpoint sin el metadato de acceso, que el arranque no dejaría pasar. Los datos son ficticios.
/// </summary>
public sealed class SegundaBarreraDelCanalPruebas
{
    private static Endpoint Endpoint(string nombre, params object[] metadatos) =>
        new(_ => Task.CompletedTask, new EndpointMetadataCollection(metadatos), nombre);

    private static async Task<(DefaultHttpContext Contexto, bool Ejecuto, string Cuerpo)> PasarPorElCanalAsync(Endpoint? endpoint)
    {
        var contexto = new DefaultHttpContext();
        contexto.Request.Path = "/api/v1/prueba/sin-acceso";
        contexto.Response.Body = new MemoryStream();
        contexto.SetEndpoint(endpoint);
        var ejecuto = false;
        var canal = new CanalDePeticionesMiddleware(_ =>
        {
            ejecuto = true;
            return Task.CompletedTask;
        });

        await canal.InvokeAsync(contexto);

        contexto.Response.Body.Position = 0;
        return (contexto, ejecuto, await new StreamReader(contexto.Response.Body).ReadToEndAsync());
    }

    [Fact]
    public async Task AC_IT011_3_un_endpoint_sin_metadato_de_acceso_no_se_ejecuta_y_responde_404_con_el_formato_del_catalogo()
    {
        var (contexto, ejecuto, cuerpo) = await PasarPorElCanalAsync(Endpoint("ruta sin acceso declarado"));

        Assert.False(ejecuto, "El canal dejó pasar una ruta que no declaró su acceso.");
        Assert.Equal(StatusCodes.Status404NotFound, contexto.Response.StatusCode);
        using var documento = JsonDocument.Parse(cuerpo);
        Assert.Equal("no-encontrado", documento.RootElement.GetProperty("tipo").GetString());
        Assert.Equal("core.ruta.no_existe", documento.RootElement.GetProperty("codigo").GetString());
    }

    [Fact]
    public async Task AC_IT011_3_control_un_endpoint_con_acceso_declarado_si_llega_a_la_ruta()
    {
        var (contexto, ejecuto, _) = await PasarPorElCanalAsync(Endpoint("ruta libre", new MetadatoAcceso(AccesoRuta.SinSesionExpresa)));

        Assert.True(ejecuto);
        Assert.Equal(StatusCodes.Status200OK, contexto.Response.StatusCode);
    }
}
