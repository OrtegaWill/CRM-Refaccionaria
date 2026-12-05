using System.Globalization;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido.Datos;

namespace Plataforma.Catalogo.Aplicacion;

/// <summary>Implementa <see cref="IConsultasCatalogo"/> (SPEC-REP-001 §5) sobre las tablas de CAT, en lotes de 1,000 y siempre con la empresa.</summary>
public sealed class ConsultasCatalogoParaReportes(ComandosSql sql) : IConsultasCatalogo
{
    private const int TamanoDeLote = 1000;

    public async Task<IReadOnlyList<ClasificacionDeConcepto>> ClasificacionAsync(Guid empresaId, IReadOnlyCollection<Guid> conceptoIds, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(conceptoIds);
        var resultado = new List<ClasificacionDeConcepto>();
        foreach (var lote in conceptoIds.Distinct().Chunk(TamanoDeLote))
        {
            var nombres = string.Join(", ", lote.Select((_, i) => "@c" + i.ToString(CultureInfo.InvariantCulture)));
            var parametros = new List<(string, object?)> { ("@e", empresaId) };
            parametros.AddRange(lote.Select((id, i) => ("@c" + i.ToString(CultureInfo.InvariantCulture), (object?)id)));
            resultado.AddRange(await sql.ListarAsync(
                "SELECT c.id, c.codigo, c.nombre, c.categoria_id, k.nombre, c.marca_id, m.nombre, u.clave FROM cat_concepto c "
                + "LEFT JOIN cat_categoria k ON k.id = c.categoria_id AND k.empresa_id = c.empresa_id "
                + "LEFT JOIN cat_marca m ON m.id = c.marca_id AND m.empresa_id = c.empresa_id "
                + "JOIN cat_unidad_medida u ON u.id = c.unidad_medida_id AND u.empresa_id = c.empresa_id WHERE c.empresa_id = @e AND c.id IN (" + nombres + ")",
                l => new ClasificacionDeConcepto(l.GetGuid(0), l.GetString(1), l.GetString(2), ComandosSql.GuidONulo(l, 3), ComandosSql.TextoONulo(l, 4), ComandosSql.GuidONulo(l, 5), ComandosSql.TextoONulo(l, 6), l.GetString(7)),
                cancelacion, [.. parametros]));
        }

        return resultado;
    }
}
