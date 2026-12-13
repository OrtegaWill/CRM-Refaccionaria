using Microsoft.EntityFrameworkCore;
using Plataforma.Core.Aplicacion;

namespace Plataforma.Core.Infraestructura;

/// <summary>Lee el nombre de la empresa (su razón social, DEC-IT-492 D1) y el código, nombre y zona efectiva de la sucursal, filtrando por la empresa Y la sucursal de la sesión.</summary>
public sealed class ConsultaDeContextoDeSesion(CoreContexto contexto) : IConsultaDeContextoDeSesion
{
    public async Task<ContextoConsultado?> ConsultarAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion)
    {
        var fila = await (from s in contexto.Sucursales.AsNoTracking()
                          join e in contexto.Empresas.AsNoTracking() on s.EmpresaId equals e.Id
                          where s.Id == sucursalId && s.EmpresaId == empresaId
                          select new { EmpresaId = e.Id, e.RazonSocial, SucursalId = s.Id, s.Codigo, s.Nombre, Zona = s.ZonaHoraria ?? e.ZonaHoraria })
            .SingleOrDefaultAsync(cancelacion);
        return fila is null
            ? null
            : new ContextoConsultado(new EmpresaDelContexto(fila.EmpresaId, fila.RazonSocial), new SucursalDelContexto(fila.SucursalId, fila.Codigo, fila.Nombre, fila.Zona));
    }
}
