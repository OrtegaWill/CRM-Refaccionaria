using Plataforma.Compartido;
using Plataforma.Core.Dominio;
using TimeZoneConverter;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Compartido;

/// <summary>
/// Zona horaria IANA de la sucursal en Linux y en Windows (NFR-COM-02, DEC-085; IT-018). El servidor corre con globalización invariante: en
/// Windows el sistema no resuelve «America/Mexico_City» sin ICU, y esa CI falló en ocho pruebas. La resolución recurre a una tabla incorporada.
/// </summary>
public sealed class ZonasHorariasPruebas
{
    private static readonly DateTimeOffset Diciembre = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    /// <summary>El sistema de un Windows sin ICU: no conoce ningún identificador IANA.</summary>
    private static TimeZoneInfo? WindowsSinIcu(string identificador) => identificador == "UTC" ? TimeZoneInfo.Utc : null;

    [Theory]
    [InlineData("America/Mexico_City", -6)]
    [InlineData("America/Tijuana", -8)]
    [InlineData("Europe/Madrid", 1)]
    public void NFR_COM_02_una_zona_IANA_conocida_se_resuelve_aunque_el_sistema_no_la_conozca(string identificador, int horasDeDiferencia)
    {
        var zona = ZonasHorarias.Buscar(identificador, WindowsSinIcu);

        Assert.NotNull(zona);
        Assert.Equal(TimeSpan.FromHours(horasDeDiferencia), zona.GetUtcOffset(Diciembre));
    }

    [Theory]
    [InlineData("America/Mexico_City")]
    [InlineData("America/Tijuana")]
    [InlineData("Europe/Madrid")]
    [InlineData("UTC")]
    public void NFR_COM_02_con_el_sistema_real_las_mismas_zonas_se_resuelven(string identificador)
    {
        Assert.NotNull(ZonasHorarias.Buscar(identificador));
    }

    [Fact]
    public void NFR_COM_02_la_tabla_incorporada_traduce_IANA_a_la_zona_de_Windows_sin_usar_ICU()
    {
        Assert.Equal("Central Standard Time (Mexico)", TZConvert.IanaToWindows("America/Mexico_City"));
        Assert.Equal("Romance Standard Time", TZConvert.IanaToWindows("Europe/Madrid"));
    }

    [Theory]
    [InlineData("No/Existe")]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("America/Mexico_Ciudad")]
    public void NFR_COM_02_un_identificador_que_no_existe_no_se_resuelve_ni_con_el_sistema_ni_sin_el(string identificador)
    {
        Assert.Null(ZonasHorarias.Buscar(identificador));
        Assert.Null(ZonasHorarias.Buscar(identificador, WindowsSinIcu));
    }

    [Fact]
    public void DEC_085_el_dia_local_de_la_empresa_usa_su_zona_horaria_y_una_desconocida_cae_en_UTC()
    {
        var instante = new DateTimeOffset(2026, 12, 1, 3, 0, 0, TimeSpan.Zero);

        Assert.Equal(new DateOnly(2026, 11, 30), ZonaDelNegocio.DiaLocal(instante, "America/Mexico_City"));
        Assert.Equal(new DateOnly(2026, 12, 1), ZonaDelNegocio.DiaLocal(instante, "UTC"));
        Assert.Equal(new DateOnly(2026, 12, 1), ZonaDelNegocio.DiaLocal(instante, "No/Existe"));
        Assert.Equal(new DateOnly(2026, 12, 1), ZonaDelNegocio.DiaLocal(instante, null));
    }
}
