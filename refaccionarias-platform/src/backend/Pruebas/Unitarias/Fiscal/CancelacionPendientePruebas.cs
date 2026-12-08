using Plataforma.Fiscal.Aplicacion.Cola;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Fiscal;

/// <summary>
/// SPEC-FIS-002 §6.7 (IT-429, FX5): un <c>cancel_pending</c> que no cambia pasa a atención a las <c>fis.alerta_cola_horas</c>, no antes. Literales propios (L4): las horas y las fechas son de la prueba.
/// </summary>
public sealed class CancelacionPendientePruebas
{
    private static readonly DateTimeOffset Solicitada = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0, 12, false)]
    [InlineData(11, 12, false)]
    [InlineData(12, 12, false)]
    [InlineData(13, 12, true)]
    [InlineData(5, 4, true)]
    [InlineData(3, 4, false)]
    public void CP_FIS_129e_la_atencion_llega_solo_al_cumplirse_las_horas_de_alerta(int horasTranscurridas, int horasDeAlerta, bool pideAtencion) =>
        Assert.Equal(pideAtencion, ProcesadorDeCola.CancelacionPendienteAtrasada(Solicitada, Solicitada.AddHours(horasTranscurridas), horasDeAlerta));
}
