using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion.Transversales;

/// <summary>Implementa <see cref="IZonaDeLaSucursal"/> con la zona de la empresa de la sucursal de la sesión; una zona desconocida cuenta como UTC.</summary>
public sealed class ZonaDeLaSucursal(ComandosSql sql, IContextoOperacion contexto) : IZonaDeLaSucursal
{
    public async Task<string> ZonaHorariaAsync(CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var zonas = await sql.ListarAsync(
            "SELECT COALESCE(s.zona_horaria, e.zona_horaria) FROM core_sucursal s JOIN core_empresa e ON e.id = s.empresa_id WHERE s.id = @s AND s.empresa_id = @e",
            l => l.GetString(0), cancelacion, ("@s", sesion.SucursalId), ("@e", sesion.EmpresaId));
        return zonas.SingleOrDefault() ?? "UTC";
    }

    public async Task<DateOnly> FechaLocalAsync(DateTimeOffset instante, CancellationToken cancelacion) =>
        ZonaDelNegocio.DiaLocal(instante, await ZonaHorariaAsync(cancelacion));

    public async Task<DateOnly> FechaLocalDeSucursalAsync(Guid empresaId, Guid sucursalId, DateTimeOffset instante, CancellationToken cancelacion)
    {
        var zonas = await sql.ListarAsync(
            "SELECT COALESCE(s.zona_horaria, e.zona_horaria) FROM core_sucursal s JOIN core_empresa e ON e.id = s.empresa_id WHERE s.id = @s AND s.empresa_id = @e",
            l => l.GetString(0), cancelacion, ("@s", sucursalId), ("@e", empresaId));
        return ZonaDelNegocio.DiaLocal(instante, zonas.SingleOrDefault() ?? "UTC");
    }
}
