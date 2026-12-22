namespace Plataforma.Core.Contratos;

/// <summary>
/// Qué tan al día está una sucursal vista desde el central (SPEC-SYN-003 §6, NFR-SIN-03; IT-761). <see cref="Estado"/> es el estado único que calcula SYN
/// («alDia», «atrasada», «sinConexion», «conError», «actualizacionNecesaria» o «sinEnlace»); lo que la sucursal no ha informado va nulo, nunca cero (BR-REP-001).
/// </summary>
public sealed record FrescuraDeSucursalDto(Guid SucursalId, long? AplicadoHasta, DateTimeOffset? UltimaConexion, string Estado);

/// <summary>Contrato de CORE que implementa SYN: así INV y REP piden la frescura sin leer tablas de SYN (regla 3 de CLAUDE.md).</summary>
public interface IFrescuraDeSucursales
{
    /// <summary>La frescura de cada sucursal dada de la empresa, en el mismo orden. La que no tiene enlace sale con <c>sinEnlace</c> y valores nulos, nunca omitida.</summary>
    Task<IReadOnlyList<FrescuraDeSucursalDto>> ConsultarAsync(Guid empresaId, IReadOnlyList<Guid> sucursalIds, CancellationToken cancelacion);
}
