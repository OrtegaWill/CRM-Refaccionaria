namespace Plataforma.Inventarios.Contratos;

/// <summary>
/// Cuerpo de los eventos de la red de sucursales, versión 1 (SPEC-INV-003 §5.2; IT-452, contrato congelado antes de programar los casos de uso, L5). Se serializa con las opciones
/// de la API (camelCase, enumerados en camelCase, horas en tiempo universal, cantidades con cuatro decimales). Ningún evento de la red lleva costo, salvo
/// <c>CostoEnvio</c> del traspaso entre sucursales de la misma empresa (RP-INV-07). Quien los publica: IN2 a IN5; <c>inv.existencia.publicada</c>, IT-452.
/// </summary>
public static class CargasDeEventosDeRed
{
    public const int Version = 1;
}

/// <summary><c>inv.existencia.publicada</c>: el disponible (existencia menos reservado, sin tránsito) de cada concepto que cambió desde el último corte. Sin costos.</summary>
public sealed record CargaExistenciaPublicada(Guid SucursalId, DateTimeOffset FechaCorte, IReadOnlyList<ConceptoPublicado> Conceptos);

public sealed record ConceptoPublicado(Guid ConceptoId, decimal Disponible);

/// <summary><c>inv.solicitud_red.registrada</c>, <c>.cancelada</c> y <c>.rechazada</c>: la solicitud completa y su estado (<c>solicitada</c>, <c>cancelada</c>, <c>rechazada</c>).</summary>
public sealed record CargaSolicitudRed(
    Guid SolicitudId, string Folio, Guid SucursalOrigenId, Guid SucursalDestinoId, Guid AlmacenDestinoId, string Estado, string? Motivo,
    IReadOnlyList<LineaDeSolicitudRed> Lineas, Guid? ActorId, DateTimeOffset Ocurrio);

public sealed record LineaDeSolicitudRed(Guid ConceptoId, decimal Cantidad);

/// <summary><c>inv.traspaso.enviado</c> entre sucursales: lo que el destino necesita para crear su copia. <c>SolicitudId</c> es nulo sin solicitud. <c>CostoEnvio</c> es el costo promedio del origen al enviar.</summary>
public sealed record CargaTraspasoEnviadoRed(
    Guid TraspasoId, string Folio, Guid SucursalDestinoId, Guid? SolicitudId, string Estado, string? Motivo, DateTimeOffset EnviadoEn, IReadOnlyList<LineaDeTraspasoEnviado> Lineas);

public sealed record LineaDeTraspasoEnviado(Guid LineaId, Guid ConceptoId, decimal CantidadSolicitada, decimal CantidadEnviada, decimal CostoEnvio);

/// <summary>
/// <c>inv.traspaso.recibido</c>: la recepción del destino, para que el origen refleje <c>recibidoParcial</c> o <c>recibido</c>. Las cantidades por línea son las de esa recepción y las acumuladas.
/// <c>AlmacenId</c>, <c>RecepcionLineaId</c> y <c>MovimientoId</c> (IT-522, opcionales: SPEC-SYN-002 §9.2) son las filas de <c>inv_recepcion_red[_linea]</c> para el central (§7.3);
/// <c>MovimientoId</c> es nulo si la línea llegó toda dañada.
/// </summary>
public sealed record CargaTraspasoRecibidoRed(
    Guid TraspasoId, Guid RecepcionId, Guid SucursalOrigenId, string Estado, DateTimeOffset RecibidoEn, IReadOnlyList<LineaDeTraspasoRecibido> Lineas, Guid? AlmacenId = null);

public sealed record LineaDeTraspasoRecibido(
    Guid LineaId, Guid ConceptoId, decimal CantidadRecibida, decimal CantidadDanada, decimal AcumuladaRecibida, decimal AcumuladaDanada, Guid? RecepcionLineaId = null, Guid? MovimientoId = null);

/// <summary><c>inv.traspaso.cerrado</c>: el estado final del origen, la diferencia y el ajuste que la documenta (nulo si no hubo).</summary>
public sealed record CargaTraspasoCerradoRed(
    Guid TraspasoId, Guid SucursalDestinoId, Guid? SolicitudId, string Estado, Guid? AjusteId, DateTimeOffset CerradoEn, IReadOnlyList<LineaDeTraspasoCerrado> Lineas);

public sealed record LineaDeTraspasoCerrado(Guid LineaId, Guid ConceptoId, decimal CantidadEnviada, decimal CantidadRecibida, decimal CantidadDanada, decimal Diferencia);
