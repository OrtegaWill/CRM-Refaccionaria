using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Migraciones;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// IT-452, AC-INV-14.1 y 14.2 (SPEC-INV-003 §4; D-T08; RP-INV-07): la migración <c>inv/0006</c> entra sobre una base con traspasos de <c>inv/0002</c> sin cambiarlos; el CHECK nuevo del
/// traspaso acepta traspaso entre almacenes o hacia otra sucursal y nada más; las tablas de existencia no tienen columnas de costo, precio ni margen. Los literales son propios. Datos ficticios.
/// </summary>
public sealed class EsquemaRedPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Empresa = "UUID_TO_BIN('00000000-0000-7000-8000-0000000000e1')";
    private const string S1 = "UUID_TO_BIN('00000000-0000-7000-8000-0000000000a1')";
    private const string S2 = "UUID_TO_BIN('00000000-0000-7000-8000-0000000000a2')";
    private const string Usuario = "UUID_TO_BIN('00000000-0000-7000-8000-0000000000f1')";
    private const string AlmacenA = "UUID_TO_BIN('00000000-0000-7000-8000-0000000000b1')";
    private const string AlmacenB = "UUID_TO_BIN('00000000-0000-7000-8000-0000000000b2')";

    private static async Task EjecutarAsync(string cadena, string sql)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        await new MySqlCommand(sql, conexion).ExecuteNonQueryAsync();
    }

    private static async Task<List<string>> LeerAsync(string cadena, string sql)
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

    private static string Traspaso(string id, string folio, string destinoAlmacen, string destinoSucursal, string origenAlmacen = AlmacenA, string sucursal = S1) =>
        "SET FOREIGN_KEY_CHECKS = 0; INSERT INTO inv_traspaso (id, empresa_id, sucursal_id, folio, almacen_origen_id, almacen_destino_id, sucursal_destino_id, solicitado_por, solicitado_en, creado_en) VALUES "
        + $"(UUID_TO_BIN('{id}'), {Empresa}, {sucursal}, '{folio}', {origenAlmacen}, {destinoAlmacen}, {destinoSucursal}, {Usuario}, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))";

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_14_1_la_migracion_0006_sobre_una_base_con_traspasos_de_la_0002_no_cambia_ninguno()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        var hasta0005 = Directory.CreateTempSubdirectory("plataforma-inv-0005-").FullName;
        try
        {
            foreach (var carpeta in Directory.EnumerateDirectories(RutaDeMigracionesDelProducto))
            {
                var destino = Path.Combine(hasta0005, Path.GetFileName(carpeta));
                Directory.CreateDirectory(destino);
                foreach (var guion in Directory.EnumerateFiles(carpeta, "*.sql").Where(g => !(Path.GetFileName(carpeta) == "inv" && MigracionesDelProducto.Numero(g) >= 6)))
                {
                    File.Copy(guion, Path.Combine(destino, Path.GetFileName(guion)));
                }
            }

            var aplicadas = await new EjecutorMigraciones(cadena, hasta0005, new RelojSistema()).EjecutarAsync(MigracionesDelProducto.DeclaracionesDelProducto);
            Assert.DoesNotContain("inv:0006", aplicadas);
            Assert.Contains("inv:0005", aplicadas);
            await EjecutarAsync(
                cadena,
                "SET FOREIGN_KEY_CHECKS = 0; INSERT INTO inv_traspaso (id, empresa_id, sucursal_id, folio, almacen_origen_id, almacen_destino_id, solicitado_por, solicitado_en, creado_en) VALUES "
                + $"(UUID_TO_BIN('00000000-0000-7000-8000-0000000000c1'), {Empresa}, {S1}, 'T-00001', {AlmacenA}, {AlmacenB}, {Usuario}, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");
            var antes = await LeerAsync(cadena, "SELECT id, folio, almacen_origen_id, almacen_destino_id, estado, solicitado_en FROM inv_traspaso");

            var despues = await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync(MigracionesDelProducto.DeclaracionesDelProducto);

            // Migrar a lo ultimo aplica la 0006 primero y, despues, las posteriores de inv (0007 en adelante, que no tocan inv_traspaso): la prueba fija que la 0006 abre la lista y que no se aplico nada de otro modulo.
            Assert.All(despues, a => Assert.StartsWith("inv:", a, StringComparison.Ordinal));
            Assert.Equal("inv:0006", despues[0]);
            Assert.Equal(antes, await LeerAsync(cadena, "SELECT id, folio, almacen_origen_id, almacen_destino_id, estado, solicitado_en FROM inv_traspaso"));
            Assert.Equal(["NULL|NULL"], await LeerAsync(cadena, "SELECT sucursal_destino_id, solicitud_id FROM inv_traspaso"));
        }
        finally
        {
            Directory.Delete(hasta0005, true);
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task D_T08_el_check_del_traspaso_acepta_entre_almacenes_o_hacia_otra_sucursal_y_rechaza_lo_demas()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        _ = await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync(MigracionesDelProducto.DeclaracionesDelProducto);

        await EjecutarAsync(cadena, Traspaso("00000000-0000-7000-8000-0000000000c1", "T-1", AlmacenB, "NULL"));
        await EjecutarAsync(cadena, Traspaso("00000000-0000-7000-8000-0000000000c2", "T-2", "NULL", S2));

        foreach (var (folio, almacenDestino, sucursalDestino) in new[]
        {
            ("T-3", AlmacenA, "NULL"),
            ("T-4", AlmacenB, S2),
            ("T-5", "NULL", "NULL"),
            ("T-6", "NULL", S1),
        })
        {
            var rechazo = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, Traspaso(Guid.NewGuid().ToString(), folio, almacenDestino, sucursalDestino)));
            Assert.Contains("ck_inv_traspaso_destino", rechazo.Message, StringComparison.Ordinal);
        }

        Assert.Equal(["2"], await LeerAsync(cadena, "SELECT COUNT(*) FROM inv_traspaso"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_14_2_las_tablas_de_existencia_y_de_red_no_tienen_columnas_de_costo_precio_ni_margen()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        _ = await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync(MigracionesDelProducto.DeclaracionesDelProducto);

        Assert.Equal(
            ["inv_existencia_publicada", "inv_existencia_red", "inv_recepcion_red", "inv_recepcion_red_linea", "inv_solicitud_red", "inv_solicitud_red_linea", "inv_solicitud_red_recibida", "inv_solicitud_red_recibida_linea", "inv_traspaso_entrante", "inv_traspaso_entrante_linea"],
            await LeerAsync(cadena, "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND (table_name LIKE 'inv\\_%red%' OR table_name IN ('inv_existencia_publicada', 'inv_traspaso_entrante', 'inv_traspaso_entrante_linea')) ORDER BY table_name"));
        Assert.Empty(await LeerAsync(
            cadena,
            "SELECT table_name, column_name FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name IN ('inv_existencia_red', 'inv_existencia_publicada', 'inv_solicitud_red', 'inv_solicitud_red_linea', "
            + "'inv_solicitud_red_recibida', 'inv_solicitud_red_recibida_linea', 'inv_recepcion_red', 'inv_recepcion_red_linea', 'inv_traspaso_entrante') AND (column_name LIKE '%costo%' OR column_name LIKE '%precio%' OR column_name LIKE '%margen%')"));

        // El único costo de la red es el del traspaso entre sucursales de la misma empresa (RP-INV-07).
        Assert.Equal(["inv_traspaso_entrante_linea|costo_envio"], await LeerAsync(cadena, "SELECT table_name, column_name FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = 'inv_traspaso_entrante_linea' AND column_name LIKE '%costo%'"));

        // El parámetro nace sin valor: pendiente de dato (DN-I-06).
        Assert.Equal(["inv.red.minutos_atraso|entero|empresa|"], await LeerAsync(cadena, "SELECT codigo, tipo, niveles_permitidos, valor_por_omision FROM core_parametro_definicion WHERE codigo = 'inv.red.minutos_atraso'"));
    }
}
