using MySqlConnector;
using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Migraciones;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Crm;

/// <summary>P17 de SPEC-CRM-001 §6.1 punto 12 (N6): con la cuenta de base de datos limitada de verdad, la interacción no se actualiza ni se borra y la tarea no se borra.</summary>
public sealed class CuentaDeCrmPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string[] Modulos = [.. MigracionesDelProducto.DeclaracionesDelProducto.Select(d => d.Codigo)];

    private static async Task<MySqlErrorCode?> CodigoAsync(string cadena, string sql)
    {
        // Sin grupo de conexiones: una conexión reutilizada conserva los privilegios con que entró.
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

    [Theory(Timeout = 120_000)]
    [InlineData("UPDATE crm_interaccion SET resumen = resumen WHERE 1 = 0")]
    [InlineData("DELETE FROM crm_interaccion WHERE 1 = 0")]
    [InlineData("DELETE FROM crm_tarea WHERE 1 = 0")]
    public async Task P17_N6_la_cuenta_de_operar_no_actualiza_ni_borra_interacciones_ni_borra_tareas(string sql)
    {
        var admin = await MySql.CrearBaseVaciaAsync();
        var cuentas = MySql.CuentasDe(admin) ?? throw new InvalidOperationException("Sin dos cuentas (PLATAFORMA_PRUEBAS_UNA_CUENTA): esta prueba no aplica.");
        _ = await new EjecutorMigraciones(cuentas.Migrar, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync(MigracionesDelProducto.DeclaracionesDelProducto);
        await using (var migrar = new MySqlConnection(cuentas.Migrar))
        await using (var operar = new MySqlConnection(new MySqlConnectionStringBuilder(cuentas.Operar) { Database = string.Empty }.ConnectionString))
        {
            await migrar.OpenAsync();
            await operar.OpenAsync();
            _ = await ConcesionDePrivilegios.ConcederAsync(migrar, operar, new MySqlConnectionStringBuilder(admin).Database, CuentasDeBaseDeDatos.Declaraciones, Modulos, CancellationToken.None);
        }

        Assert.Equal(MySqlErrorCode.TableAccessDenied, await CodigoAsync(cuentas.Operar, sql));
        Assert.Null(await CodigoAsync(cuentas.Operar, "SELECT COUNT(*) FROM crm_interaccion"));
        Assert.Null(await CodigoAsync(cuentas.Operar, "UPDATE crm_tarea SET asunto = asunto WHERE 1 = 0"));
    }
}
