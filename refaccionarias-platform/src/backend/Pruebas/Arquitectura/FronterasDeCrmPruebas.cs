using Plataforma.Pruebas.Arquitectura.Reglas;
using Xunit;

namespace Plataforma.Pruebas.Arquitectura;

/// <summary>
/// IT-972 (O3 de IT-967): CRM no lee por SQL tablas ajenas; solo <c>crm_*</c>. La regla general (h) de <see cref="ReglasArquitectura.SqlSinTablasAjenas"/> ya cubre a CRM
/// (su carpeta es <c>Crm</c> en la tabla de módulos); aquí se fijan los casos literales de CRM, sin excepciones.
/// </summary>
public sealed class FronterasDeCrmPruebas : IDisposable
{
    private readonly string _raiz = Directory.CreateTempSubdirectory("fronteras-crm-").FullName;

    public void Dispose() => Directory.Delete(_raiz, recursive: true);

    private static string Real => Path.Combine(ReglasArquitectura.RaizDePlataforma(), "src", "backend", "Modulos");

    private void EscribirCrm(string contenido, string archivo = "Consulta.cs")
    {
        var ruta = Path.Combine(_raiz, "Crm", "Crm.Aplicacion", archivo);
        Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
        File.WriteAllText(ruta, contenido);
    }

    [Fact]
    public void AC_IT972_el_codigo_real_de_crm_no_nombra_tablas_ajenas_sin_excepciones()
    {
        var carpetaCrm = Path.Combine(Real, "Crm");
        Assert.True(Directory.Exists(carpetaCrm));

        var resultado = ReglasArquitectura.SqlSinTablasAjenas(Real);

        var deCrm = resultado.Violaciones.Where(v => v.StartsWith("Crm/", StringComparison.Ordinal)).ToList();
        Assert.True(deCrm.Count == 0, string.Join("; ", deCrm));
    }

    [Theory]
    [InlineData("\"SELECT * FROM ter_tercero\"", "ter_tercero")]
    [InlineData("\"SELECT o.id FROM crm_oportunidad o JOIN ven_documento d ON d.id = o.documento_id\"", "ven_documento")]
    [InlineData("\"UPDATE inv_existencia SET cantidad = 0\"", "inv_existencia")]
    [InlineData("\"INSERT INTO fin_documento_cobrar (id) VALUES (@i)\"", "fin_documento_cobrar")]
    [InlineData("$\"SELECT id FROM ter_tercero WHERE id = {id}\"", "ter_tercero")]
    public void BR_CORE_frontera_mutacion_crm_con_sql_ajeno_falla_con_archivo_y_tabla_en_el_mensaje(string expresion, string tabla)
    {
        EscribirCrm($"class A {{ string S => {expresion}; }}");

        var resultado = ReglasArquitectura.SqlSinTablasAjenas(_raiz);

        Assert.False(resultado.Cumple);
        Assert.Contains(resultado.Violaciones, v => v.Contains("Crm/Crm.Aplicacion/Consulta.cs", StringComparison.Ordinal) && v.Contains($"'{tabla}'", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("\"SELECT id FROM crm_oportunidad WHERE empresa_id = @e\"")]
    [InlineData("\"SELECT id FROM CRM_OPORTUNIDAD\"")]
    [InlineData("\"SELECT id FROM `crm_oportunidad`\"")]
    [InlineData("\"SELECT id FROM `plataforma`.`crm_oportunidad`\"")]
    [InlineData("$\"SELECT id FROM crm_oportunidad WHERE id = {id}\"")]
    [InlineData("\"UPDATE crm_actividad SET estado = 'x'\"")]
    [InlineData("\"crm.oportunidad.crear\"")]
    public void BR_CORE_frontera_control_crm_con_sus_propias_tablas_o_codigos_no_falla(string expresion)
    {
        EscribirCrm($"class A {{ string S => {expresion}; }}");

        var resultado = ReglasArquitectura.SqlSinTablasAjenas(_raiz);

        Assert.True(resultado.Cumple, resultado.ToString());
    }
}
