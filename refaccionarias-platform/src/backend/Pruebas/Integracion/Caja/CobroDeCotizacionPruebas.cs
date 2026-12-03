using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>
/// IT-051 punto 5, SPEC-VEN-002 y SPEC-POS-001: la caja cobra una venta que viene de una cotización. VEN valida, bloquea, respeta el precio firme y hereda las autorizaciones; POS solo pasa
/// <c>cotizacionId</c> y <c>cotizacionLineaId</c> y cobra en la misma transacción. Datos ficticios.
/// </summary>
public sealed class CobroDeCotizacionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Cotizaciones = "/api/v1/ven/cotizaciones";

    private static object Cuerpo(string documento, string cliente, string cotizacion, string lineaCotizacion, string concepto, decimal cantidad, decimal total, decimal efectivo, Guid pago) =>
        new
        {
            documentoId = documento,
            clienteId = cliente,
            cotizacionId = cotizacion,
            lineas = new[] { new { lineaId = Guid.Parse(documento), conceptoId = concepto, cantidad, cotizacionLineaId = lineaCotizacion } },
            totalEsperado = total,
            aCredito = false,
            pagos = new[] { MarcoDeCobro.Pago("efectivo", efectivo, id: pago) },
        };

    [Fact(Timeout = 280_000)]
    public async Task AC_IT051_5_la_caja_cobra_una_venta_de_cotizacion_a_precio_firme_con_cambio_y_en_una_sola_transaccion()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        Assert.Equal(HttpStatusCode.Created, (await e.PublicarAsync("/api/v1/core/series", m.T.Admin, new { tipoDocumento = "ven.cotizacion", prefijo = "S1C-", siguiente = 1, longitud = 6 })).Estado);
        await e.ParametroAsync(m.T.Admin, "ven.cotizacion_vigencia_dias", "sucursal", "30");
        var cajero = await e.ConPermisosAsync("cotizadorpos", [.. MarcoDeCobro.PermisosDeCobrador, "ven.cotizacion.crear", "ter.tercero.consultar"]);
        var cliente = await e.ClienteAsync(m.T, "Cliente de cotización en caja");
        _ = await m.TurnoAbiertoAsync(cajero, m.Caja1, 0m);

        async Task<(string Id, string Linea)> CotizarAsync(decimal cantidad, decimal precio)
        {
            var id = EscenarioVentas.NuevoId();
            var r = await e.ConClaveAsync(
                HttpMethod.Post, Cotizaciones, cajero,
                new { cotizacionId = id, clienteId = cliente, lineas = new[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = m.Producto, cantidad } }, totalEsperado = precio * cantidad },
                "cot-" + Guid.NewGuid());
            Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
            return (id, r.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!);
        }

        var (cotizacion, linea) = await CotizarAsync(10m, 100m);

        // La lista sube: la cotización vigente conserva su precio firme.
        e.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(m.T.Admin, m.Producto, m.T.Lista, 150m)).Estado);

        // Una cantidad que excede lo pendiente: error de VEN, y no queda ni venta ni pago.
        var exceso = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/ventas", cajero, Cuerpo(EscenarioVentas.NuevoId(), cliente, cotizacion, linea, m.Producto, 11m, 1100m, 1200m, Guid.CreateVersion7()), "exceso-1");
        Assert.NotEqual(HttpStatusCode.Created, exceso.Estado);
        Assert.StartsWith("ven.", exceso.Codigo, StringComparison.Ordinal);
        Assert.Equal((0, 0), (await e.ContarAsync("ven_documento"), await e.ContarAsync("pos_pago")));

        // Vende 3 de 10 al precio firme (300 y no 450), paga 500 en efectivo: cambio de 200.
        var documento = EscenarioVentas.NuevoId();
        var pago = Guid.CreateVersion7();
        var venta = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/ventas", cajero, Cuerpo(documento, cliente, cotizacion, linea, m.Producto, 3m, 300m, 500m, pago), "cot-venta-1");
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
        Assert.Equal(300m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(importe - cambio) FROM pos_pago"));
        Assert.Equal(200m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(cambio) FROM pos_pago"));
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"origen_tipo = 'ven.cotizacion' AND origen_id = UUID_TO_BIN('{cotizacion}')"));
        var estado = await e.ObtenerAsync($"{Cotizaciones}/{cotizacion}", cajero);
        Assert.Equal(("abierta", 3m), (estado.Propiedad("estado"), estado.Cuerpo.GetProperty("lineas")[0].GetProperty("cantidadConvertida").GetDecimal()));

        // La misma clave repetida no cobra otra vez.
        var repetida = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/ventas", cajero, Cuerpo(documento, cliente, cotizacion, linea, m.Producto, 3m, 300m, 500m, pago), "cot-venta-1");
        Assert.Equal(venta.Estado, repetida.Estado);
        Assert.Equal((1, 1), (await e.ContarAsync("ven_documento"), await e.ContarAsync("pos_pago")));

        // Una cotización vencida: error de VEN, sin pago ni venta nueva.
        var (vencida, lineaVencida) = await CotizarAsync(2m, 150m);
        await e.EjecutarAsync($"UPDATE ven_cotizacion SET vigente_hasta = '2026-01-01' WHERE id = UUID_TO_BIN('{vencida}')");
        var fallo = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/ventas", cajero, Cuerpo(EscenarioVentas.NuevoId(), cliente, vencida, lineaVencida, m.Producto, 2m, 200m, 200m, Guid.CreateVersion7()), "cot-vencida-1");
        Assert.Equal("ven.cotizacion.vencida", fallo.Codigo);
        Assert.Equal((1, 1), (await e.ContarAsync("ven_documento"), await e.ContarAsync("pos_pago")));
    }
}
