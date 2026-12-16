using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compras.Aplicacion.Sincronizacion;
using Plataforma.Compras.Contratos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Automotriz;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Compras;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-662 (SPEC-SYN-002 §7.2, §8.6 y §8.10; DEC-274; BR-CORE-001): línea base de COM y producto por proveedor. Opera por la API en las DOS sucursales de la misma empresa; hace de
/// central la misma base, vaciadas las tablas de COM (terceros, productos, usuarios y empresas ya están, como en el central). El producto por proveedor es de la empresa: para
/// simular dos sucursales con bases propias se quita del bloque de una lo que dio de alta la otra. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class LineaBaseDeComprasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string[] Tablas =
    [
        "com_documento_proveedor_origen", "com_documento_proveedor", "com_devolucion_linea", "com_devolucion", "com_costo_historial", "com_recepcion_linea", "com_recepcion",
        "com_orden_linea", "com_orden", "com_compra_linea", "com_compra", "com_cotizacion_proveedor_linea", "com_cotizacion_proveedor", "com_requisicion_linea", "com_requisicion",
        "com_producto_proveedor",
    ];

    private static readonly string[] OrdenDeCarga =
    [
        "com_producto_proveedor", "com_requisicion", "com_requisicion_linea", "com_cotizacion_proveedor", "com_cotizacion_proveedor_linea", "com_compra", "com_compra_linea", "com_orden",
        "com_orden_linea", "com_recepcion", "com_recepcion_linea", "com_costo_historial", "com_devolucion", "com_devolucion_linea", "com_documento_proveedor",
        "com_documento_proveedor_origen",
    ];

    private static readonly ContextoDeCarga Norte = new(EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId);
    private static readonly ContextoDeCarga Sur = Norte with { SucursalId = EscenarioDeSesion.OtraSucursalId };

    private static string Nuevo() => Guid.CreateVersion7().ToString();

    private static string Gu(object id) => $"UUID_TO_BIN('{id}')";

    private static void Ok(RespuestaHttp r, HttpStatusCode esperado = HttpStatusCode.OK) => Assert.True(r.Estado == esperado, r.Texto);

    private sealed record Operado(MarcoDeCompras C, string Pp1, string Pp2, string CompraConPp, string LineaConPp, string CompraSur, string LineaSurP1, string LineaSurP2) : IDisposable
    {
        public EscenarioDeSesion E => C.E;

        public void Dispose() => C.E.Dispose();
    }

    /// <summary>
    /// Primera sucursal: producto por proveedor PP1 (principal), requisición, cotización, orden enviada (su compra) y recibida, factura sobre esa recepción, compra directa
    /// recibida, corregida y devuelta, y una compra cuya línea cita PP1. Segunda sucursal: su producto por proveedor PP2 (otro producto) y una compra con una línea que cita PP1 y otra
    /// que cita PP2.
    /// </summary>
    private async Task<Operado> OperarAsync()
    {
        var c = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = c.E;
        var comprador = await e.ConPermisosAsync(
            "comprador662",
            PermisosDeCompras.CompraRegistrar, PermisosDeCatalogo.CostoConsultar, PermisosDeCompras.CompraAutorizar, PermisosDeCompras.RecepcionRegistrar,
            PermisosDeCompras.RequisicionRegistrar, PermisosDeCompras.DocumentoProveedorRegistrar);
        await e.SerieAsync(c.Admin, "com.orden");
        Ok(await e.PublicarAsync("/api/v1/core/series", c.Admin, new { tipoDocumento = "com.requisicion", prefijo = "RQ-", siguiente = 1, longitud = 5 }), HttpStatusCode.Created);
        var unidad = await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(unidad_medida_id) FROM cat_concepto WHERE id = {Gu(c.Producto)}");
        var otroProducto = await e.ProductoAsync(c.Admin, unidad, "COM-662");
        Task<RespuestaHttp> Post(string ruta, object cuerpo) => e.ConClaveAsync(HttpMethod.Post, ruta, comprador, cuerpo, Guid.NewGuid().ToString());
        async Task<int> VersionAsync(string ruta) => (await e.ObtenerAsync(ruta, comprador)).Cuerpo.GetProperty("version").GetInt32();

        var pp1 = await Post("/api/v1/com/productos-proveedor", new { proveedorId = c.Proveedor, conceptoId = c.Producto, codigoProveedor = "PP-6621", esPrincipal = true });
        Ok(pp1, HttpStatusCode.Created);

        var requisicion = Nuevo();
        var linea = Nuevo();
        Ok(await Post("/api/v1/com/requisiciones", new { requisicionId = requisicion, lineas = new[] { new { lineaId = linea, conceptoId = c.Producto, cantidad = 8m } } }), HttpStatusCode.Created);
        var cotizacion = Nuevo();
        Ok(await Post("/api/v1/com/cotizaciones-proveedor", new
        {
            cotizacionId = cotizacion,
            proveedorId = c.Proveedor,
            requisicionId = requisicion,
            referenciaProveedor = "COT-662",
            fecha = "2026-12-01",
            vigenteHasta = "2099-01-01",
            plazoEntregaDias = 3,
            lineas = new[] { new { lineaId = Nuevo(), conceptoId = c.Producto, cantidad = 8m, costoUnitario = 100.37m, requisicionLineaId = linea } },
        }), HttpStatusCode.Created);
        var orden = Nuevo();
        Ok(await Post("/api/v1/com/ordenes", new
        {
            ordenId = orden,
            proveedorId = c.Proveedor,
            cotizacionId = cotizacion,
            almacenId = c.Almacen,
            fechaEntregaEsperada = "2099-01-15",
            lineas = new[] { new { lineaId = Nuevo(), conceptoId = c.Producto, cantidad = 8m, costoUnitario = 100.37m, requisicionLineaId = linea } },
        }), HttpStatusCode.Created);
        Ok(await Post($"/api/v1/com/ordenes/{orden}/confirmar", new { version = await VersionAsync($"/api/v1/com/ordenes/{orden}") }));
        var enviada = await Post($"/api/v1/com/ordenes/{orden}/enviar", new { version = await VersionAsync($"/api/v1/com/ordenes/{orden}") });
        Ok(enviada);
        var compra = enviada.Propiedad("compraId")!;
        var lineaDeCompra = (await e.ObtenerAsync($"/api/v1/com/compras/{compra}", comprador)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var recepcion = Guid.CreateVersion7();
        Ok(await c.RecibirAsync(comprador, compra, MarcoDeCompras.CuerpoDeRecepcion(recepcion, lineaDeCompra, 5m), Guid.NewGuid().ToString()), HttpStatusCode.Created);
        Ok(await Post("/api/v1/com/documentos-proveedor", new
        {
            documentoId = Nuevo(),
            tipo = "factura",
            proveedorId = c.Proveedor,
            folioProveedor = "F-6621",
            fechaDocumento = "2026-01-10",
            vence = "2026-02-09",
            subtotal = 501.85m,
            impuestos = 16.07m,
            origenes = new[] { new { tipo = "com.recepcion", id = recepcion.ToString() } },
        }), HttpStatusCode.Created);

        var directa = await c.RecibidaAsync(6m, 100.37m, "REM-662");
        Ok(await c.CorregirAutorizadaAsync(directa.Recepcion, Guid.CreateVersion7(), directa.RecepcionLinea, 5m, 0m), HttpStatusCode.Created);
        _ = await c.DevolverOkAsync(directa.Recepcion, directa.RecepcionLinea, 2m);

        var compraConPp = Nuevo();
        var lineaConPp = Nuevo();
        Ok(await e.PublicarAsync("/api/v1/com/compras", c.Admin, new
        {
            compraId = compraConPp,
            proveedorId = c.Proveedor,
            documentoProveedor = "REM-6622",
            almacenId = c.Almacen,
            lineas = new[] { new { lineaId = lineaConPp, conceptoId = c.Producto, cantidad = 3m, costoUnitario = 77.19m, productoProveedorId = pp1.Propiedad("id") } },
        }), HttpStatusCode.Created);

        // La segunda sucursal.
        var sur = await e.UsuarioEnLaSegundaSucursalAsync("sur662", [.. MarcoDeCompras.PermisosDeCom.Concat(EscenarioInventarios.Todos).Append(PermisosDeCatalogo.CostoConsultar).Distinct()]);
        Ok(await e.DesdeLaSegundaAsync(HttpMethod.Post, "/api/v1/core/series", sur, new { tipoDocumento = "com.compra", prefijo = "S2C-", siguiente = 1, longitud = 5 }), HttpStatusCode.Created);
        var almacen = await e.DesdeLaSegundaAsync(HttpMethod.Post, "/api/v1/inv/almacenes", sur, new { clave = "SUR", nombre = "Almacén sur", tipo = "vendible" });
        Ok(almacen, HttpStatusCode.Created);
        var pp2 = await e.DesdeLaSegundaAsync(HttpMethod.Post, "/api/v1/com/productos-proveedor", sur, new { proveedorId = c.Proveedor, conceptoId = otroProducto, codigoProveedor = "PP-6622" });
        Ok(pp2, HttpStatusCode.Created);
        var compraSur = Nuevo();
        var (lineaSur1, lineaSur2) = (Nuevo(), Nuevo());
        Ok(await e.DesdeLaSegundaAsync(HttpMethod.Post, "/api/v1/com/compras", sur, new
        {
            compraId = compraSur,
            proveedorId = c.Proveedor,
            documentoProveedor = "REM-S662",
            almacenId = almacen.Propiedad("id"),
            lineas = new[]
            {
                new { lineaId = lineaSur1, conceptoId = c.Producto, cantidad = 2m, costoUnitario = 88.41m, productoProveedorId = pp1.Propiedad("id") },
                new { lineaId = lineaSur2, conceptoId = otroProducto, cantidad = 4m, costoUnitario = 12.03m, productoProveedorId = pp2.Propiedad("id") },
            },
        }), HttpStatusCode.Created);
        return new Operado(c, pp1.Propiedad("id")!, pp2.Propiedad("id")!, compraConPp, lineaConPp, compraSur, lineaSur1, lineaSur2);
    }

    private static async Task<Dictionary<string, List<string>>> FotoAsync(EscenarioDeSesion e)
    {
        var foto = new Dictionary<string, List<string>>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        foreach (var tabla in Tablas)
        {
            var filas = new List<string>();
            await using var lector = await new MySqlCommand($"SELECT * FROM {tabla} ORDER BY id", conexion).ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                filas.Add(string.Join("|", Enumerable.Range(0, lector.FieldCount).Select(i => lector.IsDBNull(i)
                    ? "NULL"
                    : lector.GetValue(i) switch
                    {
                        byte[] b => Convert.ToHexString(b),
                        DateTime f => f.ToString("O", CultureInfo.InvariantCulture),
                        var v => Convert.ToString(v, CultureInfo.InvariantCulture)!,
                    })));
            }

            foto[tabla] = filas;
        }

        return foto;
    }

    private static void Iguales(Dictionary<string, List<string>> esperada, Dictionary<string, List<string>> real)
    {
        foreach (var (nombre, filas) in esperada)
        {
            Assert.True(filas.SequenceEqual(real[nombre]), $"{nombre}:\nesperado\n{string.Join('\n', filas)}\nreal\n{string.Join('\n', real[nombre])}");
        }
    }

    private static Task VaciarAsync(EscenarioDeSesion e) =>
        e.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0; " + string.Concat(Tablas.Select(t => $"DELETE FROM {t}; ")) + "SET FOREIGN_KEY_CHECKS = 1;");

    private static Task<T> ConExportadorAsync<T>(EscenarioDeSesion e, Func<IExportadorDeLineaBase, Task<T>> trabajo) =>
        e.EnOperacionAsync(s => trabajo(s.GetServices<IExportadorDeLineaBase>().OfType<ExportadorDeLineaBaseDeCompras>().Single()));

    private static Task<List<BloqueDeLineaBase>> ExportarAsync(EscenarioDeSesion e, Guid sucursal) =>
        ConExportadorAsync(e, async x =>
        {
            var bloques = new List<BloqueDeLineaBase>();
            await foreach (var b in x.ExportarAsync(EscenarioDeSesion.EmpresaId, sucursal, CancellationToken.None))
            {
                bloques.Add(b);
            }

            return bloques;
        });

    private static Task<TotalesDeModulo> TotalesAsync(EscenarioDeSesion e, Guid sucursal, DateOnly desde, DateOnly hasta) =>
        ConExportadorAsync(e, x => x.TotalesAsync(sucursal, desde, hasta, CancellationToken.None));

    /// <summary>Carga los bloques en UNA transacción, como el cierre de la línea base: si un bloque lanza, no queda nada.</summary>
    private static Task CargarAsync(EscenarioDeSesion e, IEnumerable<BloqueDeLineaBase> bloques, ContextoDeCarga contexto) =>
        e.EnOperacionAsync(async s =>
        {
            var exportador = s.GetServices<IExportadorDeLineaBase>().OfType<ExportadorDeLineaBaseDeCompras>().Single();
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

    private static BloqueDeLineaBase Editar(BloqueDeLineaBase b, Action<JsonArray> cambio)
    {
        var raiz = JsonNode.Parse(b.Contenido)!;
        cambio(raiz["filas"]!.AsArray());
        return b with { Contenido = raiz.ToJsonString() };
    }

    private static List<BloqueDeLineaBase> Cambiar(List<BloqueDeLineaBase> bloques, string tabla, Action<JsonArray> cambio) =>
        [.. bloques.Select(b => TablaDe(b) == tabla ? Editar(b, cambio) : b)];

    private static IEnumerable<JsonNode> Con(JsonArray filas, string columna, string valor) => filas.Where(f => (string?)f![columna] == valor).Select(f => f!);

    [Fact(Timeout = 400_000)]
    public async Task AC_SYN_8_6_COM_01_dos_sucursales_viajan_en_orden_de_carga_se_cargan_igual_y_repetir_no_cambia_nada()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var foto = await FotoAsync(e);
        Assert.All(foto.Values, filas => Assert.NotEmpty(filas));
        var todo = (DateOnly.MinValue, DateOnly.MaxValue);
        var dias = (new DateOnly(2000, 1, 1), new DateOnly(2100, 1, 1));
        async Task<List<IReadOnlyDictionary<string, decimal>>> TodosLosTotalesAsync()
        {
            var lista = new List<IReadOnlyDictionary<string, decimal>>();
            foreach (var s in new[] { EscenarioDeSesion.SucursalId, EscenarioDeSesion.OtraSucursalId })
            {
                foreach (var (desde, hasta) in new[] { todo, dias })
                {
                    lista.Add((await TotalesAsync(e, s, desde, hasta)).Totales);
                }
            }

            return lista;
        }

        var totales = await TodosLosTotalesAsync();

        var norte = await ExportarAsync(e, EscenarioDeSesion.SucursalId);
        var sur = await ExportarAsync(e, EscenarioDeSesion.OtraSucursalId);

        // Mutación 1: todo lo de la sucursal viaja (lo de antes del enlace), en orden de carga; nada de la otra.
        Assert.Equal(Enumerable.Range(1, norte.Count), norte.Select(b => b.Numero));
        Assert.All(norte, b => Assert.Equal("com", b.Modulo));
        Assert.Equal(OrdenDeCarga, norte.Select(TablaDe).Distinct());
        Assert.All(norte, b => Assert.DoesNotContain(o.CompraSur, b.Contenido, StringComparison.Ordinal));
        Assert.Contains(sur, b => b.Contenido.Contains(o.LineaSurP2, StringComparison.Ordinal));
        Assert.All(sur.Where(b => TablaDe(b) != "com_producto_proveedor"), b => Assert.DoesNotContain(o.CompraConPp, b.Contenido, StringComparison.Ordinal));

        // La corrección va después de la recepción que corrige.
        var recepciones = norte.Where(b => TablaDe(b) == "com_recepcion").SelectMany(b => JsonNode.Parse(b.Contenido)!["filas"]!.AsArray()).Select(f => (string)f!["tipo"]!).ToList();
        Assert.Equal("correccion", recepciones[^1]);

        // Ninguna columna se queda atrás: cada bloque trae exactamente las columnas no calculadas de su tabla.
        foreach (var bloque in norte)
        {
            var enviadas = JsonElement.Parse(bloque.Contenido).GetProperty("filas")[0].EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal);
            var delEsquema = await e.ConsultarEscalarAsync<string>(
                $"SELECT GROUP_CONCAT(column_name ORDER BY BINARY column_name SEPARATOR ',') FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = '{TablaDe(bloque)}' AND extra NOT LIKE '%GENERATED%'");
            Assert.Equal(delEsquema, string.Join(',', enviadas));
        }

        await VaciarAsync(e);
        await CargarAsync(e, norte, Norte);
        await CargarAsync(e, sur, Sur);
        Iguales(foto, await FotoAsync(e));
        Assert.Equal(1, await e.ContarAsync("com_compra_linea", $"id = {Gu(o.LineaConPp)} AND producto_proveedor_id = {Gu(o.Pp1)}"));
        var despues = await TodosLosTotalesAsync();
        for (var i = 0; i < totales.Count; i++)
        {
            Assert.Equal(totales[i], despues[i]);
        }

        Assert.Equal(1m, totales[2]["compras"]);
        Assert.Equal(2m, totales[2]["filas.com_compra_linea"]);
        Assert.Equal(await e.ConsultarEscalarAsync<decimal>($"SELECT SUM(importe_total) FROM com_compra WHERE sucursal_id = {Gu(EscenarioDeSesion.SucursalId)}"), totales[1]["importeCompras"]);
        Assert.DoesNotContain(totales[0].Keys, k => k.Contains("producto_proveedor", StringComparison.Ordinal));

        // Mutación 4: cargar dos veces, y en otro orden de sucursales, no cambia nada.
        await CargarAsync(e, sur, Sur);
        await CargarAsync(e, norte, Norte);
        Iguales(foto, await FotoAsync(e));
    }

    [Fact(Timeout = 400_000)]
    public async Task AC_SYN_8_6_COM_02_D1_queda_el_producto_proveedor_del_central_y_D2_solo_se_rellenan_lineas_nulas_del_mismo_proveedor_y_producto()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var foto = await FotoAsync(e);
        var (x1, x2) = (Nuevo(), Nuevo());

        // Con bases propias, la primera sucursal no conoce PP2; la segunda dio de alta los suyos con otros identificadores: X1 choca con PP1 por proveedor y producto, X2 por código.
        var norte = Cambiar(await ExportarAsync(e, EscenarioDeSesion.SucursalId), "com_producto_proveedor", filas =>
        {
            foreach (var f in Con(filas, "id", o.Pp2).ToList())
            {
                _ = filas.Remove(f);
            }
        });
        var sur = Cambiar(await ExportarAsync(e, EscenarioDeSesion.OtraSucursalId), "com_producto_proveedor", filas =>
        {
            Con(filas, "id", o.Pp1).Single()["id"] = x1;
            var segundo = Con(filas, "id", o.Pp2).Single();
            segundo["id"] = x2;
            segundo["codigo_proveedor"] = "PP-6621";
        });
        sur = Cambiar(sur, "com_compra_linea", filas =>
        {
            Con(filas, "id", o.LineaSurP1).Single()["producto_proveedor_id"] = x1;
            Con(filas, "id", o.LineaSurP2).Single()["producto_proveedor_id"] = x2;
        });

        await VaciarAsync(e);
        await CargarAsync(e, norte, Norte);
        await CargarAsync(e, sur, Sur);

        // Mutación 2: la línea de la segunda apunta al del central con su proveedor y producto; la del otro producto queda nula (nunca al de otro producto).
        Assert.Equal(1, await e.ContarAsync("com_producto_proveedor"));
        Assert.Equal(0, await e.ContarAsync("com_producto_proveedor", $"id IN ({Gu(x1)}, {Gu(x2)})"));
        Assert.Equal(1, await e.ContarAsync("com_compra_linea", $"id = {Gu(o.LineaSurP1)} AND producto_proveedor_id = {Gu(o.Pp1)}"));
        Assert.Equal(1, await e.ContarAsync("com_compra_linea", $"id = {Gu(o.LineaSurP2)} AND producto_proveedor_id IS NULL"));

        // D2: líneas ya copiadas por un evento sin producto por proveedor. Repetir la carga solo rellena la del mismo proveedor y producto.
        await e.EjecutarAsync($"UPDATE com_compra_linea SET producto_proveedor_id = NULL WHERE id IN ({Gu(o.LineaConPp)}, {Gu(o.LineaSurP1)})");

        // Una fila que dice otra compra u otro producto que la línea guardada no la rellena, aunque con esos datos sí haya producto por proveedor en el central (Y).
        var otraCompra = await e.ConsultarEscalarAsync<string>(
            $"SELECT BIN_TO_UUID(id) FROM com_compra WHERE sucursal_id = {Gu(EscenarioDeSesion.SucursalId)} AND id <> {Gu(o.CompraConPp)} ORDER BY id LIMIT 1");
        var otroProducto = await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(concepto_id) FROM com_compra_linea WHERE id = {Gu(o.LineaSurP2)}");
        var y = Nuevo();
        await e.EjecutarAsync(
            "INSERT INTO com_producto_proveedor (id, empresa_id, proveedor_id, concepto_id, creado_en) "
            + $"VALUES ({Gu(y)}, {Gu(EscenarioDeSesion.EmpresaId)}, {Gu(o.C.Proveedor)}, {Gu(otroProducto)}, UTC_TIMESTAMP(3))");
        await CargarAsync(e, Cambiar(norte, "com_compra_linea", filas => Con(filas, "id", o.LineaConPp).Single()["compra_id"] = otraCompra), Norte);
        await CargarAsync(e, Cambiar(sur, "com_compra_linea", filas => Con(filas, "id", o.LineaSurP1).Single()["concepto_id"] = otroProducto), Sur);
        Assert.Equal(2, await e.ContarAsync("com_compra_linea", $"id IN ({Gu(o.LineaConPp)}, {Gu(o.LineaSurP1)}) AND producto_proveedor_id IS NULL"));
        await e.EjecutarAsync($"UPDATE com_compra_linea SET producto_proveedor_id = NULL WHERE id = {Gu(o.LineaSurP2)}; DELETE FROM com_producto_proveedor WHERE id = {Gu(y)}");

        await CargarAsync(e, norte, Norte);
        await CargarAsync(e, sur, Sur);
        Assert.Equal(1, await e.ContarAsync("com_compra_linea", $"id = {Gu(o.LineaConPp)} AND producto_proveedor_id = {Gu(o.Pp1)}"));
        Assert.Equal(1, await e.ContarAsync("com_compra_linea", $"id = {Gu(o.LineaSurP1)} AND producto_proveedor_id = {Gu(o.Pp1)}"));
        Assert.Equal(1, await e.ContarAsync("com_compra_linea", $"id = {Gu(o.LineaSurP2)} AND producto_proveedor_id IS NULL"));

        // Lo demás quedó igual a la sucursal (salvo PP2 y la línea que lo citaba).
        var ahora = await FotoAsync(e);
        foreach (var tabla in Tablas.Except(["com_producto_proveedor", "com_compra_linea"]))
        {
            Assert.True(foto[tabla].SequenceEqual(ahora[tabla]), tabla);
        }

        Assert.Equal(foto["com_compra_linea"].Count, ahora["com_compra_linea"].Count);
    }

    [Fact(Timeout = 400_000)]
    public async Task BR_CORE_001_otra_sucursal_otra_empresa_sin_padre_id_ajeno_o_folio_del_proveedor_repetido_se_rechazan_completos()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var norte = await ExportarAsync(e, EscenarioDeSesion.SucursalId);
        await VaciarAsync(e);
        var antes = await FotoAsync(e);

        async Task RechazaAsync(IEnumerable<BloqueDeLineaBase> carga, ContextoDeCarga contexto, string motivo)
        {
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => CargarAsync(e, carga, contexto));
            Assert.StartsWith("com.linea_base.rechazada", error.Message, StringComparison.Ordinal);
            Assert.Contains(motivo, error.Message, StringComparison.Ordinal);
            Iguales(antes, await FotoAsync(e));
        }

        BloqueDeLineaBase De(string tabla) => norte.First(b => TablaDe(b) == tabla);

        // Mutación 3: el bloque es de la primera y lo sube la segunda; una sola fila de otra sucursal; un producto por proveedor de otra empresa.
        await RechazaAsync(norte, Sur, "otra empresa o sucursal");
        await RechazaAsync(norte, Norte with { EmpresaId = EscenarioDeSesion.OtraEmpresaId }, "otra empresa o sucursal");
        var mezclada = Editar(De("com_compra"), f => f[^1]!["sucursal_id"] = EscenarioDeSesion.OtraSucursalId.ToString());
        await RechazaAsync([De("com_producto_proveedor"), De("com_requisicion"), De("com_cotizacion_proveedor"), mezclada], Norte, "otra empresa o sucursal");
        await RechazaAsync([Editar(De("com_producto_proveedor"), f => f[0]!["empresa_id"] = EscenarioDeSesion.OtraEmpresaId.ToString())], Norte, "otra empresa o sucursal");

        // Sin su padre: las líneas antes que su compra.
        await RechazaAsync([De("com_producto_proveedor"), De("com_compra_linea")], Norte, "no se ha cargado");

        // Ya cargado todo, en el central el identificador de una compra es de la primera: la segunda no lo toma.
        await CargarAsync(e, norte, Norte);
        antes = await FotoAsync(e);
        var ajena = Editar(De("com_compra"), f =>
        {
            foreach (var fila in f)
            {
                fila!["sucursal_id"] = EscenarioDeSesion.OtraSucursalId.ToString();
            }
        });
        await RechazaAsync([ajena], Sur, "un identificador ya es de otra");

        // D3: la factura F-6621 con otro identificador desde la segunda sucursal: el folio vigente es de la empresa.
        var repetida = Editar(De("com_documento_proveedor"), f =>
        {
            foreach (var fila in f)
            {
                fila!["id"] = Nuevo();
                fila["sucursal_id"] = EscenarioDeSesion.OtraSucursalId.ToString();
            }
        });
        await RechazaAsync([repetida], Sur, "rompe una llave");

        var desconocida = await Assert.ThrowsAsync<InvalidOperationException>(() => CargarAsync(e, [De("com_compra") with { Contenido = De("com_compra").Contenido.Replace("\"com_compra\"", "\"com_otra\"", StringComparison.Ordinal) }], Norte));
        Assert.Equal("com.linea_base.formato_no_soportado", desconocida.Message);
    }

    private static async Task<SobreDeEvento> CompraRegistradaAsync(EscenarioDeSesion e, string compra)
    {
        await using var conexion = new MySqlConnection(e.Cadena + ";GuidFormat=Binary16");
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(
            "SELECT id, tipo, version_tipo, empresa_id, sucursal_id, secuencia, ocurrio_en, CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = 'com.compra.registrada' "
            + $"AND JSON_UNQUOTE(JSON_EXTRACT(CAST(cuerpo AS CHAR), '$.compraId')) = '{compra}'",
            conexion).ExecuteReaderAsync();
        Assert.True(await lector.ReadAsync());
        return new SobreDeEvento(
            lector.GetGuid(0), lector.GetString(1), lector.GetInt32(2), Guid.Empty, lector.GetGuid(3), lector.GetGuid(4), null, null, Guid.NewGuid(), 1, lector.GetInt64(5),
            new DateTimeOffset(DateTime.SpecifyKind(lector.GetDateTime(6), DateTimeKind.Utc)), lector.GetString(7));
    }

    private static async Task<ResultadoDeAplicacion> AplicarAsync(EscenarioDeSesion e, SobreDeEvento sobre)
    {
        ResultadoDeAplicacion? resultado = null;
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                resultado = await s.GetServices<IAplicadorDeEvento>().Single(a => a.Tipos.Contains(sobre.Tipo)).AplicarAsync(sobre, ct);
                return resultado.Tipo == TipoDeAplicacion.Aplicado ? Resultado.Correcto() : Resultado.Fallo(new ErrorRegla("prueba.no_aplicado", "No aplicado"));
            },
            CancellationToken.None));
        return resultado!;
    }

    private static SobreDeEvento ConPp(SobreDeEvento sobre, Action<JsonNode> cambio)
    {
        var cuerpo = JsonNode.Parse(sobre.Datos)!;
        cambio(cuerpo["filas"]!["com_producto_proveedor"]![0]!);
        return sobre with { Datos = cuerpo.ToJsonString() };
    }

    [Fact(Timeout = 400_000)]
    public async Task SYN_002_8_3_el_producto_proveedor_posterior_al_enlace_viaja_en_las_filas_de_la_compra_que_lo_cita()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var sobre = await CompraRegistradaAsync(e, o.CompraConPp);
        var pp = JsonNode.Parse(sobre.Datos)!["filas"]!["com_producto_proveedor"]!.AsArray();
        Assert.Equal(o.Pp1, (string)Assert.Single(pp)!["id"]!);
        Assert.Null(pp[0]!["sucursal_id"]);
        await VaciarAsync(e);

        // Uno de otra empresa con ese identificador: no se toca y la compra no se escribe.
        var ajeno = ConPp(sobre, f => f["id"] = Nuevo());
        var idAjeno = (string)JsonNode.Parse(ajeno.Datos)!["filas"]!["com_producto_proveedor"]![0]!["id"]!;
        await e.EjecutarAsync(
            "INSERT INTO com_producto_proveedor (id, empresa_id, proveedor_id, concepto_id, creado_en) "
            + $"VALUES ({Gu(idAjeno)}, {Gu(EscenarioDeSesion.OtraEmpresaId)}, {Gu(o.C.Proveedor)}, {Gu(o.C.Producto)}, UTC_TIMESTAMP(3))");
        Assert.Equal(TipoDeAplicacion.OtraEmpresa, (await AplicarAsync(e, ajeno)).Tipo);
        Assert.Equal(0, await e.ContarAsync("com_compra"));
        await e.EjecutarAsync("DELETE FROM com_producto_proveedor");

        // Llega con la compra: se inserta y la línea lo cita.
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, sobre)).Tipo);
        Assert.Equal(1, await e.ContarAsync("com_producto_proveedor", $"id = {Gu(o.Pp1)} AND codigo_proveedor = 'PP-6621'"));
        Assert.Equal(1, await e.ContarAsync("com_compra_linea", $"id = {Gu(o.LineaConPp)} AND producto_proveedor_id = {Gu(o.Pp1)}"));

        // Cambiado después (otra versión): se reescribe; una foto vieja no lo regresa.
        var cambiado = ConPp(sobre, f =>
        {
            f["codigo_proveedor"] = "PP-6621B";
            f["version"] = 2;
        });
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, cambiado)).Tipo);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, sobre)).Tipo);
        Assert.Equal(1, await e.ContarAsync("com_producto_proveedor", $"id = {Gu(o.Pp1)} AND codigo_proveedor = 'PP-6621B' AND version = 2"));
    }
}
