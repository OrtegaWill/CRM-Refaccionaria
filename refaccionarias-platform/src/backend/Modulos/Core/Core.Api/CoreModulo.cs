using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Aplicacion;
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
        servicios.AgregarRepositoriosDeCore();

        // Casos de uso y consultas (SPEC-CORE-001, paso 2). Sin rutas HTTP hasta que existan sesión y permisos (IT-004, P2).
        servicios.AddScoped<RegistrarOrganizacion>();
        servicios.AddScoped<CrearEmpresa>();
        servicios.AddScoped<EditarEmpresa>();
        servicios.AddScoped<CrearSucursal>();
        servicios.AddScoped<EditarSucursal>();
        servicios.AddScoped<SuspenderSucursal>();
        servicios.AddScoped<ReactivarSucursal>();
        servicios.AddScoped<ConsultasDeOrganizacion>();
        servicios.AddScoped<ISucursales, ConsultaDeSucursales>();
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
