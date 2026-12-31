using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Taller.Contratos;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// El alcance del mecánico, en un solo lugar (SPEC-TAL-003 §6.1 punto 1; SPEC-TAL-001 §6.1, prueba 8). Sin <c>tal.orden.consultar_todas</c>, el usuario solo existe para las órdenes de la sucursal
/// de la sesión donde su técnico tiene una asignación vigente (<c>hasta</c> nulo); en cualquier otra, la respuesta es la de una orden que no existe (404). Cerrar la asignación quita el acceso.
/// Todas las rutas de TAL que leen o escriben una orden pasan por aquí: <see cref="ConsultarOrdenes.CargarAsync"/>, las listas y las entidades de archivo.
/// </summary>
public sealed class AlcanceDelTecnico(ComandosSql sql, IContextoOperacion contexto, IPermisos permisos)
{
    private const string OrdenesAsignadas =
        "SELECT a.orden_id FROM tal_asignacion a INNER JOIN tal_tecnico t ON t.id = a.tecnico_id "
        + "WHERE a.hasta IS NULL AND t.usuario_id = @alc_u AND a.empresa_id = @alc_e AND a.sucursal_id = @alc_s AND t.sucursal_id = @alc_s";

    /// <summary>Verdadero si el usuario lee todas las órdenes de la sucursal (no es un mecánico acotado).</summary>
    public Task<bool> VeTodasAsync(CancellationToken cancelacion) => permisos.TieneAsync(PermisosDeTaller.OrdenConsultarTodas, cancelacion);

    /// <summary>¿Puede el usuario de la sesión ver y operar la orden? La orden debe ser de su sucursal; eso lo comprueba quien la carga.</summary>
    public async Task<bool> PuedeAsync(Guid ordenId, CancellationToken cancelacion)
    {
        if (await VeTodasAsync(cancelacion))
        {
            return true;
        }

        var sesion = contexto.Sesion;
        if (sesion is null)
        {
            return false;
        }

        return await sql.ContarAsync(
            $"SELECT COUNT(*) FROM tal_orden o WHERE o.id = @o AND o.empresa_id = @alc_e AND o.sucursal_id = @alc_s AND o.id IN ({OrdenesAsignadas})", cancelacion,
            ("@o", ordenId), ("@alc_u", sesion.UsuarioId), ("@alc_e", sesion.EmpresaId), ("@alc_s", sesion.SucursalId)) > 0;
    }

    /// <summary>Terminar el trabajo: el técnico responsable vigente de la orden o el jefe (quien ve todas).</summary>
    public async Task<bool> PuedeTerminarTrabajoAsync(Guid ordenId, CancellationToken cancelacion)
    {
        if (await VeTodasAsync(cancelacion))
        {
            return true;
        }

        var sesion = contexto.SesionRequerida;
        return await sql.ContarAsync(
            "SELECT COUNT(*) FROM tal_asignacion a JOIN tal_tecnico t ON t.id = a.tecnico_id WHERE a.orden_id = @o AND a.papel = 'responsable' AND a.hasta IS NULL AND t.usuario_id = @usr "
            + "AND a.empresa_id = @e AND a.sucursal_id = @s", cancelacion, ("@o", ordenId), ("@usr", sesion.UsuarioId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) > 0;
    }

    /// <summary>La condición SQL que acota una consulta de órdenes a las del mecánico, o nula si ve todas. <paramref name="columnaDeOrden"/> es la columna que trae el identificador de la orden.</summary>
    public async Task<(string Condicion, (string, object?)[] Parametros)?> RestriccionAsync(string columnaDeOrden, CancellationToken cancelacion)
    {
        if (await VeTodasAsync(cancelacion))
        {
            return null;
        }

        var sesion = contexto.SesionRequerida;
        return ($"{columnaDeOrden} IN ({OrdenesAsignadas})", [("@alc_u", sesion.UsuarioId), ("@alc_e", sesion.EmpresaId), ("@alc_s", sesion.SucursalId)]);
    }
}
