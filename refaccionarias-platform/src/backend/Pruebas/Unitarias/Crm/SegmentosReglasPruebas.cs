using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Crm.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Crm;

/// <summary>SPEC-CRM-002 §6 punto 6 y §7 (IT-437): el esquema versionado de criterios de segmento. Literales propios (L4).</summary>
public sealed class SegmentosReglasPruebas
{
    private static (CriteriosDeSegmento? Criterios, List<DetalleError> Errores) Validar(string json)
    {
        var errores = new List<DetalleError>();
        return (ReglasDeSegmentos.Validar(JsonDocument.Parse(json).RootElement, errores), errores);
    }

    [Fact]
    public void AC_CRM_07_los_criterios_validos_se_guardan_en_forma_canonica_sin_repetidos_y_en_orden_fijo()
    {
        var (c, errores) = Validar("{\"roles\":[\"proveedor\",\"cliente\",\"cliente\"],\"version\":1,\"conUnidades\":true,\"compras\":{\"hasta\":\"2026-02-28\",\"desde\":\"2026-01-01\"}}");

        Assert.Empty(errores);
        Assert.Equal("{\"compras\":{\"desde\":\"2026-01-01\",\"hasta\":\"2026-02-28\"},\"conUnidades\":true,\"roles\":[\"cliente\",\"proveedor\"],\"version\":1}", ReglasDeSegmentos.Canonico(c!));
    }

    [Theory]
    [InlineData("{\"version\":1,\"zona\":\"norte\"}")]
    [InlineData("{\"version\":1,\"etiquetas\":[\"vip\"]}")]
    [InlineData("{\"version\":2,\"roles\":[\"cliente\"]}")]
    [InlineData("{\"roles\":[\"cliente\"]}")]
    [InlineData("{\"version\":1,\"roles\":[\"administrador\"]}")]
    [InlineData("{\"version\":1,\"roles\":[]}")]
    [InlineData("{\"version\":1,\"clasificaciones\":[7]}")]
    [InlineData("{\"version\":1,\"conUnidades\":\"si\"}")]
    [InlineData("{\"version\":1,\"compras\":{\"desde\":\"2026-03-01\",\"hasta\":\"2026-01-01\"}}")]
    [InlineData("{\"version\":1,\"compras\":{\"desde\":\"2026-01-01\"}}")]
    [InlineData("{\"version\":1,\"compras\":{\"desde\":\"2026-01-01\",\"hasta\":\"2026-02-01\",\"minimo\":3}}")]
    public void CP_CRM_401_lo_que_el_esquema_no_admite_se_rechaza_con_su_campo(string json)
    {
        var (c, errores) = Validar(json);

        Assert.Null(c);
        Assert.NotEmpty(errores);
    }

    [Fact]
    public void CP_CRM_401_un_criterio_que_no_es_objeto_se_rechaza()
    {
        var errores = new List<DetalleError>();
        Assert.Null(ReglasDeSegmentos.Validar(null, errores));
        Assert.Null(ReglasDeSegmentos.Validar(JsonDocument.Parse("[1]").RootElement, errores));
        Assert.Equal(2, errores.Count);
    }

    [Fact]
    public void CP_CRM_401_el_codigo_de_error_es_el_del_contrato()
    {
        Assert.Equal("crm.segmento.criterio_no_valido", ErroresCrm.CriterioNoValido([new DetalleError("criterios.zona", "x")]).Codigo);
    }
}
