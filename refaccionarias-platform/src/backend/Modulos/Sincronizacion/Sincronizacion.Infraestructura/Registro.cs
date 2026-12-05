using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Contratos;
using Plataforma.Sincronizacion.Infraestructura.Repositorios;

namespace Plataforma.Sincronizacion.Infraestructura;

/// <summary>Registro de lo que implementa la infraestructura de SYN. Los repositorios son internos: solo se ven por sus puertos.</summary>
public static class Registro
{
    public static IServiceCollection AgregarInfraestructuraDeSincronizacion(this IServiceCollection servicios)
    {
        servicios.AddScoped<IRepositorioDispositivos, RepositorioDispositivos>();
        servicios.AddScoped<IRepositorioCodigos, RepositorioCodigos>();
        servicios.AddScoped<IRepositorioDesafios, RepositorioDesafios>();
        servicios.AddScoped<IRepositorioIntentosDeActivacion, RepositorioIntentosDeActivacion>();
        servicios.AddScoped<ICandadoPorClave, CandadoPorClave>();

        // Puertos de CORE que SYN implementa (ADR-016): identificar la PC de la petición, probar su posesión y registrar su actividad.
        servicios.AddSingleton<IVerificadorDispositivo, VerificadorDeDispositivo>();
        servicios.AddScoped<IdentificarDispositivo>();
        servicios.AddScoped<IVerificadorDePosesion, VerificadorDePosesion>();
        servicios.AddScoped<IActividadDeDispositivos, ActividadDeDispositivos>();
        servicios.AddScoped<ConsultaDeDispositivos>();
        servicios.AddScoped<IDispositivos>(p => p.GetRequiredService<ConsultaDeDispositivos>());
        servicios.AddScoped<IAdmisionDeModulosPorDispositivo>(p => p.GetRequiredService<ConsultaDeDispositivos>());
        servicios.AddScoped<IDispositivoDeLaSucursal>(p => p.GetRequiredService<ConsultaDeDispositivos>());
        return servicios;
    }
}
