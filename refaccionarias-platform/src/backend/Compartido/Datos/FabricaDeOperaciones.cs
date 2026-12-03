using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Configuracion;

namespace Plataforma.Compartido.Datos;

/// <summary>
/// Crea operaciones independientes de la de la petición: una conexión y una transacción propias. Sirve para lo que debe
/// confirmarse aunque la operación principal se revierta, como la solicitud de una autorización que la operación pidió y no pudo
/// completar (SPEC-CORE-002 §6.1). Quien la usa la libera al terminar.
/// </summary>
public sealed class FabricaDeOperaciones(IConfiguration configuracion, IServiceProvider proveedor)
{
    public IConexionOperacion Nueva() =>
        new ConexionOperacion(CadenaConexionPlataforma.Normalizar(configuracion[ClavesConfiguracion.CadenaConexion]), null, proveedor.GetService<IGeneradorIdentificador>());
}
