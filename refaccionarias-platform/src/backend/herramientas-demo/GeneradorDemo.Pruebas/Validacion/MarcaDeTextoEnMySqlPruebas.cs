using MySqlConnector;
using Plataforma.Herramientas.GeneradorDemo.Validacion;
using Xunit;

namespace Plataforma.Herramientas.GeneradorDemo.Pruebas;

/// <summary>
/// IT-718 (D2, AC-DEMO-04): RC-16 contra MySQL real, en bases desechables. La consulta distingue demo, ejemplo, ficticio y «de prueba» sin importar
/// mayúsculas, y no confunde palabras que solo contienen «demo». Literales propios (L4).
/// </summary>
[Collection("GeneradorDemo")]
public sealed class MarcaDeTextoEnMySqlPruebas : IAsyncLifetime
{
    private readonly MySqlDeLasPruebas _mysql = new();

    public Task InitializeAsync() => _mysql.InitializeAsync();

    public Task DisposeAsync() => _mysql.DisposeAsync();

    private async Task<long> ContarAsync(string baseDeDatos, string sql)
    {
        await using var conexion = new MySqlConnection(_mysql.CadenaDe(baseDeDatos));
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand(sql, conexion);
        return Convert.ToInt64(await comando.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task<long> ViolacionesDeUnTextoAsync(string baseDeDatos, string texto)
    {
        await _mysql.EjecutarAsync($"DROP TABLE IF EXISTS `{baseDeDatos}`.t_texto");
        await _mysql.EjecutarAsync($"CREATE TABLE `{baseDeDatos}`.t_texto (nombre VARCHAR(100))");
        await _mysql.EjecutarAsync($"INSERT INTO `{baseDeDatos}`.t_texto VALUES ('{texto.Replace("'", "''", StringComparison.Ordinal)}')");
        return await ContarAsync(baseDeDatos, ReglasDeConsistencia.ConsultaDeTexto("t_texto", "nombre"));
    }

    [Theory(Timeout = 120_000)]
    [InlineData("demo.admin", 1)]
    [InlineData("Demo", 1)]
    [InlineData("DEMO", 1)]
    [InlineData("Municipio de ejemplo", 1)]
    [InlineData("Precio ficticio", 1)]
    [InlineData("Tarjeta (valor de prueba)", 1)]
    [InlineData("Datos de prueba del cliente", 1)]
    [InlineData("GeneradorDemo", 0)]
    [InlineData("Demostración", 0)]
    [InlineData("Efectivo", 0)]
    [InlineData("Remolques", 0)]
    public async Task IT718_1_RC_16_cuenta_los_textos_de_prueba_sin_importar_mayusculas_y_no_los_que_solo_contienen_demo(string texto, int esperado)
    {
        var nombre = await _mysql.CrearBaseAsync("rc16");
        Assert.Equal(esperado, await ViolacionesDeUnTextoAsync(nombre, texto));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT718_2_Las_semillas_del_producto_y_la_marca_de_la_demo_no_violan_pero_las_de_la_empresa_si()
    {
        var nombre = await _mysql.CrearBaseAsync("rc16excl");
        await _mysql.EjecutarAsync($"CREATE TABLE `{nombre}`.core_forma_pago (id INT PRIMARY KEY, empresa_id VARCHAR(36) NULL, nombre VARCHAR(100))");
        await _mysql.EjecutarAsync($"INSERT INTO `{nombre}`.core_forma_pago VALUES (1, NULL, 'Tarjeta (valor de prueba)')");
        await _mysql.EjecutarAsync($"CREATE TABLE `{nombre}`.core_instalacion_marca (clave VARCHAR(50), valor VARCHAR(50))");
        await _mysql.EjecutarAsync($"INSERT INTO `{nombre}`.core_instalacion_marca VALUES ('tipo', 'demo')");
        await _mysql.EjecutarAsync($"CREATE TABLE `{nombre}`.core_parametro_definicion (codigo VARCHAR(50), descripcion VARCHAR(100))");
        await _mysql.EjecutarAsync($"INSERT INTO `{nombre}`.core_parametro_definicion VALUES ('x', 'valor de prueba')");

        async Task<long> TotalAsync()
        {
            var columnas = new List<(string Tabla, string Columna)>();
            await using (var conexion = new MySqlConnection(_mysql.CadenaDe(nombre)))
            {
                await conexion.OpenAsync();
                await using var comando = new MySqlCommand(ReglasDeConsistencia.ConsultaDeColumnasDeTexto, conexion);
                await using var lector = await comando.ExecuteReaderAsync();
                while (await lector.ReadAsync())
                {
                    columnas.Add((lector.GetString(0), lector.GetString(1)));
                }
            }

            Assert.DoesNotContain(columnas, c => c.Tabla is "core_instalacion_marca" or "core_parametro_definicion");
            Assert.Contains(columnas, c => c.Tabla == "core_forma_pago" && c.Columna == "nombre");
            var total = 0L;
            foreach (var (tabla, columna) in columnas)
            {
                total += await ContarAsync(nombre, ReglasDeConsistencia.ConsultaDeTexto(tabla, columna));
            }

            return total;
        }

        Assert.Equal(0, await TotalAsync());
        await _mysql.EjecutarAsync($"INSERT INTO `{nombre}`.core_forma_pago VALUES (2, '11111111-1111-1111-1111-111111111111', 'Tarjeta (valor de prueba)')");
        Assert.Equal(1, await TotalAsync());
        Assert.Equal(["core_instalacion_marca", "core_parametro_definicion"], ReglasDeConsistencia.TablasExcluidasDeRc16);
    }

    [Fact(Timeout = 120_000)]
    public async Task IT718_3_RC_16_marca_el_codigo_postal_00000_y_los_telefonos_de_ceros()
    {
        var nombre = await _mysql.CrearBaseAsync("rc16cp");
        await _mysql.EjecutarAsync($"CREATE TABLE `{nombre}`.ter_direccion (id INT PRIMARY KEY, codigo_postal VARCHAR(10), telefono VARCHAR(20))");
        await _mysql.EjecutarAsync($"INSERT INTO `{nombre}`.ter_direccion VALUES (1, '00000', '5512345678'), (2, '42000', '0000000001'), (3, '76000', '4421230045'), (4, '78000', '7710000345'), (5, '42000', '5500000789')");
        Assert.Equal(1, await ContarAsync(nombre, ReglasDeConsistencia.ConsultaDeTexto("ter_direccion", "codigo_postal")));
        Assert.Equal(0, await ContarAsync(nombre, ReglasDeConsistencia.ConsultaDeTexto("ter_direccion", "telefono")));
        Assert.Equal(2, await ContarAsync(nombre, ReglasDeConsistencia.ConsultaDeTexto("ter_direccion", "telefono", revisarTelefonos: true)));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT718_3_RC_16_revisa_los_nombres_de_acceso_de_core_usuario()
    {
        var nombre = await _mysql.CrearBaseAsync("rc16usr");
        await _mysql.EjecutarAsync($"CREATE TABLE `{nombre}`.core_usuario (id INT PRIMARY KEY, nombre_acceso VARCHAR(100), nombre VARCHAR(100))");
        await _mysql.EjecutarAsync($"INSERT INTO `{nombre}`.core_usuario VALUES (1, 'demo.admin', 'Ramiro Elizondo'), (2, 'relizondo', 'Laura Méndez')");
        var columnas = new List<string>();
        await using (var conexion = new MySqlConnection(_mysql.CadenaDe(nombre)))
        {
            await conexion.OpenAsync();
            await using var comando = new MySqlCommand(ReglasDeConsistencia.ConsultaDeColumnasDeTexto, conexion);
            await using var lector = await comando.ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                columnas.Add(lector.GetString(0) + "." + lector.GetString(1));
            }
        }

        Assert.Contains("core_usuario.nombre_acceso", columnas);
        Assert.Equal(1, await ContarAsync(nombre, ReglasDeConsistencia.ConsultaDeTexto("core_usuario", "nombre_acceso")));
    }
}
