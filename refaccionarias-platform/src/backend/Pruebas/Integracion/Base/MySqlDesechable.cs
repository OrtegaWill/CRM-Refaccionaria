using MySqlConnector;
using Testcontainers.MySql;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Base;

/// <summary>
/// MySQL 8.4 desechable: un contenedor por ejecución de pruebas, compartido por todas las clases de la
/// colección <see cref="ColeccionMySql.Nombre"/>. Cada prueba pide su propia base vacía.
/// Requiere Docker en el equipo (D5). Imagen y contraseña no son secretos: el contenedor muere al terminar.
/// <para>
/// MySQL compartido (DEC-105): si existe la variable de entorno <see cref="VariableServidorCompartido"/> con la cadena de conexión
/// del administrador de un servidor ya levantado (el contenedor <c>plataforma-mysql-pruebas</c>), no se crea ningún contenedor: cada
/// corrida usa bases propias con un prefijo único y las borra al terminar. Sin la variable, todo sigue como antes (Testcontainers,
/// que es lo que usa la CI).
/// </para>
/// </summary>
public sealed class MySqlDesechable : IAsyncLifetime
{
    public const string Imagen = "mysql:8.4";

    /// <summary>Variable de entorno con la cadena de conexión del administrador del MySQL compartido de pruebas (DEC-105).</summary>
    public const string VariableServidorCompartido = "PLATAFORMA_MYSQL_PRUEBAS";

    private readonly string? _cadenaCompartida = Environment.GetEnvironmentVariable(VariableServidorCompartido) is { Length: > 0 } v ? v : null;
    private readonly string _prefijoDeCorrida = "pl_" + Guid.NewGuid().ToString("N")[..8] + "_";
    private readonly List<string> _basesCreadas = [];

    private readonly MySqlContainer _contenedor = new MySqlBuilder(Imagen)
        .WithUsername("root")
        .WithPassword("pruebas-" + Guid.NewGuid().ToString("N"))
        // Poca memoria: el servidor de pruebas comparte máquina con otras ejecuciones y el sistema lo mataba por falta de memoria. El esquema de rendimiento
        // se queda encendido: las pruebas de bloqueos concurrentes lo consultan (data_lock_waits).
        // Datos desechables: no se espera al disco en cada escritura ni se crea un archivo por tabla. Con 111 tablas por base, la misma clase tarda la tercera parte (DEC-162, L45).
        .WithCommand(
            "--max-connections=1000", "--innodb-buffer-pool-size=256M", "--skip-log-bin", "--innodb-flush-method=nosync", "--innodb-flush-log-at-trx-commit=0",
            "--skip-innodb-doublewrite", "--innodb-file-per-table=OFF")
        .Build();

    public string Servidor => _cadenaCompartida is null ? _contenedor.Hostname : new MySqlConnectionStringBuilder(_cadenaCompartida).Server;

    public int Puerto => _cadenaCompartida is null ? _contenedor.GetMappedPublicPort(3306) : (int)new MySqlConnectionStringBuilder(_cadenaCompartida).Port;

    /// <summary>Verdadero si las pruebas usan el MySQL compartido en lugar de un contenedor propio (DEC-105).</summary>
    public bool UsaServidorCompartido => _cadenaCompartida is not null;

    public async Task InitializeAsync()
    {
        if (_cadenaCompartida is null)
        {
            await _contenedor.StartAsync();
        }
    }

    public async Task DisposeAsync()
    {
        if (_cadenaCompartida is null)
        {
            await _contenedor.DisposeAsync();
            return;
        }

        // Servidor compartido: se borran solo las bases de esta corrida.
        MySqlConnection.ClearAllPools();
        await using var conexion = new MySqlConnection(CadenaAdministrador);
        await conexion.OpenAsync();
        foreach (var nombre in _basesCreadas)
        {
            await using var comando = new MySqlCommand($"DROP DATABASE IF EXISTS `{nombre}`", conexion);
            await comando.ExecuteNonQueryAsync();
        }
    }

    /// <summary>Cadena de conexión del usuario administrador, sin base.</summary>
    private string CadenaAdministrador =>
        new MySqlConnectionStringBuilder(_cadenaCompartida ?? _contenedor.GetConnectionString()) { Database = string.Empty }.ConnectionString;

    /// <summary>Crea una base vacía con nombre único y devuelve su cadena de conexión.</summary>
    public async Task<string> CrearBaseVaciaAsync()
    {
        var nombre = _prefijoDeCorrida + Guid.NewGuid().ToString("N")[..16];
        lock (_basesCreadas)
        {
            _basesCreadas.Add(nombre);
        }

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
