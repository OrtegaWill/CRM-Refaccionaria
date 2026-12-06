using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Migraciones;
using Plataforma.Compartido.Modulos;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Datos;

/// <summary>
/// IT-055 (modelo-fisico.md §6, BR-INV-001, BR-CORE-003): la cuenta de operar solo escribe lo que cada módulo declara; la de migrar es la dueña de la estructura.
/// Estas pruebas migran con la cuenta de migrar y conceden con <see cref="ConcesionDePrivilegios"/>, igual que el comando <c>migrar</c>.
/// </summary>
public sealed class CuentasDeBaseDeDatosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string[] Modulos = [.. MigracionesDelProducto.DeclaracionesDelProducto.Select(d => d.Codigo)];

    private async Task<(string Admin, MySqlDesechable.CuentasDeBase Cuentas)> BaseMigradaAsync(bool conceder = true)
    {
        var admin = await MySql.CrearBaseVaciaAsync();
        var cuentas = MySql.CuentasDe(admin) ?? throw new InvalidOperationException("Sin dos cuentas (PLATAFORMA_PRUEBAS_UNA_CUENTA): esta prueba no aplica.");
        _ = await new EjecutorMigraciones(cuentas.Migrar, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync(MigracionesDelProducto.DeclaracionesDelProducto);
        if (conceder)
        {
            await ConcederAsync(admin, cuentas);
        }

        return (admin, cuentas);
    }

    private static async Task<ResumenDeConcesion> ConcederAsync(string admin, MySqlDesechable.CuentasDeBase cuentas, IReadOnlyList<DeclaracionDeTablas>? declaraciones = null)
    {
        await using var migrar = new MySqlConnection(cuentas.Migrar);
        await migrar.OpenAsync();
        await using var operar = new MySqlConnection(new MySqlConnectionStringBuilder(cuentas.Operar) { Database = string.Empty }.ConnectionString);
        await operar.OpenAsync();
        return await ConcesionDePrivilegios.ConcederAsync(
            migrar, operar, new MySqlConnectionStringBuilder(admin).Database, declaraciones ?? CuentasDeBaseDeDatos.Declaraciones, Modulos, CancellationToken.None);
    }

    private static string Escapada(string baseDatos) => baseDatos.Replace("_", "\\_", StringComparison.Ordinal);

    private static async Task EjecutarAsync(string cadena, string sql)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand(sql, conexion);
        _ = await comando.ExecuteNonQueryAsync();
    }

    /// <summary>Los privilegios a nivel de base de la cuenta de operar, con el nombre tal como quedó guardado.</summary>
    private static async Task<List<string>> ANivelDeBaseAsync(string cadenaOperar)
    {
        await using var conexion = new MySqlConnection(new MySqlConnectionStringBuilder(cadenaOperar) { Database = string.Empty, Pooling = false }.ConnectionString);
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand("SELECT table_schema, privilege_type FROM information_schema.schema_privileges ORDER BY 1, 2", conexion);
        await using var lector = await comando.ExecuteReaderAsync();
        var filas = new List<string>();
        while (await lector.ReadAsync())
        {
            filas.Add($"{lector.GetString(0)}: {lector.GetString(1)}");
        }

        return filas;
    }

    private static async Task<MySqlErrorCode?> CodigoAsync(string cadena, string sql)
    {
        // Sin grupo de conexiones: una conexión reutilizada conserva los privilegios de base con que entró (MySQL los refresca con el siguiente USE).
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

    [Theory]
    [InlineData("inv_movimiento", "UPDATE inv_movimiento SET id = id WHERE 1 = 0")]
    [InlineData("inv_movimiento", "DELETE FROM inv_movimiento WHERE 1 = 0")]
    [InlineData("core_bitacora", "UPDATE core_bitacora SET id = id WHERE 1 = 0")]
    [InlineData("core_bitacora", "DELETE FROM core_bitacora WHERE 1 = 0")]
    [InlineData("tal_orden_evento", "UPDATE tal_orden_evento SET id = id WHERE 1 = 0")]
    [InlineData("tal_orden_evento", "DELETE FROM tal_orden_evento WHERE 1 = 0")]
    public async Task AC_IT055_1_la_cuenta_de_operar_no_actualiza_ni_borra_las_tablas_de_solo_insercion(string tabla, string sql)
    {
        var (_, cuentas) = await BaseMigradaAsync();

        Assert.Equal(MySqlErrorCode.TableAccessDenied, await CodigoAsync(cuentas.Operar, sql));
        Assert.Contains(tabla, sql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AC_IT055_1_la_cuenta_de_operar_si_lee_e_inserta_en_ellas()
    {
        var (_, cuentas) = await BaseMigradaAsync();

        Assert.Null(await CodigoAsync(cuentas.Operar, "SELECT COUNT(*) FROM inv_movimiento"));
        Assert.Null(await CodigoAsync(cuentas.Operar, "SELECT COUNT(*) FROM core_bitacora"));
        Assert.Null(await CodigoAsync(cuentas.Operar, "SELECT COUNT(*) FROM tal_orden_evento"));
        Assert.NotEqual(MySqlErrorCode.TableAccessDenied, await CodigoAsync(cuentas.Operar, "INSERT INTO tal_orden_evento (id) VALUES (NULL)"));
        // La orden sí se actualiza, y el borrador de recepción es lo único que el taller borra (SPEC-TAL-001 §6.1, T6).
        Assert.Null(await CodigoAsync(cuentas.Operar, "UPDATE tal_orden SET id = id WHERE 1 = 0"));
        Assert.Equal(MySqlErrorCode.TableAccessDenied, await CodigoAsync(cuentas.Operar, "DELETE FROM tal_orden WHERE 1 = 0"));
        Assert.Null(await CodigoAsync(cuentas.Operar, "DELETE FROM tal_recepcion_borrador WHERE 1 = 0"));
        // El INSERT falla por el contenido (llaves y columnas obligatorias), nunca por privilegio.
        Assert.NotEqual(MySqlErrorCode.TableAccessDenied, await CodigoAsync(cuentas.Operar, "INSERT INTO inv_movimiento (id) VALUES (NULL)"));
        Assert.NotEqual(MySqlErrorCode.TableAccessDenied, await CodigoAsync(cuentas.Operar, "INSERT INTO core_bitacora (id) VALUES (NULL)"));
    }

    [Fact]
    public async Task AC_IT055_1_a_nivel_de_base_solo_se_concede_LOCK_TABLES_y_con_el_SELECT_FOR_UPDATE_sigue_negado_el_UPDATE()
    {
        var (admin, cuentas) = await BaseMigradaAsync();
        var baseDatos = new MySqlConnectionStringBuilder(admin).Database;
        await using var conexion = new MySqlConnection(new MySqlConnectionStringBuilder(cuentas.Operar) { Pooling = false }.ConnectionString);
        await conexion.OpenAsync();
        var aNivelDeBase = new List<string>();
        await using (var lista = new MySqlCommand("SHOW GRANTS FOR CURRENT_USER()", conexion))
        await using (var lector = await lista.ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                var linea = lector.GetString(0);
                // IN-5: a nivel de base el nombre va con el guion bajo escapado.
                if (linea.Contains($"`{Escapada(baseDatos)}`.*", StringComparison.Ordinal))
                {
                    aNivelDeBase.Add(linea[..linea.IndexOf(" ON ", StringComparison.Ordinal)]);
                }
            }
        }

        Assert.Equal(["GRANT LOCK TABLES"], aNivelDeBase);
        foreach (var sql in new[]
                 {
                     "UPDATE inv_movimiento SET id = id WHERE 1 = 0", "DELETE FROM inv_movimiento WHERE 1 = 0",
                     "UPDATE com_recepcion SET id = id WHERE 1 = 0", "DELETE FROM com_recepcion WHERE 1 = 0",
                     "UPDATE core_bitacora SET id = id WHERE 1 = 0", "DELETE FROM core_bitacora WHERE 1 = 0",
                 })
        {
            Assert.Equal(MySqlErrorCode.TableAccessDenied, await CodigoAsync(cuentas.Operar, sql));
        }

        Assert.Null(await CodigoAsync(cuentas.Operar, "SELECT id FROM com_recepcion WHERE 1 = 0 FOR UPDATE"));
    }

    [Theory]
    [InlineData("CREATE TABLE tabla_ajena (id INT)")]
    [InlineData("ALTER TABLE core_usuario ADD COLUMN ajena INT")]
    [InlineData("DROP TABLE core_usuario")]
    [InlineData("CREATE INDEX ix_ajeno ON core_usuario (id)")]
    [InlineData("TRUNCATE TABLE core_usuario")]
    public async Task AC_IT055_2_la_cuenta_de_operar_no_altera_la_estructura(string sql)
    {
        var (_, cuentas) = await BaseMigradaAsync();

        Assert.NotNull(await CodigoAsync(cuentas.Operar, sql));
    }

    [Fact]
    public async Task AC_IT055_2_la_cuenta_de_operar_no_da_permisos_ni_lee_otra_base()
    {
        var (admin, cuentas) = await BaseMigradaAsync();
        var otra = await MySql.CrearBaseVaciaAsync();
        var baseAjena = new MySqlConnectionStringBuilder(otra).Database;
        var baseDatos = new MySqlConnectionStringBuilder(admin).Database;

        Assert.NotNull(await CodigoAsync(cuentas.Operar, $"GRANT SELECT ON `{baseDatos}`.* TO '{cuentas.Usuario}'@'%'"));
        Assert.NotNull(await CodigoAsync(cuentas.Operar, $"SELECT 1 FROM `{baseAjena}`.core_usuario LIMIT 1"));
        Assert.NotNull(await CodigoAsync(cuentas.Operar, "SELECT 1 FROM mysql.user LIMIT 1"));
    }

    [Fact]
    public async Task AC_IT055_3_el_servidor_de_las_pruebas_opera_con_la_cuenta_de_operar_y_migra_con_la_de_migrar()
    {
        if (!MySqlDesechable.ConDosCuentas)
        {
            return;
        }

        await using var fabrica = await CrearAnfitrionAsync(RutaDeMigracionesDelProducto);
        var configuracion = fabrica.Services.GetRequiredService<IConfiguration>();
        var operar = new MySqlConnectionStringBuilder(configuracion["Plataforma:BaseDatos:CadenaConexion"]!);
        var migrar = new MySqlConnectionStringBuilder(configuracion["Plataforma:BaseDatos:CadenaConexionMigrar"]!);

        Assert.StartsWith("op_", operar.UserID, StringComparison.Ordinal);
        Assert.StartsWith("mg_", migrar.UserID, StringComparison.Ordinal);
        Assert.Equal(MySqlErrorCode.TableAccessDenied, await CodigoAsync(operar.ConnectionString, "DELETE FROM inv_movimiento WHERE 1 = 0"));
        await using var conexion = new MySqlConnection(operar.ConnectionString);
        await conexion.OpenAsync();
        await using var cuenta = new MySqlCommand("SELECT COUNT(*) FROM core_permiso", conexion);
        Assert.True(Convert.ToInt32(await cuenta.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture) > 0, "El servidor registró los permisos de los módulos con la cuenta de operar.");
    }

    [Fact]
    public async Task AC_IT055_3_la_cuenta_de_operar_usa_las_tablas_declaradas_por_los_modulos()
    {
        var (_, cuentas) = await BaseMigradaAsync();

        // core_idempotencia concede Borrar (purga) y core_permiso Actualizar (registro de permisos): lo declarado funciona sin privilegio de más.
        Assert.NotEqual(MySqlErrorCode.TableAccessDenied, await CodigoAsync(cuentas.Operar, "DELETE FROM core_idempotencia WHERE 1 = 0"));
        Assert.NotEqual(MySqlErrorCode.TableAccessDenied, await CodigoAsync(cuentas.Operar, "UPDATE core_permiso SET id = id WHERE 1 = 0"));
        Assert.Null(await CodigoAsync(cuentas.Operar, "SELECT COUNT(*) FROM core_migracion"));
        Assert.Equal(MySqlErrorCode.TableAccessDenied, await CodigoAsync(cuentas.Operar, "DELETE FROM core_migracion WHERE 1 = 0"));
    }

    [Fact]
    public async Task AC_IT055_4_conceder_otra_vez_no_cambia_nada()
    {
        var (admin, cuentas) = await BaseMigradaAsync();

        var segunda = await ConcederAsync(admin, cuentas);

        Assert.Equal(0, segunda.Concedidos);
        Assert.Equal(0, segunda.Quitados);
        Assert.Equal(0, segunda.TablasSinDeclarar);
    }

    [Fact]
    public async Task AC_IT055_4_una_tabla_nueva_sin_declarar_queda_sin_privilegios_y_se_cuenta()
    {
        var (admin, cuentas) = await BaseMigradaAsync(conceder: false);
        await using (var migrar = new MySqlConnection(cuentas.Migrar))
        {
            await migrar.OpenAsync();
            await using var comando = new MySqlCommand("CREATE TABLE inv_tabla_nueva (id INT)", migrar);
            _ = await comando.ExecuteNonQueryAsync();
        }

        var resumen = await ConcederAsync(admin, cuentas);

        Assert.Equal(1, resumen.TablasSinDeclarar);
        Assert.Equal(MySqlErrorCode.TableAccessDenied, await CodigoAsync(cuentas.Operar, "SELECT COUNT(*) FROM inv_tabla_nueva"));
    }

    [Fact]
    public async Task AC_IT055_4_una_migracion_que_falla_no_quita_lo_concedido_a_la_version_anterior()
    {
        var (_, cuentas) = await BaseMigradaAsync();
        var raiz = Directory.CreateTempSubdirectory("migracion-rota-").FullName;
        try
        {
            foreach (var guion in Directory.EnumerateFiles(RutaDeMigracionesDelProducto, "*.sql", SearchOption.AllDirectories))
            {
                var destino = Path.Combine(raiz, Path.GetRelativePath(RutaDeMigracionesDelProducto, guion));
                Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
                File.Copy(guion, destino);
            }

            Directory.CreateDirectory(Path.Combine(raiz, "aut"));

            // Automotriz no tiene migraciones reales: sus guiones de prueba no chocan con los aplicados.
            File.WriteAllText(Path.Combine(raiz, "aut", "0001_x.sql"), "CREATE TABLE aut_x (id INT);");
            File.WriteAllText(Path.Combine(raiz, "aut", "0002_rota.sql"), "CREATE TABLE aut_y (id INT); CREATE TABLE aut_y (id INT);");
            var ejecutor = new EjecutorMigraciones(cuentas.Migrar, raiz, new RelojSistema());

            _ = await Assert.ThrowsAsync<MigracionInvalidaException>(() => ejecutor.EjecutarAsync(MigracionesDelProducto.DeclaracionesDelProducto));
        }
        finally
        {
            Directory.Delete(raiz, recursive: true);
        }

        Assert.Null(await CodigoAsync(cuentas.Operar, "SELECT COUNT(*) FROM inv_almacen"));
        Assert.NotEqual(MySqlErrorCode.TableAccessDenied, await CodigoAsync(cuentas.Operar, "UPDATE inv_almacen SET id = id WHERE 1 = 0"));
    }

    [Fact]
    public async Task AC_IT055_5_una_instalacion_de_una_cuenta_con_todo_a_nivel_de_base_converge_a_tabla_por_tabla()
    {
        var (admin, cuentas) = await BaseMigradaAsync(conceder: false);
        var baseDatos = new MySqlConnectionStringBuilder(admin).Database;
        await using (var conexion = new MySqlConnection(admin))
        {
            await conexion.OpenAsync();
            await using var comando = new MySqlCommand($"GRANT ALL PRIVILEGES ON `{baseDatos}`.* TO '{cuentas.Usuario}'@'%'", conexion);
            _ = await comando.ExecuteNonQueryAsync();
        }

        Assert.Null(await CodigoAsync(cuentas.Operar, "DELETE FROM inv_movimiento WHERE 1 = 0"));

        _ = await ConcederAsync(admin, cuentas);

        Assert.Equal(MySqlErrorCode.TableAccessDenied, await CodigoAsync(cuentas.Operar, "DELETE FROM inv_movimiento WHERE 1 = 0"));
        Assert.NotNull(await CodigoAsync(cuentas.Operar, "CREATE TABLE ajena (id INT)"));
        Assert.Null(await CodigoAsync(cuentas.Operar, "SELECT COUNT(*) FROM inv_almacen"));
        Assert.Equal(0, (await ConcederAsync(admin, cuentas)).Concedidos);
    }

    [Fact]
    public async Task IN5_la_concesion_a_nivel_de_base_escapa_el_guion_bajo_y_no_alcanza_a_una_base_parecida()
    {
        var (admin, cuentas) = await BaseMigradaAsync();
        var baseDatos = new MySqlConnectionStringBuilder(admin).Database;
        Assert.Contains('_', baseDatos);

        Assert.Equal([$"{Escapada(baseDatos)}: LOCK TABLES"], await ANivelDeBaseAsync(cuentas.Operar));
    }

    [Theory]
    [InlineData("LOCK TABLES")]
    [InlineData("ALL PRIVILEGES")]
    public async Task IN5_una_instalacion_con_el_permiso_sin_escapar_queda_escapada_sin_perder_el_FOR_UPDATE(string anterior)
    {
        var (admin, cuentas) = await BaseMigradaAsync(conceder: false);
        var baseDatos = new MySqlConnectionStringBuilder(admin).Database;
        await EjecutarAsync(admin, $"GRANT {anterior} ON `{baseDatos}`.* TO '{cuentas.Usuario}'@'%'");

        _ = await ConcederAsync(admin, cuentas);

        Assert.Equal([$"{Escapada(baseDatos)}: LOCK TABLES"], await ANivelDeBaseAsync(cuentas.Operar));
        Assert.Null(await CodigoAsync(cuentas.Operar, "SELECT id FROM com_recepcion WHERE 1 = 0 FOR UPDATE"));
        Assert.Equal(MySqlErrorCode.TableAccessDenied, await CodigoAsync(cuentas.Operar, "DELETE FROM inv_movimiento WHERE 1 = 0"));
        var segunda = await ConcederAsync(admin, cuentas);
        Assert.Equal((0, 0), (segunda.Concedidos, segunda.Quitados));
    }

    [Fact]
    public async Task IN5_lo_devuelto_a_una_cuenta_con_el_nombre_escapado_tambien_converge()
    {
        var (admin, cuentas) = await BaseMigradaAsync();
        var baseDatos = new MySqlConnectionStringBuilder(admin).Database;
        // Lo que hace el instalador al restaurar una versión de una sola cuenta.
        await EjecutarAsync(admin, $"GRANT ALL PRIVILEGES ON `{Escapada(baseDatos)}`.* TO '{cuentas.Usuario}'@'%'");
        Assert.Null(await CodigoAsync(cuentas.Operar, "DELETE FROM inv_movimiento WHERE 1 = 0"));

        _ = await ConcederAsync(admin, cuentas);

        Assert.Equal([$"{Escapada(baseDatos)}: LOCK TABLES"], await ANivelDeBaseAsync(cuentas.Operar));
        Assert.Equal(MySqlErrorCode.TableAccessDenied, await CodigoAsync(cuentas.Operar, "DELETE FROM inv_movimiento WHERE 1 = 0"));
    }

    [Fact]
    public async Task IN5_una_instalacion_nueva_con_la_cuenta_de_migrar_escapada_migra_y_concede()
    {
        var (admin, cuentas) = await BaseMigradaAsync(conceder: false);
        var baseDatos = new MySqlConnectionStringBuilder(admin).Database;
        var migrar = new MySqlConnectionStringBuilder(cuentas.Migrar).UserID;
        // Como deja las cuentas el instalador: la de migrar con la base escapada y nada más.
        await EjecutarAsync(admin, $"GRANT ALL PRIVILEGES ON `{Escapada(baseDatos)}`.* TO '{migrar}'@'%' WITH GRANT OPTION; REVOKE ALL PRIVILEGES ON `{baseDatos}`.* FROM '{migrar}'@'%'; REVOKE GRANT OPTION ON `{baseDatos}`.* FROM '{migrar}'@'%'");

        _ = await ConcederAsync(admin, cuentas);

        Assert.Equal([$"{Escapada(baseDatos)}: LOCK TABLES"], await ANivelDeBaseAsync(cuentas.Operar));
        Assert.Null(await CodigoAsync(cuentas.Operar, "SELECT id FROM com_recepcion WHERE 1 = 0 FOR UPDATE"));
    }

    /// <summary>Módulo de prueba: una ruta que intenta lo que la cuenta de operar no puede (borrar un movimiento).</summary>
    private sealed class ModuloQueIntentaBorrar : Plataforma.Compartido.Modulos.IModulo
    {
        public Plataforma.Compartido.Modulos.ModuloDeclaracion Declaracion { get; } = new("prueba", [], []);

        public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
        {
        }

        public void MapearRutas(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder grupo) =>
            grupo.MapGet("/borrar-movimiento", async (IConfiguration c) =>
            {
                await using var conexion = new MySqlConnection(c["Plataforma:BaseDatos:CadenaConexion"]);
                await conexion.OpenAsync();
                _ = await new MySqlCommand("DELETE FROM inv_movimiento WHERE 1 = 0", conexion).ExecuteNonQueryAsync();
                return "borrado";
            }).SinSesion();
    }

    [Fact]
    public async Task AC_IT055_1_la_negacion_de_privilegio_queda_en_el_registro_con_la_tabla_y_no_sale_al_usuario()
    {
        if (!MySqlDesechable.ConDosCuentas)
        {
            return;
        }

        await using var fabrica = await CrearAnfitrionAsync(RutaDeMigracionesDelProducto, new ModuloQueIntentaBorrar());
        using var cliente = fabrica.CreateClient();
        var usuario = new MySqlConnectionStringBuilder(fabrica.Services.GetRequiredService<IConfiguration>()["Plataforma:BaseDatos:CadenaConexion"]!).UserID;

        var respuesta = await cliente.GetAsync("/api/v1/prueba/borrar-movimiento");
        var cuerpo = await respuesta.Content.ReadAsStringAsync();

        Assert.Equal(System.Net.HttpStatusCode.InternalServerError, respuesta.StatusCode);
        Assert.DoesNotContain("inv_movimiento", cuerpo, StringComparison.Ordinal);
        Assert.DoesNotContain(usuario, cuerpo, StringComparison.Ordinal);
        Assert.DoesNotContain("denied", cuerpo, StringComparison.OrdinalIgnoreCase);
        var linea = Assert.Single(fabrica.Registro.Lineas, l => l.Nivel == Microsoft.Extensions.Logging.LogLevel.Error && l.Excepcion is MySqlException);
        Assert.Contains("inv_movimiento", linea.Excepcion!.Message, StringComparison.Ordinal);
    }
}
