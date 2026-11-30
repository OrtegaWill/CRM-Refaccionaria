using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Modulos;

namespace Plataforma.Pruebas.Integracion.Anfitrion;

/// <summary>Módulo que solo existe en pruebas: rutas para provocar errores y rutas sin declaración.</summary>
internal sealed class ModuloPrueba : IModulo
{
    public ModuloDeclaracion Declaracion { get; } = new(
        "prueba",
        [],
        [],
        [
            new RutaDeclarada("GET", "/error", AccesoRuta.SinSesionExpresa),
            new RutaDeclarada("GET", "/eco", AccesoRuta.SinSesionExpresa),
        ]);

    public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
    {
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        grupo.MapGet("/error", () => { throw new InvalidOperationException("Detalle interno secreto: Server=db;Password=x"); })
            .SinSesion();
        grupo.MapGet("/eco", () => "ok").SinSesion();
    }
}
