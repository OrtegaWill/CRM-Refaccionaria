using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Catalogo.Aplicacion.Sincronizacion;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>
/// IT-524 (SPEC-SYN-002 §7.2 y §8.6 pasos 3 a 5; BR-CORE-001): línea base de CAT. La sucursal (base B) exporta su catálogo en bloques y el central (base A) los
/// carga. Literales propios (L4); datos 100 % ficticios. Empresa E1 con su catálogo y 1203 marcas (tres bloques); E3, otra empresa de la misma organización.
/// </summary>
public sealed class LineaBaseDeCatalogoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string O1 = "00000000-0000-7000-8000-00005a000001";
    private const string E1 = "00000000-0000-7000-8000-00005b000001";
    private const string E3 = "00000000-0000-7000-8000-00005b000003";
    private const string S1 = "00000000-0000-7000-8000-00005c000001";
    private const string S2 = "00000000-0000-7000-8000-00005c000002";
    private const string Ps1 = "00000000-0000-7000-8000-000058000001";
    private const string Ps2 = "00000000-0000-7000-8000-000058000002";
    private const string PsDeS2 = "00000000-0000-7000-8000-000058000009";
    private const string Mxn = "00000000-0000-7000-8000-000000d10001";
    private const string Un = "00000000-0000-7000-8000-000050000001";
    private const string Un3 = "00000000-0000-7000-8000-000050000003";
    private const string Iva = "00000000-0000-7000-8000-000051000001";
    private const string CatHija = "00000000-0000-7000-8000-000053000001";
    private const string CatPadre = "00000000-0000-7000-8000-000053000002";
    private const string Viejo = "00000000-0000-7000-8000-000054000001";
    private const string Nuevo = "00000000-0000-7000-8000-000054000002";
    private const string Ajeno = "00000000-0000-7000-8000-000054000009";
    private const string L1 = "00000000-0000-7000-8000-000056000001";
    private const string C = "'2026-01-01 00:00:00.000'";

    private static string Id(string guid) => $"UUID_TO_BIN('{guid}')";

    private static readonly ContextoDeCarga Contexto = new(Guid.Parse(O1), Guid.Parse(E1), Guid.Parse(S1));

    private static List<string> Nucleo() =>
    [
        $"INSERT INTO core_organizacion (id, nombre, activo, creado_en) VALUES ({Id(O1)}, 'Organización Ficticia Base', 1, {C})",
        "INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, activo, creado_en) VALUES "
            + $"({Id(E1)}, {Id(O1)}, 'Empresa Ficticia Base Uno', 'AAA010101AAA', 'MXN', 'America/Mexico_City', 1, 1, {C}), "
            + $"({Id(E3)}, {Id(O1)}, 'Empresa Ficticia Base Tres', 'CCC030303CCC', 'MXN', 'America/Mexico_City', 1, 1, {C})",
        $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Id(S1)}, {Id(E1)}, 'LB1', 'Sucursal ficticia base', {C}), ({Id(S2)}, {Id(E1)}, 'LB2', 'Otra sucursal ficticia', {C})",
    ];

    /// <summary>
    /// El catálogo de la sucursal. La categoría hija y el producto viejo tienen un identificador MENOR que su padre y su sustituto: por identificador llegarían antes
    /// que lo que refieren.
    /// </summary>
    private static List<string> CatalogoDeLaSucursal() =>
    [
        $"INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, activo, creado_en) VALUES ({Id(Un)}, {Id(E1)}, 'PZA', 'Pieza ficticia', 1, {C}), ({Id(Un3)}, {Id(E3)}, 'PZA', 'Pieza de Tres', 1, {C})",
        $"INSERT INTO cat_impuesto (id, empresa_id, clave, nombre, tasa, activo, creado_en) VALUES ({Id(Iva)}, {Id(E1)}, 'IMP1', 'Impuesto ficticio', 16.0000, 1, {C})",
        "SET SESSION cte_max_recursion_depth = 5000",
        "INSERT INTO cat_marca (id, empresa_id, clave, nombre, activo, creado_en) WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1203) "
            + $"SELECT UUID_TO_BIN(CONCAT('00000000-0000-7000-8000-0000570', LPAD(HEX(i), 5, '0'))), {Id(E1)}, CONCAT('MF', i), CONCAT('Marca ficticia ', i), 1, {C} FROM n",
        $"INSERT INTO cat_categoria (id, empresa_id, clave, nombre, padre_id, activo, creado_en) VALUES ({Id(CatHija)}, {Id(E1)}, 'HIJA', 'Categoría hija', {Id(CatPadre)}, 1, {C}), ({Id(CatPadre)}, {Id(E1)}, 'PADRE', 'Categoría padre', NULL, 1, {C})",
        "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, descripcion, categoria_id, marca_id, unidad_medida_id, maneja_existencias, costo_referencia, estado, sustituto_id, creado_en) VALUES "
            + $"({Id(Viejo)}, {Id(E1)}, 'producto', 'LB-001', 'Producto viejo ficticio', NULL, {Id(CatHija)}, NULL, {Id(Un)}, 1, NULL, 'sustituido', {Id(Nuevo)}, {C}), "
            + $"({Id(Nuevo)}, {Id(E1)}, 'producto', 'LB-002', 'Producto nuevo ficticio', 'Descripción «ficticia»', {Id(CatHija)}, NULL, {Id(Un)}, 1, 12.3456, 'activo', NULL, {C}), "
            + $"({Id(Ajeno)}, {Id(E3)}, 'producto', 'LB-009', 'Solo-de-Tres', NULL, NULL, NULL, {Id(Un3)}, 1, NULL, 'activo', NULL, {C})",
        $"INSERT INTO cat_concepto_impuesto (id, empresa_id, concepto_id, impuesto_id, creado_en) VALUES (UUID_TO_BIN('00000000-0000-7000-8000-00005d000001'), {Id(E1)}, {Id(Nuevo)}, {Id(Iva)}, {C})",
        $"INSERT INTO cat_lista_precio (id, empresa_id, clave, nombre, descripcion, moneda_id, incluye_impuesto, activa, creado_en) VALUES ({Id(L1)}, {Id(E1)}, 'GEN', 'Lista ficticia', NULL, {Id(Mxn)}, 1, 1, {C})",
        "INSERT INTO cat_precio (id, empresa_id, concepto_id, lista_precio_id, importe, vigente_desde, vigente_hasta, estado, motivo, creado_en) VALUES "
            + $"(UUID_TO_BIN('00000000-0000-7000-8000-00005e000001'), {Id(E1)}, {Id(Nuevo)}, {Id(L1)}, 2417.63, '2026-01-01 06:00:00.000', '2026-06-01 06:00:00.000', 'activo', 'Alta ficticia', {C}), "
            + $"(UUID_TO_BIN('00000000-0000-7000-8000-00005e000002'), {Id(E1)}, {Id(Nuevo)}, {Id(L1)}, 2500.17, '2026-06-01 06:00:00.000', NULL, 'activo', NULL, {C}), "
            + $"(UUID_TO_BIN('00000000-0000-7000-8000-00005e000003'), {Id(E1)}, {Id(Viejo)}, {Id(L1)}, 99.41, '2026-01-01 06:00:00.000', NULL, 'cancelado', NULL, {C})",
        $"INSERT INTO cat_equivalencia (id, empresa_id, concepto_id, equivalente_id, direccion, nota, activa, creado_en) VALUES (UUID_TO_BIN('00000000-0000-7000-8000-00005f000001'), {Id(E1)}, {Id(Nuevo)}, {Id(Viejo)}, 'bidireccional', NULL, 1, {C})",
        "INSERT INTO cat_politica_precio_sucursal (id, empresa_id, lista_precio_id, categoria_id, variacion_min_pct, variacion_max_pct, activa, vigente_desde, creado_en) VALUES "
            + $"(UUID_TO_BIN('00000000-0000-7000-8000-000059000001'), {Id(E1)}, {Id(L1)}, NULL, -10.0000, 5.0000, 1, {C}, {C})",

        // IT-607: precios de sucursal; los de S1 viajan en su línea base (uno cerrado y uno abierto), el de S2 no.
        "INSERT INTO cat_precio_sucursal (id, empresa_id, sucursal_id, concepto_id, lista_precio_id, importe, vigente_desde, vigente_hasta, estado, motivo, creado_en) VALUES "
            + $"({Id(Ps1)}, {Id(E1)}, {Id(S1)}, {Id(Nuevo)}, {Id(L1)}, 2391.57, '2026-06-01 06:00:00.000', '2026-07-01 06:00:00.000', 'activo', 'Competencia ficticia', {C}), "
            + $"({Id(Ps2)}, {Id(E1)}, {Id(S1)}, {Id(Nuevo)}, {Id(L1)}, 2405.13, '2026-07-01 06:00:00.000', NULL, 'activo', 'Competencia ficticia', {C}), "
            + $"({Id(PsDeS2)}, {Id(E1)}, {Id(S2)}, {Id(Nuevo)}, {Id(L1)}, 2388.91, '2026-06-01 06:00:00.000', NULL, 'activo', 'De otra sucursal', {C})",
    ];

    private const string PreciosDeS1 =
        "SELECT HEX(id), HEX(sucursal_id), HEX(concepto_id), HEX(lista_precio_id), importe, vigente_desde, vigente_hasta, estado, motivo, version FROM cat_precio_sucursal "
        + "WHERE sucursal_id = UUID_TO_BIN('" + S1 + "') ORDER BY id";

    private static async Task<List<string>> FilasAsync(EscenarioCore e, string consulta)
    {
        var filas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(consulta, conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            filas.Add(string.Join("|", Enumerable.Range(0, lector.FieldCount).Select(i => lector.IsDBNull(i) ? "NULL" : Convert.ToString(lector.GetValue(i), System.Globalization.CultureInfo.InvariantCulture))));
        }

        return filas;
    }

    private static async Task SqlAsync(EscenarioCore e, IEnumerable<string> sentencias, bool sinLlaves = true)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        foreach (var sql in (sinLlaves ? new[] { "SET FOREIGN_KEY_CHECKS = 0" } : []).Concat(sentencias))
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
        e.EnOperacionAsync(s => trabajo(s.GetServices<IExportadorDeLineaBase>().OfType<LineaBaseDeCatalogo>().Single()));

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
            var exportador = s.GetServices<IExportadorDeLineaBase>().OfType<LineaBaseDeCatalogo>().Single();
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

    /// <summary>El catálogo completo de E1 en la forma canónica de la versión (IT-518): mismo catálogo, mismo texto.</summary>
    private static Task<string> CatalogoAsync(EscenarioCore e) =>
        e.EnOperacionAsync(async s => (await s.GetServices<ISeccionDeVersion>().OfType<SeccionDeVersionDeCatalogo>().Single().ExportarAsync(Guid.Parse(E1), CancellationToken.None)).Contenido);

    private static Task<long> CatalogoDeE1Async(EscenarioCore e) =>
        e.ConsultarEscalarAsync<long>(
            $"SELECT (SELECT COUNT(*) FROM cat_marca WHERE empresa_id = {Id(E1)}) + (SELECT COUNT(*) FROM cat_concepto WHERE empresa_id = {Id(E1)}) + (SELECT COUNT(*) FROM cat_unidad_medida WHERE empresa_id = {Id(E1)})");

    [Fact(Timeout = 240_000)]
    public async Task AC_SYN_8_6_CAT_01_la_linea_base_viaja_en_bloques_se_carga_igual_con_los_mismos_totales_y_repetir_no_cambia_nada()
    {
        using var sucursal = await BaseAsync(CatalogoDeLaSucursal());
        using var central = await BaseAsync();

        var bloques = await ExportarAsync(sucursal);
        var totales = await TotalesAsync(sucursal, DateOnly.MinValue, DateOnly.MaxValue);

        Assert.Equal(Enumerable.Range(1, bloques.Count), bloques.Select(b => b.Numero));
        Assert.All(bloques, b => Assert.Equal("cat", b.Modulo));
        var marcas = bloques.Where(b => b.Contenido.Contains("\"lista\":\"marcas\"", StringComparison.Ordinal)).ToList();
        Assert.Equal([500, 500, 203], marcas.Select(b => JsonElement.Parse(b.Contenido).GetProperty("filas").GetArrayLength()));
        Assert.All(bloques, b => Assert.DoesNotContain("Solo-de-Tres", b.Contenido, StringComparison.Ordinal));
        Assert.All(bloques, b => Assert.DoesNotContain(Un3, b.Contenido, StringComparison.Ordinal));
        Assert.Equal(1203m, totales.Totales["filas.marcas"]);
        Assert.Equal(3m, totales.Totales["filas.precios"]);
        Assert.Equal(5017.21m, totales.Totales["importePrecios"]);
        Assert.Equal(4917.80m, totales.Totales["importePreciosActivos"]);
        Assert.Equal(["importePrecios", "importePreciosActivos", "importePreciosSucursal"], totales.Totales.Keys.Where(k => !k.StartsWith("filas.", StringComparison.Ordinal)));

        // IT-607: la política y, solo de la sucursal que exporta, sus precios; al final y con su total.
        Assert.Equal(1m, totales.Totales["filas.politicas"]);
        Assert.Equal(2m, totales.Totales["filas.preciosSucursal"]);
        Assert.Equal(4796.70m, totales.Totales["importePreciosSucursal"]);
        var deSucursal = JsonElement.Parse(bloques[^1].Contenido);
        Assert.Equal("preciosSucursal", deSucursal.GetProperty("lista").GetString());
        Assert.Equal([Ps1, Ps2], deSucursal.GetProperty("filas").EnumerateArray().Select(f => f.GetProperty("id").GetString()!));
        Assert.All(bloques, b => Assert.DoesNotContain(PsDeS2, b.Contenido, StringComparison.Ordinal));

        // Con las llaves foráneas del central encendidas: la hija y el producto viejo llegan después de su padre y su sustituto.
        await CargarAsync(central, bloques, Contexto);
        var esperado = await CatalogoAsync(sucursal);
        Assert.Equal(esperado, await CatalogoAsync(central));
        Assert.Equal(totales.Totales, (await TotalesAsync(central, DateOnly.MinValue, DateOnly.MaxValue)).Totales);
        Assert.Equal(await FilasAsync(sucursal, PreciosDeS1), await FilasAsync(central, PreciosDeS1));
        Assert.Equal(2L, await central.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM cat_precio_sucursal WHERE creado_por IS NULL"));
        Assert.Equal(1L, await central.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM cat_politica_precio_sucursal"));

        var versiones = await central.ConsultarEscalarAsync<long>("SELECT SUM(version) FROM cat_marca");
        await CargarAsync(central, bloques, Contexto);
        Assert.Equal(esperado, await CatalogoAsync(central));
        Assert.Equal(versiones, await central.ConsultarEscalarAsync<long>("SELECT SUM(version) FROM cat_marca"));

        // El catálogo no tiene día: la conciliación de un día no trae totales de CAT.
        Assert.Empty((await TotalesAsync(sucursal, new DateOnly(2026, 11, 29), new DateOnly(2026, 11, 29))).Totales);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_un_bloque_de_otra_empresa_o_con_un_id_ajeno_en_el_central_se_rechaza_y_no_queda_nada()
    {
        using var sucursal = await BaseAsync(CatalogoDeLaSucursal());
        var bloques = await ExportarAsync(sucursal);

        // Autenticada otra empresa: nada entra.
        using (var central = await BaseAsync())
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => CargarAsync(central, bloques, Contexto with { EmpresaId = Guid.Parse(E3) }));
            Assert.StartsWith("cat.linea_base.rechazada", ex.Message, StringComparison.Ordinal);
            Assert.Equal(0L, await CatalogoDeE1Async(central));
        }

        // Una fila de otra empresa dentro de un bloque propio.
        using (var central = await BaseAsync())
        {
            var primero = bloques[0];
            var cambiado = primero with { Contenido = primero.Contenido.Replace("\"empresaId\":\"" + E1 + "\",\"clave\"", "\"empresaId\":\"" + E3 + "\",\"clave\"", StringComparison.Ordinal) };
            Assert.NotEqual(primero.Contenido, cambiado.Contenido);
            _ = await Assert.ThrowsAsync<InvalidOperationException>(() => CargarAsync(central, [.. bloques.Skip(1).Prepend(cambiado)], Contexto));
            Assert.Equal(0L, await CatalogoDeE1Async(central));
        }

        // El central ya tiene ese identificador, pero de otra empresa: no se toca y no entra nada.
        using (var central = await BaseAsync([$"INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, activo, creado_en) VALUES ({Id(Un)}, {Id(E3)}, 'AJN', 'Unidad de Tres', 1, {C})"]))
        {
            _ = await Assert.ThrowsAsync<InvalidOperationException>(() => CargarAsync(central, bloques, Contexto));
            Assert.Equal(0L, await CatalogoDeE1Async(central));
            Assert.Equal("Unidad de Tres", await central.ConsultarEscalarAsync<string>($"SELECT nombre FROM cat_unidad_medida WHERE id = {Id(Un)}"));
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_el_central_rechaza_precios_de_sucursal_de_otra_sucursal_que_la_autenticada()
    {
        using var sucursal = await BaseAsync(CatalogoDeLaSucursal());
        var bloques = await ExportarAsync(sucursal);
        var precios = bloques[^1];
        Assert.Contains("\"lista\":\"preciosSucursal\"", precios.Contenido, StringComparison.Ordinal);

        // Autenticada S2: los precios de S1 no entran, ni lo demás de la línea base.
        using (var central = await BaseAsync())
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => CargarAsync(central, bloques, Contexto with { SucursalId = Guid.Parse(S2) }));
            Assert.StartsWith("cat.linea_base.rechazada: trae una fila de otra sucursal", ex.Message, StringComparison.Ordinal);
            Assert.Equal(0L, await central.ContarAsync("cat_precio_sucursal"));
            Assert.Equal(0L, await CatalogoDeE1Async(central));
        }

        // Una fila de otra sucursal dentro del bloque de S1.
        using (var central = await BaseAsync())
        {
            var cambiado = precios with { Contenido = precios.Contenido.Replace("\"sucursalId\":\"" + S1 + "\"", "\"sucursalId\":\"" + S2 + "\"", StringComparison.Ordinal) };
            Assert.NotEqual(precios.Contenido, cambiado.Contenido);
            _ = await Assert.ThrowsAsync<InvalidOperationException>(() => CargarAsync(central, [.. bloques.SkipLast(1), cambiado], Contexto));
            Assert.Equal(0L, await central.ContarAsync("cat_precio_sucursal"));
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_SYN_8_6_CAT_02_una_llave_repetida_en_el_central_es_rechazo_de_la_linea_base_y_no_una_falla_de_base()
    {
        using var sucursal = await BaseAsync(CatalogoDeLaSucursal());
        using var central = await BaseAsync([$"INSERT INTO cat_impuesto (id, empresa_id, clave, nombre, tasa, activo, creado_en) VALUES (UUID_TO_BIN('00000000-0000-7000-8000-000051000777'), {Id(E1)}, 'IMP1', 'Otro impuesto', 8.0000, 1, {C})"]);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(async () => await CargarAsync(central, await ExportarAsync(sucursal), Contexto));

        Assert.StartsWith("cat.linea_base.rechazada: impuestos", ex.Message, StringComparison.Ordinal);
        Assert.Equal(0L, await CatalogoDeE1Async(central));
    }
}
