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
}
