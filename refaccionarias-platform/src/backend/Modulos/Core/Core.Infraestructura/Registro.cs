using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Infraestructura.Repositorios;

namespace Plataforma.Core.Infraestructura;

/// <summary>Registro de lo que implementa la infraestructura de CORE. Los repositorios son internos: solo se ven por sus puertos.</summary>
public static class Registro
{
    public static IServiceCollection AgregarRepositoriosDeCore(this IServiceCollection servicios)
    {
        servicios.AddScoped<IRepositorioOrganizaciones, RepositorioOrganizaciones>();
        servicios.AddScoped<IRepositorioEmpresas, RepositorioEmpresas>();
        servicios.AddScoped<IRepositorioSucursales, RepositorioSucursales>();
        servicios.AddScoped<IRepositorioUsuarios, RepositorioUsuarios>();
        servicios.AddScoped<IRepositorioRoles, RepositorioRoles>();
        servicios.AddScoped<IRepositorioPermisos, RepositorioPermisos>();
        servicios.AddScoped<IRepositorioAsignaciones, RepositorioAsignaciones>();
        servicios.AddScoped<IRepositorioSesiones, RepositorioSesiones>();
        servicios.AddScoped<IRegistroDePermisos, RegistroDePermisos>();
        return servicios;
    }

    /// <summary>
    /// Registra el verificador de terminal provisional (IT-005 P1). Solo el anfitrión lo llama, y solo en los entornos de
    /// desarrollo y pruebas; el arranque en producción se detiene si encuentra una implementación que se declare de desarrollo.
    /// </summary>
    public static IServiceCollection AgregarDispositivoDeDesarrollo(this IServiceCollection servicios)
    {
        servicios.AddSingleton<IVerificadorDispositivo>(proveedor =>
        {
            var opciones = new OpcionesDeDispositivoDeDesarrollo();
            proveedor.GetRequiredService<IConfiguration>().GetSection(OpcionesDeDispositivoDeDesarrollo.Seccion).Bind(opciones);
            return new DispositivoDeDesarrollo(opciones);
        });
        return servicios;
    }
}
