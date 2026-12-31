using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-1242: «Editar recepción» sin <c>listaId</c> valida las respuestas contra la lista guardada en la recepción (SPEC-TAL-001 §6.1 punto 4, tipos de respuesta). Mismo 422 que con <c>listaId</c>
/// y nada escrito. Datos ficticios.
/// </summary>
public sealed class RespuestasContraListaGuardadaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    private static object Punto(string texto, string tipoRespuesta) => new { texto, tipoRespuesta, obligatorio = false };

    private static object Respuesta(string puntoId, string respuesta) => new { puntoId, respuesta };

    /// <summary>Una orden abierta con la lista dada y contestado solo su primer punto.</summary>
    private static async Task<string> AbiertaConListaAsync(MundoDeTaller m, RespuestaHttp lista, string respuesta) =>
        (await m.AbiertaAsync(EscenarioTaller.Apertura(
            m.Cliente, m.Unidad, recepcion: new { listaId = lista.Propiedad("id"), respuestas = new[] { Respuesta(EscenarioTaller.PuntoId(lista, 0), respuesta) } }))).Propiedad("id")!;

    private static Task<RespuestaHttp> EditarAsync(MundoDeTaller m, string orden, object cuerpo) =>
        m.E.ReemplazarAsync($"{EscenarioTaller.Ruta}/{orden}/recepcion", m.Asesor, cuerpo);

    /// <summary>Todo lo que «Editar recepción» puede escribir: respuestas, recepción, orden y versión, bitácoras, lectura de la unidad y bandeja.</summary>
    private static async Task<string> FotoAsync(EscenarioDeSesion e)
    {
        var foto = new System.Text.StringBuilder();
        foreach (var tabla in new[] { "tal_verificacion_respuesta", "tal_recepcion", "tal_orden", "tal_orden_evento", "core_bitacora", "ter_unidad", "syn_bandeja_salida" })
        {
            foto.Append(tabla).Append(':').AppendLine(await e.VolcarAsync(tabla));
        }

        return foto.ToString();
    }

    private static async Task RechazadaSinCambiosAsync(MundoDeTaller m, string orden, string punto, string respuesta)
    {
        var antes = await FotoAsync(m.E);

        var r = await EditarAsync(m, orden, new { condiciones = "No debe quedar", lecturaUso = 1500, respuestas = new[] { Respuesta(punto, respuesta) }, version = 1 });

        Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity, r.Texto);
        Assert.Equal("core.datos_invalidos", r.Codigo);
        var detalle = Assert.Single(r.Cuerpo.GetProperty("detalle").EnumerateArray());
        Assert.Equal($"recepcion.respuestas[{punto}]", detalle.GetProperty("campo").GetString());
        Assert.Equal(antes, await FotoAsync(m.E));
    }

    [Theory(Timeout = 180_000)]
    [InlineData("si_no", "si", "cualquiera", 0)]
    [InlineData("si_no", "si", "cualquiera", 1)]
    [InlineData("bien_regular_mal", "bien", "excelente", 0)]
    [InlineData("bien_regular_mal", "bien", "excelente", 1)]
    public async Task AC_1242_1_un_valor_que_el_punto_no_admite_da_422_y_no_cambia_nada(string tipo, string valida, string noValida, int punto)
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var lista = await m.ListaAsync([Punto("Contestado", tipo), Punto("Sin respuesta", tipo)]);
        var orden = await AbiertaConListaAsync(m, lista, valida);

        await RechazadaSinCambiosAsync(m, orden, EscenarioTaller.PuntoId(lista, punto), noValida);
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_1242_2_un_texto_de_501_caracteres_da_422_y_uno_de_500_se_guarda_completo()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var lista = await m.ListaAsync([Punto("Contestado", "texto"), Punto("Sin respuesta", "texto")]);
        var p0 = EscenarioTaller.PuntoId(lista, 0);
        var p1 = EscenarioTaller.PuntoId(lista, 1);
        var orden = await AbiertaConListaAsync(m, lista, "Inicial");
        var largo = new string('a', 501);
        var justo = new string('b', 500);

        await RechazadaSinCambiosAsync(m, orden, p0, largo);
        await RechazadaSinCambiosAsync(m, orden, p1, largo);

        var editada = await EditarAsync(m, orden, new { respuestas = new[] { Respuesta(p0, justo), Respuesta(p1, justo) }, version = 1 });

        Assert.True(editada.Estado == HttpStatusCode.OK, editada.Texto);
        Assert.Equal(2, await e.ContarAsync("tal_verificacion_respuesta", $"respuesta = '{justo}'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_1242_3_los_valores_validos_se_guardan_y_la_lista_no_cambia()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var lista = await m.ListaAsync([Punto("Luces", "si_no"), Punto("Llantas", "bien_regular_mal")]);
        var orden = await AbiertaConListaAsync(m, lista, "no");

        var editada = await EditarAsync(
            m, orden, new { respuestas = new[] { Respuesta(EscenarioTaller.PuntoId(lista, 0), "si"), Respuesta(EscenarioTaller.PuntoId(lista, 1), "regular") }, version = 1 });

        Assert.True(editada.Estado == HttpStatusCode.OK, editada.Texto);
        Assert.Equal(1, await e.ContarAsync("tal_verificacion_respuesta", "respuesta = 'si'"));
        Assert.Equal(1, await e.ContarAsync("tal_verificacion_respuesta", "respuesta = 'regular'"));
        Assert.Equal(1, await e.ContarAsync("tal_recepcion", $"lista_id = UUID_TO_BIN('{lista.Propiedad("id")}')"));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_1242_4_si_la_lista_guardada_ya_no_es_la_vigente_se_valida_contra_la_guardada()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var guardada = await m.ListaAsync([Punto("Luces", "si_no")], general: true, nombre: "Lista general");
        var p0 = EscenarioTaller.PuntoId(guardada, 0);
        var orden = await AbiertaConListaAsync(m, guardada, "si");

        // La lista propia del tipo pasa a ser la vigente; no tiene puntos obligatorios.
        _ = await m.ListaAsync([Punto("Otra", "texto")]);

        await RechazadaSinCambiosAsync(m, orden, p0, "cualquiera");

        var editada = await EditarAsync(m, orden, new { respuestas = new[] { Respuesta(p0, "no") }, version = 1 });

        Assert.True(editada.Estado == HttpStatusCode.OK, editada.Texto);
        Assert.Equal(1, await e.ContarAsync("tal_verificacion_respuesta", "respuesta = 'no'"));
        Assert.Equal(1, await e.ContarAsync("tal_recepcion", $"lista_id = UUID_TO_BIN('{guardada.Propiedad("id")}')"));
    }
}
