using Plataforma.Pruebas.Arquitectura.Casos.Mutaciones.Automotriz;

namespace Plataforma.Pruebas.Arquitectura.Casos.Mutaciones.Ventas;

/// <summary>Mutación IT-037: VEN con una referencia a AUT. La regla (b) debe detectarla.</summary>
public sealed class VentaQueConoceAAutomotriz
{
    public IContratoDeAutomotriz? Automotriz { get; init; }
}
