using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Core.Infraestructura;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Datos;

/// <summary>
/// ADR-014 D2: el modelo de cada contexto coincide con el esquema que dejan los guiones SQL. Criterio 7 de IT-004.
/// Las pruebas de control alteran la base a propósito y comprueban que la comparación lo ve.
/// </summary>
public sealed class ModeloContraEsquemaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static async Task<IReadOnlyList<string>> CompararAsync(EscenarioCore escenario)
    {
        await using var alcance = escenario.Servicios.CreateAsyncScope();
        var contexto = alcance.ServiceProvider.GetRequiredService<CoreContexto>();
        await using var conexion = new MySqlConnection(escenario.Cadena);
        await conexion.OpenAsync();
        return await ComparadorModeloEsquema.CompararAsync(contexto, conexion, "core_", "core_migracion");
    }

    private static async Task EjecutarAsync(EscenarioCore escenario, string sql)
    {
        await using var conexion = new MySqlConnection(escenario.Cadena);
        await conexion.OpenAsync();
        await new MySqlCommand(sql, conexion).ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task AC_IT004_7_el_modelo_de_core_coincide_con_el_esquema_de_los_guiones()
    {
        using var escenario = await EscenarioCore.CrearAsync(MySql, RutaDeMigracionesDelProducto);

        var diferencias = await CompararAsync(escenario);

        Assert.True(diferencias.Count == 0, string.Join(Environment.NewLine, diferencias));
    }

    [Fact]
    public async Task AC_IT004_7_control_una_columna_con_otro_tipo_hace_fallar_la_comparacion()
    {
        using var escenario = await EscenarioCore.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await EjecutarAsync(escenario, "ALTER TABLE core_empresa MODIFY moneda CHAR(4) COLLATE utf8mb4_bin NOT NULL");

        var diferencias = await CompararAsync(escenario);

        Assert.Contains(diferencias, d => d.StartsWith("Columna core_empresa.moneda", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AC_IT004_7_control_una_columna_que_acepta_nulos_sin_que_el_modelo_lo_diga_hace_fallar_la_comparacion()
    {
        using var escenario = await EscenarioCore.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await EjecutarAsync(escenario, "ALTER TABLE core_sucursal MODIFY nombre VARCHAR(200) NULL");

        var diferencias = await CompararAsync(escenario);

        Assert.Contains(diferencias, d => d.StartsWith("Columna core_sucursal.nombre", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AC_IT004_7_control_una_columna_nueva_o_faltante_hace_fallar_la_comparacion()
    {
        using var escenario = await EscenarioCore.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await EjecutarAsync(escenario, "ALTER TABLE core_organizacion ADD COLUMN nota VARCHAR(20) NULL, DROP COLUMN activo");

        var diferencias = await CompararAsync(escenario);

        Assert.Contains("Columna core_organizacion.nota: está en la base y no en el modelo.", diferencias);
        Assert.Contains("Columna core_organizacion.activo: está en el modelo y no en la base.", diferencias);
    }

    [Fact]
    public async Task AC_IT004_7_control_sin_una_llave_unica_hace_fallar_la_comparacion()
    {
        using var escenario = await EscenarioCore.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await EjecutarAsync(escenario, "ALTER TABLE core_organizacion DROP INDEX uq_core_organizacion_nombre");

        var diferencias = await CompararAsync(escenario);

        Assert.Contains(diferencias, d => d.StartsWith("Índice core_organizacion.uq_core_organizacion_nombre", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AC_IT004_7_control_sin_una_restriccion_de_estado_hace_fallar_la_comparacion()
    {
        using var escenario = await EscenarioCore.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await EjecutarAsync(escenario, "ALTER TABLE core_sucursal DROP CHECK ck_core_sucursal_estado");

        var diferencias = await CompararAsync(escenario);

        Assert.Contains(diferencias, d => d.StartsWith("Restricción core_sucursal.ck_core_sucursal_estado", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AC_IT004_7_control_sin_una_llave_foranea_hace_fallar_la_comparacion()
    {
        using var escenario = await EscenarioCore.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await EjecutarAsync(escenario, "ALTER TABLE core_empresa DROP FOREIGN KEY fk_core_empresa_organizacion_id");

        var diferencias = await CompararAsync(escenario);

        Assert.Contains(diferencias, d => d.StartsWith("Llave foránea core_empresa.fk_core_empresa_organizacion_id", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AC_IT004_7_control_una_tabla_del_modulo_que_el_modelo_no_conoce_hace_fallar_la_comparacion()
    {
        using var escenario = await EscenarioCore.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await EjecutarAsync(escenario, "CREATE TABLE core_suelta (id BINARY(16) NOT NULL PRIMARY KEY)");

        var diferencias = await CompararAsync(escenario);

        Assert.Contains("Tabla core_suelta: está en la base y no en el modelo.", diferencias);
    }
}
