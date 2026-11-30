using Plataforma.Pruebas.Arquitectura.Reglas;
using Xunit;

namespace Plataforma.Pruebas.Arquitectura;

/// <summary>Regla (c): el núcleo no menciona el giro (NFR-MAN-02). Criterio 8 de IT-001.</summary>
public sealed class ReglaDelGiroPruebas : IDisposable
{
    private static readonly System.Reflection.Assembly[] CodigoCore =
    [
        Plataforma.Core.Contratos.ReferenciaEnsamblado.Ensamblado,
        Plataforma.Core.Dominio.ReferenciaEnsamblado.Ensamblado,
        Plataforma.Core.Aplicacion.ReferenciaEnsamblado.Ensamblado,
        Plataforma.Core.Infraestructura.ReferenciaEnsamblado.Ensamblado,
        Plataforma.Core.Api.ReferenciaEnsamblado.Ensamblado,
    ];

    private readonly string _carpeta = Directory.CreateTempSubdirectory("giro-").FullName;

    public void Dispose() => Directory.Delete(_carpeta, recursive: true);

    [Fact]
    public void Los_nombres_compilados_de_core_no_mencionan_el_giro()
    {
        var resultado = ReglasArquitectura.NombresSinGiro(CodigoCore, "Plataforma.Core");
        Assert.True(resultado.Cumple, resultado.ToString());
    }

    [Fact]
    public void El_codigo_fuente_y_los_guiones_de_core_no_mencionan_el_giro()
    {
        var plataforma = ReglasArquitectura.RaizDePlataforma();
        foreach (var carpeta in new[]
        {
            Path.Combine(plataforma, "src", "backend", "Modulos", "Core"),
            Path.Combine(plataforma, "database", "migrations", "core"),
        })
        {
            Assert.True(Directory.Exists(carpeta), $"No existe {carpeta}");
            var resultado = ReglasArquitectura.ArchivosSinGiro(carpeta);
            Assert.True(resultado.Cumple, resultado.ToString());
        }
    }

    [Fact]
    public void AC_IT001_8_un_tipo_del_nucleo_con_nombre_del_giro_hace_fallar_la_prueba()
    {
        var resultado = ReglasArquitectura.NombresSinGiro([typeof(ReglaDelGiroPruebas).Assembly], "Plataforma.Pruebas.Arquitectura.Casos.Core");
        Assert.False(resultado.Cumple);
        Assert.Contains(resultado.Violaciones, v => v.Contains("'producto'", StringComparison.Ordinal));
        Assert.Contains(resultado.Violaciones, v => v.Contains("'vehiculo'", StringComparison.Ordinal));
        Assert.Contains(resultado.Violaciones, v => v.Contains("orden de servicio", StringComparison.Ordinal));
    }

    [Fact]
    public void AC_IT001_8_una_tabla_del_giro_en_un_guion_sql_de_core_hace_fallar_la_prueba()
    {
        File.WriteAllText(Path.Combine(_carpeta, "0001_crea_tabla.sql"), "CREATE TABLE core_producto (id BINARY(16));");
        var resultado = ReglasArquitectura.ArchivosSinGiro(_carpeta);
        Assert.False(resultado.Cumple);
        Assert.Contains(resultado.Violaciones, v => v.Contains("'producto'", StringComparison.Ordinal));
    }

    [Fact]
    public void AC_IT001_8_una_palabra_del_giro_en_un_comentario_o_texto_de_codigo_hace_fallar_la_prueba()
    {
        File.WriteAllText(Path.Combine(_carpeta, "Clase.cs"), "// Aquí va la lógica del Taller automotriz\nclass A { }");
        var resultado = ReglasArquitectura.ArchivosSinGiro(_carpeta);
        Assert.False(resultado.Cumple);
        Assert.Contains(resultado.Violaciones, v => v.Contains("'taller'", StringComparison.Ordinal));
        Assert.Contains(resultado.Violaciones, v => v.Contains("'automotriz'", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("ProductoVehiculo", true)]
    [InlineData("core_vehículo", true)]
    [InlineData("FacturaCFDI", true)]
    [InlineData("Producción", false)]
    [InlineData("Departamento", false)]
    [InlineData("Repartes", false)]
    [InlineData("Saturación", false)]
    [InlineData("Terceros", false)]
    public void El_buscador_compara_palabras_completas_sin_acentos(string texto, bool debeEncontrar)
    {
        Assert.Equal(debeEncontrar, ReglasArquitectura.BuscarGiro(texto).Count > 0);
    }
}
