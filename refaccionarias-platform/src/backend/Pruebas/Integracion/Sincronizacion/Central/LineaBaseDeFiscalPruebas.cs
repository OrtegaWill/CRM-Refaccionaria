using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion.Sincronizacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-666 (SPEC-SYN-002 §7.2, §8.6 y §8.10; BR-CORE-001, DEC-265, DEC-276): línea base y totales de conciliación de FIS. La sucursal (base B) exporta y el central (base A) carga. Literales
/// propios (L4); datos 100 % ficticios, sin timbres: los comprobantes y su XML se escriben aquí. Sucursales S1 (la que viaja) y S2, de la misma empresa; zona America/Mexico_City (UTC-6).
/// </summary>
public sealed class LineaBaseDeFiscalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string O1 = "00000000-0000-7000-8000-000066600001";
    private const string E1 = "00000000-0000-7000-8000-000066600002";
    private const string S1 = "00000000-0000-7000-8000-000066600003";
    private const string S2 = "00000000-0000-7000-8000-000066600004";
    private const string U1 = "00000000-0000-7000-8000-000066600005";
    private const string X = "00000000-0000-7000-8000-0000666000ff";
    private const string V1 = "00000000-0000-7000-8000-000066600010";
    private const string V2 = "00000000-0000-7000-8000-000066600011";
    private const string Ce = "00000000-0000-7000-8000-000066600012";
    private const string C = "'2026-03-10 18:00:00.000'";

    /// <summary>Marcas de lo que nunca debe viajar (DEC-276): bytes del certificado, de la llave cifrada y de la credencial del proveedor.</summary>
    private const string MarcaCertificado = "C3C3C3C3666CE1";
    private const string MarcaLlave = "11AAEE666FF0";
    private const string MarcaCredencial = "CDCD666CDCD0";

    private static readonly ContextoDeCarga Contexto = new(Guid.Parse(O1), Guid.Parse(E1), Guid.Parse(S1));

    private static readonly string[] Tablas =
        ["fis_comprobante", "fis_comprobante_concepto", "fis_comprobante_impuesto", "fis_comprobante_documento", "fis_comprobante_relacion", "fis_comprobante_xml"];

    private static string Id(string guid) => $"UUID_TO_BIN('{guid}')";

    private static string G(int n) => $"00000000-0000-7000-8000-000066{n:x6}";

    private static string N(int n) => Id(G(n));

    private static string Fila(string sucursal) => $"{Id(E1)}, {Id(sucursal)}";

    private static List<string> Nucleo() =>
    [
        $"INSERT INTO core_organizacion (id, nombre, activo, creado_en) VALUES ({Id(O1)}, 'Organización Ficticia FIS', 1, {C})",
        "INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, activo, creado_en) VALUES "
            + $"({Id(E1)}, {Id(O1)}, 'Empresa Ficticia FIS', 'AAA010101AAA', 'MXN', 'America/Mexico_City', 1, 1, {C})",
        $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Id(S1)}, {Id(E1)}, 'LF1', 'Sucursal ficticia uno', {C}), ({Id(S2)}, {Id(E1)}, 'LF2', 'Sucursal ficticia dos', {C})",
        $"INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, creado_en) VALUES ({Id(U1)}, {Id(O1)}, 'ficticio.fis', 'Persona Ficticia', 'x', {C})",
    ];

    /// <summary>Las ventas que amparan los comprobantes: en el central ya llegaron con la línea base de VEN (va antes que FIS).</summary>
    private static List<string> Ventas() =>
    [
        $"INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, nombre_busqueda, creado_en) VALUES ({Id(X)}, {Id(E1)}, 'fisica', 'Cliente ficticio', 'cliente ficticio', {C})",
        .. new[] { (0x801, S1, 1), (0x802, S2, 2) }.Select(d =>
            "INSERT INTO ven_documento (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, estado, vendedor_id, moneda, precios_con_impuesto, subtotal, "
            + "descuento_total, impuestos, total, importe_pagado, importe_devuelto, saldo_por_pagar, fecha_local, huella, creado_en, creado_por) VALUES "
            + $"({N(d.Item1)}, {Fila(d.Item2)}, 'LF', {d.Item3}, 'LF-{d.Item3}', {Id(X)}, 'Cliente ficticio', 'confirmado', {Id(U1)}, 'MXN', 1, 2084.16, 0, 333.47, 2417.63, 2417.63, 0, 0, "
            + $"'2026-03-10', REPEAT('a', 64), {C}, {Id(U1)})"),
    ];

    /// <summary>La versión de catálogo (identidad y vigencia) y lo que nunca viaja: el certificado con su llave y la credencial del proveedor.</summary>
    private static List<string> Configuracion(string version, string publicado = "2026-11-01") =>
    [
        $"INSERT INTO fis_catalogo_version (id, nombre_archivo, sha256, publicado_en, estado, filas, creado_en) VALUES ({Id(version)}, 'catalogo-666.zip', UNHEX(SHA2('666', 256)), '{publicado}', 'vigente', 17, {C})",
        "INSERT INTO fis_certificado (id, empresa_id, numero, rfc, nombre, vigente_desde, vigente_hasta, certificado, llave_cifrada, nonce, etiqueta, version_llave, estado, creado_en) VALUES "
            + $"({Id(Ce)}, {Id(E1)}, '30001000000500000666', 'AAA010101AAA', 'EMPRESA INVENTADA', '2026-01-01', '2030-01-01', X'{MarcaCertificado}', X'{MarcaLlave}', X'000000000000000000000666', "
            + $"X'00000000000000000000000000000666', 1, 'activo', {C})",
        "INSERT INTO fis_credencial (id, empresa_id, proveedor, ambiente, contenido_cifrado, nonce, etiqueta, version_llave, creado_en) VALUES "
            + $"({N(0x13)}, {Id(E1)}, 'simulado', 'simulado', X'{MarcaCredencial}', X'000000000000000000000666', X'00000000000000000000000000000666', 1, {C})",
    ];

    private static string Comprobante(
        int n, string sucursal, string tipo, string estado, string folio, string version, string creado, string? uuid = null, int? sustituye = null, int? reintento = null) =>
        "INSERT INTO fis_comprobante (id, empresa_id, sucursal_id, tipo, estado, ambiente, proveedor, serie, folio, fecha, zona_horaria, emisor_rfc, emisor_nombre, emisor_regimen, lugar_expedicion, "
        + "receptor_rfc, receptor_nombre, receptor_regimen, receptor_codigo_postal, uso_cfdi, forma_pago, metodo_pago, moneda, subtotal, descuento, impuestos, total, certificado_id, "
        + "certificado_numero, catalogo_version_id, sustituye_a_id, reintento_de_id, uuid, timbrado_en, creado_en, creado_por, version) VALUES "
        + $"({N(n)}, {Fila(sucursal)}, '{tipo}', '{estado}', 'simulado', 'simulado', 'LF-', '{folio}', '2026-03-10 12:00:00', 'America/Mexico_City', 'AAA010101AAA', 'EMPRESA INVENTADA', "
        + "'601', '06600', 'BBB010101BBA', 'RECEPTOR INVENTADO', '601', '06600', 'G03', '01', 'PUE', 'MXN', 2084.16, 0, 333.47, 2417.63, "
        + $"{Id(Ce)}, '30001000000500000666', {Id(version)}, {(sustituye is null ? "NULL" : N(sustituye.Value))}, {(reintento is null ? "NULL" : N(reintento.Value))}, "
        + $"{(uuid is null ? "NULL" : $"'{uuid}'")}, {(uuid is null ? "NULL" : $"'{creado}'")}, '{creado}', {Id(U1)}, 3)";

    private static string Concepto(int n, string sucursal, int comprobante) =>
        "INSERT INTO fis_comprobante_concepto (id, empresa_id, sucursal_id, comprobante_id, numero, clave_producto, no_identificacion, cantidad, clave_unidad, descripcion, valor_unitario, importe, "
        + $"descuento, base, objeto_impuesto, creado_en) VALUES ({N(n)}, {Fila(sucursal)}, {N(comprobante)}, 1, '01010101', 'FIS-666', 1.5, 'H87', 'Pieza ficticia', 1389.440000, 2084.16, 0, "
        + $"2084.16, '02', {C})";

    private static string Impuesto(int n, string sucursal, int concepto) =>
        "INSERT INTO fis_comprobante_impuesto (id, empresa_id, sucursal_id, concepto_id, numero, base, impuesto_sat, tipo_factor, tasa_o_cuota, importe, creado_en) VALUES "
        + $"({N(n)}, {Fila(sucursal)}, {N(concepto)}, 1, 2084.16, '002', 'Tasa', 0.160000, 333.4656, {C})";

    private static string Xml(int n, string sucursal, int comprobante, string tipo) =>
        "INSERT INTO fis_comprobante_xml (id, empresa_id, sucursal_id, comprobante_id, tipo, numero, contenido, sha256, creado_en) VALUES "
        + $"({N(n)}, {Fila(sucursal)}, {N(comprobante)}, '{tipo}', 1, '<{tipo}666 n=\"{n}\"/>', UNHEX(SHA2('<{tipo}666 n=\"{n}\"/>', 256)), {C})";

    /// <summary>
    /// En S1: factura timbrada (0x101) con documento, sellado y timbrado; una cancelada (0x1a2) con acuse y su sustituto timbrado (0x103), con identificador MENOR que el original pero
    /// creado después; un egreso relacionado con la factura (0x104); uno pendiente en la cola (0x105, D1). En S2, otra factura (0x109).
    /// </summary>
    private static List<string> Comprobantes(string version = V1) =>
    [
        Comprobante(0x101, S1, "ingreso", "timbrado", "1", version, "2026-03-10 18:00:00.000", "66600000-0000-4000-8000-000000000101"),
        Comprobante(0x1a2, S1, "ingreso", "cancelado", "2", version, "2026-03-10 19:00:00.000", "66600000-0000-4000-8000-0000000001a2"),
        Comprobante(0x103, S1, "ingreso", "timbrado", "3", version, "2026-03-11 18:00:00.000", "66600000-0000-4000-8000-000000000103", sustituye: 0x1a2),
        Comprobante(0x104, S1, "egreso", "timbrado", "4", version, "2026-03-11 19:00:00.000", "66600000-0000-4000-8000-000000000104"),
        Comprobante(0x105, S1, "ingreso", "pendiente", "5", version, "2026-03-11 20:00:00.000"),
        Comprobante(0x109, S2, "ingreso", "timbrado", "9", version, "2026-03-10 18:00:00.000", "66600000-0000-4000-8000-000000000109"),
        Concepto(0x201, S1, 0x101), Concepto(0x202, S1, 0x1a2), Concepto(0x203, S1, 0x103), Concepto(0x204, S1, 0x104), Concepto(0x205, S1, 0x105), Concepto(0x209, S2, 0x109),
        Impuesto(0x301, S1, 0x201), Impuesto(0x303, S1, 0x203), Impuesto(0x309, S2, 0x209),
        "INSERT INTO fis_comprobante_documento (id, empresa_id, sucursal_id, comprobante_id, documento_venta_id, documento_folio, papel, total, creado_en) VALUES "
            + $"({N(0x401)}, {Fila(S1)}, {N(0x101)}, {N(0x801)}, 'LF-1', 'ampara', 2417.63, {C}), ({N(0x409)}, {Fila(S2)}, {N(0x109)}, {N(0x802)}, 'LF-2', 'ampara', 2417.63, {C})",
        "INSERT INTO fis_comprobante_relacion (id, empresa_id, sucursal_id, comprobante_id, relacionado_id, uuid_relacionado, tipo_relacion, creado_en) VALUES "
            + $"({N(0x501)}, {Fila(S1)}, {N(0x104)}, {N(0x101)}, '66600000-0000-4000-8000-000000000101', '01', {C})",
        Xml(0x601, S1, 0x101, "sellado"), Xml(0x602, S1, 0x101, "timbrado"), Xml(0x603, S1, 0x1a2, "timbrado"), Xml(0x604, S1, 0x1a2, "acuse"), Xml(0x605, S1, 0x103, "timbrado"),
        Xml(0x606, S1, 0x104, "timbrado"), Xml(0x607, S1, 0x105, "sellado"), Xml(0x609, S2, 0x109, "timbrado"),
        "INSERT INTO fis_cola (id, empresa_id, sucursal_id, operacion, comprobante_id, estado, proximo_en, creado_en) VALUES "
            + $"({N(0x701)}, {Fila(S1)}, 'timbrar', {N(0x105)}, 'pendiente', {C}, {C})",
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
        await SqlAsync(e, [.. Nucleo(), .. datos.SelectMany(d => d)]);
        return e;
    }

    private static Task<T> ConExportadorAsync<T>(EscenarioCore e, Func<IExportadorDeLineaBase, Task<T>> trabajo) =>
        e.EnOperacionAsync(s => trabajo(s.GetServices<IExportadorDeLineaBase>().OfType<ExportadorDeLineaBaseDeFiscal>().Single()));

    private static Task<List<BloqueDeLineaBase>> ExportarAsync(EscenarioCore e, string sucursal = S1) =>
        ConExportadorAsync(e, async x =>
        {
            var bloques = new List<BloqueDeLineaBase>();
            await foreach (var b in x.ExportarAsync(Guid.Parse(E1), Guid.Parse(sucursal), CancellationToken.None))
            {
                bloques.Add(b);
            }

            return bloques;
        });

    private static Task<TotalesDeModulo> TotalesAsync(EscenarioCore e, DateOnly desde, DateOnly hasta, string sucursal = S1) =>
        ConExportadorAsync(e, x => x.TotalesAsync(Guid.Parse(sucursal), desde, hasta, CancellationToken.None));

    /// <summary>Carga los bloques en UNA transacción, como el cierre de la línea base: si un bloque lanza, no queda nada.</summary>
    private static Task CargarAsync(EscenarioCore e, IEnumerable<BloqueDeLineaBase> bloques, ContextoDeCarga contexto) =>
        e.EnOperacionAsync(async s =>
        {
            var exportador = s.GetServices<IExportadorDeLineaBase>().OfType<ExportadorDeLineaBaseDeFiscal>().Single();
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

    /// <summary>Lo de una sucursal, fila por fila con todas las columnas (del XML, el timbrado y el acuse); en la de comprobantes, sin la versión de catálogo, que el central puede reasignar.</summary>
    private static async Task<List<string>> FotoAsync(EscenarioCore e, string sucursal = S1)
    {
        var filas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        foreach (var tabla in Tablas)
        {
            var filtro = tabla == "fis_comprobante_xml" ? " AND tipo IN ('timbrado', 'acuse')" : string.Empty;
            await using var lector = await new MySqlCommand($"SELECT * FROM {tabla} WHERE sucursal_id = {Id(sucursal)}{filtro} ORDER BY id", conexion).ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                filas.Add(tabla + "|" + string.Join("|", Enumerable.Range(0, lector.FieldCount).Where(i => lector.GetName(i) is not ("catalogo_version_id" or "certificado_id")).Select(i =>
                    lector.IsDBNull(i)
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
    public async Task AC_SYN_8_6_FIS_01_la_linea_base_viaja_en_orden_de_carga_sin_secretos_se_carga_igual_y_repetir_no_cambia_nada()
    {
        // 501 conceptos más: dos bloques de conceptos.
        var muchos = "SET SESSION cte_max_recursion_depth = 5000; INSERT INTO fis_comprobante_concepto (id, empresa_id, sucursal_id, comprobante_id, numero, clave_producto, no_identificacion, cantidad, "
            + "clave_unidad, descripcion, valor_unitario, importe, descuento, base, objeto_impuesto, creado_en) WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 496) "
            + $"SELECT UUID_TO_BIN(CONCAT('00000000-0000-7000-8000-0000669', LPAD(HEX(i), 5, '0'))), {Fila(S1)}, {N(0x105)}, i + 1, '01010101', 'FIS-666', 1, 'H87', 'Ficticio', 0.01, 0.01, 0, 0.01, '02', {C} FROM n";
        using var sucursal = await BaseAsync(Ventas(), Configuracion(V1), Comprobantes(), [muchos]);
        using var central = await BaseAsync(Ventas());

        var bloques = await ExportarAsync(sucursal);

        Assert.Equal(Enumerable.Range(1, bloques.Count), bloques.Select(b => b.Numero));
        Assert.All(bloques, b => Assert.Equal("fis", b.Modulo));
        Assert.Equal(Tablas, bloques.Select(TablaDe).Distinct());
        Assert.Equal([500, 1], bloques.Where(b => TablaDe(b) == "fis_comprobante_concepto").Select(b => JsonElement.Parse(b.Contenido).GetProperty("filas").GetArrayLength()));

        // El original cancelado va antes que su sustituto aunque su identificador sea mayor; la versión de catálogo viaja como referencia.
        var comprobantes = JsonElement.Parse(bloques.Single(b => TablaDe(b) == "fis_comprobante").Contenido);
        Assert.Equal([G(0x101), G(0x1a2), G(0x103), G(0x104), G(0x105)], comprobantes.GetProperty("filas").EnumerateArray().Select(f => f.GetProperty("id").GetString()));
        Assert.Equal(V1, comprobantes.GetProperty("versiones").EnumerateArray().Single().GetProperty("id").GetString());

        // Nada de S2, ni el XML sellado; y mutación 4 (DEC-276): ni certificado, ni llave, ni credencial, aunque estén en la base.
        Assert.All(new[] { 0x109, 0x209, 0x309, 0x409, 0x601, 0x607, 0x609, 0x701 }.Select(G), id => Assert.All(bloques, b => Assert.DoesNotContain(id, b.Contenido, StringComparison.Ordinal)));
        foreach (var marca in new[] { MarcaCertificado, MarcaLlave, MarcaCredencial })
        {
            var base64 = Convert.ToBase64String(Convert.FromHexString(marca));
            Assert.All(bloques, b => Assert.DoesNotContain(base64, b.Contenido, StringComparison.Ordinal));
            Assert.All(bloques, b => Assert.DoesNotContain(marca, b.Contenido, StringComparison.OrdinalIgnoreCase));
        }

        Assert.All(bloques, b => Assert.DoesNotContain("llave_cifrada", b.Contenido, StringComparison.Ordinal));
        Assert.All(bloques, b => Assert.DoesNotContain("contenido_cifrado", b.Contenido, StringComparison.Ordinal));

        // Cada bloque trae exactamente las columnas no calculadas de su tabla.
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
        Assert.Equal(
            (5m, 501m, 2m, 1m, 1m, 5m),
            (totales.Totales["filas.fis_comprobante"], totales.Totales["filas.fis_comprobante_concepto"], totales.Totales["filas.fis_comprobante_impuesto"],
                totales.Totales["filas.fis_comprobante_documento"], totales.Totales["filas.fis_comprobante_relacion"], totales.Totales["filas.fis_comprobante_xml"]));

        // D1 y DEC-276: el pendiente sube con su estado, pero el central no lo encola; el certificado no llega y la referencia queda nula con el número copiado.
        Assert.Equal("pendiente", await central.ConsultarEscalarAsync<string>($"SELECT estado FROM fis_comprobante WHERE id = {N(0x105)}"));
        Assert.Equal(
            (0L, 0L, 0L, 5L, 1L),
            (await central.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM fis_cola"), await central.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM fis_certificado"),
                await central.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM fis_credencial"),
                await central.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM fis_comprobante WHERE certificado_id IS NULL AND certificado_numero = '30001000000500000666'"),
                await central.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM fis_catalogo_version WHERE id = {Id(V1)} AND estado = 'vigente'")));

        // Mutación 2: cargar dos veces no duplica comprobantes ni conceptos.
        await CargarAsync(central, bloques, Contexto);
        Assert.Equal(foto, await FotoAsync(central));
    }

    [Fact(Timeout = 240_000)]
    public async Task DEC_265_dos_sucursales_con_el_mismo_sha256_de_catalogo_comparten_la_version_y_otro_contenido_se_rechaza()
    {
        // Dos servidores de sucursal de la misma empresa cargaron el mismo archivo de catálogo con distinto identificador.
        using var deS1 = await BaseAsync(Ventas(), Configuracion(V1), Comprobantes(V1));
        using var deS2 = await BaseAsync(Ventas(), Configuracion(V2), Comprobantes(V2));
        using var central = await BaseAsync(Ventas());

        await CargarAsync(central, await ExportarAsync(deS1), Contexto);
        var deLaSegunda = await ExportarAsync(deS2, S2);
        Assert.Equal(V2, JsonElement.Parse(deLaSegunda.Single(b => TablaDe(b) == "fis_comprobante").Contenido).GetProperty("versiones")[0].GetProperty("id").GetString());
        await CargarAsync(central, deLaSegunda, Contexto with { SucursalId = Guid.Parse(S2) });

        Assert.Equal(await FotoAsync(deS2, S2), await FotoAsync(central, S2));
        Assert.Equal(1L, await central.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM fis_catalogo_version"));
        Assert.Equal(6L, await central.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM fis_comprobante WHERE catalogo_version_id = {Id(V1)}"));
        Assert.Equal(1L, await central.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM fis_comprobante WHERE sucursal_id = {Id(S2)}"));
        Assert.Equal(
            (await TotalesAsync(deS2, DateOnly.MinValue, DateOnly.MaxValue, S2)).Totales, (await TotalesAsync(central, DateOnly.MinValue, DateOnly.MaxValue, S2)).Totales);

        // El mismo sha256 con otra fecha de publicación: no es el mismo archivo y el bloque no entra.
        using var otroContenido = await BaseAsync(Ventas(), Configuracion(V2, "2020-01-01"), Comprobantes(V2));
        using var otroCentral = await BaseAsync(Ventas());
        await CargarAsync(otroCentral, await ExportarAsync(deS1), Contexto);
        var conOtroContenido = await ExportarAsync(otroContenido, S2);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => CargarAsync(otroCentral, conOtroContenido, Contexto with { SucursalId = Guid.Parse(S2) }));
        Assert.StartsWith("fis.linea_base.rechazada: trae una versión de catálogo que repite el sha256", error.Message, StringComparison.Ordinal);
        Assert.Equal(0L, await otroCentral.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM fis_comprobante WHERE sucursal_id = {Id(S2)}"));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_un_bloque_de_otra_sucursal_un_id_ajeno_o_filas_sin_su_padre_se_rechazan_completos()
    {
        using var sucursal = await BaseAsync(Ventas(), Configuracion(V1), Comprobantes());
        using var central = await BaseAsync(Ventas());
        var bloques = await ExportarAsync(sucursal);
        var comprobantes = bloques.Single(b => TablaDe(b) == "fis_comprobante");
        var conceptos = bloques.Single(b => TablaDe(b) == "fis_comprobante_concepto");
        var impuestos = bloques.Single(b => TablaDe(b) == "fis_comprobante_impuesto");

        async Task RechazaAsync(EscenarioCore e, IEnumerable<BloqueDeLineaBase> carga, ContextoDeCarga contexto, string motivo)
        {
            var antes = await FotoAsync(e);
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => CargarAsync(e, carga, contexto));
            Assert.StartsWith("fis.linea_base.rechazada", error.Message, StringComparison.Ordinal);
            Assert.Contains(motivo, error.Message, StringComparison.Ordinal);
            Assert.Equal(antes, await FotoAsync(e));
        }

        // Los conceptos no entran antes que su comprobante, ni los impuestos antes que su concepto.
        await RechazaAsync(central, [conceptos], Contexto, "no se ha cargado");
        await RechazaAsync(central, [comprobantes, impuestos], Contexto, "no se ha cargado");

        // Sin la versión de catálogo en el bloque ni en el central, el comprobante no entra.
        var sinVersiones = JsonSerializer.Serialize(new { formato = 1, tabla = "fis_comprobante", filas = JsonElement.Parse(comprobantes.Contenido).GetProperty("filas") });
        await RechazaAsync(central, [comprobantes with { Contenido = sinVersiones }], Contexto, "versión de catálogo no se ha cargado");

        // Mutación 3: el bloque es de S1 y quien lo sube es S2 u otra empresa; o trae una sola fila de S2.
        await RechazaAsync(central, [comprobantes], Contexto with { SucursalId = Guid.Parse(S2) }, "otra empresa o sucursal");
        await RechazaAsync(central, [comprobantes], Contexto with { EmpresaId = Guid.Parse(X) }, "otra empresa o sucursal");
        var mezclado = comprobantes.Contenido.Replace($"\"id\":\"{G(0x104)}\",\"empresa_id\":\"{E1}\",\"sucursal_id\":\"{S1}\"", $"\"id\":\"{G(0x104)}\",\"empresa_id\":\"{E1}\",\"sucursal_id\":\"{S2}\"", StringComparison.Ordinal);
        Assert.NotEqual(comprobantes.Contenido, mezclado);
        await RechazaAsync(central, [comprobantes with { Contenido = mezclado }], Contexto, "otra empresa o sucursal");

        // Un documento de venta que el central no tiene (la línea base de VEN no llegó): la llave foránea rechaza el bloque.
        using var sinVentas = await BaseAsync();
        await RechazaAsync(sinVentas, bloques.Where(b => TablaDe(b) is "fis_comprobante" or "fis_comprobante_documento"), Contexto, "rompe una llave");

        // En el central el identificador del comprobante ya es de S2; y lo que cuelga de él tampoco entra.
        await SqlAsync(central, [Configuracion(V1)[0]]);
        await SqlAsync(central, [Comprobante(0x101, S2, "ingreso", "pendiente", "77", V1, "2026-03-10 18:00:00.000").Replace($"{Id(Ce)}, '3", "NULL, '3", StringComparison.Ordinal)]);
        await RechazaAsync(central, [comprobantes], Contexto, "un identificador ya es de otra");
        await SqlAsync(central, [Concepto(0x201, S2, 0x101)]);
        await RechazaAsync(central, [impuestos], Contexto, "apunta a una fila de otra empresa o sucursal");

        // D2: una columna fuera de la lista blanca (un secreto que se colara) o una tabla que no viaja invalidan el bloque.
        var conSecreto = comprobantes.Contenido.Replace("\"filas\":[{\"id\":", "\"filas\":[{\"llave_cifrada\":\"AAAA\",\"id\":", StringComparison.Ordinal);
        Assert.NotEqual(comprobantes.Contenido, conSecreto);
        var formato = await Assert.ThrowsAsync<InvalidOperationException>(() => CargarAsync(central, [comprobantes with { Contenido = conSecreto }], Contexto));
        Assert.Equal("fis.linea_base.formato_no_soportado", formato.Message);
        var desconocida = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CargarAsync(central, [comprobantes with { Contenido = comprobantes.Contenido.Replace("\"fis_comprobante\"", "\"fis_certificado\"", StringComparison.Ordinal) }], Contexto));
        Assert.Equal("fis.linea_base.formato_no_soportado", desconocida.Message);
    }

    [Fact(Timeout = 240_000)]
    public async Task SYN_002_8_10_los_totales_dan_comprobantes_por_estado_e_importe_por_dia_local_y_detectan_uno_que_falta()
    {
        using var sucursal = await BaseAsync(Ventas(), Configuracion(V1), Comprobantes());

        // Del día local 10 (UTC-6): la factura y la cancelada; el sustituto, el egreso y el pendiente son del 11.
        var dia10 = await TotalesAsync(sucursal, new DateOnly(2026, 3, 10), new DateOnly(2026, 3, 10));
        Assert.Equal("fis", dia10.Modulo);
        Assert.Equal(
            new SortedDictionary<string, decimal>(StringComparer.Ordinal)
            {
                ["comprobantes"] = 2m,
                ["importeComprobantes"] = 4835.26m,
                ["comprobantes.cancelado"] = 1m,
                ["importeComprobantes.cancelado"] = 2417.63m,
                ["comprobantes.timbrado"] = 1m,
                ["importeComprobantes.timbrado"] = 2417.63m,
            },
            new SortedDictionary<string, decimal>(dia10.Totales.ToDictionary(), StringComparer.Ordinal));
        var dia11 = await TotalesAsync(sucursal, new DateOnly(2026, 3, 11), new DateOnly(2026, 3, 11));
        Assert.Equal((3m, 2m, 1m, 2417.63m), (dia11.Totales["comprobantes"], dia11.Totales["comprobantes.timbrado"], dia11.Totales["comprobantes.pendiente"], dia11.Totales["importeComprobantes.pendiente"]));
        var todo = await TotalesAsync(sucursal, DateOnly.MinValue, DateOnly.MaxValue);
        Assert.Equal((5m, 12088.15m, 10420.80m), (todo.Totales["comprobantes"], todo.Totales["importeComprobantes"], todo.Totales["importeConceptos"]));

        // Mutación 5: al central le falta un comprobante (o cambió su estado): no concilia, ni ese día ni en el historial, y la línea base no se activaría.
        using var central = await BaseAsync(Ventas());
        await CargarAsync(central, await ExportarAsync(sucursal), Contexto);
        Assert.Empty(ComparadorDeTotales.Comparar("fis", todo.Totales, (await TotalesAsync(central, DateOnly.MinValue, DateOnly.MaxValue)).Totales));
        await SqlAsync(central, [$"DELETE FROM fis_comprobante_impuesto WHERE id = {N(0x303)}", $"UPDATE fis_comprobante SET estado = 'rechazado', uuid = NULL WHERE id = {N(0x104)}"]);
        Assert.Empty(ComparadorDeTotales.Comparar("fis", dia10.Totales, (await TotalesAsync(central, new DateOnly(2026, 3, 10), new DateOnly(2026, 3, 10))).Totales));
        Assert.Contains(
            ComparadorDeTotales.Comparar("fis", dia11.Totales, (await TotalesAsync(central, new DateOnly(2026, 3, 11), new DateOnly(2026, 3, 11))).Totales),
            d => d.Total == "comprobantes.timbrado" && d.Sucursal == 2m);
        var historial = ComparadorDeTotales.Comparar("fis", todo.Totales, (await TotalesAsync(central, DateOnly.MinValue, DateOnly.MaxValue)).Totales);
        Assert.Contains(historial, d => d.Total == "filas.fis_comprobante_impuesto");
        Assert.Contains(historial, d => d.Total == "importeComprobantes.timbrado");
    }

    /// <summary>
    /// Mutación 1, de punta a punta con el anfitrión central real: un comprobante timbrado antes del enlace (sin evento) viaja en la línea base y su cancelación posterior se aplica, no se
    /// queda en <c>Falta</c>. Nada del certificado ni de la credencial llega al central.
    /// </summary>
    [Fact(Timeout = 400_000)]
    public async Task CP_SYN_666_un_comprobante_timbrado_antes_del_enlace_viaja_en_la_linea_base_y_su_cancelacion_se_aplica()
    {
        await using var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var s = e.Sucursal;
        var empresa = EscenarioDeSesion.EmpresaId;
        var suc = EscenarioDeSesion.SucursalId;
        var comunes = $"UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{suc}')";
        var id = Guid.CreateVersion7();
        var concepto = Guid.CreateVersion7();
        var catalogo = Guid.CreateVersion7();
        var certificado = Guid.CreateVersion7();
        await s.EjecutarAsync(
            $"INSERT INTO fis_catalogo_version (id, nombre_archivo, sha256, publicado_en, estado, creado_en) VALUES (UUID_TO_BIN('{catalogo}'), 'catalogo-666.zip', UNHEX(SHA2('666e', 256)), '2026-11-01', "
            + "'vigente', UTC_TIMESTAMP(3)); "
            + "INSERT INTO fis_certificado (id, empresa_id, numero, rfc, nombre, vigente_desde, vigente_hasta, certificado, llave_cifrada, nonce, etiqueta, version_llave, estado, creado_en) VALUES "
            + $"(UUID_TO_BIN('{certificado}'), UUID_TO_BIN('{empresa}'), '30001000000500000666', 'AAA010101AAA', 'EMPRESA INVENTADA', '2026-01-01', '2030-01-01', X'{MarcaCertificado}', "
            + $"X'{MarcaLlave}', X'000000000000000000000666', X'00000000000000000000000000000666', 1, 'activo', UTC_TIMESTAMP(3)); "
            + "INSERT INTO fis_credencial (id, empresa_id, proveedor, ambiente, contenido_cifrado, nonce, etiqueta, version_llave, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{empresa}'), 'simulado', 'simulado', X'{MarcaCredencial}', X'000000000000000000000666', X'00000000000000000000000000000666', 1, UTC_TIMESTAMP(3)); "
            + "INSERT INTO fis_comprobante (id, empresa_id, sucursal_id, tipo, estado, ambiente, proveedor, serie, folio, fecha, zona_horaria, emisor_rfc, emisor_nombre, emisor_regimen, "
            + "lugar_expedicion, receptor_rfc, receptor_nombre, receptor_regimen, receptor_codigo_postal, uso_cfdi, forma_pago, metodo_pago, moneda, subtotal, descuento, impuestos, total, "
            + "certificado_id, certificado_numero, catalogo_version_id, uuid, timbrado_en, creado_en, version) VALUES "
            + $"(UUID_TO_BIN('{id}'), {comunes}, 'ingreso', 'timbrado', 'simulado', 'simulado', 'E6F-', '000666', '2026-11-30 10:15:00', 'America/Mexico_City', 'AAA010101AAA', "
            + "'EMPRESA INVENTADA', '601', '06600', 'BBB010101BBA', 'RECEPTOR INVENTADO', '601', '06600', 'G03', '01', 'PUE', 'MXN', 2084.16, 0, 333.47, 2417.63, "
            + $"UUID_TO_BIN('{certificado}'), '30001000000500000666', UUID_TO_BIN('{catalogo}'), '6660e000-0000-4000-8000-000000000666', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3), 2); "
            + "INSERT INTO fis_comprobante_concepto (id, empresa_id, sucursal_id, comprobante_id, numero, clave_producto, no_identificacion, cantidad, clave_unidad, descripcion, valor_unitario, importe, "
            + $"descuento, base, objeto_impuesto, creado_en) VALUES (UUID_TO_BIN('{concepto}'), {comunes}, UUID_TO_BIN('{id}'), 1, '01010101', 'FIS-666', 1.5, 'H87', 'Pieza ficticia', 1389.44, 2084.16, 0, 2084.16, "
            + "'02', UTC_TIMESTAMP(3)); "
            + "INSERT INTO fis_comprobante_xml (id, empresa_id, sucursal_id, comprobante_id, tipo, numero, contenido, sha256, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), {comunes}, UUID_TO_BIN('{id}'), 'timbrado', 1, '<cfdi666/>', UNHEX(SHA2('<cfdi666/>', 256)), UTC_TIMESTAMP(3))");

        var tomada = await e.EnAlcanceAsync(p => p.GetRequiredService<TomarLineaBase>().EjecutarAsync(CancellationToken.None));
        Assert.True(tomada.EsCorrecto, tomada.Error?.Codigo);
        var partes = await s.ConsultarEscalarAsync<string>("SELECT GROUP_CONCAT(contenido SEPARATOR '\n') FROM syn_linea_base_parte WHERE modulo = 'fis'");
        Assert.Contains(id.ToString(), partes, StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToBase64String(Convert.FromHexString(MarcaCertificado)), partes, StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToBase64String(Convert.FromHexString(MarcaCredencial)), partes, StringComparison.Ordinal);
        var subida = await e.EnAlcanceAsync(p => p.GetRequiredService<SubirLineaBase>().EjecutarAsync(CancellationToken.None));
        Assert.True(subida.Vuelta == VueltaDeLineaBase.Aceptada, subida.Diferencias);

        // Después del enlace la sucursal recibe el acuse de la cancelación y publica su evento.
        await s.EjecutarAsync(
            $"UPDATE fis_comprobante SET estado = 'cancelado', cancelacion_motivo = '02', cancelado_en = UTC_TIMESTAMP(3), version = 3 WHERE id = UUID_TO_BIN('{id}'); "
            + "INSERT INTO fis_comprobante_xml (id, empresa_id, sucursal_id, comprobante_id, tipo, numero, contenido, sha256, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), {comunes}, UUID_TO_BIN('{id}'), 'acuse', 1, '<acuse666/>', UNHEX(SHA2('<acuse666/>', 256)), UTC_TIMESTAMP(3))");
        var r = await e.EnAlcanceAsync(p => p.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                var cuerpo = await TablasDeFiscalReplicadas.ConFilasAsync(
                    p.GetRequiredService<ComandosSql>(), empresa, suc, id, "fis.comprobante.cancelado", $"{{\"comprobanteId\":\"{id}\"}}", ct);
                _ = await p.GetRequiredService<IEventos>().PublicarAsync(new EventoNuevo(empresa, suc, "fis.comprobante.cancelado", 1, cuerpo, DateTimeOffset.UtcNow), ct);
                return Resultado.Correcto();
            },
            CancellationToken.None));
        Assert.True(r.EsCorrecto, r.Error?.Codigo);

        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(suc);
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_entrada WHERE tipo LIKE 'fis.%' AND estado <> 'aplicado'"));
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_entrada WHERE tipo = 'fis.comprobante.cancelado' AND estado = 'aplicado'"));
        foreach (var consulta in new[]
        {
            $"SELECT COUNT(*) FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}') AND estado = 'cancelado' AND version = 3", "SELECT COUNT(*) FROM fis_comprobante_concepto",
            "SELECT COUNT(*) FROM fis_comprobante_xml", "SELECT CAST(SUM(total) * 100 AS SIGNED) FROM fis_comprobante",
        })
        {
            Assert.Equal(await e.EnSucursalAsync(consulta), await e.EnCentralAsync(consulta));
        }

        Assert.Equal(
            (0L, 0L, 0L, 1L),
            (await e.EnCentralAsync("SELECT COUNT(*) FROM fis_certificado"), await e.EnCentralAsync("SELECT COUNT(*) FROM fis_credencial"), await e.EnCentralAsync("SELECT COUNT(*) FROM fis_cola"),
                await e.EnCentralAsync($"SELECT COUNT(*) FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}') AND certificado_id IS NULL")));
    }
}
