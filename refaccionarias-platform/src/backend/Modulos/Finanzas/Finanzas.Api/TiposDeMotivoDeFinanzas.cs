using Plataforma.Core.Contratos;

namespace Plataforma.Finanzas.Api;

/// <summary>Los tipos de motivo que usa el módulo (IT-062): CORE los reúne y los ofrece con su nombre, y rechaza un tipo que nadie declara.</summary>
public sealed class TiposDeMotivoDeFinanzas : IDeclaraTiposDeMotivo
{
    public IReadOnlyList<TipoDeMotivoDeclarado> Tipos { get; } =
    [
        new("reversaAbono", "Reversa de abono"),
        new("reversaSaldoInicial", "Reversa de saldo inicial"),
        new("formaPagoProveedor", "Forma de pago a proveedor"),
        new("reversaPagoProveedor", "Reversa de pago a proveedor"),
    ];
}
