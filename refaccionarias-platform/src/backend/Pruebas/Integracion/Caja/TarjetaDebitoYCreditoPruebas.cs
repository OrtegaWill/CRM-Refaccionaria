using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>
/// CP-POS-60 (DEC-354 punto 5; IT-1358): el negocio da de alta sus formas de débito y de crédito y el corte las lleva por separado. Claves, rutas e importes escritos aquí (L4).
/// CP-POS-61 (desactivar la <c>tarjeta</c> de prueba) queda con la migración de CORE, fuera de esta entrega.
/// </summary>
public sealed class TarjetaDebitoYCreditoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Formas = "/api/v1/core/catalogos/formas-pago";

    [Fact(Timeout = 300_000)]
    public async Task CP_POS_60_con_debito_y_credito_dados_de_alta_el_corte_las_separa()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto, null, false);
        var e = m.E;
        foreach (var (clave, descripcion) in new[] { ("debito", "Tarjeta de débito"), ("credito", "Tarjeta de crédito") })
        {
            var alta = await e.PublicarAsync(Formas, m.Admin, new { clave, descripcion, tipo = "electronico", requiereReferencia = true });
            Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        }

        var turno = await m.TurnoAbiertoAsync(m.Cajero, m.Caja1, 0m);
        var conDebito = await m.VenderAsync(m.Cajero, EscenarioVentas.NuevoId(), 100m, [MarcoDeCobro.Pago("debito", 100m, "APR-60")]);
        var conCredito = await m.VenderAsync(m.Cajero, EscenarioVentas.NuevoId(), 100m, [MarcoDeCobro.Pago("credito", 70m, "APR-61"), MarcoDeCobro.Pago("efectivo", 30m)]);
        Assert.True(conDebito.Estado == HttpStatusCode.Created, conDebito.Texto);
        Assert.True(conCredito.Estado == HttpStatusCode.Created, conCredito.Texto);

        var corte = await e.PublicarAsync($"/api/v1/pos/turnos/{turno}/corte", m.Cajero, new
        {
            corteId = Guid.CreateVersion7(),
            declarado = new[] { new { formaPagoId = "efectivo", importe = 30m }, new { formaPagoId = "debito", importe = 100m }, new { formaPagoId = "credito", importe = 70m } },
            version = 1,
        });

        Assert.True(corte.Estado == HttpStatusCode.Created, corte.Texto);
        var esperado = corte.Cuerpo.GetProperty("corte").GetProperty("esperado");
        Assert.Equal((30m, 100m, 70m), (esperado.Importe("efectivo"), esperado.Importe("debito"), esperado.Importe("credito")));
        Assert.Equal(0m, corte.Cuerpo.GetProperty("corte").GetProperty("diferenciaTotal").GetDecimal());
    }
}
