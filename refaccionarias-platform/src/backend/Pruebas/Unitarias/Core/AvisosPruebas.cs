using Plataforma.Core.Aplicacion.Transversales;
using Plataforma.Core.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Core;

/// <summary>SPEC-CORE-003 §5 y §7 (IT-418): validación pura del aviso y reconocimiento del módulo emisor. Literales propios (L4).</summary>
public sealed class AvisosPruebas
{
    private static readonly Guid Empresa = Guid.Parse("00000000-0000-7000-8000-00000000a001");
    private static readonly Guid Sucursal = Guid.Parse("00000000-0000-7000-8000-00000000a002");
    private static readonly Guid Usuario = Guid.Parse("00000000-0000-7000-8000-00000000a003");
    private static readonly Guid Rol = Guid.Parse("00000000-0000-7000-8000-00000000a004");

    private static PublicarAviso Valido() => new(Empresa, Sucursal, "prueba.hecho.ocurrido", "Titulo", "Mensaje", Usuario, null);

    [Fact]
    public void BR_CORE_003_un_aviso_a_un_usuario_o_a_un_rol_es_valido()
    {
        Assert.Empty(ValidacionDeAviso.Validar(Valido()));
        Assert.Empty(ValidacionDeAviso.Validar(Valido() with { UsuarioId = null, RolId = Rol, Severidad = "critica", EnlaceTipo = "documento", EnlaceId = Rol, ClaveUnica = "a:1" }));
    }

    [Fact]
    public void SPEC_CORE_003_7_el_destino_es_exactamente_uno()
    {
        Assert.Contains(ValidacionDeAviso.Validar(Valido() with { UsuarioId = null }), d => d.Campo == "destino");
        Assert.Contains(ValidacionDeAviso.Validar(Valido() with { RolId = Rol }), d => d.Campo == "destino");
        Assert.Contains(ValidacionDeAviso.Validar(Valido() with { UsuarioId = Guid.Empty }), d => d.Campo == "destino");
    }

    [Theory]
    [InlineData(120, true)]
    [InlineData(121, false)]
    public void SPEC_CORE_003_7_el_titulo_admite_120_caracteres(int largo, bool valido) =>
        Assert.Equal(valido, ValidacionDeAviso.Validar(Valido() with { Titulo = new string('t', largo) }).Count == 0);

    [Theory]
    [InlineData(500, true)]
    [InlineData(501, false)]
    public void SPEC_CORE_003_7_el_mensaje_admite_500_caracteres(int largo, bool valido) =>
        Assert.Equal(valido, ValidacionDeAviso.Validar(Valido() with { Mensaje = new string('m', largo) }).Count == 0);

    [Theory]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("info", true)]
    [InlineData("atencion", true)]
    [InlineData("critica", true)]
    [InlineData("urgente", false)]
    [InlineData("CRITICA", false)]
    public void SPEC_CORE_003_4_la_severidad_es_una_de_las_tres(string severidad, bool valido) =>
        Assert.Equal(valido, ValidacionDeAviso.Validar(Valido() with { Severidad = severidad }).Count == 0);

    [Fact]
    public void SPEC_CORE_003_4_el_enlace_va_completo_o_no_va_y_la_clave_no_pasa_de_160()
    {
        Assert.Contains(ValidacionDeAviso.Validar(Valido() with { EnlaceTipo = "documento" }), d => d.Campo == "enlace");
        Assert.Contains(ValidacionDeAviso.Validar(Valido() with { EnlaceId = Rol }), d => d.Campo == "enlace");
        Assert.Empty(ValidacionDeAviso.Validar(Valido() with { ClaveUnica = new string('c', 160) }));
        Assert.Contains(ValidacionDeAviso.Validar(Valido() with { ClaveUnica = new string('c', 161) }), d => d.Campo == "claveUnica");
        Assert.Contains(ValidacionDeAviso.Validar(Valido() with { ClaveUnica = " " }), d => d.Campo == "claveUnica");
    }

    [Theory]
    [InlineData("rep.reporte.listo", "rep")]
    [InlineData("crm.tarea.vencida", "crm")]
    [InlineData("solo", "solo")]
    public void DEC_204_el_modulo_emisor_es_el_primer_segmento_del_tipo(string tipo, string modulo) =>
        Assert.Equal(modulo, ValidacionDeAviso.ModuloEmisor(tipo));
}
