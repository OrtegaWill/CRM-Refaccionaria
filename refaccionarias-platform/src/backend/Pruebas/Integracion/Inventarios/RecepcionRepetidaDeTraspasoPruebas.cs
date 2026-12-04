using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>IT-142 hallazgo 7 (SPEC-INV-002 §7): una línea repetida en la recepción de un traspaso se mide sumada y responde el 422 de la regla.</summary>
public sealed class RecepcionRepetidaDeTraspasoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 240_000)]
    public async Task BR_INV_007_una_linea_repetida_que_junta_excede_lo_enviado_es_422_y_no_mueve_nada()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        await e.SerieAsync(admin, "inv.traspaso");
        var origen = await e.AlmacenAsync(admin, "BODEGA");
        var destino = await e.AlmacenAsync(admin, "MOSTRADOR");
        var p = await e.ProductoAsync(admin, await e.UnidadAsync(admin), "REP-1");
        Assert.True((await e.EntradaAsync(admin, p, origen, 10m, 8m)).EsCorrecto);
        var id = (await e.PublicarAsync("/api/v1/inv/traspasos", admin, new { almacenOrigenId = origen, almacenDestinoId = destino, lineas = new[] { new { conceptoId = p, cantidad = 4 } } })).Propiedad("id")!;
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/autorizar", admin, new { version = 1 })).Estado);
        var envia = await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/enviar", admin, new { version = 2 });
        var linea = envia.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString();

        var r = await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/recibir", admin, new { lineas = new[] { new { lineaId = linea, cantidadRecibida = 3 }, new { lineaId = linea, cantidadRecibida = 2 } }, version = 3 });

        Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity, r.Texto);
        Assert.Equal("inv.traspaso.recibido_mayor_enviado", r.Codigo);
        Assert.Equal(0m, await e.ExistenciaAsync(p, destino));
        Assert.Equal(0, await e.ContarAsync("inv_movimiento", "tipo = 'entrada_traspaso'"));
    }
}
