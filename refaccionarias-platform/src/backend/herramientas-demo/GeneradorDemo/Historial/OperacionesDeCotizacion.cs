using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Aplicacion;

namespace Plataforma.Herramientas.GeneradorDemo.Historial;

/// <summary>
/// IT-595 (DEC-270, SPEC-VEN-002 §5.1): cotizaciones de mostrador. Cada día, tras la venta 4, el vendedor cotiza dos piezas con existencia a un
/// cliente con crédito. Los días <c>día % 5 = 2</c> se convierte en venta de contado en la caja 2, que ese día opera el gerente (<c>POST /pos/ventas</c> con
/// <c>cotizacionId</c>; el efectivo suma al turno); los días <c>día % 4 = 3</c> se marca perdida con motivo y las demás quedan abiertas: vigentes o, pasada su vigencia,
/// vencidas. El vencimiento lo hace la tarea diaria del servidor (apagada en la generación): al abrir cada día se corre su mismo servicio en
/// proceso con el reloj sustituido, como lo haría la tarea esa madrugada.
/// </summary>
public static class OperacionesDeCotizacion
{
    /// <summary>Vigencia de las cotizaciones de la demo (parámetro <c>ven.cotizacion_vigencia_dias</c>): las del primer día vencen en el día 6.</summary>
    public const string VigenciaDias = "5";

    /// <summary>La vuelta de la tarea <c>ven.cotizaciones.vencer</c>, registrada en <c>core_tarea_ejecucion</c> igual que en producción.</summary>
    public static async Task VencerAsync(Jornada j)
    {
        if (!j.Actuar)
        {
            return;
        }

        await using var alcance = j.C.Servicios.CreateAsyncScope();
        var tareas = alcance.ServiceProvider.GetRequiredService<ITareasProgramadas>();
        var vencer = alcance.ServiceProvider.GetRequiredService<VencerCotizaciones>();
        _ = await tareas.EjecutarAsync(VencerCotizaciones.Tarea, async ct => $"{await vencer.EjecutarAsync(ct)} cotizaciones vencidas", CancellationToken.None);
    }

    public static async Task DelDiaAsync(Jornada j)
    {
        var e = j.E;
        var piezas = e.Activos.Where(x => e.De(x.Id, e.Piso) >= 2m).ToList();
        if (e.ClientesConCredito.Count == 0 || piezas.Count < 2)
        {
            return;
        }

        // 1 convertida, 2 perdida, 0 abierta. Solo quien tiene ven.cotizacion.consultar_todas alcanza la cotización de otro vendedor (SPEC-VEN-002 §9):
        // el cajero no, así que se convierte en la caja 2 los días que la opera el gerente.
        var perfil = j.Dia % 5 == 2 ? 1 : j.Dia % 4 == 3 ? 2 : 0;
        var p = $"his.{j.Dia:D3}.cotizacion";
        var cliente = e.ClientesConCredito[(j.Dia + 1) % e.ClientesConCredito.Count];
        var primera = (j.Dia * 7) % piezas.Count;
        var elegidas = new[] { piezas[primera], piezas[(primera + 1 + (j.Dia % (piezas.Count - 1))) % piezas.Count] }.DistinctBy(x => x.Id).ToList();
        var lineas = elegidas.Select((x, i) => (LineaId: j.Id($"{p}.l{i}"), ConceptoId: x.Id, Cantidad: 1m)).ToList();
        j.C.Contar(perfil switch { 1 => "historial.cotizaciones_convertidas", 2 => "historial.cotizaciones_perdidas", _ => "historial.cotizaciones_abiertas" });
        var c1 = j.Turnos[1];
        if (perfil == 1)
        {
            foreach (var l in lineas)
            {
                e.Mover(l.ConceptoId, e.Piso, -l.Cantidad);
            }
        }

        if (!j.Actuar)
        {
            return;
        }

        var vendedor = e.Personal["demo.vendedor"];
        var cotizacionId = j.Id(p);
        var cuerpoLineas = lineas.Select(l => new { lineaId = l.LineaId, conceptoId = l.ConceptoId, cantidad = l.Cantidad }).ToList();
        var calculo = await j.C.Api.EnviarAsync(
            HttpMethod.Post, p + ".calcular", "/ven/precios/calcular", new { clienteId = cliente, lineas = cuerpoLineas, incluirExistencia = false }, await Personal.SesionAsync(j.C, vendedor, p));
        var esperado = Historia.Numero(calculo.Cuerpo, "totales", "total") is var t && t > 0 ? t : Historia.Numero(calculo.Cuerpo, "total");
        var creada = await Personal.PostAsync(j.C, vendedor, p, "/ven/cotizaciones", new
        {
            cotizacionId,
            clienteId = cliente,
            lineas = cuerpoLineas,
            totalEsperado = esperado,
            observaciones = DatosDeLaDemo.Actual.Texto("textos.cotizacion"),
        });
        var total = Historia.Numero(creada.Cuerpo, "total") is var g && g > 0 ? g : esperado;
        switch (perfil)
        {
            case 1:
                var efectivo = Math.Ceiling(total / 10m) * 10m;
                c1.Efectivo += total;
                await Personal.PostAsync(j.C, c1.Persona, p + ".venta", "/pos/ventas", new
                {
                    documentoId = j.Id(p + ".venta"),
                    clienteId = cliente,
                    cotizacionId,
                    lineas = lineas.Select((l, i) => new { lineaId = j.Id($"{p}.venta.l{i}"), conceptoId = l.ConceptoId, cantidad = l.Cantidad, cotizacionLineaId = l.LineaId }).ToList(),
                    totalEsperado = total,
                    pagos = new[] { new { pagoId = j.Id(p + ".venta.p"), formaPagoId = "efectivo", importe = efectivo } },
                });
                break;
            case 2 when e.MotivoPorTipo.TryGetValue("perdidaCotizacion", out var motivo):
                await Personal.PostAsync(j.C, vendedor, p + ".perder", $"/ven/cotizaciones/{cotizacionId}/perder", new
                {
                    motivoId = motivo,
                    comentario = DatosDeLaDemo.Actual.Texto("textos.cotizacionPerdida"),
                    version = creada.Cuerpo!.Value.Version(),
                });
                break;
        }
    }
}
