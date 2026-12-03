using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion.Transversales;

/// <summary>Implementa <see cref="IUsuariosConPermiso"/> evaluando las asignaciones de cada usuario activo de la organización de la empresa contra la sucursal pedida.</summary>
public sealed class UsuariosConPermiso(ComandosSql sql, IRepositorioAsignaciones asignaciones, IPermisosDeAdministracion administracion) : IUsuariosConPermiso
{
    private sealed record Candidato(Guid Id, string Nombre);

    public async Task<(IReadOnlyList<UsuarioResumen> Usuarios, int Total)> ListarAsync(
        Guid empresaId, Guid sucursalId, string permiso, string? q, int saltar, int tomar, CancellationToken cancelacion)
    {
        var filtro = string.IsNullOrWhiteSpace(q) ? null : "%" + EscaparLike(q.Trim()) + "%";
        var candidatos = await sql.ListarAsync(
            "SELECT u.id, u.nombre FROM core_usuario u JOIN core_empresa e ON e.organizacion_id = u.organizacion_id JOIN core_sucursal s ON s.empresa_id = e.id "
            + "WHERE e.id = @e AND s.id = @s AND s.empresa_id = @e AND u.estado = 'activo' AND (@q IS NULL OR u.nombre LIKE @q) ORDER BY u.nombre, u.id",
            l => new Candidato(l.GetGuid(0), l.GetString(1)), cancelacion, ("@e", empresaId), ("@s", sucursalId), ("@q", filtro));
        var con = await ConPermisoAsync(empresaId, sucursalId, permiso, candidatos.Select(c => c.Id), cancelacion);
        var todos = candidatos.Where(c => con.Contains(c.Id)).ToList();
        return ([.. todos.Skip(saltar).Take(tomar).Select(c => new UsuarioResumen(c.Id, c.Nombre))], todos.Count);
    }

    public async Task<IReadOnlySet<Guid>> FiltrarAsync(Guid empresaId, Guid sucursalId, string permiso, IReadOnlyCollection<Guid> usuarioIds, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(usuarioIds);
        var activos = new HashSet<Guid>();
        foreach (var lote in usuarioIds.Distinct().Chunk(200))
        {
            var nombres = string.Join(", ", lote.Select((_, i) => "@p" + i));
            var parametros = lote.Select((id, i) => ("@p" + i, (object?)id)).Concat([("@e", (object?)empresaId), ("@s", sucursalId)]).ToArray();
            foreach (var id in await sql.ListarAsync(
                "SELECT u.id FROM core_usuario u JOIN core_empresa e ON e.organizacion_id = u.organizacion_id JOIN core_sucursal s ON s.empresa_id = e.id "
                + $"WHERE e.id = @e AND s.id = @s AND u.estado = 'activo' AND u.id IN ({nombres})",
                l => l.GetGuid(0), cancelacion, parametros))
            {
                _ = activos.Add(id);
            }
        }

        return await ConPermisoAsync(empresaId, sucursalId, permiso, activos, cancelacion);
    }

    private async Task<HashSet<Guid>> ConPermisoAsync(Guid empresaId, Guid sucursalId, string permiso, IEnumerable<Guid> usuarios, CancellationToken cancelacion)
    {
        var organizacion = await sql.ListarAsync("SELECT organizacion_id FROM core_empresa WHERE id = @e", l => l.GetGuid(0), cancelacion, ("@e", empresaId));
        var resultado = new HashSet<Guid>();
        if (organizacion.Count == 0)
        {
            return resultado;
        }

        var ubicacion = new UbicacionEvaluable(sucursalId, empresaId, organizacion[0]);
        foreach (var id in usuarios.Distinct())
        {
            var evaluables = await asignaciones.EvaluablesDelUsuarioAsync(id, cancelacion);
            if (EvaluadorDePermisos.Evaluar(ubicacion, evaluables, administracion.ExigeAlcanceDeEmpresa).Tiene(permiso))
            {
                _ = resultado.Add(id);
            }
        }

        return resultado;
    }

    private static string EscaparLike(string texto) =>
        texto.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
}

/// <summary>Implementa <see cref="IModulosDeEmpresa"/> sobre <c>core_modulo_habilitado</c>; sin fila, habilitado.</summary>
public sealed class ModulosDeEmpresa(ComandosSql sql) : IModulosDeEmpresa
{
    public async Task<bool> EstaHabilitadoAsync(Guid empresaId, string codigoModulo, CancellationToken cancelacion)
    {
        var filas = await sql.ListarAsync(
            "SELECT habilitado FROM core_modulo_habilitado WHERE empresa_id = @e AND modulo = @m", l => l.GetBoolean(0), cancelacion, ("@e", empresaId), ("@m", codigoModulo));
        return filas.Count == 0 || filas[0];
    }
}
