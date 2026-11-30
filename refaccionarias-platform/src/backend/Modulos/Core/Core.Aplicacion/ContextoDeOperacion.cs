using Plataforma.Core.Contratos;

namespace Plataforma.Core.Aplicacion;

/// <summary>
/// Implementación del contexto de la operación (SPEC-CORE-001 §11). Vive en el alcance de la petición. Solo
/// <see cref="ValidarSesion"/> lo llena, después de comprobar el token: nadie más puede poner una sesión en él.
/// </summary>
public sealed class ContextoDeOperacion : IContextoOperacion
{
    public SesionActual? Sesion { get; private set; }

    internal void Establecer(SesionActual sesion) => Sesion = sesion;
}
