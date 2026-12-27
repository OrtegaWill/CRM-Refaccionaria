using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Ventas.Aplicacion.Sincronizacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-542 (SPEC-SYN-002 §7.2, §8.6 pasos 3 a 5 y §8.10; BR-CORE-001; CP-SYN-71): línea base y totales de conciliación de VEN. La sucursal (base B) exporta y el central
/// (base A) carga. Literales propios (L4); datos 100 % ficticios. Sucursal S1 (la que viaja) y S2, de la misma empresa; zona America/Mexico_City (UTC-6).
/// </summary>
public sealed class LineaBaseDeVentasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string O1 = "00000000-0000-7000-8000-000042000001";
    private const string E1 = "00000000-0000-7000-8000-000042000002";
    private const string S1 = "00000000-0000-7000-8000-000042000003";
    private const string S2 = "00000000-0000-7000-8000-000042000004";
    private const string U1 = "00000000-0000-7000-8000-000042000005";
    private const string X = "00000000-0000-7000-8000-0000420000ff";
    private const string D1 = "00000000-0000-7000-8000-000042000101";
    private const string D2 = "00000000-0000-7000-8000-000042000102";
    private const string D3 = "00000000-0000-7000-8000-000042000103";
    private const string DeS2 = "00000000-0000-7000-8000-000042000109";
    private const string Reversa = "00000000-0000-7000-8000-000042000a01";
    private const string Original = "00000000-0000-7000-8000-000042000a02";
    private const string C = "'2026-03-10 18:00:00.000'";

    /// <summary>Filas de S2 en tablas hijas sin <c>sucursal_id</c> (y sus padres): su sucursal solo se sabe por el padre.</summary>
    private static readonly string[] HijasDeS2 = [.. new[] { 0xb03, 0xb04, 0xb05, 0xb06, 0xb09 }.Select(Guid42)];

    private static readonly string[] PadresDeS2 = [.. new[] { 0xb01, 0xb02, 0xb07, 0xb08 }.Select(Guid42)];

    private static readonly ContextoDeCarga Contexto = new(Guid.Parse(O1), Guid.Parse(E1), Guid.Parse(S1));

    private static readonly string[] Tablas =
    [
        "ven_regla_descuento", "ven_cotizacion", "ven_cotizacion_linea", "ven_cotizacion_linea_impuesto", "ven_cotizacion_linea_autorizacion", "ven_documento", "ven_documento_linea",
        "ven_documento_linea_impuesto", "ven_documento_linea_autorizacion", "ven_documento_pago_aplicado", "ven_anticipo", "ven_cancelacion", "ven_devolucion", "ven_devolucion_linea",
        "ven_devolucion_linea_impuesto", "ven_anticipo_aplicacion",
    ];

    private static string Id(string guid) => $"UUID_TO_BIN('{guid}')";

    private static string Guid42(int n) => $"00000000-0000-7000-8000-000042{n:x6}";

    private static string Nuevo(int n) => Id(Guid42(n));

    private static List<string> Nucleo() =>
    [
        $"INSERT INTO core_organizacion (id, nombre, activo, creado_en) VALUES ({Id(O1)}, 'Organización Ficticia VEN', 1, {C})",
        "INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, activo, creado_en) VALUES "
            + $"({Id(E1)}, {Id(O1)}, 'Empresa Ficticia VEN', 'AAA010101AAA', 'MXN', 'America/Mexico_City', 1, 1, {C})",
        $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Id(S1)}, {Id(E1)}, 'LV1', 'Sucursal ficticia uno', {C}), ({Id(S2)}, {Id(E1)}, 'LV2', 'Sucursal ficticia dos', {C})",
        $"INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, creado_en) VALUES ({Id(U1)}, {Id(O1)}, 'ficticio.ven', 'Persona Ficticia', 'x', {C})",
    ];

    /// <summary>Lo que las filas de VEN referencian con llave (cliente, motivo, concepto) y que en el central ya llegó antes con la línea base de TER, CORE y CAT.</summary>
    private static List<string> Padres() =>
    [
        $"INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, nombre_busqueda, creado_en) VALUES ({Id(X)}, {Id(E1)}, 'fisica', 'Cliente ficticio', 'cliente ficticio', {C})",
        $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES ({Id(X)}, {Id(E1)}, 'LV', 'Motivo ficticio', 'cancelacion', 1, {C})",
        // Solo este insert evita las llaves propias de cat_concepto (unidad de medida), como otras pruebas de main (TipoConceptoPruebas); las de VEN sí se comprueban.
        $"SET FOREIGN_KEY_CHECKS = 0; INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, creado_en, alta_sucursal_id) VALUES ({Id(X)}, {Id(E1)}, 'producto', 'LV-ART', 'Artículo ficticio', {Id(X)}, 1, {C}, {Id(S1)}); SET FOREIGN_KEY_CHECKS = 1",
    ];

    private static string Documento(string id, string sucursal, int folio, string estado, decimal subtotal, decimal impuestos, decimal saldo, decimal pagado, decimal devuelto, string fecha) =>
        "INSERT INTO ven_documento (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, estado, vendedor_id, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, total, "
        + "importe_pagado, importe_devuelto, saldo_por_pagar, fecha_local, observaciones, huella, creado_en, creado_por) VALUES "
        + string.Create(
            CultureInfo.InvariantCulture,
            $"({Id(id)}, {Id(E1)}, {Id(sucursal)}, 'LV', {folio}, 'LV-{folio}', {Id(X)}, 'Cliente «ficticio»', '{estado}', {Id(U1)}, 'MXN', 1, {subtotal}, 0, {impuestos}, {subtotal + impuestos}, ")
        + string.Create(CultureInfo.InvariantCulture, $"{pagado}, {devuelto}, {saldo}, '{fecha}', NULL, REPEAT('a', 64), '{fecha} 18:00:00.123', {Id(U1)})");

    private static string Linea(int n, string documento, string sucursal) =>
        "INSERT INTO ven_documento_linea (id, empresa_id, sucursal_id, documento_id, numero, concepto_id, tipo_concepto, codigo, descripcion, unidad_clave, unidad_nombre, cantidad, lista_precio_id, precio_lista, precio_aplicado, "
        + $"base, importe, costo_unitario, creado_en) VALUES ({Nuevo(n)}, {Id(E1)}, {Id(sucursal)}, {Id(documento)}, 1, {Id(X)}, 'producto', 'LV-ART', 'Artículo ficticio', 'PZA', 'Pieza', 2.5000, {Id(X)}, 46.4000, 46.4000, "
        + $"100.000001, 116.000002, 40.1234, {C})";

    /// <summary>Una fila de cada tabla de VEN (y tres ventas más una de S2). La reversa del anticipo tiene un identificador MENOR que la aplicación que compensa.</summary>
    private static List<string> VentasDeLaSucursal() =>
    [
        "INSERT INTO ven_regla_descuento (id, empresa_id, tipo, nombre, concepto_id, porcentaje, vigente_desde, activa, creado_en, creado_por) VALUES "
            + $"({Nuevo(0x201)}, {Id(E1)}, 'producto', 'Regla ficticia', {Id(X)}, 7.5000, {C}, 1, {C}, {Id(U1)})",
        "INSERT INTO ven_cotizacion (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, vigente_hasta, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, total, huella, "
            + $"contexto_tipo, contexto_id, contexto_texto, creado_en, creado_por) VALUES ({Nuevo(0x301)}, {Id(E1)}, {Id(S1)}, 'CO', 1, 'CO-1', {Id(X)}, 'Cliente ficticio', '2026-03-25', 'MXN', 1, 50.00, 0, 8.00, 58.00, "
            + $"REPEAT('b', 64), 'aut.unidad', {Id(X)}, 'Unidad ficticia', {C}, {Id(U1)})",
        "INSERT INTO ven_cotizacion_linea (id, empresa_id, sucursal_id, cotizacion_id, numero, concepto_id, tipo_concepto, codigo, descripcion, unidad_clave, unidad_nombre, cantidad, lista_precio_id, precio_lista, "
            + $"precio_aplicado, base, importe) VALUES ({Nuevo(0x302)}, {Id(E1)}, {Id(S1)}, {Nuevo(0x301)}, 1, {Id(X)}, 'producto', 'LV-ART', 'Artículo ficticio', 'PZA', 'Pieza', 1, {Id(X)}, 58, 58, 50, 58)",
        $"INSERT INTO ven_cotizacion_linea_impuesto (id, empresa_id, linea_id, numero, clave, nombre, tasa, monto) VALUES ({Nuevo(0x303)}, {Id(E1)}, {Nuevo(0x302)}, 1, 'IVA', 'Impuesto ficticio', 16, 8)",
        $"INSERT INTO ven_cotizacion_linea_autorizacion (id, empresa_id, linea_id, accion, excepcion, autorizacion_id, autorizador_id) VALUES ({Nuevo(0x304)}, {Id(E1)}, {Nuevo(0x302)}, 'ven.precio.autorizar', 'precio', {Id(X)}, {Id(U1)})",
        Documento(D1, S1, 1, "confirmado", 100m, 16m, 0m, 116m, 0m, "2026-03-10"),
        Documento(D2, S1, 2, "cancelado", 200m, 32m, 0m, 0m, 0m, "2026-03-10"),
        Documento(D3, S1, 3, "confirmado", 50m, 8m, 29m, 0m, 29m, "2026-03-11"),
        Documento(DeS2, S2, 1, "confirmado", 999m, 0m, 999m, 0m, 0m, "2026-03-10"),
        Linea(0x401, D1, S1), Linea(0x402, D2, S1), Linea(0x403, D3, S1), Linea(0x409, DeS2, S2),
        $"INSERT INTO ven_documento_linea_impuesto (id, empresa_id, linea_id, numero, clave, nombre, tasa, monto) VALUES ({Nuevo(0x501)}, {Id(E1)}, {Nuevo(0x401)}, 1, 'IVA', 'Impuesto ficticio', 16, 16.000001)",
        $"INSERT INTO ven_documento_linea_autorizacion (id, empresa_id, linea_id, accion, excepcion, autorizacion_id, autorizador_id, heredada) VALUES ({Nuevo(0x502)}, {Id(E1)}, {Nuevo(0x401)}, 'ven.descuento.autorizar', 'descuento', {Id(X)}, {Id(U1)}, 1)",
        "INSERT INTO ven_documento_pago_aplicado (id, empresa_id, sucursal_id, documento_id, tipo, importe, saldo_resultante, pagado_resultante, creado_en, creado_por) VALUES "
            + $"({Nuevo(0x601)}, {Id(E1)}, {Id(S1)}, {Id(D1)}, 'pago', 116.00, 0, 116.00, {C}, {Id(U1)})",
        "INSERT INTO ven_anticipo (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, importe, moneda, creado_en, creado_por) VALUES "
            + $"({Nuevo(0x701)}, {Id(E1)}, {Id(S1)}, 'AN', 1, 'AN-1', {Id(X)}, 'Cliente ficticio', 75.50, 'MXN', {C}, {Id(U1)})",
        "INSERT INTO ven_cancelacion (id, empresa_id, sucursal_id, documento_id, motivo_id, importe, observaciones, creado_en, creado_por) VALUES "
            + $"({Nuevo(0x801)}, {Id(E1)}, {Id(S1)}, {Id(D2)}, {Id(X)}, 232.00, 'Cancelada a peticion ficticia (IT-551)', '2026-03-11 03:00:00.000', {Id(U1)})",
        "INSERT INTO ven_devolucion (id, empresa_id, sucursal_id, documento_id, folio_serie, folio_numero, folio, resolucion, motivo_id, importe, importe_caja, observaciones, creado_en, creado_por) VALUES "
            + $"({Nuevo(0x901)}, {Id(E1)}, {Id(S1)}, {Id(D3)}, 'DV', 1, 'DV-1', 'reembolso', {Id(X)}, 29.00, 29.00, 'Pieza ficticia devuelta (IT-551)', '2026-03-11 18:00:00.000', {Id(U1)})",
        "INSERT INTO ven_devolucion_linea (id, empresa_id, sucursal_id, devolucion_id, documento_id, linea_id, numero, concepto_id, cantidad, importe, base, destino, creado_en) VALUES "
            + $"({Nuevo(0x902)}, {Id(E1)}, {Id(S1)}, {Nuevo(0x901)}, {Id(D3)}, {Nuevo(0x403)}, 1, {Id(X)}, 1, 29.00, 25.00, 'noReingresa', {C})",
        $"INSERT INTO ven_devolucion_linea_impuesto (id, empresa_id, devolucion_linea_id, numero, clave, nombre, tasa, monto) VALUES ({Nuevo(0x903)}, {Id(E1)}, {Nuevo(0x902)}, 1, 'IVA', 'Impuesto ficticio', 16, 4.00)",
        $"INSERT INTO ven_anticipo_aplicacion (id, empresa_id, sucursal_id, anticipo_id, tipo, documento_id, importe, creado_en) VALUES ({Id(Original)}, {Id(E1)}, {Id(S1)}, {Nuevo(0x701)}, 'aplicacion', {Id(D1)}, 30.00, {C})",
        "INSERT INTO ven_anticipo_aplicacion (id, empresa_id, sucursal_id, anticipo_id, tipo, documento_id, importe, compensa_a_id, creado_en) VALUES "
            + $"({Id(Reversa)}, {Id(E1)}, {Id(S1)}, {Nuevo(0x701)}, 'aplicacion', {Id(D1)}, 10.00, {Id(Original)}, {C})",
    ];

    /// <summary>Lo de S2 que cuelga de una línea: una fila en cada tabla hija sin sucursal, con sus padres.</summary>
    private static List<string> HijasDeLaOtraSucursal() =>
    [
        "INSERT INTO ven_cotizacion (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, vigente_hasta, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, total, huella, "
            + $"creado_en, creado_por) VALUES ({Nuevo(0xb01)}, {Id(E1)}, {Id(S2)}, 'CO', 2, 'CO-2', {Id(X)}, 'Cliente ficticio', '2026-03-25', 'MXN', 1, 50.00, 0, 8.00, 58.00, REPEAT('c', 64), {C}, {Id(U1)})",
        "INSERT INTO ven_cotizacion_linea (id, empresa_id, sucursal_id, cotizacion_id, numero, concepto_id, tipo_concepto, codigo, descripcion, unidad_clave, unidad_nombre, cantidad, lista_precio_id, precio_lista, "
            + $"precio_aplicado, base, importe) VALUES ({Nuevo(0xb02)}, {Id(E1)}, {Id(S2)}, {Nuevo(0xb01)}, 1, {Id(X)}, 'producto', 'LV-ART', 'Artículo ficticio', 'PZA', 'Pieza', 1, {Id(X)}, 58, 58, 50, 58)",
        $"INSERT INTO ven_cotizacion_linea_impuesto (id, empresa_id, linea_id, numero, clave, nombre, tasa, monto) VALUES ({Nuevo(0xb03)}, {Id(E1)}, {Nuevo(0xb02)}, 1, 'IVA', 'Impuesto ficticio', 16, 8)",
        $"INSERT INTO ven_cotizacion_linea_autorizacion (id, empresa_id, linea_id, accion, excepcion, autorizacion_id, autorizador_id) VALUES ({Nuevo(0xb04)}, {Id(E1)}, {Nuevo(0xb02)}, 'ven.precio.autorizar', 'precio', {Id(X)}, {Id(U1)})",
        $"INSERT INTO ven_documento_linea_impuesto (id, empresa_id, linea_id, numero, clave, nombre, tasa, monto) VALUES ({Nuevo(0xb05)}, {Id(E1)}, {Nuevo(0x409)}, 1, 'IVA', 'Impuesto ficticio', 16, 500)",
        $"INSERT INTO ven_documento_linea_autorizacion (id, empresa_id, linea_id, accion, excepcion, autorizacion_id, autorizador_id, heredada) VALUES ({Nuevo(0xb06)}, {Id(E1)}, {Nuevo(0x409)}, 'ven.descuento.autorizar', 'descuento', {Id(X)}, {Id(U1)}, 0)",
        "INSERT INTO ven_devolucion (id, empresa_id, sucursal_id, documento_id, folio_serie, folio_numero, folio, resolucion, motivo_id, importe, importe_caja, creado_en, creado_por) VALUES "
            + $"({Nuevo(0xb07)}, {Id(E1)}, {Id(S2)}, {Id(DeS2)}, 'DV', 2, 'DV-2', 'reembolso', {Id(X)}, 29.00, 29.00, '2026-03-11 18:00:00.000', {Id(U1)})",
        "INSERT INTO ven_devolucion_linea (id, empresa_id, sucursal_id, devolucion_id, documento_id, linea_id, numero, concepto_id, cantidad, importe, base, destino, creado_en) VALUES "
            + $"({Nuevo(0xb08)}, {Id(E1)}, {Id(S2)}, {Nuevo(0xb07)}, {Id(DeS2)}, {Nuevo(0x409)}, 1, {Id(X)}, 1, 29.00, 25.00, 'noReingresa', {C})",
        $"INSERT INTO ven_devolucion_linea_impuesto (id, empresa_id, devolucion_linea_id, numero, clave, nombre, tasa, monto) VALUES ({Nuevo(0xb09)}, {Id(E1)}, {Nuevo(0xb08)}, 1, 'IVA', 'Impuesto ficticio', 16, 4.00)",
    ];

    private static async Task SqlAsync(EscenarioCore e, IEnumerable<string> sentencias)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        foreach (var sql in sentencias)
        {
            _ = await new MySqlCommand(sql, conexion).ExecuteNonQueryAsync();
        }
    }

    private async Task<EscenarioCore> BaseAsync(params IEnumerable<string>[] datos)
    {
        var e = await EscenarioCore.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await SqlAsync(e, [.. Nucleo(), .. Padres(), .. datos.SelectMany(d => d)]);
        return e;
    }

    private static Task<T> ConExportadorAsync<T>(EscenarioCore e, Func<IExportadorDeLineaBase, Task<T>> trabajo) =>
        e.EnOperacionAsync(s => trabajo(s.GetServices<IExportadorDeLineaBase>().OfType<ExportadorDeLineaBaseDeVentas>().Single()));

    private static Task<List<BloqueDeLineaBase>> ExportarAsync(EscenarioCore e) =>
        ConExportadorAsync(e, async x =>
        {
            var bloques = new List<BloqueDeLineaBase>();
            await foreach (var b in x.ExportarAsync(Guid.Parse(E1), Guid.Parse(S1), CancellationToken.None))
            {
                bloques.Add(b);
            }

            return bloques;
        });

    private static Task<TotalesDeModulo> TotalesAsync(EscenarioCore e, DateOnly desde, DateOnly hasta) =>
        ConExportadorAsync(e, x => x.TotalesAsync(Guid.Parse(S1), desde, hasta, CancellationToken.None));

    /// <summary>Carga los bloques en UNA transacción, como el cierre de la línea base: si un bloque lanza, no queda nada.</summary>
    private static Task CargarAsync(EscenarioCore e, IEnumerable<BloqueDeLineaBase> bloques, ContextoDeCarga contexto) =>
        e.EnOperacionAsync(async s =>
        {
            var exportador = s.GetServices<IExportadorDeLineaBase>().OfType<ExportadorDeLineaBaseDeVentas>().Single();
            _ = await s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
                async ct =>
                {
                    foreach (var b in bloques)
                    {
                        await exportador.CargarAsync(b, contexto, ct);
                    }

                    return Resultado.Correcto();
                },
                CancellationToken.None);
            return 0;
        });

    private static string TablaDe(BloqueDeLineaBase b) => JsonElement.Parse(b.Contenido).GetProperty("tabla").GetString()!;

    /// <summary>Todo lo de S1 (y las reglas), fila por fila y con todas las columnas.</summary>
    private static async Task<List<string>> FotoAsync(EscenarioCore e)
    {
        var filas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        foreach (var tabla in Tablas)
        {
            var filtro = tabla switch
            {
                "ven_documento" => $" WHERE sucursal_id = {Id(S1)}",
                "ven_documento_linea" => $" WHERE sucursal_id = {Id(S1)}",
                _ => $" WHERE id NOT IN ({string.Join(", ", HijasDeS2.Concat(PadresDeS2).Select(Id))})",
            };
            await using var lector = await new MySqlCommand($"SELECT * FROM {tabla}{filtro} ORDER BY id", conexion).ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                filas.Add(tabla + "|" + string.Join("|", Enumerable.Range(0, lector.FieldCount).Select(i => lector.IsDBNull(i)
                    ? "NULL"
                    : lector.GetValue(i) switch
                    {
                        byte[] b => Convert.ToHexString(b),
                        DateTime f => f.ToString("O", CultureInfo.InvariantCulture),
                        var v => Convert.ToString(v, CultureInfo.InvariantCulture)!,
                    })));
            }
        }

        return filas;
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_SYN_8_6_VEN_01_la_linea_base_viaja_en_orden_de_carga_con_las_reglas_se_carga_igual_y_repetir_no_cambia_nada()
    {
        // 501 reglas: dos bloques.
        var reglas = "SET SESSION cte_max_recursion_depth = 5000; INSERT INTO ven_regla_descuento (id, empresa_id, tipo, nombre, concepto_id, porcentaje, vigente_desde, activa, creado_en) "
            + "WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 500) "
            + $"SELECT UUID_TO_BIN(CONCAT('00000000-0000-7000-8000-0000429', LPAD(HEX(i), 5, '0'))), {Id(E1)}, 'producto', CONCAT('Regla ', i), {Id(X)}, 1, {C}, 1, {C} FROM n";
        using var sucursal = await BaseAsync(VentasDeLaSucursal(), HijasDeLaOtraSucursal(), [reglas]);
        using var central = await BaseAsync();

        var bloques = await ExportarAsync(sucursal);

        Assert.Equal(Enumerable.Range(1, bloques.Count), bloques.Select(b => b.Numero));
        Assert.All(bloques, b => Assert.Equal("ven", b.Modulo));
        Assert.Equal(Tablas, bloques.Select(TablaDe).Distinct());
        Assert.Equal([500, 1], bloques.Where(b => TablaDe(b) == "ven_regla_descuento").Select(b => JsonElement.Parse(b.Contenido).GetProperty("filas").GetArrayLength()));
        Assert.All(bloques, b => Assert.DoesNotContain(DeS2, b.Contenido, StringComparison.Ordinal));
        Assert.All(HijasDeS2.Concat(PadresDeS2), id => Assert.All(bloques, b => Assert.DoesNotContain(id, b.Contenido, StringComparison.Ordinal)));

        // Ninguna columna se queda atrás: cada bloque trae exactamente las columnas no calculadas de su tabla.
        foreach (var bloque in bloques)
        {
            var enviadas = JsonElement.Parse(bloque.Contenido).GetProperty("filas")[0].EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal);
            var delEsquema = await sucursal.ConsultarEscalarAsync<string>(
                $"SELECT GROUP_CONCAT(column_name ORDER BY BINARY column_name SEPARATOR ',') FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = '{TablaDe(bloque)}' AND extra NOT LIKE '%GENERATED%'");
            Assert.Equal(delEsquema, string.Join(',', enviadas));
        }

        await CargarAsync(central, bloques, Contexto);

        var foto = await FotoAsync(sucursal);
        Assert.Equal(foto, await FotoAsync(central));
        var totales = await TotalesAsync(sucursal, DateOnly.MinValue, DateOnly.MaxValue);
        Assert.Equal(totales.Totales, (await TotalesAsync(central, DateOnly.MinValue, DateOnly.MaxValue)).Totales);
        Assert.Equal(501m, totales.Totales["filas.ven_regla_descuento"]);
        Assert.Equal(3m, totales.Totales["filas.ven_documento_linea"]);
        Assert.All(
            new[] { "cotizacion_linea_impuesto", "cotizacion_linea_autorizacion", "documento_linea_impuesto", "documento_linea_autorizacion", "devolucion_linea_impuesto" },
            t => Assert.Equal(1m, totales.Totales["filas.ven_" + t]));
        Assert.Equal(16.000001m, totales.Totales["importeImpuestosDeLineas"]);

        await CargarAsync(central, bloques, Contexto);
        Assert.Equal(foto, await FotoAsync(central));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_un_bloque_de_otra_sucursal_un_id_ajeno_o_unas_lineas_sin_documento_se_rechazan_completos()
    {
        using var sucursal = await BaseAsync(VentasDeLaSucursal());
        using var central = await BaseAsync();
        var bloques = await ExportarAsync(sucursal);
        var documentos = bloques.Single(b => TablaDe(b) == "ven_documento");
        var lineas = bloques.Single(b => TablaDe(b) == "ven_documento_linea");

        async Task RechazaAsync(IEnumerable<BloqueDeLineaBase> carga, ContextoDeCarga contexto, string motivo)
        {
            var antes = await FotoAsync(central);
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => CargarAsync(central, carga, contexto));
            Assert.StartsWith("ven.linea_base.rechazada", error.Message, StringComparison.Ordinal);
            Assert.Contains(motivo, error.Message, StringComparison.Ordinal);
            Assert.Equal(antes, await FotoAsync(central));
        }

        // Las líneas no entran antes que su documento.
        await RechazaAsync([lineas, documentos], Contexto, "no se ha cargado");

        // El bloque es de S1 y quien lo sube es S2; o trae una sola fila de S2.
        await RechazaAsync([documentos], Contexto with { SucursalId = Guid.Parse(S2) }, "otra empresa o sucursal");
        var mezclado = documentos.Contenido.Replace($"\"id\":\"{D3}\",\"empresa_id\":\"{E1}\",\"sucursal_id\":\"{S1}\"", $"\"id\":\"{D3}\",\"empresa_id\":\"{E1}\",\"sucursal_id\":\"{S2}\"", StringComparison.Ordinal);
        Assert.NotEqual(documentos.Contenido, mezclado);
        await RechazaAsync([documentos with { Contenido = mezclado }], Contexto, "otra empresa o sucursal");

        // En el central el identificador de D1 ya es de S2.
        await SqlAsync(central, [Documento(D1, S2, 7, "confirmado", 1m, 0m, 1m, 0m, 0m, "2026-03-10")]);
        await RechazaAsync([documentos], Contexto, "un identificador ya es de otra");

        // Y las líneas de D1, que en el central es de S2, tampoco entran.
        await RechazaAsync([lineas], Contexto, "apunta a una fila de otra empresa o sucursal");
    }

    [Fact(Timeout = 240_000)]
    public async Task SYN_002_8_10_los_totales_dan_numero_e_importe_por_dia_local_y_restan_cancelados_y_devoluciones()
    {
        using var sucursal = await BaseAsync(VentasDeLaSucursal());

        static void Comprobar(TotalesDeModulo t, int ventas, decimal importe, int cancelaciones, decimal cancelado, int devoluciones, decimal devuelto, decimal neto)
        {
            Assert.Equal("ven", t.Modulo);
            Assert.Equal(
                (ventas, importe, cancelaciones, cancelado, devoluciones, devuelto, neto),
                ((int)t.Totales["ventas"], t.Totales["importeVentas"], (int)t.Totales["cancelaciones"], t.Totales["importeCancelaciones"], (int)t.Totales["devoluciones"], t.Totales["importeDevoluciones"], t.Totales["importeNeto"]));
        }

        // La cancelación de las 03:00 UTC del 11 es del 10 en la sucursal.
        var dia10 = await TotalesAsync(sucursal, new DateOnly(2026, 3, 10), new DateOnly(2026, 3, 10));
        Comprobar(dia10, 2, 348m, 1, 232m, 0, 0m, 116m);
        Assert.Equal(7, dia10.Totales.Count);
        Comprobar(await TotalesAsync(sucursal, new DateOnly(2026, 3, 11), new DateOnly(2026, 3, 11)), 1, 58m, 0, 0m, 1, 29m, 29m);

        var todo = await TotalesAsync(sucursal, DateOnly.MinValue, DateOnly.MaxValue);
        Comprobar(todo, 3, 406m, 1, 232m, 1, 29m, 145m);
        Assert.Equal(
            (29m, 116m, 116m, 58m, 75.5m, 40m),
            (todo.Totales["saldoPorPagar"], todo.Totales["importePagado"], todo.Totales["importePagosAplicados"], todo.Totales["importeCotizado"], todo.Totales["importeDeAnticipos"], todo.Totales["importeAplicadoDeAnticipos"]));
    }

    private sealed class DespuesDelCorte : IObservadorDeLineaBase
    {
        public Func<Task>? Hacer { get; set; }

        public Task DespuesDelCorteAsync(long corte, CancellationToken cancelacion) => Hacer?.Invoke() ?? Task.CompletedTask;
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_SYN_71_con_ventas_reales_en_curso_ninguna_falta_ni_se_cuenta_dos_veces_alrededor_del_corte()
    {
        var gancho = new DespuesDelCorte();
        await using var e = await SucursalEnlazada.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, sucursal: EscenarioInventarios.Ajustes, serviciosSucursal: s => s.AddSingleton<IObservadorDeLineaBase>(gancho));
        var s = e.Sucursal;

        // La sucursal operaba antes del enlace: con el enlace vigente CAT no deja escribir, así que se aparta mientras se dan de alta los datos.
        var estado = await s.ConsultarEscalarAsync<string>("SELECT estado FROM syn_enlace WHERE vigente = 1");
        await s.EjecutarAsync("UPDATE syn_enlace SET estado = 'revocado' WHERE vigente = 1");
        var tienda = await s.TiendaAsync();
        var producto = await s.ProductoAsync(tienda, "LBV-1", 231.47m, existencia: 40m);
        await s.EjecutarAsync($"UPDATE syn_enlace SET estado = '{estado}' WHERE id = UUID_TO_BIN('{e.EnlaceId}')");
        Assert.Equal(1, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_enlace WHERE vigente = 1"));

        async Task VenderAsync(decimal cantidad)
        {
            var r = await s.CalcularYVenderAsync(tienda.Admin, EscenarioVentas.NuevoId(), [new LineaDePrueba(producto, cantidad)]);
            Assert.True(r.Estado == System.Net.HttpStatusCode.Created, r.Texto);
        }

        await VenderAsync(1m);
        await VenderAsync(2m);
        gancho.Hacer = () => VenderAsync(3m);

        var tomada = await e.EnAlcanceAsync(p => p.GetRequiredService<TomarLineaBase>().EjecutarAsync(CancellationToken.None));
        Assert.True(tomada.EsCorrecto, tomada.Error?.Codigo);
        var subida = await e.EnAlcanceAsync(p => p.GetRequiredService<SubirLineaBase>().EjecutarAsync(CancellationToken.None));
        Assert.True(subida.Vuelta == VueltaDeLineaBase.Aceptada, subida.Diferencias);
        const string Ventas = "SELECT COUNT(*) FROM ven_documento";
        Assert.Equal((3, 2), (await e.EnSucursalAsync(Ventas), await e.EnCentralAsync(Ventas)));

        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(EscenarioDeSesion.SucursalId);

        foreach (var consulta in new[]
        {
            Ventas, "SELECT COUNT(*) FROM ven_documento_linea", "SELECT CAST(SUM(total) * 100 AS SIGNED) FROM ven_documento", "SELECT CAST(SUM(cantidad) * 10000 AS SIGNED) FROM ven_documento_linea",
        })
        {
            Assert.Equal(await e.EnSucursalAsync(consulta), await e.EnCentralAsync(consulta));
        }

        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_entrada WHERE tipo LIKE 'ven.%' AND estado <> 'aplicado'"));
    }
}
