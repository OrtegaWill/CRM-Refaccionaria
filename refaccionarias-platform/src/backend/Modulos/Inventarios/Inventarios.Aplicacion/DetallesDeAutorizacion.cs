using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Inventarios.Aplicacion;

/// <summary>
/// Arma los detalles que acompañan a una solicitud de autorización de INV (DEC-137, H1): almacén, motivo y los artículos con su cantidad,
/// los de mayor cantidad primero y «y N más» si no caben en los 12 pares que admite CORE. Nunca costos ni identificadores.
/// </summary>
internal static class DetallesDeAutorizacion
{
    private const int Pares = 12;

    public static async Task<string> NombreDeAlmacenAsync(ComandosSql sql, Guid empresaId, Guid sucursalId, Guid almacenId, CancellationToken cancelacion) =>
        (await sql.ListarAsync(
            "SELECT nombre FROM inv_almacen WHERE id = @a AND empresa_id = @e AND sucursal_id = @s", l => l.GetString(0), cancelacion,
            ("@a", almacenId), ("@e", empresaId), ("@s", sucursalId))).SingleOrDefault() ?? string.Empty;

    /// <param name="conceptos">Contrato de CAT para leer código y nombre en una sola consulta.</param>
    /// <param name="empresaId">La empresa de la sesión.</param>
    /// <param name="fijos">Pares que van siempre al principio (almacén, motivo…); los vacíos se omiten.</param>
    /// <param name="lineas">Artículo y cantidad; las repetidas del mismo artículo se suman. La cantidad lleva signo si importa (+ entra, − sale).</param>
    /// <param name="conSigno">Escribe «+» a las cantidades positivas.</param>
    /// <param name="cancelacion">Cancelación de la operación.</param>
    public static async Task<IReadOnlyList<DetalleDeAutorizacion>> ArmarAsync(
        IConceptos conceptos, Guid empresaId, IEnumerable<DetalleDeAutorizacion> fijos, IEnumerable<(Guid ConceptoId, decimal Cantidad)> lineas, bool conSigno, CancellationToken cancelacion)
    {
        var resultado = fijos.Where(d => !string.IsNullOrWhiteSpace(d.Valor)).ToList();
        var agrupadas = lineas.GroupBy(l => l.ConceptoId).Select(g => (ConceptoId: g.Key, Cantidad: g.Sum(x => x.Cantidad)))
            .OrderByDescending(x => Math.Abs(x.Cantidad)).ThenBy(x => x.ConceptoId).ToList();
        var nombres = await conceptos.ObtenerVariosAsync(empresaId, [.. agrupadas.Select(x => x.ConceptoId)], cancelacion);
        var legibles = agrupadas.Where(x => nombres.ContainsKey(x.ConceptoId)).ToList();
        var lugar = Pares - resultado.Count;
        var caben = legibles.Count <= lugar ? legibles.Count : lugar - 1;
        foreach (var (conceptoId, cantidad) in legibles.Take(caben))
        {
            var c = nombres[conceptoId];
            resultado.Add(new DetalleDeAutorizacion($"{c.Codigo} · {c.Nombre}", (conSigno && cantidad > 0 ? "+" : string.Empty) + Utiles.Texto(cantidad)));
        }

        if (legibles.Count > caben)
        {
            resultado.Add(new DetalleDeAutorizacion("Otros artículos", $"y {(legibles.Count - caben).ToString(System.Globalization.CultureInfo.InvariantCulture)} más"));
        }

        return resultado;
    }
}
