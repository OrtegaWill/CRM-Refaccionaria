using Plataforma.Pruebas.Arquitectura.Casos.Control.Finanzas;
using Plataforma.Pruebas.Arquitectura.Casos.Control.Inventarios;
using Plataforma.Pruebas.Arquitectura.Casos.Control.Terceros;

namespace Plataforma.Pruebas.Arquitectura.Casos.Control.Ventas;

/// <summary>Control: lo que VEN sí puede usar (TER por dependencia y, por integración opcional, INV y FIN) no se marca como violación.</summary>
public sealed class VentaConIntegracionesPermitidas
{
    public IContratoDeTerceros? Terceros { get; init; }

    public IContratoDeInventarios? Inventarios { get; init; }

    public IContratoDeFinanzas? Finanzas { get; init; }
}
