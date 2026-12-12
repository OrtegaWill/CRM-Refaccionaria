using Plataforma.Taller.Dominio;

namespace Plataforma.Taller.Aplicacion;

// Cancelar la orden y clasificar lo que no regresa (SPEC-TAL-001 §6 «Cancelar»; SPEC-TAL-004 §6.1 punto 9; IT-531, OC-16). Sin precios ni costos.

public sealed record CancelarOrdenPeticion(string? Motivo, Guid? AutorizacionId, int? Version);

public sealed record ClasificarConsumoPeticion(IReadOnlyList<ConsumoPorClasificar>? Consumos, Guid? AutorizacionId, int? Version);

/// <summary>Una fila de <c>tal_consumo_no_cobrado</c> (sin importes): es también el cuerpo de <c>tal.consumo.clasificado</c>.</summary>
public sealed record ConsumoNoCobradoDto(Guid Id, Guid OrdenId, Guid LineaId, decimal Cantidad, string Clasificacion, string Motivo, Guid? AutorizacionId, DateTimeOffset CreadoEn);

/// <summary>Respuesta de clasificar: las filas insertadas, el estado de la orden (camelCase) y su versión nueva.</summary>
public sealed record ClasificarConsumoRespuesta(IReadOnlyList<ConsumoNoCobradoDto> Consumos, string EstadoOrden, int Version);

/// <summary>La cancelación de una orden cancelada (<c>OrdenDetalle.cancelacion</c>).</summary>
public sealed record CancelacionDeOrden(string Motivo, Guid? AutorizacionId, DateTimeOffset CanceladaEn);
