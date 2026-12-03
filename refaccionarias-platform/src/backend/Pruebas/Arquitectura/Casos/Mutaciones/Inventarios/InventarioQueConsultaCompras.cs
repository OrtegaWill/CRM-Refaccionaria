using Plataforma.Pruebas.Arquitectura.Casos.Mutaciones.Compras;

namespace Plataforma.Pruebas.Arquitectura.Casos.Mutaciones.Inventarios;

/// <summary>Mutación IT-037: INV que consulta a COM. La regla (b) debe detectarla.</summary>
public sealed class InventarioQueConsultaCompras
{
    public IContratoDeCompras? Compras { get; init; }
}
