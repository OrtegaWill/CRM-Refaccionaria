using Plataforma.Ventas.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>IT-052 (SPEC-VEN-002): el PDF de la cotización dice el impuesto y su tasa una sola vez.</summary>
public sealed class EtiquetaDeImpuestoPruebas
{
    [Theory(Timeout = 10_000)]
    [InlineData("IVA 16 %", 16, "IVA 16 %")]
    [InlineData("IVA", 16, "IVA 16 %")]
    [InlineData("IVA 8%", 8, "IVA 8%")]
    [InlineData("IEPS 8.5 %", 8.5, "IEPS 8.5 %")]
    [InlineData("Impuesto 116 %", 16, "Impuesto 116 % 16 %")]
    public async Task AC_IT052_la_etiqueta_del_impuesto_lleva_la_tasa_una_sola_vez(string nombre, decimal tasa, string esperado)
    {
        Assert.Equal(esperado, await Task.FromResult(GeneradorDePdfDeCotizacion.EtiquetaDeImpuesto(nombre, tasa)));
    }
}
