using Plataforma.Terceros.Contratos;

namespace Plataforma.Fiscal.Aplicacion;

/// <summary>
/// Lo que FIS aporta a TER (DEC-115 punto 8; SPEC-FIS-001 §6.1): los dos RFC genéricos de <see cref="ReglasDeRfc.Genericos"/> no son de nadie en concreto,
/// así que repetirlos no es duplicado (BR-TER-001). Sin tablas ni estado.
/// </summary>
public sealed class IdentificadoresGenericosDeFiscal : IIdentificadoresGenericos
{
    public bool EsGenerico(string identificadorFiscal) => ReglasDeRfc.EsGenerico(ReglasDeRfc.Normalizar(identificadorFiscal));
}
