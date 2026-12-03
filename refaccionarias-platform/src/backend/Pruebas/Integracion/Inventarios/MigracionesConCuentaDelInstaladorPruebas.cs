using MySqlConnector;
using Plataforma.Anfitrion.Sucursal;
using Plataforma.Compartido;
using Plataforma.Compartido.Migraciones;
using Plataforma.Pruebas.Integracion.Base;
using Testcontainers.MySql;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// La instalación real (ADR-014 D4): TODAS las migraciones del producto se aplican con una cuenta que solo tiene <c>GRANT ALL PRIVILEGES ON base.*</c>, con el registro binario
/// encendido como en MySQL 8.4 de fábrica. Un disparador o una rutina fallan ahí con el error 1419 aunque pasen con la cuenta administradora de las demás pruebas.
/// </summary>
public sealed class MigracionesConCuentaDelInstaladorPruebas
{
    [Fact(Timeout = 300_000)]
    public async Task ADR_014_D4_todas_las_migraciones_del_producto_se_aplican_con_la_cuenta_del_instalador_y_el_binlog_encendido()
    {
        await using var contenedor = new MySqlBuilder(MySqlDesechable.Imagen)
            .WithUsername("root")
            .WithPassword("pruebas-" + Guid.NewGuid().ToString("N"))
            .WithCommand("--innodb-buffer-pool-size=64M", "--log-bin=binlog", "--server-id=1")
            .Build();
        await contenedor.StartAsync();

        var contrasena = "inst-" + Guid.NewGuid().ToString("N");
        var admin = new MySqlConnectionStringBuilder(contenedor.GetConnectionString()) { Database = string.Empty }.ConnectionString;
        await using (var conexion = new MySqlConnection(admin))
        {
            await conexion.OpenAsync();
            foreach (var sql in new[]
            {
                "CREATE DATABASE plataforma_instalada CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci",
                $"CREATE USER 'instalador'@'%' IDENTIFIED BY '{contrasena}'",
                "GRANT ALL PRIVILEGES ON plataforma_instalada.* TO 'instalador'@'%'",
            })
            {
                await new MySqlCommand(sql, conexion).ExecuteNonQueryAsync();
            }

            Assert.Equal(1L, Convert.ToInt64(await new MySqlCommand("SELECT @@log_bin", conexion).ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture));
        }

        var cuenta = new MySqlConnectionStringBuilder(admin) { UserID = "instalador", Password = contrasena, Database = "plataforma_instalada" }.ConnectionString;
        var raiz = Path.Combine(RaizDelRepositorio.Raiz(), "database", "migrations");

        var aplicadas = await new EjecutorMigraciones(cuenta, raiz, new RelojSistema()).EjecutarAsync(ModulosDeSucursal.DelProducto.Select(m => m.Declaracion));

        Assert.Contains("inv:0001", aplicadas);
        Assert.Contains("inv:0002", aplicadas);
        Assert.Contains("cat:0001", aplicadas);
        Assert.Contains("core:0005", aplicadas);
        Assert.Empty(await new EjecutorMigraciones(cuenta, raiz, new RelojSistema()).EjecutarAsync(ModulosDeSucursal.DelProducto.Select(m => m.Declaracion)));
    }
}
