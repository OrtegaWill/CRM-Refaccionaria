using Plataforma.Compartido;

namespace Plataforma.Crm.Dominio;

/// <summary>Reglas puras de seguimiento (SPEC-CRM-001 §6.1 puntos 3 y 5): tipos, vencimiento derivado y validación de texto. Sin base de datos ni reloj.</summary>
public static class ReglasDeSeguimiento
{
    public const int MaximoResumen = 2000;
    public const int MaximoAsunto = 200;
    public const int MaximoResultado = 1000;
    public const int MaximoOrigenClave = 160;

    /// <summary>Tolerancia del reloj de la PC al capturar el momento de una interacción.</summary>
    public static readonly TimeSpan ToleranciaDeMomento = TimeSpan.FromMinutes(5);

    public static readonly IReadOnlyList<string> TiposDeInteraccion = ["nota", "llamada", "visita", "mensaje", "queja"];

    public const string Abierta = "abierta";
    public const string Cerrada = "cerrada";
    public const string Vencida = "vencida";
    public const string Hoy = "hoy";
    public const string PorVencer = "porVencer";
    public const string ATiempo = "aTiempo";

    /// <summary>
    /// La situación de una tarea abierta según su fecha compromiso y la fecha local de la sucursal: <c>vencida</c> si es anterior a hoy, <c>hoy</c> si es hoy,
    /// <c>porVencer</c> hasta <paramref name="diasPorVencer"/> días después y <c>aTiempo</c> más allá. Cerrada no tiene vencimiento.
    /// </summary>
    public static string? Vencimiento(string estado, DateOnly fechaCompromiso, DateOnly hoy, int diasPorVencer)
    {
        if (estado != Abierta)
        {
            return null;
        }

        if (fechaCompromiso < hoy)
        {
            return Vencida;
        }

        if (fechaCompromiso == hoy)
        {
            return Hoy;
        }

        return fechaCompromiso <= hoy.AddDays(diasPorVencer) ? PorVencer : ATiempo;
    }

    /// <summary>Texto obligatorio recortado: vacío o largo agrega su error al detalle.</summary>
    public static string Texto(string campo, string? valor, int maximo, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        var limpio = (valor ?? string.Empty).Trim();
        if (limpio.Length == 0)
        {
            errores.Add(new DetalleError(campo, "Es obligatorio."));
        }
        else if (limpio.Length > maximo)
        {
            errores.Add(new DetalleError(campo, $"No puede pasar de {maximo} caracteres."));
        }

        return limpio;
    }

    /// <summary>El primer tramo de un texto, para los renglones de la vista única.</summary>
    public static string Recortar(string texto, int maximo)
    {
        ArgumentNullException.ThrowIfNull(texto);
        return texto.Length <= maximo ? texto : texto[..maximo];
    }
}
