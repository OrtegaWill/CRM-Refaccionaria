namespace Plataforma.Compras.Dominio;

/// <summary>Reglas puras de la requisición (SPEC-COM-002 §5.1): el estado se deriva, no se guarda; solo la acción que la termina (cancelar o rechazar) queda guardada.</summary>
public static class ReglasDeRequisicion
{
    public const string Registrada = "registrada";
    public const string EnAtencion = "enAtencion";
    public const string Atendida = "atendida";
    public const string Cancelada = "cancelada";
    public const string Rechazada = "rechazada";

    /// <summary>Lo que falta atender de una línea: <c>max(0, cantidad − atendida)</c>. Atender de más no se impide y se ve como pendiente cero.</summary>
    public static decimal Pendiente(decimal cantidad, decimal atendida) => Math.Max(0m, cantidad - atendida);

    /// <summary>
    /// <c>cancelada</c> o <c>rechazada</c> si una acción la terminó; si no, <c>atendida</c> (pendiente cero en todas las líneas), <c>enAtencion</c> (algo atendido) o <c>registrada</c> (nada).
    /// </summary>
    public static string EstadoDerivado(string? estadoAccion, IReadOnlyList<(decimal Cantidad, decimal Atendida)> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (estadoAccion is not null)
        {
            return estadoAccion;
        }

        if (lineas.Count > 0 && lineas.All(l => Pendiente(l.Cantidad, l.Atendida) <= 0m))
        {
            return Atendida;
        }

        return lineas.Any(l => l.Atendida > 0m) ? EnAtencion : Registrada;
    }

    /// <summary>Cambiar, cancelar y rechazar piden una requisición todavía sin atender ni terminada.</summary>
    public static bool AdmiteAccion(string estado) => estado == Registrada;
}
