namespace Plataforma.Sincronizacion.Dominio;

/// <summary>
/// La huella de un equipo: el SHA-256 de su certificado, 32 bytes exactos (ADR-018, decisión 1). No conoce el certificado ni sus tipos:
/// la huella la calcula el anfitrión desde la conexión TLS (IT-842) y llega aquí ya calculada. No es un secreto.
/// </summary>
public sealed class HuellaDeEquipo : IEquatable<HuellaDeEquipo>
{
    public const int Longitud = 32;

    private readonly byte[] _bytes;

    private HuellaDeEquipo(byte[] bytes)
    {
        _bytes = bytes;
    }

    /// <summary>Una copia de los 32 bytes.</summary>
    public byte[] Bytes => [.. _bytes];

    /// <summary>Crea la huella; nulo si no son exactamente 32 bytes. Guarda una copia: cambiar el arreglo original no la altera.</summary>
    public static HuellaDeEquipo? Crear(byte[]? bytes) =>
        bytes is { Length: Longitud } ? new HuellaDeEquipo([.. bytes]) : null;

    public bool Equals(HuellaDeEquipo? otra) => otra is not null && _bytes.AsSpan().SequenceEqual(otra._bytes);

    public override bool Equals(object? obj) => Equals(obj as HuellaDeEquipo);

    public override int GetHashCode()
    {
        var codigo = new HashCode();
        codigo.AddBytes(_bytes);
        return codigo.ToHashCode();
    }
}

/// <summary>Dónde vive la llave privada del equipo (ADR-018): en el TPM, en el proveedor de software del sistema o en un archivo (teléfonos, fase 2) o en el Secure Enclave de una Mac (IT-861, syn/0030; DEC-276: no exportable).</summary>
public enum ProteccionDeLlave
{
    Tpm,
    Software,
    Archivo,
    Enclave,
}

public static class ProteccionDeLlaves
{
    /// <summary>El texto que se guarda en <c>syn_dispositivo.proteccion</c>.</summary>
    public static string Nombre(ProteccionDeLlave proteccion) => proteccion switch
    {
        ProteccionDeLlave.Tpm => "tpm",
        ProteccionDeLlave.Software => "software",
        ProteccionDeLlave.Archivo => "archivo",
        ProteccionDeLlave.Enclave => "enclave",
        _ => throw new ArgumentOutOfRangeException(nameof(proteccion)),
    };

    public static ProteccionDeLlave DeNombre(string nombre) => nombre switch
    {
        "tpm" => ProteccionDeLlave.Tpm,
        "software" => ProteccionDeLlave.Software,
        "archivo" => ProteccionDeLlave.Archivo,
        "enclave" => ProteccionDeLlave.Enclave,
        _ => throw new ArgumentOutOfRangeException(nameof(nombre)),
    };
}
