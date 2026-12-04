using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>CP-VEN-06 / AC-VEN-06 (BR-VEN-002): cotización vigente de 4 líneas con descuentos, convertida sin recaptura. Literales propios (L4). Datos ficticios.</summary>
public sealed class CotizacionDeCuatroLineasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 300_000)]
    public async Task CP_VEN_06_AC_VEN_06_la_venta_tiene_las_4_lineas_con_sus_precios_y_descuentos_y_la_cotizacion_queda_convertida_con_referencia()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var serie = await e.PublicarAsync("/api/v1/core/series", t.Admin, new { tipoDocumento = "ven.cotizacion", prefijo = "CV6-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        await e.ParametroAsync(t.Admin, "ven.cotizacion_vigencia_dias", "sucursal", "30");
        var vendedor = await e.UsuarioConLimitesAsync("cotizante", [.. EscenarioVentas.PermisosDeVender, "ven.cotizacion.crear"], new Dictionary<string, decimal> { ["ven.descuento.manual"] = 50m });
        var cliente = await e.ClienteAsync(t, "Cliente de cuatro líneas");
        var productos = new List<string>();
        foreach (var (codigo, precio) in new[] { ("CV6-A", 100m), ("CV6-B", 250m), ("CV6-C", 80m), ("CV6-D", 40m) })
        {
            productos.Add(await e.ProductoAsync(t, codigo, precio, existencia: 20m));
        }

        var cantidades = new[] { 1m, 2m, 3m, 4m };
        var descuentos = new decimal?[] { 10m, 5m, null, 20m };
        var cotizacion = EscenarioVentas.NuevoId();
        // 100 al 90 %, 500 al 95 %, 240 sin descuento y 160 al 80 %: 90 + 475 + 240 + 128 = 933.
        var cotizada = await e.ConClaveAsync(
            HttpMethod.Post, "/api/v1/ven/cotizaciones", vendedor,
            new
            {
                cotizacionId = cotizacion,
                clienteId = cliente,
                lineas = productos.Select((p, i) => new { lineaId = EscenarioVentas.NuevoId(), conceptoId = p, cantidad = cantidades[i], descuentoManual = descuentos[i] }).ToList(),
                totalEsperado = 933m,
            },
            null);
        Assert.True(cotizada.Estado == HttpStatusCode.Created, cotizada.Texto);
        var cotizadas = cotizada.Cuerpo.GetProperty("lineas").EnumerateArray().ToList();
        Assert.Equal(4, cotizadas.Count);

        // La lista sube después: lo convertido no puede salir del precio de hoy.
        e.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        foreach (var p in productos)
        {
            Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(t.Admin, p, t.Lista, 999m)).Estado);
        }

        var preparada = await e.PublicarAsync($"/api/v1/ven/cotizaciones/{cotizacion}/convertir", vendedor, new { });
        Assert.True(preparada.Estado == HttpStatusCode.OK, preparada.Texto);
        var venta = preparada.Cuerpo.GetProperty("venta");
        var propuestas = venta.GetProperty("lineas").EnumerateArray().ToList();
        Assert.Equal(4, propuestas.Count);

        // Sin recaptura: de lo preparado solo se toman la referencia a la línea cotizada, el concepto y la cantidad; ni precio ni descuento viajan.
        var documento = EscenarioVentas.NuevoId();
        var confirmada = await e.ConClaveAsync(
            HttpMethod.Post, "/api/v1/ven/documentos", vendedor,
            new
            {
                documentoId = documento,
                clienteId = venta.GetProperty("clienteId").GetString(),
                cotizacionId = cotizacion,
                lineas = propuestas.Select(l => new
                {
                    lineaId = EscenarioVentas.NuevoId(),
                    conceptoId = l.GetProperty("conceptoId").GetString(),
                    cantidad = l.GetProperty("cantidad").GetDecimal(),
                    cotizacionLineaId = l.GetProperty("cotizacionLineaId").GetString(),
                }).ToList(),
                totalEsperado = 933m,
                aCredito = false,
            },
            null);
        Assert.True(confirmada.Estado == HttpStatusCode.Created, confirmada.Texto);

        var hecha = await e.ObtenerAsync($"/api/v1/ven/documentos/{documento}", vendedor);
        Assert.Equal(933m, hecha.Importe("total"));
        static (string?, decimal, decimal, decimal, string?, decimal) Copia(JsonElement l)
        {
            var d = l.GetProperty("descuento");
            var hay = d.ValueKind == JsonValueKind.Object;
            return (l.GetProperty("codigo").GetString(), l.GetProperty("cantidad").GetDecimal(), l.GetProperty("precioLista").GetDecimal(), l.GetProperty("precioAplicado").GetDecimal(),
                hay ? d.GetProperty("tipo").GetString() : null, hay ? d.GetProperty("porcentaje").GetDecimal() : 0m);
        }

        var vendidas = hecha.Cuerpo.GetProperty("lineas").EnumerateArray().Select(Copia).OrderBy(x => x.Item1, StringComparer.Ordinal).ToList();
        Assert.Equal(cotizadas.Select(Copia).OrderBy(x => x.Item1, StringComparer.Ordinal), vendidas);
        Assert.Equal([100m, 250m, 80m, 40m], vendidas.Select(x => x.Item3));
        Assert.Equal([10m, 5m, 0m, 20m], vendidas.Select(x => x.Item6));

        var final = await e.ObtenerAsync($"/api/v1/ven/cotizaciones/{cotizacion}", vendedor);
        Assert.Equal("convertida", final.Propiedad("estado"));
        var referencia = Assert.Single(final.Cuerpo.GetProperty("conversiones").EnumerateArray().ToList());
        Assert.Equal(hecha.Propiedad("folio"), referencia.GetProperty("folio").GetString());
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{documento}') AND origen_tipo = 'ven.cotizacion' AND origen_id = UUID_TO_BIN('{cotizacion}')"));
    }
}
