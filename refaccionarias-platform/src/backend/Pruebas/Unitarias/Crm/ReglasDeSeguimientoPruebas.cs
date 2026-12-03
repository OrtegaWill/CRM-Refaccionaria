using Plataforma.Crm.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Crm;

/// <summary>SPEC-CRM-001 §6.1 punto 3: el vencimiento de una tarea se deriva de su fecha y del día local, no es un estado.</summary>
public sealed class ReglasDeSeguimientoPruebas
{
    private static readonly DateOnly Hoy = new(2026, 11, 30);

    [Theory]
    [InlineData("2026-11-29", "vencida")]
    [InlineData("2026-11-30", "hoy")]
    [InlineData("2026-12-01", "porVencer")]
    [InlineData("2026-12-02", "aTiempo")]
    public void M6_BR_CRM_vencimiento_de_una_abierta_con_un_dia_de_aviso(string fecha, string esperado) =>
        Assert.Equal(esperado, ReglasDeSeguimiento.Vencimiento("abierta", DateOnly.Parse(fecha, System.Globalization.CultureInfo.InvariantCulture), Hoy, 1));

    [Fact]
    public void una_cerrada_no_tiene_vencimiento_y_con_cero_dias_de_aviso_manana_ya_es_a_tiempo()
    {
        Assert.Null(ReglasDeSeguimiento.Vencimiento("cerrada", Hoy.AddDays(-5), Hoy, 1));
        Assert.Equal("aTiempo", ReglasDeSeguimiento.Vencimiento("abierta", Hoy.AddDays(1), Hoy, 0));
    }

    [Fact]
    public void los_tipos_de_interaccion_son_los_cinco_de_N2() =>
        Assert.Equal(["nota", "llamada", "visita", "mensaje", "queja"], ReglasDeSeguimiento.TiposDeInteraccion);
}
