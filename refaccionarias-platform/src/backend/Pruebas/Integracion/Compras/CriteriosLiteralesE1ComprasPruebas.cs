using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Compras;

/// <summary>Criterios de aceptación de E1 con su escenario literal (IT-327). Datos ficticios.</summary>
public sealed class CriteriosLiteralesE1ComprasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 240_000)]
    public async Task AC_COM_01_BR_COM_002_de_20_se_reciben_12_quedan_8_pendientes_y_recibir_9_mas_requiere_autorizacion()
    {
        var m = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        var (compra, linea) = await m.CompraAsync(20m, 5m, "FAC-LIT-COM01");

        var doce = await m.RecibirAsync(m.Almacenista, compra, MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), linea, 12m), "lit-com01-12");

        Assert.True(doce.Estado == HttpStatusCode.Created, doce.Texto);
        Assert.Equal(12m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        Assert.Equal((12m, 8m), await RecibidaYPendienteAsync(m, compra));

        var nueve = MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), linea, 9m);
        var sinAutorizacion = await m.RecibirAsync(m.Almacenista, compra, nueve, "lit-com01-9");

        Assert.True(sinAutorizacion.Estado == HttpStatusCode.PreconditionRequired, sinAutorizacion.Texto);
        Assert.Equal("com.recepcion.autorizar", sinAutorizacion.Propiedad("accion"));
        Assert.Equal(1m, sinAutorizacion.Cuerpo.GetProperty("valorSolicitado").GetDecimal());
        Assert.Equal(12m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        Assert.Equal((12m, 8m), await RecibidaYPendienteAsync(m, compra));
        Assert.Equal(1, await e.ContarAsync("com_recepcion"));

        // Con la autorización de otra persona, las mismas 9 sí entran.
        var solicitud = sinAutorizacion.Propiedad("solicitudId")!;
        var aprobada = await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", m.Autoriza, new { motivo = "Llegó una pieza de más" });
        Assert.True(aprobada.Estado == HttpStatusCode.OK, aprobada.Texto);
        var conAutorizacion = JsonSerializer.SerializeToElement(nueve).EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value.Clone());
        conAutorizacion["autorizacionId"] = solicitud;
        var autorizada = await m.RecibirAsync(m.Almacenista, compra, conAutorizacion, "lit-com01-9-autorizada");

        Assert.True(autorizada.Estado == HttpStatusCode.Created, autorizada.Texto);
        Assert.Equal(21m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        Assert.Equal((21m, 0m), await RecibidaYPendienteAsync(m, compra));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    private static async Task<(decimal Recibida, decimal Pendiente)> RecibidaYPendienteAsync(MarcoDeCompras m, string compra)
    {
        var detalle = await m.E.ObtenerAsync($"/api/v1/com/compras/{compra}", m.Admin);
        Assert.True(detalle.Estado == HttpStatusCode.OK, detalle.Texto);
        var linea = Assert.Single(detalle.Cuerpo.GetProperty("lineas").EnumerateArray());
        return (linea.GetProperty("recibida").GetDecimal(), linea.GetProperty("pendiente").GetDecimal());
    }
}
