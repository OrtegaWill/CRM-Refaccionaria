using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Api;

/// <summary>Entrada del módulo CORE para el anfitrión.</summary>
public sealed class CoreModulo : IModulo
{
    public ModuloDeclaracion Declaracion => DeclaracionCore.Declaracion;

    public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
    {
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
    }
}
