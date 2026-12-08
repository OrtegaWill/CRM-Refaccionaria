using MySqlConnector;
using Testcontainers.MySql;
using Xunit;

namespace Plataforma.Herramientas.PreparadorDemo.Pruebas;

/// <summary>
/// MySQL para las pruebas del preparador (copia de la de D1): el compartido (<c>PLATAFORMA_MYSQL_PRUEBAS</c>) o, sin la variable, un contenedor desechable (como la CI).
/// Cada prueba pide bases propias <c>demo_*</c> y esta clase las borra al terminar.
/// </summary>
public sealed class MySqlDeLasPruebas : IAsyncLifetime
{
    private readonly string? _compartido = Environment.GetEnvironmentVariable("PLATAFORMA_MYSQL_PRUEBAS") is { Length: > 0 } v ? v : null;
    private readonly List<string> _bases = [];
    private MySqlContainer? _contenedor;

    /// <summary>Cadena de administrador, sin base.</summary>
    public string Cadena => new MySqlConnectionStringBuilder(_compartido ?? _contenedor!.GetConnectionString()) { Database = string.Empty }.ConnectionString;

    public async Task InitializeAsync()
    {
        if (_compartido is null)
        {
            _contenedor = new MySqlBuilder("mysql:8.4").WithUsername("root").Build(); // con «mysql» (omisión) no hay permiso sobre las bases demo_* que crea la prueba
            await _contenedor.StartAsync();
        }
    }

    public async Task<string> CrearBaseAsync(string sufijo)
    {
        var nombre = $"demo_t{Guid.NewGuid().ToString("N")[..10]}_{sufijo}";
        _bases.Add(nombre);
        await EjecutarAsync($"CREATE DATABASE `{nombre}` CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci");
        return nombre;
    }

    public string CadenaDe(string baseDeDatos) => new MySqlConnectionStringBuilder(Cadena) { Database = baseDeDatos }.ConnectionString;

    public async Task<long> EscalarAsync(string baseDeDatos, string sql)
    {
        await using var conexion = new MySqlConnection(CadenaDe(baseDeDatos));
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand(sql, conexion);
        return Convert.ToInt64(await comando.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    public async Task EjecutarAsync(string sql)
    {
        await using var conexion = new MySqlConnection(Cadena);
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand(sql, conexion);
        _ = await comando.ExecuteNonQueryAsync();
    }

    public async Task DisposeAsync()
    {
        foreach (var nombre in _bases)
        {
            await EjecutarAsync($"DROP DATABASE IF EXISTS `{nombre}`");
        }

        if (_contenedor is not null)
        {
            await _contenedor.DisposeAsync();
        }
    }
}
