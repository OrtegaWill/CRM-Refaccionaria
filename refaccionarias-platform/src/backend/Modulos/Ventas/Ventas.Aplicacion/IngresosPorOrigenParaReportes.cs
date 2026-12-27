using Plataforma.Core.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>
/// Implementa <see cref="IIngresosPorOrigen"/> (IT-803) con las mismas condiciones y la misma fórmula de venta neta que <c>VentasAsync</c>: <c>Rango</c> y <c>FiltrosDeDocumento</c> para el alcance y las
/// fechas, y <c>Fila</c> y <c>Centavos</c> para la venta neta sin impuestos. Solo se añade el filtro por origen y la agrupación por el tipo de concepto de la línea.
/// </summary>
public sealed partial class ConsultasVentasParaReportes : IIngresosPorOrigen
{
    public async Task<IReadOnlyList<IngresoPorTipoDeConcepto>> PorTipoDeConceptoAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, string origenTipo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(periodo);
        ArgumentException.ThrowIfNullOrWhiteSpace(origenTipo);
        if (alcance.SucursalIds.Count == 0)
        {
            return [];
        }

        var resultado = new Dictionary<string, Acumulado>(StringComparer.Ordinal);

        async Task LeerAsync(string campos, string desde, string alias, Func<Acumulado, decimal, decimal, Acumulado> aplicar)
        {
            var c = Rango(alcance, alias, periodo.Inicio, periodo.FinExcluido);
            FiltrosDeDocumento(c, null, alcance.SoloUsuarioId, null, null);
            c.Sql += " AND d.origen_tipo = @orig";
            c.Parametros.Add(("@orig", origenTipo));
            var filas = await sql.ListarAsync(
                $"SELECT l.tipo_concepto, {campos}{desde}{c.Sql} GROUP BY 1",
                l => (K: l.GetString(0), X: Dec(l.GetValue(1)), Y: Dec(l.GetValue(2))), cancelacion, [.. c.Parametros]);
            foreach (var (k, x, y) in filas)
            {
                resultado[k] = aplicar(resultado.GetValueOrDefault(k, Acumulado.Cero), x, y);
            }
        }

        const string Lineas = " FROM ven_documento d JOIN ven_documento_linea l ON l.documento_id = d.id";
        const string LineasDeCancelado = " FROM ven_cancelacion c JOIN ven_documento d ON d.id = c.documento_id AND d.empresa_id = c.empresa_id JOIN ven_documento_linea l ON l.documento_id = d.id";
        await LeerAsync("SUM(l.base), COUNT(DISTINCT d.id)", Lineas, "d", (o, x, y) => o with { Bruta = x, Documentos = (long)y });
        await LeerAsync("SUM(i.monto), 0", Lineas + " JOIN ven_documento_linea_impuesto i ON i.linea_id = l.id", "d", (o, x, _) => o with { Bruta = o.Bruta + x, ImpuestosVenta = x });
        await LeerAsync("SUM(l.base), 0", LineasDeCancelado, "c", (o, x, _) => o with { Cancelado = x });
        await LeerAsync("SUM(i.monto), 0", LineasDeCancelado + " JOIN ven_documento_linea_impuesto i ON i.linea_id = l.id", "c", (o, x, _) => o with { Cancelado = o.Cancelado + x, ImpuestosCancelado = x });
        await LeerAsync(
            "SUM(dl.importe), SUM(dl.base)",
            " FROM ven_devolucion v JOIN ven_devolucion_linea dl ON dl.devolucion_id = v.id JOIN ven_documento_linea l ON l.id = dl.linea_id JOIN ven_documento d ON d.id = v.documento_id AND d.empresa_id = v.empresa_id",
            "v", (o, x, y) => o with { Devuelto = x, ImpuestosDevuelto = x - y });
        return [.. resultado.OrderBy(r => r.Key, StringComparer.Ordinal).Select(r => new IngresoPorTipoDeConcepto(r.Key, Fila(null, null, null, Centavos(r.Value)).VentaNetaSinImpuesto, r.Value.Documentos))];
    }
}
