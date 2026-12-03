using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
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
        var contextos = new ContextosDeDatos(servicios);
        servicios.AddScoped<IConexionOperacion>(proveedor =>
            new ConexionOperacion(
                CadenaConexionPlataforma.Normalizar(proveedor.GetRequiredService<IConfiguration>()[ClavesConfiguracion.CadenaConexion]),
                () => contextos.Limpiar(proveedor),
                proveedor.GetService<IGeneradorIdentificador>()));
        servicios.AddSingleton<FabricaDeOperaciones>();
        servicios.AddScoped<ComandosSql>();
        return servicios;
    }

    /// <summary>
    /// Comprueba, antes de montar un contexto de datos sobre la conexión de la operación, que esta pida <c>GuidFormat=Binary16</c>
    /// (ADR-014 D3). Si no, lanza <see cref="CadenaConexionInvalidaException"/> con un mensaje claro y no toca nada del proceso: el
    /// proveedor del ORM fija el formato de Guid para todo el proceso la primera vez que se le entrega una conexión, y un formato
    /// equivocado ya costó cientos de pruebas caídas en cascada (L18, L21).
    /// </summary>
    public static void ExigirFormatoDeIdentificador(this IConexionOperacion operacion)
    {
        ArgumentNullException.ThrowIfNull(operacion);
        var constructor = new MySqlConnectionStringBuilder(operacion.Conexion.ConnectionString);
        if (constructor.OldGuids || !constructor.ContainsKey(CadenaConexionPlataforma.Opcion) || constructor.GuidFormat != MySqlGuidFormat.Binary16)
        {
            throw new CadenaConexionInvalidaException(
                $"La conexión de la operación no pide {CadenaConexionPlataforma.Opcion}=Binary16, así que no se monta ningún contexto de datos sobre ella: "
                + "el identificador se guarda como BINARY(16) (ADR-014 D3). Cree la operación con una cadena normalizada por CadenaConexionPlataforma.Normalizar, "
                + "que no esté vacía.");
        }
    }
}
