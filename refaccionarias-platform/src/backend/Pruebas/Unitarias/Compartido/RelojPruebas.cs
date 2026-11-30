using Plataforma.Compartido;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Compartido;

public class RelojPruebas
{
    [Fact]
    public void El_reloj_puede_sustituirse_por_uno_fijo()
    {
        var instante = new DateTimeOffset(2026, 11, 30, 10, 0, 0, TimeSpan.Zero);
        IReloj reloj = new RelojFijo(instante);
        Assert.Equal(instante, reloj.Ahora);
    }

    [Fact]
    public void El_reloj_del_sistema_da_hora_universal_cercana_a_la_real()
    {
        var ahora = new RelojSistema().Ahora;
        Assert.Equal(TimeSpan.Zero, ahora.Offset);
        Assert.InRange((DateTimeOffset.UtcNow - ahora).Duration().TotalSeconds, 0, 5);
    }
}
