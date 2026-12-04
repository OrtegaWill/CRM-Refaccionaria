using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Transversales;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// SPEC-CORE-002 §8, CP-CORE-56 (IT-147): la falla de una tarea programada queda registrada y el administrador la ve junto al estado del
/// respaldo mientras la última ejecución de la tarea siga fallando.
/// </summary>
public sealed class FallasDeTareasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/core/respaldos/estado";

    [Fact(Timeout = 120_000)]
    public async Task CP_CORE_56_el_estado_trae_la_ultima_falla_de_cada_tarea_que_sigue_fallando()
    {
        using var e = await EscenarioTransversal.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (_, _, token) = await e.AdminCore002Async();
        var inicio = e.Reloj.Ahora;

        Assert.Equal(0, (await e.ObtenerAsync(Ruta, token)).Cuerpo.GetProperty("tareasFallidas").GetArrayLength());

        async Task Registrar(string tarea, bool correcta, string detalle, int minuto) => await e.EnOperacionAsync(async s =>
        {
            await s.GetRequiredService<ITareasProgramadas>().RegistrarAsync(tarea, correcta, detalle, inicio.AddMinutes(minuto), inicio.AddMinutes(minuto), CancellationToken.None);
            return 0;
        });

        await Registrar("prueba.recuperada", false, "vieja", 1);
        await Registrar("prueba.recuperada", true, "ok", 2);
        await Registrar("prueba.rota", true, "ok", 1);
        await Registrar("prueba.rota", false, "primera", 2);
        await Registrar("prueba.rota", false, "ultima", 3);
        await Registrar("prueba.otra", false, "unica", 4);
        await Registrar("respaldo", false, "disco lleno", 5);

        var fallas = (await e.ObtenerAsync(Ruta, token)).Cuerpo.GetProperty("tareasFallidas").EnumerateArray().ToList();

        Assert.Equal(["prueba.otra", "prueba.rota"], fallas.Select(f => f.GetProperty("tarea").GetString()));
        Assert.Equal("ultima", fallas[1].GetProperty("detalle").GetString());
        Assert.Equal(inicio.AddMinutes(3), fallas[1].GetProperty("falloEn").GetDateTimeOffset());
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_CORE_56_una_cancelacion_que_no_pidio_el_servidor_se_registra_como_falla()
    {
        using var e = await EscenarioTransversal.CrearAsync(MySql, RutaDeMigracionesDelProducto);

        var resultado = await e.EnOperacionAsync(s => s.GetRequiredService<ITareasProgramadas>()
            .EjecutarAsync("prueba.vencida", _ => throw new TaskCanceledException("tiempo agotado"), CancellationToken.None));

        Assert.False(resultado);
        Assert.Equal(1, await e.ContarAsync("core_tarea_ejecucion", "tarea = 'prueba.vencida' AND resultado = 'fallido' AND detalle = 'TaskCanceledException'"));

        using var detener = new CancellationTokenSource();
        await detener.CancelAsync();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => e.EnOperacionAsync(s => s.GetRequiredService<ITareasProgramadas>()
            .EjecutarAsync("prueba.detenida", ct => Task.FromCanceled<string?>(ct), detener.Token)));
        Assert.Equal(0, await e.ContarAsync("core_tarea_ejecucion", "tarea = 'prueba.detenida'"));
    }
}
