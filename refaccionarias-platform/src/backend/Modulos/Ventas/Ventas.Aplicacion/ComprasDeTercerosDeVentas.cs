using Plataforma.Compartido.Datos;
using Plataforma.Terceros.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>
/// Las ventas confirmadas como compras de un tercero (SPEC-CRM-002 §5 y §6.6, T-06; <see cref="IComprasDeTerceros"/>). Sin sesión: empresa y sucursal llegan como datos y toda consulta las lleva.
/// Compra = <c>ven_documento</c> con estado <c>confirmado</c> (una cancelada no cuenta; una devolución no la borra), por su <c>fecha_local</c> (el día local de la sucursal al confirmar). De solo lectura:
/// la copia de lo vendido (BR-VEN-007) no se toca. El tercero es <c>cliente_id</c>; el nombre, la copia guardada en el documento.
/// </summary>
public sealed class ComprasDeTercerosDeVentas(ComandosSql sql) : IComprasDeTerceros
{
    private const int MaximoDeTerceros = 1000;
    private const string Compra = "empresa_id = @e AND sucursal_id = @s AND estado = 'confirmado'";

    public string Modulo => DeclaracionVentas.Codigo;

    private static (string Lista, List<(string, object?)> P) Terceros(AlcanceDeCompras alcance, IReadOnlyCollection<Guid> ids)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count > MaximoDeTerceros)
        {
            throw new ArgumentOutOfRangeException(nameof(ids), $"Se piden como máximo {MaximoDeTerceros} terceros por llamada.");
        }

        var p = new List<(string, object?)> { ("@e", alcance.EmpresaId), ("@s", alcance.SucursalId) };
        p.AddRange(ids.Select((id, i) => ("@t" + i, (object?)id)));
        return (string.Join(", ", ids.Select((_, i) => "@t" + i)), p);
    }

    private static DateTime Dia(DateOnly d) => d.ToDateTime(TimeOnly.MinValue);

    public async Task<IReadOnlyDictionary<Guid, CompraDeTercero>> UltimasComprasAsync(AlcanceDeCompras alcance, IReadOnlyCollection<Guid> terceroIds, CancellationToken cancelacion)
    {
        var (lista, p) = Terceros(alcance, terceroIds);
        if (terceroIds.Count == 0)
        {
            return new Dictionary<Guid, CompraDeTercero>();
        }

        var filas = await sql.ListarAsync(
            "SELECT cliente_id, id, folio, fecha_local, total, moneda FROM (SELECT cliente_id, id, folio, fecha_local, total, moneda, "
            + "ROW_NUMBER() OVER (PARTITION BY cliente_id ORDER BY fecha_local DESC, creado_en DESC, id DESC) AS pos "
            + $"FROM ven_documento WHERE {Compra} AND cliente_id IN ({lista})) u WHERE pos = 1",
            l => (Tercero: l.GetGuid(0), Compra: new CompraDeTercero(l.GetGuid(1), l.GetString(2), DateOnly.FromDateTime(l.GetDateTime(3)), l.GetDecimal(4), l.GetString(5))), cancelacion, [.. p]);
        return filas.ToDictionary(f => f.Tercero, f => f.Compra);
    }

    public async Task<IReadOnlyDictionary<Guid, ComprasDeUnTercero>> ComprasEnPeriodoAsync(
        AlcanceDeCompras alcance, IReadOnlyCollection<Guid> terceroIds, DateOnly desde, DateOnly hasta, CancellationToken cancelacion)
    {
        var (lista, p) = Terceros(alcance, terceroIds);
        if (terceroIds.Count == 0 || hasta < desde)
        {
            return new Dictionary<Guid, ComprasDeUnTercero>();
        }

        p.AddRange([("@desde", Dia(desde)), ("@hasta", Dia(hasta))]);
        var filas = await sql.ListarAsync(
            $"SELECT cliente_id, moneda, COUNT(*), SUM(total) FROM ven_documento WHERE {Compra} AND cliente_id IN ({lista}) AND fecha_local >= @desde AND fecha_local <= @hasta "
            + "GROUP BY cliente_id, moneda ORDER BY cliente_id, moneda",
            l => (Tercero: l.GetGuid(0), Moneda: l.GetString(1), Compras: (int)l.GetInt64(2), Total: l.GetDecimal(3)), cancelacion, [.. p]);
        return filas.GroupBy(f => f.Tercero).ToDictionary(
            g => g.Key, g => new ComprasDeUnTercero(g.Key, g.Sum(f => f.Compras), [.. g.Select(f => new TotalPorMoneda(f.Moneda, f.Total))]));
    }

    public async Task<PaginaDeTercerosSinCompra> SinCompraAsync(AlcanceDeCompras alcance, DateOnly hoy, int dias, int saltar, int tomar, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentOutOfRangeException.ThrowIfLessThan(dias, 1);
        var p = new (string, object?)[] { ("@e", alcance.EmpresaId), ("@s", alcance.SucursalId), ("@corte", Dia(hoy.AddDays(-dias))) };

        // Última compra por tercero y corte: lo que compró hace N días o antes y nada después. Cancelados fuera antes de agrupar.
        const string Agrupado = $"SELECT cliente_id, MAX(fecha_local) AS ultima FROM ven_documento WHERE {Compra} GROUP BY cliente_id HAVING MAX(fecha_local) <= @corte";
        var total = (int)await sql.ContarAsync($"SELECT COUNT(*) FROM ({Agrupado}) g", cancelacion, p);
        if (tomar <= 0 || total == 0)
        {
            return new PaginaDeTercerosSinCompra(total, []);
        }

        var ids = await sql.ListarAsync(
            $"SELECT cliente_id, ultima FROM ({Agrupado}) g ORDER BY ultima, cliente_id LIMIT @n OFFSET @o", l => l.GetGuid(0), cancelacion, [.. p, ("@n", tomar), ("@o", Math.Max(0, saltar))]);
        var ultimas = await UltimasComprasAsync(alcance, ids, cancelacion);
        var nombres = await sql.ListarAsync(
            "SELECT cliente_id, cliente_nombre FROM (SELECT cliente_id, cliente_nombre, ROW_NUMBER() OVER (PARTITION BY cliente_id ORDER BY fecha_local DESC, creado_en DESC, id DESC) AS pos "
            + $"FROM ven_documento WHERE {Compra} AND cliente_id IN ({string.Join(", ", ids.Select((_, i) => "@t" + i))})) u WHERE pos = 1",
            l => (Tercero: l.GetGuid(0), Nombre: l.GetString(1)), cancelacion, [p[0], p[1], .. ids.Select((id, i) => ("@t" + i, (object?)id))]);
        var porTercero = nombres.ToDictionary(n => n.Tercero, n => n.Nombre);
        return new PaginaDeTercerosSinCompra(total, [.. ids.Where(ultimas.ContainsKey).Select(id => new TerceroSinCompra(id, porTercero[id], ultimas[id]))]);
    }
}
