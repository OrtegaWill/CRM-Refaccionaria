using Plataforma.Core.Contratos;

namespace Plataforma.Core.Dominio;

/// <summary>Un permiso de un rol, con el límite que ese rol le pone (nulo: sin límite).</summary>
public sealed record ConcesionDeRol(string Permiso, decimal? Limite);

/// <summary>Una asignación de rol del usuario lista para evaluarse: su alcance y lo que concede el rol.</summary>
/// <param name="Tipo">Nivel que cubre la asignación.</param>
/// <param name="AlcanceId">Identificador de la organización, la empresa o la sucursal, según el tipo.</param>
/// <param name="RolEmpresaId">Empresa del rol; nula en un rol semilla, que no se asigna (DEC-080).</param>
/// <param name="Concesiones">Lo que concede el rol.</param>
public sealed record AsignacionEvaluable(
    TipoDeAlcance Tipo, Guid AlcanceId, Guid? RolEmpresaId, IReadOnlyList<ConcesionDeRol> Concesiones);

/// <summary>Dónde está la sucursal de la sesión en la jerarquía.</summary>
public sealed record UbicacionEvaluable(Guid SucursalId, Guid EmpresaId, Guid OrganizacionId);

/// <summary>
/// Evaluación de permisos (SPEC-CORE-001 §6, punto 3): la unión de los permisos de las asignaciones cuyo alcance cubre la
/// sucursal de la sesión. Para un permiso con límite rige el mayor; un permiso concedido sin límite por cualquier rol no tiene
/// tope. Un rol solo vale dentro de su empresa (DEC-080): una asignación de un rol de otra empresa no aporta nada, aunque su
/// alcance parezca cubrir la sucursal. Los permisos de administración de CORE solo los concede una asignación con alcance de toda
/// la empresa (DEC-099, punto 8). Función pura: sin base de datos ni reloj.
/// </summary>
public static class EvaluadorDePermisos
{
    public static ConjuntoDePermisos Evaluar(UbicacionEvaluable ubicacion, IEnumerable<AsignacionEvaluable> asignaciones)
    {
        ArgumentNullException.ThrowIfNull(ubicacion);
        ArgumentNullException.ThrowIfNull(asignaciones);

        var porPermiso = new Dictionary<string, decimal?>(StringComparer.Ordinal);
        foreach (var asignacion in asignaciones.Where(a => Cubre(a, ubicacion)))
        {
            foreach (var concesion in asignacion.Concesiones)
            {
                if (asignacion.Tipo == TipoDeAlcance.Sucursal && PermisosDeCore.ExigeAlcanceDeEmpresa(concesion.Permiso))
                {
                    continue;
                }

                porPermiso[concesion.Permiso] = porPermiso.TryGetValue(concesion.Permiso, out var actual)
                    ? Mayor(actual, concesion.Limite)
                    : concesion.Limite;
            }
        }

        return new ConjuntoDePermisos(porPermiso.Select(p => new PermisoConcedido(p.Key, p.Value)));
    }

    /// <summary>El alcance cubre la sucursal y el rol es de la empresa de la sucursal.</summary>
    public static bool Cubre(AsignacionEvaluable asignacion, UbicacionEvaluable ubicacion)
    {
        ArgumentNullException.ThrowIfNull(asignacion);
        ArgumentNullException.ThrowIfNull(ubicacion);
        if (asignacion.RolEmpresaId != ubicacion.EmpresaId)
        {
            return false;
        }

        return asignacion.Tipo switch
        {
            TipoDeAlcance.Sucursal => asignacion.AlcanceId == ubicacion.SucursalId,
            TipoDeAlcance.Empresa => asignacion.AlcanceId == ubicacion.EmpresaId,
            TipoDeAlcance.Organizacion => asignacion.AlcanceId == ubicacion.OrganizacionId,
            _ => false,
        };
    }

    /// <summary>Sin límite (nulo) domina a cualquier número; entre números, el mayor.</summary>
    private static decimal? Mayor(decimal? a, decimal? b) => a is null || b is null ? null : Math.Max(a.Value, b.Value);
}
