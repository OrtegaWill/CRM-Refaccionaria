namespace Plataforma.Core.Contratos;

/// <summary>
/// La zona horaria del negocio de la sucursal de la operación y la fecha local de un instante con ella. La zona es la que se capturó en la primera
/// configuración (dato de la empresa a la que pertenece la sucursal, IANA); funciona igual en Windows y en Linux. Un módulo que necesita «el día de hoy»
/// (turnos, folios por fecha, cortes) la pide aquí en lugar de usar la hora del servidor.
/// </summary>
public interface IZonaDeLaSucursal
{
    /// <summary>El identificador IANA de la zona de la sucursal de la sesión (por ejemplo <c>America/Bogota</c>).</summary>
    Task<string> ZonaHorariaAsync(CancellationToken cancelacion);

    /// <summary>La fecha local de <paramref name="instante"/> en la zona de la sucursal de la sesión.</summary>
    Task<DateOnly> FechaLocalAsync(DateTimeOffset instante, CancellationToken cancelacion);

    /// <summary>
    /// La fecha local de <paramref name="instante"/> en la zona de una sucursal dada, sin necesitar sesión (tareas programadas). Una sucursal que no existe cuenta como UTC.
    /// </summary>
    Task<DateOnly> FechaLocalDeSucursalAsync(Guid empresaId, Guid sucursalId, DateTimeOffset instante, CancellationToken cancelacion);
}
