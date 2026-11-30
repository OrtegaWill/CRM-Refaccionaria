using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Plataforma.Compartido.Modulos;

/// <summary>Punto de entrada de un módulo para el anfitrión.</summary>
public interface IModulo
{
    ModuloDeclaracion Declaracion { get; }

    void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion);

    /// <summary>Mapea las rutas dentro del grupo <c>/api/v1/{codigo}</c>.</summary>
    void MapearRutas(IEndpointRouteBuilder grupo);
}
