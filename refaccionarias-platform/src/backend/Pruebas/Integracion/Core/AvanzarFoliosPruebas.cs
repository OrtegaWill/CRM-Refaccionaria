using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Transversales;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// IT-831 (SPEC-SYN-002 §8.9, DEC-304, BR-CORE-006): <c>IFolios.AvanzarHastaAsync</c> deja <c>siguiente = max(siguiente, usado + 1)</c>, es idempotente, nunca retrocede
/// la serie y escribe en la transacción de la operación. Las dos llamadas concurrentes salen juntas desde una barrera; el perdedor de un bloqueo mutuo de MySQL puede
/// recibir <c>core.operacion.reintentable</c> (respuesta válida) y el estado final es el exacto. Datos ficticios; códigos con literales propios (L4).
/// </summary>
public sealed class AvanzarFoliosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Reintentable = "core.operacion.reintentable";

    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private async Task<EscenarioDeSesion> EscenarioAsync(long siguiente = 1)
    {
        var e = await EscenarioTransversal.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var (_, _, admin) = await e.AdminCore002Async();
        var serie = await e.PublicarAsync("/api/v1/core/series", admin, new { tipoDocumento = ModuloTransversalesPrueba.TipoDeFolio, prefijo = "AV-", siguiente, longitud = 6 });
        Assert.Equal(HttpStatusCode.Created, serie.Estado);
        return e;
    }

    private static Task<long> SiguienteAsync(EscenarioDeSesion e) =>
        e.ConsultarEscalarAsync<long>($"SELECT siguiente FROM core_serie_folio WHERE tipo_documento = '{ModuloTransversalesPrueba.TipoDeFolio}'");

    /// <summary>Avanza la serie dentro de una transacción de operación; con <paramref name="revertir"/> la operación termina en fallo y se revierte.</summary>
    private static Task<Resultado<long>> AvanzarAsync(EscenarioDeSesion e, long usado, bool revertir = false, string tipo = ModuloTransversalesPrueba.TipoDeFolio) =>
        e.EnOperacionAsync(s =>
        {
            var operacion = s.GetRequiredService<IConexionOperacion>();
            var folios = s.GetRequiredService<IFolios>();
            return operacion.EjecutarAsync(
                async ct =>
                {
                    var r = await folios.AvanzarHastaAsync(EscenarioDeSesion.SucursalId, tipo, usado, ct);
                    return revertir ? Resultado.Fallo<long>(new ErrorRegla("prueba.revertir", "Se revierte a propósito.")) : r;
                },
                CancellationToken.None);
        });

    private static async Task<T[]> JuntasAsync<T>(params Func<Task<T>>[] operaciones)
    {
        var barrera = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tareas = operaciones.Select(o => Task.Run(async () =>
        {
            await barrera.Task;
            return await o();
        })).ToArray();
        barrera.SetResult();
        return await Task.WhenAll(tareas).WaitAsync(TimeSpan.FromSeconds(60));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_006_avanzar_hasta_el_usado_deja_siguiente_en_usado_mas_uno_y_el_folio_que_sigue_lo_respeta()
    {
        using var e = await EscenarioAsync();
        var r = await AvanzarAsync(e, 40);
        Assert.True(r.EsCorrecto, r.Error?.Codigo);
        Assert.Equal(41L, r.Valor);
        Assert.Equal(41L, await SiguienteAsync(e));
        var siguiente = await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            ct => s.GetRequiredService<IFolios>().SiguienteAsync(EscenarioDeSesion.SucursalId, ModuloTransversalesPrueba.TipoDeFolio, ct), CancellationToken.None));
        Assert.Equal("AV-000041", siguiente.Valor.Texto);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_006_avanzar_a_un_numero_menor_no_retrocede_la_serie()
    {
        using var e = await EscenarioAsync(100);
        var r = await AvanzarAsync(e, 10);
        Assert.True(r.EsCorrecto, r.Error?.Codigo);
        Assert.Equal(100L, r.Valor);
        Assert.Equal(100L, await SiguienteAsync(e));
        var igual = await AvanzarAsync(e, 99);
        Assert.Equal(100L, igual.Valor);
        Assert.Equal(100L, await SiguienteAsync(e));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_006_repetir_la_misma_llamada_no_cambia_nada()
    {
        using var e = await EscenarioAsync();
        for (var i = 0; i < 3; i++)
        {
            var r = await AvanzarAsync(e, 40);
            Assert.True(r.EsCorrecto, r.Error?.Codigo);
            Assert.Equal(41L, r.Valor);
            Assert.Equal(41L, await SiguienteAsync(e));
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_006_si_la_operacion_se_revierte_la_serie_no_avanza()
    {
        using var e = await EscenarioAsync();
        Resultado<long>? r = null;
        var excepcion = await Record.ExceptionAsync(async () => r = await AvanzarAsync(e, 40, revertir: true));
        Assert.Null(excepcion);
        Assert.Equal("prueba.revertir", r?.Error?.Codigo);
        Assert.Equal(1L, await SiguienteAsync(e));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_006_sin_transaccion_o_sin_serie_no_avanza_nada()
    {
        using var e = await EscenarioAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            e.EnOperacionAsync(s => s.GetRequiredService<IFolios>().AvanzarHastaAsync(EscenarioDeSesion.SucursalId, ModuloTransversalesPrueba.TipoDeFolio, 40, CancellationToken.None)));
        Assert.Equal(1L, await SiguienteAsync(e));

        var inexistente = await AvanzarAsync(e, 40, tipo: "pruebat-sin-serie");
        Assert.False(inexistente.EsCorrecto);
        Assert.Equal(1L, await SiguienteAsync(e));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_006_dos_llamadas_a_la_vez_con_numeros_distintos_dejan_el_maximo()
    {
        using var e = await EscenarioAsync();
        long baseDeVuelta = 0;
        for (var vuelta = 0; vuelta < 5; vuelta++)
        {
            long menor = baseDeVuelta + 10, mayor = baseDeVuelta + 50;
            var r = await JuntasAsync(() => AvanzarAsync(e, menor), () => AvanzarAsync(e, mayor));
            Assert.All(r, x => Assert.True(x.EsCorrecto || x.Error?.Codigo == Reintentable, x.Error?.Codigo));
            if (r.Any(x => !x.EsCorrecto))
            {
                // La víctima del bloqueo no dejó efecto alguno: se repite y el estado final es el mismo.
                foreach (var numero in new[] { menor, mayor })
                {
                    var otra = await AvanzarAsync(e, numero);
                    Assert.True(otra.EsCorrecto, otra.Error?.Codigo);
                }
            }

            Assert.Equal(mayor + 1, await SiguienteAsync(e));
            baseDeVuelta = mayor + 1;
        }
    }
}
