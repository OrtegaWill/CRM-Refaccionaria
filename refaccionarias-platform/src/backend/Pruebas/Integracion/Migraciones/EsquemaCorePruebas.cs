using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Migraciones;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Migraciones;

/// <summary>
/// Los guiones reales de CORE: una base vacía llega a ellos. <c>core/0001</c> deja tres tablas con las convenciones del modelo
/// físico (criterio 7 de IT-004); <c>core/0002</c> agrega las de usuarios y sesión (criterio 2 de IT-005).
/// </summary>
public sealed class EsquemaCorePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string[] Tablas = ["core_empresa", "core_organizacion", "core_sucursal"];

    private static readonly string[] TodasLasTablas =
        [.. new[] { "core_asignacion_rol", "core_empresa", "core_organizacion", "core_permiso", "core_rol", "core_rol_permiso", "core_sesion", "core_sucursal", "core_usuario" }
            .Concat(Plataforma.Pruebas.Integracion.Datos.ModeloContraEsquemaPruebas.TablasDeSqlDirecto).Order(StringComparer.Ordinal)];

    private async Task<string> BaseMigradaAsync()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        var aplicadas = await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync([DeclaracionCore.Declaracion]);
        Assert.Equal(MigracionesDelProducto.Codigos("core"), aplicadas);
        return cadena;
    }

    private static async Task<List<string>> Leer(string cadena, string sql)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(sql, conexion).ExecuteReaderAsync();
        var filas = new List<string>();
        while (await lector.ReadAsync())
        {
            filas.Add(string.Join("|", Enumerable.Range(0, lector.FieldCount).Select(i => Convert.ToString(lector.GetValue(i), System.Globalization.CultureInfo.InvariantCulture))));
        }

        return filas;
    }

    private static async Task EjecutarAsync(string cadena, string sql)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        await new MySqlCommand(sql, conexion).ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task AC_IT004_7_una_base_vacia_llega_a_core_0001_y_repetir_no_cambia_nada()
    {
        var cadena = await BaseMigradaAsync();

        Assert.Equal(
            TodasLasTablas,
            await Leer(cadena, "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name LIKE 'core\\_%' AND table_name <> 'core_migracion' ORDER BY table_name"));
        // La lista sale de la carpeta: una migración nueva no obliga a editar esta prueba. Que nadie cambie una integrada lo vigilan las huellas de CuentasDeCore.
        var enDisco = Directory.GetFiles(Path.Combine(RutaDeMigracionesDelProducto, "core"), "*.sql").Select(Path.GetFileNameWithoutExtension).Order(StringComparer.Ordinal)
            .Select(n => $"{int.Parse(n![..4], System.Globalization.CultureInfo.InvariantCulture)}|{n[5..]}").ToList();
        Assert.True(enDisco.Count >= 12, "No se leyeron las migraciones de CORE.");
        Assert.Equal(enDisco, await Leer(cadena, "SELECT orden, nombre FROM core_migracion ORDER BY orden"));
        Assert.Empty(await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync([DeclaracionCore.Declaracion]));
    }

    [Fact]
    public async Task AC_IT004_7_los_identificadores_son_binary16_y_las_fechas_datetime3_en_las_tres_tablas()
    {
        var cadena = await BaseMigradaAsync();

        var columnas = await Leer(cadena, "SELECT table_name, column_name, column_type FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name IN ('core_organizacion', 'core_empresa', 'core_sucursal')");

        foreach (var tabla in Tablas)
        {
            Assert.Contains($"{tabla}|id|binary(16)", columnas);
            Assert.Contains($"{tabla}|creado_en|datetime(3)", columnas);
            Assert.Contains($"{tabla}|actualizado_en|datetime(3)", columnas);
            Assert.Contains($"{tabla}|creado_por|binary(16)", columnas);
            Assert.Contains($"{tabla}|actualizado_por|binary(16)", columnas);
            Assert.Contains($"{tabla}|dispositivo_id|binary(16)", columnas);
            Assert.Contains($"{tabla}|version|int", columnas);
        }

        Assert.Contains("core_empresa|organizacion_id|binary(16)", columnas);
        Assert.Contains("core_sucursal|empresa_id|binary(16)", columnas);
        Assert.DoesNotContain(columnas, c => c.Contains("char(36)", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task AC_IT004_7_las_llaves_unicas_de_negocio_existen_con_sus_columnas()
    {
        var cadena = await BaseMigradaAsync();

        var unicos = await Leer(cadena, "SELECT table_name, index_name, GROUP_CONCAT(column_name ORDER BY seq_in_index) FROM information_schema.statistics WHERE table_schema = DATABASE() AND non_unique = 0 AND index_name <> 'PRIMARY' GROUP BY table_name, index_name");

        Assert.Contains("core_empresa|uq_core_empresa_organizacion_id_identificador_fiscal|organizacion_id,identificador_fiscal", unicos);
        Assert.Contains("core_sucursal|uq_core_sucursal_empresa_id_codigo|empresa_id,codigo", unicos);
        // core/0020 (T-j, IT-464): el nombre de la organización deja de ser único para que el central guarde clientes con el mismo nombre.
        Assert.DoesNotContain("core_organizacion|uq_core_organizacion_nombre|nombre", unicos);
    }

    [Fact]
    public async Task AC_IT004_7_la_restriccion_de_estado_solo_admite_activa_suspendida_y_baja()
    {
        var cadena = await BaseMigradaAsync();
        await EjecutarAsync(cadena, "INSERT INTO core_organizacion (id, nombre, creado_en) VALUES (UUID_TO_BIN('00000000-0000-7000-8000-000000000001'), 'Org', UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, "INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES (UUID_TO_BIN('00000000-0000-7000-8000-000000000002'), UUID_TO_BIN('00000000-0000-7000-8000-000000000001'), 'Emp', 'X1', 'MXN', 'America/Mexico_City', 1, UTC_TIMESTAMP(3))");

        foreach (var estado in new[] { "activa", "suspendida", "baja" })
        {
            await EjecutarAsync(cadena, $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, estado, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('00000000-0000-7000-8000-000000000002'), '{estado}', 'S', '{estado}', UTC_TIMESTAMP(3))");
        }

        var ex = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, "INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, estado, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('00000000-0000-7000-8000-000000000002'), 'x', 'S', 'cerrada', UTC_TIMESTAMP(3))"));
        Assert.Contains("ck_core_sucursal_estado", ex.Message, StringComparison.Ordinal);
        Assert.Equal(["3"], await Leer(cadena, "SELECT COUNT(*) FROM core_sucursal"));
    }

    [Fact]
    public async Task AC_IT004_7_la_base_rechaza_moneda_en_minusculas_version_cero_y_empresa_sin_organizacion()
    {
        var cadena = await BaseMigradaAsync();
        await EjecutarAsync(cadena, "INSERT INTO core_organizacion (id, nombre, creado_en) VALUES (UUID_TO_BIN('00000000-0000-7000-8000-000000000001'), 'Org', UTC_TIMESTAMP(3))");
        const string Insertar = "INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, version, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{0}'), 'Emp', 'X1', '{1}', 'America/Mexico_City', 1, {2}, UTC_TIMESTAMP(3))";

        var moneda = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, string.Format(System.Globalization.CultureInfo.InvariantCulture, Insertar, "00000000-0000-7000-8000-000000000001", "mxn", 1)));
        var version = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, string.Format(System.Globalization.CultureInfo.InvariantCulture, Insertar, "00000000-0000-7000-8000-000000000001", "MXN", 0)));
        var huerfana = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, string.Format(System.Globalization.CultureInfo.InvariantCulture, Insertar, "00000000-0000-7000-8000-0000000000ff", "MXN", 1)));

        Assert.Contains("ck_core_empresa_moneda", moneda.Message, StringComparison.Ordinal);
        Assert.Contains("ck_core_empresa_version", version.Message, StringComparison.Ordinal);
        Assert.Contains("fk_core_empresa_organizacion_id", huerfana.Message, StringComparison.Ordinal);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_SYN_M4_05_core_0022_rellena_la_empresa_duena_con_la_mas_antigua_y_no_toca_una_organizacion_sin_empresas()
    {
        var cadena = await BaseMigradaAsync();
        await EjecutarAsync(cadena, "INSERT INTO core_organizacion (id, nombre, creado_en) VALUES (UUID_TO_BIN('00000000-0000-7000-8000-000000000001'), 'Org', UTC_TIMESTAMP(3)), (UUID_TO_BIN('00000000-0000-7000-8000-000000000009'), 'Sin empresas', UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, "INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES "
            + "(UUID_TO_BIN('00000000-0000-7000-8000-000000000003'), UUID_TO_BIN('00000000-0000-7000-8000-000000000001'), 'Nueva', 'N1', 'MXN', 'UTC', 1, '2026-02-01 00:00:00.000'), "
            + "(UUID_TO_BIN('00000000-0000-7000-8000-000000000002'), UUID_TO_BIN('00000000-0000-7000-8000-000000000001'), 'Antigua', 'A1', 'MXN', 'UTC', 1, '2026-01-01 00:00:00.000')");
        await EjecutarAsync(cadena, "UPDATE core_organizacion SET empresa_duena_id = NULL");

        var guion = await File.ReadAllTextAsync(Path.Combine(RutaDeMigracionesDelProducto, "core", "0022_organizacion_empresa_duena.sql"));
        var relleno = guion[guion.IndexOf("UPDATE core_organizacion", StringComparison.Ordinal)..];
        await EjecutarAsync(cadena, relleno);
        await EjecutarAsync(cadena, relleno);

        var duenas = await Leer(cadena, "SELECT CONCAT(BIN_TO_UUID(id), '|', COALESCE(BIN_TO_UUID(empresa_duena_id), '-')) FROM core_organizacion ORDER BY nombre");
        Assert.Equal(["00000000-0000-7000-8000-000000000001|00000000-0000-7000-8000-000000000002", "00000000-0000-7000-8000-000000000009|-"], duenas);
    }
}
