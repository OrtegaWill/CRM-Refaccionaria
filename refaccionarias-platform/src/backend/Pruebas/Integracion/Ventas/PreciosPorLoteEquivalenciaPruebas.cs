using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-384 (P-12b, C2): el cálculo de precios no cambia al pedir copia y mínimo en lote. Una lista única, el descuento mayor sin sumar (BR-VEN-004), el margen mínimo propio y el de la
/// categoría (FR-CAT-011) y el redondeo a centavos, con literales propios (L4). Pasa igual antes y después del contrato en lote. Datos ficticios.
/// </summary>
public sealed class PreciosPorLoteEquivalenciaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 240_000)]
    public async Task BR_VEN_004_el_calculo_con_lista_unica_descuento_mayor_minimos_y_redondeo_es_el_mismo()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var categoria = await e.PublicarAsync("/api/v1/cat/categorias", t.Admin, new { clave = "LOTE", nombre = "Categoría ficticia de lote" });
        Assert.True(categoria.Estado == HttpStatusCode.Created, categoria.Texto);
        var k = categoria.Propiedad("id")!;

        // Con impuesto incluido y costo 61.2345, el margen del precio base es 38.77 %.
        var propio = await e.ProductoAsync(t, "LOT-1", 116m, existencia: 5m, costo: 61.2345m);
        var porCategoria = await e.ProductoAsync(t, "LOT-2", 232m, existencia: 5m, costo: 150m, categoriaId: k);
        var sinMinimo = await e.ProductoAsync(t, "LOT-3", 58m, existencia: 5m, costo: 20m);
        var redondeo = await e.ProductoAsync(t, "LOT-4", 33.33m, existencia: 5m, costo: 10m);
        foreach (var margen in new object[] { new { conceptoId = propio, porcentaje = 47.31m }, new { categoriaId = k, porcentaje = 47.31m } })
        {
            var r = await e.ReemplazarAsync("/api/v1/cat/margenes-minimos", t.Admin, margen);
            Assert.True(r.Estado is HttpStatusCode.Created or HttpStatusCode.OK, r.Texto);
        }

        var cliente = await e.ClienteAsync(t, "Cliente Ficticio de Lote", new { descuentoPorcentaje = 5m, version = 0 });
        var vendedor = await e.UsuarioConLimitesAsync("vendedor", [.. EscenarioVentas.PermisosDeVender], new Dictionary<string, decimal> { ["ven.descuento.manual"] = 0m });
        LineaDePrueba[] lineas =
        [
            new(propio, 1m, DescuentoManual: 10m), new(porCategoria, 1m), new(sinMinimo, 2m), new(redondeo, 3m), new(propio, 1m),
        ];

        var r1 = await e.CalcularAsync(vendedor, lineas, cliente);

        Assert.True(r1.Estado == HttpStatusCode.OK, r1.Texto);
        var calculadas = r1.Cuerpo.GetProperty("lineas");
        // Mayor de 10 % manual y 5 % del cliente, sin sumarlos: 116 - 10 % = 104.40; el resto con 5 %; 99.99 - 5 % = 94.9905 en la línea (el redondeo es del total).
        Assert.Equal([104.40m, 220.40m, 110.20m, 94.9905m, 110.20m], [.. calculadas.EnumerateArray().Select(l => l.GetProperty("importe").GetDecimal())]);
        Assert.Equal(640.19m, r1.Cuerpo.GetProperty("totales").GetProperty("total").GetDecimal());
        var acciones = calculadas.EnumerateArray().Select(l => l.GetProperty("requiereAutorizacion").EnumerateArray().Select(x => x.GetProperty("accion").GetString()).Where(a => a == "ven.margen.autorizar").Count()).ToArray();
        Assert.Equal([1, 1, 0, 0, 1], acciones);
    }
}
