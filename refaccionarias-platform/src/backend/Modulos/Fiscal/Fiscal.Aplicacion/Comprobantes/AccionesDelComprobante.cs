using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion.NotasDeCredito;
using Plataforma.Fiscal.Contratos;

namespace Plataforma.Fiscal.Aplicacion.Comprobantes;

/// <summary>
/// Lo que el estado de un comprobante dice sobre sus acciones: además de tipo y estado, el estado de su entrada <c>timbrar</c>, el del sustituto vivo si lo hay, si tiene egresos vivos, si es
/// un sustituto que todavía no se puede cancelar, cuántas ventas ampara activamente y, en un egreso, si ya se reintentó o su devolución tiene otro egreso vivo.
/// </summary>
public sealed record SituacionDelComprobante(
    string Tipo, string Estado, string? EstadoCola, string? SustitutoVivo, bool EgresosVivos, bool OriginalSinResolver, int VentasAmparadas, bool Reintentado = false,
    bool DevolucionConEgresoVivo = false);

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

        // IT-624: un consolidado que ampara activamente más de una venta no se sustituye (SPEC-VEN-004 §5): se cancela y se vuelve a facturar.
        if (cancela && libre && s.Tipo == SolicitarComprobante.Tipo && s.VentasAmparadas <= 1 && (s.SustitutoVivo == "timbrado" || (s.SustitutoVivo is null && s.VentasAmparadas == 1)))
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

        if (emite && s.Tipo == EmisionDeNotasDeCredito.Tipo && s.Estado is "rechazado" or "descartado" or "cancelado" && !s.Reintentado && !s.DevolucionConEgresoVivo)
        {
            acciones.Add("reintentar");
        }

        return acciones;
    }
}
