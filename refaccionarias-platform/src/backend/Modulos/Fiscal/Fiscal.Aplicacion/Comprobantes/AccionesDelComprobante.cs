using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Contratos;

namespace Plataforma.Fiscal.Aplicacion.Comprobantes;

/// <summary>
/// Lo que el estado de un comprobante dice sobre sus acciones: además de tipo y estado, el estado de su entrada <c>timbrar</c>, el del sustituto vivo si lo hay, si tiene egresos vivos, si es
/// un sustituto que todavía no se puede cancelar y si ampara una venta.
/// </summary>
public sealed record SituacionDelComprobante(string Tipo, string Estado, string? EstadoCola, string? SustitutoVivo, bool EgresosVivos, bool OriginalSinResolver, bool Ampara);

/// <summary><c>acciones</c> del comprobante (SPEC-FIS-001 §6.1 punto 6): qué puede hacer este usuario ahora. Regla pura; las rutas vuelven a comprobar todo.</summary>
public static class AccionesDelComprobante
{
    public static IReadOnlyList<string> De(ConjuntoDePermisos permisos, SituacionDelComprobante s)
    {
        ArgumentNullException.ThrowIfNull(permisos);
        ArgumentNullException.ThrowIfNull(s);
        var emite = permisos.Tiene(PermisosDeFiscal.FacturaEmitir);
        var cancela = permisos.Tiene(PermisosDeFiscal.FacturaCancelar);
        var libre = s.Estado == "timbrado" && !s.EgresosVivos;
        List<string> acciones = [];
        if (emite && s is { Estado: "pendiente", EstadoCola: "pendiente" })
        {
            acciones.Add("descartar");
        }

        if (cancela && libre && s.Tipo == SolicitarComprobante.Tipo && (s.SustitutoVivo == "timbrado" || (s.SustitutoVivo is null && s.Ampara)))
        {
            acciones.Add("sustituir");
        }

        if (cancela && libre && s.SustitutoVivo is null && !s.OriginalSinResolver)
        {
            acciones.Add("cancelar");
        }

        if (cancela && s.EstadoCola == "porConfirmar")
        {
            acciones.Add("verificar");
        }

        return acciones;
    }
}
