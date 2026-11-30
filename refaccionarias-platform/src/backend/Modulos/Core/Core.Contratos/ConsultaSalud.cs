namespace Plataforma.Core.Contratos;

/// <summary>Estado del servidor. Solo valores fijos: nunca cadenas de conexión, versiones ni mensajes de error.</summary>
public sealed record EstadoSalud(string Estado, string Servidor, string BaseDatos)
{
    public const string Ok = "ok";
    public const string Degradado = "degradado";
    public const string NoDisponible = "no-disponible";

    public static EstadoSalud Compuesto(bool baseDatosDisponible) => new(
        baseDatosDisponible ? Ok : Degradado,
        Ok,
        baseDatosDisponible ? Ok : NoDisponible);
}

/// <summary>Consulta de salud (catalogo-api: GET /core/salud).</summary>
public interface IConsultaSalud
{
    Task<EstadoSalud> ConsultarAsync(CancellationToken cancelacion);
}
