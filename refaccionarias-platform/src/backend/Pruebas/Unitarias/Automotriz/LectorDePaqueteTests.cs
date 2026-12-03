using System.IO.Compression;
using System.Text;
using Plataforma.Automotriz.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Automotriz;

/// <summary>SPEC-AUT-001 §5.1 y DEC-156: el lector del paquete no crece por multiplicación con un archivo hostil (revisión de IT-048). Datos inventados.</summary>
public sealed class LectorDePaqueteTests
{
    private static readonly LimitesDePaquete Limites = new();

    private static byte[] Zip(string nombre, Stream contenido)
    {
        using var salida = new MemoryStream();
        using (var zip = new ZipArchive(salida, ZipArchiveMode.Create, true))
        {
            using var e = zip.CreateEntry(nombre, CompressionLevel.SmallestSize).Open();
            contenido.CopyTo(e);
        }

        return salida.ToArray();
    }

    private static byte[] Zip(string nombre, string texto) => Zip(nombre, new MemoryStream(Encoding.UTF8.GetBytes(texto)));

    /// <summary>Un flujo de «cuantos» bytes que repite un patrón, sin materializarlo.</summary>
    private sealed class Repetido(byte[] patron, long cuantos) : Stream
    {
        private long posicion;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => cuantos;
        public override long Position { get => posicion; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count)
        {
            var n = (int)Math.Min(count, cuantos - posicion);
            for (var i = 0; i < n; i++)
            {
                buffer[offset + i] = patron[(posicion + i) % patron.Length];
            }

            posicion += n;
            return n;
        }
    }

    private static (Plataforma.Compartido.Resultado Resultado, long Bytes) Medir(byte[] zip)
    {
        GC.Collect();
        var antes = GC.GetAllocatedBytesForCurrentThread();
        var r = LectorDePaquete.Leer(zip, Limites);
        return (r, GC.GetAllocatedBytesForCurrentThread() - antes);
    }

    [Fact(Timeout = 60000)]
    public async Task DEC_156_un_encabezado_de_cien_mil_columnas_se_rechaza_sin_armar_filas()
    {
        var encabezado = string.Join(',', Enumerable.Range(0, 100_000).Select(i => "c" + i));
        var texto = encabezado + "\n" + string.Concat(Enumerable.Repeat("x\n", 4000));
        var zip = Zip("marcas.csv", texto);

        var (r, bytes) = Medir(zip);

        Assert.False(r.EsCorrecto);
        Assert.Equal("aut.version.archivo_no_valido", r.Error!.Codigo);
        Assert.True(bytes < 10_000_000, $"asignó {bytes} bytes");
        await Task.CompletedTask;
    }

    [Fact(Timeout = 120000)]
    public async Task DEC_156_el_maximo_de_bytes_con_solo_comas_se_rechaza_con_poca_memoria()
    {
        // 29,900,000 comas en el encabezado: dentro del límite descomprimido, mil veces más columnas que las de la sección.
        var zip = Zip("aplicaciones.csv", new Repetido([(byte)','], 29_900_000));
        Assert.True(zip.Length < Limites.BytesComprimidos);

        var (r, bytes) = Medir(zip);

        Assert.False(r.EsCorrecto);
        Assert.Equal("aut.version.archivo_no_valido", r.Error!.Codigo);
        Assert.True(bytes < 200_000_000, $"asignó {bytes} bytes");
        await Task.CompletedTask;
    }

    [Fact(Timeout = 120000)]
    public async Task DEC_156_filas_de_datos_con_cien_mil_celdas_se_rechazan()
    {
        var fila = new string(',', 100_000);
        var texto = "clave,nombre\n" + string.Concat(Enumerable.Repeat(fila + "\n", 50));
        var (r, bytes) = Medir(Zip("marcas.csv", texto));

        Assert.False(r.EsCorrecto);
        Assert.Equal("aut.version.archivo_no_valido", r.Error!.Codigo);
        Assert.True(bytes < 40_000_000, $"asignó {bytes} bytes");
        await Task.CompletedTask;
    }

    [Fact(Timeout = 60000)]
    public async Task DEC_156_una_columna_desconocida_o_repetida_se_rechaza()
    {
        var desconocida = LectorDePaquete.Leer(Zip("marcas.csv", "clave,sobra\nA,B\n"), Limites);
        var repetida = LectorDePaquete.Leer(Zip("marcas.csv", "clave,clave\nA,B\n"), Limites);

        Assert.Equal("aut.version.archivo_no_valido", desconocida.Error!.Codigo);
        Assert.Contains("sobra", desconocida.Error.Mensaje, StringComparison.Ordinal);
        Assert.Equal("aut.version.archivo_no_valido", repetida.Error!.Codigo);
        Assert.Contains("repetida", repetida.Error.Mensaje, StringComparison.Ordinal);
        await Task.CompletedTask;
    }

    [Fact(Timeout = 60000)]
    public async Task DEC_156_un_paquete_valido_se_lee_con_valores_por_columna_y_sin_diccionario_por_fila()
    {
        var r = LectorDePaquete.Leer(Zip("marcas.csv", "nombre,clave\n Marca de prueba ,PRB-M1\nOtra marca,PRB-M2\n"), Limites);

        Assert.True(r.EsCorrecto);
        var s = r.Valor.Single();
        Assert.Equal("marcas", s.Nombre);
        Assert.Equal("Marca de prueba", s.Filas[0].Valor("nombre"));
        Assert.Equal("PRB-M2", s.Filas[1].Valor("clave"));
        Assert.Equal(string.Empty, s.Filas[1].Valor("inexistente"));
        Assert.Same(s.Filas[0].Indice, s.Filas[1].Indice);
        await Task.CompletedTask;
    }
}
