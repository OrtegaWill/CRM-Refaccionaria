using Plataforma.Core.Contratos;

namespace Plataforma.Caja.Api;

/// <summary>Los tipos de motivo que usa el módulo (IT-062): CORE los reúne y los ofrece con su nombre, y rechaza un tipo que nadie declara.</summary>
public sealed class TiposDeMotivoDeCaja : IDeclaraTiposDeMotivo
{
    public IReadOnlyList<TipoDeMotivoDeclarado> Tipos { get; } =
    [
        new("movimientoCaja", "Movimiento de caja"),
    ];
}
