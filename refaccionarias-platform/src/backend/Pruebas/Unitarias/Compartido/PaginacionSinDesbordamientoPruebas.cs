using Xunit;
using DeCompartido = Plataforma.Compartido.Rutas.ParametrosDePagina;
using DeCore = Plataforma.Core.Aplicacion.ParametrosDePagina;
using DeSincronizacion = Plataforma.Sincronizacion.Aplicacion.ParametrosDePagina;

namespace Plataforma.Pruebas.Unitarias.Compartido;

/// <summary>IT-1170 (PS-46): el desplazamiento de una página no desborda <c>int</c> ni da la vuelta a un valor válido, en los tres registros de paginación.</summary>
public sealed class PaginacionSinDesbordamientoPruebas
{
    public static TheoryData<int, int, int> Casos => new()
    {
        { 1, 50, 0 },
        { 3, 50, 100 },
        { 2147483647, 200, 2147483647 },
        { 33554433, 128, 2147483647 },
        { 21474838, 200, 2147483647 },
    };

    [Theory]
    [MemberData(nameof(Casos))]
    public void IT1170_Compartido_topa_el_desplazamiento(int pagina, int tamano, int saltar) =>
        Assert.Equal(saltar, DeCompartido.Normalizar(pagina, tamano).Saltar);

    [Theory]
    [MemberData(nameof(Casos))]
    public void IT1170_Core_topa_el_desplazamiento(int pagina, int tamano, int saltar) =>
        Assert.Equal(saltar, DeCore.Normalizar(pagina, tamano).Saltar);

    [Theory]
    [MemberData(nameof(Casos))]
    public void IT1170_Sincronizacion_topa_el_desplazamiento(int pagina, int tamano, int saltar) =>
        Assert.Equal(saltar, DeSincronizacion.Normalizar(pagina, tamano).Saltar);
}
