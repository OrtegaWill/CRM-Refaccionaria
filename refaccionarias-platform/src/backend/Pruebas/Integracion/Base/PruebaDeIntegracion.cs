using Xunit;

namespace Plataforma.Pruebas.Integracion.Base;

/// <summary>
/// Clase base reutilizable por todos los módulos: da un MySQL desechable, bases vacías aisladas y
/// el anfitrión de sucursal en memoria conectado a ellas. Cada clase es su propia colección y corre en paralelo con las demás (IT-593),
/// salvo las de <see cref="ColeccionEstadoGlobal"/>; el servidor MySQL es uno solo por proceso.
/// </summary>
public abstract class PruebaDeIntegracion(MySqlDesechable mysql) : IAsyncDisposable, IClassFixture<MySqlDesechable>
{
    private readonly int _marca = mysql.Marca;

    protected MySqlDesechable MySql { get; } = mysql;

    /// <summary>Al terminar cada prueba borra sus bases y sus dos cuentas (DEC-162); un fallo al borrar no tapa el de la prueba.</summary>
    public virtual async ValueTask DisposeAsync()
    {
        await MySql.BorrarDesdeAsync(_marca);
        GC.SuppressFinalize(this);
    }

    /// <summary>Carpeta <c>database/migrations</c> real del producto: los guiones que se instalan, no los de prueba.</summary>
    protected static string RutaDeMigracionesDelProducto { get; } =
        Path.Combine(RaizDelRepositorio.Raiz(), "database", "migrations");

    /// <summary>Anfitrión contra una base nueva y vacía; las migraciones se corren al arrancar desde <paramref name="rutaMigraciones"/>.</summary>
    protected async Task<FabricaAnfitrion> CrearAnfitrionAsync(string? rutaMigraciones = null, params Plataforma.Compartido.Modulos.IModulo[] modulosExtra)
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        return new FabricaAnfitrion(modulosExtra).ConConfiguracion(
            new Dictionary<string, string?>
            {
                ["Plataforma:BaseDatos:CadenaConexion"] = cadena,
                ["Plataforma:Migraciones:Ruta"] = rutaMigraciones ?? Directory.CreateTempSubdirectory("plataforma-sin-migraciones-").FullName,
                ["Plataforma:Migraciones:EjecutarAlArrancar"] = "true",
            });
    }
}

/// <summary>Ubica la carpeta <c>refaccionarias-platform</c>, la que contiene <c>src</c> y <c>database</c>.</summary>
internal static class RaizDelRepositorio
{
    public static string Raiz()
    {
        var directorio = new DirectoryInfo(AppContext.BaseDirectory);
        while (directorio is not null && !File.Exists(Path.Combine(directorio.FullName, "Plataforma.sln")))
        {
            directorio = directorio.Parent;
        }

        return directorio?.Parent?.Parent?.FullName ?? throw new InvalidOperationException("No se encontró Plataforma.sln hacia arriba.");
    }
}
