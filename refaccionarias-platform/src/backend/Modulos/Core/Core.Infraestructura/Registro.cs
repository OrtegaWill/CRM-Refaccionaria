using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion;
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
        return servicios;
    }
}
