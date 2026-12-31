using Microsoft.EntityFrameworkCore;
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
    /// <summary>
    /// Tablas de SPEC-CORE-002 (core/0005) y de SPEC-CORE-003 (core/0017, avisos) que CORE accede con SQL directo y no mapea en el ORM (ADR-014 D2 pide comparar lo que el modelo
    /// mapea). Su esquema lo verifica <c>EsquemaCore002Pruebas</c>, y cada columna se usa en las pruebas de su servicio.
    /// </summary>
    public static readonly string[] TablasDeSqlDirecto =
    [
        "core_bitacora", "core_idempotencia", "core_autorizacion", "core_parametro_definicion", "core_parametro_valor", "core_moneda", "core_forma_pago",
        "core_motivo", "core_division_territorial", "core_serie_folio", "core_modulo", "core_modulo_habilitado", "core_archivo", "core_archivo_vinculo", "core_tarea_ejecucion",
        "core_aviso", "core_aviso_lectura", "core_instalacion_marca",
        // Portal central (core/0024, IT-586): SQL directo; su esquema y uso los cubre PortalAccesoPruebas.
        "core_invitacion", "core_acceso_portal", "core_segundo_factor", "core_codigo_recuperacion", "core_sesion_portal", "core_intento_de_acceso", "core_licencia", "core_licencia_tiempo",
        // Emergencia en el central (core/0027, IT-609): SQL directo; lo cubre SesionDeEmergenciaPruebas.
        "core_credencial_central", "core_sesion_emergencia",
        // Historial de accesos de PC en el central (core/0028, IT-690): SQL directo; lo cubre HistorialDeAccesosPruebas.
        "core_acceso_de_sucursal",
        // Adopción de la sucursal en el central (core/0031, IT-727c): SQL directo; lo cubre AdopcionEnElPortalPruebas.
        "core_adopcion",
    ];

    private static async Task<IReadOnlyList<string>> CompararAsync(EscenarioCore escenario)
    {
        await using var alcance = escenario.Servicios.CreateAsyncScope();
        var contexto = alcance.ServiceProvider.GetRequiredService<CoreContexto>();
        await using var conexion = new MySqlConnection(escenario.Cadena);
        await conexion.OpenAsync();
        return await ComparadorModeloEsquema.CompararAsync(contexto, conexion, "core_", ["core_migracion", .. TablasDeSqlDirecto]);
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
        await EjecutarAsync(escenario, "ALTER TABLE core_permiso DROP INDEX uq_core_permiso_codigo");

        var diferencias = await CompararAsync(escenario);

        Assert.Contains(diferencias, d => d.StartsWith("Índice core_permiso.uq_core_permiso_codigo", StringComparison.Ordinal));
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

    // ---- core/0002 (IT-005, criterio 2): las tablas nuevas y las llaves foráneas de origen de las tablas de IT-004 ----

    [Fact]
    public async Task AC_IT005_2_el_modelo_incluye_las_cuatro_tablas_nuevas_y_las_llaves_foraneas_de_origen()
    {
        using var escenario = await EscenarioCore.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var alcance = escenario.Servicios.CreateAsyncScope();
        var contexto = alcance.ServiceProvider.GetRequiredService<CoreContexto>();

        var tablas = contexto.Model.GetEntityTypes().Select(t => t.GetTableName()).Order(StringComparer.Ordinal).ToList();
        var llaves = contexto.Model.GetEntityTypes().SelectMany(t => t.GetForeignKeys()).Select(f => f.GetConstraintName()).ToHashSet();

        Assert.Equal(["core_asignacion_rol", "core_empresa", "core_organizacion", "core_permiso", "core_rol", "core_rol_permiso", "core_sesion", "core_sucursal", "core_usuario"], tablas);
        foreach (var tabla in new[] { "core_organizacion", "core_empresa", "core_sucursal" })
        {
            Assert.Contains($"fk_{tabla}_creado_por", llaves);
            Assert.Contains($"fk_{tabla}_actualizado_por", llaves);
        }
    }

    [Fact]
    public async Task AC_IT005_2_control_sin_la_llave_foranea_de_origen_de_una_tabla_anterior_hace_fallar_la_comparacion()
    {
        using var escenario = await EscenarioCore.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await EjecutarAsync(escenario, "ALTER TABLE core_empresa DROP FOREIGN KEY fk_core_empresa_creado_por");

        var diferencias = await CompararAsync(escenario);

        Assert.Contains(diferencias, d => d.StartsWith("Llave foránea core_empresa.fk_core_empresa_creado_por", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AC_IT005_2_control_sin_el_indice_de_los_resumenes_de_token_o_con_otro_tipo_hace_fallar_la_comparacion()
    {
        using var escenario = await EscenarioCore.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await EjecutarAsync(escenario, "ALTER TABLE core_sesion DROP INDEX uq_core_sesion_token_acceso_resumen, MODIFY token_renovacion_resumen BINARY(16) NULL");

        var diferencias = await CompararAsync(escenario);

        Assert.Contains(diferencias, d => d.StartsWith("Índice core_sesion.uq_core_sesion_token_acceso_resumen", StringComparison.Ordinal));
        Assert.Contains(diferencias, d => d.StartsWith("Columna core_sesion.token_renovacion_resumen", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AC_IT005_2_control_sin_la_restriccion_de_tokens_de_la_sesion_hace_fallar_la_comparacion()
    {
        using var escenario = await EscenarioCore.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await EjecutarAsync(escenario, "ALTER TABLE core_sesion DROP CHECK ck_core_sesion_tokens");

        var diferencias = await CompararAsync(escenario);

        Assert.Contains(diferencias, d => d.StartsWith("Restricción core_sesion.ck_core_sesion_tokens", StringComparison.Ordinal));
    }
}
