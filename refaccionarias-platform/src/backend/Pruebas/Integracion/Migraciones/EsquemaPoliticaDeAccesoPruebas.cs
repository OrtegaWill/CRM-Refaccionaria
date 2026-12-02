using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Migraciones;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Migraciones;

/// <summary>
/// El guion real <c>core/0004</c> (criterio 6 de IT-015): las columnas de la política de acceso y la empresa de origen del usuario.
/// Una base vacía y una base que estaba en <c>core/0003</c>, con datos, llegan al esquema nuevo con la empresa de origen rellenada.
/// </summary>
public sealed class EsquemaPoliticaDeAccesoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Org = "UUID_TO_BIN('00000000-0000-7000-8000-000000000001')";
    private const string EmpresaUno = "UUID_TO_BIN('00000000-0000-7000-8000-000000000002')";
    private const string EmpresaDos = "UUID_TO_BIN('00000000-0000-7000-8000-000000000003')";
    private const string RolUno = "UUID_TO_BIN('00000000-0000-7000-8000-0000000000a1')";
    private const string RolDos = "UUID_TO_BIN('00000000-0000-7000-8000-0000000000a2')";
    private const string RolSemilla = "UUID_TO_BIN('00000000-0000-7000-8000-0000000000a3')";

    private static string Id(int n) => $"UUID_TO_BIN('00000000-0000-7000-8000-0000000001{n:00}')";

    private static async Task<List<string>> Leer(string cadena, string sql)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(sql, conexion).ExecuteReaderAsync();
        var filas = new List<string>();
        while (await lector.ReadAsync())
        {
            filas.Add(string.Join("|", Enumerable.Range(0, lector.FieldCount).Select(i => lector.IsDBNull(i) ? "NULL" : Convert.ToString(lector.GetValue(i), System.Globalization.CultureInfo.InvariantCulture))));
        }

        return filas;
    }

    private static async Task EjecutarAsync(string cadena, string sql)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        await new MySqlCommand(sql, conexion).ExecuteNonQueryAsync();
    }

    private static string RutaHasta(int ultimo)
    {
        var destino = Directory.CreateTempSubdirectory("plataforma-core-hasta-").FullName;
        Directory.CreateDirectory(Path.Combine(destino, "core"));
        foreach (var guion in Directory.EnumerateFiles(Path.Combine(RutaDeMigracionesDelProducto, "core"), "*.sql").Where(g => int.Parse(Path.GetFileName(g)[..4], System.Globalization.CultureInfo.InvariantCulture) <= ultimo))
        {
            File.Copy(guion, Path.Combine(destino, "core", Path.GetFileName(guion)));
        }

        return destino;
    }

    [Fact]
    public async Task AC_IT015_6_una_base_vacia_llega_a_core_0004_con_las_columnas_su_llave_foranea_y_sus_valores_por_omision()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();

        var aplicadas = await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync([DeclaracionCore.Declaracion]);

        Assert.Equal(["core:0001", "core:0002", "core:0003", "core:0004", "core:0005", "core:0006", "core:0007", "core:0008", "core:0009"], aplicadas);
        Assert.Equal(
            [
                "bloqueado_por_intentos|tinyint(1)|NO|0",
                "bloqueos_del_dia|int|NO|0",
                "contrasena_temporal_vence_en|datetime(3)|YES|NULL",
                "dia_de_bloqueos|date|YES|NULL",
                "empresa_origen_id|binary(16)|YES|NULL",
                "resumen_contrasena_anterior|varchar(255)|YES|NULL",
            ],
            await Leer(
                cadena,
                "SELECT column_name, column_type, is_nullable, column_default FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = 'core_usuario' "
                + "AND column_name IN ('bloqueado_por_intentos','bloqueos_del_dia','contrasena_temporal_vence_en','dia_de_bloqueos','empresa_origen_id','resumen_contrasena_anterior') ORDER BY column_name"));
        Assert.Equal(
            ["fk_core_usuario_empresa_origen_id|core_empresa"],
            await Leer(cadena, "SELECT constraint_name, referenced_table_name FROM information_schema.referential_constraints WHERE constraint_schema = DATABASE() AND constraint_name = 'fk_core_usuario_empresa_origen_id'"));
        Assert.Equal(["1"], await Leer(cadena, "SELECT COUNT(*) FROM information_schema.statistics WHERE table_schema = DATABASE() AND index_name = 'ix_core_usuario_empresa_origen_id'"));
        Assert.Empty(await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync([DeclaracionCore.Declaracion]));
    }

    [Fact]
    public async Task AC_IT015_6_la_base_rechaza_una_empresa_de_origen_que_no_existe_y_un_contador_negativo()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync([DeclaracionCore.Declaracion]);
        await EjecutarAsync(cadena, $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES ({Org}, 'Org', UTC_TIMESTAMP(3))");

        var sinEmpresa = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(
            cadena,
            $"INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, empresa_origen_id, creado_en) VALUES ({Id(1)}, {Org}, 'a', 'A', 'x', UUID_TO_BIN(UUID()), UTC_TIMESTAMP(3))"));
        var negativo = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(
            cadena,
            $"INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, bloqueos_del_dia, creado_en) VALUES ({Id(2)}, {Org}, 'b', 'B', 'x', -1, UTC_TIMESTAMP(3))"));
        var marca = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(
            cadena,
            $"INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, bloqueado_por_intentos, creado_en) VALUES ({Id(3)}, {Org}, 'c', 'C', 'x', 2, UTC_TIMESTAMP(3))"));

        Assert.Contains("fk_core_usuario_empresa_origen_id", sinEmpresa.Message, StringComparison.Ordinal);
        Assert.Contains("ck_core_usuario_bloqueos_del_dia", negativo.Message, StringComparison.Ordinal);
        Assert.Contains("ck_core_usuario_bloqueado_por_intentos", marca.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AC_IT015_6_una_base_en_core_0003_con_datos_llega_a_core_0004_y_rellena_la_empresa_de_origen()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        var hastaLaTres = RutaHasta(3);
        Assert.Equal(["core:0001", "core:0002", "core:0003"], await new EjecutorMigraciones(cadena, hastaLaTres, new RelojSistema()).EjecutarAsync([DeclaracionCore.Declaracion]));
        await EjecutarAsync(cadena, $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES ({Org}, 'Org', UTC_TIMESTAMP(3))");
        await EjecutarAsync(
            cadena,
            "INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES "
            + $"({EmpresaUno}, {Org}, 'Uno', 'E1', 'USD', 'UTC', 1, UTC_TIMESTAMP(3)), ({EmpresaDos}, {Org}, 'Dos', 'E2', 'USD', 'UTC', 1, UTC_TIMESTAMP(3))");
        await EjecutarAsync(
            cadena,
            "INSERT INTO core_rol (id, empresa_id, nombre, es_semilla, creado_en) VALUES "
            + $"({RolUno}, {EmpresaUno}, 'Rol uno', 0, UTC_TIMESTAMP(3)), ({RolDos}, {EmpresaDos}, 'Rol dos', 0, UTC_TIMESTAMP(3))");
        // Los usuarios:
        //  1: con dos asignaciones; la primera (por fecha) es de un rol de la empresa dos.
        //  2: sin asignaciones, creado por el 1.
        //  3: sin asignaciones y sin creador (sembrado por el sistema).
        //  4: sin asignaciones, creado por el 3, que tampoco tiene nada.
        //  5: con una asignación a un rol de la empresa uno y creado por el 1: manda su propia asignación.
        await EjecutarAsync(cadena, $"INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, creado_en) VALUES ({Id(1)}, {Org}, 'u1', 'U1', 'x', UTC_TIMESTAMP(3)), ({Id(3)}, {Org}, 'u3', 'U3', 'x', UTC_TIMESTAMP(3))");
        await EjecutarAsync(
            cadena,
            "INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, creado_por, creado_en) VALUES "
            + $"({Id(2)}, {Org}, 'u2', 'U2', 'x', {Id(1)}, UTC_TIMESTAMP(3)), ({Id(4)}, {Org}, 'u4', 'U4', 'x', {Id(3)}, UTC_TIMESTAMP(3)), ({Id(5)}, {Org}, 'u5', 'U5', 'x', {Id(1)}, UTC_TIMESTAMP(3))");
        await EjecutarAsync(
            cadena,
            "INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES "
            + $"({Id(11)}, {Id(1)}, {RolDos}, 'empresa', {EmpresaDos}, '2026-01-01 00:00:01.000'), "
            + $"({Id(12)}, {Id(1)}, {RolUno}, 'empresa', {EmpresaUno}, '2026-01-01 00:00:02.000'), "
            + $"({Id(13)}, {Id(5)}, {RolUno}, 'empresa', {EmpresaUno}, '2026-01-01 00:00:03.000')");
        var antes = await Leer(cadena, "SELECT nombre_acceso, nombre, resumen_contrasena, estado, version FROM core_usuario ORDER BY nombre_acceso");

        var aplicadas = await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync([DeclaracionCore.Declaracion]);

        Assert.Equal(["core:0004", "core:0005", "core:0006", "core:0007", "core:0008", "core:0009"], aplicadas);
        Assert.Equal(
            [
                "u1|00000000-0000-7000-8000-000000000003",
                "u2|00000000-0000-7000-8000-000000000003",
                "u3|NULL",
                "u4|NULL",
                "u5|00000000-0000-7000-8000-000000000002",
            ],
            await Leer(cadena, "SELECT nombre_acceso, BIN_TO_UUID(empresa_origen_id) FROM core_usuario ORDER BY nombre_acceso"));
        // Nada de lo anterior cambió y los contadores nuevos nacen en cero.
        Assert.Equal(antes, await Leer(cadena, "SELECT nombre_acceso, nombre, resumen_contrasena, estado, version FROM core_usuario ORDER BY nombre_acceso"));
        Assert.Equal(["5|0|0|0"], await Leer(cadena, "SELECT COUNT(*), SUM(bloqueos_del_dia), SUM(bloqueado_por_intentos), SUM(resumen_contrasena_anterior IS NOT NULL) FROM core_usuario"));
        Assert.Equal(["3"], await Leer(cadena, "SELECT COUNT(*) FROM core_asignacion_rol"));
    }

    [Fact]
    public async Task AC_IT015_6_un_rol_semilla_no_aporta_empresa_de_origen()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        Assert.Equal(["core:0001", "core:0002", "core:0003"], await new EjecutorMigraciones(cadena, RutaHasta(3), new RelojSistema()).EjecutarAsync([DeclaracionCore.Declaracion]));
        await EjecutarAsync(cadena, $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES ({Org}, 'Org', UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, $"INSERT INTO core_rol (id, empresa_id, nombre, es_semilla, creado_en) VALUES ({RolSemilla}, NULL, 'Semilla de prueba', 1, UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, $"INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, creado_en) VALUES ({Id(1)}, {Org}, 'u1', 'U1', 'x', UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, $"INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES ({Id(11)}, {Id(1)}, {RolSemilla}, 'organizacion', {Org}, UTC_TIMESTAMP(3))");

        await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync([DeclaracionCore.Declaracion]);

        Assert.Equal(["NULL"], await Leer(cadena, "SELECT BIN_TO_UUID(empresa_origen_id) FROM core_usuario"));
    }
}
