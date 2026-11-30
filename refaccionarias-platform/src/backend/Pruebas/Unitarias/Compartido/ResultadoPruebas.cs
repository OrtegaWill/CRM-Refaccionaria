using Plataforma.Compartido;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Compartido;

public class ResultadoPruebas
{
    [Fact]
    public void Un_resultado_correcto_trae_valor_y_ningun_error()
    {
        var resultado = Resultado.Correcto(42);
        Assert.True(resultado.EsCorrecto);
        Assert.Equal(42, resultado.Valor);
        Assert.Null(resultado.Error);
    }

    [Fact]
    public void Un_resultado_fallido_trae_el_codigo_de_la_regla()
    {
        var resultado = Resultado.Fallo<int>(new ErrorRegla("BR-CORE-001", "Falta la empresa."));
        Assert.False(resultado.EsCorrecto);
        Assert.Equal("BR-CORE-001", resultado.Error!.Codigo);
        Assert.Empty(resultado.Error.Detalle);
    }

    [Fact]
    public void Leer_el_valor_de_un_resultado_fallido_lanza_excepcion()
    {
        var resultado = Resultado.Fallo<int>(new ErrorRegla("BR-CORE-001", "x"));
        Assert.Throws<InvalidOperationException>(() => resultado.Valor);
    }

    [Fact]
    public void Un_error_exige_codigo_y_mensaje()
    {
        Assert.Throws<ArgumentException>(() => new ErrorRegla("", "mensaje"));
        Assert.Throws<ArgumentException>(() => new ErrorRegla("BR-X", " "));
    }

    [Fact]
    public void El_resultado_sin_valor_distingue_exito_y_fallo()
    {
        Assert.True(Resultado.Correcto().EsCorrecto);
        Assert.False(Resultado.Fallo(new ErrorRegla("BR-X-001", "m")).EsCorrecto);
    }
}
