using MySqlConnector;
using Testcontainers.MySql;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Base;

/// <summary>
/// MySQL 8.4 desechable: un contenedor por ejecución de pruebas, compartido por todas las clases de la
/// colección <see cref="ColeccionMySql.Nombre"/>. Cada prueba pide su propia base vacía.
/// Requiere Docker en el equipo (D5). Imagen y contraseña no son secretos: el contenedor muere al terminar.
/// </summary>
public sealed class MySqlDesechable : IAsyncLifetime
{
    public const string Imagen = "mysql:8.4";

    private readonly MySqlContainer _contenedor = new MySqlBuilder(Imagen)
        .WithUsername("root")
        .WithPassword("pruebas-" + Guid.NewGuid().ToString("N"))
        // Poca memoria: el servidor de pruebas comparte máquina con otras ejecuciones y el sistema lo mataba por falta de memoria. El esquema de rendimiento
        // se queda encendido: las pruebas de bloqueos concurrentes lo consultan (data_lock_waits).
        .WithCommand("--max-connections=1000", "--innodb-buffer-pool-size=64M", "--skip-log-bin")
        .Build();

    public string Servidor => _contenedor.Hostname;

    public int Puerto => _contenedor.GetMappedPublicPort(3306);

    public async Task InitializeAsync() => await _contenedor.StartAsync();

    public async Task DisposeAsync() => await _contenedor.DisposeAsync();

    /// <summary>Cadena de conexión del usuario administrador, sin base.</summary>
    private string CadenaAdministrador =>
        new MySqlConnectionStringBuilder(_contenedor.GetConnectionString()) { Database = string.Empty }.ConnectionString;

    /// <summary>Crea una base vacía con nombre único y devuelve su cadena de conexión.</summary>
    public async Task<string> CrearBaseVaciaAsync()
    {
        var nombre = "pl_" + Guid.NewGuid().ToString("N");
        await using var conexion = new MySqlConnection(CadenaAdministrador);
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand($"CREATE DATABASE `{nombre}` CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci", conexion);
        await comando.ExecuteNonQueryAsync();
        return new MySqlConnectionStringBuilder(CadenaAdministrador) { Database = nombre }.ConnectionString;
    }

    /// <summary>Cadena hacia un puerto donde nadie escucha: simula la base caída.</summary>
    public static string CadenaBaseCaida() =>
        "Server=127.0.0.1;Port=1;Database=no_existe;User=nadie;Password=nada;Connection Timeout=2";
}

[CollectionDefinition(Nombre)]
public sealed class ColeccionMySql : ICollectionFixture<MySqlDesechable>
{
    public const string Nombre = "MySQL desechable";
}
