using Plataforma.Core.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Core;

/// <summary>IT-476 (SPEC-SYN-002 T6): reglas puras de la zona horaria propia de la sucursal. Sin base de datos; zonas y datos ficticios.</summary>
public sealed class ZonaDeSucursalPruebas
{
    private static readonly DateTimeOffset Ahora = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
    private static readonly OrigenDelCambio Origen = new(Guid.Parse("00000000-0000-7000-8000-0000000000a1"), null);

    private static Sucursal Nueva(string? zona = null) => Sucursal.Crear(Guid.NewGuid(), Guid.NewGuid(), "MATRIZ", "Matriz Ficticia", Ahora, Origen, zona).Valor;

    [Fact]
    public void AC_SYN_T6_01_la_zona_efectiva_es_la_propia_y_si_no_hay_la_de_la_empresa()
    {
        Assert.Equal("America/Bogota", Sucursal.ZonaEfectiva("America/Bogota", "America/Mexico_City"));
        Assert.Equal("America/Mexico_City", Sucursal.ZonaEfectiva(null, "America/Mexico_City"));
        Assert.Equal("America/Mexico_City", Sucursal.ZonaEfectiva("  ", "America/Mexico_City"));
    }

    [Fact]
    public void AC_SYN_T6_03_el_alta_guarda_una_zona_iana_y_vacio_es_hereda_y_una_invalida_se_rechaza()
    {
        Assert.Equal("America/Bogota", Nueva("America/Bogota").ZonaHoraria);
        Assert.Null(Nueva().ZonaHoraria);
        Assert.Null(Nueva("   ").ZonaHoraria);

        var invalida = Sucursal.Crear(Guid.NewGuid(), Guid.NewGuid(), "MATRIZ", "Matriz Ficticia", Ahora, Origen, "No/Existe");
        Assert.False(invalida.EsCorrecto);
        Assert.Contains(invalida.Error!.Detalle, d => d.Campo == "zonaHoraria");
    }

    [Fact]
    public void AC_SYN_T6_04_editar_con_zona_la_fija_sube_la_version_y_editar_sin_zona_la_quita()
    {
        var s = Nueva();

        Assert.True(s.Editar(1, "Matriz Ficticia", Ahora, Origen, "America/Bogota").EsCorrecto);
        Assert.Equal("America/Bogota", s.ZonaHoraria);
        Assert.Equal(2, s.Version);

        // Mismo valor: no cambia nada ni la versión.
        Assert.True(s.Editar(2, "Matriz Ficticia", Ahora, Origen, "America/Bogota").EsCorrecto);
        Assert.Equal(2, s.Version);

        // D2: editar sin zona la quita y hereda.
        Assert.True(s.Editar(2, "Matriz Ficticia", Ahora, Origen).EsCorrecto);
        Assert.Null(s.ZonaHoraria);
        Assert.Equal(3, s.Version);

        Assert.False(s.Editar(3, "Matriz Ficticia", Ahora, Origen, "No/Existe").EsCorrecto);
        Assert.Null(s.ZonaHoraria);
    }
}
