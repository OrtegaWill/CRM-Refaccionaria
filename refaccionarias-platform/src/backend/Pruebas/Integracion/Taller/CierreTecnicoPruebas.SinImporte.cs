using System.Net;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>IT-572 (SPEC-TAL-004 §6.1 punto 6; DEC-265): un cobro complementario sin importe se rechaza antes de autorizar y de escribir.</summary>
public sealed partial class CierreTecnicoPruebas
{
    /// <summary>Orden cerrada con 2 × R de cortesía: queda por cobrar después.</summary>
    private async Task<Cierre> CerradaConCortesiaAsync()
    {
        var c = await EnCalidadAsync(cantidadR: 3m, entregar: 3m, devolver: 0m);
        var cortesia = new[] { new { lineaId = c.Refaccion, cantidad = 2m, clasificacion = "cortesia", motivo = "Cliente frecuente" } };
        var principal = EscenarioTaller.NuevoId();
        var pide = await CerrarAsync(c, 750m, cortesia, principal);
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        Assert.True((await c.X.E.PublicarAsync($"/api/v1/core/autorizaciones/{pide.Propiedad("solicitudId")}/aprobar", c.Gerente, new { motivo = "Cortesía" })).Estado == HttpStatusCode.OK);
        var cerrada = await CerrarAsync(c, 750m, cortesia, principal, pide.Propiedad("solicitudId"));
        Assert.True(cerrada.Estado == HttpStatusCode.OK, cerrada.Texto);
        return c;
    }

    /// <summary>La copia firme de R queda con precio de lista 0; el precio aplicado de la línea (el valor de la autorización) no cambia.</summary>
    private static Task PrecioDeListaCeroAsync(Cierre c) => c.X.E.EjecutarAsync(
        "UPDATE tal_presupuesto_linea p INNER JOIN tal_orden_linea l ON l.presupuesto_linea_id = p.id SET p.precio_lista = 0, p.precio_convenido = NULL "
        + $"WHERE l.id = UUID_TO_BIN('{c.Refaccion}')");

    private static async Task SinEfectoAsync(Cierre c, RespuestaHttp r)
    {
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "tal.cobro_complementario.sin_importe"), (r.Estado, r.Codigo));
        Assert.Equal(1, await c.X.E.ContarAsync("tal_cierre"));
        Assert.Equal(0, await c.X.E.ContarAsync("ven_documento", "clase = 'complementario'"));
        Assert.Equal(0, await c.X.E.ContarAsync("tal_orden_evento", "accion = 'cobro_complementario'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task DEC_265_complementario_con_total_cero_responde_422_sin_pedir_autorizacion_ni_crear_documento()
    {
        var c = await CerradaConCortesiaAsync();
        using var e = c.X.E;
        await PrecioDeListaCeroAsync(c);
        var autorizaciones = await e.ContarAsync("core_autorizacion");

        await SinEfectoAsync(c, await ComplementarioAsync(c, [new { lineaId = c.Refaccion, cantidad = 1m }], 0m));
        Assert.Equal(autorizaciones, await e.ContarAsync("core_autorizacion"));
    }

    [Fact(Timeout = 300_000)]
    public async Task DEC_265_complementario_con_total_cero_no_consume_la_autorizacion_aprobada()
    {
        var c = await CerradaConCortesiaAsync();
        using var e = c.X.E;
        object[] lineas = [new { lineaId = c.Refaccion, cantidad = 1m }];
        var cierreId = EscenarioTaller.NuevoId();
        var pide = await ComplementarioAsync(c, lineas, 250m, cierreId);
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.True((await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", c.Gerente, new { motivo = "Se cobra lo que faltó" })).Estado == HttpStatusCode.OK);
        await PrecioDeListaCeroAsync(c);

        await SinEfectoAsync(c, await ComplementarioAsync(c, lineas, 0m, cierreId, solicitud));
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{solicitud}') AND estado = 'aprobada' AND usada_en IS NULL"));
    }
}
