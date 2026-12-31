using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Migraciones;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Sincronizacion.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>
/// Criterio 2 de IT-021: los guiones <c>core/0005</c> y <c>syn/0002</c> corren sobre una base vacía y sobre la versión anterior con datos
/// sin perder nada, dejan sus datos iniciales y hacen cumplir sus restricciones. Las tablas de CORE-002 se accede con SQL directo: su
/// esquema se verifica aquí y no con la comparación del modelo.
/// </summary>
public sealed class EsquemaCore002Pruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly ModuloDeclaracion[] Modulos = [DeclaracionCore.Declaracion, DeclaracionSincronizacion.Declaracion];

    private const string Org = "UUID_TO_BIN('00000000-0000-7000-8000-000000000001')";
    private const string Empresa = "UUID_TO_BIN('00000000-0000-7000-8000-000000000002')";
    private const string Sucursal = "UUID_TO_BIN('00000000-0000-7000-8000-000000000003')";
    private const string Usuario = "UUID_TO_BIN('00000000-0000-7000-8000-000000000004')";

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

    private static async Task SembrarAsync(string cadena)
    {
        await EjecutarAsync(cadena, $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES ({Org}, 'Org', UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, $"INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES ({Empresa}, {Org}, 'Emp', 'E1', 'USD', 'UTC', 1, UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Sucursal}, {Empresa}, 'S1', 'Suc', UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, $"INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, creado_en) VALUES ({Usuario}, {Org}, 'u', 'U', 'x', UTC_TIMESTAMP(3))");
    }

    /// <summary>La versión anterior: core hasta 0004 y syn 0001.</summary>
    private static string RutaAnterior()
    {
        var destino = Directory.CreateTempSubdirectory("plataforma-anterior-").FullName;
        foreach (var (modulo, ultimo) in new[] { ("core", "0004_"), ("syn", "0001_") })
        {
            Directory.CreateDirectory(Path.Combine(destino, modulo));
            foreach (var guion in Directory.EnumerateFiles(Path.Combine(RutaDeMigracionesDelProducto, modulo), "*.sql").Where(g => string.CompareOrdinal(Path.GetFileName(g), ultimo) <= 0 || Path.GetFileName(g).StartsWith(ultimo, StringComparison.Ordinal)))
            {
                File.Copy(guion, Path.Combine(destino, modulo, Path.GetFileName(guion)));
            }
        }

        return destino;
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_2_una_base_vacia_llega_a_core_0005_y_syn_0002_con_sus_datos_iniciales_y_repetir_no_cambia_nada()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();

        var aplicadas = await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync(Modulos);

        Assert.Contains("core:0005", aplicadas);
        Assert.Contains("syn:0002", aplicadas);
        Assert.Equal(["14"], await Leer(cadena, "SELECT COUNT(*) FROM core_modulo"));
        Assert.Equal(["core|1", "syn|1"], await Leer(cadena, "SELECT codigo, obligatorio + 0 FROM core_modulo WHERE obligatorio = 1 ORDER BY codigo"));
        Assert.Equal(["MXN", "USD"], await Leer(cadena, "SELECT clave FROM core_moneda ORDER BY clave"));
        Assert.Equal(["3"], await Leer(cadena, "SELECT COUNT(*) FROM core_forma_pago WHERE empresa_id IS NULL"));
        // IT-1339: core/0030 quita «(valor de prueba)» de las monedas que sembró core/0005; ninguna lo conserva.
        Assert.Equal(["0"], await Leer(cadena, "SELECT COUNT(*) FROM core_moneda WHERE descripcion LIKE '%valor de prueba%'"));
        // IT-436 (AV2): core/0018 suma el parámetro core.avisos.dias_leidos (sin valor por omisión) a los tres de core/0005. IT-597: syn/0018 suma syn.emergencia.minutos_sin_latido. IT-704: syn/0024 suma syn.version.confirmar_si_cambian_pct.
        Assert.Equal(["core.archivo.tamano_maximo_mb", "core.autorizacion.autoautorizacion_permitida", "core.autorizacion.vigencia_minutos", "core.avisos.dias_leidos", "syn.emergencia.minutos_sin_latido", "syn.version.confirmar_si_cambian_pct"], await Leer(cadena, "SELECT codigo FROM core_parametro_definicion ORDER BY codigo"));
        Assert.Equal(["false"], await Leer(cadena, "SELECT valor_por_omision FROM core_parametro_definicion WHERE codigo = 'core.autorizacion.autoautorizacion_permitida'"));
        Assert.Equal(["8"], await Leer(cadena, "SELECT COUNT(*) FROM core_rol_permiso rp JOIN core_rol r ON r.id = rp.rol_id WHERE r.es_semilla = 1"));
        Assert.Empty(await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync(Modulos));
    }

    /// <summary>
    /// AC-1339-3: con todas las migraciones, las ocho descripciones que sembró core/0005 son letra por letra las que deja core/0030 (se comparan
    /// en el programa, en ordinal, no con la intercalación de la tabla) y ninguna fila de la plataforma dice «(valor de prueba)».
    /// </summary>
    [Fact(Timeout = 120_000)]
    public async Task AC_IT1339_3_una_base_nueva_deja_los_datos_iniciales_de_core_con_acentos_y_sin_valor_de_prueba()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();

        var aplicadas = await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync(Modulos);

        Assert.Contains("core:0030", aplicadas);
        Assert.Equal(
            [
                "00000000-0000-7000-8000-000000c10001|core.autorizacion.autoautorizacion_permitida|Permite que quien solicita una excepción la autorice él mismo (BR-CORE-011). Apagado por omisión.",
                "00000000-0000-7000-8000-000000c10002|core.autorizacion.vigencia_minutos|Minutos que vive una solicitud de autorización antes de vencer.",
                "00000000-0000-7000-8000-000000c10003|core.archivo.tamano_maximo_mb|Tamaño máximo de un archivo cargado, en megabytes.",
            ],
            await Leer(cadena, "SELECT BIN_TO_UUID(id), codigo, descripcion FROM core_parametro_definicion WHERE modulo = 'core' AND codigo IN ('core.autorizacion.autoautorizacion_permitida', 'core.autorizacion.vigencia_minutos', 'core.archivo.tamano_maximo_mb') ORDER BY id"));
        Assert.Equal(
            ["00000000-0000-7000-8000-000000d10001|MXN|Peso mexicano", "00000000-0000-7000-8000-000000d10002|USD|Dólar estadounidense"],
            await Leer(cadena, "SELECT BIN_TO_UUID(id), clave, descripcion FROM core_moneda WHERE empresa_id IS NULL ORDER BY id"));
        Assert.Equal(
            ["00000000-0000-7000-8000-000000d20001|efectivo|Efectivo", "00000000-0000-7000-8000-000000d20002|tarjeta|Tarjeta", "00000000-0000-7000-8000-000000d20003|transferencia|Transferencia"],
            await Leer(cadena, "SELECT BIN_TO_UUID(id), clave, descripcion FROM core_forma_pago WHERE empresa_id IS NULL ORDER BY id"));
        Assert.Equal(
            ["0|0|0"],
            await Leer(cadena, "SELECT (SELECT COUNT(*) FROM core_moneda WHERE empresa_id IS NULL AND descripcion LIKE '%(valor de prueba)%'), (SELECT COUNT(*) FROM core_forma_pago WHERE empresa_id IS NULL AND descripcion LIKE '%(valor de prueba)%'), (SELECT COUNT(*) FROM core_parametro_definicion WHERE descripcion LIKE '%(valor de prueba)%')"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_2_una_base_en_la_version_anterior_con_datos_llega_a_las_nuevas_migraciones_sin_perder_nada()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        var previas = await new EjecutorMigraciones(cadena, RutaAnterior(), new RelojSistema()).EjecutarAsync(Modulos);
        Assert.DoesNotContain("core:0005", previas);
        await SembrarAsync(cadena);
        await EjecutarAsync(cadena, $"INSERT INTO syn_dispositivo (id, empresa_id, sucursal_id, nombre, tipo, creado_en) VALUES (UUID_TO_BIN(UUID()), {Empresa}, {Sucursal}, 'Caja 1', 'caja', UTC_TIMESTAMP(3))");
        var antes = await Leer(cadena, "SELECT (SELECT COUNT(*) FROM core_usuario), (SELECT COUNT(*) FROM core_sucursal), (SELECT COUNT(*) FROM syn_dispositivo), (SELECT COUNT(*) FROM core_permiso)");

        var aplicadas = await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync(Modulos);

        Assert.Equal([.. MigracionesDelProducto.Codigos("core", 5), .. MigracionesDelProducto.Codigos("syn", 2)], aplicadas.Order());
        var despues = await Leer(cadena, "SELECT (SELECT COUNT(*) FROM core_usuario), (SELECT COUNT(*) FROM core_sucursal), (SELECT COUNT(*) FROM syn_dispositivo), (SELECT COUNT(*) - 5 FROM core_permiso)");
        Assert.Equal(antes, despues); // lo de antes sigue; solo los cinco permisos nuevos de CORE-002 se sumaron
        // Las nuevas tablas se relacionan con lo que ya había.
        await EjecutarAsync(cadena, $"INSERT INTO core_serie_folio (id, empresa_id, sucursal_id, tipo_documento, prefijo, siguiente, longitud, creado_en) VALUES (UUID_TO_BIN(UUID()), {Empresa}, {Sucursal}, 'venta', 'V-', 1, 6, UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, $"INSERT INTO syn_bandeja_contador (sucursal_id, ultima_secuencia) VALUES ({Sucursal}, 0)");
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_2_la_base_hace_cumplir_las_series_unicas_los_estados_las_llaves_y_la_secuencia_unica()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        _ = await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync(Modulos);
        await SembrarAsync(cadena);
        string Serie(string tipo, string extra = "1, 6") => $"INSERT INTO core_serie_folio (id, empresa_id, sucursal_id, tipo_documento, prefijo, siguiente, longitud, creado_en) VALUES (UUID_TO_BIN(UUID()), {Empresa}, {Sucursal}, '{tipo}', 'V-', {extra}, UTC_TIMESTAMP(3))";
        await EjecutarAsync(cadena, Serie("venta"));

        await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, Serie("venta")));
        await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, Serie("otra", "0, 6")));
        await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, Serie("otra", "1, 40")));
        await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena,
            $"INSERT INTO core_autorizacion (id, empresa_id, sucursal_id, accion, documento_tipo, documento_id, unidad, solicitante_id, estado, solicitada_en, vence_en, creado_en) VALUES (UUID_TO_BIN(UUID()), {Empresa}, {Sucursal}, 'a', 'd', UUID_TO_BIN(UUID()), 'importe', {Usuario}, 'inventado', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))"));
        await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena,
            $"INSERT INTO core_autorizacion (id, empresa_id, sucursal_id, accion, documento_tipo, documento_id, unidad, solicitante_id, solicitada_en, vence_en, creado_en) VALUES (UUID_TO_BIN(UUID()), {Empresa}, {Sucursal}, 'a', 'd', UUID_TO_BIN(UUID()), 'importe', UUID_TO_BIN(UUID()), UTC_TIMESTAMP(3), UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))"));
        await EjecutarAsync(cadena, $"INSERT INTO syn_bandeja_salida (id, empresa_id, sucursal_id, secuencia, operacion_id, tipo, version_tipo, cuerpo, ocurrio_en) VALUES (UUID_TO_BIN(UUID()), {Empresa}, {Sucursal}, 1, UUID_TO_BIN(UUID()), 'a.b.c', 1, '{{}}', UTC_TIMESTAMP(3))");
        await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena,
            $"INSERT INTO syn_bandeja_salida (id, empresa_id, sucursal_id, secuencia, operacion_id, tipo, version_tipo, cuerpo, ocurrio_en) VALUES (UUID_TO_BIN(UUID()), {Empresa}, {Sucursal}, 1, UUID_TO_BIN(UUID()), 'a.b.c', 1, '{{}}', UTC_TIMESTAMP(3))"));
        await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena,
            $"INSERT INTO syn_bandeja_salida (id, empresa_id, sucursal_id, secuencia, operacion_id, tipo, version_tipo, cuerpo, ocurrio_en, estado) VALUES (UUID_TO_BIN(UUID()), {Empresa}, {Sucursal}, 2, UUID_TO_BIN(UUID()), 'a.b.c', 1, '{{}}', UTC_TIMESTAMP(3), 'raro')"));
        await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, "INSERT INTO core_moneda (id, empresa_id, clave, descripcion, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN(UUID()), 'X', 'Y', UTC_TIMESTAMP(3))"));
        await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, "INSERT INTO core_modulo_habilitado (id, empresa_id, modulo, habilitado, creado_en) VALUES (UUID_TO_BIN(UUID()), " + Empresa + ", 'inventado', 1, UTC_TIMESTAMP(3))"));
    }
}
