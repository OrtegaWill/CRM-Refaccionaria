using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-1243 (AC-VEN-02, BR-VEN-005; SPEC-VEN-001 §6.1): los bordes de la vigencia del descuento de cliente en ventas confirmadas, con la vigencia escrita en zona -06:00.
/// El reloj de la prueba está en 2026-11-30 12:00 UTC, que son las 06:00 del 30 de noviembre en -06:00. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class DescuentoDeClienteVencidoAyerPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 300_000)]
    public async Task AC_VEN_02_BR_VEN_005_el_descuento_vencido_ayer_no_se_aplica_y_el_vigente_hasta_el_instante_de_la_venta_si()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "VEN-VIG", 200m, existencia: 10m);
        Assert.Equal(new DateTimeOffset(2026, 11, 30, 6, 0, 0, TimeSpan.FromHours(-6)), e.Reloj.Ahora);

        (string Caso, string Hasta, bool Aplica)[] casos =
        [
            // «Ayer» en -06:00 ya es el 30 en UTC: comparar solo fechas UTC lo daría por vigente.
            ("ayer al final del día", "2026-11-29T23:59:59.999-06:00", false),
            ("hoy al final del día", "2026-11-30T23:59:59.999-06:00", true),
            ("el instante de la venta", "2026-11-30T06:00:00.000-06:00", true),
            ("un milisegundo antes de la venta", "2026-11-30T05:59:59.999-06:00", false),
        ];
        foreach (var (caso, hasta, aplica) in casos)
        {
            var cliente = await e.ClienteAsync(t, "Cliente " + caso, new { descuentoPorcentaje = 5m, descuentoHasta = hasta, version = 0 });
            var documento = EscenarioVentas.NuevoId();
            var venta = await e.VenderAsync(t.Admin, documento, [new(producto, 1m)], aplica ? 190m : 200m, cliente);
            Assert.True(venta.Estado == HttpStatusCode.Created, caso + ": " + venta.Texto);

            var esperada = aplica
                ? "descuento_tipo = 'cliente' AND descuento_porcentaje = 5 AND descuento_monto = 10 AND precio_aplicado = 190 AND importe = 190"
                : "descuento_tipo = 'ninguno' AND descuento_porcentaje = 0 AND descuento_monto = 0 AND precio_aplicado = 200 AND importe = 200";
            Assert.True(await e.ContarAsync("ven_documento_linea", $"documento_id = UUID_TO_BIN('{documento}') AND {esperada}") == 1, caso);
            Assert.True(await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{documento}') AND total = {(aplica ? "190" : "200")}") == 1, caso);
        }
    }
}
