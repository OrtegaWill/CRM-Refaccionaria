using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-1252: un elemento <c>null</c> en <c>respuestas</c> o en <c>pertenencias</c> de la recepción es un dato inválido (SPEC-TAL-001 §6.1 punto 4): 422 con un solo detalle y nada escrito, nunca un 500.
/// Datos ficticios.
/// </summary>
public sealed class RespuestasNulasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    private static object PuntoOpcional() => new { texto = "Luces", tipoRespuesta = "si_no", obligatorio = false };

    private static object[] RespuestaNula() => [null!];

    private static object[] SegundaPertenenciaNula() => [new { clase = "pertenencia", descripcion = "Gato hidráulico ficticio" }, null!];

    private static void Rechazada(RespuestaHttp r, string campo)
    {
        Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity, r.Texto);
        Assert.Equal("core.datos_invalidos", r.Codigo);
        var detalle = Assert.Single(r.Cuerpo.GetProperty("detalle").EnumerateArray());
        Assert.Equal(campo, detalle.GetProperty("campo").GetString());
    }

    private static Task<RespuestaHttp> EditarAsync(MundoDeTaller m, string orden, object cuerpo) =>
        m.E.ReemplazarAsync($"{EscenarioTaller.Ruta}/{orden}/recepcion", m.Asesor, cuerpo);

    /// <summary>Todo lo que «Editar recepción» puede escribir.</summary>
    private static async Task<string> FotoAsync(EscenarioDeSesion e)
    {
        var foto = new System.Text.StringBuilder();
        foreach (var tabla in new[] { "tal_recepcion", "tal_verificacion_respuesta", "tal_pertenencia", "tal_orden", "tal_orden_evento", "core_bitacora", "syn_bandeja_salida" })
        {
            foto.Append(tabla).Append(':').AppendLine(await e.VolcarAsync(tabla));
        }

        return foto.ToString();
    }

    private static async Task AbrirNoDejaNadaAsync(MundoDeTaller m)
    {
        Assert.Equal(0, await m.E.ContarAsync("tal_orden"));
        Assert.Equal(0, await m.E.ContarAsync("tal_recepcion"));
        Assert.Equal(0, await m.E.ContarAsync("tal_verificacion_respuesta"));
        Assert.Equal(0, await m.E.ContarAsync("tal_pertenencia"));
        Assert.Equal(0, await m.E.ContarAsync("syn_bandeja_salida", "tipo LIKE 'tal.%'"));

        _ = await m.AbiertaAsync();
        Assert.Equal(1, await m.E.ContarAsync("tal_orden", "folio_numero = 1"));
    }

    [Theory(Timeout = 180_000)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AC_1252_1_abrir_con_una_respuesta_nula_da_422_y_no_deja_orden_ni_consume_folio(bool conListaSinPuntosObligatorios)
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var listaId = conListaSinPuntosObligatorios ? (await m.ListaAsync([PuntoOpcional()])).Propiedad("id") : null;

        var r = await m.AbrirAsync(EscenarioTaller.Apertura(m.Cliente, m.Unidad, recepcion: new { listaId, respuestas = RespuestaNula() }));

        Rechazada(r, "recepcion.respuestas");
        await AbrirNoDejaNadaAsync(m);
    }

    [Theory(Timeout = 180_000)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AC_1252_2_editar_la_recepcion_con_una_respuesta_nula_da_422_y_no_cambia_nada(bool conListaIdEnElCuerpo)
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var lista = await m.ListaAsync([PuntoOpcional()]);
        var guardada = lista.Propiedad("id");
        var orden = (await m.AbiertaAsync(EscenarioTaller.Apertura(
            m.Cliente, m.Unidad, recepcion: new { listaId = guardada, respuestas = new[] { new { puntoId = EscenarioTaller.PuntoId(lista, 0), respuesta = "si" } } }))).Propiedad("id")!;
        var antes = await FotoAsync(e);

        var r = await EditarAsync(
            m, orden, new { listaId = conListaIdEnElCuerpo ? guardada : null, condiciones = "No debe quedar", respuestas = RespuestaNula(), version = 1 });

        Rechazada(r, "recepcion.respuestas");
        Assert.Equal(antes, await FotoAsync(e));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_1252_3_abrir_con_una_pertenencia_nula_da_422_en_su_posicion_y_no_deja_nada()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);

        var r = await m.AbrirAsync(EscenarioTaller.Apertura(m.Cliente, m.Unidad, recepcion: new { pertenencias = SegundaPertenenciaNula() }));

        Rechazada(r, "recepcion.pertenencias[1]");
        await AbrirNoDejaNadaAsync(m);
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_1252_3_editar_la_recepcion_con_una_pertenencia_nula_da_422_en_su_posicion_y_no_cambia_nada()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var antes = await FotoAsync(e);

        var r = await EditarAsync(m, orden, new { condiciones = "No debe quedar", pertenencias = SegundaPertenenciaNula(), version = 1 });

        Rechazada(r, "recepcion.pertenencias[1]");
        Assert.Equal(antes, await FotoAsync(e));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_1252_4_una_respuesta_sin_puntoId_sigue_dando_422_en_respuestas()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);

        var r = await m.AbrirAsync(EscenarioTaller.Apertura(m.Cliente, m.Unidad, recepcion: new { respuestas = new[] { new { respuesta = "si" } } }));

        Rechazada(r, "recepcion.respuestas");
        await AbrirNoDejaNadaAsync(m);
    }
}
