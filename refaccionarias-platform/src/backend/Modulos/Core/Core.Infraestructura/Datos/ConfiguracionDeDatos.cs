using Microsoft.EntityFrameworkCore;
using Plataforma.Compartido.Configuracion;
using Plataforma.Compartido.Datos;

namespace Plataforma.Core.Infraestructura.Datos;

public static class ConfiguracionDeDatos
{
    private static readonly InterceptorDeOperacion Interceptor = new();

    /// <summary>
    /// Monta el contexto sobre la conexión de la operación y lo une a su transacción (ADR-014 D2). La conexión ya se
    /// creó con la cadena normalizada (<c>GuidFormat=Binary16</c>, ADR-014 D3) y la versión de MySQL sale de un solo lugar.
    /// </summary>
    public static DbContextOptionsBuilder UsarLaOperacion(this DbContextOptionsBuilder opciones, IConexionOperacion operacion)
    {
        ArgumentNullException.ThrowIfNull(opciones);
        ArgumentNullException.ThrowIfNull(operacion);
        operacion.ExigirFormatoDeIdentificador();
        return opciones
            .UseMySql(operacion.Conexion, new MySqlServerVersion(VersionMySql.Servidor))
            .AddInterceptors(Interceptor, ReglasDeBitacoraDeCore.Interceptor);
    }
}
