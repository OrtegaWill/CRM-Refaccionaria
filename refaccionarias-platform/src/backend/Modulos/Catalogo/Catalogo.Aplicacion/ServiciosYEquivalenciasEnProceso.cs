using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido.Datos;

namespace Plataforma.Catalogo.Aplicacion;

/// <summary>El contrato en proceso de servicios (<see cref="IServicios"/>).</summary>
public sealed class ServiciosEnProceso(ComandosSql sql) : IServicios
{
    public async Task<IReadOnlyDictionary<Guid, ServicioConsultado>> ObtenerVariosAsync(Guid empresaId, IReadOnlyCollection<Guid> conceptoIds, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(conceptoIds);
        var resultado = new Dictionary<Guid, ServicioConsultado>();
        foreach (var lote in conceptoIds.Distinct().Chunk(500))
        {
            var nombres = string.Join(", ", lote.Select((_, i) => "@p" + i));
            foreach (var s in await sql.ListarAsync(
                "SELECT c.id, s.precio_minimo, s.duracion_estimada_minutos FROM cat_concepto c "
                + "LEFT JOIN cat_servicio_detalle s ON s.concepto_id = c.id AND s.empresa_id = c.empresa_id "
                + $"WHERE c.empresa_id = @e AND c.tipo = 'servicio' AND c.id IN ({nombres})",
                l => new ServicioConsultado(l.GetGuid(0), Lectura.DecimalONulo(l, 1), Lectura.EnteroONulo(l, 2)),
                cancelacion, [("@e", empresaId), .. lote.Select((id, i) => ("@p" + i, (object?)id))]))
            {
                resultado[s.ConceptoId] = s;
            }
        }

        return resultado;
    }
}

/// <summary>El contrato en proceso de equivalencias (<see cref="IEquivalencias"/>).</summary>
public sealed class EquivalenciasEnProceso(ComandosSql sql) : IEquivalencias
{
    public async Task<bool> SonEquivalentesAsync(Guid empresaId, Guid conceptoId, Guid equivalenteId, CancellationToken cancelacion) =>
        await sql.ContarAsync(
            "SELECT COUNT(*) FROM cat_equivalencia WHERE empresa_id = @e AND activa = 1 "
            + "AND ((concepto_id = @c AND equivalente_id = @q) OR (concepto_id = @q AND equivalente_id = @c AND direccion = 'bidireccional'))",
            cancelacion, ("@e", empresaId), ("@c", conceptoId), ("@q", equivalenteId)) > 0;
}
