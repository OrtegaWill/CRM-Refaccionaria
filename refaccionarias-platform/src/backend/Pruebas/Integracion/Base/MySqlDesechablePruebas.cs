using MySql.Data.MySqlClient;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Base;

/// <summary>Comprueba la propia base de pruebas (T10): MySQL 8.4 real y bases aisladas.</summary>
public sealed class MySqlDesechablePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact]
    public async Task T10_el_contenedor_es_mysql_8_4()
    {
        await using var conexion = new MySqlConnection(await MySql.CrearBaseVaciaAsync());
        await conexion.OpenAsync();
        var version = (string?)await new MySqlCommand("SELECT VERSION()", conexion).ExecuteScalarAsync();
        Assert.StartsWith("8.4.", version, StringComparison.Ordinal);
    }

    [Fact]
    public async Task T10_cada_base_pedida_es_nueva_y_esta_aislada()
    {
        var a = await MySql.CrearBaseVaciaAsync();
        var b = await MySql.CrearBaseVaciaAsync();
        Assert.NotEqual(a, b);

        await using var conexionA = new MySqlConnection(a);
        await conexionA.OpenAsync();
        await new MySqlCommand("CREATE TABLE t (x INT)", conexionA).ExecuteNonQueryAsync();

        await using var conexionB = new MySqlConnection(b);
        await conexionB.OpenAsync();
        var tablas = Convert.ToInt32(await new MySqlCommand("SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE()", conexionB).ExecuteScalarAsync());
        Assert.Equal(0, tablas);
    }
}
