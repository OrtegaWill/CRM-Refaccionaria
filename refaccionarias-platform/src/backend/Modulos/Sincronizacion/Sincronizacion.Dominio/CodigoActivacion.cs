using System.Security.Cryptography;
using System.Text;

namespace Plataforma.Sincronizacion.Dominio;

/// <summary>
/// Código de activación de una PC: 8 dígitos, un solo uso, 15 minutos (SPEC-SYN-001 §7). Solo se guarda su resumen SHA-256: el
/// código en claro se entrega una vez a quien lo genera y no queda en la base.
/// </summary>
public sealed class CodigoActivacion : EntidadDeSincronizacion
{
    public const int Digitos = 8;
    public static readonly TimeSpan Vigencia = TimeSpan.FromMinutes(15);

    private CodigoActivacion()
    {
    }

    public Guid PcId { get; private set; }

    public byte[] Resumen { get; private set; } = [];

    public DateTimeOffset VenceEn { get; private set; }

    public DateTimeOffset? UsadoEn { get; private set; }

    /// <summary>Genera un código nuevo de 8 dígitos con el generador criptográfico.</summary>
    public static string GenerarTexto() =>
        RandomNumberGenerator.GetInt32(0, 100_000_000).ToString("D8", System.Globalization.CultureInfo.InvariantCulture);

    public static bool TieneForma(string? codigo) =>
        codigo is { Length: Digitos } && codigo.All(c => c is >= '0' and <= '9');

    public static byte[] Resumir(string codigo) => SHA256.HashData(Encoding.UTF8.GetBytes(codigo));

    public static CodigoActivacion Crear(Guid id, Guid pcId, string codigo, DateTimeOffset ahora, OrigenDelCambio origen)
    {
        var entidad = new CodigoActivacion { PcId = pcId, Resumen = Resumir(codigo), VenceEn = ahora + Vigencia };
        entidad.MarcarCreada(id, ahora, origen);
        return entidad;
    }

    /// <summary>
    /// Código creado desde su resumen (IT-693; enmienda de PCs, Alta): lo generó el central, que muestra el código una sola vez; a la sucursal solo
    /// llega el SHA-256 y la hora de vencimiento de la orden (hora del central), que se respeta tal cual y no se recalcula con la hora de llegada.
    /// </summary>
    public static CodigoActivacion CrearConResumen(Guid id, Guid pcId, byte[] resumen, DateTimeOffset venceEn, DateTimeOffset ahora, OrigenDelCambio origen)
    {
        ArgumentNullException.ThrowIfNull(resumen);
        if (resumen.Length != SHA256.HashSizeInBytes)
        {
            throw new ArgumentException("El resumen del código debe ser un SHA-256 (32 bytes).", nameof(resumen));
        }

        var entidad = new CodigoActivacion { PcId = pcId, Resumen = [.. resumen], VenceEn = venceEn };
        entidad.MarcarCreada(id, ahora, origen);
        return entidad;
    }

    public bool Vigente(DateTimeOffset ahora) => UsadoEn is null && VenceEn > ahora;

    public void Usar(DateTimeOffset ahora, OrigenDelCambio origen)
    {
        UsadoEn = ahora;
        MarcarCambiada(ahora, origen);
    }

    /// <summary>Anula un código sin usar al generar otro para la misma PC: vence en este momento.</summary>
    public void Anular(DateTimeOffset ahora, OrigenDelCambio origen)
    {
        VenceEn = ahora;
        MarcarCambiada(ahora, origen);
    }
}
