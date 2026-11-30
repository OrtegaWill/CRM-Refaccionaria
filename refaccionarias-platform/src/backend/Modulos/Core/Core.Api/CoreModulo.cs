using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Configuracion;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Infraestructura;

namespace Plataforma.Core.Api;

/// <summary>Entrada del módulo CORE para el anfitrión.</summary>
public sealed class CoreModulo : IModulo
{
    public ModuloDeclaracion Declaracion => DeclaracionCore.Declaracion;

    public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
    {
        // La cadena se lee al crear el contexto, no aquí, para tomar la configuración ya completa.
        servicios.AddDbContext<CoreContexto>((proveedor, opciones) =>
            opciones.UseMySql(
                CadenaConexionPlataforma.Normalizar(proveedor.GetRequiredService<IConfiguration>()[ClavesConfiguracion.CadenaConexion]),
                new MySqlServerVersion(VersionMySql.Servidor)));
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
