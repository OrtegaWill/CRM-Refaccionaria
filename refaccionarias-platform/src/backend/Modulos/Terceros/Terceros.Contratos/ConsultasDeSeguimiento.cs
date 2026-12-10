using Plataforma.Compartido;

namespace Plataforma.Terceros.Contratos;

/// <summary>De qué empresa y sucursales se consulta. Sin sesión: llegan como datos de quien llama, que ya comprobó permiso y alcance (BR-CORE-001, BR-CORE-002).</summary>
public sealed record AlcanceDeIndicadoresDeSeguimiento(Guid EmpresaId, IReadOnlyList<Guid> SucursalIds);

/// <summary>
/// Oportunidades abiertas de una etapa en una moneda, al momento. Nunca se suman monedas distintas. Una etapa abierta y activa sin oportunidades viene una vez con <c>Moneda</c> nula y ceros.
/// </summary>
public sealed record OportunidadesDeEtapaParaReporte(Guid EtapaId, string Etapa, int Orden, string? Moneda, int Oportunidades, decimal ImporteEstimado);

/// <summary>Un cliente con compra anterior y ninguna reciente, con su última compra.</summary>
public sealed record ClienteSinCompraParaReporte(Guid TerceroId, string Cliente, CompraDeTercero UltimaCompra);

/// <summary>Las tareas abiertas de un responsable que vencen dentro del plazo pedido.</summary>
public sealed record ActividadesDeResponsableParaReporte(Guid ResponsableId, int Actividades, int VencenHoy, DateOnly ProximoVencimiento);

/// <summary>
/// Consultas de seguimiento para REP (SPEC-REP-002 §5.4 y §6.2; FR-CRM-014). Las implementa CRM sobre sus tablas; las compras las toma de <see cref="IComprasDeTerceros"/> sin conocer a VEN.
/// Solo lectura (BR-REP-001).
/// </summary>
public interface IConsultasSeguimiento
{
    /// <summary>Número e importe estimado de las oportunidades abiertas por etapa y moneda, por orden de etapa.</summary>
    Task<IReadOnlyList<OportunidadesDeEtapaParaReporte>> OportunidadesPorEtapaAsync(AlcanceDeIndicadoresDeSeguimiento alcance, CancellationToken cancelacion);

    /// <summary>
    /// Terceros activos con rol cliente que compraron alguna vez en las sucursales del alcance y no en los últimos <paramref name="dias"/> días (una compra de hace N días ya no es reciente).
    /// Quien nunca compró no entra. Valor nulo: ningún módulo que ofrezca compras está habilitado en la empresa. Falla si hay demasiados terceros que recorrer.
    /// </summary>
    Task<Resultado<IReadOnlyList<ClienteSinCompraParaReporte>?>> ClientesSinCompraAsync(AlcanceDeIndicadoresDeSeguimiento alcance, DateOnly hoy, int dias, CancellationToken cancelacion);

    /// <summary>Tareas abiertas con fecha compromiso de <paramref name="hoy"/> a <paramref name="hoy"/> + <paramref name="dias"/>, ambas incluidas, por responsable. Las ya vencidas no entran.</summary>
    Task<IReadOnlyList<ActividadesDeResponsableParaReporte>> ActividadesPorVencerAsync(AlcanceDeIndicadoresDeSeguimiento alcance, DateOnly hoy, int dias, CancellationToken cancelacion);
}
