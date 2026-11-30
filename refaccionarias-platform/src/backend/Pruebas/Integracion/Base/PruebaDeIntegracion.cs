using Xunit;

namespace Plataforma.Pruebas.Integracion.Base;

/// <summary>
/// Clase base reutilizable por todos los módulos: da un MySQL desechable, bases vacías aisladas y
/// el anfitrión de sucursal en memoria conectado a ellas.
/// </summary>
[Collection(ColeccionMySql.Nombre)]
public abstract class PruebaDeIntegracion(MySqlDesechable mysql)
{
    protected MySqlDesechable MySql { get; } = mysql;

    /// <summary>Anfitrión contra una base nueva y vacía; las migraciones se corren al arrancar desde <paramref name="rutaMigraciones"/>.</summary>
    protected async Task<FabricaAnfitrion> CrearAnfitrionAsync(string? rutaMigraciones = null, params Plataforma.Compartido.Modulos.IModulo[] modulosExtra)
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        return new FabricaAnfitrion(modulosExtra).ConConfiguracion(
            new Dictionary<string, string?>
            {
                ["Plataforma:BaseDatos:CadenaConexion"] = cadena,
                ["Plataforma:Migraciones:Ruta"] = rutaMigraciones ?? Path.Combine(Path.GetTempPath(), "plataforma-sin-migraciones"),
                ["Plataforma:Migraciones:EjecutarAlArrancar"] = "true",
            });
    }
}
