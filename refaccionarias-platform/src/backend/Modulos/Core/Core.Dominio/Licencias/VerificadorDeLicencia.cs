using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace Plataforma.Core.Dominio.Licencias;

/// <summary>Por qué se rechaza una licencia (SPEC-SYN-004 §8, errores).</summary>
public enum MotivoDeRechazo
{
    /// <summary>Firma, formato, cadena de llaves u otra organización: 422 <see cref="CodigosDeLicencia.NoValida"/>.</summary>
    NoValida,

    /// <summary>Número menor al instalado: 409 <see cref="CodigosDeLicencia.NumeroAnterior"/>.</summary>
    NumeroAnterior,
}

/// <summary>Códigos de error de la licencia (§8). Se trasladan a <c>ErroresCore</c> cuando exista la ruta (paso 4).</summary>
public static class CodigosDeLicencia
{
    public const string NoValida = "core.licencia.no_valida";
    public const string NumeroAnterior = "core.licencia.numero_anterior";
    public const string TopeAlcanzado = "core.licencia.tope_alcanzado";
    public const string ModuloNoContratado = "core.licencia.modulo_no_contratado";

    public static string De(MotivoDeRechazo motivo) => motivo == MotivoDeRechazo.NumeroAnterior ? NumeroAnterior : NoValida;
}

/// <summary>Resultado de verificar: la licencia, o el motivo y su explicación en palabras.</summary>
public sealed record VerificacionDeLicencia(Licencia? Licencia, MotivoDeRechazo? Motivo, string? Explicacion)
{
    public bool EsValida => Licencia is not null;

    internal static VerificacionDeLicencia Rechazo(string explicacion, MotivoDeRechazo motivo = MotivoDeRechazo.NoValida) =>
        new(null, motivo, explicacion);
}

/// <summary>Lo que la instalación ya sabe al verificar: su organización, el número instalado y las llaves anuladas que ya vio.</summary>
public sealed record ContextoDeVerificacion(Guid OrganizacionId, long? NumeroInstalado, IReadOnlyCollection<string> AnuladasConocidas);

/// <summary>
/// Verifica una licencia sin internet (SPEC-SYN-004 §6 y §9.1, paso 3). El archivo es un JSON
/// <c>{ documento, firma, emision: { documento, firma }, anuladas?: { documento, firma } }</c> con todos los valores en base64url:
/// la llave raíz firma la llave de emisión (<c>{ formato, llaveId, publica, desde, hasta }</c>, pública en SPKI base64) y la lista de
/// anuladas (<c>{ formato, llaves: [llaveId] }</c>); la llave de emisión firma los bytes exactos del documento. Firmas ECDSA P-256 con
/// SHA-256 en formato IEEE P1363 (ADR-016). Las raíces públicas (principal y reserva) entran como dato: ninguna llave en el código.
/// </summary>
public sealed class VerificadorDeLicencia
{
    /// <summary>Tope técnico del archivo, para no leer cualquier cosa.</summary>
    public const int TamanoMaximo = 1024 * 1024;

    private readonly IReadOnlyList<byte[]> _raices;

    /// <param name="raicesPublicas">Las llaves raíz públicas, en SPKI base64. Una que no se puede leer se ignora.</param>
    public VerificadorDeLicencia(IEnumerable<string> raicesPublicas)
    {
        ArgumentNullException.ThrowIfNull(raicesPublicas);
        _raices = [.. raicesPublicas.Select(LeerPublica).OfType<byte[]>()];
    }

    public VerificacionDeLicencia Verificar(string archivo, ContextoDeVerificacion contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        if (string.IsNullOrWhiteSpace(archivo) || archivo.Length > TamanoMaximo)
        {
            return VerificacionDeLicencia.Rechazo("El archivo está vacío o es demasiado grande.");
        }

        try
        {
            using var sobre = JsonDocument.Parse(archivo);
            return Verificar(sobre.RootElement, contexto);
        }
        catch (JsonException)
        {
            return VerificacionDeLicencia.Rechazo("El archivo no es una licencia.");
        }
    }

    private VerificacionDeLicencia Verificar(JsonElement sobre, ContextoDeVerificacion contexto)
    {
        if (sobre.ValueKind != JsonValueKind.Object
            || !Firmado(sobre, out var documento, out var firma)
            || !sobre.TryGetProperty("emision", out var emision)
            || !Firmado(emision, out var documentoDeLlave, out var firmaDeLlave))
        {
            return VerificacionDeLicencia.Rechazo("Al archivo le falta el documento, la firma o la llave de emisión.");
        }

        if (!FirmadoPorRaiz(documentoDeLlave, firmaDeLlave))
        {
            return VerificacionDeLicencia.Rechazo("La llave de emisión no está firmada por una llave raíz de la aplicación.");
        }

        var llave = LeerLlave(documentoDeLlave);
        if (llave is null)
        {
            return VerificacionDeLicencia.Rechazo("La llave de emisión no es válida.");
        }

        var anuladas = new HashSet<string>(contexto.AnuladasConocidas, StringComparer.Ordinal);
        if (sobre.TryGetProperty("anuladas", out var listaFirmada) && listaFirmada.ValueKind != JsonValueKind.Null)
        {
            if (!Firmado(listaFirmada, out var documentoDeAnuladas, out var firmaDeAnuladas)
                || !FirmadoPorRaiz(documentoDeAnuladas, firmaDeAnuladas)
                || LeerAnuladas(documentoDeAnuladas) is not { } recibidas)
            {
                return VerificacionDeLicencia.Rechazo("La lista de llaves anuladas no está firmada por una llave raíz.");
            }

            anuladas.UnionWith(recibidas);
        }

        if (anuladas.Contains(llave.Value.Id))
        {
            return VerificacionDeLicencia.Rechazo("La llave que firmó la licencia está anulada.");
        }

        if (!VerificarFirma(llave.Value.Publica, documento, firma))
        {
            return VerificacionDeLicencia.Rechazo("La firma no corresponde al documento: el archivo fue alterado o no lo emitió el central.");
        }

        var (licencia, motivo) = Licencia.Leer(documento);
        if (licencia is null)
        {
            return VerificacionDeLicencia.Rechazo(motivo!);
        }

        if (licencia.EmitidaEn < llave.Value.Desde || licencia.EmitidaEn > llave.Value.Hasta)
        {
            return VerificacionDeLicencia.Rechazo("La licencia se emitió fuera de la vigencia de su llave de emisión.");
        }

        if (licencia.OrganizacionId != contexto.OrganizacionId)
        {
            return VerificacionDeLicencia.Rechazo("La licencia es de otra organización.");
        }

        if (contexto.NumeroInstalado is { } instalado && licencia.Numero < instalado)
        {
            return VerificacionDeLicencia.Rechazo(
                $"La licencia {licencia.Numero.ToString(CultureInfo.InvariantCulture)} es anterior a la instalada ({instalado.ToString(CultureInfo.InvariantCulture)}).",
                MotivoDeRechazo.NumeroAnterior);
        }

        return new VerificacionDeLicencia(licencia, null, null);
    }

    private bool FirmadoPorRaiz(byte[] datos, byte[] firma) => _raices.Any(r => VerificarFirma(r, datos, firma));

    private static bool VerificarFirma(byte[] spki, byte[] datos, byte[] firma)
    {
        try
        {
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportSubjectPublicKeyInfo(spki, out _);
            return EsP256(ecdsa)
                && ecdsa.VerifyData(datos, firma, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }
        catch (Exception ex) when (ex is CryptographicException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    /// <summary>Solo la curva P-256 (ADR-016): hay otras curvas de 256 bits y el tamaño no las distingue.</summary>
    private static bool EsP256(ECDsa ecdsa)
    {
        var curva = ecdsa.ExportParameters(false).Curve;
        return curva.IsNamed && curva.Oid.Value == "1.2.840.10045.3.1.7";
    }

    private static byte[]? LeerPublica(string? base64)
    {
        if (string.IsNullOrWhiteSpace(base64))
        {
            return null;
        }

        try
        {
            var spki = Convert.FromBase64String(base64);
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportSubjectPublicKeyInfo(spki, out _);
            return EsP256(ecdsa) ? spki : null;
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or PlatformNotSupportedException)
        {
            return null;
        }
    }

    private static bool Firmado(JsonElement objeto, out byte[] documento, out byte[] firma)
    {
        documento = [];
        firma = [];
        if (objeto.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var d = Decodificar(objeto, "documento");
        var f = Decodificar(objeto, "firma");
        if (d is null || f is null || f.Length != 64)
        {
            return false;
        }

        documento = d;
        firma = f;
        return true;
    }

    private static byte[]? Decodificar(JsonElement objeto, string nombre)
    {
        if (!objeto.TryGetProperty(nombre, out var p) || p.ValueKind != JsonValueKind.String || string.IsNullOrEmpty(p.GetString()))
        {
            return null;
        }

        try
        {
            return Base64Url.DecodeFromChars(p.GetString());
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static (string Id, byte[] Publica, DateTimeOffset Desde, DateTimeOffset Hasta)? LeerLlave(byte[] utf8)
    {
        try
        {
            using var d = JsonDocument.Parse(utf8);
            var r = d.RootElement;
            if (r.ValueKind != JsonValueKind.Object
                || !EsFormato1(r)
                || Texto(r, "llaveId") is not { } id
                || LeerPublica(Texto(r, "publica")) is not { } publica
                || !Hora(Texto(r, "desde"), out var desde)
                || !Hora(Texto(r, "hasta"), out var hasta)
                || hasta < desde)
            {
                return null;
            }

            return (id, publica, desde, hasta);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static HashSet<string>? LeerAnuladas(byte[] utf8)
    {
        try
        {
            using var d = JsonDocument.Parse(utf8);
            var r = d.RootElement;
            if (r.ValueKind != JsonValueKind.Object || !EsFormato1(r) || !r.TryGetProperty("llaves", out var llaves) || llaves.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var resultado = new HashSet<string>(StringComparer.Ordinal);
            foreach (var llave in llaves.EnumerateArray())
            {
                if (llave.ValueKind != JsonValueKind.String || string.IsNullOrEmpty(llave.GetString()))
                {
                    return null;
                }

                resultado.Add(llave.GetString()!);
            }

            return resultado;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool EsFormato1(JsonElement o) =>
        o.TryGetProperty("formato", out var f) && f.ValueKind == JsonValueKind.Number && f.TryGetInt32(out var formato) && formato == 1;

    private static string? Texto(JsonElement o, string nombre) =>
        o.TryGetProperty(nombre, out var p) && p.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(p.GetString()) ? p.GetString() : null;

    private static bool Hora(string? texto, out DateTimeOffset valor)
    {
        valor = default;
        return texto is not null
            && DateTimeOffset.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out valor);
    }
}
