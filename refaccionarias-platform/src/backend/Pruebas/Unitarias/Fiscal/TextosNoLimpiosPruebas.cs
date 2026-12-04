using Plataforma.Fiscal.Dominio.Armado;
using Plataforma.Fiscal.Dominio.Validacion;
using Xunit;
using static Plataforma.Pruebas.Unitarias.Fiscal.DatosDePrueba;

namespace Plataforma.Pruebas.Unitarias.Fiscal;

/// <summary>IT-071, 5m (SPEC-FIS-001 §6.1 punto 9): la comparación «texto no limpio» de TextosDelComprobante.Validar, por la vía pública del validador.</summary>
public sealed class TextosNoLimpiosPruebas
{
    private const string NoLimpio = "no está limpio";

    private static ResultadoDeArmado Armar() => ArmadorDeIngreso.Armar(Encabezado(), [Linea(1m, 100m, 0m, Tasa(Iva, 16m, 16m))], 116m, false, 2);

    [Theory]
    [InlineData("Serie", "A\u0001B")]
    [InlineData("Folio", "12\u00003")]
    public void BR_FIS_001_una_serie_o_un_folio_que_cambia_al_limpiarse_es_texto_no_limpio(string campo, string hostil)
    {
        var r = Armar();
        Assert.Null(r.Error);
        var e = r.Comprobante!.Encabezado;
        var malo = r.Comprobante with { Encabezado = campo == "Serie" ? e with { Serie = hostil } : e with { Folio = hostil } };

        var errores = ValidadorDeComprobante.Validar(malo, 116m);

        Assert.Contains(errores, x => x.Mensaje.Contains(NoLimpio, StringComparison.Ordinal));
    }

    [Fact]
    public void BR_FIS_001_una_serie_y_un_folio_ya_limpios_no_dan_texto_no_limpio()
    {
        var r = Armar();
        Assert.Null(r.Error);

        var errores = ValidadorDeComprobante.Validar(r.Comprobante!, 116m);

        Assert.DoesNotContain(errores, x => x.Mensaje.Contains(NoLimpio, StringComparison.Ordinal));
    }
}
