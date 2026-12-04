using Plataforma.Fiscal.Aplicacion.Proveedores;

namespace Plataforma.Fiscal.Aplicacion.Cola;

/// <summary>
/// La única puerta manual de la recuperación (SPEC-FIS-001 §6.1 punto 8, caso 4): <c>POST /comprobantes/{id}/resolver</c> la usa con el comprobante y su entrada ya bloqueados. Reutiliza la
/// verificación del XML recibido y el nuevo armado de la cola, para que un timbre manual y uno automático queden igual.
/// </summary>
public sealed partial class ProcesadorDeCola
{
    /// <summary>Resultado de <c>fis_cola.ultima_falla</c> y de la bitácora fiscal cuando una persona declara que no se timbró.</summary>
    public const string MotivoResueltoNoTimbrado = "resueltoNoTimbrado";

    /// <summary>«timbrado»: el XML descargado se verifica como cualquier respuesta; si no es nuestro sello o no trae el folio capturado, queda por confirmar con atención.</summary>
    internal async Task ResolverConXmlAsync(Guid colaId, Guid empresaId, Guid sucursalId, Guid comprobanteId, byte[] descargado, string uuid, DateTimeOffset ahora, CancellationToken ct)
    {
        var e = new Entrada(colaId, empresaId, sucursalId, comprobanteId);
        var envio = await EnvioAsync(e, ct) ?? throw new InvalidOperationException("El comprobante no tiene XML sellado.");
        await RecibidoAsync(e, ReferenciaDeEnvio.De(comprobanteId), envio, descargado, "resuelto", 0, ahora, uuid, ct);
    }

    /// <summary>«noTimbrado»: una persona comprobó que no existe; vuelve a pendiente con fecha y sello nuevos y el mismo folio interno.</summary>
    internal Task<Compartido.Resultado> ResolverNoTimbradoAsync(Guid colaId, Guid empresaId, Guid sucursalId, Guid comprobanteId, DateTimeOffset ahora, CancellationToken ct) =>
        RearmarAsync(new Entrada(colaId, empresaId, sucursalId, comprobanteId), MotivoResueltoNoTimbrado, ahora, ct);
}
