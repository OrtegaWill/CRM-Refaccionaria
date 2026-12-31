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

    // ---- Adjuntos repetibles (IT-1305) ----------------------------------------------------------------------------------------------------

    private const string Sustituye = "-- sustituye: 0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef\n";
    private const string Declara = "-- huerfanas: hija.padre_id -> padre.id\n";

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void IT1305_un_adjunto_se_une_a_su_guion_sin_cambiar_su_contenido_ni_su_huella(string salto)
    {
        Escribir("0001_a.sql", "SELECT 1;");
        Escribir("0002_b.sql", "SELECT 2;");
        var sinAdjunto = LectorGuiones.Leer(_carpeta);
        var contenido = (Sustituye + Declara + "SELECT 3;").Replace("\n", salto, StringComparison.Ordinal);
        Escribir("0002_b.repetible", contenido);

        var guiones = LectorGuiones.Leer(_carpeta);

        Assert.Equal(sinAdjunto[0], guiones[0]);
        Assert.Null(guiones[0].Repetible);
        Assert.Equal(sinAdjunto[1], guiones[1] with { Repetible = null });
        Assert.Equal(new AdjuntoRepetible("0002_b.repetible", contenido, "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"), guiones[1].Repetible);
    }

    [Theory]
    [InlineData("0002_a.repetible")]
    [InlineData("0001_b.repetible")]
    [InlineData("0001_a.Repetible")]
    [InlineData("0001_a.repetibles")]
    [InlineData("0001_a.sql.repetible")]
    [InlineData("0001_a.repetible.txt")]
    [InlineData("1_a.repetible")]
    public void IT1305_AC_8_un_adjunto_sin_guion_o_con_el_nombre_mal_escrito_se_rechaza(string nombre)
    {
        Escribir("0001_a.sql", "SELECT 1;");
        Escribir(nombre, Sustituye + Declara);

        var ex = Assert.Throws<MigracionInvalidaException>(() => LectorGuiones.Leer(_carpeta));

        Assert.Contains($"el adjunto {nombre} no tiene su guion", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("-- sustituye: 0123456789ab\n")]
    [InlineData("-- sustituye 0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef\n")]
    [InlineData("-- otra cosa\n" + Sustituye)]
    public void IT1305_AC_8_un_adjunto_que_no_dice_a_que_guion_sustituye_se_rechaza(string inicio)
    {
        Escribir("0001_a.sql", "SELECT 1;");
        Escribir("0001_a.repetible", inicio + Declara);

        var ex = Assert.Throws<MigracionInvalidaException>(() => LectorGuiones.Leer(_carpeta));

        Assert.Contains("el adjunto 0001_a.repetible no dice a qué guion sustituye", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("SELECT 1;", "el adjunto 0001_a.repetible no declara ninguna relación por comprobar")]
    [InlineData("-- huerfanas: hija.padre_id > padre.id\n", "0001_a.repetible declara mal una relación por comprobar")]
    public void IT1305_AC_8_un_adjunto_sin_relaciones_o_con_una_mal_escrita_se_rechaza(string resto, string esperado)
    {
        Escribir("0001_a.sql", "SELECT 1;");
        Escribir("0001_a.repetible", Sustituye + resto);

        var ex = Assert.Throws<MigracionInvalidaException>(() => LectorGuiones.Leer(_carpeta));

        Assert.Contains(esperado, ex.Message, StringComparison.Ordinal);
    }
}
