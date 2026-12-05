using Plataforma.Compras.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Modulos;

/// <summary>C-02 (DEC-213): el exceso de una recepción cuando lo dañado entra a inventario.</summary>
public sealed class ReglasDeCompraPruebas
{
    [Theory]
    [InlineData(10, 0, 0, 8, 2, 0)]
    [InlineData(10, 0, 0, 8, 3, 1)]
    [InlineData(10, 0, 0, 0, 1000, 990)]
    [InlineData(10, 0, 8, 0, 4, 2)]
    [InlineData(10, 8, 2, 2, 0, 0)]
    [InlineData(10, 0, 12, 10, 0, 0)]
    [InlineData(10, 0, 12, 0, 1, 3)]
    [InlineData(10, 12, 0, 0, 1, 3)]
    [InlineData(10, 6, 0, 6, 0, 2)]
    [InlineData(10, 5, 9, 3, 4, 3)]
    public void C_02_BR_COM_002_exceso_con_danados_en_inventario(int comprada, int buenasPrevias, int danadasPrevias, int buenas, int danadas, int esperado) =>
        Assert.Equal(esperado, ReglasDeCompra.ExcesoConDanadosEnInventario(comprada, buenasPrevias, danadasPrevias, buenas, danadas));
}
