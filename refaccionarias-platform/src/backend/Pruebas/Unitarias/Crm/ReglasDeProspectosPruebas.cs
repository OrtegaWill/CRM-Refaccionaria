using Plataforma.Compartido;
using Plataforma.Crm.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Crm;

/// <summary>SPEC-CRM-002 §4 (IT-425): los datos comerciales del prospecto son texto libre opcional con largo máximo; los códigos de error son los del contrato.</summary>
public sealed class ReglasDeProspectosPruebas
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AC_CRM_04_un_texto_vacio_es_sin_dato_y_no_es_error(string? valor)
    {
        var errores = new List<DetalleError>();
        Assert.Null(ReglasDeProspectos.TextoOpcional("origen", valor, 80, errores));
        Assert.Empty(errores);
    }

    [Fact]
    public void AC_CRM_04_recorta_y_rechaza_lo_que_pasa_del_maximo()
    {
        var errores = new List<DetalleError>();
        Assert.Equal("Mostrador", ReglasDeProspectos.TextoOpcional("origen", "  Mostrador ", 80, errores));
        Assert.Empty(errores);
        _ = ReglasDeProspectos.TextoOpcional("origen", new string('x', 81), 80, errores);
        Assert.Equal("origen", Assert.Single(errores).Campo);
    }

    [Fact]
    public void BR_CRM_001_y_BR_TER_001_los_codigos_de_error_son_los_del_contrato()
    {
        Assert.Equal("crm.prospecto.ya_es_cliente", ErroresCrm.ProspectoYaEsCliente().Codigo);
        var duplicado = ErroresCrm.ProspectoPosibleDuplicado(Guid.Parse("00000000-0000-0000-0000-000000000001"));
        Assert.Equal("crm.prospecto.posible_duplicado", duplicado.Codigo);
        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-000000000001"), duplicado.Datos!["existente"]);
    }
}
