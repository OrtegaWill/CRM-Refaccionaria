using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Aplicacion.Transversales;

/// <summary>Implementa <see cref="IArchivosVinculados"/> sobre <c>core_archivo</c> y <c>core_archivo_vinculo</c>.</summary>
public sealed class ArchivosVinculados(ComandosSql sql, IContextoOperacion contexto, IEnumerable<IEntidadConArchivos> entidades) : IArchivosVinculados
{
    public async Task<IReadOnlyList<ArchivoVinculado>> ObtenerAsync(string entidad, Guid entidadId, IReadOnlyCollection<Guid> archivoIds, CancellationToken cancelacion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entidad);
        ArgumentNullException.ThrowIfNull(archivoIds);
        var sesion = contexto.SesionRequerida;
        // DEC-212: la sucursal filtra salvo que la entidad se declare de empresa; una que nadie declara cuenta como de sucursal. La empresa filtra siempre.
        var deEmpresa = entidades.FirstOrDefault(e => e.Entidad == entidad)?.Alcance == AlcanceDeArchivos.Empresa;
        var deSucursal = deEmpresa ? string.Empty : "AND a.sucursal_id = @s ";
        var resultado = new List<ArchivoVinculado>();
        foreach (var lote in archivoIds.Distinct().Chunk(200))
        {
            var nombres = string.Join(", ", lote.Select((_, i) => "@p" + i));
            (string, object?)[] parametros =
            [
                ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@en", entidad), ("@ei", entidadId),
                .. lote.Select((id, i) => ("@p" + i, (object?)id)),
            ];
            resultado.AddRange(await sql.ListarAsync(
                "SELECT a.id, a.nombre, a.tipo, a.tamano, a.resumen, a.creado_en FROM core_archivo a "
                + $"WHERE a.empresa_id = @e {deSucursal}AND a.id IN ({nombres}) "
                + "AND EXISTS (SELECT 1 FROM core_archivo_vinculo v WHERE v.archivo_id = a.id AND v.entidad = @en AND v.entidad_id = @ei)",
                l => new ArchivoVinculado(
                    l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetInt64(3), Convert.ToHexStringLower(l.GetFieldValue<byte[]>(4)), ComandosSql.Fecha(l, 5)),
                cancelacion,
                parametros));
        }

        return [.. resultado.OrderBy(a => a.CreadoEn).ThenBy(a => a.Id)];
    }
}
