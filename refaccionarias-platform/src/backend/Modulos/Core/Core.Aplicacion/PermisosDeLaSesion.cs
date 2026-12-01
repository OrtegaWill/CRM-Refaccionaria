using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion;

/// <summary>
/// Permisos de la sesión de la petición (SPEC-CORE-001 §6, punto 3 y §8). Lee las asignaciones del usuario con lo que concede
/// cada rol y las evalúa contra la sucursal de la sesión. No hay caché entre peticiones: «cambio de rol: efecto inmediato».
/// Dentro de una petición se calcula una sola vez.
/// </summary>
public sealed class PermisosDeLaSesion(
    IContextoOperacion contexto, IRepositorioAsignaciones asignaciones, IPermisosDeAdministracion administracion) : IPermisos
{
    private ConjuntoDePermisos? _calculado;

    public async Task<ConjuntoDePermisos> DeLaSesionAsync(CancellationToken cancelacion)
    {
        if (_calculado is not null)
        {
            return _calculado;
        }

        var sesion = contexto.SesionRequerida;
        var evaluables = await asignaciones.EvaluablesDelUsuarioAsync(sesion.UsuarioId, cancelacion);
        _calculado = EvaluadorDePermisos.Evaluar(
            new UbicacionEvaluable(sesion.SucursalId, sesion.EmpresaId, sesion.OrganizacionId), evaluables, administracion.ExigeAlcanceDeEmpresa);
        return _calculado;
    }

    public async Task<bool> TieneAsync(string permiso, CancellationToken cancelacion) =>
        (await DeLaSesionAsync(cancelacion)).Tiene(permiso);
}

/// <summary>
/// Implementación de omisión del paso «módulo habilitado» del canal: deja pasar todo. La habilitación por empresa y sucursal es de
/// SPEC-CORE-002, que registra la suya en su lugar.
/// </summary>
public sealed class TodosLosModulosHabilitados : IModulosHabilitados
{
    public Task<bool> EstaHabilitadoAsync(string codigoModulo, SesionActual sesion, CancellationToken cancelacion) => Task.FromResult(true);
}

/// <summary>
/// Tope a la escritura de intentos de acceso rechazados (IT-005, m1). Una terminal puede escribir hasta
/// <c>RechazosPorVentana</c> rechazos en cada ventana de tiempo; los siguientes no se escriben, y la respuesta es la misma. Así
/// quien no se ha autenticado no puede llenar la base de historial. Una sola instancia atiende a todo el servidor; las terminales
/// no reconocidas comparten un cupo. Ventana fija y en memoria: se reinicia con el servidor.
/// </summary>
public sealed class LimitadorDeRechazos
{
    /// <summary>Cupo de las terminales que no se reconocen (sin token, desconocido o sin sucursal).</summary>
    public const string TerminalDesconocida = "terminal-desconocida";

    private const int EntradasMaximasAntesDeLimpiar = 10_000;

    private readonly object _candado = new();
    private readonly Dictionary<string, (DateTimeOffset Inicio, int Cuenta)> _ventanas = [];

    /// <returns>Verdadero si el rechazo se puede escribir; falso si la terminal ya llegó al límite de la ventana.</returns>
    public bool Permitir(string terminal, DateTimeOffset ahora, int limite, TimeSpan ventana)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(terminal);
        lock (_candado)
        {
            if (_ventanas.Count > EntradasMaximasAntesDeLimpiar)
            {
                foreach (var vencida in _ventanas.Where(v => ahora - v.Value.Inicio >= ventana).Select(v => v.Key).ToList())
                {
                    _ventanas.Remove(vencida);
                }
            }

            if (!_ventanas.TryGetValue(terminal, out var actual) || ahora - actual.Inicio >= ventana)
            {
                _ventanas[terminal] = (ahora, 1);
                return limite >= 1;
            }

            if (actual.Cuenta >= limite)
            {
                return false;
            }

            _ventanas[terminal] = (actual.Inicio, actual.Cuenta + 1);
            return true;
        }
    }
}
