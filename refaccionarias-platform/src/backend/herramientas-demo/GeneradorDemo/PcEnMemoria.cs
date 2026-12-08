using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>
/// Una PC del generador: su identificador y su par ECDSA P-256, que vive solo en memoria y jamás se exporta ni se escribe (SPEC-DEMO-001 R5,
/// ADR-016). La firma es la del producto: SHA-256, IEEE P1363, base64url.
/// </summary>
public sealed class PcEnMemoria(Guid id, string nombre, ECDsa clave) : IDisposable
{
    public Guid Id { get; } = id;

    public string Nombre { get; } = nombre;

    public string X => Base64Url.EncodeToString(clave.ExportParameters(false).Q.X!);

    public string Y => Base64Url.EncodeToString(clave.ExportParameters(false).Q.Y!);

    public static ECDsa NuevaClave() => ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public string Firmar(string desafio) => Base64Url.EncodeToString(
        clave.SignData(Encoding.UTF8.GetBytes(desafio), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));

    public void Dispose() => clave.Dispose();
}
