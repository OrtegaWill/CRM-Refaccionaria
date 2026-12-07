using System.Diagnostics;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-411, criterio 12 (SPEC-SYN-002 §12): 120 000 eventos ficticios de la bandeja de una sucursal llegan al central sin error, en orden y una sola
/// vez. El tiempo se reporta en la salida de la prueba, sin meta: la especificación no la da. Va en su propia clase para correrla sola.
/// </summary>
public sealed class VolumenDeEnvioPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const int Eventos = 120_000;

    [Fact(Timeout = 540_000)]
    public async Task IT411_12_ciento_veinte_mil_eventos_se_reciben_sin_error()
    {
        await using var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await e.EventosAsync(1, Eventos);
        var reloj = Stopwatch.StartNew();

        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());

        reloj.Stop();
        salida.WriteLine($"IT-411 criterio 12: {Eventos} eventos en {e.Red.Lotes.Count} lotes, {reloj.Elapsed.TotalSeconds:0.0} s ({Eventos / reloj.Elapsed.TotalSeconds:0} eventos/s).");
        Assert.All(e.Red.Lotes, l => Assert.Equal(200, l.Estado));
        Assert.Equal(Eventos, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_entrada"));
        Assert.Equal(Eventos, await e.EnCentralAsync("SELECT MAX(secuencia) FROM syn_bandeja_entrada"));
        Assert.Equal(Eventos, await e.EnSucursalAsync("SELECT recibido_hasta FROM syn_enlace WHERE vigente = 1"));
        Assert.Equal(0, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_bandeja_salida WHERE estado = 'pendiente'"));
    }
}
