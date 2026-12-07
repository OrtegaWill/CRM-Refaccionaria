namespace Plataforma.Pruebas.Integracion.Fiscal.CfdiExpress.Falso;

/// <summary>
/// Parámetros del falso del proveedor. Cada valor dice su fuente: R1 a R10 son las respuestas escritas del proveedor
/// (docs/borradores/cfdi-express-respuestas.md §6); lo marcado «pendiente de dato» no consta por escrito y es un
/// valor del falso, no del proveedor.
/// </summary>
public sealed record OpcionesDelFalso
{
    /// <summary>Vigencia de la clave de idempotencia, contada desde la primera petición (R1: 72 horas; desde cuándo cuenta: pendiente de dato).</summary>
    public TimeSpan VigenciaDeClave { get; init; } = TimeSpan.FromHours(72);

    /// <summary>Peticiones por minuto y por llave (R9: 300). La ventana fija de un minuto es del falso: pendiente de dato.</summary>
    public int PeticionesPorMinuto { get; init; } = 300;

    /// <summary>Vigencia de las ligas firmadas de descarga (R10: 15 minutos).</summary>
    public TimeSpan VigenciaDeLiga { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>Máximo de conceptos por factura (R9: 1,000).</summary>
    public int MaximoDeConceptos { get; init; } = 1000;

    /// <summary>Horas hacia atrás que admite la fecha del comprobante (CE-7: 70).</summary>
    public int HorasMaximasHaciaAtras { get; init; } = 70;

    /// <summary>
    /// Total que «calcula» el proveedor a partir del cuerpo. La regla de redondeo y el prorrateo de <c>cartDiscount</c>
    /// son pendiente de dato (CE-13): el valor por omisión es un marcador de posición (suma de cantidad por precio menos
    /// el descuento global, a 2 decimales), no la regla del proveedor. Las pruebas que dependen de la regla la ponen aquí.
    /// </summary>
    public Func<System.Text.Json.Nodes.JsonObject, decimal> CalcularTotal { get; init; } = FalsoDeCfdiExpress.TotalMarcador;

    /// <summary>Si una cancelación rechazada también consume timbre (CE-10: pendiente de dato; el falso asume que no).</summary>
    public bool CancelacionRechazadaConsumeTimbre { get; init; }

    /// <summary>Espacios de trabajo que la llave puede usar con <c>x-account-id</c>; otro da 403 (R7).</summary>
    public IReadOnlySet<string> EspaciosPropios { get; init; } = new HashSet<string>(StringComparer.Ordinal);
}
