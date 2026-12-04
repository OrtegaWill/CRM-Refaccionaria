using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>CP-VEN-50 (US-VEN-005, FR-POS-003): una venta en espera no tiene folio ni afecta existencias; al recuperarla conserva sus líneas.</summary>
public sealed class VentaEnEsperaSinEfectosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string[] Intactas = ["inv_saldo", "inv_movimiento", "inv_reserva", "core_serie_folio", "ven_documento", "pos_pago"];

    [Fact(Timeout = 240_000)]
    public async Task CP_VEN_50_la_venta_en_espera_no_consume_folio_ni_toca_existencias_y_devuelve_todas_sus_lineas()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var antes = await FotoAsync(e);
        var id = Guid.CreateVersion7();
        var producto = Guid.Parse(m.Producto);
        Guid[] lineas = [Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7()];
        var cotizacionLinea = Guid.CreateVersion7();
        var cuerpo = new
        {
            id,
            etiqueta = "Cliente en espera",
            lineas = new object[]
            {
                new { lineaId = lineas[0], conceptoId = producto, codigo = "ATO-1", nombre = "Pieza ficticia uno", cantidad = 2.5m },
                new { lineaId = lineas[1], conceptoId = producto, codigo = "ATO-1", nombre = "Pieza ficticia dos", cantidad = 40m, precioManual = 90.1234m, descuentoManual = 7.5m },
                new { lineaId = lineas[2], conceptoId = producto, cantidad = 0.0001m, cotizacionLineaId = cotizacionLinea },
            },
        };

        var crea = await e.PublicarAsync("/api/v1/pos/ventas-espera", m.Cajero, cuerpo);
        Assert.True(crea.Estado == HttpStatusCode.Created, crea.Texto);
        Assert.False(crea.Cuerpo.TryGetProperty("folio", out _));
        Assert.Equal(antes, await FotoAsync(e));

        var recupera = await e.EliminarAsync($"/api/v1/pos/ventas-espera/{id}", m.Otro);
        Assert.True(recupera.Estado == HttpStatusCode.OK, recupera.Texto);
        Assert.False(recupera.Cuerpo.TryGetProperty("folio", out _));
        Assert.Equal("Cliente en espera", recupera.Propiedad("etiqueta"));
        var devueltas = recupera.Cuerpo.GetProperty("lineas").EnumerateArray().ToList();
        Assert.Equal(lineas, devueltas.Select(l => l.GetProperty("lineaId").GetGuid()));
        Assert.All(devueltas, l => Assert.Equal(producto, l.GetProperty("conceptoId").GetGuid()));
        Assert.Equal([2.5m, 40m, 0.0001m], devueltas.Select(l => l.GetProperty("cantidad").GetDecimal()));
        Assert.Equal(["Pieza ficticia uno", "Pieza ficticia dos", null], devueltas.Select(l => Texto(l, "nombre")));
        Assert.Equal(["ATO-1", "ATO-1", null], devueltas.Select(l => Texto(l, "codigo")));
        Assert.Equal(90.1234m, devueltas[1].GetProperty("precioManual").GetDecimal());
        Assert.Equal(7.5m, devueltas[1].GetProperty("descuentoManual").GetDecimal());
        Assert.Equal(cotizacionLinea, devueltas[2].GetProperty("cotizacionLineaId").GetGuid());
        Assert.Equal(antes, await FotoAsync(e));
    }

    private static string? Texto(JsonElement linea, string nombre) =>
        linea.TryGetProperty(nombre, out var v) && v.ValueKind != JsonValueKind.Null ? v.GetString() : null;

    private static async Task<string> FotoAsync(EscenarioDeSesion e)
    {
        var partes = new List<string>();
        foreach (var tabla in Intactas)
        {
            partes.Add(tabla + ":" + await e.VolcarAsync(tabla));
        }

        return string.Join("\n", partes);
    }
}
