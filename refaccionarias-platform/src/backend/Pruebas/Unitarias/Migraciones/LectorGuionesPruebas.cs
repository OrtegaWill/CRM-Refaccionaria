using Plataforma.Compartido.Migraciones;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Migraciones;

/// <summary>Lectura de guiones numerados (estrategia-migraciones §2, NFR-MAN-04).</summary>
public sealed class LectorGuionesPruebas : IDisposable
{
    private readonly string _carpeta = Directory.CreateTempSubdirectory("guiones-").FullName;

    public void Dispose() => Directory.Delete(_carpeta, recursive: true);

    private void Escribir(string nombre, string contenido) => File.WriteAllText(Path.Combine(_carpeta, nombre), contenido);

    [Fact]
    public void Lee_los_guiones_en_orden_numerico()
    {
        Escribir("0010_segunda.sql", "SELECT 2;");
        Escribir("0002_primera.sql", "SELECT 1;");
        var guiones = LectorGuiones.Leer(_carpeta);
        Assert.Equal([2, 10], guiones.Select(g => g.Orden));
        Assert.Equal(["primera", "segunda"], guiones.Select(g => g.Nombre));
    }

    [Fact]
    public void Una_carpeta_que_no_existe_no_tiene_guiones()
    {
        Assert.Empty(LectorGuiones.Leer(Path.Combine(_carpeta, "no-existe")));
    }

    [Fact]
    public void Ignora_lo_que_no_es_sql()
    {
        Escribir("LEEME.md", "texto");
        Assert.Empty(LectorGuiones.Leer(_carpeta));
    }

    [Theory]
    [InlineData("crea_tabla.sql")]
    [InlineData("1_corto.sql")]
    [InlineData("0001-guion.sql")]
    public void Un_sql_con_nombre_fuera_de_convencion_se_rechaza(string nombre)
    {
        Escribir(nombre, "SELECT 1;");
        Assert.Throws<MigracionInvalidaException>(() => LectorGuiones.Leer(_carpeta));
    }

    [Fact]
    public void Dos_guiones_con_el_mismo_numero_se_rechazan()
    {
        Escribir("0001_a.sql", "SELECT 1;");
        Escribir("0001_b.sql", "SELECT 2;");
        Assert.Throws<MigracionInvalidaException>(() => LectorGuiones.Leer(_carpeta));
    }

    [Fact]
    public void La_huella_no_depende_de_los_saltos_de_linea_del_sistema_operativo()
    {
        Escribir("0001_a.sql", "CREATE TABLE t (\n  x INT\n);\n");
        var unix = LectorGuiones.Leer(_carpeta).Single().Huella;
        Escribir("0001_a.sql", "CREATE TABLE t (\r\n  x INT\r\n);\r\n");
        var windows = LectorGuiones.Leer(_carpeta).Single().Huella;
        Assert.Equal(unix, windows);
    }

    [Fact]
    public void La_huella_cambia_si_cambia_el_contenido()
    {
        Escribir("0001_a.sql", "SELECT 1;");
        var antes = LectorGuiones.Leer(_carpeta).Single().Huella;
        Escribir("0001_a.sql", "SELECT 2;");
        Assert.NotEqual(antes, LectorGuiones.Leer(_carpeta).Single().Huella);
        Assert.Equal(64, antes.Length);
    }
}
