using MySqlConnector;
using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Migraciones;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Datos;

/// <summary>
/// IT-1003 (PS-30, SPEC-TAL-002 §9 punto 12, BR-INV-001, BR-CORE-012): la cuenta de operar no actualiza ni borra la autorización del cliente del taller
/// (<c>tal_autorizacion</c>, <c>tal_autorizacion_linea</c>) ni las copias del presupuesto que esa autorización cita. Solo las lee y las inserta.
/// </summary>
public sealed class AutorizacionDelClienteSoloInsercionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string[] Modulos = [.. MigracionesDelProducto.DeclaracionesDelProducto.Select(d => d.Codigo)];

    private async Task<MySqlDesechable.CuentasDeBase> BaseMigradaAsync()
    {
        var admin = await MySql.CrearBaseVaciaAsync();
        var cuentas = MySql.CuentasDe(admin) ?? throw new InvalidOperationException("Sin dos cuentas (PLATAFORMA_PRUEBAS_UNA_CUENTA): esta prueba necesita las dos cuentas y falla sin ellas.");
        _ = await new EjecutorMigraciones(cuentas.Migrar, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync(MigracionesDelProducto.DeclaracionesDelProducto);
        await using var migrar = new MySqlConnection(cuentas.Migrar);
        await migrar.OpenAsync();
        await using var operar = new MySqlConnection(new MySqlConnectionStringBuilder(cuentas.Operar) { Database = string.Empty }.ConnectionString);
        await operar.OpenAsync();
        _ = await ConcesionDePrivilegios.ConcederAsync(
            migrar, operar, new MySqlConnectionStringBuilder(admin).Database, CuentasDeBaseDeDatos.Declaraciones, Modulos, CancellationToken.None);
        return cuentas;
    }

    private static async Task<MySqlErrorCode?> CodigoAsync(string cadena, string sql)
    {
        // Sin grupo de conexiones: una conexión reutilizada conserva los privilegios de base con que entró.
        await using var conexion = new MySqlConnection(new MySqlConnectionStringBuilder(cadena) { Pooling = false }.ConnectionString);
        await conexion.OpenAsync();
        try
        {
            await using var comando = new MySqlCommand(sql, conexion);
            _ = await comando.ExecuteNonQueryAsync();
            return null;
        }
        catch (MySqlException ex)
        {
            return ex.ErrorCode;
        }
    }

    // Literales propios (L4): las cuatro tablas de la autorización del cliente y de sus copias del presupuesto.
    [Theory]
    [InlineData("tal_autorizacion")]
    [InlineData("tal_autorizacion_linea")]
    [InlineData("tal_presupuesto_linea")]
    [InlineData("tal_presupuesto_linea_impuesto")]
    [InlineData("tal_presupuesto_linea_autorizacion")]
    public async Task PS30_la_cuenta_de_operar_no_actualiza_ni_borra_la_autorizacion_del_cliente_pero_si_la_lee(string tabla)
    {
        var cuentas = await BaseMigradaAsync();

        Assert.Equal(MySqlErrorCode.TableAccessDenied, await CodigoAsync(cuentas.Operar, $"UPDATE {tabla} SET id = id WHERE 1 = 0"));
        Assert.Equal(MySqlErrorCode.TableAccessDenied, await CodigoAsync(cuentas.Operar, $"DELETE FROM {tabla} WHERE 1 = 0"));
        Assert.Null(await CodigoAsync(cuentas.Operar, $"SELECT COUNT(*) FROM {tabla}"));
        // El INSERT falla por el contenido (columnas obligatorias), nunca por privilegio.
        Assert.NotEqual(MySqlErrorCode.TableAccessDenied, await CodigoAsync(cuentas.Operar, $"INSERT INTO {tabla} (id) VALUES (NULL)"));
        // Control: la cuenta es la real, y una tabla de taller que sí se actualiza no está negada.
        Assert.Null(await CodigoAsync(cuentas.Operar, "UPDATE tal_orden SET id = id WHERE 1 = 0"));
    }
}
