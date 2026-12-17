using Plataforma.Herramientas.GeneradorDemo.Historial;
using Xunit;

namespace Plataforma.Herramientas.GeneradorDemo.Pruebas;

/// <summary>
/// IT-724 (SPEC-DEMO-001 §2 bis, DEC-269, RC-14): la orden «en espera de refacción» no sale de la espera por una compra del propio historial.
/// Causa: la compra surte el producto más agotado, y la tarea de completar reservas de TAL devolvía la orden a «en proceso». Literales propios (L4).
/// </summary>
public sealed class OrdenEnEsperaPruebas
{
    private static ProductoDemo Producto(int i) => new(i, Guid.NewGuid(), $"P{i}", 10m, 20m, 1m, 0m, "piso", false);

    [Fact]
    public void IT724_RC14_Las_compras_no_piden_el_producto_que_espera_la_orden()
    {
        var e = new EstadoDelHistorial();
        e.Activos = [Producto(1), Producto(2), Producto(3)];
        var agotado = e.Activos[0];
        e.RetenidosPorEspera.Add(agotado.Id);
        Assert.DoesNotContain(e.Comprables, p => p.Id == agotado.Id);
        Assert.Equal(2, e.Comprables.Count());
    }

    [Fact]
    public void IT724_RC14_El_faltante_no_es_un_producto_con_compra_pendiente()
    {
        var e = new EstadoDelHistorial();
        e.Activos = [Producto(1), Producto(2)];
        var (primero, segundo) = (e.Activos[0], e.Activos[1]);
        e.ComprasPendientes.Add(new CompraDelPlan(1, Guid.NewGuid(), Guid.NewGuid(), [(Guid.NewGuid(), primero.Id, 6m, 10m)], null));
        Assert.Equal(segundo.Id, e.ElegirAgotado()?.Id);
    }
}
