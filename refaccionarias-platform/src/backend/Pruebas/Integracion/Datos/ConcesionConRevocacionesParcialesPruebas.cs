using MySqlConnector;
using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Compartido.Datos;
using Testcontainers.MySql;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Datos;

/// <summary>
/// IN-5: con <c>partial_revokes=ON</c> el guion bajo de una concesión a nivel de base es literal; escaparlo nombraría otra base.
/// Lleva un servidor propio: el ajuste es global y no debe tocar al que comparten las demás pruebas.
/// </summary>
public sealed class ConcesionConRevocacionesParcialesPruebas : IAsyncLifetime
{
    private readonly MySqlContainer _contenedor = new MySqlBuilder(Base.MySqlDesechable.Imagen)
        .WithUsername("root")
        .WithPassword("pruebas-" + Guid.NewGuid().ToString("N"))
        .WithCommand("--partial-revokes=ON", "--innodb-buffer-pool-size=64M", "--performance-schema=OFF", "--skip-log-bin")
        .Build();

    public Task InitializeAsync() => _contenedor.StartAsync();

    public Task DisposeAsync() => _contenedor.DisposeAsync().AsTask();

    [Fact(Timeout = 120_000)]
    public async Task IN5_con_partial_revokes_el_nombre_no_se_escapa()
    {
        const string baseDatos = "base_parcial";
        var admin = new MySqlConnectionStringBuilder(_contenedor.GetConnectionString()) { Database = string.Empty };
        var clave = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
        await using var raiz = new MySqlConnection(admin.ConnectionString);
        await raiz.OpenAsync();
        await using (var preparar = new MySqlCommand(
            $"CREATE DATABASE {baseDatos}; CREATE TABLE {baseDatos}.core_migracion (id INT); CREATE USER 'op'@'%' IDENTIFIED BY '{clave}'; CREATE USER 'mg'@'%' IDENTIFIED BY '{clave}';" +
            $" GRANT ALL PRIVILEGES ON `{baseDatos}`.* TO 'mg'@'%' WITH GRANT OPTION; GRANT ALL PRIVILEGES ON `{baseDatos}`.* TO 'op'@'%'", raiz))
        {
            _ = await preparar.ExecuteNonQueryAsync();
        }

        await using var migrar = new MySqlConnection(new MySqlConnectionStringBuilder(admin.ConnectionString) { UserID = "mg", Password = clave, Database = baseDatos }.ConnectionString);
        await migrar.OpenAsync();
        await using var operar = new MySqlConnection(new MySqlConnectionStringBuilder(admin.ConnectionString) { UserID = "op", Password = clave }.ConnectionString);
        await operar.OpenAsync();

        _ = await ConcesionDePrivilegios.ConcederAsync(migrar, operar, baseDatos, CuentasDeBaseDeDatos.Declaraciones, ["core"], CancellationToken.None);

        await using var consulta = new MySqlCommand(
            "SELECT GROUP_CONCAT(CONCAT(table_schema, ': ', privilege_type)) FROM information_schema.schema_privileges WHERE grantee = '''op''@''%'''", raiz);
        Assert.Equal($"{baseDatos}: LOCK TABLES", await consulta.ExecuteScalarAsync());
    }
}
