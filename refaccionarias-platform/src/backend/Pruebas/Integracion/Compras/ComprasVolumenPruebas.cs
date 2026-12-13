using System.Diagnostics;
using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Compras;

/// <summary>Volumen de COM (IT-046 criterio 9; solo corre con <c>PLATAFORMA_VOLUMEN_COM=1</c>): 100,000 compras con sus recepciones; lista y detalle por debajo de 1 segundo y recibir 50 líneas por debajo de 2. Datos ficticios, sembrados directo en la base.</summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class ComprasVolumenPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const string Numeros =
        "(SELECT a.d + b.d * 10 + c.d * 100 + d.d * 1000 + x.d * 10000 + 1 AS n FROM "
        + "(SELECT 0 d UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9) a "
        + "CROSS JOIN (SELECT 0 d UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9) b "
        + "CROSS JOIN (SELECT 0 d UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9) c "
        + "CROSS JOIN (SELECT 0 d UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9) d "
        + "CROSS JOIN (SELECT 0 d UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9) x) t";

    [Fact(Timeout = 120_000)]
    public async Task IT_046_una_pagina_profunda_coincide_con_la_lista_completa_con_y_sin_filtros_y_con_empates_en_la_fecha()
    {
        var m = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        var emp = $"UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')";
        var suc = $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')";
        var prov = $"UUID_TO_BIN('{m.Proveedor}')";
        var almacen = $"UUID_TO_BIN('{m.Almacen}')";
        // 60 compras en grupos de 4 con la misma fecha (empates) y dos estados.
        await e.EjecutarAsync(
            "INSERT INTO com_compra (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, proveedor_id, documento_proveedor, almacen_id, estado, importe_total, huella, creado_en, creado_por) "
            + $"SELECT UUID_TO_BIN(UUID()), {emp}, {suc}, 'PD-', t.n, CONCAT('PD-', t.n), {prov}, CONCAT('PD-', t.n), {almacen}, IF(t.n % 3 = 0, 'registrada', 'recibida'), 50, REPEAT('0', 64), TIMESTAMPADD(SECOND, FLOOR(t.n / 4), '2026-01-01'), (SELECT id FROM core_usuario LIMIT 1) FROM {Numeros} WHERE t.n <= 60");

        async Task<string[]> FoliosAsync(string consulta, int tamano, int pagina)
        {
            var r = await e.ObtenerAsync($"/api/v1/com/compras?tamano={tamano}&pagina={pagina}{consulta}", m.Admin);
            Assert.Equal(HttpStatusCode.OK, r.Estado);
            return [.. r.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => d.GetProperty("folio").GetString()!)];
        }

        foreach (var consulta in new[] { string.Empty, "&estado=recibida", $"&proveedorId={m.Proveedor}&estado=registrada", "&pendientesDeRecibir=true" })
        {
            var completa = await FoliosAsync(consulta, 100, 1);
            Assert.NotEmpty(completa);
            Assert.Equal(completa.Length, completa.Distinct().Count());
            var porPaginas = new List<string>();
            for (var pagina = 1; pagina <= (completa.Length + 6) / 7; pagina++)
            {
                porPaginas.AddRange(await FoliosAsync(consulta, 7, pagina));
            }

            Assert.Equal(completa, porPaginas);
            Assert.Empty(await FoliosAsync(consulta, 7, 1000));
        }
    }

    [Fact(Timeout = 900_000)]
    public async Task IT_046_con_cien_mil_compras_la_lista_y_el_detalle_tardan_menos_de_1_s_y_recibir_50_lineas_menos_de_2_s()
    {
        if (Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_COM") != "1")
        {
            return; // los tiempos de la CI dependen de la máquina: se mide una vez en local
        }

        var m = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        var emp = $"UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')";
        var suc = $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')";
        var prov = $"UUID_TO_BIN('{m.Proveedor}')";
        var concepto = $"UUID_TO_BIN('{m.Producto}')";
        var almacen = $"UUID_TO_BIN('{m.Almacen}')";
        var huella = "REPEAT('0', 64)";
        await e.EjecutarAsync("CREATE TABLE tmp_vol (n INT NOT NULL PRIMARY KEY, compra BINARY(16) NOT NULL, linea BINARY(16) NOT NULL, recepcion BINARY(16) NOT NULL, rlinea BINARY(16) NOT NULL, hist BINARY(16) NOT NULL)");
        await e.EjecutarAsync($"INSERT INTO tmp_vol SELECT n, UUID_TO_BIN(UUID()), UUID_TO_BIN(UUID()), UUID_TO_BIN(UUID()), UUID_TO_BIN(UUID()), UUID_TO_BIN(UUID()) FROM {Numeros}");
        var momento = "TIMESTAMPADD(SECOND, v.n, '2026-01-01')";
        // Por lotes: cada instrucción debe terminar antes del tiempo máximo de un comando.
        for (var desde = 1; desde <= 100_000; desde += 10_000)
        {
            var hasta = desde + 9_999;
            await e.EjecutarAsync(
                $"INSERT INTO com_compra (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, proveedor_id, documento_proveedor, almacen_id, estado, importe_total, huella, creado_en, creado_por) "
                + $"SELECT v.compra, {emp}, {suc}, 'VC-', v.n, CONCAT('VC-', v.n), {prov}, CONCAT('VOL-', v.n), {almacen}, 'recibida', 50, {huella}, {momento}, (SELECT id FROM core_usuario LIMIT 1) FROM tmp_vol v WHERE v.n BETWEEN {desde} AND {hasta}");
            await e.EjecutarAsync(
                $"INSERT INTO com_compra_linea (id, empresa_id, sucursal_id, compra_id, orden, concepto_id, cantidad, costo_unitario, importe, creado_en) SELECT v.linea, {emp}, {suc}, v.compra, 1, {concepto}, 5, 10, 50, {momento} FROM tmp_vol v WHERE v.n BETWEEN {desde} AND {hasta}");
            await e.EjecutarAsync(
                $"INSERT INTO com_recepcion (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, compra_id, tipo, almacen_id, huella, creado_en, creado_por) "
                + $"SELECT v.recepcion, {emp}, {suc}, 'VR-', v.n, CONCAT('VR-', v.n), v.compra, 'recepcion', {almacen}, {huella}, {momento}, (SELECT id FROM core_usuario LIMIT 1) FROM tmp_vol v WHERE v.n BETWEEN {desde} AND {hasta}");
            await e.EjecutarAsync(
                $"INSERT INTO com_recepcion_linea (id, empresa_id, sucursal_id, recepcion_id, compra_linea_id, cantidad_recibida, cantidad_danada, costo_unitario, exceso, acumulada_resultante, creado_en) "
                + $"SELECT v.rlinea, {emp}, {suc}, v.recepcion, v.linea, 5, 0, 10, 0, 5, {momento} FROM tmp_vol v WHERE v.n BETWEEN {desde} AND {hasta}");
            await e.EjecutarAsync(
                $"INSERT INTO com_costo_historial (id, empresa_id, sucursal_id, proveedor_id, concepto_id, costo_unitario, recepcion_linea_id, corregido, creado_en) SELECT v.hist, {emp}, {suc}, {prov}, {concepto}, 10, v.rlinea, 0, {momento} FROM tmp_vol v WHERE v.n BETWEEN {desde} AND {hasta}");
        }

        Assert.Equal(100_000, await e.ContarAsync("com_compra", "documento_proveedor LIKE 'VOL-%'"));
        foreach (var tabla in new[] { "com_compra", "com_compra_linea", "com_recepcion", "com_recepcion_linea", "com_costo_historial" })
        {
            _ = await e.ConsultarEscalarAsync<string>($"ANALYZE TABLE {tabla}"); // las estadísticas que tendría una base en uso
        }


        // Los 50 artículos de la compra grande se crean antes de medir.
        var unidad = await e.UnidadAsync(m.Admin, "VOL");
        var productos = new List<string>();
        for (var i = 0; i < 50; i++)
        {
            productos.Add(await e.ProductoAsync(m.Admin, unidad, "VOLP-" + i));
        }

        var compraId = Guid.CreateVersion7();
        var lineas = productos.Select(p => (Id: Guid.CreateVersion7(), Producto: p)).ToList();
        var creada = await e.PublicarAsync("/api/v1/com/compras", m.Admin, new { compraId, proveedorId = m.Proveedor, documentoProveedor = "GRANDE", almacenId = m.Almacen, lineas = lineas.Select(l => MarcoDeCompras.LineaDeCompra(l.Id, l.Producto, 3m, 12.5m)).ToArray() });
        Assert.Equal(HttpStatusCode.Created, creada.Estado);

        _ = await e.ObtenerAsync("/api/v1/com/compras?tamano=1", m.Admin); // calentamiento de la aplicación, fuera de lo medido

        async Task<long> MedirAsync(string nombre, Func<Task<RespuestaHttp>> llamada, HttpStatusCode esperado = HttpStatusCode.OK)
        {
            var reloj = Stopwatch.StartNew();
            var r = await llamada();
            reloj.Stop();
            salida.WriteLine($"{nombre}: {reloj.ElapsedMilliseconds} ms");
            Assert.Equal(esperado, r.Estado);
            return reloj.ElapsedMilliseconds;
        }

        var enMedio = await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(compra) FROM tmp_vol WHERE n = 50000");
        var recepcionEnMedio = await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(recepcion) FROM tmp_vol WHERE n = 50000");
        var lista = await MedirAsync("lista de compras (50 por página)", () => e.ObtenerAsync("/api/v1/com/compras?tamano=50", m.Admin));
        var otraVez = await MedirAsync("lista de compras, segunda vez", () => e.ObtenerAsync("/api/v1/com/compras?tamano=50", m.Admin));
        var profunda = await MedirAsync("lista de compras, página 1000", () => e.ObtenerAsync("/api/v1/com/compras?tamano=50&pagina=1000", m.Admin));
        var filtrada = await MedirAsync("lista de compras por proveedor y estado", () => e.ObtenerAsync($"/api/v1/com/compras?proveedorId={m.Proveedor}&estado=recibida&tamano=50", m.Admin));
        var e2 = $"SELECT c.id FROM com_compra c WHERE c.empresa_id = {emp} AND c.sucursal_id = {suc} ORDER BY c.creado_en DESC, c.id DESC LIMIT 50 OFFSET 49950";
        salida.WriteLine("EXPLAIN ANALYZE ids página 1000: " + await e.ConsultarEscalarAsync<string>("EXPLAIN ANALYZE " + e2));
        var e3 = $"SELECT c.id FROM com_compra c WHERE c.empresa_id = {emp} AND c.sucursal_id = {suc} AND c.proveedor_id = {prov} AND c.estado = 'recibida' ORDER BY c.creado_en DESC, c.id DESC LIMIT 50";
        salida.WriteLine("EXPLAIN ANALYZE ids proveedor y estado: " + await e.ConsultarEscalarAsync<string>("EXPLAIN ANALYZE " + e3));
        var detalle = await MedirAsync("detalle de compra", () => e.ObtenerAsync($"/api/v1/com/compras/{enMedio}", m.Admin));
        var recepciones = await MedirAsync("recepciones de una compra", () => e.ObtenerAsync($"/api/v1/com/compras/{enMedio}/recepciones", m.Admin));
        var recepcion = await MedirAsync("detalle de recepción", () => e.ObtenerAsync($"/api/v1/com/recepciones/{recepcionEnMedio}", m.Admin));
        var historial = await MedirAsync("historial de costo", () => e.ObtenerAsync("/api/v1/com/costos-historial?tamano=50", m.Admin));
        var devoluciones = await MedirAsync("lista de devoluciones", () => e.ObtenerAsync("/api/v1/com/devoluciones?tamano=50", m.Admin));
        var recibir = await MedirAsync(
            "recibir 50 líneas",
            () => m.RecibirAsync(m.Admin, compraId.ToString(), new { recepcionId = Guid.CreateVersion7(), lineas = lineas.Select(l => new { recepcionLineaId = Guid.CreateVersion7(), compraLineaId = l.Id, cantidadRecibida = 3m, cantidadDanada = 0m }).ToArray() }),
            HttpStatusCode.Created);

        Assert.All(new[] { lista, otraVez, profunda, filtrada, detalle, recepciones, recepcion, historial, devoluciones }, ms => Assert.True(ms < 1000, $"{ms} ms"));
        Assert.True(recibir < 2000, $"recibir 50 líneas: {recibir} ms");
    }
}
