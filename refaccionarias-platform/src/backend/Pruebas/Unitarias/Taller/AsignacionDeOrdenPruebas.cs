using Plataforma.Taller.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Taller;

/// <summary>
/// IT-399, criterio 7 (SPEC-TAL-003 §6.1 punto 2): asignar se admite en los estados abiertos hasta <c>en_control_calidad</c>, incluido; en los demás, <c>tal.orden.estado_no_admitido</c> (409) con
/// <c>estado</c> en camelCase. En T1 ninguna ruta lleva una orden a <c>entregada</c> o <c>cancelada</c>, así que el caso por HTTP queda para T2 y aquí se prueba la regla y el error. Lista literal de la prueba (L4).
/// </summary>
public sealed class AsignacionDeOrdenPruebas
{
    [Theory]
    [InlineData("recibida", true)]
    [InlineData("en_diagnostico", true)]
    [InlineData("presupuestada", true)]
    [InlineData("autorizada", true)]
    [InlineData("rechazada", true)]
    [InlineData("en_espera_refaccion", true)]
    [InlineData("en_proceso", true)]
    [InlineData("en_control_calidad", true)]
    [InlineData("terminada", false)]
    [InlineData("lista_entrega", false)]
    [InlineData("entregada", false)]
    [InlineData("cancelada", false)]
    public void Asignar_se_admite_solo_hasta_en_control_calidad(string estado, bool admite) =>
        Assert.Equal(admite, EstadosDeOrden.AdmiteAsignacion(estado));

    [Fact]
    public void El_error_de_estado_no_admitido_es_un_conflicto_con_el_estado_en_camelCase()
    {
        var error = ErroresTaller.EstadoNoAdmitido("lista_entrega");

        Assert.Equal("tal.orden.estado_no_admitido", error.Codigo);
        Assert.True(ErroresTaller.EsConflicto(error.Codigo));
        Assert.Equal("listaEntrega", error.Datos!["estado"]);
    }
}
