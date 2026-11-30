namespace Plataforma.Core.Dominio;

/// <summary>
/// Quién actúa y desde qué dispositivo. Mientras no exista la sesión (IT-005), el caso de uso lo recibe como parámetro;
/// después lo toma del contexto de la operación (BR-CORE-002).
/// </summary>
public sealed record OrigenDelCambio(Guid? UsuarioId, Guid? DispositivoId)
{
    public static OrigenDelCambio Anonimo { get; } = new(null, null);
}
