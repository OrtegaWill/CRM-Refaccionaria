using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion;

/// <summary>
/// Consultas por identificador y por lista de organización, empresa y sucursal. Cada una va acotada por el nivel
/// superior (BR-CORE-001): una empresa de otra organización o una sucursal de otra empresa no existe para quien pregunta.
/// </summary>
public sealed class ConsultasDeOrganizacion(
    IRepositorioOrganizaciones organizaciones,
    IRepositorioEmpresas empresas,
    IRepositorioSucursales sucursales)
{
    public async Task<Resultado<OrganizacionDto>> ObtenerOrganizacionAsync(Guid id, CancellationToken cancelacion) =>
        await organizaciones.BuscarAsync(id, cancelacion) is { } o
            ? Resultado.Correcto(OrganizacionDto.De(o))
            : Resultado.Fallo<OrganizacionDto>(ErroresCore.NoExiste("Organización"));

    public async Task<IReadOnlyList<OrganizacionDto>> ListarOrganizacionesAsync(CancellationToken cancelacion) =>
        [.. (await organizaciones.ListarAsync(cancelacion)).Select(OrganizacionDto.De)];

    public async Task<Resultado<EmpresaDto>> ObtenerEmpresaAsync(Guid organizacionId, Guid id, CancellationToken cancelacion) =>
        await empresas.BuscarAsync(organizacionId, id, cancelacion) is { } e
            ? Resultado.Correcto(EmpresaDto.De(e))
            : Resultado.Fallo<EmpresaDto>(ErroresCore.NoExiste("Empresa"));

    public async Task<IReadOnlyList<EmpresaDto>> ListarEmpresasAsync(Guid organizacionId, CancellationToken cancelacion) =>
        [.. (await empresas.ListarAsync(organizacionId, cancelacion)).Select(EmpresaDto.De)];

    public async Task<Resultado<SucursalDto>> ObtenerSucursalAsync(Guid empresaId, Guid id, CancellationToken cancelacion) =>
        await sucursales.BuscarAsync(empresaId, id, cancelacion) is { } s
            ? Resultado.Correcto(SucursalDto.De(s))
            : Resultado.Fallo<SucursalDto>(ErroresCore.NoExiste("Sucursal"));

    public async Task<IReadOnlyList<SucursalDto>> ListarSucursalesAsync(Guid empresaId, CancellationToken cancelacion) =>
        [.. (await sucursales.ListarAsync(empresaId, cancelacion)).Select(SucursalDto.De)];

    public async Task<PaginaDeDatos<SucursalDto>> ListarSucursalesPaginaAsync(Guid empresaId, ParametrosDePagina pagina, CancellationToken cancelacion) =>
        (await sucursales.ListarPaginaAsync(empresaId, pagina, cancelacion)).Convertir(SucursalDto.De);
}

/// <summary>Implementa el contrato <see cref="ISucursales"/> que otros módulos usan para saber el estado de una sucursal.</summary>
public sealed class ConsultaDeSucursales(IRepositorioSucursales sucursales) : ISucursales
{
    public async Task<SucursalConsultada?> ConsultarAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion) =>
        await sucursales.BuscarAsync(empresaId, sucursalId, cancelacion) is { } s
            ? new SucursalConsultada(s.Id, s.EmpresaId, s.Codigo, s.Nombre, s.Estado)
            : null;
}

/// <summary>Consultas de usuarios y de sus asignaciones, acotadas por la organización (BR-CORE-001).</summary>
public sealed class ConsultasDeUsuarios(IRepositorioUsuarios usuarios, IRepositorioAsignaciones asignaciones)
{
    public async Task<PaginaDeDatos<UsuarioDto>> ListarAsync(
        Guid organizacionId, EstadoDeUsuario? estado, ParametrosDePagina pagina, CancellationToken cancelacion) =>
        (await usuarios.ListarPaginaAsync(organizacionId, estado, pagina, cancelacion)).Convertir(UsuarioDto.De);

    public async Task<Resultado<UsuarioDto>> ObtenerAsync(Guid organizacionId, Guid usuarioId, CancellationToken cancelacion) =>
        await usuarios.BuscarAsync(organizacionId, usuarioId, cancelacion) is { } u
            ? Resultado.Correcto(UsuarioDto.De(u))
            : Resultado.Fallo<UsuarioDto>(ErroresCore.NoExiste("Usuario"));

    public async Task<Resultado<IReadOnlyList<AsignacionRolDto>>> ListarAsignacionesAsync(
        Guid organizacionId, Guid usuarioId, CancellationToken cancelacion)
    {
        if (await usuarios.BuscarAsync(organizacionId, usuarioId, cancelacion) is null)
        {
            return Resultado.Fallo<IReadOnlyList<AsignacionRolDto>>(ErroresCore.NoExiste("Usuario"));
        }

        return Resultado.Correcto<IReadOnlyList<AsignacionRolDto>>(
            [.. (await asignaciones.ListarDeUsuarioAsync(usuarioId, cancelacion)).Select(AsignacionRolDto.De)]);
    }
}
