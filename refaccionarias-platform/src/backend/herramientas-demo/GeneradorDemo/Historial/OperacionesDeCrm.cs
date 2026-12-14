namespace Plataforma.Herramientas.GeneradorDemo.Historial;

/// <summary>
/// CRM del vendedor (SPEC-DEMO-001 §4: 20 prospectos, 15 oportunidades, tareas e interacciones). Los prospectos llevan teléfonos ficticios que
/// no son números marcables; las oportunidades, tareas e interacciones son de clientes DEMO con crédito.
/// </summary>
public static class OperacionesDeCrm
{
    /// <summary>El nombre inventado del prospecto del día (IT-588).</summary>
    public static string Prospecto(int dia)
    {
        var nombres = DatosDeLaDemo.Actual.ListaDeTerceros("prospectos");
        return nombres[dia % nombres.Length] + (dia >= nombres.Length ? " " + ((dia / nombres.Length) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty);
    }

    public static async Task DelDiaAsync(Jornada j)
    {
        var e = j.E;
        var vendedor = e.Personal["demo.vendedor"];
        var p = $"his.{j.Dia:D3}.crm";
        if (j.Dia < 20)
        {
            j.C.Contar("historial.prospectos");
            if (j.Actuar)
            {
                await Personal.PostAsync(j.C, vendedor, p + ".prospecto", "/crm/prospectos", new
                {
                    nombre = Prospecto(j.Dia),
                    telefono = $"0000009{j.Dia + 1:D3}",
                    interes = DatosDeLaDemo.Actual.Lista("crm.interes")[j.Dia % DatosDeLaDemo.Actual.Lista("crm.interes").Length],
                });
            }
        }

        if (e.ClientesConCredito.Count == 0)
        {
            return;
        }

        var cliente = e.ClientesConCredito[j.Dia % e.ClientesConCredito.Count];
        j.C.Contar("historial.tareas");
        if (j.Dia % 2 == 1)
        {
            j.C.Contar("historial.interacciones");
        }

        if (j.Dia % 5 == 0)
        {
            j.C.Contar("historial.oportunidades");
        }

        if (!j.Actuar)
        {
            return;
        }

        var tarea = await Personal.PostAsync(j.C, vendedor, p + ".tarea", "/crm/tareas", new { terceroId = cliente, asunto = DatosDeLaDemo.Actual.Texto("crm.tarea"), fechaCompromiso = Historia.F(j.Fecha.AddDays(2)) });
        if (j.Dia % 2 == 0)
        {
            await Personal.PostAsync(j.C, vendedor, p + ".tarea.cerrar", $"/crm/tareas/{tarea.Id}/cerrar", new { resultado = DatosDeLaDemo.Actual.Texto("crm.tareaCerrada"), version = tarea.Cuerpo!.Value.Version() });
        }
        else
        {
            await Personal.PostAsync(j.C, vendedor, p + ".interaccion", "/crm/interacciones", new { terceroId = cliente, tipo = "llamada", resumen = DatosDeLaDemo.Actual.Texto("crm.interaccion") });
        }

        if (j.Dia % 5 != 0)
        {
            return;
        }

        var o = await Personal.PostAsync(j.C, vendedor, p + ".oportunidad", "/crm/oportunidades", new
        {
            terceroId = cliente,
            titulo = $"{DatosDeLaDemo.Actual.Lista("crm.oportunidad")[(j.Dia / 5) % DatosDeLaDemo.Actual.Lista("crm.oportunidad").Length]} {(j.Dia / 5) + 1:D2}",
            montoEstimado = 5000m + (100m * j.Dia),
            moneda = "MXN",
            fechaEsperada = Historia.F(j.Fecha.AddDays(30)),
        });
        var id = o.Id;
        o = await Personal.PostAsync(j.C, vendedor, p + ".oportunidad.avanzar", $"/crm/oportunidades/{id}/avanzar", new { etapaId = e.Etapas[MaestrosDeOperacion.Etapa(1)], version = o.Cuerpo!.Value.Version() });
        switch (j.Dia / 5 % 3)
        {
            case 1:
                await Personal.PostAsync(j.C, vendedor, p + ".oportunidad.ganar", $"/crm/oportunidades/{id}/ganar", new { version = o.Cuerpo!.Value.Version() });
                break;
            case 2:
                await Personal.PostAsync(j.C, vendedor, p + ".oportunidad.perder", $"/crm/oportunidades/{id}/perder", new { motivoId = e.MotivoPorTipo["crm.oportunidad.perdida"], version = o.Cuerpo!.Value.Version() });
                break;
        }
    }
}
