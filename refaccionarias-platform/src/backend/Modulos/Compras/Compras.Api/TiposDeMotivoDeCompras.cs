using Plataforma.Core.Contratos;

namespace Plataforma.Compras.Api;

/// <summary>Los tipos de motivo que usa el módulo (IT-062): CORE los reúne y los ofrece con su nombre, y rechaza un tipo que nadie declara.</summary>
public sealed class TiposDeMotivoDeCompras : IDeclaraTiposDeMotivo
{
    public IReadOnlyList<TipoDeMotivoDeclarado> Tipos { get; } =
    [
        new("devolucionProveedor", "Devolución a proveedor"),
        new("correccionRecepcion", "Corrección de recepción"),
        new("cancelacionRequisicion", "Cancelación de requisición"),
        new("rechazoRequisicion", "Rechazo de requisición"),
        new("cancelacionOrden", "Cancelación de orden de compra"),
        new("cierreOrden", "Cierre de orden de compra"),
        new("cancelacionDocumentoProveedor", "Cancelación de documento del proveedor"),
    ];
}
