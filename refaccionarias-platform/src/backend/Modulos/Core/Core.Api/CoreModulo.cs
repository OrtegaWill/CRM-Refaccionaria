using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Infraestructura;
using Plataforma.Core.Infraestructura.Datos;

namespace Plataforma.Core.Api;

/// <summary>Entrada del módulo CORE para el anfitrión.</summary>
public sealed class CoreModulo : IModulo
{
    public ModuloDeclaracion Declaracion => DeclaracionCore.Declaracion;

    public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
    {
        // El contexto se monta sobre la conexión y la transacción de la operación (ADR-014 D2), que el anfitrión registra
        // con la cadena ya normalizada. El módulo no lee la cadena ni conoce la versión de MySQL.
        servicios.AddDbContext<CoreContexto>((proveedor, opciones) =>
            opciones.UsarLaOperacion(proveedor.GetRequiredService<IConexionOperacion>()));
        servicios.AddScoped<IConsultaSalud, ConsultaSaludMySql>();
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        grupo.MapGet(
            "/salud",
            async (IConsultaSalud consulta, CancellationToken cancelacion) =>
                Results.Ok(await consulta.ConsultarAsync(cancelacion)))
            .SinSesion();
    }
}
