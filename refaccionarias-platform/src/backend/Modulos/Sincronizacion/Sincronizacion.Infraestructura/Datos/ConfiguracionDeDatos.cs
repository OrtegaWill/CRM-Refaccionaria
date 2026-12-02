using Microsoft.EntityFrameworkCore;
using Plataforma.Compartido.Configuracion;
using Plataforma.Compartido.Datos;

namespace Plataforma.Sincronizacion.Infraestructura.Datos;

public static class ConfiguracionDeDatos
{
    private static readonly InterceptorDeOperacion Interceptor = new();

    /// <summary>Monta el contexto sobre la conexión y la transacción de la operación (ADR-014 D2).</summary>
    public static DbContextOptionsBuilder UsarLaOperacion(this DbContextOptionsBuilder opciones, IConexionOperacion operacion)
    {
        ArgumentNullException.ThrowIfNull(opciones);
        ArgumentNullException.ThrowIfNull(operacion);
        operacion.ExigirFormatoDeIdentificador();
        return opciones
            .UseMySql(operacion.Conexion, new MySqlServerVersion(VersionMySql.Servidor))
            .AddInterceptors(Interceptor, ReglasDeBitacoraDeSincronizacion.Interceptor);
    }
}
