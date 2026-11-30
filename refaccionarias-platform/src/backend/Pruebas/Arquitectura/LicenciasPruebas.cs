using Plataforma.Pruebas.Arquitectura.Reglas;
using Xunit;

namespace Plataforma.Pruebas.Arquitectura;

/// <summary>DEC-062: sin paquetes GPL, directos ni transitivos.</summary>
public sealed class LicenciasPruebas
{
    [Theory]
    [InlineData("GPL-2.0-only WITH Universal-FOSS-exception-1.0", true)]
    [InlineData("GPL-3.0-or-later", true)]
    [InlineData("LGPL-2.1-only", true)]
    [InlineData("AGPL-3.0-only", true)]
    [InlineData("url:https://www.gnu.org/licenses/old-licenses/gpl-2.0.html", true)]
    [InlineData("MIT", false)]
    [InlineData("Apache-2.0", false)]
    [InlineData("MIT OR Apache-2.0", false)]
    public void Reconoce_las_licencias_de_la_familia_GPL(string licencia, bool esperado)
    {
        Assert.Equal(esperado, LicenciasDePaquetes.EsCopyleftFuerte(licencia));
    }

    [Fact]
    public void Ningun_paquete_de_la_solucion_tiene_licencia_GPL()
    {
        var backend = Path.Combine(ReglasArquitectura.RaizDePlataforma(), "src", "backend");
        var paquetes = LicenciasDePaquetes.Listar(backend);

        Assert.True(paquetes.Count > 20, "No se leyeron los paquetes: ¿falta restaurar?");
        Assert.DoesNotContain(paquetes, p => p.Licencia == "nuspec-no-encontrado");
        var gpl = paquetes.Where(p => LicenciasDePaquetes.EsCopyleftFuerte(p.Licencia)).Select(p => $"{p.Nombre} {p.Version} ({p.Licencia})");
        Assert.True(!gpl.Any(), "Paquetes con licencia GPL: " + string.Join(", ", gpl));
    }

    [Fact]
    public void La_lista_incluye_el_proveedor_de_mysql_y_el_conector_con_licencia_MIT()
    {
        var backend = Path.Combine(ReglasArquitectura.RaizDePlataforma(), "src", "backend");
        var paquetes = LicenciasDePaquetes.Listar(backend);
        Assert.Equal("MIT", paquetes.Single(p => p.Nombre == "Microting.EntityFrameworkCore.MySql").Licencia);
        Assert.Equal("MIT", paquetes.Single(p => p.Nombre == "MySqlConnector").Licencia);
        Assert.DoesNotContain(paquetes, p => p.Nombre is "MySql.Data" or "MySql.EntityFrameworkCore" or "Pomelo.EntityFrameworkCore.MySql");
    }
}
