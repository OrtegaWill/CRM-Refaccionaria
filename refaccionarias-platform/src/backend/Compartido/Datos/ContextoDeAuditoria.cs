namespace Plataforma.Compartido.Datos;

/// <summary>
/// Lo que la bitácora automática necesita saber de la operación en curso y que el dato que se guarda no trae: quién, dónde y bajo
/// qué correlación y autorización (SPEC-CORE-002 §11). Vive en <see cref="IConexionOperacion"/>, de modo que lo llenan el canal de
/// peticiones y la validación de la sesión, y lo lee el interceptor de la capa de datos de cualquier módulo. Una operación sin sesión
/// (un comando del servidor) lo deja vacío.
/// </summary>
public sealed class ContextoDeAuditoria
{
    public Guid? UsuarioId { get; set; }

    public Guid? DispositivoId { get; set; }

    public Guid? EmpresaId { get; set; }

    public Guid? SucursalId { get; set; }

    /// <summary>Correlación de la petición (<c>X-Correlacion</c>); vacía si la operación no nació de una petición.</summary>
    public string? Correlacion { get; set; }

    /// <summary>La autorización que respalda lo que esta operación hace (BR-CORE-004); nula si no hay.</summary>
    public Guid? AutorizacionId { get; set; }
}
