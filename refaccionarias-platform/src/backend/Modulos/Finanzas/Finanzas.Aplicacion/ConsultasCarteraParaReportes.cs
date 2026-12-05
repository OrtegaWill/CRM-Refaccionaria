using System.Globalization;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Finanzas.Aplicacion;

/// <summary>
/// Implementa <see cref="IConsultasCartera"/> (SPEC-REP-001 §2.4) sobre las tablas de FIN. Saldo = Σ saldo mayor que cero de los documentos por cobrar; vencido, los de <c>vence &lt; hoy</c>. Los días de gracia
/// bloquean el crédito y no cambian lo vencido. El nombre del cliente lo pide a TER.
/// </summary>
public sealed class ConsultasCarteraParaReportes(ComandosSql sql, ITerceros terceros) : IConsultasCartera
{
    public async Task<IReadOnlyList<FilaDeCartera>> CarteraAsync(AlcanceDeReporte alcance, DateOnly hoy, FiltroDeCartera filtro, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(filtro);
        var parametros = new List<(string, object?)> { ("@e", alcance.EmpresaId), ("@hoy", hoy.ToDateTime(TimeOnly.MinValue)) };
        var sucursales = string.Join(", ", alcance.SucursalIds.Select((_, i) => "@s" + i.ToString(CultureInfo.InvariantCulture)));
        parametros.AddRange(alcance.SucursalIds.Select((s, i) => ("@s" + i.ToString(CultureInfo.InvariantCulture), (object?)s)));
        var condicion = $"d.empresa_id = @e AND d.sucursal_id IN ({sucursales}) AND d.saldo > 0";
        if (filtro.ClienteId is { } cliente)
        {
            condicion += " AND d.tercero_id = @cli";
            parametros.Add(("@cli", cliente));
        }

        var filas = await sql.ListarAsync(
            "SELECT d.tercero_id, COUNT(*), SUM(d.saldo), SUM(CASE WHEN d.vence >= @hoy THEN d.saldo ELSE 0 END), SUM(CASE WHEN d.vence < @hoy THEN d.saldo ELSE 0 END), "
            + "MAX(CASE WHEN d.vence < @hoy THEN DATEDIFF(@hoy, d.vence) ELSE 0 END), "
            + "(SELECT l.limite FROM fin_linea_credito l WHERE l.empresa_id = @e AND l.tercero_id = d.tercero_id), "
            + "(SELECT COALESCE(SUM(f.saldo), 0) FROM fin_saldo_favor f WHERE f.empresa_id = @e AND f.tercero_id = d.tercero_id), "
            + "SUM(CASE WHEN d.origen_tipo = 'fin.saldo_inicial' THEN d.saldo ELSE 0 END) "
            + $"FROM fin_documento_cobrar d WHERE {condicion} GROUP BY d.tercero_id" + (filtro.SoloVencidos ? " HAVING SUM(CASE WHEN d.vence < @hoy THEN d.saldo ELSE 0 END) > 0" : string.Empty),
            l => (Cliente: l.GetGuid(0), Documentos: l.GetInt64(1), Saldo: l.GetDecimal(2), PorVencer: l.GetDecimal(3), Vencido: l.GetDecimal(4), Dias: Convert.ToInt32(l.GetValue(5), CultureInfo.InvariantCulture),
                Limite: l.IsDBNull(6) ? (decimal?)null : l.GetDecimal(6), Favor: l.GetDecimal(7), Inicial: l.GetDecimal(8)),
            cancelacion, [.. parametros]);
        var nombres = await terceros.NombresAsync(alcance.EmpresaId, [.. filas.Select(f => f.Cliente)], cancelacion);
        var resultado = new List<FilaDeCartera>(filas.Count);
        foreach (var f in filas)
        {
            var nombre = nombres.TryGetValue(f.Cliente, out var n) ? n : string.Empty;
            resultado.Add(new FilaDeCartera(f.Cliente, nombre, f.Documentos, f.Saldo, f.PorVencer, f.Vencido, f.Dias, f.Limite, f.Favor, f.Inicial));
        }

        return resultado;
    }
}
