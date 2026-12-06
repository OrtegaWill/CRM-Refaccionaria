using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Migraciones;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Migraciones;

/// <summary>
/// El guion real <c>core/0003</c> (criterio 2 de IT-011): permisos, permisos de un rol y roles semilla. Una base vacía y una base que
/// ya estaba en <c>core/0002</c>, con datos, llegan al esquema nuevo; el modelo coincide con el esquema (ver
/// <c>ModeloContraEsquemaPruebas</c>) y la base rechaza lo que las reglas prohíben.
/// </summary>
public sealed class EsquemaPermisosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Org = "UUID_TO_BIN('00000000-0000-7000-8000-000000000001')";
    private const string Empresa = "UUID_TO_BIN('00000000-0000-7000-8000-000000000002')";
    private const string Usuario = "UUID_TO_BIN('00000000-0000-7000-8000-000000000011')";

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

    private static async Task<MySqlException> RechazoAsync(string cadena, string sql) =>
        await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, sql));

    [Fact]
    public async Task AC_IT011_2_una_base_vacia_llega_a_core_0003_con_sus_dos_tablas_nuevas_y_repetir_no_cambia_nada()
    {
        var cadena = await BaseMigradaAsync();

        Assert.Equal(["core_permiso", "core_rol_permiso"], await Leer(cadena, "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name IN ('core_permiso', 'core_rol_permiso') ORDER BY table_name"));
        Assert.Equal(["3|permisos_y_roles_semilla"], await Leer(cadena, "SELECT orden, nombre FROM core_migracion WHERE orden = 3"));
        Assert.Empty(await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync([DeclaracionCore.Declaracion]));
        Assert.Equal(["limite|decimal(14,4)|YES"], await Leer(cadena, "SELECT column_name, column_type, is_nullable FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = 'core_rol_permiso' AND column_name = 'limite'"));
    }

    [Fact]
    public async Task AC_IT011_2_los_permisos_de_la_migracion_son_exactamente_los_que_declara_el_modulo_core()
    {
        var cadena = await BaseMigradaAsync();

        var enBase = await Leer(cadena, "SELECT codigo FROM core_permiso WHERE modulo = 'core' ORDER BY codigo");

        Assert.Equal(DeclaracionCore.Declaracion.Permisos.Select(p => p.Codigo).Order(StringComparer.Ordinal), enBase);
        Assert.Equal(
            [
                "core.bitacora.consultar", "core.folio.administrar", "core.modulo.habilitar", "core.parametro.editar", "core.respaldo.consultar",
                "core.rol.administrar", "core.sucursal.administrar", "core.usuario.administrar",
            ],
            enBase);
        Assert.Equal(["0"], await Leer(cadena, "SELECT COUNT(*) FROM core_permiso WHERE admite_limite <> 0"));
    }

    [Fact]
    public async Task AC_IT011_2_el_rol_semilla_administrador_de_empresa_viene_sin_empresa_con_los_tres_permisos_y_sin_limite()
    {
        var cadena = await BaseMigradaAsync();

        // Desde core/0012 (IT-053) la base trae además los roles de origen; aquí se comprueba el administrador y que todos sean semilla sin empresa.
        Assert.Equal(["Administrador de empresa|1|sin-empresa"], await Leer(cadena, "SELECT nombre, es_semilla + 0, IF(empresa_id IS NULL, 'sin-empresa', 'con-empresa') FROM core_rol WHERE nombre = 'Administrador de empresa'"));
        Assert.Equal(["12"], await Leer(cadena, "SELECT COUNT(*) FROM core_rol WHERE es_semilla = 1 AND empresa_id IS NULL")); // + los tres de core/0016 (IT-388)
        Assert.Equal(
            [
                "core.bitacora.consultar|sin-limite", "core.folio.administrar|sin-limite", "core.modulo.habilitar|sin-limite", "core.parametro.editar|sin-limite",
                "core.respaldo.consultar|sin-limite", "core.rol.administrar|sin-limite", "core.sucursal.administrar|sin-limite", "core.usuario.administrar|sin-limite",
            ],
            await Leer(cadena, "SELECT p.codigo, IF(rp.limite IS NULL, 'sin-limite', 'con-limite') FROM core_rol_permiso rp JOIN core_permiso p ON p.id = rp.permiso_id JOIN core_rol r ON r.id = rp.rol_id WHERE r.es_semilla = 1 AND r.nombre = 'Administrador de empresa' ORDER BY p.codigo"));
    }

    [Fact]
    public async Task AC_IT011_2_los_identificadores_de_los_datos_de_referencia_son_fijos_y_con_forma_de_uuid_v7()
    {
        var cadena = await BaseMigradaAsync();

        var ids = await Leer(cadena, "SELECT BIN_TO_UUID(id) FROM core_permiso UNION ALL SELECT BIN_TO_UUID(id) FROM core_rol UNION ALL SELECT BIN_TO_UUID(id) FROM core_rol_permiso");

        Assert.Equal(28, ids.Count); // 8 permisos, los 12 roles semilla (core/0003, core/0012 y core/0016) y 8 concesiones
        Assert.All(ids, id => Assert.Matches("^00000000-0000-7000-8000-0000000[0-9a-f]{5}$", id));
        Assert.Equal(ids.Count, ids.Distinct().Count());
        var otraBase = await BaseMigradaAsync();
        Assert.Equal(ids, await Leer(otraBase, "SELECT BIN_TO_UUID(id) FROM core_permiso UNION ALL SELECT BIN_TO_UUID(id) FROM core_rol UNION ALL SELECT BIN_TO_UUID(id) FROM core_rol_permiso"));
    }

    [Fact]
    public async Task AC_IT011_2_la_base_exige_que_un_rol_sea_semilla_si_y_solo_si_no_tiene_empresa()
    {
        var cadena = await BaseMigradaAsync();
        await EjecutarAsync(cadena, $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES ({Org}, 'Org', UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, $"INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES ({Empresa}, {Org}, 'Emp', 'E1', 'USD', 'UTC', 1, UTC_TIMESTAMP(3))");

        var semillaConEmpresa = await RechazoAsync(cadena, $"INSERT INTO core_rol (id, empresa_id, nombre, es_semilla, creado_en) VALUES (UUID_TO_BIN(UUID()), {Empresa}, 'Mala', 1, UTC_TIMESTAMP(3))");
        var empresaSinEmpresa = await RechazoAsync(cadena, "INSERT INTO core_rol (id, empresa_id, nombre, es_semilla, creado_en) VALUES (UUID_TO_BIN(UUID()), NULL, 'Mala', 0, UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, $"INSERT INTO core_rol (id, empresa_id, nombre, es_semilla, creado_en) VALUES (UUID_TO_BIN(UUID()), {Empresa}, 'Buena', 0, UTC_TIMESTAMP(3))");

        Assert.Contains("ck_core_rol_semilla_sin_empresa", semillaConEmpresa.Message, StringComparison.Ordinal);
        Assert.Contains("ck_core_rol_semilla_sin_empresa", empresaSinEmpresa.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AC_IT011_2_la_base_rechaza_permisos_repetidos_mal_formados_limites_negativos_y_concesiones_repetidas()
    {
        var cadena = await BaseMigradaAsync();
        var rol = "(SELECT id FROM core_rol WHERE es_semilla = 1 AND nombre = 'Administrador de empresa')";
        var permiso = "(SELECT id FROM core_permiso WHERE codigo = 'core.rol.administrar')";

        var repetido = await RechazoAsync(cadena, "INSERT INTO core_permiso (id, codigo, modulo, descripcion, creado_en) VALUES (UUID_TO_BIN(UUID()), 'core.rol.administrar', 'core', 'Otra vez', UTC_TIMESTAMP(3))");
        var deOtroModulo = await RechazoAsync(cadena, "INSERT INTO core_permiso (id, codigo, modulo, descripcion, creado_en) VALUES (UUID_TO_BIN(UUID()), 'ajeno.cosa.hacer', 'core', 'Mal', UTC_TIMESTAMP(3))");
        var sinDescripcion = await RechazoAsync(cadena, "INSERT INTO core_permiso (id, codigo, modulo, descripcion, creado_en) VALUES (UUID_TO_BIN(UUID()), 'core.cosa.hacer', 'core', ' ', UTC_TIMESTAMP(3))");
        var concesionRepetida = await RechazoAsync(cadena, $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, creado_en) VALUES (UUID_TO_BIN(UUID()), {rol}, {permiso}, UTC_TIMESTAMP(3))");
        var sinRol = await RechazoAsync(cadena, $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN(UUID()), {permiso}, UTC_TIMESTAMP(3))");
        var sinPermiso = await RechazoAsync(cadena, $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, creado_en) VALUES (UUID_TO_BIN(UUID()), {rol}, UUID_TO_BIN(UUID()), UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, "INSERT INTO core_permiso (id, codigo, modulo, descripcion, admite_limite, creado_en) VALUES (UUID_TO_BIN('00000000-0000-7000-8000-0000000a0001'), 'core.cosa.limitada', 'core', 'Con límite', 1, UTC_TIMESTAMP(3))");
        var negativo = await RechazoAsync(cadena, $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, limite, creado_en) VALUES (UUID_TO_BIN(UUID()), {rol}, UUID_TO_BIN('00000000-0000-7000-8000-0000000a0001'), -1, UTC_TIMESTAMP(3))");
        var borrarPermisoEnUso = await RechazoAsync(cadena, "DELETE FROM core_permiso WHERE codigo = 'core.rol.administrar'");
        var borrarRolEnUso = await RechazoAsync(cadena, "DELETE FROM core_rol WHERE es_semilla = 1");

        Assert.Contains("uq_core_permiso_codigo", repetido.Message, StringComparison.Ordinal);
        Assert.Contains("ck_core_permiso_codigo", deOtroModulo.Message, StringComparison.Ordinal);
        Assert.Contains("ck_core_permiso_descripcion", sinDescripcion.Message, StringComparison.Ordinal);
        Assert.Contains("uq_core_rol_permiso_rol_id_permiso_id", concesionRepetida.Message, StringComparison.Ordinal);
        Assert.Contains("fk_core_rol_permiso_rol_id", sinRol.Message, StringComparison.Ordinal);
        Assert.Contains("fk_core_rol_permiso_permiso_id", sinPermiso.Message, StringComparison.Ordinal);
        Assert.Contains("ck_core_rol_permiso_limite", negativo.Message, StringComparison.Ordinal);
        Assert.Contains("fk_core_rol_permiso", borrarPermisoEnUso.Message, StringComparison.Ordinal);
        Assert.Contains("fk_core_rol_permiso_rol_id", borrarRolEnUso.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AC_IT011_2_una_base_en_core_0002_con_datos_llega_a_core_0003_sin_perder_nada()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        var hastaLaDos = Directory.CreateTempSubdirectory("plataforma-core-0002-").FullName;
        Directory.CreateDirectory(Path.Combine(hastaLaDos, "core"));
        foreach (var guion in Directory.EnumerateFiles(Path.Combine(RutaDeMigracionesDelProducto, "core"), "*.sql").Where(g => MigracionesDelProducto.Numero(g) <= 2))
        {
            File.Copy(guion, Path.Combine(hastaLaDos, "core", Path.GetFileName(guion)));
        }

        Assert.Equal(["core:0001", "core:0002"], await new EjecutorMigraciones(cadena, hastaLaDos, new RelojSistema()).EjecutarAsync([DeclaracionCore.Declaracion]));
        await EjecutarAsync(cadena, $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES ({Org}, 'Org', UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, $"INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES ({Empresa}, {Org}, 'Emp', 'E1', 'USD', 'UTC', 1, UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, $"INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, creado_en) VALUES ({Usuario}, {Org}, 'ana', 'Ana', 'x', UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, $"INSERT INTO core_rol (id, empresa_id, nombre, es_semilla, creado_en) VALUES (UUID_TO_BIN('00000000-0000-7000-8000-000000000003'), {Empresa}, 'Rol', 0, UTC_TIMESTAMP(3)), (UUID_TO_BIN('00000000-0000-7000-8000-000000000004'), {Empresa}, 'Rol con la marca puesta a mano', 1, UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, $"INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES (UUID_TO_BIN(UUID()), {Usuario}, UUID_TO_BIN('00000000-0000-7000-8000-000000000003'), 'empresa', {Empresa}, UTC_TIMESTAMP(3))");

        var aplicadas = await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync([DeclaracionCore.Declaracion]);

        Assert.Equal(MigracionesDelProducto.Codigos("core", 3), aplicadas);
        Assert.Equal(["Rol|0|00000000-0000-7000-8000-000000000002", "Rol con la marca puesta a mano|0|00000000-0000-7000-8000-000000000002"], await Leer(cadena, "SELECT nombre, es_semilla + 0, BIN_TO_UUID(empresa_id) FROM core_rol WHERE empresa_id IS NOT NULL ORDER BY nombre"));
        Assert.Equal(["1"], await Leer(cadena, "SELECT COUNT(*) FROM core_asignacion_rol"));
        Assert.Equal(["12|Vendedor"], await Leer(cadena, "SELECT COUNT(*), MAX(nombre) FROM core_rol WHERE es_semilla = 1")); // el administrador, los ocho de core/0012 y los tres de core/0016
        Assert.Equal(["8"], await Leer(cadena, "SELECT COUNT(*) FROM core_permiso")); // los tres de core/0003 y los cinco de core/0005
    }

    [Fact]
    public async Task AC_IT053_6_una_base_en_core_0011_con_roles_del_administrador_llega_a_core_0012_sin_cambiarlos_y_con_los_de_origen()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        var hastaLaOnce = Directory.CreateTempSubdirectory("plataforma-core-0011-").FullName;
        Directory.CreateDirectory(Path.Combine(hastaLaOnce, "core"));
        foreach (var guion in Directory.EnumerateFiles(Path.Combine(RutaDeMigracionesDelProducto, "core"), "*.sql").Where(g => MigracionesDelProducto.Numero(g) <= 11))
        {
            File.Copy(guion, Path.Combine(hastaLaOnce, "core", Path.GetFileName(guion)));
        }

        _ = await new EjecutorMigraciones(cadena, hastaLaOnce, new RelojSistema()).EjecutarAsync([DeclaracionCore.Declaracion]);
        await EjecutarAsync(cadena, $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES ({Org}, 'Org', UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, $"INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES ({Empresa}, {Org}, 'Emp', 'E1', 'USD', 'UTC', 1, UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, $"INSERT INTO core_rol (id, empresa_id, nombre, es_semilla, creado_en) VALUES (UUID_TO_BIN('00000000-0000-7000-8000-0000000b0001'), {Empresa}, 'Cajero', 0, UTC_TIMESTAMP(3)), (UUID_TO_BIN('00000000-0000-7000-8000-0000000b0002'), {Empresa}, 'Supervisor editado', 0, UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, "INSERT INTO core_rol_permiso (id, rol_id, permiso_id, limite, creado_en) VALUES (UUID_TO_BIN('00000000-0000-7000-8000-0000000b0003'), UUID_TO_BIN('00000000-0000-7000-8000-0000000b0002'), (SELECT id FROM core_permiso WHERE codigo = 'core.rol.administrar'), 5, UTC_TIMESTAMP(3))");
        const string suyos = "SELECT BIN_TO_UUID(id), nombre, es_semilla + 0, version FROM core_rol WHERE empresa_id IS NOT NULL ORDER BY nombre";
        const string suyosConcesiones = "SELECT BIN_TO_UUID(id), BIN_TO_UUID(rol_id), limite, version FROM core_rol_permiso WHERE rol_id IN (UUID_TO_BIN('00000000-0000-7000-8000-0000000b0001'), UUID_TO_BIN('00000000-0000-7000-8000-0000000b0002'))";
        var antes = await Leer(cadena, suyos);
        var concesionesAntes = await Leer(cadena, suyosConcesiones);

        var aplicadas = await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync([DeclaracionCore.Declaracion]);

        Assert.Contains("core:0012", aplicadas);
        Assert.Equal(antes, await Leer(cadena, suyos));
        Assert.Equal(concesionesAntes, await Leer(cadena, suyosConcesiones));
        Assert.Equal(["12"], await Leer(cadena, "SELECT COUNT(*) FROM core_rol WHERE es_semilla = 1 AND empresa_id IS NULL")); // + los tres de core/0016 (IT-388)
        Assert.Equal(["1"], await Leer(cadena, "SELECT COUNT(*) FROM core_rol WHERE es_semilla = 1 AND nombre = 'Cajero'"));
        Assert.Equal(["1"], await Leer(cadena, "SELECT COUNT(*) FROM core_rol WHERE es_semilla = 0 AND nombre = 'Cajero'"));
    }
}
