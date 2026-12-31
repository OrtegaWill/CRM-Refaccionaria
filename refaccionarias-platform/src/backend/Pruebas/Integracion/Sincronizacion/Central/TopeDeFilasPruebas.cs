using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;
using static Plataforma.Pruebas.Integracion.Sincronizacion.Central.ArnesDeAplicacion;
using M = Plataforma.Pruebas.Integracion.Sincronizacion.Central.ModuloDeAplicacionDePrueba;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-680: tope de tamaño de <c>filas</c> en el central (5,000 filas y 1,048,576 bytes; literales propios, L4). Justo en el tope se aplica; con una
/// fila o un byte de más, la operación entera va a revisión sin que ningún aplicador escriba. Datos ficticios.
/// </summary>
public sealed class TopeDeFilasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static string ConFilas(Guid doc, string filas) => "{\"documentoId\":\"" + doc + "\",\"importe\":2417.63,\"filas\":" + filas + "}";

    private static string FilasVacias(int cuantas) => "{\"t\":[" + string.Join(",", Enumerable.Repeat("{}", cuantas)) + "]}";

    private static string UnaFilaDe(int letras) => "{\"t\":[\"" + new string('x', letras) + "\"]}";

    [Fact(Timeout = 180_000)]
    public async Task IT680_1_con_5000_filas_se_aplica_y_con_5001_la_operacion_entera_va_a_revision_sin_escribir()
    {
        var (c, e, token, servidor) = await CentralAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _c = c;
        using var _s = servidor;
        await EnviarAsync(c, token, S1, 1,
        [
            new(M.Documento, Documento(G(1), "2417.63"), G(1, 0xa01)), new(M.Linea, ConFilas(G(1), FilasVacias(5000)), G(1, 0xa01)),
            new(M.Documento, Documento(G(2), "2417.63"), G(2, 0xa01)), new(M.Linea, ConFilas(G(2), FilasVacias(5001)), G(2, 0xa01)),
        ]);

        var vuelta = await c.AplicarAsync(S1);

        Assert.Equal(1, vuelta.Aplicadas);
        Assert.Equal(1, vuelta.Detenidas);
        Assert.Equal(1, await NumeroAsync(c, $"SELECT COUNT(*) FROM prueba_documento WHERE id = UUID_TO_BIN('{G(1)}')"));
        Assert.Equal(0, await NumeroAsync(c, $"SELECT COUNT(*) FROM prueba_documento WHERE id = UUID_TO_BIN('{G(2)}')"));
        Assert.DoesNotContain(IdDeEvento(S1, 3), e.Llamados);
        Assert.DoesNotContain(IdDeEvento(S1, 4), e.Llamados);
        Assert.Equal("enRevision/error", await RevisionAsync(c, 2));
        Assert.StartsWith(
            "syn.aplicacion.filas_excede_el_tope: 5001 filas",
            await TextoAsync(c, $"SELECT detalle FROM syn_revision WHERE operacion_id = UUID_TO_BIN('{G(2, 0xa01)}')"));
        Assert.Equal("enRevision", await EstadoDeEventoAsync(c, S1, 3));
        Assert.Equal(2, await AplicadoHastaAsync(c, S1));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT680_2_con_1048576_bytes_se_aplica_y_con_un_byte_mas_va_a_revision_aunque_sea_una_fila()
    {
        var (c, e, token, servidor) = await CentralAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _c = c;
        using var _s = servidor;

        // Tras el arranque: por configuración, un valor mayor que el tope de la ruta (1 MiB) no deja arrancar (IT-1251). El servidor de pruebas no aplica ese tope.
        c.Servicios.GetRequiredService<IOptions<OpcionesDelEnlace>>().Value.BytesPorLote = 8_388_608;

        // MySQL guarda `{"t": ["…"]}`: 11 bytes más que las letras.
        await EnviarAsync(c, token, S1, 1,
        [
            new(M.Documento, Documento(G(1), "2417.63"), G(1, 0xa01)), new(M.Linea, ConFilas(G(1), UnaFilaDe(1048565)), G(1, 0xa01)),
            new(M.Documento, Documento(G(2), "2417.63"), G(2, 0xa01)), new(M.Linea, ConFilas(G(2), UnaFilaDe(1048566)), G(2, 0xa01)),
        ]);
        Assert.Equal(1048576, await NumeroAsync(c, $"SELECT LENGTH(CAST(JSON_EXTRACT(cuerpo, '$.filas') AS CHAR)) FROM syn_bandeja_entrada WHERE id = UUID_TO_BIN('{IdDeEvento(S1, 2)}')"));

        var vuelta = await c.AplicarAsync(S1);

        Assert.Equal(1, vuelta.Aplicadas);
        Assert.Equal(1, vuelta.Detenidas);
        Assert.Equal(1, await NumeroAsync(c, $"SELECT COUNT(*) FROM prueba_documento WHERE id = UUID_TO_BIN('{G(1)}')"));
        Assert.Equal(0, await NumeroAsync(c, $"SELECT COUNT(*) FROM prueba_documento WHERE id = UUID_TO_BIN('{G(2)}')"));
        Assert.DoesNotContain(IdDeEvento(S1, 3), e.Llamados);
        Assert.Equal("enRevision/error", await RevisionAsync(c, 2));
        Assert.StartsWith(
            "syn.aplicacion.filas_excede_el_tope: 1 filas y 1048577 bytes",
            await TextoAsync(c, $"SELECT detalle FROM syn_revision WHERE operacion_id = UUID_TO_BIN('{G(2, 0xa01)}')"));
        Assert.Equal(2, await AplicadoHastaAsync(c, S1));
    }
}
