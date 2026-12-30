using System.Net;
using Plataforma.Pruebas.Integracion.Catalogo;
using Xunit;
using Actividades = Plataforma.Pruebas.Integracion.Taller.ActividadesYTerminarTrabajoPruebas;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>IT-1243 (AC-TAL-11, BR-TAL-011; SPEC-TAL-004 §6.1 punto 5): el cierre con una reserva viva y una actividad sin terminar.</summary>
public sealed partial class CierreTecnicoPruebas
{
    [Fact(Timeout = 300_000)]
    public async Task AC_TAL_11_BR_TAL_011_con_una_reserva_viva_y_una_actividad_sin_terminar_no_se_cierra_y_la_reserva_sigue_activa()
    {
        // 2 piezas autorizadas y 1 entregada: la reserva sigue viva. La mano de obra se trabaja y se termina.
        var c = await EnCalidadAsync(cantidadR: 2m, entregar: 1m, devolver: 0m, trabajar: false);
        using var e = c.X.E;
        var x = c.X;
        var manoObra = Actividades.Id(await Actividades.CrearActividadAsync(x, x.TecnicoId, c.ManoObra));
        Assert.True((await Actividades.AccionAsync(x, manoObra, "iniciar")).Estado == HttpStatusCode.OK);
        Assert.True((await Actividades.AccionAsync(x, manoObra, "terminar", new { lineaRealizada = true })).Estado == HttpStatusCode.OK);
        var sinTerminar = Actividades.Id(await Actividades.CrearActividadAsync(x, x.TecnicoId));

        // Con una pieza pendiente y una actividad abierta, «terminar trabajo» no llega a calidad: el estado se prepara por SQL y la calidad se da por la API.
        await e.EjecutarAsync($"UPDATE tal_orden SET estado = 'en_control_calidad' WHERE id = UUID_TO_BIN('{x.Orden}')");
        var pasa = await e.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/calidad", c.Revisor,
            new { controlId = EscenarioTaller.NuevoId(), resultado = "pasa", observaciones = "Se probó en el patio", version = await Actividades.VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(pasa.Estado == HttpStatusCode.Created, pasa.Texto);
        Assert.Equal(1, await e.ContarAsync("inv_reserva", "origen_tipo = 'tal.orden_linea' AND estado = 'activa'"));
        var reserva = await e.VolcarAsync("inv_reserva");

        // Las tres que fallan, completas: la refacción sigue «autorizada» con una pieza pendiente (lineas-sin-resolver), la segunda actividad quedó pendiente
        // (actividades-abiertas) y la refacción conserva su reserva (reservas-vivas). La calidad, el complementario, el consumo y los conceptos sí cumplen.
        string[] esperadas = ["lineas-sin-resolver", "actividades-abiertas", "reservas-vivas"];
        var condiciones = await CondicionesAsync(c);
        Assert.True(condiciones.Estado == HttpStatusCode.OK, condiciones.Texto);
        Assert.False(condiciones.Cuerpo.GetProperty("cumple").GetBoolean());
        Assert.Equal(esperadas, Fallan(condiciones, "condiciones"));

        var cerrar = await CerrarAsync(c, 750m);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-TAL-011"), (cerrar.Estado, cerrar.Codigo));
        Assert.Equal(esperadas, Fallan(cerrar, "detalle"));
        foreach (var (respuesta, propiedad) in new[] { (condiciones, "condiciones"), (cerrar, "detalle") })
        {
            string[] Apunta(string condicion, string campo) =>
                [.. respuesta.Cuerpo.GetProperty(propiedad).EnumerateArray().Single(f => f.GetProperty("condicion").GetString() == condicion).GetProperty(campo).EnumerateArray().Select(i => i.GetString()!)];

            Assert.Equal([c.Refaccion], Apunta("lineas-sin-resolver", "lineas"));
            Assert.Equal([sinTerminar], Apunta("actividades-abiertas", "actividades"));
            Assert.Equal([c.Refaccion], Apunta("reservas-vivas", "lineas"));
        }

        Assert.Equal(0, await e.ContarAsync("ven_documento") + await e.ContarAsync("tal_cierre"));
        Assert.Equal("en_control_calidad", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM tal_orden WHERE id = UUID_TO_BIN('{x.Orden}')"));
        Assert.Equal(reserva, await e.VolcarAsync("inv_reserva"));
    }
}
