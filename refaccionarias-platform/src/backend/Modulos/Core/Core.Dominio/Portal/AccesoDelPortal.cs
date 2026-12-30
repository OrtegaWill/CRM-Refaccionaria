using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Plataforma.Compartido;

namespace Plataforma.Core.Dominio.Portal;

/// <summary>Códigos de error del portal (SPEC-SYN-003 §6). Los de acceso no distinguen la causa: no dan pistas a un atacante (§8.4).</summary>
public static class ErroresDelPortal
{
    public const string SesionRequerida = "portal.sesion.requerida";
    public const string AccesoNoValido = "portal.acceso.no_valido";
    public const string SegundoFactorRequerido = "portal.segundo_factor.requerido";
    public const string SesionConfirmar = "portal.sesion.confirmar";
    public const string AccesoEspera = "portal.acceso.espera";
    public const string MarcaNoValida = "portal.marca.no_valida";
    public const string InvitacionNoValida = "portal.invitacion.no_valida";
    public const string InvitacionUsada = "portal.invitacion.usada";
    public const string ContrasenaNoCumple = "portal.contrasena.no_cumple_politica";
    public const string CodigoNoValido = "portal.segundo_factor.codigo_no_valido";
    public const string SinConfiguracion = "portal.configuracion.incompleta";
    public const string FactorTope = "portal.factor.tope";
    public const string FactorYaConfirmado = "portal.factor.ya_confirmado";
    public const string FactorUltimo = "portal.factor.ultimo";

    public static ErrorRegla AccesoRechazado { get; } = new(AccesoNoValido, "Correo o contraseña no válidos (SPEC-SYN-003 §8.4).");

    public static ErrorRegla SinSesion { get; } = new(SesionRequerida, "Hace falta iniciar sesión en el portal (SPEC-SYN-003 §8.2).");

    public static ErrorRegla FaltaSegundoFactor { get; } = new(SegundoFactorRequerido, "Falta el segundo factor (SPEC-SYN-003 §8.3, DEC-086).");

    public static ErrorRegla Confirmar { get; } = new(SesionConfirmar, "Esta acción pide repetir el segundo factor (SPEC-SYN-003 §8.3).");

    public static ErrorRegla Espera { get; } = new(AccesoEspera, "Demasiados intentos; espere antes de volver a intentar (SPEC-SYN-003 §8.4).");

    public static ErrorRegla Marca { get; } = new(MarcaNoValida, "Falta la marca de la sesión o no corresponde (SPEC-SYN-003 §8.2).");

    public static ErrorRegla Invitacion { get; } = new(InvitacionNoValida, "La invitación no existe, ya se usó o venció (SPEC-SYN-003 §11).");

    public static ErrorRegla InvitacionYaUsada { get; } = new(InvitacionUsada, "La invitación ya fue aceptada y no se puede cancelar (SPEC-SYN-003 §6, IT-804).");

    public static ErrorRegla Codigo { get; } = new(CodigoNoValido, "El código no es válido o ya se usó (SPEC-SYN-003 §8.3).");

    public static ErrorRegla TopeDeFactores { get; } = new(FactorTope, "Ya tiene el máximo de factores; quite uno antes de agregar otro (SPEC-SYN-003 §6, IT-805).");

    public static ErrorRegla FactorConfirmado { get; } = new(FactorYaConfirmado, "El factor ya estaba confirmado (SPEC-SYN-003 §6, IT-805).");

    public static ErrorRegla UltimoFactor { get; } = new(FactorUltimo, "No se puede quitar el último factor confirmado (SPEC-SYN-003 §8.3, IT-805).");
}

/// <summary>
/// Código de un solo uso basado en tiempo (TOTP, IETF 6238 sobre HOTP de IETF 4226): HMAC-SHA1, pasos de 30 segundos y 6 cifras. Un código se acepta en el
/// paso actual o en el anterior o siguiente (desfase de reloj), y solo si su paso es posterior al último aceptado: así sirve una sola vez (§8.3).
/// </summary>
public static class Totp
{
    public const int Paso = 30;
    public const int Cifras = 6;
    public const int LongitudSecreto = 20;

    public static long PasoDe(DateTimeOffset momento) => momento.ToUnixTimeSeconds() / Paso;

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5350", Justification = "IETF 6238: las aplicaciones de códigos usan HMAC-SHA1; aquí es un MAC con secreto, no un resumen.")]
    public static string Calcular(ReadOnlySpan<byte> secreto, long paso, int cifras = Cifras)
    {
        Span<byte> contador = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(contador, paso);
        Span<byte> hmac = stackalloc byte[20];
        _ = HMACSHA1.HashData(secreto, contador, hmac);
        var desplazamiento = hmac[^1] & 0x0F;
        var binario = (BinaryPrimitives.ReadInt32BigEndian(hmac[desplazamiento..]) & 0x7FFFFFFF) % (int)Math.Pow(10, cifras);
        return binario.ToString(CultureInfo.InvariantCulture).PadLeft(cifras, '0');
    }

    /// <summary>El paso del código si es válido en la ventana y posterior a <paramref name="ultimoPaso"/>; si no, nulo. Comparación de tiempo constante.</summary>
    public static long? Verificar(ReadOnlySpan<byte> secreto, string? codigo, DateTimeOffset ahora, long? ultimoPaso)
    {
        if (codigo is not { Length: Cifras } || !codigo.All(char.IsAsciiDigit))
        {
            return null;
        }

        var actual = PasoDe(ahora);
        long? aceptado = null;
        for (var paso = actual - 1; paso <= actual + 1; paso++)
        {
            var esperado = Encoding.ASCII.GetBytes(Calcular(secreto, paso));
            if (CryptographicOperations.FixedTimeEquals(esperado, Encoding.ASCII.GetBytes(codigo)) && (ultimoPaso is null || paso > ultimoPaso))
            {
                aceptado ??= paso;
            }
        }

        return aceptado;
    }

    public static byte[] NuevoSecreto() => RandomNumberGenerator.GetBytes(LongitudSecreto);

    /// <summary>Enlace <c>otpauth://</c> para la aplicación de códigos.</summary>
    public static string Enlace(string emisor, string cuenta, ReadOnlySpan<byte> secreto) =>
        $"otpauth://totp/{Uri.EscapeDataString(emisor)}:{Uri.EscapeDataString(cuenta)}?secret={Base32.Codificar(secreto)}&issuer={Uri.EscapeDataString(emisor)}&digits={Cifras}&period={Paso}";
}

/// <summary>Base32 de IETF 4648 sin relleno (lo que leen las aplicaciones de códigos).</summary>
public static class Base32
{
    private const string Alfabeto = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static string Codificar(ReadOnlySpan<byte> datos)
    {
        var texto = new StringBuilder((datos.Length * 8 + 4) / 5);
        int bufer = 0, bits = 0;
        foreach (var b in datos)
        {
            bufer = (bufer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                _ = texto.Append(Alfabeto[(bufer >> (bits - 5)) & 31]);
                bits -= 5;
            }
        }

        if (bits > 0)
        {
            _ = texto.Append(Alfabeto[(bufer << (5 - bits)) & 31]);
        }

        return texto.ToString();
    }

    public static byte[] Decodificar(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var salida = new List<byte>();
        int bufer = 0, bits = 0;
        foreach (var c in texto.TrimEnd('=').ToUpperInvariant())
        {
            var valor = Alfabeto.IndexOf(c, StringComparison.Ordinal);
            if (valor < 0)
            {
                throw new FormatException("Carácter no válido en Base32.");
            }

            bufer = (bufer << 5) | valor;
            bits += 5;
            if (bits >= 8)
            {
                salida.Add((byte)((bufer >> (bits - 8)) & 0xFF));
                bits -= 8;
            }
        }

        return [.. salida];
    }
}

/// <summary>
/// Contraseña del portal (§8.1, DEC-086): larga, sin caracteres obligatorios, comparada con la lista local de contraseñas comunes y sin cambio por
/// calendario. Se deriva con el PBKDF2 de la plataforma sobre un HMAC con una clave adicional que vive fuera de la base: quien copie la base no puede
/// probar contraseñas sin esa clave. La regla de 4 a 8 de DEC-085 no aplica aquí.
/// </summary>
public static class ContrasenaDelPortal
{
    public const int LongitudMaxima = 128;
    public const string ReglaLargo = "largo";
    public const string ReglaComun = "comun";
    public const string ReglaContieneCorreo = "contiene-correo";

    public static void Validar(string campo, string? contrasena, string? correo, int longitudMinima, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        var longitud = contrasena?.Length ?? 0;
        if (longitud < longitudMinima || longitud > LongitudMaxima)
        {
            errores.Add(new DetalleError(campo, ReglaLargo));
            return;
        }

        var local = correo?.Split('@')[0];
        if (!string.IsNullOrWhiteSpace(local) && local.Length >= 3 && contrasena!.Contains(local, StringComparison.OrdinalIgnoreCase))
        {
            errores.Add(new DetalleError(campo, ReglaContieneCorreo));
        }

        if (PoliticaDeContrasena.EsComun(contrasena!))
        {
            errores.Add(new DetalleError(campo, ReglaComun));
        }
    }

    public static string Derivar(string contrasena, ReadOnlySpan<byte> claveAdicional, int iteraciones) =>
        DerivacionDeContrasena.Derivar(Mezclar(contrasena, claveAdicional), iteraciones);

    public static bool Verificar(string contrasena, ReadOnlySpan<byte> claveAdicional, string? guardado) =>
        contrasena.Length <= LongitudMaxima && DerivacionDeContrasena.Verificar(Mezclar(contrasena, claveAdicional), guardado);

    /// <summary>Gasta lo mismo que una verificación real cuando la cuenta no existe (§8.4: mismo tiempo exista o no el correo).</summary>
    public static bool VerificarContraNadie(string contrasena, ReadOnlySpan<byte> claveAdicional, int iteraciones) =>
        DerivacionDeContrasena.VerificarContraNadie(Mezclar(contrasena.Length <= LongitudMaxima ? contrasena : string.Empty, claveAdicional), iteraciones);

    private static string Mezclar(string contrasena, ReadOnlySpan<byte> claveAdicional) =>
        Convert.ToBase64String(HMACSHA256.HashData(claveAdicional, Encoding.UTF8.GetBytes(contrasena)));
}

/// <summary>Cifrado del secreto del segundo factor con AES-GCM y una llave de 32 bytes que vive en la configuración del central, fuera de la base (D2).</summary>
public static class CifradoDeSecretos
{
    private const int Nonce = 12;
    private const int Etiqueta = 16;

    public static byte[] Cifrar(ReadOnlySpan<byte> llave, ReadOnlySpan<byte> secreto, ReadOnlySpan<byte> asociado)
    {
        var salida = new byte[Nonce + Etiqueta + secreto.Length];
        var nonce = salida.AsSpan(0, Nonce);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(llave, Etiqueta);
        aes.Encrypt(nonce, secreto, salida.AsSpan(Nonce + Etiqueta), salida.AsSpan(Nonce, Etiqueta), asociado);
        return salida;
    }

    public static byte[] Descifrar(ReadOnlySpan<byte> llave, ReadOnlySpan<byte> cifrado, ReadOnlySpan<byte> asociado)
    {
        var secreto = new byte[cifrado.Length - Nonce - Etiqueta];
        using var aes = new AesGcm(llave, Etiqueta);
        aes.Decrypt(cifrado[..Nonce], cifrado[(Nonce + Etiqueta)..], cifrado.Slice(Nonce, Etiqueta), secreto, asociado);
        return secreto;
    }
}

/// <summary>Correo normalizado y el resumen con que se cuentan los intentos, exista o no la cuenta (§8.4).</summary>
public static class CuentaDelPortal
{
    public const int LongitudMaximaCorreo = 254;

    public static string Normalizar(string? correo) => (correo ?? string.Empty).Trim().ToLowerInvariant();

    public static bool TieneForma(string correo) =>
        correo.Length is > 2 and <= LongitudMaximaCorreo && correo.IndexOf('@', StringComparison.Ordinal) is > 0 and var i && i < correo.Length - 1;

    public static byte[] Resumen(string correoNormalizado) => SHA256.HashData(Encoding.UTF8.GetBytes(correoNormalizado));
}

/// <summary>Diez códigos de recuperación de un solo uso (§8.3): 10 caracteres Base32 en dos grupos. Solo se guarda su HMAC (ResumenDeRecuperacion, Core.Aplicacion; IT-606).</summary>
public static class CodigosDeRecuperacion
{
    public const int Cantidad = 10;

    public static IReadOnlyList<string> Generar()
    {
        var codigos = new List<string>(Cantidad);
        for (var i = 0; i < Cantidad; i++)
        {
            var texto = Base32.Codificar(RandomNumberGenerator.GetBytes(7))[..10];
            codigos.Add(texto[..5] + "-" + texto[5..]);
        }

        return codigos;
    }

    public static string Normalizar(string? codigo) => (codigo ?? string.Empty).Replace("-", string.Empty, StringComparison.Ordinal).Trim().ToUpperInvariant();
}

/// <summary>
/// Espera creciente por intentos fallidos (§8.4): ninguna espera mientras los fallos de la ventana no pasen del umbral; después, el doble por cada
/// fallo adicional, con un tope. Nunca es definitiva: al salir de la ventana, los fallos dejan de contar.
/// </summary>
public static class EsperaCreciente
{
    public static TimeSpan Calcular(int fallos, int umbral, TimeSpan basica, TimeSpan tope)
    {
        if (fallos < umbral)
        {
            return TimeSpan.Zero;
        }

        var exponente = Math.Min(fallos - umbral, 20);
        var segundos = basica.TotalSeconds * Math.Pow(2, exponente);
        return TimeSpan.FromSeconds(Math.Min(segundos, tope.TotalSeconds));
    }
}
