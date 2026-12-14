using Plataforma.Core.Dominio.Portal;

namespace Plataforma.Core.Aplicacion.Portal;

/// <summary>
/// Parámetros del portal (SPEC-SYN-003 §8.1, §8.2 y §8.4), sección <c>Plataforma:Portal</c>. Las dos llaves viven en la configuración del central, fuera de la base
/// y del repositorio (D2); sin ellas el portal no atiende. Los tiempos y umbrales son valores técnicos provisionales, ajustables por configuración; la
/// longitud mínima de 12 es el valor de prueba de §8.1.
/// </summary>
public sealed class OpcionesDelPortal
{
    public const string Seccion = "Plataforma:Portal";

    /// <summary>Llave AES de 32 bytes en Base64 que cifra el secreto del segundo factor.</summary>
    public string? LlaveDeSecretos { get; set; }

    /// <summary>Clave adicional (32 bytes o más, en Base64) que se mezcla con la contraseña antes de derivarla.</summary>
    public string? ClaveAdicional { get; set; }

    public int IteracionesContrasena { get; set; } = 600_000;

    public int LongitudMinimaContrasena { get; set; } = 12;

    public int InactividadMinutos { get; set; } = 30;

    public int DuracionHoras { get; set; } = 12;

    /// <summary>Cuánto dura «reciente» el último segundo factor para las acciones delicadas.</summary>
    public int ReconfirmarMinutos { get; set; } = 10;

    public int VigenciaInvitacionHoras { get; set; } = 72;

    public string Emisor { get; set; } = "Portal";

    public int VentanaMinutos { get; set; } = 15;

    public int UmbralPorCuentaYOrigen { get; set; } = 5;

    public int UmbralPorOrigen { get; set; } = 20;

    /// <summary>Fallos de la cuenta desde orígenes donde nunca entró: frena un ataque repartido sin dejar fuera al dueño en su equipo habitual (CP-SYN-83).</summary>
    public int UmbralPorCuentaDesdeOrigenesNuevos { get; set; } = 10;

    public int EsperaBasicaSegundos { get; set; } = 2;

    public int EsperaMaximaMinutos { get; set; } = 15;

    internal byte[] Llave() => Leer(LlaveDeSecretos, exacto: 32);

    internal byte[] Clave() => Leer(ClaveAdicional, exacto: null);

    private static byte[] Leer(string? texto, int? exacto)
    {
        byte[] bytes;
        try
        {
            bytes = string.IsNullOrWhiteSpace(texto) ? [] : Convert.FromBase64String(texto);
        }
        catch (FormatException)
        {
            bytes = [];
        }

        return (exacto is { } n ? bytes.Length == n : bytes.Length >= 32)
            ? bytes
            : throw new InvalidOperationException(ErroresDelPortal.SinConfiguracion + ": faltan las llaves del portal en " + Seccion + ".");
    }
}
