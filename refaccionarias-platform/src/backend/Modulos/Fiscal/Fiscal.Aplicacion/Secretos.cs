using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace Plataforma.Fiscal.Aplicacion;

/// <summary>Un secreto cifrado: contenido, nonce de 12 bytes, etiqueta de 16 y versión de la llave maestra con que se cifró.</summary>
public sealed record SecretoCifrado(byte[] Contenido, byte[] Nonce, byte[] Etiqueta, int VersionLlave);

/// <summary>Los tipos de secreto que entran al dato autenticado: una fila de un tipo no abre como otro.</summary>
public static class TiposDeSecreto
{
    public const string LlaveDeSello = "llave-sello";
    public const string CredencialDeProveedor = "credencial-proveedor";
}

/// <summary>
/// Cifrado de la llave del certificado y de las credenciales (SPEC-FIS-001 §6.1 punto 14, C3). AES-256-GCM con un nonce de 12 bytes al azar por cada cifrado y, como dato autenticado,
/// la empresa, el identificador del secreto (número de certificado o proveedor y ambiente) y el tipo de secreto: una fila copiada a otra empresa no abre. La llave maestra es el archivo
/// <c>Plataforma:Secretos:ArchivoDeLlave</c> (32 bytes al azar, fuera de la base): en Linux, los 32 bytes en un archivo legible solo por el servicio (modo 600); en Windows, el archivo
/// <c>.dpapi</c> que escribe el instalador (DPAPI del equipo sobre los 32 bytes en Base64). Se lee en cada operación: sin el archivo, FIS no factura y el resto del servidor funciona.
/// </summary>
public sealed class ProtectorDeSecretos(IConfiguration configuracion)
{
    public const string ClaveDeConfiguracion = "Plataforma:Secretos:ArchivoDeLlave";
    public const int VersionActualDeLlave = 1;
    public const int TamanoDeLlave = 32;
    private const string ExtensionProtegida = ".dpapi";

    /// <summary>Hay llave maestra utilizable: el archivo existe, mide 32 bytes y no lo puede leer nadie más que el servicio.</summary>
    public bool Disponible => LeerLlave() is not null;

    public SecretoCifrado? Cifrar(ReadOnlySpan<byte> plano, Guid empresaId, string identificador, string tipo)
    {
        var llave = LeerLlave();
        if (llave is null)
        {
            return null;
        }

        try
        {
            var nonce = RandomNumberGenerator.GetBytes(12);
            var contenido = new byte[plano.Length];
            var etiqueta = new byte[16];
            using var aes = new AesGcm(llave, 16);
            aes.Encrypt(nonce, plano, contenido, etiqueta, DatoAutenticado(empresaId, identificador, tipo));
            return new SecretoCifrado(contenido, nonce, etiqueta, VersionActualDeLlave);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(llave);
        }
    }

    /// <summary>El secreto en claro, o nulo si no hay llave maestra, es de otra empresa o de otro tipo, o la fila fue alterada. Quien lo usa debe limpiarlo después.</summary>
    public byte[]? Descifrar(SecretoCifrado secreto, Guid empresaId, string identificador, string tipo)
    {
        ArgumentNullException.ThrowIfNull(secreto);
        var llave = LeerLlave();
        if (llave is null || secreto.VersionLlave != VersionActualDeLlave || secreto.Nonce.Length != 12 || secreto.Etiqueta.Length != 16)
        {
            return null;
        }

        try
        {
            var plano = new byte[secreto.Contenido.Length];
            using var aes = new AesGcm(llave, 16);
            aes.Decrypt(secreto.Nonce, secreto.Contenido, secreto.Etiqueta, plano, DatoAutenticado(empresaId, identificador, tipo));
            return plano;
        }
        catch (CryptographicException)
        {
            return null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(llave);
        }
    }

    /// <summary>
    /// Una llave de 32 bytes derivada de la llave maestra con HKDF-SHA256 para un <paramref name="proposito"/> (por ejemplo <c>core.idempotencia.v2</c>, IT-450 y DEC-252):
    /// nunca es la llave que cifra los secretos ni otra derivada con otro propósito. Nulo si no hay llave maestra utilizable. Quien la usa debe limpiarla después.
    /// </summary>
    public byte[]? DerivarLlave(string proposito)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(proposito);
        var llave = LeerLlave();
        if (llave is null)
        {
            return null;
        }

        try
        {
            return HKDF.DeriveKey(HashAlgorithmName.SHA256, llave, TamanoDeLlave, salt: [], info: Encoding.UTF8.GetBytes("plataforma|" + proposito));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(llave);
        }
    }

    /// <summary>Crea el archivo de la llave maestra con 32 bytes al azar y permisos solo del servicio. Lo usa el instalador; no sobrescribe.</summary>
    public static void CrearArchivoDeLlave(string ruta)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ruta);
        var carpeta = Path.GetDirectoryName(Path.GetFullPath(ruta));
        if (!string.IsNullOrEmpty(carpeta))
        {
            _ = Directory.CreateDirectory(carpeta);
        }

        var opciones = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows())
        {
            opciones.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        var llave = RandomNumberGenerator.GetBytes(TamanoDeLlave);
        try
        {
            using var archivo = new FileStream(ruta, opciones);
            archivo.Write(llave);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(llave);
        }
    }

    /// <summary>
    /// La llave de un archivo <c>.dpapi</c> del instalador de Windows (<c>Guardar-Protegido</c>): Base64 de lo que DPAPI protege, que son los 32 bytes de la llave escritos en Base64.
    /// <paramref name="desproteger"/> abre la capa de DPAPI. Nulo si el contenido no tiene esa forma, no se puede abrir o la llave no mide 32 bytes.
    /// </summary>
    public static byte[]? LlaveDeArchivoProtegido(string contenido, Func<byte[], byte[]> desproteger)
    {
        ArgumentNullException.ThrowIfNull(contenido);
        ArgumentNullException.ThrowIfNull(desproteger);
        byte[]? abierto = null;
        try
        {
            abierto = desproteger(Convert.FromBase64String(contenido.Trim()));
            var llave = Convert.FromBase64String(Encoding.UTF8.GetString(abierto).Trim());
            if (llave.Length == TamanoDeLlave)
            {
                return llave;
            }

            CryptographicOperations.ZeroMemory(llave);
            return null;
        }
        catch (FormatException)
        {
            return null;
        }
        catch (CryptographicException)
        {
            return null;
        }
        finally
        {
            if (abierto is not null)
            {
                CryptographicOperations.ZeroMemory(abierto);
            }
        }
    }

    [SupportedOSPlatform("windows")]
    private static byte[] AbrirConDpapi(byte[] protegido) => ProtectedData.Unprotect(protegido, null, DataProtectionScope.LocalMachine);

    internal static byte[] DatoAutenticado(Guid empresaId, string identificador, string tipo) =>
        Encoding.UTF8.GetBytes($"fis|{empresaId:N}|{identificador}|{tipo}");

    private byte[]? LeerLlave()
    {
        var ruta = configuracion[ClaveDeConfiguracion];
        if (string.IsNullOrWhiteSpace(ruta) || !File.Exists(ruta))
        {
            return null;
        }

        try
        {
            if (ruta.EndsWith(ExtensionProtegida, StringComparison.OrdinalIgnoreCase))
            {
                return OperatingSystem.IsWindows() ? LlaveDeArchivoProtegido(File.ReadAllText(ruta), AbrirConDpapi) : null;
            }

            if (!OperatingSystem.IsWindows() && (File.GetUnixFileMode(ruta) & (UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
                | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute)) != 0)
            {
                return null;
            }

            var llave = File.ReadAllBytes(ruta);
            if (llave.Length == TamanoDeLlave)
            {
                return llave;
            }

            CryptographicOperations.ZeroMemory(llave);
            return null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
}
