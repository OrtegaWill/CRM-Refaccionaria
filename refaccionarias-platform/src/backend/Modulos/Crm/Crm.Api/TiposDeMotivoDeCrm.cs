using Plataforma.Core.Contratos;
using Plataforma.Crm.Dominio;

namespace Plataforma.Crm.Api;

/// <summary>El tipo de motivo que usa CRM (SC-035, T-10): CORE lo reúne y lo ofrece con su nombre. Los motivos los captura el cliente (pendiente de dato).</summary>
public sealed class TiposDeMotivoDeCrm : IDeclaraTiposDeMotivo
{
    public IReadOnlyList<TipoDeMotivoDeclarado> Tipos { get; } =
    [
        new(ReglasDeOportunidades.TipoDeMotivoPerdida, "Pérdida de oportunidad"),
    ];
}
