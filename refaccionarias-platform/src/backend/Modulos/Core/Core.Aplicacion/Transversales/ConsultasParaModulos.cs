using System.Text.Json;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Aplicacion.Transversales;

/// <summary>Implementa <see cref="IUsuarios"/> sobre las tablas de CORE, para los módulos que no pueden leerlas.</summary>
public sealed class ConsultaDeUsuarios(ComandosSql sql) : IUsuarios
{
    public async Task<bool> ExisteActivoEnEmpresaAsync(Guid empresaId, Guid usuarioId, CancellationToken cancelacion) =>
        await sql.ContarAsync(
            "SELECT COUNT(*) FROM core_usuario u JOIN core_empresa e ON e.organizacion_id = u.organizacion_id WHERE u.id = @u AND e.id = @e AND u.estado = 'activo'",
            cancelacion, ("@u", usuarioId), ("@e", empresaId)) > 0;

    public async Task<IReadOnlyDictionary<Guid, UsuarioResumen>> ObtenerAsync(IEnumerable<Guid> usuarioIds, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(usuarioIds);
        var resultado = new Dictionary<Guid, UsuarioResumen>();
        foreach (var lote in usuarioIds.Distinct().Chunk(200))
        {
            var nombres = string.Join(", ", lote.Select((_, i) => "@p" + i));
            var parametros = lote.Select((id, i) => ("@p" + i, (object?)id)).ToArray();
            foreach (var u in await sql.ListarAsync(
                $"SELECT id, nombre FROM core_usuario WHERE id IN ({nombres})", l => new UsuarioResumen(l.GetGuid(0), l.GetString(1)), cancelacion, parametros))
            {
                resultado[u.Id] = u;
            }
        }

        return resultado;
    }
}

/// <summary>Implementa <see cref="IConfiguracionDeEmpresa"/> sobre <c>core_empresa</c>.</summary>
public sealed class ConsultaDeConfiguracionDeEmpresa(ComandosSql sql) : IConfiguracionDeEmpresa
{
    public async Task<bool?> PreciosConImpuestoAsync(Guid empresaId, CancellationToken cancelacion) =>
        await sql.ListarAsync("SELECT precios_con_impuesto FROM core_empresa WHERE id = @e", l => l.GetBoolean(0), cancelacion, ("@e", empresaId)) is [var valor] ? valor : null;

    public async Task<string?> MonedaAsync(Guid empresaId, CancellationToken cancelacion) =>
        await sql.ListarAsync("SELECT moneda FROM core_empresa WHERE id = @e", l => l.GetString(0), cancelacion, ("@e", empresaId)) is [var valor] ? valor : null;
}

/// <summary>Implementa <see cref="IConsultaDeHistorial"/>: lee <c>core_bitacora</c> de una entidad, de la empresa que se pide.</summary>
public sealed class ConsultaDeHistorial(ComandosSql sql) : IConsultaDeHistorial
{
    public async Task<(IReadOnlyList<RegistroDeHistorial> Registros, int Total)> ListarAsync(
        Guid empresaId, string entidad, Guid entidadId, DateTimeOffset? desde, DateTimeOffset? hasta, int saltar, int tomar, CancellationToken cancelacion)
    {
        const string Filtro =
            " FROM core_bitacora WHERE empresa_id = @e AND entidad = @n AND entidad_id = @i AND (@desde IS NULL OR creado_en >= @desde) AND (@hasta IS NULL OR creado_en <= @hasta)";
        var parametros = new (string, object?)[] { ("@e", empresaId), ("@n", entidad), ("@i", entidadId), ("@desde", desde), ("@hasta", hasta) };
        var total = (int)await sql.ContarAsync("SELECT COUNT(*)" + Filtro, cancelacion, parametros);
        var filas = await sql.ListarAsync(
            "SELECT id, creado_en, usuario_id, entidad, entidad_id, accion, valores_anteriores, valores_nuevos, autorizacion_id" + Filtro
            + " ORDER BY creado_en DESC, id DESC LIMIT @tomar OFFSET @saltar",
            l => new RegistroDeHistorial(
                l.GetGuid(0),
                ComandosSql.Fecha(l, 1),
                ComandosSql.GuidONulo(l, 2),
                l.GetString(3),
                l.GetGuid(4),
                l.GetString(5),
                l.IsDBNull(6) ? null : JsonElement.Parse(l.GetString(6)),
                l.IsDBNull(7) ? null : JsonElement.Parse(l.GetString(7)),
                ComandosSql.GuidONulo(l, 8)),
            cancelacion,
            [.. parametros, ("@tomar", tomar), ("@saltar", saltar)]);
        return (filas, total);
    }
}

/// <summary>Implementa <see cref="IMotivos"/> sobre <c>core_motivo</c>.</summary>
public sealed class ConsultaDeMotivos(ComandosSql sql) : IMotivos
{
    public async Task<bool> ExisteActivoAsync(Guid empresaId, Guid motivoId, CancellationToken cancelacion) =>
        await sql.ContarAsync(
            "SELECT COUNT(*) FROM core_motivo WHERE id = @m AND activo = 1 AND (empresa_id IS NULL OR empresa_id = @e)", cancelacion, ("@m", motivoId), ("@e", empresaId)) > 0;

    public async Task<bool> ExisteActivoDeTipoAsync(Guid empresaId, Guid motivoId, string tipo, CancellationToken cancelacion) =>
        await sql.ContarAsync(
            "SELECT COUNT(*) FROM core_motivo WHERE id = @m AND activo = 1 AND tipo = @t AND (empresa_id IS NULL OR empresa_id = @e)", cancelacion, ("@m", motivoId), ("@t", tipo), ("@e", empresaId)) > 0;

    public async Task<string?> DescripcionAsync(Guid empresaId, Guid motivoId, CancellationToken cancelacion) =>
        (await sql.ListarAsync(
            "SELECT descripcion FROM core_motivo WHERE id = @m AND (empresa_id IS NULL OR empresa_id = @e)", l => l.GetString(0), cancelacion, ("@m", motivoId), ("@e", empresaId))).SingleOrDefault();
}
