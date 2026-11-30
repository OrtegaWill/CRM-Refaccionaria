using Plataforma.Compartido;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Compartido;

/// <summary>Verifica el identificador global ordenable en el tiempo (ADR-004, BR-CORE-007).</summary>
public class GeneradorIdentificadorPruebas
{
    private static byte[] Bytes(Guid id) => id.ToByteArray(bigEndian: true);

    [Fact]
    public void ADR004_es_version_7_variante_rfc()
    {
        var generador = new GeneradorIdentificador(new RelojFijo(DateTimeOffset.UnixEpoch.AddDays(20000)));
        var bytes = Bytes(generador.Nuevo());
        Assert.Equal(0x70, bytes[6] & 0xF0);
        Assert.Equal(0x80, bytes[8] & 0xC0);
    }

    [Fact]
    public void ADR004_cien_mil_identificadores_son_unicos_y_crecientes_con_el_reloj_detenido()
    {
        var generador = new GeneradorIdentificador(new RelojFijo(DateTimeOffset.UnixEpoch.AddDays(20000)));
        var ids = Enumerable.Range(0, 100_000).Select(_ => generador.Nuevo()).ToList();

        Assert.Equal(ids.Count, ids.Distinct().Count());
        for (var i = 1; i < ids.Count; i++)
        {
            Assert.True(
                Bytes(ids[i - 1]).AsSpan().SequenceCompareTo(Bytes(ids[i])) < 0,
                $"El identificador {i} no es mayor que el anterior.");
        }
    }

    [Fact]
    public void ADR004_sigue_creciendo_aunque_el_reloj_retroceda()
    {
        var reloj = new RelojFijo(DateTimeOffset.UnixEpoch.AddDays(20000));
        var generador = new GeneradorIdentificador(reloj);
        var primero = generador.Nuevo();
        reloj.Ahora = reloj.Ahora.AddSeconds(-5);
        var segundo = generador.Nuevo();
        Assert.True(Bytes(primero).AsSpan().SequenceCompareTo(Bytes(segundo)) < 0);
    }

    [Fact]
    public void ADR004_un_instante_posterior_da_un_identificador_mayor_y_lleva_ese_instante()
    {
        var reloj = new RelojFijo(DateTimeOffset.UnixEpoch.AddDays(20000));
        var generador = new GeneradorIdentificador(reloj);
        var antes = generador.Nuevo();
        reloj.Ahora = reloj.Ahora.AddMilliseconds(1);
        var despues = generador.Nuevo();

        Assert.True(Bytes(antes).AsSpan().SequenceCompareTo(Bytes(despues)) < 0);
        long milisegundos = 0;
        foreach (var b in Bytes(despues).AsSpan(0, 6))
        {
            milisegundos = (milisegundos << 8) | b;
        }
        Assert.Equal(reloj.Ahora.ToUnixTimeMilliseconds(), milisegundos);
    }

    [Fact]
    public async Task ADR004_es_seguro_con_hilos_concurrentes()
    {
        var generador = new GeneradorIdentificador(new RelojSistema());
        var tareas = Enumerable.Range(0, 8)
            .Select(_ => Task.Run(() => Enumerable.Range(0, 20_000).Select(_ => generador.Nuevo()).ToArray()));
        var todos = (await Task.WhenAll(tareas)).SelectMany(x => x).ToList();
        Assert.Equal(todos.Count, todos.Distinct().Count());
    }
}
