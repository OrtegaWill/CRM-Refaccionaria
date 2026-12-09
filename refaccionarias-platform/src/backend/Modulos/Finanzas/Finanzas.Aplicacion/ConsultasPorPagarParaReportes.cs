using System.Globalization;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Finanzas.Aplicacion;

/// <summary>
/// Implementa <see cref="IConsultasPorPagar"/> (SPEC-REP-002 §5.1 y §6.2) sobre las tablas de FIN. Todo se acota por la empresa y las sucursales del alcance, nunca por lo que mande el cliente.
/// Por pagar: Σ saldo de documentos abiertos con saldo mayor que cero; vencido, <c>vence &lt; hoy</c>. El saldo a favor vigente del proveedor va aparte. El nombre lo pide a TER.
/// </summary>
public sealed class ConsultasPorPagarParaReportes(ComandosSql sql, ITerceros terceros) : IConsultasPorPagar
{
    private static (string Sucursales, List<(string, object?)> Parametros) Alcance(AlcanceDeReporte alcance)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        var parametros = new List<(string, object?)> { ("@e", alcance.EmpresaId) };
        parametros.AddRange(alcance.SucursalIds.Select((s, i) => ("@s" + i.ToString(CultureInfo.InvariantCulture), (object?)s)));
        // Sin sucursales, IN () no es válido: una lista con un valor imposible no devuelve filas.
        var lista = alcance.SucursalIds.Count == 0 ? "NULL" : string.Join(", ", alcance.SucursalIds.Select((_, i) => "@s" + i.ToString(CultureInfo.InvariantCulture)));
        return (lista, parametros);
    }

    public async Task<IReadOnlyList<FilaDePorPagar>> PorPagarAsync(AlcanceDeReporte alcance, DateOnly hoy, FiltroDeProveedoresPorPagar filtro, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var (sucursales, parametros) = Alcance(alcance);
        parametros.Add(("@hoy", hoy.ToDateTime(TimeOnly.MinValue)));
        var condicion = $"d.empresa_id = @e AND d.sucursal_id IN ({sucursales}) AND d.estado = 'abierto' AND d.saldo > 0";
        if (filtro.ProveedorId is { } proveedor)
        {
            condicion += " AND d.proveedor_id = @prov";
            parametros.Add(("@prov", proveedor));
        }

        var filas = await sql.ListarAsync(
            "SELECT d.proveedor_id, COUNT(*), SUM(d.saldo), SUM(CASE WHEN d.vence >= @hoy THEN d.saldo ELSE 0 END), SUM(CASE WHEN d.vence < @hoy THEN d.saldo ELSE 0 END), "
            + "MAX(CASE WHEN d.vence < @hoy THEN DATEDIFF(@hoy, d.vence) ELSE 0 END), "
            + $"(SELECT COALESCE(SUM(f.saldo), 0) FROM fin_saldo_favor_proveedor f WHERE f.empresa_id = @e AND f.sucursal_id IN ({sucursales}) AND f.proveedor_id = d.proveedor_id AND f.estado = 'vigente') "
            + $"FROM fin_documento_pagar d WHERE {condicion} GROUP BY d.proveedor_id" + (filtro.SoloVencidos ? " HAVING SUM(CASE WHEN d.vence < @hoy THEN d.saldo ELSE 0 END) > 0" : string.Empty),
            l => (Proveedor: l.GetGuid(0), Documentos: l.GetInt64(1), Saldo: l.GetDecimal(2), PorVencer: l.GetDecimal(3), Vencido: l.GetDecimal(4), Dias: Convert.ToInt32(l.GetValue(5), CultureInfo.InvariantCulture), Favor: l.GetDecimal(6)),
            cancelacion, [.. parametros]);
        var nombres = await terceros.NombresAsync(alcance.EmpresaId, [.. filas.Select(f => f.Proveedor)], cancelacion);
        return [.. filas.Select(f => new FilaDePorPagar(f.Proveedor, nombres.TryGetValue(f.Proveedor, out var n) ? n : string.Empty, f.Documentos, f.Saldo, f.PorVencer, f.Vencido, f.Dias, f.Favor))];
    }

    public async Task<IReadOnlyList<FilaDeAntiguedad>> AntiguedadAsync(AlcanceDeReporte alcance, DateOnly corte, IReadOnlyList<RangoDeAntiguedad> rangos, string tipo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(rangos);
        ArgumentNullException.ThrowIfNull(tipo);
        var (tabla, columna, estado) = tipo switch
        {
            TiposDeAntiguedad.Pagar => ("fin_documento_pagar", "proveedor_id", " AND d.estado = 'abierto'"),
            TiposDeAntiguedad.Cobrar => ("fin_documento_cobrar", "tercero_id", string.Empty),
            _ => throw new ArgumentException("Tipo de antigüedad desconocido.", nameof(tipo)),
        };
        Validar(rangos);

        var (sucursales, parametros) = Alcance(alcance);
        parametros.Add(("@corte", corte.ToDateTime(TimeOnly.MinValue)));
        var sumas = new List<string>();
        for (var i = 0; i < rangos.Count; i++)
        {
            var r = rangos[i];
            parametros.Add(("@d" + i.ToString(CultureInfo.InvariantCulture), r.Desde));
            var dias = $"DATEDIFF(@corte, d.vence) >= @d{i.ToString(CultureInfo.InvariantCulture)}";
            if (r.Hasta is { } hasta)
            {
                parametros.Add(("@h" + i.ToString(CultureInfo.InvariantCulture), hasta));
                dias += $" AND DATEDIFF(@corte, d.vence) <= @h{i.ToString(CultureInfo.InvariantCulture)}";
            }

            sumas.Add($"SUM(CASE WHEN d.vence < @corte AND {dias} THEN d.saldo ELSE 0 END)");
        }

        var filas = await sql.ListarAsync(
            $"SELECT d.{columna}, SUM(d.saldo), SUM(CASE WHEN d.vence >= @corte THEN d.saldo ELSE 0 END)" + string.Concat(sumas.Select(s => ", " + s))
            + $" FROM {tabla} d WHERE d.empresa_id = @e AND d.sucursal_id IN ({sucursales}) AND d.saldo > 0 AND d.fecha_documento <= @corte{estado} GROUP BY d.{columna}",
            l =>
            {
                var porRango = new List<decimal>(rangos.Count);
                for (var i = 0; i < rangos.Count; i++)
                {
                    porRango.Add(l.GetDecimal(3 + i));
                }

                return (Tercero: l.GetGuid(0), Saldo: l.GetDecimal(1), PorVencer: l.GetDecimal(2), PorRango: porRango);
            },
            cancelacion, [.. parametros]);
        var nombres = await terceros.NombresAsync(alcance.EmpresaId, [.. filas.Select(f => f.Tercero)], cancelacion);
        return [.. filas.Select(f => new FilaDeAntiguedad(f.Tercero, nombres.TryGetValue(f.Tercero, out var n) ? n : string.Empty, f.Saldo, f.PorVencer, f.PorRango, f.Saldo - f.PorVencer - f.PorRango.Sum()))];
    }

    private static void Validar(IReadOnlyList<RangoDeAntiguedad> rangos)
    {
        foreach (var r in rangos)
        {
            if (r is null || r.Desde < 1 || (r.Hasta is { } h && h < r.Desde))
            {
                throw new ArgumentException("Rango de antigüedad inválido.", nameof(rangos));
            }
        }

        for (var i = 0; i < rangos.Count; i++)
        {
            for (var j = i + 1; j < rangos.Count; j++)
            {
                var a = rangos[i];
                var b = rangos[j];
                if (a.Desde <= (b.Hasta ?? int.MaxValue) && b.Desde <= (a.Hasta ?? int.MaxValue))
                {
                    throw new ArgumentException("Los rangos de antigüedad se traslapan.", nameof(rangos));
                }
            }
        }
    }
}
