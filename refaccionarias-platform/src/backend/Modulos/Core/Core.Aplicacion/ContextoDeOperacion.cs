using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Aplicacion;

/// <summary>
/// Implementación del contexto de la operación (SPEC-CORE-001 §11). Vive en el alcance de la petición. Solo
/// <see cref="ValidarSesion"/> lo llena, después de comprobar el token: nadie más puede poner una sesión en él.
/// </summary>
public sealed class ContextoDeOperacion(IConexionOperacion operacion) : IContextoOperacion
{
    public SesionActual? Sesion { get; private set; }

    internal void Establecer(SesionActual sesion)
    {
        Sesion = sesion;

        // La bitácora automática toma de aquí quién y dónde (SPEC-CORE-002 §11).
        var auditoria = operacion.Auditoria;
        auditoria.UsuarioId = sesion.UsuarioId;
        auditoria.DispositivoId = sesion.DispositivoId == Guid.Empty ? null : sesion.DispositivoId;
        auditoria.EmpresaId = sesion.EmpresaId;
        auditoria.SucursalId = sesion.SucursalId;
    }
}
