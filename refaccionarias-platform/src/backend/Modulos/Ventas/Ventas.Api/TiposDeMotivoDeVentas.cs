using Plataforma.Core.Contratos;

namespace Plataforma.Ventas.Api;

/// <summary>Los tipos de motivo que usa el módulo (IT-062): CORE los reúne y los ofrece con su nombre, y rechaza un tipo que nadie declara.</summary>
public sealed class TiposDeMotivoDeVentas : IDeclaraTiposDeMotivo
{
    public IReadOnlyList<TipoDeMotivoDeclarado> Tipos { get; } =
    [
        new("perdidaCotizacion", "Pérdida de cotización"),
        new("cancelacionVenta", "Cancelación de venta"),
        new("devolucionVenta", "Devolución de venta"),
        new("devolucionAnticipo", "Devolución de anticipo"),
    ];
}
