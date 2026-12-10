using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Infraestructura.Repositorios;

internal static class TraduccionDeErrores
{
    /// <summary>Guarda y traduce los rechazos de la base a las excepciones del puerto.</summary>
    public static async Task GuardarAsync(CoreContexto contexto, CancellationToken cancelacion)
    {
        try
        {
            await contexto.SaveChangesAsync(cancelacion);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConflictoDeVersionException(ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is MySqlException { ErrorCode: MySqlErrorCode.DuplicateKeyEntry })
        {
            throw new ConflictoDeUnicidadException(ex);
        }
    }
}

internal static class Paginacion
{
    public static async Task<PaginaDeDatos<T>> PaginarAsync<T>(IQueryable<T> consulta, ParametrosDePagina pagina, CancellationToken cancelacion) =>
        new(
            await consulta.Skip(pagina.Saltar).Take(pagina.Tamano).ToListAsync(cancelacion),
            pagina.Pagina,
            pagina.Tamano,
            await consulta.CountAsync(cancelacion));
}

internal sealed class RepositorioOrganizaciones(CoreContexto contexto) : IRepositorioOrganizaciones
{
    public Task<bool> ExisteNombreAsync(string nombre, CancellationToken cancelacion) =>
        contexto.Organizaciones.AsNoTracking().AnyAsync(o => o.Nombre == nombre, cancelacion);

    public async Task AsignarDuenaSiFaltaAsync(Guid organizacionId, Guid empresaId, DateTimeOffset ahora, OrigenDelCambio origen, CancellationToken cancelacion)
    {
        var organizacion = await contexto.Organizaciones.SingleOrDefaultAsync(o => o.Id == organizacionId, cancelacion);
        if (organizacion is not null && organizacion.AsignarDuenaSiFalta(empresaId, ahora, origen))
        {
            await TraduccionDeErrores.GuardarAsync(contexto, cancelacion);
        }
    }

    public async Task AgregarAsync(Organizacion organizacion, CancellationToken cancelacion)
    {
        contexto.Organizaciones.Add(organizacion);
        await TraduccionDeErrores.GuardarAsync(contexto, cancelacion);
    }

    public Task<Organizacion?> BuscarAsync(Guid id, CancellationToken cancelacion) =>
        contexto.Organizaciones.AsNoTracking().SingleOrDefaultAsync(o => o.Id == id, cancelacion);

    public async Task<IReadOnlyList<Organizacion>> ListarAsync(CancellationToken cancelacion) =>
        await contexto.Organizaciones.AsNoTracking().OrderBy(o => o.Nombre).ToListAsync(cancelacion);
}

internal sealed class RepositorioEmpresas(CoreContexto contexto) : IRepositorioEmpresas
{
    public Task<bool> ExisteIdentificadorFiscalAsync(
        Guid organizacionId, string identificadorFiscal, Guid? exceptoEmpresaId, CancellationToken cancelacion) =>
        contexto.Empresas.AsNoTracking().AnyAsync(
            e => e.OrganizacionId == organizacionId && e.IdentificadorFiscal == identificadorFiscal && e.Id != exceptoEmpresaId,
            cancelacion);

    public async Task AgregarAsync(Empresa empresa, CancellationToken cancelacion)
    {
        contexto.Empresas.Add(empresa);
        await TraduccionDeErrores.GuardarAsync(contexto, cancelacion);
    }

    public Task<Empresa?> BuscarParaModificarAsync(Guid organizacionId, Guid id, CancellationToken cancelacion) =>
        contexto.Empresas.SingleOrDefaultAsync(e => e.OrganizacionId == organizacionId && e.Id == id, cancelacion);

    public Task GuardarAsync(CancellationToken cancelacion) => TraduccionDeErrores.GuardarAsync(contexto, cancelacion);

    public Task<Empresa?> BuscarAsync(Guid organizacionId, Guid id, CancellationToken cancelacion) =>
        contexto.Empresas.AsNoTracking().SingleOrDefaultAsync(e => e.OrganizacionId == organizacionId && e.Id == id, cancelacion);

    public async Task<IReadOnlyList<Empresa>> ListarAsync(Guid organizacionId, CancellationToken cancelacion) =>
        await contexto.Empresas.AsNoTracking().Where(e => e.OrganizacionId == organizacionId).OrderBy(e => e.RazonSocial).ToListAsync(cancelacion);

    public async Task BloquearAsync(Guid empresaId, CancellationToken cancelacion) =>
        _ = await contexto.Empresas
            .FromSqlInterpolated($"SELECT * FROM core_empresa WHERE id = {empresaId} FOR UPDATE")
            .AsNoTracking()
            .ToListAsync(cancelacion);
}

internal sealed class RepositorioSucursales(CoreContexto contexto) : IRepositorioSucursales
{
    public Task<bool> ExisteCodigoAsync(Guid empresaId, string codigo, CancellationToken cancelacion) =>
        contexto.Sucursales.AsNoTracking().AnyAsync(s => s.EmpresaId == empresaId && s.Codigo == codigo, cancelacion);

    public async Task AgregarAsync(Sucursal sucursal, CancellationToken cancelacion)
    {
        contexto.Sucursales.Add(sucursal);
        await TraduccionDeErrores.GuardarAsync(contexto, cancelacion);
    }

    public Task<Sucursal?> BuscarParaModificarAsync(Guid empresaId, Guid id, CancellationToken cancelacion) =>
        contexto.Sucursales.SingleOrDefaultAsync(s => s.EmpresaId == empresaId && s.Id == id, cancelacion);

    public Task GuardarAsync(CancellationToken cancelacion) => TraduccionDeErrores.GuardarAsync(contexto, cancelacion);

    public Task<Sucursal?> BuscarAsync(Guid empresaId, Guid id, CancellationToken cancelacion) =>
        contexto.Sucursales.AsNoTracking().SingleOrDefaultAsync(s => s.EmpresaId == empresaId && s.Id == id, cancelacion);

    public async Task<IReadOnlyList<Sucursal>> ListarAsync(Guid empresaId, CancellationToken cancelacion) =>
        await contexto.Sucursales.AsNoTracking().Where(s => s.EmpresaId == empresaId).OrderBy(s => s.Codigo).ToListAsync(cancelacion);

    public async Task<IReadOnlyList<Sucursal>> ListarTodasAsync(CancellationToken cancelacion) =>
        await contexto.Sucursales.AsNoTracking().OrderBy(s => s.Codigo).ThenBy(s => s.Id).ToListAsync(cancelacion);

    public Task<bool> ExisteEmpresaAsync(Guid organizacionId, Guid empresaId, CancellationToken cancelacion) =>
        contexto.Empresas.AsNoTracking().AnyAsync(e => e.Id == empresaId && e.OrganizacionId == organizacionId, cancelacion);

    public Task<PaginaDeDatos<Sucursal>> ListarPaginaAsync(Guid empresaId, ParametrosDePagina pagina, CancellationToken cancelacion) =>
        Paginacion.PaginarAsync(contexto.Sucursales.AsNoTracking().Where(s => s.EmpresaId == empresaId).OrderBy(s => s.Codigo), pagina, cancelacion);

    public Task<string?> ZonaDeLaEmpresaAsync(Guid empresaId, CancellationToken cancelacion) =>
        contexto.Empresas.AsNoTracking().Where(e => e.Id == empresaId).Select(e => (string?)e.ZonaHoraria).SingleOrDefaultAsync(cancelacion);

    public Task<UbicacionDeSucursal?> BuscarUbicacionAsync(Guid sucursalId, CancellationToken cancelacion) =>
        (from s in contexto.Sucursales.AsNoTracking()
         join e in contexto.Empresas.AsNoTracking() on s.EmpresaId equals e.Id
         where s.Id == sucursalId
         select new UbicacionDeSucursal(s.Id, s.EmpresaId, e.OrganizacionId, s.Estado, s.ZonaHoraria ?? e.ZonaHoraria))
        .SingleOrDefaultAsync(cancelacion);
}

internal sealed class RepositorioUsuarios(CoreContexto contexto) : IRepositorioUsuarios
{
    public Task<bool> ExisteNombreAccesoAsync(Guid organizacionId, string nombreAcceso, CancellationToken cancelacion) =>
        contexto.Usuarios.AsNoTracking().AnyAsync(u => u.OrganizacionId == organizacionId && u.NombreAcceso == nombreAcceso, cancelacion);

    public async Task AgregarAsync(Usuario usuario, CancellationToken cancelacion)
    {
        contexto.Usuarios.Add(usuario);
        await TraduccionDeErrores.GuardarAsync(contexto, cancelacion);
    }

    public Task<Usuario?> BuscarParaModificarAsync(Guid organizacionId, Guid id, CancellationToken cancelacion) =>
        contexto.Usuarios.SingleOrDefaultAsync(u => u.OrganizacionId == organizacionId && u.Id == id, cancelacion);

    public async Task<Usuario?> BuscarParaAutenticarAsync(Guid organizacionId, string nombreAcceso, CancellationToken cancelacion)
    {
        // FOR UPDATE: la fila queda bloqueada hasta que termine la transacción de la operación. Sin esto, cinco intentos
        // simultáneos leerían el mismo contador y se perderían fallos.
        var encontrados = await contexto.Usuarios
            .FromSqlInterpolated($"SELECT * FROM core_usuario WHERE organizacion_id = {organizacionId} AND nombre_acceso = {nombreAcceso} FOR UPDATE")
            .ToListAsync(cancelacion);
        return encontrados.SingleOrDefault();
    }

    public async Task<IReadOnlyList<Usuario>> BuscarPorNombreAccesoParaModificarAsync(string nombreAcceso, CancellationToken cancelacion) =>
        await contexto.Usuarios
            .FromSqlInterpolated($"SELECT * FROM core_usuario WHERE nombre_acceso = {nombreAcceso} FOR UPDATE")
            .ToListAsync(cancelacion);

    public Task<Usuario?> BuscarAsync(Guid organizacionId, Guid id, CancellationToken cancelacion) =>
        contexto.Usuarios.AsNoTracking().SingleOrDefaultAsync(u => u.OrganizacionId == organizacionId && u.Id == id, cancelacion);

    public Task<Usuario?> BuscarPorIdAsync(Guid id, CancellationToken cancelacion) =>
        contexto.Usuarios.AsNoTracking().SingleOrDefaultAsync(u => u.Id == id, cancelacion);

    public Task GuardarAsync(CancellationToken cancelacion) => TraduccionDeErrores.GuardarAsync(contexto, cancelacion);

    public Task<PaginaDeDatos<Usuario>> ListarPaginaAsync(
        Guid organizacionId, EstadoDeUsuario? estado, ParametrosDePagina pagina, CancellationToken cancelacion) =>
        Paginacion.PaginarAsync(
            contexto.Usuarios.AsNoTracking()
                .Where(u => u.OrganizacionId == organizacionId && (estado == null || u.Estado == estado))
                .OrderBy(u => u.NombreAcceso),
            pagina,
            cancelacion);

    /// <summary>
    /// Usuarios de la organización visibles para la empresa (DEC-091, punto 1; IT-015): los que tienen alguna asignación de un rol
    /// de la empresa y, mientras no tienen ninguna asignación, los que se crearon en ella (empresa de origen).
    /// </summary>
    private IQueryable<Usuario> VisiblesPara(Guid organizacionId, Guid empresaId) =>
        contexto.Usuarios.Where(u => u.OrganizacionId == organizacionId
            && (contexto.Asignaciones.Any(a => a.UsuarioId == u.Id && contexto.Roles.Any(r => r.Id == a.RolId && r.EmpresaId == empresaId))
                || (u.EmpresaOrigenId == empresaId && !contexto.Asignaciones.Any(a => a.UsuarioId == u.Id))));

    public Task<bool> ExisteNombreAccesoEnEmpresaAsync(Guid organizacionId, Guid empresaId, string nombreAcceso, CancellationToken cancelacion) =>
        VisiblesPara(organizacionId, empresaId).AsNoTracking().AnyAsync(u => u.NombreAcceso == nombreAcceso, cancelacion);

    public async Task<Usuario?> BuscarParaAutenticarPorIdAsync(Guid organizacionId, Guid id, CancellationToken cancelacion)
    {
        var encontrados = await contexto.Usuarios
            .FromSqlInterpolated($"SELECT * FROM core_usuario WHERE organizacion_id = {organizacionId} AND id = {id} FOR UPDATE")
            .ToListAsync(cancelacion);
        return encontrados.SingleOrDefault();
    }

    public Task<Usuario?> BuscarDeEmpresaAsync(Guid organizacionId, Guid empresaId, Guid id, CancellationToken cancelacion) =>
        VisiblesPara(organizacionId, empresaId).AsNoTracking().SingleOrDefaultAsync(u => u.Id == id, cancelacion);

    public Task<Usuario?> BuscarDeEmpresaParaModificarAsync(Guid organizacionId, Guid empresaId, Guid id, CancellationToken cancelacion) =>
        VisiblesPara(organizacionId, empresaId).SingleOrDefaultAsync(u => u.Id == id, cancelacion);

    public Task<PaginaDeDatos<Usuario>> ListarDeEmpresaPaginaAsync(
        Guid organizacionId, Guid empresaId, EstadoDeUsuario? estado, string? busqueda, ParametrosDePagina pagina, CancellationToken cancelacion) =>
        Paginacion.PaginarAsync(
            VisiblesPara(organizacionId, empresaId).AsNoTracking()
                .Where(u => estado == null || u.Estado == estado)
                .Where(u => busqueda == null || u.Nombre.Contains(busqueda) || u.NombreAcceso.Contains(busqueda))
                .OrderBy(u => u.NombreAcceso),
            pagina,
            cancelacion);
}

internal sealed class RepositorioRoles(CoreContexto contexto) : IRepositorioRoles
{
    public Task<bool> ExisteNombreAsync(Guid empresaId, string nombre, CancellationToken cancelacion) =>
        contexto.Roles.AsNoTracking().AnyAsync(r => r.EmpresaId == empresaId && r.Nombre == nombre, cancelacion);

    public async Task AgregarAsync(Rol rol, CancellationToken cancelacion)
    {
        contexto.Roles.Add(rol);
        await TraduccionDeErrores.GuardarAsync(contexto, cancelacion);
    }

    public async Task<Guid?> BuscarOrganizacionDelRolAsync(Guid rolId, CancellationToken cancelacion) =>
        await (from r in contexto.Roles.AsNoTracking()
               join e in contexto.Empresas.AsNoTracking() on r.EmpresaId equals e.Id
               where r.Id == rolId
               select (Guid?)e.OrganizacionId)
        .SingleOrDefaultAsync(cancelacion);

    public Task<Rol?> BuscarPorIdAsync(Guid rolId, CancellationToken cancelacion) =>
        contexto.Roles.AsNoTracking().SingleOrDefaultAsync(r => r.Id == rolId, cancelacion);

    public Task<Rol?> BuscarVisibleAsync(Guid empresaId, Guid rolId, CancellationToken cancelacion) =>
        contexto.Roles.AsNoTracking().SingleOrDefaultAsync(r => r.Id == rolId && (r.EmpresaId == empresaId || r.EsSemilla), cancelacion);

    public Task<Rol?> BuscarParaModificarAsync(Guid empresaId, Guid rolId, CancellationToken cancelacion) =>
        contexto.Roles.SingleOrDefaultAsync(r => r.Id == rolId && (r.EmpresaId == empresaId || r.EsSemilla), cancelacion);

    public Task<PaginaDeDatos<Rol>> ListarVisiblesPaginaAsync(Guid empresaId, ParametrosDePagina pagina, CancellationToken cancelacion) =>
        Paginacion.PaginarAsync(
            contexto.Roles.AsNoTracking().Where(r => r.EmpresaId == empresaId || r.EsSemilla).OrderBy(r => r.Nombre).ThenBy(r => r.Id),
            pagina,
            cancelacion);

    public async Task<IReadOnlyList<ConcesionDeRol>> PermisosDelRolAsync(Guid rolId, CancellationToken cancelacion) =>
        await (from rp in contexto.RolesPermisos.AsNoTracking()
               join p in contexto.Permisos.AsNoTracking() on rp.PermisoId equals p.Id
               where rp.RolId == rolId
               orderby p.Codigo
               select new ConcesionDeRol(p.Codigo, rp.Limite))
        .ToListAsync(cancelacion);

    public async Task ReemplazarPermisosAsync(Rol rol, IReadOnlyList<RolPermiso> concesiones, CancellationToken cancelacion)
    {
        var actuales = await contexto.RolesPermisos.Where(rp => rp.RolId == rol.Id).ToListAsync(cancelacion);
        contexto.RolesPermisos.RemoveRange(actuales);
        // Se borran las filas viejas antes de insertar las nuevas: la llave única (rol, permiso) no admite las dos a la vez.
        await TraduccionDeErrores.GuardarAsync(contexto, cancelacion);
        contexto.RolesPermisos.AddRange(concesiones);
    }

    public Task GuardarAsync(CancellationToken cancelacion) => TraduccionDeErrores.GuardarAsync(contexto, cancelacion);
}

internal sealed class RepositorioPermisos(CoreContexto contexto) : IRepositorioPermisos
{
    public async Task<IReadOnlyList<Permiso>> ListarAsync(CancellationToken cancelacion) =>
        await contexto.Permisos.AsNoTracking().OrderBy(p => p.Codigo).ToListAsync(cancelacion);

    public async Task<IReadOnlyList<Permiso>> BuscarPorCodigosAsync(IReadOnlyCollection<string> codigos, CancellationToken cancelacion) =>
        await contexto.Permisos.AsNoTracking().Where(p => codigos.Contains(p.Codigo)).ToListAsync(cancelacion);
}

internal sealed class RepositorioAsignaciones(CoreContexto contexto) : IRepositorioAsignaciones
{
    public Task<bool> ExisteAsync(Guid usuarioId, Guid rolId, TipoDeAlcance tipo, Guid alcanceId, CancellationToken cancelacion) =>
        contexto.Asignaciones.AsNoTracking().AnyAsync(
            a => a.UsuarioId == usuarioId && a.RolId == rolId && a.TipoAlcance == tipo && a.AlcanceId == alcanceId, cancelacion);

    public async Task AgregarAsync(AsignacionRol asignacion, CancellationToken cancelacion)
    {
        contexto.Asignaciones.Add(asignacion);
        await TraduccionDeErrores.GuardarAsync(contexto, cancelacion);
    }

    public Task<bool> CubreSucursalAsync(Guid usuarioId, UbicacionDeSucursal sucursal, CancellationToken cancelacion) =>
        contexto.Asignaciones.AsNoTracking().AnyAsync(
            a => a.UsuarioId == usuarioId
                && ((a.TipoAlcance == TipoDeAlcance.Sucursal && a.AlcanceId == sucursal.SucursalId)
                    || (a.TipoAlcance == TipoDeAlcance.Empresa && a.AlcanceId == sucursal.EmpresaId)
                    || (a.TipoAlcance == TipoDeAlcance.Organizacion && a.AlcanceId == sucursal.OrganizacionId)),
            cancelacion);

    public async Task<IReadOnlyList<AsignacionRol>> ListarDeUsuarioAsync(Guid usuarioId, CancellationToken cancelacion) =>
        await contexto.Asignaciones.AsNoTracking().Where(a => a.UsuarioId == usuarioId).OrderBy(a => a.CreadoEn).ThenBy(a => a.Id).ToListAsync(cancelacion);

    public async Task<IReadOnlyList<AsignacionRol>> ListarDeUsuarioEnEmpresaAsync(Guid usuarioId, Guid empresaId, CancellationToken cancelacion) =>
        await (from a in contexto.Asignaciones.AsNoTracking()
               join r in contexto.Roles.AsNoTracking() on a.RolId equals r.Id
               where a.UsuarioId == usuarioId && r.EmpresaId == empresaId
               orderby a.CreadoEn, a.Id
               select a)
        .ToListAsync(cancelacion);

    public Task<AsignacionRol?> BuscarParaModificarAsync(Guid usuarioId, Guid asignacionId, CancellationToken cancelacion) =>
        contexto.Asignaciones.SingleOrDefaultAsync(a => a.UsuarioId == usuarioId && a.Id == asignacionId, cancelacion);

    public async Task QuitarAsync(AsignacionRol asignacion, CancellationToken cancelacion)
    {
        contexto.Asignaciones.Remove(asignacion);
        await TraduccionDeErrores.GuardarAsync(contexto, cancelacion);
    }

    public async Task<IReadOnlyList<Guid>> EmpresasConAsignacionesAsync(Guid usuarioId, CancellationToken cancelacion) =>
        await (from a in contexto.Asignaciones.AsNoTracking()
               join r in contexto.Roles.AsNoTracking() on a.RolId equals r.Id
               where a.UsuarioId == usuarioId && r.EmpresaId != null
               select r.EmpresaId!.Value).Distinct().ToListAsync(cancelacion);

    public async Task<IReadOnlyList<AsignacionEvaluable>> EvaluablesDelUsuarioAsync(Guid usuarioId, CancellationToken cancelacion)
    {
        // Una sola consulta: asignaciones del usuario, rol y permisos que concede. Se agrupa en memoria.
        var filas = await (from a in contexto.Asignaciones.AsNoTracking()
                           join r in contexto.Roles.AsNoTracking() on a.RolId equals r.Id
                           join rp in contexto.RolesPermisos.AsNoTracking() on r.Id equals rp.RolId
                           join p in contexto.Permisos.AsNoTracking() on rp.PermisoId equals p.Id
                           where a.UsuarioId == usuarioId
                           select new { a.Id, a.TipoAlcance, a.AlcanceId, r.EmpresaId, p.Codigo, rp.Limite })
            .ToListAsync(cancelacion);
        return [.. filas.GroupBy(f => (f.Id, f.TipoAlcance, f.AlcanceId, f.EmpresaId)).Select(g => new AsignacionEvaluable(
            g.Key.TipoAlcance, g.Key.AlcanceId, g.Key.EmpresaId, [.. g.Select(f => new ConcesionDeRol(f.Codigo, f.Limite))]))];
    }

    public Task<int> ContarAdministradoresAsync(Guid empresaId, CancellationToken cancelacion) =>
        AdministradoresDe(empresaId).Select(a => a.UsuarioId).Distinct().CountAsync(cancelacion);

    public async Task<IReadOnlyList<Guid>> EmpresasQueAdministraAsync(Guid usuarioId, CancellationToken cancelacion) =>
        await (from a in contexto.Asignaciones.AsNoTracking()
               join r in contexto.Roles.AsNoTracking() on a.RolId equals r.Id
               join u in contexto.Usuarios.AsNoTracking() on a.UsuarioId equals u.Id
               where a.UsuarioId == usuarioId
                   && u.Estado == EstadoDeUsuario.Activo
                   && a.TipoAlcance == TipoDeAlcance.Empresa
                   && a.AlcanceId == r.EmpresaId
                   && RolesQueAdministran().Contains(r.Id)
               select r.EmpresaId!.Value)
        .Distinct()
        .ToListAsync(cancelacion);

    /// <summary>Asignaciones de administrador de la empresa: usuario activo, alcance de toda la empresa y un rol que concede lo necesario.</summary>
    private IQueryable<AsignacionRol> AdministradoresDe(Guid empresaId) =>
        from a in contexto.Asignaciones.AsNoTracking()
        join r in contexto.Roles.AsNoTracking() on a.RolId equals r.Id
        join u in contexto.Usuarios.AsNoTracking() on a.UsuarioId equals u.Id
        where r.EmpresaId == empresaId
            && a.TipoAlcance == TipoDeAlcance.Empresa
            && a.AlcanceId == empresaId
            && u.Estado == EstadoDeUsuario.Activo
            && RolesQueAdministran().Contains(r.Id)
        select a;

    /// <summary>Roles que conceden <see cref="PermisosDeCore.UsuarioAdministrar"/> y <see cref="PermisosDeCore.RolAdministrar"/>.</summary>
    private IQueryable<Guid> RolesQueAdministran() =>
        contexto.Roles.AsNoTracking()
            .Where(r =>
                contexto.RolesPermisos.Any(rp => rp.RolId == r.Id && contexto.Permisos.Any(p => p.Id == rp.PermisoId && p.Codigo == PermisosDeCore.UsuarioAdministrar))
                && contexto.RolesPermisos.Any(rp => rp.RolId == r.Id && contexto.Permisos.Any(p => p.Id == rp.PermisoId && p.Codigo == PermisosDeCore.RolAdministrar)))
            .Select(r => r.Id);
}

internal sealed class RepositorioSesiones(CoreContexto contexto) : IRepositorioSesiones
{
    public async Task AgregarAsync(Sesion sesion, CancellationToken cancelacion)
    {
        contexto.Sesiones.Add(sesion);
        await TraduccionDeErrores.GuardarAsync(contexto, cancelacion);
    }

    public Task<Sesion?> BuscarPorAccesoAsync(byte[] resumen, CancellationToken cancelacion) =>
        contexto.Sesiones.AsNoTracking().SingleOrDefaultAsync(s => s.TokenAccesoResumen == resumen, cancelacion);

    public Task<Sesion?> BuscarParaModificarAsync(Guid id, CancellationToken cancelacion) =>
        contexto.Sesiones.SingleOrDefaultAsync(s => s.Id == id, cancelacion);

    public Task<Sesion?> BuscarParaModificarPorRenovacionAsync(byte[] resumen, CancellationToken cancelacion) =>
        contexto.Sesiones.SingleOrDefaultAsync(s => s.TokenRenovacionResumen == resumen, cancelacion);

    public Task<Sesion?> BuscarParaModificarPorRenovacionAnteriorAsync(byte[] resumen, CancellationToken cancelacion) =>
        contexto.Sesiones.SingleOrDefaultAsync(s => s.TokenRenovacionAnteriorResumen == resumen, cancelacion);

    public Task GuardarAsync(CancellationToken cancelacion) => TraduccionDeErrores.GuardarAsync(contexto, cancelacion);

    public async Task<IReadOnlyList<Sesion>> ListarActivasParaModificarAsync(Guid usuarioId, CancellationToken cancelacion) =>
        await contexto.Sesiones.Where(s => s.UsuarioId == usuarioId && s.Estado == EstadoDeSesion.Activa).ToListAsync(cancelacion);

    public async Task<PaginaDeDatos<Sesion>> ListarDeUsuarioEnEmpresaAsync(
        Guid empresaId, Guid usuarioId, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        var consulta = contexto.Sesiones.AsNoTracking()
            .Where(s => s.UsuarioId == usuarioId && contexto.Sucursales.Any(x => x.Id == s.SucursalId && x.EmpresaId == empresaId));
        var total = await consulta.CountAsync(cancelacion);
        var datos = await consulta.OrderByDescending(s => s.CreadoEn).ThenByDescending(s => s.Id)
            .Skip(pagina.Saltar).Take(pagina.Tamano).ToListAsync(cancelacion);
        return new PaginaDeDatos<Sesion>(datos, pagina.Pagina, pagina.Tamano, total);
    }
}
