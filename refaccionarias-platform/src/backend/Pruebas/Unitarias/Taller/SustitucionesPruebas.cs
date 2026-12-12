using Plataforma.Taller.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Taller;

/// <summary>IT-528 (OC-14; SPEC-TAL-003 §6.1 punto 6, N6): reglas puras de la sustitución. Literales propios (L4).</summary>
public sealed class SustitucionesPruebas
{
    [Theory]
    [InlineData(true, 799.41, 812.37, false, true)] // equivalente y más barata: hereda
    [InlineData(true, 812.37, 812.37, false, true)] // mismo precio: hereda (N6, igual o menor)
    [InlineData(true, 812.38, 812.37, false, false)] // un centavo más cara: no hereda
    [InlineData(false, 101.37, 812.37, false, false)] // no equivalente: no hereda
    [InlineData(true, 799.41, 812.37, true, false)] // VEN pide autorización: no hereda
    public void N6_hereda_solo_la_equivalente_igual_o_mas_barata_sin_autorizacion(bool equivalente, double nuevo, double original, bool requiere, bool hereda) =>
        Assert.Equal(hereda, Sustituciones.Hereda(equivalente, (decimal)nuevo, (decimal)original, requiere));

    [Theory]
    [InlineData("refaccion", "autorizada", true)]
    [InlineData("refaccion", "propuesta", false)]
    [InlineData("refaccion", "rechazada", false)]
    [InlineData("refaccion", "cancelada", false)]
    [InlineData("refaccion", "realizada", false)]
    [InlineData("mano_obra", "autorizada", false)]
    public void Solo_se_sustituye_una_refaccion_autorizada(string tipo, string estado, bool admite) => Assert.Equal(admite, Sustituciones.OriginalSustituible(tipo, estado));

    [Fact]
    public void Aplicar_sin_consumo_y_todo_sustituido_cancela_la_original()
    {
        var a = Sustituciones.Aplicar(autorizada: 2m, consumida: 0m, noRequerida: 0m, cantidad: 2m)!;
        Assert.Equal(new Sustituciones.OriginalAplicada(2m, 0m, true), a);
    }

    [Fact]
    public void Aplicar_con_una_pieza_usada_conserva_el_consumo_y_no_cancela()
    {
        var a = Sustituciones.Aplicar(autorizada: 3m, consumida: 1m, noRequerida: 0m, cantidad: 2m)!;
        Assert.Equal(new Sustituciones.OriginalAplicada(2m, 0m, false), a);
    }

    [Fact]
    public void Aplicar_parcial_deja_lo_pendiente()
    {
        var a = Sustituciones.Aplicar(autorizada: 4.5m, consumida: 0m, noRequerida: 0.25m, cantidad: 1.25m)!;
        Assert.Equal(new Sustituciones.OriginalAplicada(1.5m, 3m, false), a);
    }

    [Theory]
    [InlineData(2, 1, 0, 1.0001)] // más de lo pendiente: excede_pendiente
    [InlineData(2, 2, 0, 1)] // ya entregada completa
    [InlineData(2, 0, 2, 1)] // ya no requerida
    [InlineData(2, 0, 0, 0)]
    public void Aplicar_mas_de_lo_pendiente_no_se_admite(double autorizada, double consumida, double noRequerida, double cantidad) =>
        Assert.Null(Sustituciones.Aplicar((decimal)autorizada, (decimal)consumida, (decimal)noRequerida, (decimal)cantidad));

    [Fact]
    public void El_ajuste_no_baja_de_lo_que_reemplazan_las_sustitutas_vivas()
    {
        Assert.Equal(3.5m, Sustituciones.MinimoNoRequerido([1m, 2.5m]));
        Assert.Equal(0m, Sustituciones.MinimoNoRequerido([]));
    }
}
