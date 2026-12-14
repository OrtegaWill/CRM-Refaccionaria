using System.Security.Cryptography;
using System.Text;
using Plataforma.Core.Dominio.Portal;

namespace Plataforma.Core.Aplicacion.Portal;

/// <summary>
/// Parámetros del portal (SPEC-SYN-003 §8.1, §8.2 y §8.4), sección <c>Plataforma:Portal</c>. Las dos llaves viven en la configuración del central, fuera de la base
/// y del repositorio (D2); sin ellas el central no arranca (validación al arrancar, IT-606). Los tiempos y umbrales son valores técnicos provisionales, ajustables por configuración; la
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

    /// <summary>Mensaje de la validación al arrancar: nombra la sección, nunca el valor.</summary>
    public const string MensajeSinLlaves = ErroresDelPortal.SinConfiguracion + ": faltan las llaves del portal en " + Seccion
        + " (LlaveDeSecretos de 32 bytes y ClaveAdicional de 32 bytes o más, en Base64).";

    private static readonly byte[] UsoDeRecuperacion = Encoding.UTF8.GetBytes("portal.codigos-de-recuperacion.v1");

    /// <summary>Las dos llaves están y tienen el largo que piden (lo valida el central al arrancar, IT-606).</summary>
    public bool LlavesValidas()
    {
        try
        {
            return Llave().Length == 32 && Clave().Length >= 32;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    internal byte[] Llave() => Leer(LlaveDeSecretos, exacto: 32);

    /// <summary>Llave del resumen de los códigos de recuperación: derivada de la clave adicional con HKDF, para no usar la misma llave en dos cosas (IT-606).</summary>
    internal byte[] LlaveDeRecuperacion() => HKDF.DeriveKey(HashAlgorithmName.SHA256, Clave(), 32, info: UsoDeRecuperacion);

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
            : throw new InvalidOperationException(MensajeSinLlaves);
    }
}

/// <summary>
/// Resumen de un código de recuperación (SPEC-SYN-003 §8.3; IT-606): HMAC-SHA256 del código normalizado con una llave que vive fuera de la base. Un SHA-256 sin
/// sal de diez caracteres Base32 se revierte por fuerza bruta con la tabla en la mano; sin la llave, no.
/// </summary>
public static class ResumenDeRecuperacion
{
    public static byte[] Calcular(byte[] llave, string? codigo)
    {
        ArgumentNullException.ThrowIfNull(llave);
        return HMACSHA256.HashData(llave, Encoding.UTF8.GetBytes(CodigosDeRecuperacion.Normalizar(codigo)));
    }

    /// <summary>El resumen con la llave que se deriva de las opciones del portal.</summary>
    public static byte[] Calcular(OpcionesDelPortal opciones, string? codigo)
    {
        ArgumentNullException.ThrowIfNull(opciones);
        return Calcular(opciones.LlaveDeRecuperacion(), codigo);
    }
}
