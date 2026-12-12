namespace Plataforma.Taller.Dominio;

/// <summary>
/// Reglas puras de la sustitución de una refacción (SPEC-TAL-003 §6.1 punto 6, §6.3; SPEC-TAL-002 §6.1 «Efecto» paso 3; IT-528, OC-14). Se sustituye lo pendiente; lo ya entregado se devuelve
/// antes o se queda y se cobra. Nunca quedan autorizadas las dos piezas para el mismo hueco.
/// </summary>
public static class Sustituciones
{
    public const string MotivoSustituida = "sustituida";
    public const int MotivoMaximo = 300;
    public const string Producto = "producto";

    /// <summary>La original que se sustituye: una refacción autorizada por el cliente. Una propuesta, rechazada, cancelada o realizada no se sustituye.</summary>
    public static bool OriginalSustituible(string tipo, string estado) => tipo == LineasDeOrden.Refaccion && estado == AutorizacionesDelCliente.Autorizada;

    /// <summary>
    /// Hereda la autorización (N6, resuelta en DEC-209 D13): el nuevo es equivalente registrado del original (K6), su precio unitario aplicado es igual o menor y VEN no pide una autorización de
    /// margen o descuento. En cualquier otro caso la línea nueva queda propuesta en el complementario.
    /// </summary>
    public static bool Hereda(bool equivalente, decimal precioNuevo, decimal precioOriginal, bool requiereAutorizacion) =>
        equivalente && !requiereAutorizacion && precioNuevo <= precioOriginal;

    /// <summary>Lo que <c>Sustitucion.Aplicar</c> deja en la original: lo no requerido sube en la cantidad sustituida; sin nada pendiente ni consumido, pasa a cancelada.</summary>
    public sealed record OriginalAplicada(decimal NoRequerida, decimal Pendiente, bool Cancela);

    /// <summary>
    /// Aplica la sustitución sobre la original. Nulo si la original no tiene esa cantidad pendiente (422 <c>tal.sustitucion.excede_pendiente</c>): si se había consumido una parte, la conserva y
    /// se cobra; solo pasa a cancelada si no le queda nada pendiente ni consumido.
    /// </summary>
    public static OriginalAplicada? Aplicar(decimal autorizada, decimal consumida, decimal noRequerida, decimal cantidad)
    {
        var pendiente = SurtidoDeOrden.Pendiente(autorizada, consumida, noRequerida);
        if (cantidad <= 0m || cantidad > pendiente)
        {
            return null;
        }

        var nueva = noRequerida + cantidad;
        var queda = SurtidoDeOrden.Pendiente(autorizada, consumida, nueva);
        return new OriginalAplicada(nueva, queda, queda == 0m && consumida == 0m);
    }

    /// <summary>Ajustar lo requerido de la original no baja de lo que reemplazan sus sustitutas vivas (autorizadas o realizadas); una rechazada o cancelada ya no cuenta.</summary>
    public static decimal MinimoNoRequerido(IEnumerable<decimal> cantidadesDeSustitutasVivas) => cantidadesDeSustitutasVivas.Sum();
}
