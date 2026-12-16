using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Migraciones;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Datos;
using Plataforma.Sincronizacion.Contratos;
using Plataforma.Sincronizacion.Infraestructura;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// El guion <c>syn/0001</c> (criterio 2 de IT-018): funciona sobre una base vacía y sobre una base en <c>core/0004</c> con datos, deja
/// los tipos de terminal y sus módulos, hace cumplir sus restricciones, y su modelo coincide con el esquema (ADR-014 D2).
/// </summary>
public sealed class EsquemaSincronizacionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly ModuloDeclaracion[] Modulos = [DeclaracionCore.Declaracion, DeclaracionSincronizacion.Declaracion];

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

    /// <summary>Las migraciones de SYN que hay en <c>database/migrations/syn</c>, como <c>syn:NNNN</c> y en orden: la prueba no las enumera a mano.</summary>
    private static List<string> MigracionesDeSyn() =>
        [.. Directory.EnumerateFiles(Path.Combine(RutaDeMigracionesDelProducto, "syn"), "*.sql").Select(f => "syn:" + Path.GetFileName(f)[..4]).Order(StringComparer.Ordinal)];

    private static string RutaSoloCore()
    {
        var destino = Directory.CreateTempSubdirectory("plataforma-solo-core-").FullName;
        Directory.CreateDirectory(Path.Combine(destino, "core"));
        foreach (var guion in Directory.EnumerateFiles(Path.Combine(RutaDeMigracionesDelProducto, "core"), "*.sql"))
        {
            File.Copy(guion, Path.Combine(destino, "core", Path.GetFileName(guion)));
        }

        return destino;
    }

    private async Task<string> BaseMigradaAsync()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        _ = await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync(Modulos);
        return cadena;
    }

    private const string Org = "UUID_TO_BIN('00000000-0000-7000-8000-000000000001')";
    private const string Empresa = "UUID_TO_BIN('00000000-0000-7000-8000-000000000002')";
    private const string Sucursal = "UUID_TO_BIN('00000000-0000-7000-8000-000000000003')";

    private static async Task SembrarCoreAsync(string cadena)
    {
        await EjecutarAsync(cadena, $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES ({Org}, 'Org', UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, $"INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES ({Empresa}, {Org}, 'Emp', 'E1', 'USD', 'UTC', 1, UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Sucursal}, {Empresa}, 'S1', 'Suc', UTC_TIMESTAMP(3))");
    }

    private static string Pc(string nombre, string estado = "pendiente", string tipo = "caja", string extra = "") =>
        $"INSERT INTO syn_dispositivo (id, empresa_id, sucursal_id, nombre, tipo, estado{(extra.Length > 0 ? ", clave_publica, activada_en" : string.Empty)}, creado_en) "
        + $"VALUES (UUID_TO_BIN(UUID()), {Empresa}, {Sucursal}, '{nombre}', '{tipo}', '{estado}'{extra}, UTC_TIMESTAMP(3))";

    [Fact(Timeout = 120_000)]
    public async Task AC_IT018_2_una_base_vacia_llega_a_syn_0001_con_sus_tablas_y_los_tipos_de_terminal_con_sus_modulos()
    {
        var cadena = await BaseMigradaAsync();

        Assert.Equal(
            ["syn_bandeja_contador", "syn_bandeja_entrada", "syn_bandeja_salida", "syn_cambio", "syn_cambio_contador", "syn_codigo_activacion", "syn_codigo_enlace", "syn_conciliacion", "syn_desafio", "syn_desafio_enlace", "syn_dispositivo", "syn_emergencia", "syn_emergencia_local", "syn_emergencia_paso", "syn_enlace", "syn_estado_sucursal", "syn_intento_activacion", "syn_intento_enlace", "syn_linea_base", "syn_linea_base_parte", "syn_migracion", "syn_orden", "syn_orden_recibida", "syn_pc_rechazo", "syn_pc_rechazo_recibido", "syn_revision", "syn_revision_clave", "syn_sucursal_enlace", "syn_tipo_dispositivo", "syn_tipo_dispositivo_modulo", "syn_token_enlace", "syn_version_contador", "syn_version_publicada", "syn_version_publicada_parte", "syn_version_recibida", "syn_version_recibida_parte", "syn_version_sucursal"],
            ["syn_alta_de_pc_clave", "syn_bandeja_contador", "syn_bandeja_entrada", "syn_bandeja_salida", "syn_cambio", "syn_cambio_contador", "syn_codigo_activacion", "syn_codigo_enlace", "syn_conciliacion", "syn_desafio", "syn_desafio_enlace", "syn_dispositivo", "syn_emergencia", "syn_emergencia_local", "syn_emergencia_paso", "syn_enlace", "syn_estado_sucursal", "syn_intento_activacion", "syn_intento_enlace", "syn_linea_base", "syn_linea_base_parte", "syn_migracion", "syn_orden", "syn_orden_recibida", "syn_revision", "syn_revision_clave", "syn_sucursal_enlace", "syn_tipo_dispositivo", "syn_tipo_dispositivo_modulo", "syn_token_enlace", "syn_version_contador", "syn_version_publicada", "syn_version_publicada_parte", "syn_version_recibida", "syn_version_recibida_parte", "syn_version_sucursal"],
            await Leer(cadena, "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name LIKE 'syn\\_%' ORDER BY table_name"));
        Assert.Equal(
            // DEC-095, DEC-124 y DEC-144 (syn/0005): aut en mostrador, caja y almacén; fin en caja; rep (IT-056, syn/0006), crm (IT-060, syn/0007) y fis (IT-073, syn/0008) en caja y mostrador; tal en almacén y caja, y aut, cat y ter en taller (IT-388, syn/0010); rep en taller (IT-581, syn/0016).
            ["administracion|*", "almacen|aut", "almacen|cat", "almacen|com", "almacen|inv", "almacen|tal", "almacen|ter", "caja|aut", "caja|cat", "caja|crm", "caja|fin", "caja|fis", "caja|pos", "caja|rep", "caja|tal", "caja|ter", "caja|ven", "mostrador|aut", "mostrador|cat", "mostrador|crm", "mostrador|fis",
                "mostrador|inv", "mostrador|rep", "mostrador|ter", "mostrador|ven", "taller|aut", "taller|cat", "taller|rep", "taller|tal", "taller|ter"],
            await Leer(cadena, "SELECT t.codigo, m.modulo FROM syn_tipo_dispositivo_modulo m JOIN syn_tipo_dispositivo t ON t.id = m.tipo_id ORDER BY t.codigo, m.modulo"));
        Assert.Equal(["administracion", "almacen", "caja", "mostrador", "taller"], await Leer(cadena, "SELECT codigo FROM syn_tipo_dispositivo ORDER BY codigo"));
        Assert.Equal([MigracionesDeSyn().Count.ToString(System.Globalization.CultureInfo.InvariantCulture)], await Leer(cadena, "SELECT COUNT(*) FROM syn_migracion")); // las que hay en database/migrations/syn
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT018_2_una_base_en_core_0004_con_datos_llega_a_syn_0001_sin_perder_nada_y_repetir_no_aplica_nada()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        _ = await new EjecutorMigraciones(cadena, RutaSoloCore(), new RelojSistema()).EjecutarAsync([DeclaracionCore.Declaracion]);
        await SembrarCoreAsync(cadena);
        var antes = await Leer(cadena, "SELECT (SELECT COUNT(*) FROM core_sucursal), (SELECT COUNT(*) FROM core_permiso), (SELECT COUNT(*) FROM core_rol_permiso)");

        var aplicadas = await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync(Modulos);
        var otraVez = await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync(Modulos);

        Assert.Equal(MigracionesDeSyn(), aplicadas.Select(a => a));
        Assert.Empty(otraVez);
        Assert.Equal(antes, await Leer(cadena, "SELECT (SELECT COUNT(*) FROM core_sucursal), (SELECT COUNT(*) FROM core_permiso), (SELECT COUNT(*) FROM core_rol_permiso)"));
        await EjecutarAsync(cadena, Pc("Caja 1"));
        Assert.Equal(["1"], await Leer(cadena, "SELECT COUNT(*) FROM syn_dispositivo"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT018_2_la_base_hace_cumplir_nombre_unico_por_sucursal_estados_y_llaves()
    {
        var cadena = await BaseMigradaAsync();
        await SembrarCoreAsync(cadena);
        await EjecutarAsync(cadena, Pc("Caja 1"));

        await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, Pc("Caja 1", tipo: "mostrador")));
        await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, Pc("Otra", "inventado")));
        await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, Pc("Otra", tipo: "inventado")));
        await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, Pc("Activa sin clave", "activa", extra: ", NULL, NULL")));
        await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, Pc("Pendiente con clave", "pendiente", extra: ", '{}', UTC_TIMESTAMP(3)")));
        await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena,
            "INSERT INTO syn_dispositivo (id, empresa_id, sucursal_id, nombre, tipo, creado_en) VALUES (UUID_TO_BIN(UUID()), " + Empresa + ", UUID_TO_BIN(UUID()), 'Sin sucursal', 'caja', UTC_TIMESTAMP(3))"));
        await EjecutarAsync(cadena, Pc("Activa", "activa", extra: ", '{\"kty\":\"EC\"}', UTC_TIMESTAMP(3)"));
        Assert.Equal(["2"], await Leer(cadena, "SELECT COUNT(*) FROM syn_dispositivo"));
    }

    // ---- modelo contra esquema ----

    private static async Task<IReadOnlyList<string>> CompararAsync(string cadena, IServiceProvider servicios)
    {
        await using var alcance = servicios.CreateAsyncScope();
        var contexto = alcance.ServiceProvider.GetRequiredService<SincronizacionContexto>();
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        return await ComparadorModeloEsquema.CompararAsync(contexto, conexion, "syn_", "syn_migracion", "syn_bandeja_contador", "syn_bandeja_salida",
            "syn_enlace", "syn_sucursal_enlace", "syn_codigo_enlace", "syn_desafio_enlace", "syn_intento_enlace", "syn_token_enlace",
            "syn_bandeja_entrada", "syn_estado_sucursal", "syn_revision", "syn_revision_clave", "syn_linea_base", "syn_linea_base_parte", "syn_conciliacion",
            "syn_version_contador", "syn_version_publicada", "syn_version_publicada_parte", "syn_version_recibida", "syn_version_recibida_parte", "syn_version_sucursal",
            "syn_cambio_contador", "syn_cambio", "syn_orden", "syn_orden_recibida", "syn_emergencia", "syn_emergencia_local", "syn_emergencia_paso",
            "syn_pc_rechazo", "syn_pc_rechazo_recibido"); // las del enlace (IT-406, IT-411, IT-419), la línea base y la conciliación (IT-430), los cambios y órdenes (IT-584), la emergencia (IT-597, IT-683) y los rechazos de PC (IT-695) van con SQL directo, sin modelo
            "syn_cambio_contador", "syn_cambio", "syn_orden", "syn_orden_recibida", "syn_emergencia", "syn_emergencia_local", "syn_emergencia_paso", "syn_alta_de_pc_clave"); // la clave del alta de PC (0026), las del enlace (IT-406, IT-411, IT-419), la línea base y la conciliación (IT-430), los cambios y órdenes (IT-584) y la emergencia (IT-597, IT-683) van con SQL directo, sin modelo
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT018_2_el_modelo_de_SYN_coincide_con_el_esquema_de_los_guiones()
    {
        using var escenario = await EscenarioCore.CrearAsync(MySql, RutaDeMigracionesDelProducto);

        var diferencias = await CompararAsync(escenario.Cadena, escenario.Servicios);

        Assert.True(diferencias.Count == 0, string.Join(Environment.NewLine, diferencias));
    }

    [Theory(Timeout = 120_000)]
    [InlineData("ALTER TABLE syn_dispositivo MODIFY nombre VARCHAR(80) NOT NULL", "Columna syn_dispositivo.nombre")]
    [InlineData("ALTER TABLE syn_dispositivo DROP FOREIGN KEY fk_syn_dispositivo_sucursal_id", "Llave foránea syn_dispositivo.fk_syn_dispositivo_sucursal_id")]
    [InlineData("ALTER TABLE syn_dispositivo DROP CHECK ck_syn_dispositivo_estado", "Restricción syn_dispositivo.ck_syn_dispositivo_estado")]
    [InlineData("ALTER TABLE syn_desafio DROP INDEX ix_syn_desafio_vence_en", "Índice syn_desafio.ix_syn_desafio_vence_en")]
    [InlineData("ALTER TABLE syn_desafio ADD COLUMN nota VARCHAR(20) NULL", "Columna syn_desafio.nota")]
    [InlineData("CREATE TABLE syn_suelta (id BINARY(16) NOT NULL PRIMARY KEY)", "Tabla syn_suelta")]
    public async Task AC_IT018_2_control_una_diferencia_entre_la_base_y_el_modelo_hace_fallar_la_comparacion(string cambio, string esperado)
    {
        using var escenario = await EscenarioCore.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await EjecutarAsync(escenario.Cadena, cambio);

        var diferencias = await CompararAsync(escenario.Cadena, escenario.Servicios);

        Assert.Contains(diferencias, d => d.StartsWith(esperado, StringComparison.Ordinal));
    }

    /// <summary>Las migraciones del producto sin la última de SYN: la versión anterior a <c>syn/0004</c>.</summary>
    private static string RutaHastaSyn0003()
    {
        var destino = Directory.CreateTempSubdirectory("plataforma-syn-0003-").FullName;
        foreach (var modulo in new[] { "core", "syn" })
        {
            Directory.CreateDirectory(Path.Combine(destino, modulo));
            foreach (var guion in Directory.EnumerateFiles(Path.Combine(RutaDeMigracionesDelProducto, modulo), "*.sql").Where(g => modulo != "syn" || string.CompareOrdinal(Path.GetFileName(g), "0004") < 0))
            {
                File.Copy(guion, Path.Combine(destino, modulo, Path.GetFileName(guion)));
            }
        }

        return destino;
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_IT036_2_syn_0004_agrega_operacion_id_obligatorio_y_cada_evento_anterior_queda_como_su_propia_operacion()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        var carpeta = RutaHastaSyn0003();
        try
        {
            _ = await new EjecutorMigraciones(cadena, carpeta, new RelojSistema()).EjecutarAsync(Modulos);
            await SembrarCoreAsync(cadena);
            const string Evento = "INSERT INTO syn_bandeja_salida (id, empresa_id, sucursal_id, secuencia, tipo, version_tipo, cuerpo, ocurrio_en) VALUES ";
            await EjecutarAsync(cadena, Evento + $"(UUID_TO_BIN('00000000-0000-7000-8000-0000000e0001'), {Empresa}, {Sucursal}, 1, 'prueba.evento.viejo', 1, '{{}}', UTC_TIMESTAMP(3)), "
                + $"(UUID_TO_BIN('00000000-0000-7000-8000-0000000e0002'), {Empresa}, {Sucursal}, 2, 'prueba.evento.viejo', 1, '{{}}', UTC_TIMESTAMP(3))");

            var aplicadas = await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync(Modulos);

            // Se aplican syn/0004 y las que haya después de ella en la carpeta (por ejemplo syn/0005, que solo siembra módulos por tipo de PC).
            Assert.Equal(MigracionesDeSyn().Where(m => string.CompareOrdinal(m, "syn:0003") > 0), aplicadas.Select(a => a));
            Assert.Contains("syn:0004", aplicadas);
            Assert.Equal(["2"], await Leer(cadena, "SELECT COUNT(*) FROM syn_bandeja_salida WHERE operacion_id = id"));
            Assert.Equal(["NO|binary(16)"], await Leer(cadena, "SELECT is_nullable, column_type FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = 'syn_bandeja_salida' AND column_name = 'operacion_id'"));
            var sinOperacion = await Assert.ThrowsAsync<MySqlException>(() =>
                EjecutarAsync(cadena, Evento + $"(UUID_TO_BIN(UUID()), {Empresa}, {Sucursal}, 3, 'prueba.evento.nuevo', 1, '{{}}', UTC_TIMESTAMP(3))"));
            Assert.Equal(MySqlErrorCode.NoDefaultForField, sinOperacion.ErrorCode);
        }
        finally
        {
            // La copia de las migraciones es temporal: no se deja en el disco de quien corre la prueba.
            Directory.Delete(carpeta, true);
        }
    }
}
