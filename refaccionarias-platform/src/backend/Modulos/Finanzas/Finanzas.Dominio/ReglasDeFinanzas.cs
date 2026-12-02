namespace Plataforma.Finanzas.Dominio;

/// <summary>Un documento por cobrar abierto, tal como lo ve el reparto de un abono.</summary>
public sealed record DocumentoAbierto(Guid Id, decimal Saldo);

/// <summary>Cuánto de un abono toca a un documento.</summary>
public sealed record ParteDeAbono(Guid DocumentoId, decimal Importe);

/// <summary>Reglas puras de crédito, vencimiento y reparto de abonos (SPEC-FIN-001 §6 y §7). Sin acceso a datos.</summary>
public static class ReglasDeFinanzas
{
    /// <summary>Crédito disponible = límite − saldo, nunca negativo (SPEC-FIN-001 §6 punto 1).</summary>
    public static decimal Disponible(decimal limite, decimal saldo) => Math.Max(0m, limite - saldo);

    /// <summary>El límite se bajó después de vender y el saldo lo rebasa.</summary>
    public static bool Excedido(decimal limite, decimal saldo) => saldo > limite;

    /// <summary>Importes en pesos y centavos: dos decimales como máximo y cabe en <c>DECIMAL(14,2)</c>.</summary>
    public static bool EsImporteValido(decimal valor) => Math.Round(valor, 2) == valor && Math.Abs(valor) < 1_000_000_000_000m;

    /// <summary>Vencimiento = fecha local del documento + días de plazo de la línea al vender.</summary>
    public static DateOnly Vence(DateOnly fechaDocumento, int diasPlazo) => fechaDocumento.AddDays(diasPlazo);

    /// <summary>Un documento con saldo está vencido cuando <c>vence + días de gracia &lt; hoy</c> (BR-FIN-002).</summary>
    public static bool EstaVencido(decimal saldo, DateOnly vence, int diasDeGracia, DateOnly hoy) => saldo > 0m && vence.AddDays(diasDeGracia) < hoy;

    /// <summary>Días naturales pasados del vencimiento; cero si no ha pasado o no debe nada.</summary>
    public static int DiasVencido(decimal saldo, DateOnly vence, DateOnly hoy) => saldo > 0m && hoy > vence ? hoy.DayNumber - vence.DayNumber : 0;

    /// <summary>Estado de un documento por cobrar derivado de su saldo y de la cancelación de la venta.</summary>
    public static string EstadoDeDocumento(decimal saldo, bool cancelado) => cancelado ? "cancelado" : saldo == 0m ? "saldado" : "abierto";

    /// <summary>El texto del folio de un documento o abono: prefijo y número a seis cifras (DEC-143 punto 1).</summary>
    public static string FolioTexto(string? serie, long? numero) =>
        serie is null || numero is null ? string.Empty : serie + numero.Value.ToString("D6", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Reparto automático del abono, de la más antigua a la más reciente (el llamador entrega los documentos ya ordenados por vencimiento, fecha e identificador):
    /// a cada documento le toca <c>min(restante, saldo)</c> hasta agotar el abono (SPEC-FIN-001 §6 punto 4).
    /// </summary>
    public static IReadOnlyList<ParteDeAbono> RepartirPorAntiguedad(IEnumerable<DocumentoAbierto> ordenados, decimal importe)
    {
        ArgumentNullException.ThrowIfNull(ordenados);
        var partes = new List<ParteDeAbono>();
        var restante = importe;
        foreach (var d in ordenados)
        {
            if (restante <= 0m)
            {
                break;
            }

            var toca = Math.Min(restante, d.Saldo);
            if (toca > 0m)
            {
                partes.Add(new ParteDeAbono(d.Id, toca));
                restante -= toca;
            }
        }

        return partes;
    }
}
