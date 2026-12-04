using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>CP-CAT-01 / AC-CAT-01 (BR-CAT-002), el escenario completo en un solo caso: cotización vigente, venta de ayer, cambio de lista y venta nueva. Literales propios (L4). Datos ficticios.</summary>
public sealed class CambioDePrecioSobreLoEmitidoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 300_000)]
    public async Task CP_CAT_01_AC_CAT_01_el_cambio_de_precio_no_altera_la_cotizacion_vigente_ni_la_venta_de_ayer_y_la_venta_nueva_toma_120()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var serie = await e.PublicarAsync("/api/v1/core/series", t.Admin, new { tipoDocumento = "ven.cotizacion", prefijo = "CP1-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        await e.ParametroAsync(t.Admin, "ven.cotizacion_vigencia_dias", "sucursal", "30");
        var vendedor = await e.UsuarioConLimitesAsync("emisor", [.. EscenarioVentas.PermisosDeVender, "ven.cotizacion.crear"]);
        var cliente = await e.ClienteAsync(t, "Cliente de precio emitido");
        var producto = await e.ProductoAsync(t, "CP1-A", 100.00m, existencia: 10m);

        var cotizacion = EscenarioVentas.NuevoId();
        var cotizada = await e.ConClaveAsync(
            HttpMethod.Post, "/api/v1/ven/cotizaciones", vendedor,
            new { cotizacionId = cotizacion, clienteId = cliente, lineas = new[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = producto, cantidad = 1m } }, totalEsperado = 100.00m },
            null);
        Assert.True(cotizada.Estado == HttpStatusCode.Created, cotizada.Texto);
        var deAyer = EscenarioVentas.NuevoId();
        var vendida = await e.VenderAsync(vendedor, deAyer, [new(producto, 1m)], 100.00m, cliente);
        Assert.True(vendida.Estado == HttpStatusCode.Created, vendida.Texto);

        e.Reloj.Avanzar(TimeSpan.FromDays(1));
        var admin = await e.TokenDeAsync("admin");
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(admin, producto, t.Lista, 120.00m)).Estado);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        vendedor = await e.TokenDeAsync("emisor");

        // La venta de ayer muestra 100.00.
        var ayer = await e.ObtenerAsync($"/api/v1/ven/documentos/{deAyer}", vendedor);
        Assert.Equal((100.00m, 100.00m), (ayer.Importe("total"), ayer.Cuerpo.GetProperty("lineas")[0].GetProperty("precioAplicado").GetDecimal()));

        // Una venta nueva toma 120.00.
        var nueva = await e.CalcularYVenderAsync(vendedor, EscenarioVentas.NuevoId(), [new(producto, 1m)], cliente);
        Assert.True(nueva.Estado == HttpStatusCode.Created, nueva.Texto);
        Assert.Equal(120.00m, nueva.Importe("total"));

        // La cotización sigue en 100.00 hasta vencer: se comprueba el día 29 de 30, también al prepararla para venta.
        e.Reloj.Avanzar(TimeSpan.FromDays(27));
        vendedor = await e.TokenDeAsync("emisor");
        var vigente = await e.ObtenerAsync($"/api/v1/ven/cotizaciones/{cotizacion}", vendedor);
        Assert.Equal(("abierta", 100.00m, 100.00m), (vigente.Propiedad("estado"), vigente.Importe("total"), vigente.Cuerpo.GetProperty("lineas")[0].GetProperty("precioAplicado").GetDecimal()));
        var preparada = await e.PublicarAsync($"/api/v1/ven/cotizaciones/{cotizacion}/convertir", vendedor, new { });
        Assert.True(preparada.Estado == HttpStatusCode.OK, preparada.Texto);
        Assert.Equal(100.00m, preparada.Cuerpo.GetProperty("calculo").GetProperty("totales").GetProperty("total").GetDecimal());
    }
}
