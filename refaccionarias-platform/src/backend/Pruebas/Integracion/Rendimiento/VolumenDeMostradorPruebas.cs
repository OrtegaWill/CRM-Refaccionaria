using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Rendimiento;

/// <summary>
/// IT-126 (lista de liberación 2.6). NFR-REN-02: agregar una línea a la venta en 300 ms o menos. NFR-ESC-01: 20 terminales simultáneas sin degradar los indicadores
/// (búsqueda 1 s, agregar línea 300 ms, confirmar 10 líneas 2 s, existencia 500 ms). Los indicadores son el percentil 95. Volumen: 50 000 productos con precio y saldo y
/// 100 000 documentos, solo encabezados: sin líneas ni movimientos. La carga tarda: solo corre con <c>PLATAFORMA_VOLUMEN_REN=1</c>
/// (sin ella sale omitida) y se mide en local. La confirmación se mide sin cobro: el «con pago» de NFR-REN-03 no se mide aquí. El servidor y las terminales comparten máquina y no hay red.
/// NFR-REN-07 (carga en la terminal con caché) no se mide aquí: exige un navegador. Datos ficticios.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class VolumenDeMostradorPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const int Productos = 50_000;
    private const int Documentos = 100_000;
    private const int Vendibles = 100;
    private const int Terminales = 20;

    [PruebaDeVolumen(Timeout = 480_000)]
    public async Task NFR_REN_02_agregar_una_linea_a_la_venta_tarda_300_ms_o_menos_en_el_percentil_95()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var (t, productos, cliente) = await CargarAsync(e);
        var peor = new Dictionary<string, double>();

        // Agregar la línea N es recalcular el carrito con N líneas: se mide la primera, la décima y la trigésima.
        foreach (var n in new[] { 1, 10, 30 })
        {
            var lineas = productos.Take(n).Select(p => new LineaDePrueba(p, 1m)).ToArray();
            var tiempos = new ConcurrentQueue<double>();
            for (var i = 0; i < 40; i++)
            {
                await CronometrarAsync(tiempos, () => e.CalcularAsync(t.Admin, lineas, cliente), HttpStatusCode.OK);
            }

            peor[$"Agregar la línea {n}"] = Informar($"Agregar la línea {n}", tiempos);
        }

        Assert.All(peor, p => Assert.True(p.Value <= 300, $"NFR-REN-02: {p.Key}, p95 {p.Value:0} ms"));
    }

    [PruebaDeVolumen(Timeout = 480_000)]
    public async Task NFR_ESC_01_con_20_terminales_simultaneas_los_indicadores_de_rendimiento_no_se_degradan()
    {
        const int Ventas = 5;
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var (t, productos, cliente) = await CargarAsync(e);
        var terminales = new List<string>();
        for (var i = 0; i < Terminales; i++)
        {
            terminales.Add(await EscenarioCatalogo.UsuarioAsync(e, "terminal" + i, EscenarioVentas.Todos));
        }

        var busqueda = new ConcurrentQueue<double>();
        var linea = new ConcurrentQueue<double>();
        var existencia = new ConcurrentQueue<double>();
        var confirmacion = new ConcurrentQueue<double>();
        var guardia = Stopwatch.StartNew();

        async Task Operar(int numero)
        {
            var token = terminales[numero];
            var azar = new Random(1000 + numero);

            // Pausa de quien atiende el mostrador, entre 200 y 800 ms.
            Task Pausa() => Task.Delay(azar.Next(200, 800));

            for (var v = 0; v < Ventas; v++)
            {
                var carrito = new List<LineaDePrueba>();
                var total = 0m;
                await Pausa();
                // En mostrador se busca por código exacto o por palabras del nombre: se alternan, y las dos deben encontrar algo.
                var texto = (numero + v) % 2 == 0 ? $"VOL-{azar.Next(1, Productos):000000}" : $"volumen {azar.Next(100, 499)}";
                var encontrados = await CronometrarAsync(busqueda, () => e.ObtenerAsync($"/api/v1/cat/conceptos?q={Uri.EscapeDataString(texto)}&tamano=20", token), HttpStatusCode.OK);
                Assert.True(encontrados.Cuerpo.GetProperty("total").GetInt64() > 0, "La búsqueda volvió vacía: " + encontrados.Texto);
                foreach (var producto in productos.OrderBy(_ => azar.Next()).Take(10))
                {
                    await Pausa();
                    carrito.Add(new(producto, 1m));
                    var calculo = await CronometrarAsync(linea, () => e.CalcularAsync(token, carrito, cliente), HttpStatusCode.OK);
                    total = calculo.Cuerpo.GetProperty("totales").GetProperty("total").GetDecimal();
                }

                await Pausa();
                await CronometrarAsync(existencia, () => e.ObtenerAsync($"/api/v1/inv/saldos?conceptoId={carrito[0].Concepto}&almacenId={t.Almacen}", token), HttpStatusCode.OK);
                await CronometrarAsync(
                    confirmacion, () => e.VenderAsync(token, EscenarioVentas.NuevoId(), carrito, total, cliente, clave: Guid.NewGuid().ToString("N")), HttpStatusCode.Created);
            }
        }

        await Task.WhenAll(Enumerable.Range(0, Terminales).Select(n => Task.Run(() => Operar(n))));
        salida.WriteLine($"{Terminales} terminales, {Terminales * Ventas} ventas de 10 líneas en {guardia.Elapsed.TotalSeconds:0.0} s");
        var medidas = new[]
        {
            ("Búsqueda (NFR-REN-01)", Informar("Búsqueda", busqueda), 1000d),
            ("Agregar línea (NFR-REN-02)", Informar("Agregar línea", linea), 300d),
            ("Confirmar 10 líneas, sin cobro (NFR-REN-03)", Informar("Confirmar 10 líneas", confirmacion), 2000d),
            ("Existencia (NFR-REN-04)", Informar("Existencia", existencia), 500d),
        };
        var fuera = medidas.Where(m => m.Item2 > m.Item3).Select(m => $"{m.Item1}: p95 {m.Item2:0} ms, meta {m.Item3:0} ms").ToArray();
        Assert.True(fuera.Length == 0, "NFR-ESC-01: " + string.Join("; ", fuera));
    }

    private static async Task<RespuestaHttp> CronometrarAsync(ConcurrentQueue<double> tiempos, Func<Task<RespuestaHttp>> peticion, HttpStatusCode esperado)
    {
        var reloj = Stopwatch.StartNew();
        var r = await peticion();
        tiempos.Enqueue(reloj.Elapsed.TotalMilliseconds);
        Assert.True(r.Estado == esperado, r.Texto);
        return r;
    }

    /// <summary>Escribe mediana, percentil 95 y peor, y devuelve el percentil 95.</summary>
    private double Informar(string nombre, ConcurrentQueue<double> tiempos)
    {
        var orden = tiempos.Order().ToArray();
        var p95 = orden[(int)Math.Ceiling(orden.Length * 0.95) - 1];
        salida.WriteLine($"{nombre}: mediana {orden[orden.Length / 2]:0} ms, p95 {p95:0} ms, peor {orden[^1]:0} ms ({orden.Length} medidas)");
        return p95;
    }

    private async Task<(Tienda Tienda, List<string> Productos, string Cliente)> CargarAsync(EscenarioDeSesion e)
    {
        var guardia = Stopwatch.StartNew();
        var t = await e.TiendaAsync();
        var productos = new List<string>();
        for (var i = 0; i < Vendibles; i++)
        {
            productos.Add(await e.ProductoAsync(t, "MOS-" + i, 100m + i, existencia: 100_000m));
        }

        var cliente = await e.ClienteAsync(t, "Cliente Ficticio de Mostrador", new { descuentoPorcentaje = 5m, version = 0 });
        var empresa = $"UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')";
        var sucursal = $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')";
        const string Admin = "(SELECT id FROM core_usuario WHERE nombre_acceso = 'admin')";
        await e.EjecutarAsync("SET SESSION cte_max_recursion_depth = 2000000");
        await e.EjecutarAsync("CREATE TABLE numeros_prueba (i INT NOT NULL PRIMARY KEY, id BINARY(16) NOT NULL)");
        await e.EjecutarAsync(
            "INSERT INTO numeros_prueba (i, id) WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1000) "
            + "SELECT a.i + (b.i - 1) * 1000, UUID_TO_BIN(UUID(), 1) FROM n a CROSS JOIN n b WHERE b.i <= 100");
        await e.EjecutarAsync(
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) "
            + $"SELECT id, {empresa}, 'producto', CONCAT('VOL-', LPAD(i, 6, '0')), CONCAT('Producto de volumen ', i), UUID_TO_BIN('{t.Unidad}'), 1, 'activo', UTC_TIMESTAMP(3) FROM numeros_prueba WHERE i <= {Productos}");
        await e.EjecutarAsync(
            "INSERT INTO cat_precio (id, empresa_id, concepto_id, lista_precio_id, importe, vigente_desde, estado, motivo, creado_en, creado_por) "
            + $"SELECT UUID_TO_BIN(UUID(), 1), {empresa}, id, UUID_TO_BIN('{t.Lista}'), 100, '2026-01-01', 'activo', 'Carga de volumen', UTC_TIMESTAMP(3), {Admin} FROM numeros_prueba WHERE i <= {Productos}");
        await e.EjecutarAsync(
            "INSERT INTO inv_saldo (id, empresa_id, sucursal_id, concepto_id, almacen_id, existencia, reservado, en_transito, actualizado_en) "
            + $"SELECT UUID_TO_BIN(UUID(), 1), {empresa}, {sucursal}, id, UUID_TO_BIN('{t.Almacen}'), 20, 0, 0, UTC_TIMESTAMP(3) FROM numeros_prueba WHERE i <= {Productos}");
        await e.EjecutarAsync(
            "SET unique_checks = 0; SET foreign_key_checks = 0; "
            + "INSERT INTO ven_documento (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, vendedor_id, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, "
            + "total, importe_pagado, saldo_por_pagar, fecha_local, huella, creado_en) "
            + $"SELECT id, {empresa}, {sucursal}, 'VOL-', i, CONCAT('VOL-', LPAD(i, 7, '0')), UUID_TO_BIN('{cliente}'), 'Cliente Ficticio de Mostrador', {Admin}, 'USD', 1, 100, 0, 16, 116, 116, 0, '2026-01-01', "
            + $"REPEAT('a', 64), DATE_ADD('2025-01-01', INTERVAL i * 30 SECOND) FROM numeros_prueba WHERE i <= {Documentos}");
        await e.EjecutarAsync("ANALYZE TABLE cat_concepto, cat_precio, inv_saldo, ven_documento");
        Assert.Equal(Documentos, await e.ContarAsync("ven_documento"));
        salida.WriteLine($"Carga: {guardia.Elapsed.TotalSeconds:0.0} s; {Productos + Vendibles} productos, {Documentos} documentos");
        return (t, productos, cliente);
    }
}

/// <summary>Un <c>Fact</c> que sale como omitido si no se pide la medición con <c>PLATAFORMA_VOLUMEN_REN=1</c>.</summary>
public sealed class PruebaDeVolumenAttribute : FactAttribute
{
    public PruebaDeVolumenAttribute()
    {
        if (Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_REN") != "1")
        {
            Skip = "Medición de volumen: solo con PLATAFORMA_VOLUMEN_REN=1.";
        }
    }
}
