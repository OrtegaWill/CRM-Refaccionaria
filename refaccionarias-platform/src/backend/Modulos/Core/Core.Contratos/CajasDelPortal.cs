using Plataforma.Compartido;

namespace Plataforma.Core.Contratos;

/// <summary>Una caja de la sucursal tal como la ve el portal (IT-694): su PC asignada (o nula), si está activa y si tiene un turno abierto.</summary>
public sealed record CajaDelPortalDto(Guid Id, string Clave, string Nombre, Guid? DispositivoId, bool Activa, bool TurnoAbierto);

/// <summary>
/// Las cajas de una sucursal para el portal central (SPEC-SYN-002 §10, SPEC-SYN-003 §6; IT-694, DEC-265). POS lo implementa en el central sobre su copia
/// (<c>pos_caja</c>, <c>pos_turno</c>); SYN lo consume para <c>GET /sucursales/{id}/cajas</c> y para la comprobación previa de <c>reasignarPc</c>. Así SYN no
/// lee tablas de POS ni POS depende de SYN. La empresa y la sucursal las da quien llama, ya validadas contra la sesión del portal.
/// </summary>
public interface ICajasDelPortal
{
    /// <summary>Las cajas de la sucursal, por clave e identificador.</summary>
    Task<IReadOnlyList<CajaDelPortalDto>> ListarAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion);

    /// <summary>
    /// Si la PC se puede pasar a <paramref name="cajaId"/> (o quitar de su caja, si es nulo) según la copia: caja ajena o inexistente,
    /// <c>core.no_existe</c>; turno abierto en la caja actual o en la destino, <c>pos.caja.con_turno_abierto</c>; destino con otra PC,
    /// <c>pos.caja.dispositivo_ya_asignado</c>; destino inactiva, <c>pos.caja.inactiva</c>. La misma caja es correcta (no hay cambio).
    /// </summary>
    Task<Resultado> ComprobarReasignacionAsync(Guid empresaId, Guid sucursalId, Guid pcId, Guid? cajaId, CancellationToken cancelacion);
}
