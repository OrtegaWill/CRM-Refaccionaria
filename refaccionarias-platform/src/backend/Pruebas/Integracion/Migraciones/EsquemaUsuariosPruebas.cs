using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Migraciones;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Migraciones;

/// <summary>
/// El guion real <c>core/0002</c> (criterio 2 de IT-005): una base que ya estaba en <c>core/0001</c> llega al esquema
/// nuevo, con las llaves foráneas de origen de las tablas anteriores, y la base rechaza lo que las reglas prohíben.
/// </summary>
public sealed class EsquemaUsuariosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Usuario = "UUID_TO_BIN('00000000-0000-7000-8000-000000000011')";
    private const string Organizacion = "UUID_TO_BIN('00000000-0000-7000-8000-000000000001')";

    private async Task<string> BaseMigradaAsync()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        var aplicadas = await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync([DeclaracionCore.Declaracion]);
        Assert.Equal(["core:0001", "core:0002", "core:0003", "core:0004", "core:0005", "core:0006", "core:0007", "core:0008", "core:0009"], aplicadas);
        await EjecutarAsync(cadena, $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES ({Organizacion}, 'Org', UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, $"INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, creado_en) VALUES ({Usuario}, {Organizacion}, 'Ana', 'Ana', 'x', UTC_TIMESTAMP(3))");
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
    public async Task AC_IT005_2_las_tablas_de_it004_tienen_llave_foranea_de_creado_por_y_actualizado_por_a_core_usuario()
    {
        var cadena = await BaseMigradaAsync();

        var llaves = await Leer(cadena, "SELECT table_name, constraint_name, column_name FROM information_schema.key_column_usage WHERE table_schema = DATABASE() AND referenced_table_name = 'core_usuario' AND (column_name = 'creado_por' OR column_name = 'actualizado_por')");

        foreach (var tabla in new[] { "core_organizacion", "core_empresa", "core_sucursal", "core_usuario", "core_rol", "core_asignacion_rol", "core_sesion" })
        {
            Assert.Contains($"{tabla}|fk_{tabla}_creado_por|creado_por", llaves);
            Assert.Contains($"{tabla}|fk_{tabla}_actualizado_por|actualizado_por", llaves);
        }

        Assert.DoesNotContain(llaves, l => l.Contains("dispositivo_id", StringComparison.Ordinal));
        Assert.Empty(await Leer(cadena, "SELECT column_name FROM information_schema.key_column_usage WHERE table_schema = DATABASE() AND column_name = 'dispositivo_id' AND referenced_table_name IS NOT NULL"));
    }

    [Fact]
    public async Task AC_IT005_2_la_base_rechaza_un_origen_que_no_es_un_usuario_que_existe()
    {
        var cadena = await BaseMigradaAsync();

        var ex = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, "INSERT INTO core_organizacion (id, nombre, creado_en, creado_por) VALUES (UUID_TO_BIN(UUID()), 'Otra', UTC_TIMESTAMP(3), UUID_TO_BIN('00000000-0000-7000-8000-0000000000ff'))"));
        Assert.Contains("fk_core_organizacion_creado_por", ex.Message, StringComparison.Ordinal);

        await EjecutarAsync(cadena, $"INSERT INTO core_organizacion (id, nombre, creado_en, creado_por, actualizado_por) VALUES (UUID_TO_BIN(UUID()), 'Otra', UTC_TIMESTAMP(3), {Usuario}, {Usuario})");
        Assert.Equal(["2"], await Leer(cadena, "SELECT COUNT(*) FROM core_organizacion"));
    }

    [Fact]
    public async Task AC_IT005_2_la_base_rechaza_un_nombre_de_acceso_repetido_con_otras_mayusculas_y_un_estado_o_alcance_invalido()
    {
        var cadena = await BaseMigradaAsync();

        var repetido = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, $"INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, creado_en) VALUES (UUID_TO_BIN(UUID()), {Organizacion}, 'ANA', 'Otra', 'x', UTC_TIMESTAMP(3))"));
        var estado = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, $"INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, estado, creado_en) VALUES (UUID_TO_BIN(UUID()), {Organizacion}, 'beto', 'Beto', 'x', 'otro', UTC_TIMESTAMP(3))"));
        var intentos = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, $"INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, intentos_fallidos, creado_en) VALUES (UUID_TO_BIN(UUID()), {Organizacion}, 'beto', 'Beto', 'x', -1, UTC_TIMESTAMP(3))"));

        Assert.Contains("uq_core_usuario_organizacion_id_nombre_acceso", repetido.Message, StringComparison.Ordinal);
        Assert.Contains("ck_core_usuario_estado", estado.Message, StringComparison.Ordinal);
        Assert.Contains("ck_core_usuario_intentos_fallidos", intentos.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AC_IT005_2_una_sesion_activa_exige_tokens_y_una_cerrada_o_rechazada_no_puede_conservarlos()
    {
        var cadena = await BaseMigradaAsync();
        var tokens = "UNHEX(REPEAT('ab', 32))";

        // Activa sin resumen de renovación: rechazada por la base.
        var sinToken = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, $"INSERT INTO core_sesion (id, usuario_id, estado, token_acceso_resumen, creado_en) VALUES (UUID_TO_BIN(UUID()), {Usuario}, 'activa', {tokens}, UTC_TIMESTAMP(3))"));
        Assert.Contains("ck_core_sesion_tokens", sinToken.Message, StringComparison.Ordinal);

        // Rechazada con un resumen: la base no deja guardar tokens de un intento fallido.
        var conToken = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, $"INSERT INTO core_sesion (id, estado, motivo, token_acceso_resumen, creado_en) VALUES (UUID_TO_BIN(UUID()), 'rechazada', 'credenciales', {tokens}, UTC_TIMESTAMP(3))"));
        Assert.Contains("ck_core_sesion_tokens", conToken.Message, StringComparison.Ordinal);

        // Rechazada sin motivo: tampoco.
        var sinMotivo = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, "INSERT INTO core_sesion (id, estado, creado_en) VALUES (UUID_TO_BIN(UUID()), 'rechazada', UTC_TIMESTAMP(3))"));
        Assert.Contains("ck_core_sesion_tokens", sinMotivo.Message, StringComparison.Ordinal);

        await EjecutarAsync(cadena, "INSERT INTO core_sesion (id, estado, motivo, creado_en) VALUES (UUID_TO_BIN(UUID()), 'rechazada', 'credenciales', UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, "INSERT INTO core_sesion (id, estado, motivo, creado_en) VALUES (UUID_TO_BIN(UUID()), 'rechazada', 'credenciales', UTC_TIMESTAMP(3))");
        Assert.Equal(["2"], await Leer(cadena, "SELECT COUNT(*) FROM core_sesion"));

        // El resumen es de 32 bytes y el de acceso no se repite entre sesiones.
        Assert.Equal(["binary(32)"], await Leer(cadena, "SELECT column_type FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = 'core_sesion' AND column_name = 'token_acceso_resumen'"));
        Assert.Contains("uq_core_sesion_token_acceso_resumen", string.Join(",", await Leer(cadena, "SELECT index_name FROM information_schema.statistics WHERE table_schema = DATABASE() AND table_name = 'core_sesion' AND non_unique = 0")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AC_IT005_2_la_base_no_permite_borrar_un_usuario_con_asignaciones_ni_una_sesion_sin_usuario_existente()
    {
        var cadena = await BaseMigradaAsync();
        await EjecutarAsync(cadena, $"INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES (UUID_TO_BIN('00000000-0000-7000-8000-000000000002'), {Organizacion}, 'Emp', 'E1', 'USD', 'UTC', 1, UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, "INSERT INTO core_rol (id, empresa_id, nombre, creado_en) VALUES (UUID_TO_BIN('00000000-0000-7000-8000-000000000003'), UUID_TO_BIN('00000000-0000-7000-8000-000000000002'), 'Rol', UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, $"INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES (UUID_TO_BIN(UUID()), {Usuario}, UUID_TO_BIN('00000000-0000-7000-8000-000000000003'), 'organizacion', {Organizacion}, UTC_TIMESTAMP(3))");

        await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, $"DELETE FROM core_usuario WHERE id = {Usuario}"));
        await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, "DELETE FROM core_rol"));
        var alcance = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, $"INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES (UUID_TO_BIN(UUID()), {Usuario}, UUID_TO_BIN('00000000-0000-7000-8000-000000000003'), 'planeta', {Organizacion}, UTC_TIMESTAMP(3))"));
        Assert.Contains("ck_core_asignacion_rol_tipo_alcance", alcance.Message, StringComparison.Ordinal);
        var repetida = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, $"INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES (UUID_TO_BIN(UUID()), {Usuario}, UUID_TO_BIN('00000000-0000-7000-8000-000000000003'), 'organizacion', {Organizacion}, UTC_TIMESTAMP(3))"));
        Assert.Contains("uq_core_asignacion_rol_alcance", repetida.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AC_IT005_2_una_base_en_core_0001_con_datos_y_creado_por_nulo_llega_a_core_0002_sin_error()
    {
        // m4: las llaves foráneas nuevas deben poder crearse sobre filas que ya existen, siempre que su origen sea nulo.
        var cadena = await MySql.CrearBaseVaciaAsync();
        var soloPrimera = Directory.CreateTempSubdirectory("plataforma-core-0001-").FullName;
        Directory.CreateDirectory(Path.Combine(soloPrimera, "core"));
        File.Copy(
            Directory.EnumerateFiles(Path.Combine(RutaDeMigracionesDelProducto, "core"), "0001_*.sql").Single(),
            Path.Combine(soloPrimera, "core", Path.GetFileName(Directory.EnumerateFiles(Path.Combine(RutaDeMigracionesDelProducto, "core"), "0001_*.sql").Single())));
        Assert.Equal(["core:0001"], await new EjecutorMigraciones(cadena, soloPrimera, new RelojSistema()).EjecutarAsync([DeclaracionCore.Declaracion]));
        await EjecutarAsync(cadena, $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES ({Organizacion}, 'Org', UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, $"INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES (UUID_TO_BIN('00000000-0000-7000-8000-000000000002'), {Organizacion}, 'Emp', 'E1', 'USD', 'UTC', 1, UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, "INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES (UUID_TO_BIN('00000000-0000-7000-8000-000000000004'), UUID_TO_BIN('00000000-0000-7000-8000-000000000002'), 'S1', 'Sucursal', UTC_TIMESTAMP(3))");

        var aplicadas = await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync([DeclaracionCore.Declaracion]);

        Assert.Equal(["core:0002", "core:0003", "core:0004", "core:0005", "core:0006", "core:0007", "core:0008", "core:0009"], aplicadas);
        Assert.Equal(["1|1|1"], await Leer(cadena, "SELECT (SELECT COUNT(*) FROM core_organizacion), (SELECT COUNT(*) FROM core_empresa), (SELECT COUNT(*) FROM core_sucursal)"));
        Assert.Equal(["6"], await Leer(cadena, "SELECT COUNT(*) FROM information_schema.table_constraints WHERE table_schema = DATABASE() AND constraint_type = 'FOREIGN KEY' AND constraint_name REGEXP '^fk_core_(organizacion|empresa|sucursal)_(creado|actualizado)_por$'"));
    }
}
