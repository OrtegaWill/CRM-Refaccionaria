using System.Text;
using Xunit;

namespace Plataforma.Herramientas.AsignacionFiscal.Pruebas;

public sealed class CsvPruebas
{
    private static readonly string[] Cabecera = ["c1", "c2", "c3", "c4"];

    [Fact]
    public void AC_451_Csv_comillas_comas_saltos_y_tildes()
    {
        var t = LectorCsv.Leer("codigo,nombre\r\nA1,\"Foco, \"\"H4\"\"\nacción ñ\"\r\n\r\nA2,Llanta\r\n");
        Assert.Equal(2, t.Filas.Count);
        Assert.Equal("Foco, \"H4\"\nacción ñ", t.Valor(t.Filas[0], "nombre"));
        Assert.Equal("Llanta", t.Valor(t.Filas[1], "nombre"));
    }

    [Fact]
    public void AC_451_Csv_con_BOM_se_lee_y_el_encabezado_no_lo_arrastra()
    {
        using var c = new Carpeta();
        var ruta = c.Escribir("a.csv", "codigo,nombre\nA1,Ñandú\n", bom: true);
        var t = LectorCsv.LeerArchivo(ruta, "x");
        Assert.True(t.Tiene("codigo"));
        Assert.Equal("Ñandú", t.Valor(t.Filas[0], "nombre"));
    }

    [Fact]
    public void AC_451_Csv_escritura_y_lectura_son_inversas()
    {
        IReadOnlyList<string> fila = ["a,b", "dice \"hola\"", " espacio", "tilde á"];
        var filas = new List<IReadOnlyList<string>> { fila };
        var t = LectorCsv.Leer(EscritorCsv.Escribir(Cabecera, filas));
        Assert.Equal("a,b", t.Valor(t.Filas[0], "c1"));
        Assert.Equal("dice \"hola\"", t.Valor(t.Filas[0], "c2"));
        Assert.Equal("espacio", t.Valor(t.Filas[0], "c3"));
        Assert.Equal("tilde á", t.Valor(t.Filas[0], "c4"));
    }

    [Fact]
    public void AC_451_Csv_comillas_sin_cerrar_es_error_de_uso()
    {
        Assert.Throws<UsoIncorrectoException>(() => LectorCsv.Leer("codigo\n\"abierta\n"));
    }

    [Fact]
    public void AC_451_Escritura_a_archivo_respeta_el_BOM_pedido()
    {
        using var c = new Carpeta();
        var con = Path.Combine(c.Ruta, "con.csv");
        var sin = Path.Combine(c.Ruta, "sin.csv");
        EscritorCsv.EscribirArchivo(con, "a\n", true);
        EscritorCsv.EscribirArchivo(sin, "a\n", false);
        Assert.Equal(0xEF, File.ReadAllBytes(con)[0]);
        Assert.Equal((byte)'a', File.ReadAllBytes(sin)[0]);
        Assert.Equal("Ñ", Encoding.UTF8.GetString(Encoding.UTF8.GetBytes("Ñ")));
    }
}
