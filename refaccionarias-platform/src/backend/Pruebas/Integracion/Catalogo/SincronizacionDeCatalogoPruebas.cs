using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Catalogo.Aplicacion.Sincronizacion;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion.Sincronizacion;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>
/// IT-518 (SPEC-SYN-002 §5, §8.5; BR-CORE-001, BR-CAT-002): la sección de CAT de la versión de ámbito «empresa». Un central (base A) exporta y una sucursal
/// (base B) valida y activa. Literales propios (L4); datos 100 % ficticios. Empresa E1 con su catálogo; E3, otra empresa de la misma organización.
/// </summary>
public sealed class SincronizacionDeCatalogoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string O1 = "00000000-0000-7000-8000-00001a000001";
    private const string E1 = "00000000-0000-7000-8000-00001b000001";
    private const string E3 = "00000000-0000-7000-8000-00001b000003";
    private const string Mxn = "00000000-0000-7000-8000-000000d10001";
    private const string Usd = "00000000-0000-7000-8000-000000d10002";
    private const string Un = "00000000-0000-7000-8000-000020000001";
    private const string Un2 = "00000000-0000-7000-8000-000020000002";
    private const string Un3 = "00000000-0000-7000-8000-000020000003";
    private const string Iva = "00000000-0000-7000-8000-000021000001";
    private const string Ma = "00000000-0000-7000-8000-000022000001";
    private const string CatP = "00000000-0000-7000-8000-000023000001";
    private const string CatH = "00000000-0000-7000-8000-000023000002";
    private const string C1 = "00000000-0000-7000-8000-000024000001";
    private const string C2 = "00000000-0000-7000-8000-000024000002";
    private const string C3 = "00000000-0000-7000-8000-000024000003";
    private const string X3 = "00000000-0000-7000-8000-000024000009";
    private const string Cod1 = "00000000-0000-7000-8000-000025000001";
    private const string Cod2 = "00000000-0000-7000-8000-000025000002";
    private const string L1 = "00000000-0000-7000-8000-000026000001";
    private const string P1 = "00000000-0000-7000-8000-000027000001";
    private const string P2 = "00000000-0000-7000-8000-000027000002";
    private const string P3 = "00000000-0000-7000-8000-000027000003";
    private const string Po1 = "00000000-0000-7000-8000-000029000001";
    private const string Po2 = "00000000-0000-7000-8000-000029000002";
    private const string Ps1 = "00000000-0000-7000-8000-00002f000001";
    private const string S1 = "00000000-0000-7000-8000-00001c000001";
    private const string C = "'2026-01-01 00:00:00.000'";

    private static string Id(string guid) => $"UUID_TO_BIN('{guid}')";

    private static readonly string[] Tablas =
        ["cat_unidad_medida", "cat_conversion_unidad", "cat_impuesto", "cat_marca", "cat_categoria", "cat_concepto", "cat_servicio_detalle",
         "cat_codigo", "cat_concepto_impuesto", "cat_lista_precio", "cat_precio", "cat_margen_minimo", "cat_equivalencia", "cat_politica_precio_sucursal"];

    private static List<string> Nucleo() =>
    [
        $"INSERT INTO core_organizacion (id, nombre, activo, creado_en) VALUES ({Id(O1)}, 'Organización Ficticia Cat', 1, {C})",
        "INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, activo, creado_en) VALUES "
            + $"({Id(E1)}, {Id(O1)}, 'Empresa Ficticia Cat Uno', 'AAA010101AAA', 'MXN', 'America/Mexico_City', 1, 1, {C}), "
            + $"({Id(E3)}, {Id(O1)}, 'Empresa Ficticia Cat Tres', 'CCC030303CCC', 'MXN', 'America/Mexico_City', 1, 1, {C})",
    ];

    private static List<string> CatalogoDelCentral() =>
    [
        $"INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, activo, creado_en) VALUES ({Id(Un)}, {Id(E1)}, 'PZA', 'Pieza ficticia', 1, {C}), ({Id(Un2)}, {Id(E1)}, 'CJA', 'Caja ficticia', 1, {C}), ({Id(Un3)}, {Id(E3)}, 'PZA', 'Pieza de Tres', 1, {C})",
        $"INSERT INTO cat_conversion_unidad (id, empresa_id, desde_unidad_id, hacia_unidad_id, factor, creado_en) VALUES (UUID_TO_BIN('00000000-0000-7000-8000-000028000001'), {Id(E1)}, {Id(Un2)}, {Id(Un)}, 12.500000, {C})",
        $"INSERT INTO cat_impuesto (id, empresa_id, clave, nombre, tasa, activo, creado_en) VALUES ({Id(Iva)}, {Id(E1)}, 'IMP1', 'Impuesto ficticio', 16.0000, 1, {C})",
        $"INSERT INTO cat_marca (id, empresa_id, clave, nombre, activo, creado_en) VALUES ({Id(Ma)}, {Id(E1)}, 'MF', 'Marca ficticia', 1, {C})",
        $"INSERT INTO cat_categoria (id, empresa_id, clave, nombre, padre_id, activo, creado_en) VALUES ({Id(CatH)}, {Id(E1)}, 'HIJA', 'Categoría hija', {Id(CatP)}, 1, {C}), ({Id(CatP)}, {Id(E1)}, 'PADRE', 'Categoría padre', NULL, 1, {C})",
        "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, descripcion, categoria_id, marca_id, unidad_medida_id, maneja_existencias, costo_referencia, estado, sustituto_id, creado_en) VALUES "
            + $"({Id(C3)}, {Id(E1)}, 'producto', 'FIC-003', 'Producto viejo ficticio', NULL, {Id(CatH)}, NULL, {Id(Un)}, 1, NULL, 'sustituido', {Id(C1)}, {C}), "
            + $"({Id(C1)}, {Id(E1)}, 'producto', 'FIC-001', 'Producto ficticio', 'Descripción «ficticia»', {Id(CatH)}, {Id(Ma)}, {Id(Un)}, 1, 12.3456, 'activo', NULL, {C}), "
            + $"({Id(C2)}, {Id(E1)}, 'servicio', 'FIC-002', 'Servicio ficticio', NULL, NULL, NULL, {Id(Un)}, 0, NULL, 'activo', NULL, {C}), "
            + $"({Id(X3)}, {Id(E3)}, 'producto', 'FIC-003', 'Solo-de-Tres', NULL, NULL, NULL, {Id(Un3)}, 1, NULL, 'activo', NULL, {C})",
        $"INSERT INTO cat_servicio_detalle (id, empresa_id, concepto_id, precio_minimo, duracion_estimada_minutos, creado_en) VALUES (UUID_TO_BIN('00000000-0000-7000-8000-00002a000002'), {Id(E1)}, {Id(C2)}, 350.25, 45, {C})",
        $"INSERT INTO cat_codigo (id, empresa_id, concepto_id, valor, tipo, creado_en) VALUES ({Id(Cod1)}, {Id(E1)}, {Id(C1)}, '7500000000017', 'barras', {C})",
        $"INSERT INTO cat_concepto_impuesto (id, empresa_id, concepto_id, impuesto_id, creado_en) VALUES (UUID_TO_BIN('00000000-0000-7000-8000-00002b000001'), {Id(E1)}, {Id(C1)}, {Id(Iva)}, {C})",
        $"INSERT INTO cat_lista_precio (id, empresa_id, clave, nombre, descripcion, moneda_id, incluye_impuesto, activa, creado_en) VALUES ({Id(L1)}, {Id(E1)}, 'GEN', 'Lista ficticia', NULL, {Id(Mxn)}, 1, 1, {C})",
        "INSERT INTO cat_precio (id, empresa_id, concepto_id, lista_precio_id, importe, vigente_desde, vigente_hasta, estado, motivo, creado_en) VALUES "
            + $"({Id(P1)}, {Id(E1)}, {Id(C1)}, {Id(L1)}, 2417.63, '2026-01-01 06:00:00.000', '2026-06-01 06:00:00.000', 'activo', 'Alta ficticia', {C}), "
            + $"({Id(P2)}, {Id(E1)}, {Id(C1)}, {Id(L1)}, 2500.17, '2026-06-01 06:00:00.000', NULL, 'activo', NULL, {C})",
        $"INSERT INTO cat_margen_minimo (id, empresa_id, concepto_id, categoria_id, porcentaje, creado_en) VALUES (UUID_TO_BIN('00000000-0000-7000-8000-00002c000001'), {Id(E1)}, NULL, {Id(CatP)}, 10.5000, {C})",
        $"INSERT INTO cat_equivalencia (id, empresa_id, concepto_id, equivalente_id, direccion, nota, activa, creado_en) VALUES (UUID_TO_BIN('00000000-0000-7000-8000-00002d000001'), {Id(E1)}, {Id(C1)}, {Id(C3)}, 'bidireccional', NULL, 1, {C})",
        "INSERT INTO cat_politica_precio_sucursal (id, empresa_id, lista_precio_id, categoria_id, variacion_min_pct, variacion_max_pct, activa, vigente_desde, creado_en) VALUES "
            + $"({Id(Po1)}, {Id(E1)}, {Id(L1)}, NULL, -10.0000, 5.0000, 1, '2026-01-01 06:00:00.000', {C}), "
            + $"({Id(Po2)}, {Id(E1)}, {Id(L1)}, {Id(CatH)}, -3.2500, 2.1250, 0, '2026-02-01 06:00:00.000', {C})",

        // Precio de la sucursal S1 que el central ya tiene: es de la sucursal y nunca viaja en la versión (IT-607).
        "INSERT INTO cat_precio_sucursal (id, empresa_id, sucursal_id, concepto_id, lista_precio_id, importe, vigente_desde, motivo, creado_en) VALUES "
            + $"({Id(Ps1)}, {Id(E1)}, {Id(S1)}, {Id(C1)}, {Id(L1)}, 2391.57, '2026-06-01 06:00:00.000', 'Precio de sucursal ficticio', {C})",
    ];

    private static async Task SqlAsync(EscenarioCore e, IEnumerable<string> sentencias)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        foreach (var sql in new[] { "SET FOREIGN_KEY_CHECKS = 0" }.Concat(sentencias))
        {
            _ = await new MySqlCommand(sql, conexion).ExecuteNonQueryAsync();
        }
    }

    private async Task<EscenarioCore> CentralAsync()
    {
        var e = await EscenarioCore.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await SqlAsync(e, [.. Nucleo(), .. CatalogoDelCentral()]);
        return e;
    }

    private async Task<EscenarioCore> SucursalAsync(params string[] extra)
    {
        var e = await EscenarioCore.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await SqlAsync(e, [.. Nucleo(), .. extra]);
        return e;
    }

    private static Task<T> SeccionAsync<T>(EscenarioCore e, Func<SeccionDeVersionDeCatalogo, Task<T>> trabajo) =>
        e.EnOperacionAsync(s => trabajo(s.GetServices<ISeccionDeVersion>().OfType<SeccionDeVersionDeCatalogo>().Single()));

    private static Task<BloqueDeVersion> ExportarAsync(EscenarioCore e, string empresa = E1) => SeccionAsync(e, x => x.ExportarAsync(Guid.Parse(empresa), CancellationToken.None));

    private static Task<IReadOnlyList<string>> ValidarAsync(EscenarioCore e, BloqueDeVersion b) => SeccionAsync(e, x => x.ValidarAsync(b, CancellationToken.None));

    private static Task ActivarAsync(EscenarioCore e, BloqueDeVersion bloque) =>
        e.EnOperacionAsync(async s =>
        {
            var operacion = s.GetRequiredService<IConexionOperacion>();
            var seccion = s.GetServices<ISeccionDeVersion>().OfType<SeccionDeVersionDeCatalogo>().Single();
            _ = await operacion.EjecutarAsync(async ct =>
            {
                await seccion.ActivarAsync(bloque, ct);
                return Resultado.Correcto();
            }, CancellationToken.None);
            return 0;
        });

    private static async Task<long> VersionesAsync(EscenarioCore e)
    {
        long total = 0;
        foreach (var t in Tablas)
        {
            total += await e.ConsultarEscalarAsync<long>($"SELECT COALESCE(SUM(version), 0) + COUNT(actualizado_en) FROM {t}");
        }

        return total;
    }

    private static Task<long> Cuenta(EscenarioCore e, string tabla, string condicion) => e.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM {tabla} WHERE {condicion}");

    private static BloqueDeVersion Cambiar(BloqueDeVersion b, Action<JsonNode> cambio)
    {
        var raiz = JsonNode.Parse(b.Contenido)!;
        cambio(raiz);
        return new BloqueDeVersion(b.Ambito, raiz.ToJsonString());
    }

    private static JsonNode Fila(JsonNode raiz, string lista, string id) => raiz[lista]!.AsArray().Single(f => (string)f!["id"]! == id)!;

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_CAT_01_el_central_exporta_solo_la_empresa_y_siempre_los_mismos_bytes()
    {
        using var a = await CentralAsync();

        var b1 = await ExportarAsync(a);
        var b2 = await ExportarAsync(a);

        Assert.Equal("empresa", b1.Ambito);
        Assert.Equal(b1.Contenido, b2.Contenido);
        Assert.StartsWith("{\"formato\":1,\"seccion\":\"cat\",\"empresaId\":\"" + E1 + "\"", b1.Contenido, StringComparison.Ordinal);
        foreach (var esperado in new[] { C1, C2, C3, P1, P2, Cod1, L1, "\"importe\":2417.63", "\"costoReferencia\":12.3456", "\"factor\":12.500000", "\"vigenteDesde\":\"2026-06-01T06:00:00.000\"", "Descripción «ficticia»" })
        {
            Assert.Contains(esperado, b1.Contenido, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("Solo-de-Tres", b1.Contenido, StringComparison.Ordinal);
        Assert.DoesNotContain(X3, b1.Contenido, StringComparison.Ordinal);
        Assert.DoesNotContain(Un3, b1.Contenido, StringComparison.Ordinal);
        Assert.DoesNotContain("creadoEn", b1.Contenido, StringComparison.Ordinal);

        // IT-607: la política va después de las listas; el precio de sucursal no viaja en la versión.
        Assert.Contains("\"listas\":[", b1.Contenido, StringComparison.Ordinal);
        Assert.True(b1.Contenido.IndexOf("\"politicas\":[", StringComparison.Ordinal) > b1.Contenido.IndexOf("\"listas\":[", StringComparison.Ordinal));
        Assert.Contains($"{{\"id\":\"{Po2}\",\"empresaId\":\"{E1}\",\"listaPrecioId\":\"{L1}\",\"categoriaId\":\"{CatH}\",\"variacionMinPct\":-3.2500,\"variacionMaxPct\":2.1250,\"activa\":false,\"vigenteDesde\":\"2026-02-01T06:00:00.000\"}}", b1.Contenido, StringComparison.Ordinal);
        Assert.DoesNotContain(Ps1, b1.Contenido, StringComparison.Ordinal);
        Assert.DoesNotContain("2391.57", b1.Contenido, StringComparison.Ordinal);
        Assert.DoesNotContain("preciosSucursal", b1.Contenido, StringComparison.Ordinal);
        Assert.DoesNotContain("\"version\"", b1.Contenido, StringComparison.Ordinal);
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_SYN_CAT_02_la_sucursal_valida_y_activa_y_queda_igual_al_central_sin_tocar_nada_al_repetir()
    {
        using var a = await CentralAsync();
        using var b = await SucursalAsync();
        var bloque = await ExportarAsync(a);
        var eventos = await b.ContarAsync("syn_bandeja_salida");

        Assert.Empty(await ValidarAsync(b, bloque));
        await ActivarAsync(b, bloque);

        Assert.Equal(bloque.Contenido, (await ExportarAsync(b)).Contenido);
        var versiones = await VersionesAsync(b);
        await ActivarAsync(b, bloque);
        Assert.Equal(versiones, await VersionesAsync(b));
        Assert.Equal(eventos, await b.ContarAsync("syn_bandeja_salida"));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_SYN_CAT_03_una_version_nueva_toca_solo_las_filas_distintas_y_quita_los_codigos_que_ya_no_estan()
    {
        using var a = await CentralAsync();
        using var b = await SucursalAsync();
        await ActivarAsync(b, await ExportarAsync(a));

        await SqlAsync(a,
        [
            $"UPDATE cat_concepto SET nombre = 'Servicio ficticio renombrado', version = version + 1 WHERE id = {Id(C2)}",
            $"UPDATE cat_precio SET vigente_hasta = '2026-09-01 06:00:00.000', version = version + 1 WHERE id = {Id(P2)}",
            $"INSERT INTO cat_precio (id, empresa_id, concepto_id, lista_precio_id, importe, vigente_desde, estado, creado_en) VALUES ({Id(P3)}, {Id(E1)}, {Id(C1)}, {Id(L1)}, 2610.41, '2026-09-01 06:00:00.000', 'activo', {C})",
            $"DELETE FROM cat_codigo WHERE id = {Id(Cod1)}",
            $"INSERT INTO cat_codigo (id, empresa_id, concepto_id, valor, tipo, creado_en) VALUES ({Id(Cod2)}, {Id(E1)}, {Id(C1)}, '7500000000024', 'barras', {C})",
        ]);
        var bloque = await ExportarAsync(a);

        Assert.Empty(await ValidarAsync(b, bloque));
        await ActivarAsync(b, bloque);

        Assert.Equal(bloque.Contenido, (await ExportarAsync(b)).Contenido);
        Assert.Equal(1, await b.ConsultarEscalarAsync<int>($"SELECT version FROM cat_concepto WHERE id = {Id(C1)}"));
        Assert.Equal(2, await b.ConsultarEscalarAsync<int>($"SELECT version FROM cat_concepto WHERE id = {Id(C2)}"));
        Assert.Equal(1, await b.ConsultarEscalarAsync<int>($"SELECT version FROM cat_precio WHERE id = {Id(P1)}"));
        Assert.Equal(2, await b.ConsultarEscalarAsync<int>($"SELECT version FROM cat_precio WHERE id = {Id(P2)}"));
        Assert.Equal(0, await b.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM cat_codigo WHERE id = {Id(Cod1)}"));
        Assert.Equal(1, await b.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM cat_precio WHERE vigente_hasta IS NULL AND estado = 'activo'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_001_no_se_activa_un_bloque_con_filas_o_identificadores_de_otra_empresa()
    {
        using var a = await CentralAsync();
        // En la sucursal, C2 ya existe como concepto de E3: el bloque de E1 no puede tocarlo aunque traiga su UUID.
        using var b = await SucursalAsync(
            $"INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, activo, creado_en) VALUES ({Id(Un3)}, {Id(E3)}, 'PZA', 'Pieza de Tres', 1, {C})",
            $"INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) VALUES ({Id(C2)}, {Id(E3)}, 'servicio', 'TRES-1', 'Ajeno', {Id(Un3)}, 0, 'activo', {C})");
        var bloque = await ExportarAsync(a);
        var conOtraEmpresa = Cambiar(bloque, r => Fila(r, "marcas", Ma)["empresaId"] = E3);

        Assert.Contains(await ValidarAsync(b, bloque), m => m.StartsWith("cat.version.otra_empresa: conceptos " + C2, StringComparison.Ordinal));
        Assert.Contains(await ValidarAsync(b, conOtraEmpresa), m => m.StartsWith("cat.version.otra_empresa: marcas " + Ma, StringComparison.Ordinal));
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => ActivarAsync(b, conOtraEmpresa));
        Assert.StartsWith("cat.version.otra_empresa", error.Message, StringComparison.Ordinal);
        Assert.Equal(1, await b.ContarAsync("cat_concepto"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_CAT_04_referencias_ciclos_y_claves_repetidas_se_rechazan_con_su_motivo()
    {
        using var a = await CentralAsync();
        // Un concepto que la sucursal creó por su cuenta con el mismo código (sin acentos ni mayúsculas) que uno del central.
        using var b = await SucursalAsync(
            $"INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, activo, creado_en) VALUES (UUID_TO_BIN('00000000-0000-7000-8000-00002e000001'), {Id(E1)}, 'LOC', 'Local', 1, {C})",
            $"INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) VALUES (UUID_TO_BIN('00000000-0000-7000-8000-00002e000002'), {Id(E1)}, 'producto', 'fic-001', 'Local', UUID_TO_BIN('00000000-0000-7000-8000-00002e000001'), 1, 'activo', {C})");
        var bloque = await ExportarAsync(a);
        var sinCategoria = Cambiar(bloque, r => Fila(r, "conceptos", C1)["categoriaId"] = "00000000-0000-7000-8000-0000ffff0001");
        var conCiclo = Cambiar(bloque, r => Fila(r, "conceptos", C1)["sustitutoId"] = C3);
        var mal = Cambiar(bloque, r => r["formato"] = 9);

        Assert.Contains(await ValidarAsync(b, bloque), m => m.StartsWith("cat.version.clave_repetida: conceptos codigo:FIC-001 (fila local)", StringComparison.Ordinal));
        Assert.Contains(await ValidarAsync(b, sinCategoria), m => m.StartsWith("cat.version.referencia_faltante: conceptos.categoriaId", StringComparison.Ordinal));
        Assert.Contains(await ValidarAsync(b, conCiclo), m => m.StartsWith("cat.version.ciclo: conceptos", StringComparison.Ordinal));
        Assert.Equal(["cat.version.formato_no_soportado"], await ValidarAsync(b, mal));
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => ActivarAsync(b, bloque));
        Assert.StartsWith("cat.version.activacion_rechazada", error.Message, StringComparison.Ordinal);
        Assert.Equal(1, await b.ContarAsync("cat_concepto"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_CAT_05_una_lista_en_otra_moneda_se_rechaza_al_validar_y_al_activar_sin_dejar_nada()
    {
        using var a = await CentralAsync();
        using var b = await SucursalAsync();
        var bloque = Cambiar(await ExportarAsync(a), r => Fila(r, "listas", L1)["monedaId"] = Usd);

        Assert.Equal(["cat.version.moneda_no_valida: " + Usd], await ValidarAsync(b, bloque));
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => ActivarAsync(b, bloque));

        Assert.StartsWith("cat.version.moneda_no_valida: " + Usd, error.Message, StringComparison.Ordinal);
        Assert.Equal(0, await b.ContarAsync("cat_concepto"));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_SYN_CAT_07_cancelar_el_precio_abierto_y_reabrir_el_anterior_en_una_version_se_activa_sin_chocar()
    {
        using var a = await CentralAsync();
        using var b = await SucursalAsync();
        await ActivarAsync(b, await ExportarAsync(a));

        // Lo que hace cancelar un precio futuro (ListasYPrecios, CancelarAsync): el abierto se cancela y el anterior vuelve a quedar abierto. P1 va antes que P2
        // por identificador: si la activación no cerrara primero el que deja de estar abierto, P1 chocaría con la llave de un solo precio abierto.
        await SqlAsync(a,
        [
            $"UPDATE cat_precio SET estado = 'cancelado', cancelado_en = '2026-05-20 10:00:00.000', motivo_cancelacion = 'Cancelación ficticia', version = version + 1 WHERE id = {Id(P2)}",
            $"UPDATE cat_precio SET vigente_hasta = NULL, version = version + 1 WHERE id = {Id(P1)}",
        ]);
        var bloque = await ExportarAsync(a);

        Assert.Empty(await ValidarAsync(b, bloque));
        await ActivarAsync(b, bloque);

        Assert.Equal(bloque.Contenido, (await ExportarAsync(b)).Contenido);
        Assert.Equal("cancelado", await b.ConsultarEscalarAsync<string>($"SELECT estado FROM cat_precio WHERE id = {Id(P2)}"));
        Assert.Equal(1, await b.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM cat_precio WHERE id = {Id(P1)} AND vigente_hasta IS NULL AND estado = 'activo'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task SPEC_CAT_002_la_politica_llega_por_version_se_cambia_en_su_lugar_y_un_bloque_sin_politicas_se_lee_vacio()
    {
        using var a = await CentralAsync();
        using var b = await SucursalAsync();

        // Un bloque anterior, sin la lista «politicas», sigue siendo formato 1: se valida y se activa sin políticas.
        var sinPoliticas = Cambiar(await ExportarAsync(a), r => r.AsObject().Remove("politicas"));
        Assert.Empty(await ValidarAsync(b, sinPoliticas));
        await ActivarAsync(b, sinPoliticas);
        Assert.Equal(0, await b.ContarAsync("cat_politica_precio_sucursal"));
        Assert.Equal(2, await b.ContarAsync("cat_precio"));

        await ActivarAsync(b, await ExportarAsync(a));
        Assert.Equal(1, await Cuenta(b, "cat_politica_precio_sucursal", $"id = {Id(Po1)} AND activa = 1 AND variacion_min_pct = -10 AND variacion_max_pct = 5 AND categoria_id IS NULL"));
        Assert.Equal(1, await Cuenta(b, "cat_politica_precio_sucursal", $"id = {Id(Po2)} AND activa = 0 AND variacion_min_pct = -3.25 AND categoria_id = {Id(CatH)}"));
        Assert.Equal(0, await b.ContarAsync("cat_precio_sucursal"));

        // Se cambia en su lugar (misma fila, versión 2) y activar no borra la que el central ya no trae.
        await SqlAsync(a, [$"UPDATE cat_politica_precio_sucursal SET variacion_min_pct = -3.0000, version = version + 1 WHERE id = {Id(Po1)}", $"DELETE FROM cat_politica_precio_sucursal WHERE id = {Id(Po2)}"]);
        var cambiada = await ExportarAsync(a);
        Assert.Empty(await ValidarAsync(b, cambiada));
        await ActivarAsync(b, cambiada);
        Assert.Equal(1, await Cuenta(b, "cat_politica_precio_sucursal", $"id = {Id(Po1)} AND variacion_min_pct = -3 AND version = 2"));
        Assert.Equal(1, await Cuenta(b, "cat_politica_precio_sucursal", $"id = {Id(Po2)}"));
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_CAT_002_politicas_con_referencia_faltante_o_con_la_llave_de_una_local_se_rechazan()
    {
        using var a = await CentralAsync();

        // IT-607 D4: la sucursal tiene su propia política de (L1, toda la lista) con otro id: no se fusiona, la versión se rechaza.
        using var b = await SucursalAsync(
            $"INSERT INTO cat_lista_precio (id, empresa_id, clave, nombre, moneda_id, incluye_impuesto, activa, creado_en) VALUES ({Id(L1)}, {Id(E1)}, 'GEN', 'Lista ficticia', {Id(Mxn)}, 1, 1, {C})",
            "INSERT INTO cat_politica_precio_sucursal (id, empresa_id, lista_precio_id, categoria_id, variacion_min_pct, variacion_max_pct, activa, vigente_desde, creado_en) VALUES "
                + $"(UUID_TO_BIN('00000000-0000-7000-8000-000029000009'), {Id(E1)}, {Id(L1)}, NULL, -1.0000, 1.0000, 1, {C}, {C})");
        var bloque = await ExportarAsync(a);
        var sinLista = Cambiar(bloque, r => Fila(r, "politicas", Po1)["listaPrecioId"] = "00000000-0000-7000-8000-0000ffff0002");
        var repetida = Cambiar(bloque, r => Fila(r, "politicas", Po2)["categoriaId"] = null);

        Assert.Contains(await ValidarAsync(b, bloque), m => m == $"cat.version.clave_repetida: politicas politica:{L1}/lista (fila local)");
        Assert.Contains(await ValidarAsync(b, sinLista), m => m.StartsWith("cat.version.referencia_faltante: politicas.listaPrecioId", StringComparison.Ordinal));
        Assert.Contains(await ValidarAsync(b, repetida), m => m == $"cat.version.clave_repetida: politicas politica:{L1}/lista");
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => ActivarAsync(b, bloque));
        Assert.Equal(1, await b.ContarAsync("cat_politica_precio_sucursal"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_CAT_06_cada_seccion_ignora_el_bloque_de_la_otra()
    {
        using var a = await CentralAsync();
        using var b = await SucursalAsync();
        var deCore = await a.EnOperacionAsync(s => s.GetServices<ISeccionDeVersion>().OfType<SeccionDeVersionDeCore>().Single().ExportarAsync(Guid.Parse(E1), CancellationToken.None));
        var deCat = await ExportarAsync(a);

        Assert.Empty(await ValidarAsync(b, deCore));
        await ActivarAsync(b, deCore);
        Assert.Equal(0, await b.ContarAsync("cat_concepto"));
        Assert.Empty(await b.EnOperacionAsync(s => s.GetServices<ISeccionDeVersion>().OfType<SeccionDeVersionDeCore>().Single().ValidarAsync(deCat, CancellationToken.None)));
    }
}
