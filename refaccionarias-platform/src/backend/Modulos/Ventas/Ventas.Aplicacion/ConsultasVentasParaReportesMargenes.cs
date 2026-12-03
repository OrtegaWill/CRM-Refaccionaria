using System.Globalization;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>
/// Márgenes y opciones de filtro de <see cref="ConsultasVentasParaReportes"/> (SPEC-REP-001 §2.5). Una línea tiene costo si <c>costo_unitario</c> es mayor que cero; la venta de las líneas sin costo va
/// aparte y no entra al margen. El costo de una devolución es el de la salida y, si la pieza no reingresó (<c>noReingresa</c>), no se devuelve. Con <c>ConCosto: false</c> ninguna consulta lee
/// <c>costo_unitario</c>.
/// </summary>
public sealed partial class ConsultasVentasParaReportes
{
    private sealed record GrupoDeMargen(decimal Cantidad, decimal Base, decimal SinCosto, decimal Costo)
    {
        public static GrupoDeMargen Cero { get; } = new(0m, 0m, 0m, 0m);
    }

    private const string TieneCosto = "(l.costo_unitario IS NOT NULL AND l.costo_unitario > 0)";

    private static string ClaveDeMargen(AgrupacionDeMargenes agrupar) => agrupar switch
    {
        AgrupacionDeMargenes.Producto => "CAST(BIN_TO_UUID(l.concepto_id) AS CHAR)",
        AgrupacionDeMargenes.Marca => "COALESCE(NULLIF(l.marca_nombre, ''), 'Sin marca')",
        _ => "COALESCE(NULLIF(l.categoria_nombre, ''), 'Sin categoría')",
    };

    private async Task<Dictionary<string, GrupoDeMargen>> MargenPorGrupoAsync(AlcanceDeReporte a, PeriodoDeReporte p, FiltroDeMargenes f, CancellationToken ct)
    {
        var clave = ClaveDeMargen(f.Agrupar);
        var conCosto = a.ConCosto;
        var resultado = new Dictionary<string, GrupoDeMargen>(StringComparer.Ordinal);

        // Venta, cancelación y devolución, cada una en su fecha. La cancelación suma las líneas del documento cancelado; la devolución, solo las devueltas.
        async Task SumarAsync(string desde, Condiciones c, string cantidad, string baseDeLinea, string costoDeLinea, int signo)
        {
            FiltrosDeDocumento(c, f.VendedorId, a.SoloUsuarioId, null, null);
            FiltrosDeLinea(c, null, f.Marca, f.Categoria);
            var sinCosto = conCosto ? $"SUM(CASE WHEN {TieneCosto} THEN CAST(0 AS DECIMAL(18,6)) ELSE {baseDeLinea} END)" : "CAST(0 AS DECIMAL(18,6))";
            var costo = conCosto ? $"SUM({costoDeLinea})" : "CAST(0 AS DECIMAL(18,6))";
            var filas = await sql.ListarAsync(
                $"SELECT {clave}, SUM({cantidad}), SUM({baseDeLinea}), {sinCosto}, {costo}" + desde + c.Sql + " GROUP BY 1",
                l => (K: l.IsDBNull(0) ? string.Empty : l.GetString(0), Q: Dec(l.GetValue(1)), B: Dec(l.GetValue(2)), S: Dec(l.GetValue(3)), C: Dec(l.GetValue(4))), ct, [.. c.Parametros]);
            foreach (var x in filas)
            {
                var o = resultado.GetValueOrDefault(x.K, GrupoDeMargen.Cero);
                resultado[x.K] = new GrupoDeMargen(o.Cantidad + (signo * x.Q), o.Base + (signo * x.B), o.SinCosto + (signo * x.S), o.Costo + (signo * x.C));
            }
        }

        const string costoDeSalida = $"CASE WHEN {TieneCosto} THEN l.cantidad * l.costo_unitario ELSE CAST(0 AS DECIMAL(18,6)) END";
        await SumarAsync(" FROM ven_documento d JOIN ven_documento_linea l ON l.documento_id = d.id", Rango(a, "d", p.Inicio, p.FinExcluido), "l.cantidad", "l.base", costoDeSalida, 1);
        await SumarAsync(
            " FROM ven_cancelacion c JOIN ven_documento d ON d.id = c.documento_id AND d.empresa_id = c.empresa_id JOIN ven_documento_linea l ON l.documento_id = d.id", Rango(a, "c", p.Inicio, p.FinExcluido), "l.cantidad", "l.base", costoDeSalida, -1);

        // Devolución: cantidad × costo de la salida, salvo la pieza que no reingresó, que conserva su costo (la pérdida queda en el margen).
        var costoDevuelto = $"CASE WHEN {TieneCosto} AND dl.destino <> 'noReingresa' THEN dl.cantidad * COALESCE(dl.costo_unitario, l.costo_unitario) ELSE CAST(0 AS DECIMAL(18,6)) END";
        await SumarAsync(
            " FROM ven_devolucion v JOIN ven_devolucion_linea dl ON dl.devolucion_id = v.id JOIN ven_documento_linea l ON l.id = dl.linea_id JOIN ven_documento d ON d.id = v.documento_id AND d.empresa_id = v.empresa_id",
            Rango(a, "v", p.Inicio, p.FinExcluido), "dl.cantidad", "dl.base", costoDevuelto, -1);
        return resultado;
    }

    public async Task<FilasDeReporte<FilaDeMargenes, TotalesDeMargenes>> MargenesAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, FiltroDeMargenes filtro, PaginaDeReporte pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(periodo);
        ArgumentNullException.ThrowIfNull(filtro);
        ArgumentNullException.ThrowIfNull(pagina);
        var grupos = await MargenPorGrupoAsync(alcance, periodo, filtro, cancelacion);
        var conCosto = alcance.ConCosto;
        var filas = new List<FilaDeMargenes>();
        foreach (var (k, g) in grupos)
        {
            var venta = Redondear(g.Base);
            var sinCosto = Redondear(g.SinCosto);
            var costo = Redondear(g.Costo);
            var conCostoVenta = venta - sinCosto;
            Guid? id = filtro.Agrupar == AgrupacionDeMargenes.Producto && Guid.TryParse(k, out var gid) ? gid : null;
            filas.Add(new FilaDeMargenes(
                id, k, filtro.Agrupar == AgrupacionDeMargenes.Producto ? g.Cantidad : null, venta, conCosto ? sinCosto : null, conCosto ? costo : null,
                conCosto ? conCostoVenta - costo : null, conCosto ? Porcentaje(conCostoVenta - costo, conCostoVenta) : null));
        }

        // Totales de todo el filtro: la venta es la suma de las filas y «redondeo» la lleva a la de los documentos (solo sin filtro de línea); el costo se redondea una vez sobre la suma sin redondear.
        var ventaTotal = filas.Sum(f => f.VentaSinImpuesto);
        var sinCostoTotal = Redondear(grupos.Values.Sum(g => g.SinCosto));
        var costoTotal = Redondear(grupos.Values.Sum(g => g.Costo));
        decimal? redondeo = null;
        if (filtro.Marca is null && filtro.Categoria is null)
        {
            var global = (await PorDocumentoAsync(alcance, periodo.Inicio, periodo.FinExcluido, null, new FiltroDeVentas(AgrupacionDeVentas.Dia, filtro.VendedorId), cancelacion)).Values.Aggregate(Acumulado.Cero, Sumar);
            redondeo = Fila(null, null, null, global).VentaNetaSinImpuesto - ventaTotal;
        }

        var conCostoTotal = ventaTotal - sinCostoTotal;
        var totales = new TotalesDeMargenes(ventaTotal, conCosto ? sinCostoTotal : null, conCosto ? costoTotal : null, conCosto ? conCostoTotal - costoTotal : null, conCosto ? Porcentaje(conCostoTotal - costoTotal, conCostoTotal) : null, redondeo);

        var ordenadas = OrdenarMargenes(filas, pagina.Orden, conCosto);
        return new FilasDeReporte<FilaDeMargenes, TotalesDeMargenes>([.. await ConNombresAsync(alcance, ordenadas.Skip(pagina.Saltar).Take(pagina.Tomar).ToList(), filtro.Agrupar, cancelacion)], filas.Count, totales);
    }

    /// <summary>Orden por la columna pedida; el desempate es siempre el grupo. Con <c>ConCosto: false</c> las columnas de costo no ordenan (defensa en profundidad: REP ya las rechaza).</summary>
    private static List<FilaDeMargenes> OrdenarMargenes(List<FilaDeMargenes> filas, string? orden, bool conCosto)
    {
        var texto = string.IsNullOrWhiteSpace(orden) ? "-ventaSinImpuesto" : orden;
        var desc = texto.StartsWith('-');
        var clave = desc ? texto[1..] : texto;
        Func<FilaDeMargenes, IComparable?> sel = clave switch
        {
            "producto" or "marca" or "categoria" => f => f.Grupo,
            "cantidadNeta" => f => f.CantidadNeta,
            "ventaSinCosto" when conCosto => f => f.VentaSinCosto,
            "costo" when conCosto => f => f.Costo,
            "margen" when conCosto => f => f.Margen,
            "margenPorcentaje" when conCosto => f => f.MargenPorcentaje,
            _ => f => f.VentaSinImpuesto,
        };
        var comparador = Comparer<IComparable?>.Create(Comparar);
        var ordenadas = desc ? filas.OrderByDescending(sel, comparador) : filas.OrderBy(sel, comparador);
        return [.. ordenadas.ThenBy(f => f.Grupo, StringComparer.Ordinal)];
    }

    /// <summary>El producto se muestra con la descripción de su última venta (como en <c>ventas</c>).</summary>
    private async Task<List<FilaDeMargenes>> ConNombresAsync(AlcanceDeReporte a, List<FilaDeMargenes> filas, AgrupacionDeMargenes agrupar, CancellationToken ct)
    {
        if (agrupar != AgrupacionDeMargenes.Producto)
        {
            return filas;
        }

        var resultado = new List<FilaDeMargenes>();
        foreach (var f in filas)
        {
            var nombre = f.GrupoId is { } id ? (await UltimaDescripcionAsync(a, id, ct))?.Nombre : null;
            resultado.Add(f with { Grupo = nombre ?? f.Grupo });
        }

        return resultado;
    }

    // ---- ventas bajo margen ----

    public async Task<FilasDeReporte<FilaDeBajoMargen, TotalesDeBajoMargen>> BajoMargenAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, FiltroDeBajoMargen filtro, PaginaDeReporte pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(periodo);
        ArgumentNullException.ThrowIfNull(filtro);
        ArgumentNullException.ThrowIfNull(pagina);
        var conCosto = alcance.ConCosto;
        var c = Rango(alcance, "d", periodo.Inicio, periodo.FinExcluido);
        FiltrosDeDocumento(c, filtro.VendedorId, alcance.SoloUsuarioId, null, null);
        c.Sql += " AND a.excepcion = 'margen'";
        if (filtro.AutorizadorId is { } aut)
        {
            c.Sql += " AND a.autorizador_id = @aut";
            c.Parametros.Add(("@aut", aut));
        }

        const string desde = " FROM ven_documento d JOIN ven_documento_linea l ON l.documento_id = d.id JOIN ven_documento_linea_autorizacion a ON a.linea_id = l.id";
        const string cancelada = "EXISTS (SELECT 1 FROM ven_cancelacion x WHERE x.documento_id = d.id AND x.empresa_id = d.empresa_id)";
        var texto = string.IsNullOrWhiteSpace(pagina.Orden) ? "-fecha" : pagina.Orden;
        var desc = texto.StartsWith('-');
        var columna = (desc ? texto[1..] : texto) switch
        {
            "folio" => "d.folio",
            "cliente" => "d.cliente_nombre",
            "codigo" => "l.codigo",
            "descripcion" => "l.descripcion",
            "cantidad" => "l.cantidad",
            "precioSinImpuesto" => "(l.base / l.cantidad)",
            "ventaSinImpuesto" => "l.base",
            "costoUnitario" when conCosto => "l.costo_unitario",
            "costo" when conCosto => "(l.cantidad * l.costo_unitario)",
            "margen" when conCosto => "(l.base - l.cantidad * l.costo_unitario)",
            "margenPorcentaje" when conCosto => "((l.base - l.cantidad * l.costo_unitario) / NULLIF(l.base, 0))",
            "cancelada" => cancelada,
            _ => "d.creado_en",
        };
        var costoUnitario = conCosto ? "l.costo_unitario" : "CAST(NULL AS DECIMAL(14,4))";
        var filas = await sql.ListarAsync(
            $"SELECT d.id, l.id, d.creado_en, d.folio, d.cliente_id, d.cliente_nombre, d.vendedor_id, l.codigo, l.descripcion, l.cantidad, l.base, {costoUnitario}, a.autorizador_id, {cancelada}"
            + desde + c.Sql + $" ORDER BY {columna} {(desc ? "DESC" : "ASC")}, d.id, l.id, a.id LIMIT @n OFFSET @o",
            l =>
            {
                var cantidad = l.GetDecimal(9);
                var venta = l.GetDecimal(10);
                var unitario = l.IsDBNull(11) || l.GetDecimal(11) <= 0m ? (decimal?)null : l.GetDecimal(11);
                var costo = unitario is null ? (decimal?)null : Redondear(cantidad * unitario.Value);
                var margen = costo is null ? (decimal?)null : Redondear(venta) - costo;
                return new FilaDeBajoMargen(
                    l.GetGuid(0), l.GetGuid(1), Plataforma.Compartido.Datos.ComandosSql.Fecha(l, 2), l.GetString(3), l.GetGuid(4), l.GetString(5), l.GetGuid(6), l.GetString(7), l.GetString(8), cantidad,
                    cantidad > 0m ? Math.Round(venta / cantidad, 4, MidpointRounding.AwayFromZero) : 0m, Redondear(venta), unitario, costo, margen, margen is null ? null : Porcentaje(margen.Value, Redondear(venta)), l.GetGuid(12), l.GetBoolean(13));
            },
            cancelacion, [.. c.Parametros, ("@n", pagina.Tomar), ("@o", pagina.Saltar)]);

        var costoTotal = conCosto ? $"COALESCE(SUM(CASE WHEN {TieneCosto} THEN l.cantidad * l.costo_unitario ELSE CAST(0 AS DECIMAL(18,6)) END), 0), COALESCE(SUM(CASE WHEN {TieneCosto} THEN l.base ELSE CAST(0 AS DECIMAL(18,6)) END), 0)" : "CAST(0 AS DECIMAL(18,6)), CAST(0 AS DECIMAL(18,6))";
        var t = (await sql.ListarAsync(
            $"SELECT COUNT(*), COALESCE(SUM(l.base), 0), {costoTotal}" + desde + c.Sql, l => (N: l.GetInt64(0), V: Dec(l.GetValue(1)), C: Dec(l.GetValue(2)), VC: Dec(l.GetValue(3))), cancelacion, [.. c.Parametros])).Single();
        var costoRedondeado = Redondear(t.C);
        return new FilasDeReporte<FilaDeBajoMargen, TotalesDeBajoMargen>(
            filas, (int)t.N, new TotalesDeBajoMargen(t.N, Redondear(t.V), conCosto ? costoRedondeado : null, conCosto ? Redondear(t.VC) - costoRedondeado : null));
    }

    // ---- opciones de filtro ----

    public async Task<IReadOnlyList<OpcionDeVentas>> OpcionesAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, string reporte, string filtro, string? busqueda, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(periodo);
        ArgumentNullException.ThrowIfNull(reporte);
        ArgumentNullException.ThrowIfNull(filtro);
        const int limite = 5000;
        switch (filtro)
        {
            case "vendedorId":
                return await VendedoresDeAsync(alcance, periodo, reporte, limite, cancelacion);
            case "autorizadorId":
                return await AutorizadoresDeAsync(alcance, periodo, reporte, limite, cancelacion);
            case "marca" or "categoria":
                var nombre = filtro == "marca" ? "COALESCE(NULLIF(l.marca_nombre, ''), 'Sin marca')" : "COALESCE(NULLIF(l.categoria_nombre, ''), 'Sin categoría')";
                var c = Rango(alcance, "d", periodo.Inicio, periodo.FinExcluido);
                FiltrosDeDocumento(c, null, alcance.SoloUsuarioId, null, null);
                if (!string.IsNullOrWhiteSpace(busqueda))
                {
                    c.Sql += $" AND LOCATE(@q, {nombre}) > 0";
                    c.Parametros.Add(("@q", busqueda.Trim()));
                }

                return await sql.ListarAsync(
                    $"SELECT DISTINCT {nombre} FROM ven_documento d JOIN ven_documento_linea l ON l.documento_id = d.id" + c.Sql + $" LIMIT {limite.ToString(CultureInfo.InvariantCulture)}",
                    l => new OpcionDeVentas(null, l.GetString(0)), cancelacion, [.. c.Parametros]);
            default:
                return [];
        }
    }

    private async Task<IReadOnlyList<OpcionDeVentas>> VendedoresDeAsync(AlcanceDeReporte a, PeriodoDeReporte p, string reporte, int limite, CancellationToken ct)
    {
        var ids = new HashSet<Guid>();

        async Task AgregarAsync(string desde, string alias)
        {
            var c = Rango(a, alias, p.Inicio, p.FinExcluido);
            FiltrosDeDocumento(c, null, a.SoloUsuarioId, null, null);
            foreach (var id in await sql.ListarAsync($"SELECT DISTINCT d.vendedor_id{desde}{c.Sql} LIMIT {limite.ToString(CultureInfo.InvariantCulture)}", l => l.GetGuid(0), ct, [.. c.Parametros]))
            {
                _ = ids.Add(id);
            }
        }

        // Cancelaciones y devoluciones se atribuyen al vendedor del documento original.
        if (reporte == "devoluciones")
        {
            await AgregarAsync(" FROM ven_cancelacion c JOIN ven_documento d ON d.id = c.documento_id AND d.empresa_id = c.empresa_id", "c");
            await AgregarAsync(" FROM ven_devolucion v JOIN ven_documento d ON d.id = v.documento_id AND d.empresa_id = v.empresa_id", "v");
        }
        else
        {
            await AgregarAsync(" FROM ven_documento d", "d");
        }

        return [.. ids.Select(i => new OpcionDeVentas(i, null))];
    }

    private async Task<IReadOnlyList<OpcionDeVentas>> AutorizadoresDeAsync(AlcanceDeReporte a, PeriodoDeReporte p, string reporte, int limite, CancellationToken ct)
    {
        if (reporte == "devoluciones")
        {
            var ids = new List<Guid>();
            foreach (var (desde, alias, columnas) in new[]
            {
                (" FROM ven_cancelacion c JOIN ven_documento d ON d.id = c.documento_id AND d.empresa_id = c.empresa_id", "c", new[] { "c.autorizacion_id" }),
                (" FROM ven_devolucion v JOIN ven_documento d ON d.id = v.documento_id AND d.empresa_id = v.empresa_id", "v", new[] { "v.autorizacion_id", "v.autorizacion_plazo_id" }),
            })
            {
                foreach (var columna in columnas)
                {
                    var c = Rango(a, alias, p.Inicio, p.FinExcluido);
                    FiltrosDeDocumento(c, null, a.SoloUsuarioId, null, null);
                    ids.AddRange(await sql.ListarAsync($"SELECT DISTINCT {columna}{desde}{c.Sql} AND {columna} IS NOT NULL LIMIT {limite.ToString(CultureInfo.InvariantCulture)}", l => l.GetGuid(0), ct, [.. c.Parametros]));
                }
            }

            var resoluciones = ids.Count == 0 ? new Dictionary<Guid, ResolucionDeAutorizacion>() : new Dictionary<Guid, ResolucionDeAutorizacion>(await autorizaciones.ResolucionesAsync(ids.Distinct().ToList(), ct));
            return [.. resoluciones.Values.Select(r => r.AutorizadorId).Distinct().Select(i => new OpcionDeVentas(i, null))];
        }

        var cl = Rango(a, "d", p.Inicio, p.FinExcluido);
        FiltrosDeDocumento(cl, null, a.SoloUsuarioId, null, null);
        cl.Sql += reporte == "ventas-bajo-margen" ? " AND x.excepcion = 'margen'" : " AND x.excepcion IN ('descuento', 'precio')";
        return await sql.ListarAsync(
            "SELECT DISTINCT x.autorizador_id FROM ven_documento d JOIN ven_documento_linea l ON l.documento_id = d.id JOIN ven_documento_linea_autorizacion x ON x.linea_id = l.id" + cl.Sql + $" LIMIT {limite.ToString(CultureInfo.InvariantCulture)}",
            l => new OpcionDeVentas(l.GetGuid(0), null), ct, [.. cl.Parametros]);
    }
}
