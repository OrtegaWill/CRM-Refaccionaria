using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using Plataforma.Core.Aplicacion;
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

internal sealed class RepositorioOrganizaciones(CoreContexto contexto) : IRepositorioOrganizaciones
{
    public Task<bool> ExisteNombreAsync(string nombre, CancellationToken cancelacion) =>
        contexto.Organizaciones.AsNoTracking().AnyAsync(o => o.Nombre == nombre, cancelacion);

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

    public Task<bool> ExisteEmpresaAsync(Guid empresaId, CancellationToken cancelacion) =>
        contexto.Empresas.AsNoTracking().AnyAsync(e => e.Id == empresaId, cancelacion);

    public Task<UbicacionDeSucursal?> BuscarUbicacionAsync(Guid sucursalId, CancellationToken cancelacion) =>
        (from s in contexto.Sucursales.AsNoTracking()
         join e in contexto.Empresas.AsNoTracking() on s.EmpresaId equals e.Id
         where s.Id == sucursalId
         select new UbicacionDeSucursal(s.Id, s.EmpresaId, e.OrganizacionId, s.Estado))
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

    public Task<Usuario?> BuscarAsync(Guid organizacionId, Guid id, CancellationToken cancelacion) =>
        contexto.Usuarios.AsNoTracking().SingleOrDefaultAsync(u => u.OrganizacionId == organizacionId && u.Id == id, cancelacion);

    public Task<Usuario?> BuscarPorIdAsync(Guid id, CancellationToken cancelacion) =>
        contexto.Usuarios.AsNoTracking().SingleOrDefaultAsync(u => u.Id == id, cancelacion);

    public Task GuardarAsync(CancellationToken cancelacion) => TraduccionDeErrores.GuardarAsync(contexto, cancelacion);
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
        await contexto.Asignaciones.AsNoTracking().Where(a => a.UsuarioId == usuarioId).OrderBy(a => a.CreadoEn).ToListAsync(cancelacion);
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

    public async Task<IReadOnlyList<Sesion>> ListarDeUsuarioAsync(Guid usuarioId, int limite, CancellationToken cancelacion) =>
        await contexto.Sesiones.AsNoTracking().Where(s => s.UsuarioId == usuarioId).OrderByDescending(s => s.CreadoEn).Take(limite).ToListAsync(cancelacion);
}
