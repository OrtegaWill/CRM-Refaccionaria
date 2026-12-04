namespace Plataforma.Core.Contratos;

/// <summary>Un día local del periodo y sus límites en instantes. <see cref="Fin"/> está excluido (SPEC-REP-001 §6.1 punto 1).</summary>
public sealed record DiaDelPeriodo(DateOnly Fecha, DateTimeOffset Inicio, DateTimeOffset Fin);

/// <summary>
/// Un periodo de calendario, inclusivo en sus dos extremos, en la zona de la sucursal. Una fila pertenece al periodo si <c>creado_en &gt;= Inicio</c> y
/// <c>creado_en &lt; FinExcluido</c>; el día de una fila sale de <see cref="Dias"/>, nunca del día UTC.
/// </summary>
public sealed record PeriodoDeReporte(DateOnly Desde, DateOnly Hasta, string Zona, IReadOnlyList<DiaDelPeriodo> Dias)
{
    public DateTimeOffset Inicio => Dias[0].Inicio;

    public DateTimeOffset FinExcluido => Dias[^1].Fin;
}

/// <summary>El alcance con que un módulo atiende un reporte: lo arma REP con la sesión o con la exportación guardada, nunca con lo que envía el cliente.</summary>
public sealed record AlcanceDeReporte(Guid EmpresaId, IReadOnlyList<Guid> SucursalIds, Guid? SoloUsuarioId, bool ConCosto);

/// <summary>Página pedida a un módulo: cuántas filas saltar, cuántas tomar y la clave de orden ya validada por REP (<c>-</c> para descendente).</summary>
public sealed record PaginaDeReporte(int Saltar, int Tomar, string? Orden);

/// <summary>Las filas de una página, el total de filas del filtro y los totales de TODO el filtro (no de la página).</summary>
public sealed record FilasDeReporte<TFila, TTotales>(IReadOnlyList<TFila> Filas, int Total, TTotales Totales);

/// <summary>Convierte fechas de calendario en instantes con la zona de la empresa de la sucursal (SPEC-REP-001 §6.1 punto 1). Sin sesión: la usa también la tarea en segundo plano.</summary>
public interface IPeriodosDeReporte
{
    Task<PeriodoDeReporte> ResolverAsync(Guid empresaId, Guid sucursalId, DateOnly desde, DateOnly hasta, CancellationToken cancelacion);
}

/// <summary>
/// Quién resolvió las autorizaciones que muestra un reporte (<see cref="IAutorizaciones.ResolucionesAsync"/> sin sesión: lo usa también la tarea en segundo plano). La empresa y la sucursal salen de la
/// sesión o de la exportación guardada, nunca de lo que envía el cliente. Las de otra empresa o sucursal, o sin resolver, no aparecen.
/// </summary>
public interface IResolucionesParaReportes
{
    Task<IReadOnlyDictionary<Guid, ResolucionDeAutorizacion>> ResolucionesAsync(Guid empresaId, Guid sucursalId, IReadOnlyCollection<Guid> autorizacionIds, CancellationToken cancelacion);
}

/// <summary>Las sucursales de la empresa donde un usuario tiene un permiso (alcance de empresa de los reportes).</summary>
public interface IAlcanceDeConsulta
{
    Task<IReadOnlyList<Guid>> SucursalesConPermisoAsync(Guid usuarioId, Guid empresaId, string permiso, CancellationToken cancelacion);

    /// <returns>Todos los permisos que el usuario tiene hoy en esa sucursal de la empresa; vacío si la sucursal es de otra empresa o está de baja.</returns>
    Task<IReadOnlySet<string>> PermisosEnSucursalAsync(Guid usuarioId, Guid empresaId, Guid sucursalId, CancellationToken cancelacion);
}

/// <summary>
/// Archivos que el sistema genera para una persona (la exportación de un reporte): se guardan sin vínculo a ninguna entidad, de modo que <c>GET /core/archivos/{id}</c> no los publica,
/// y su contenido se puede borrar al caducar conservando la fila (SPEC-REP-001 §6.1 punto 4, T7). Sin sesión: lo usa también la tarea en segundo plano.
/// </summary>
public interface IArchivosGenerados
{
    /// <returns>El identificador del archivo guardado; el contenido nunca sobrescribe a otro.</returns>
    Task<Guid> GuardarAsync(Guid empresaId, Guid sucursalId, Guid usuarioId, Stream contenido, string nombre, string tipo, CancellationToken cancelacion);

    /// <returns>El contenido, o nulo si el archivo no existe, es de otra empresa o ya se borró su contenido.</returns>
    Task<Stream?> AbrirAsync(Guid empresaId, Guid archivoId, CancellationToken cancelacion);

    /// <summary>Borra el contenido del disco y conserva la fila. Repetirlo no falla.</summary>
    Task BorrarContenidoAsync(Guid empresaId, Guid archivoId, CancellationToken cancelacion);
}
