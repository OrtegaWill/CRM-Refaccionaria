using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Reportes.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-056 parte 3, SPEC-REP-001 §2.5, §2.6 (I12, I13) y §6.1 puntos 3 y «Precisiones al construir». Los importes esperados están escritos a mano en <see cref="ConjuntoDeMargenes"/>.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class ReportesDeMargenesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static decimal D(JsonElement e, string p) => e.GetProperty(p).GetDecimal();

    private static JsonElement Fila(RespuestaHttp r, string clave, string valor) =>
        r.Cuerpo.GetProperty("datos").EnumerateArray().Single(f => f.GetProperty(clave).ValueKind == JsonValueKind.String && f.GetProperty(clave).GetString() == valor);

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_3_margenes_por_producto_marca_y_categoria_con_costo_de_la_salida_y_las_igualdades_I12_e_I13()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;

        var r = await c.ConsultarAsync("margenes", c.Margen, "&tamano=200");
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var datos = r.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        Assert.Equal(4, datos.Count);
        var pa = datos.Single(f => f.GetProperty("producto").GetString()!.EndsWith("M-PA", StringComparison.Ordinal));
        Assert.Equal((200.00m, 82.47m, 117.53m, 58.77m, 0m), (D(pa, "ventaSinImpuesto"), D(pa, "costo"), D(pa, "margen"), D(pa, "margenPorcentaje"), D(pa, "ventaSinCosto")));
        Assert.Equal(2m, D(pa, "cantidadNeta"));
        var pb = datos.Single(f => f.GetProperty("producto").GetString()!.EndsWith("M-PB", StringComparison.Ordinal));
        // 100 - 50 devuelta que no reingresa + 50 de la venta propia = 100.00; costo 25.00 (la pieza que no reingresa conserva su costo) + 12.50 = 37.50.
        Assert.Equal((100.00m, 37.50m, 62.50m, 62.50m), (D(pb, "ventaSinImpuesto"), D(pb, "costo"), D(pb, "margen"), D(pb, "margenPorcentaje")));
        var servicio = datos.Single(f => D(f, "ventaSinCosto") == 50.00m && D(f, "ventaSinImpuesto") == 50.00m && D(f, "costo") == 0m);   // la venta sin costo va aparte y no entra al margen
        Assert.Equal(0m, D(servicio, "margen"));
        var t = r.Cuerpo.GetProperty("totales");
        Assert.Equal((550.00m, 50.00m, 210.47m, 289.53m, 57.91m), (D(t, "ventaSinImpuesto"), D(t, "ventaSinCosto"), D(t, "costo"), D(t, "margen"), D(t, "margenPorcentaje")));

        // I12: venta sin impuesto + redondeo = la de ventas, en las tres agrupaciones. La venta F del vendedor propio (PB, 50.00 sin impuesto) entra en el periodo.
        var ventas = await c.ConsultarAsync("ventas", c.SinMargen);
        var netaSinImpuesto = D(ventas.Cuerpo.GetProperty("totales"), "ventaNetaSinImpuesto");
        foreach (var agrupar in new[] { "producto", "marca", "categoria" })
        {
            var g = await c.ConsultarAsync("margenes", c.Margen, "&agrupar=" + agrupar);
            var tg = g.Cuerpo.GetProperty("totales");
            Assert.Equal(netaSinImpuesto, D(tg, "ventaSinImpuesto") + (tg.TryGetProperty("redondeo", out var red) ? red.GetDecimal() : 0m));
        }

        // I13: el costo es Σ cantidad x costo de salida_venta - el de entrada_devolucion_cliente en INV. La pieza que no reingresa no tiene entrada: su costo se queda en el margen.
        var inv = await c.E.ConsultarEscalarAsync<decimal>(
            "SELECT COALESCE(SUM(CASE tipo WHEN 'salida_venta' THEN cantidad * costo_unitario WHEN 'entrada_devolucion_cliente' THEN -cantidad * costo_unitario ELSE 0 END), 0) FROM inv_movimiento WHERE tipo IN ('salida_venta', 'entrada_devolucion_cliente')");
        Assert.Equal(Math.Round(inv, 2), D(t, "costo"));

        // La compra posterior a 80.00 no revalúa: el margen de PA sigue con el costo de la salida (41.2345), no con el promedio de hoy.
        Assert.NotEqual(0m, await c.E.ConsultarEscalarAsync<decimal>("SELECT COUNT(*) FROM inv_movimiento WHERE costo_unitario = 80"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_4_sin_costo_o_sin_margen_no_hay_costo_ni_margen_en_ningun_lado()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;

        // Sin cat.costo.consultar: solo las columnas de venta, en filas, columnas y totales.
        foreach (var reporte in new[] { "margenes", "ventas-bajo-margen" })
        {
            var r = await c.ConsultarAsync(reporte, c.SinCosto);
            Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
            foreach (var clave in new[] { "costo", "margen", "margenPorcentaje", "ventaSinCosto", "costoUnitario" })
            {
                Assert.DoesNotContain($"\"clave\":\"{clave}\"", r.Texto, StringComparison.Ordinal);   // columnas
                Assert.DoesNotContain($"\"{clave}\":", r.Texto, StringComparison.Ordinal);               // filas y totales
            }

            Assert.DoesNotContain("210.47", r.Texto, StringComparison.Ordinal);
            Assert.DoesNotContain("289.53", r.Texto, StringComparison.Ordinal);
            // Ni siquiera por el orden: pedir ordenar por una columna de costo o de margen no se acepta.
            foreach (var orden in new[] { "costo", "-margen", "margenPorcentaje", "ventaSinCosto", "costoUnitario" })
            {
                var o = await c.ConsultarAsync(reporte, c.SinCosto, "&orden=" + orden);
                Assert.Equal(HttpStatusCode.UnprocessableEntity, o.Estado);
                Assert.Equal("core.datos_invalidos", o.Codigo);
            }
        }

        var venta = await c.ConsultarAsync("margenes", c.SinCosto);
        Assert.Equal(550.00m, D(venta.Cuerpo.GetProperty("totales"), "ventaSinImpuesto"));
        var lista = await c.E.ObtenerAsync("/api/v1/rep", c.SinCosto);
        var margenes = lista.Cuerpo.GetProperty("datos").EnumerateArray().Single(x => x.GetProperty("reporte").GetString() == "margenes");
        Assert.DoesNotContain("costo", margenes.GetProperty("totales").GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("margen\"", margenes.GetProperty("totales").GetRawText(), StringComparison.Ordinal);

        // Sin rep.margen.consultar no se abren, aunque se tenga el permiso de costo, y no aparecen en la lista.
        foreach (var reporte in new[] { "margenes", "ventas-bajo-margen" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await c.ConsultarAsync(reporte, c.SinMargen)).Estado);
        }

        var listaSinMargen = await c.E.ObtenerAsync("/api/v1/rep", c.SinMargen);
        Assert.DoesNotContain("margenes", listaSinMargen.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("ventas-bajo-margen", listaSinMargen.Texto, StringComparison.Ordinal);

        // Con costo: la venta bajo margen trae costo, margen y quién autorizó. PM: base 200.00, costo 90.50, margen 109.50 (54.75 %).
        var bajo = await c.ConsultarAsync("ventas-bajo-margen", c.Margen);
        var fila = bajo.Cuerpo.GetProperty("datos").EnumerateArray().Single();
        Assert.Equal((200.00m, 90.50m, 90.50m, 109.50m, 54.75m), (D(fila, "ventaSinImpuesto"), D(fila, "costoUnitario"), D(fila, "costo"), D(fila, "margen"), D(fila, "margenPorcentaje")));
        Assert.Equal("M-PM", fila.GetProperty("codigo").GetString());
        Assert.False(fila.GetProperty("cancelada").GetBoolean());
        Assert.Equal(1, bajo.Cuerpo.GetProperty("totales").GetProperty("lineas").GetInt32());
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_5_las_opciones_de_filtro_traen_quien_aparece_y_cada_total_esta_declarado()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;

        // Vendedores del periodo: la caja y el vendedor propio (con búsqueda y paginación); con alcance propio, solo él.
        var todos = await c.E.ObtenerAsync("/api/v1/rep/ventas/opciones/vendedorId?desde=2026-11-29&hasta=2026-12-01", c.Margen);
        Assert.True(todos.Estado == HttpStatusCode.OK, todos.Texto);
        Assert.Equal(2, todos.Cuerpo.GetProperty("total").GetInt32());
        var uno = await c.E.ObtenerAsync("/api/v1/rep/ventas/opciones/vendedorId?desde=2026-11-29&hasta=2026-12-01&tamano=1&pagina=2", c.Margen);
        Assert.Equal((1, 2), (uno.Cuerpo.GetProperty("datos").GetArrayLength(), uno.Cuerpo.GetProperty("total").GetInt32()));
        var nombre = todos.Cuerpo.GetProperty("datos")[0].GetProperty("nombre").GetString()!;
        var buscada = await c.E.ObtenerAsync($"/api/v1/rep/ventas/opciones/vendedorId?desde=2026-11-29&hasta=2026-12-01&q={Uri.EscapeDataString(nombre)}", c.Margen);
        Assert.Equal(1, buscada.Cuerpo.GetProperty("total").GetInt32());
        var propio = await c.E.ObtenerAsync("/api/v1/rep/ventas/opciones/vendedorId?desde=2026-11-29&hasta=2026-12-01", c.Vendedor);
        Assert.Equal(1, propio.Cuerpo.GetProperty("total").GetInt32());

        // Autorizador de las ventas bajo margen, marca y categoría (las líneas no tienen marca: «Sin marca»); un filtro que el reporte no declara no existe.
        var autorizadores = await c.E.ObtenerAsync("/api/v1/rep/ventas-bajo-margen/opciones/autorizadorId?desde=2026-11-29&hasta=2026-12-01", c.Margen);
        Assert.Equal(1, autorizadores.Cuerpo.GetProperty("total").GetInt32());
        var marcas = await c.E.ObtenerAsync("/api/v1/rep/margenes/opciones/marca?desde=2026-11-29&hasta=2026-12-01", c.Margen);
        Assert.Equal("Sin marca", marcas.Cuerpo.GetProperty("datos")[0].GetProperty("id").GetString());
        Assert.Equal(0, (await c.E.ObtenerAsync("/api/v1/rep/margenes/opciones/marca?desde=2026-11-29&hasta=2026-12-01&q=zzz", c.Margen)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await c.E.ObtenerAsync("/api/v1/rep/ventas/opciones/autorizadorId?desde=2026-11-29&hasta=2026-12-01", c.Margen)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await c.E.ObtenerAsync("/api/v1/rep/ventas/opciones/motivoId?desde=2026-11-29&hasta=2026-12-01", c.Margen)).Estado);
        var clientes = await c.E.ObtenerAsync("/api/v1/rep/ventas/opciones/clienteId?desde=2026-11-29&hasta=2026-12-01", c.Margen);   // IT-081: ventas ya declara el filtro de cliente
        Assert.True(clientes.Estado == HttpStatusCode.OK, clientes.Texto);
        Assert.Equal(1, clientes.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, (await c.E.ObtenerAsync("/api/v1/rep/margenes/opciones/marca?desde=2026-11-29&hasta=2026-12-01", c.SinMargen)).Estado);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await c.E.ObtenerAsync("/api/v1/rep/margenes/opciones/marca", c.Margen)).Estado);

        // Cada reporte de la lista, con cada agrupación: ningún total sin declarar (ni de una columna ni en «totales» de la definición).
        var lista = await c.E.ObtenerAsync("/api/v1/rep", c.Margen);
        foreach (var d in lista.Cuerpo.GetProperty("datos").EnumerateArray())
        {
            var reporte = d.GetProperty("reporte").GetString()!;
            var declarados = d.GetProperty("totales").EnumerateArray().Select(t => t.GetProperty("clave").GetString()!).ToHashSet();
            var agrupaciones = d.TryGetProperty("agrupaciones", out var a) && a.ValueKind == JsonValueKind.Array ? a.EnumerateArray().Select(x => x.GetString()!).ToList() : [string.Empty];
            foreach (var agrupar in agrupaciones.Where(a => a != "formaPago"))   // «formaPago» exige además rep.caja.consultar (parte 2), que este usuario no tiene
            {
                var r = d.GetProperty("tiempo").GetString() == "periodo"
                    ? await c.ConsultarAsync(reporte, c.Margen, agrupar.Length == 0 ? string.Empty : "&agrupar=" + agrupar)
                    : await c.E.ObtenerAsync($"/api/v1/rep/{reporte}", c.Margen);
                Assert.True(r.Estado == HttpStatusCode.OK, $"{reporte}: {r.Texto}");
                var columnas = r.Cuerpo.GetProperty("columnas").EnumerateArray().Select(x => x.GetProperty("clave").GetString()!).ToHashSet();
                foreach (var total in r.Cuerpo.GetProperty("totales").EnumerateObject())
                {
                    Assert.True(columnas.Contains(total.Name) || declarados.Contains(total.Name), $"{reporte}/{agrupar}: el total «{total.Name}» no está declarado");
                }
            }
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_089_excepciones_en_segundo_plano_no_muestra_la_reservada_de_un_permiso_perdido_entre_pedir_y_generar()
    {
        const string Variable = "Reportes__Exportacion__SegundosEntreRevisiones";
        const string Reservada = "Hay una diferencia que otra persona debe autorizar";
        var anterior = Environment.GetEnvironmentVariable(Variable);
        Environment.SetEnvironmentVariable(Variable, "3600");   // el servicio de fondo no interfiere: se procesa a mano
        try
        {
            var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
            using var _ = c.E;
            await c.E.EjecutarAsync("UPDATE core_autorizacion SET reservada = 1 WHERE accion = 'ven.margen.autorizar'");
            await c.E.EjecutarAsync("UPDATE core_parametro_definicion SET minimo = 0 WHERE codigo = 'rep.filas_en_linea'");
            await c.E.ParametroAsync(c.M.T.Admin, "rep.filas_en_linea", "empresa", 0);
            var pedida = await c.ConsultarAsync("excepciones", c.Margen, "&formato=xlsx");
            Assert.True(pedida.Estado == HttpStatusCode.Accepted, pedida.Texto);
            var id = pedida.Cuerpo.GetProperty("exportacionId").GetString();

            await c.E.EjecutarAsync(
                "DELETE FROM core_rol_permiso WHERE rol_id IN (SELECT a.rol_id FROM core_asignacion_rol a JOIN core_usuario u ON u.id = a.usuario_id WHERE u.nombre_acceso = 'con-margen') "
                + "AND permiso_id = (SELECT id FROM core_permiso WHERE codigo = 'ven.margen.autorizar')");
            Assert.True(await c.E.EnOperacionAsync(s => s.GetRequiredService<ProcesarExportaciones>().ProcesarSiguienteAsync(CancellationToken.None)));

            var archivo = await c.E.ObtenerAsync($"/api/v1/rep/exportaciones/{id}/archivo", c.Margen);
            Assert.True(archivo.Estado == HttpStatusCode.OK, archivo.Texto);
            Assert.Contains(Reservada, ArchivosDeReporte.TodoElTexto(await archivo.Original.Content.ReadAsByteArrayAsync()), StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable(Variable, anterior);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_6_excepciones_por_estado_solicitante_y_autorizador_y_la_reservada_no_revela_su_valor()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;
        var total = (int)await c.E.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM core_autorizacion");
        Assert.True(total >= 3, "el conjunto debe dejar autorizaciones de margen, cancelación y devolución");

        // Una solicitud nueva queda pendiente; otra, pendiente y vencida; la de margen se vuelve reservada (como las de un corte a ciegas).
        var pendiente = await c.E.VenderAsync(c.M.Cajero, EscenarioVentas.NuevoId(), [new(c.Pm, 1)], 232m);
        Assert.Equal(HttpStatusCode.PreconditionRequired, pendiente.Estado);
        await c.E.EjecutarAsync("UPDATE core_autorizacion SET reservada = 1 WHERE accion = 'ven.margen.autorizar' AND estado = 'usada'");
        var r = await c.ConsultarAsync("excepciones", c.Margen, "&tamano=200");
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var t = r.Cuerpo.GetProperty("totales");
        Assert.Equal(1, t.GetProperty("pendientes").GetInt32());
        Assert.Equal(total, t.GetProperty("usadas").GetInt32() + t.GetProperty("aprobadas").GetInt32() + t.GetProperty("rechazadas").GetInt32());
        Assert.Equal(0, t.GetProperty("autoautorizadas").GetInt32());
        Assert.Equal(total + 1, r.Cuerpo.GetProperty("total").GetInt32());

        var margen = r.Cuerpo.GetProperty("datos").EnumerateArray().Single(f => f.GetProperty("accion").GetString() == "ven.margen.autorizar" && f.GetProperty("estado").GetString() == "usada");
        // Quien puede autorizar esa acción ve el valor; quien solo consulta la bitácora, no (ni la descripción).
        Assert.NotEqual(JsonValueKind.Null, margen.GetProperty("valorSolicitado").ValueKind);
        var ciega = await c.ConsultarAsync("excepciones", c.SinCosto, "&tamano=200");
        var oculta = ciega.Cuerpo.GetProperty("datos").EnumerateArray().Single(f => f.GetProperty("accion").GetString() == "ven.margen.autorizar" && f.GetProperty("estado").GetString() == "usada");
        Assert.Equal((JsonValueKind.Null, JsonValueKind.Null), (oculta.GetProperty("valorSolicitado").ValueKind, oculta.GetProperty("unidad").ValueKind));
        Assert.Equal("Hay una diferencia que otra persona debe autorizar", oculta.GetProperty("descripcion").GetString());
        // Ni por el orden.
        foreach (var orden in new[] { "valorSolicitado", "-unidad", "descripcion" })
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await c.ConsultarAsync("excepciones", c.SinCosto, "&orden=" + orden)).Estado);
        }

        // Vencida: una pendiente cuyo plazo pasó se muestra vencida.
        await c.E.EjecutarAsync("UPDATE core_autorizacion SET vence_en = '2020-01-01 00:00:00.000' WHERE estado = 'pendiente'");
        var vencidas = await c.ConsultarAsync("excepciones", c.Margen, "&estado=vencida");
        Assert.Equal(1, vencidas.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, D(vencidas.Cuerpo.GetProperty("totales"), "vencidas"));

        // Filtros por acción, solicitante y autorizador (con sus opciones).
        var porAccion = await c.ConsultarAsync("excepciones", c.Margen, "&accion=ven.margen.autorizar&estado=usada");
        Assert.Equal(1, porAccion.Cuerpo.GetProperty("total").GetInt32());
        var solicitantes = await c.E.ObtenerAsync("/api/v1/rep/excepciones/opciones/solicitanteId?desde=2026-11-29&hasta=2026-12-01", c.Margen);
        Assert.Equal(1, solicitantes.Cuerpo.GetProperty("total").GetInt32());
        var solicitante = solicitantes.Cuerpo.GetProperty("datos")[0].GetProperty("id").GetString();
        Assert.Equal(total + 1, (await c.ConsultarAsync("excepciones", c.Margen, "&solicitanteId=" + solicitante)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, (await c.ConsultarAsync("excepciones", c.Margen, "&soloAutoautorizadas=true")).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, (await c.ConsultarAsync("excepciones", c.SinMargen)).Estado);
    }
}
