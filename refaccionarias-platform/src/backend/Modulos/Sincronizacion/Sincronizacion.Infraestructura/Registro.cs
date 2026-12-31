using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Plataforma.Compartido.Datos;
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

        // Enlace con el central (SYN-01): cliente solo HTTPS con el manejador del sistema, y la clave privada en un archivo protegido. TryAdd: las pruebas los registran antes (red en proceso).
        servicios.TryAddSingleton<IManejadorDelCentral, ManejadorDelCentral>();
        servicios.AddScoped<IClienteDelCentral, ClienteDelCentral>();
        servicios.TryAddSingleton<IAlmacenDeClaveDelEnlace, AlmacenDeClaveDelEnlace>();

        // Comando nueva-epoca de la sucursal (IT-618, SPEC-SYN-002 §8.9): lo corre el guion de restauración, sin red.
        servicios.AddScoped<AbrirEpocaNueva>();

        // Recuperación en el central (IT-643, §8.9 punto 3): la ruta del enlace solo la mapea Anfitrion.Central.
        servicios.AddScoped<ServirRecuperacion>();

        // Recuperación en la sucursal (IT-649, §8.9 punto 3): comando recuperar-del-central; baja y guarda lo perdido, no lo aplica.
        servicios.AddScoped<RecuperarDelCentral>();

        // Aplicación de lo recuperado (IT-912, R6; §8.9 y DEC-304): comando aplicar-recuperacion; cada módulo aporta su IRestauradorDeEvento (R7, R8).
        servicios.AddScoped<AplicacionDeLaRecuperacion>();
        servicios.AddScoped<SaltosDeFolios>(); // IT-1324: la firma del salto (rutas de la sucursal).
        servicios.AddScoped<OperacionPrestada>();
        PermitirOperacionPrestada(servicios);

        // Puertos de CORE que SYN implementa (ADR-016): identificar la PC de la petición, probar su posesión y registrar su actividad.
        servicios.AddSingleton<IVerificadorDispositivo, VerificadorDeDispositivo>();
        servicios.AddScoped<IdentificarDispositivo>();
        servicios.AddScoped<IVerificadorDeEquipoPorCertificado, VerificadorDeEquipoPorCertificado>();
        servicios.AddScoped<IVerificadorDePosesion, VerificadorDePosesion>();
        servicios.AddScoped<IActividadDeDispositivos, ActividadDeDispositivos>();
        servicios.AddScoped<ConsultaDeDispositivos>();
        servicios.AddScoped<IDispositivos>(p => p.GetRequiredService<ConsultaDeDispositivos>());
        servicios.AddScoped<IAdmisionDeModulosPorDispositivo>(p => p.GetRequiredService<ConsultaDeDispositivos>());
        servicios.AddScoped<IDispositivoDeLaSucursal>(p => p.GetRequiredService<ConsultaDeDispositivos>());
        return servicios;
    }

    /// <summary>
    /// La conexión de la operación sigue siendo la que registró el anfitrión, salvo en el alcance al que <see cref="AplicacionDeLaRecuperacion"/> le prestó la suya. Si el
    /// anfitrión no la registró antes que los módulos no hay nada que envolver, y la aplicación sin confirmación se niega a correr en vez de escribir por otra conexión.
    /// </summary>
    private static void PermitirOperacionPrestada(IServiceCollection servicios)
    {
        if (servicios.LastOrDefault(d => d.ServiceType == typeof(IConexionOperacion))?.ImplementationFactory is not { } original)
        {
            return;
        }

        servicios.AddScoped<IConexionOperacion>(p => p.GetRequiredService<OperacionPrestada>().Actual ?? (IConexionOperacion)original(p));
    }
}
