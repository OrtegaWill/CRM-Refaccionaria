using MySqlConnector;
using Plataforma.Compartido.Configuracion;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Configuracion;

/// <summary>El formato del identificador lo impone el código (ADR-014 D3). Criterio 7 de IT-003.</summary>
public class CadenaConexionPlataformaPruebas
{
    private const string Base = "Server=127.0.0.1;Port=3307;Database=plataforma;User=usuario;Password=x";

    [Fact]
    public void AC_IT003_7_agrega_Binary16_si_la_cadena_no_trae_formato()
    {
        var resultado = new MySqlConnectionStringBuilder(CadenaConexionPlataforma.Normalizar(Base));
        Assert.Equal(MySqlGuidFormat.Binary16, resultado.GuidFormat);
    }

    [Fact]
    public void AC_IT003_7_conserva_el_resto_de_la_cadena()
    {
        var original = new MySqlConnectionStringBuilder(Base);
        var resultado = new MySqlConnectionStringBuilder(CadenaConexionPlataforma.Normalizar(Base));
        Assert.Equal(original.Server, resultado.Server);
        Assert.Equal(original.Port, resultado.Port);
        Assert.Equal(original.Database, resultado.Database);
        Assert.Equal(original.UserID, resultado.UserID);
        Assert.Equal(original.Password, resultado.Password);
    }

    [Fact]
    public void AC_IT003_7_acepta_Binary16_explicito_y_es_idempotente()
    {
        var una = CadenaConexionPlataforma.Normalizar(Base + ";GuidFormat=Binary16");
        Assert.Equal(una, CadenaConexionPlataforma.Normalizar(una));
    }

    [Theory]
    [InlineData("GuidFormat=Char36")]
    [InlineData("GuidFormat=Char32")]
    [InlineData("GuidFormat=LittleEndianBinary16")]
    [InlineData("GuidFormat=Default")]
    [InlineData("GuidFormat=None")]
    [InlineData("OldGuids=true")]
    public void AC_IT003_7_rechaza_otro_formato_y_el_mensaje_nombra_la_opcion(string opcion)
    {
        var ex = Assert.Throws<CadenaConexionInvalidaException>(() => CadenaConexionPlataforma.Normalizar(Base + ";" + opcion));
        Assert.Contains("GuidFormat", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Password", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Una_cadena_vacia_se_devuelve_vacia(string? cadena)
    {
        Assert.Equal(string.Empty, CadenaConexionPlataforma.Normalizar(cadena));
    }
}
