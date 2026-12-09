using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion.Transversales;

/// <summary>Implementa <see cref="IPeriodosDeReporte"/> con la zona de la empresa de la sucursal; una zona desconocida cuenta como UTC.</summary>
public sealed class PeriodosDeReporte(ComandosSql sql) : IPeriodosDeReporte
{
    public async Task<PeriodoDeReporte> ResolverAsync(Guid empresaId, Guid sucursalId, DateOnly desde, DateOnly hasta, CancellationToken cancelacion)
    {
        var zonas = await sql.ListarAsync(
            "SELECT COALESCE(s.zona_horaria, e.zona_horaria) FROM core_sucursal s JOIN core_empresa e ON e.id = s.empresa_id WHERE s.id = @s AND s.empresa_id = @e",
            l => l.GetString(0), cancelacion, ("@s", sucursalId), ("@e", empresaId));
        var zona = zonas.SingleOrDefault() ?? "UTC";
        return new PeriodoDeReporte(desde, hasta, zona, [.. CalendarioDeReportes.Dias(desde, hasta, zona).Select(d => new DiaDelPeriodo(d.Fecha, d.Inicio, d.Fin))]);
    }
}

/// <summary>Implementa <see cref="IResolucionesParaReportes"/>; el contrato con sesión lee por aquí con la empresa y la sucursal de la sesión.</summary>
public sealed class ResolucionesParaReportes(ComandosSql sql) : IResolucionesParaReportes
{
    public async Task<IReadOnlyDictionary<Guid, ResolucionDeAutorizacion>> ResolucionesAsync(Guid empresaId, Guid sucursalId, IReadOnlyCollection<Guid> autorizacionIds, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(autorizacionIds);
        var resultado = new Dictionary<Guid, ResolucionDeAutorizacion>();
        foreach (var lote in autorizacionIds.Distinct().Chunk(200))
        {
            var marcas = string.Join(", ", lote.Select((_, i) => "@i" + i));
            (string, object?)[] parametros = [("@e", empresaId), ("@s", sucursalId), .. lote.Select((id, i) => ("@i" + i, (object?)id))];
            foreach (var (id, resolucion) in await sql.ListarAsync(
                "SELECT a.id, a.autorizador_id, u.nombre, a.resuelta_en FROM core_autorizacion a JOIN core_usuario u ON u.id = a.autorizador_id "
                + $"WHERE a.empresa_id = @e AND a.sucursal_id = @s AND a.resuelta_en IS NOT NULL AND a.id IN ({marcas})",
                l => (l.GetGuid(0), new ResolucionDeAutorizacion(l.GetGuid(1), l.GetString(2), ComandosSql.Fecha(l, 3))),
                cancelacion, parametros))
            {
                resultado[id] = resolucion;
            }
        }

        return resultado;
    }
}

/// <summary>Implementa <see cref="IAlcanceDeConsulta"/> evaluando las asignaciones del usuario contra cada sucursal activa de la empresa.</summary>
public sealed class AlcanceDeConsulta(ComandosSql sql, IRepositorioAsignaciones asignaciones, IPermisosDeAdministracion administracion) : IAlcanceDeConsulta
{
    public async Task<IReadOnlyList<Guid>> SucursalesConPermisoAsync(Guid usuarioId, Guid empresaId, string permiso, CancellationToken cancelacion)
    {
        var evaluadas = await EvaluarAsync(usuarioId, empresaId, cancelacion);
        return [.. evaluadas.Where(s => s.Permisos.Tiene(permiso)).Select(s => s.Id)];
    }

    public async Task<IReadOnlySet<string>> PermisosEnSucursalAsync(Guid usuarioId, Guid empresaId, Guid sucursalId, CancellationToken cancelacion)
    {
        var evaluadas = await EvaluarAsync(usuarioId, empresaId, cancelacion);
        return evaluadas.Where(s => s.Id == sucursalId).SelectMany(s => s.Permisos.Concedidos).Select(c => c.Permiso).ToHashSet(StringComparer.Ordinal);
    }

    private async Task<IReadOnlyList<(Guid Id, ConjuntoDePermisos Permisos)>> EvaluarAsync(Guid usuarioId, Guid empresaId, CancellationToken cancelacion)
    {
        var sucursales = await sql.ListarAsync(
            "SELECT s.id, e.organizacion_id FROM core_sucursal s JOIN core_empresa e ON e.id = s.empresa_id WHERE s.empresa_id = @e AND s.estado <> 'baja' ORDER BY s.id",
            l => (Id: l.GetGuid(0), Organizacion: l.GetGuid(1)), cancelacion, ("@e", empresaId));
        var evaluables = await asignaciones.EvaluablesDelUsuarioAsync(usuarioId, cancelacion);
        return [.. sucursales.Select(s => (s.Id, EvaluadorDePermisos.Evaluar(new UbicacionEvaluable(s.Id, empresaId, s.Organizacion), evaluables, administracion.ExigeAlcanceDeEmpresa)))];
    }
}
