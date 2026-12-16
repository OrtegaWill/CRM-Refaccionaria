namespace Plataforma.Core.Contratos;

/// <summary>
/// Evento <c>core.sesion.registrada</c> v1 (enmienda de administración de PCs, «Historial de accesos»; IT-690). Lo publica la sucursal en la misma transacción que escribe en
/// <c>core_sesion</c>: al iniciar, en cada rechazo con sucursal conocida y en cada cierre. Las renovaciones y los rechazos sin sucursal no se publican.
/// Cuerpo: <c>{sesionId, sucursalId, dispositivoId, usuarioId|null, resultado, motivo, ocurrio}</c>. Nunca lleva el nombre de acceso tecleado, IP, navegador ni datos de token.
/// </summary>
public static class EventoDeSesionRegistrada
{
    public const string Tipo = "core.sesion.registrada";
    public const int Version = 1;

    public const string Iniciada = "iniciada";
    public const string Cerrada = "cerrada";
    public const string Rechazada = "rechazada";

    /// <summary>Largo máximo del motivo (columna <c>core_acceso_de_sucursal.motivo</c>).</summary>
    public const int LongitudMaximaDelMotivo = 60;

    /// <summary>Tamaño máximo de una página de <see cref="IAccesosDeSucursal.ListarDePcAsync"/>.</summary>
    public const int TamanoMaximo = 200;
}

/// <summary>Cuerpo del evento <c>core.sesion.registrada</c> v1. <paramref name="Resultado"/>: <c>iniciada</c>, <c>cerrada</c> o <c>rechazada</c>; <paramref name="Motivo"/> es un código; nulo solo en <c>iniciada</c>, que no tiene motivo (igual que <c>core_sesion</c>).</summary>
public sealed record CuerpoDeSesionRegistrada(
    Guid SesionId, Guid SucursalId, Guid DispositivoId, Guid? UsuarioId, string Resultado, string? Motivo, DateTimeOffset Ocurrio);

/// <summary>Un acceso de una PC tal como lo guarda el central. <paramref name="Id"/> es el id del evento que lo trajo; el nombre de la persona no viaja (O4).</summary>
public sealed record AccesoDePc(
    Guid Id, Guid SucursalId, Guid DispositivoId, Guid SesionId, Guid? UsuarioId, string Resultado, string? Motivo, DateTimeOffset Ocurrio);

/// <summary>Posición de la página siguiente: los accesos estrictamente anteriores a (<paramref name="Ocurrio"/>, <paramref name="Id"/>).</summary>
public sealed record CursorDeAccesos(DateTimeOffset Ocurrio, Guid Id);

/// <summary>
/// Consulta, en el central, del historial de accesos de una PC (IT-690). Filtra siempre por la empresa dada (BR-CORE-001): una PC de otra empresa sale vacía.
/// Del más reciente al más antiguo, con orden total (ocurrio, id); a lo más <see cref="EventoDeSesionRegistrada.TamanoMaximo"/> por página.
/// Quien llama comprueba el permiso y que la PC sea de la empresa y la sucursal.
/// </summary>
public interface IAccesosDeSucursal
{
    Task<IReadOnlyList<AccesoDePc>> ListarDePcAsync(
        Guid empresaId, Guid sucursalId, Guid dispositivoId, CursorDeAccesos? antesDe, int tamano, CancellationToken cancelacion);
}
