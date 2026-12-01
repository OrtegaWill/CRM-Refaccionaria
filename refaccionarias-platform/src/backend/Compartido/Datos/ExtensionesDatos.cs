using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Configuracion;

namespace Plataforma.Compartido.Datos;

public static class ExtensionesDatos
{
    /// <summary>
    /// Registra <see cref="IConexionOperacion"/> con vida de alcance. La cadena se lee al crear la operación y se
    /// normaliza aquí, en un solo lugar para el tiempo de ejecución (ADR-014 D3): ningún contexto la lee por su cuenta.
    /// </summary>
    public static IServiceCollection AgregarConexionDeOperacion(this IServiceCollection servicios)
    {
        servicios.AddScoped<IConexionOperacion>(proveedor =>
            new ConexionOperacion(CadenaConexionPlataforma.Normalizar(
                proveedor.GetRequiredService<IConfiguration>()[ClavesConfiguracion.CadenaConexion])));
        servicios.AddSingleton<FabricaDeOperaciones>();
        servicios.AddScoped<ComandosSql>();
        return servicios;
    }
}
