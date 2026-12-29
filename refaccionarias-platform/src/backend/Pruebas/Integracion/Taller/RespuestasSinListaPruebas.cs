using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-1241: respuestas de la lista de verificación que no tienen lista contra la que escribirse (SPEC-TAL-001 §6.1 punto 4). Es una referencia faltante en el cuerpo: 422 y nada escrito, nunca un 500.
/// Datos ficticios.
/// </summary>
public sealed class RespuestasSinListaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    private static object[] Respuestas(string puntoId) => [new { puntoId, respuesta = "si" }];

    private static void Rechazada(RespuestaHttp r, string campo)
    {
        Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity, r.Texto);
        Assert.Equal("core.datos_invalidos", r.Codigo);
        var detalle = Assert.Single(r.Cuerpo.GetProperty("detalle").EnumerateArray());
        Assert.Equal(campo, detalle.GetProperty("campo").GetString());
    }

    [Theory(Timeout = 180_000)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IT_1241_abrir_con_respuestas_sin_listaId_da_422_y_no_deja_orden_ni_consume_folio(bool conListaSinPuntosObligatorios)
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var punto = EscenarioTaller.NuevoId();
        if (conListaSinPuntosObligatorios)
        {
            punto = EscenarioTaller.PuntoId(await m.ListaAsync([new { texto = "Luces", tipoRespuesta = "si_no", obligatorio = false }]), 0);
        }

        var sinLista = await m.AbrirAsync(EscenarioTaller.Apertura(m.Cliente, m.Unidad, recepcion: new { respuestas = Respuestas(punto) }));

        Rechazada(sinLista, "recepcion.listaId");
        Assert.Equal(0, await e.ContarAsync("tal_orden"));
        Assert.Equal(0, await e.ContarAsync("tal_recepcion"));
        Assert.Equal(0, await e.ContarAsync("tal_verificacion_respuesta"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo LIKE 'tal.%'"));

        _ = await m.AbiertaAsync();
        Assert.Equal(1, await e.ContarAsync("tal_orden", "folio_numero = 1"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT_1241_editar_la_recepcion_con_respuestas_sin_lista_guardada_da_422_y_no_cambia_nada()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var id = (await m.AbiertaAsync()).Propiedad("id")!;

        var editada = await e.ReemplazarAsync(
            $"{EscenarioTaller.Ruta}/{id}/recepcion", m.Asesor,
            new { condiciones = "No debe quedar", respuestas = Respuestas(EscenarioTaller.NuevoId()), version = 1 });

        Rechazada(editada, "recepcion.listaId");
        Assert.Equal(0, await e.ContarAsync("tal_verificacion_respuesta"));
        Assert.Equal(0, await e.ContarAsync("tal_recepcion", "condiciones IS NOT NULL"));
        Assert.Equal(1, await e.ContarAsync("tal_orden", "version = 1"));
        Assert.Equal(0, await e.ContarAsync("tal_orden_evento", "accion = 'editar_recepcion'"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.orden.actualizada'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT_1241_editar_con_un_punto_ajeno_a_la_lista_guardada_y_sin_listaId_da_422_y_no_cambia_nada()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var lista = await m.ListaAsync([new { texto = "Luces", tipoRespuesta = "si_no", obligatorio = false }]);
        var p0 = EscenarioTaller.PuntoId(lista, 0);
        var id = (await m.AbiertaAsync(EscenarioTaller.Apertura(m.Cliente, m.Unidad, recepcion: new { listaId = lista.Propiedad("id"), respuestas = Respuestas(p0) }))).Propiedad("id")!;
        var ajeno = EscenarioTaller.NuevoId();

        var editada = await e.ReemplazarAsync($"{EscenarioTaller.Ruta}/{id}/recepcion", m.Asesor, new { respuestas = Respuestas(ajeno), version = 1 });

        Rechazada(editada, $"recepcion.respuestas[{ajeno}]");
        Assert.Equal(1, await e.ContarAsync("tal_verificacion_respuesta", "respuesta = 'si'"));
        Assert.Equal(1, await e.ContarAsync("tal_orden", "version = 1"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.orden.actualizada'"));
    }
}
