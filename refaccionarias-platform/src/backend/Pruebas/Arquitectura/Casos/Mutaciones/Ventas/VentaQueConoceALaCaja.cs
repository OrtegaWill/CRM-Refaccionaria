using Plataforma.Pruebas.Arquitectura.Casos.Mutaciones.Caja;

namespace Plataforma.Pruebas.Arquitectura.Casos.Mutaciones.Ventas;

/// <summary>Mutación IT-037: VEN con una referencia a POS. La regla (b) debe detectarla.</summary>
public sealed class VentaQueConoceALaCaja
{
    public IContratoDeCaja? Caja { get; init; }
}
