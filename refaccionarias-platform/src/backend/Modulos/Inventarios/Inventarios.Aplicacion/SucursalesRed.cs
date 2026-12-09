using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Inventarios.Dominio;

namespace Plataforma.Inventarios.Aplicacion;

/// <summary>Una sucursal a la que se puede enviar mercancía: solo su identificador y su nombre (IT-463).</summary>
public sealed record SucursalDeRedDto(Guid Id, string Nombre);

/// <summary>
/// <c>GET /inv/sucursales-red</c> (IT-463, SPEC-INV-003 §5.1): las sucursales activas de la empresa de la sesión, sin la propia, para que las pantallas de traspaso
/// elijan la otra. Pide <c>inv.traspaso.solicitar</c> o <c>inv.traspaso.autorizar</c>; sin ninguno, 403. Solo id y nombre. La empresa y la sucursal salen de la sesión (BR-CORE-001 y 002).
/// </summary>
public sealed class ConsultarSucursalesRed(ISucursales sucursales, IPermisos permisos, IContextoOperacion contexto)
{
    public async Task<Resultado<IReadOnlyList<SucursalDeRedDto>>> ListarAsync(CancellationToken cancelacion)
    {
        if (!await permisos.TieneAsync(PermisosDeInventarios.TraspasoSolicitar, cancelacion) && !await permisos.TieneAsync(PermisosDeInventarios.TraspasoAutorizar, cancelacion))
        {
            return Resultado.Fallo<IReadOnlyList<SucursalDeRedDto>>(ErroresInventarios.PermisoDenegado());
        }

        var sesion = contexto.SesionRequerida;
        var activas = await sucursales.ListarActivasAsync(sesion.EmpresaId, cancelacion);
        IReadOnlyList<SucursalDeRedDto> lista = [.. activas.Where(s => s.Id != sesion.SucursalId).Select(s => new SucursalDeRedDto(s.Id, s.Nombre))];
        return Resultado.Correcto(lista);
    }
}
