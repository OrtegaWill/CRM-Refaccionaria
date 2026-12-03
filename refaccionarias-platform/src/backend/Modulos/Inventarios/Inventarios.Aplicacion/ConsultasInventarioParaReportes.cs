using System.Globalization;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Inventarios.Aplicacion;

/// <summary>
/// Implementa <see cref="IConsultasInventario"/> (SPEC-REP-001 §2.3) sobre las tablas de INV. No lee la sesión: el alcance llega como dato. Toda consulta lleva la empresa y las sucursales del alcance. Con
/// <c>ConCosto</c> en falso no lee <c>inv_costo</c> ni <c>costo_promedio_resultante</c>: el costo no sale de INV. Una existencia negativa se devuelve con su signo y se marca.
/// </summary>
public sealed class ConsultasInventarioParaReportes(ComandosSql sql) : IConsultasInventario
{
    /// <summary>Condición común de alcance y filtro. <paramref name="t"/> es el alias de la tabla con <c>empresa_id</c>, <c>sucursal_id</c>, <c>concepto_id</c> y <c>almacen_id</c>; <c>a</c>, el del almacén.</summary>
    private static (string Sql, List<(string, object?)> Parametros) Condicion(AlcanceDeReporte alcance, FiltroDeInventarioParaReporte filtro, string t, bool conAlmacen)
    {
        var parametros = new List<(string, object?)> { ("@e", alcance.EmpresaId) };
        var sucursales = string.Join(", ", alcance.SucursalIds.Select((_, i) => "@s" + i.ToString(CultureInfo.InvariantCulture)));
        parametros.AddRange(alcance.SucursalIds.Select((s, i) => ("@s" + i.ToString(CultureInfo.InvariantCulture), (object?)s)));
        var c = $"{t}.empresa_id = @e AND {t}.sucursal_id IN ({sucursales})";
        if (filtro.ConceptoId is { } concepto)
        {
            c += $" AND {t}.concepto_id = @conc";
            parametros.Add(("@conc", concepto));
        }

        if (conAlmacen && filtro.AlmacenId is { } almacen)
        {
            c += $" AND {t}.almacen_id = @alm";
            parametros.Add(("@alm", almacen));
        }

        if (conAlmacen && filtro.TipoAlmacen is { } tipo)
        {
            c += " AND a.tipo = @tipoalm";
            parametros.Add(("@tipoalm", tipo));
        }

        return (c, parametros);
    }

    private static decimal? DecimalONulo(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetDecimal(i);

    public async Task<IReadOnlyList<FilaDeExistencia>> ExistenciasAsync(AlcanceDeReporte alcance, FiltroDeInventarioParaReporte filtro, DateTimeOffset? corte, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(filtro);
        if (corte is null)
        {
            var (c, p) = Condicion(alcance, filtro, "s", true);
            var costo = alcance.ConCosto ? "k.costo_promedio" : "NULL";
            var union = alcance.ConCosto ? " LEFT JOIN inv_costo k ON k.sucursal_id = s.sucursal_id AND k.concepto_id = s.concepto_id" : string.Empty;
            var cero = filtro.IncluirCero ? string.Empty : " AND (s.existencia <> 0 OR s.reservado <> 0 OR s.en_transito <> 0)";
            return await sql.ListarAsync(
                $"SELECT s.sucursal_id, s.concepto_id, s.almacen_id, a.nombre, s.existencia, s.reservado, s.en_transito, {costo} FROM inv_saldo s JOIN inv_almacen a ON a.id = s.almacen_id{union} WHERE {c}{cero}",
                l => new FilaDeExistencia(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetString(3), l.GetDecimal(4), l.GetDecimal(5), l.GetDecimal(4) - l.GetDecimal(5), l.GetDecimal(6), DecimalONulo(l, 7), l.GetDecimal(4) < 0),
                cancelacion, [.. p]);
        }

        // Al cierre de un día: el último movimiento de cada producto y almacén da la existencia; el último del producto en la sucursal, el costo (SC-013).
        var (cm, pm) = Condicion(alcance, filtro, "m", false);
        pm.Add(("@corte", Truncar(corte.Value)));
        var filtroAlmacen = string.Empty;
        if (filtro.AlmacenId is { } alm)
        {
            filtroAlmacen += " AND m.almacen_id = @alm";
            pm.Add(("@alm", alm));
        }

        if (filtro.TipoAlmacen is { } tipo)
        {
            filtroAlmacen += " AND m.almacen_id IN (SELECT a.id FROM inv_almacen a WHERE a.empresa_id = @e AND a.tipo = @tipoalm)";
            pm.Add(("@tipoalm", tipo));
        }

        var costoCte = alcance.ConCosto
            ? ", costo AS (SELECT m.sucursal_id, m.concepto_id, m.costo_promedio_resultante AS c, ROW_NUMBER() OVER (PARTITION BY m.sucursal_id, m.concepto_id ORDER BY m.creado_en DESC, m.secuencia DESC) AS n FROM inv_movimiento m WHERE " + cm + " AND m.creado_en < @corte)"
            : string.Empty;
        var costoSel = alcance.ConCosto ? "k.c" : "NULL";
        var costoUnion = alcance.ConCosto ? " LEFT JOIN costo k ON k.sucursal_id = u.sucursal_id AND k.concepto_id = u.concepto_id AND k.n = 1" : string.Empty;
        var ceroCorte = filtro.IncluirCero ? string.Empty : " AND u.ex <> 0";
        return await sql.ListarAsync(
            "WITH ult AS (SELECT m.sucursal_id, m.concepto_id, m.almacen_id, m.existencia_resultante AS ex, ROW_NUMBER() OVER (PARTITION BY m.sucursal_id, m.concepto_id, m.almacen_id ORDER BY m.creado_en DESC, m.secuencia DESC) AS n "
            + "FROM inv_movimiento m WHERE " + cm + filtroAlmacen + " AND m.creado_en < @corte)" + costoCte
            + $" SELECT u.sucursal_id, u.concepto_id, u.almacen_id, a.nombre, u.ex, {costoSel} FROM ult u JOIN inv_almacen a ON a.id = u.almacen_id{costoUnion} WHERE u.n = 1{ceroCorte}",
            l => new FilaDeExistencia(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetString(3), l.GetDecimal(4), null, null, null, DecimalONulo(l, 5), l.GetDecimal(4) < 0),
            cancelacion, [.. pm]);
    }

    public async Task<ResultadoPorAgotarse> PorAgotarseAsync(AlcanceDeReporte alcance, FiltroDeInventarioParaReporte filtro, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(filtro);
        var (c, p) = Condicion(alcance, filtro, "pa", true);
        var filas = await sql.ListarAsync(
            "SELECT pa.sucursal_id, pa.concepto_id, pa.almacen_id, a.nombre, COALESCE(s.existencia, 0), COALESCE(s.reservado, 0), COALESCE(s.en_transito, 0), pa.minimo, pa.punto_reorden, pa.maximo "
            + "FROM inv_producto_almacen pa JOIN inv_almacen a ON a.id = pa.almacen_id "
            + "LEFT JOIN inv_saldo s ON s.sucursal_id = pa.sucursal_id AND s.concepto_id = pa.concepto_id AND s.almacen_id = pa.almacen_id "
            + $"WHERE {c} AND pa.punto_reorden IS NOT NULL AND COALESCE(s.existencia, 0) - COALESCE(s.reservado, 0) <= pa.punto_reorden",
            l =>
            {
                var existencia = l.GetDecimal(4);
                var disponible = existencia - l.GetDecimal(5);
                var enTransito = l.GetDecimal(6);
                var maximo = DecimalONulo(l, 9);
                return new FilaPorAgotarse(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetString(3), existencia, disponible, enTransito, DecimalONulo(l, 7), l.GetDecimal(8), maximo, maximo is { } m ? Math.Max(m - disponible - enTransito, 0m) : null);
            },
            cancelacion, [.. p]);
        var (cs, ps) = Condicion(alcance, filtro, "s", true);
        // Un producto sin punto de reorden en alguno de sus almacenes con existencia; REP lo cuenta una vez, ya filtrado por CAT.
        var sin = await sql.ListarAsync(
            "SELECT DISTINCT s.concepto_id FROM inv_saldo s JOIN inv_almacen a ON a.id = s.almacen_id "
            + "LEFT JOIN inv_producto_almacen pa ON pa.almacen_id = s.almacen_id AND pa.concepto_id = s.concepto_id AND pa.sucursal_id = s.sucursal_id "
            + $"WHERE {cs} AND s.existencia > 0 AND pa.punto_reorden IS NULL",
            l => l.GetGuid(0),
            cancelacion, [.. ps]);
        return new ResultadoPorAgotarse(filas, sin);
    }

    public async Task<IReadOnlyList<FilaSinMovimiento>> SinMovimientoAsync(AlcanceDeReporte alcance, FiltroDeInventarioParaReporte filtro, DateTimeOffset desde, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(filtro);
        var (c, p) = Condicion(alcance, filtro, "s", true);
        p.Add(("@desde", Truncar(desde)));
        var costo = alcance.ConCosto ? "k.costo_promedio" : "NULL";
        var union = alcance.ConCosto ? " LEFT JOIN inv_costo k ON k.sucursal_id = s.sucursal_id AND k.concepto_id = s.concepto_id" : string.Empty;
        const string Salida = "(SELECT MAX(m.creado_en) FROM inv_movimiento m WHERE m.sucursal_id = s.sucursal_id AND m.concepto_id = s.concepto_id AND m.almacen_id = s.almacen_id AND m.tipo IN ('salida_venta', 'salida_consumo_orden'))";
        const string Entrada = "(SELECT MAX(m.creado_en) FROM inv_movimiento m WHERE m.sucursal_id = s.sucursal_id AND m.concepto_id = s.concepto_id AND m.almacen_id = s.almacen_id AND m.sentido = 1)";
        return await sql.ListarAsync(
            $"SELECT s.sucursal_id, s.concepto_id, s.almacen_id, a.nombre, s.existencia, {Salida} AS salida, {Entrada} AS entrada, {costo} FROM inv_saldo s JOIN inv_almacen a ON a.id = s.almacen_id{union} "
            + $"WHERE {c} AND s.existencia > 0 HAVING salida IS NULL OR salida < @desde",
            l => new FilaSinMovimiento(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetString(3), l.GetDecimal(4), ComandosSql.FechaONula(l, 5), ComandosSql.FechaONula(l, 6), DecimalONulo(l, 7)),
            cancelacion, [.. p]);
    }

    public async Task<IReadOnlyList<FilaDeKardexResumido>> KardexResumidoAsync(AlcanceDeReporte alcance, FiltroDeInventarioParaReporte filtro, PeriodoDeReporte periodo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(filtro);
        ArgumentNullException.ThrowIfNull(periodo);
        var (c, p) = Condicion(alcance, filtro, "m", false);
        var almacen = string.Empty;
        if (filtro.AlmacenId is { } alm)
        {
            almacen += " AND m.almacen_id = @alm";
            p.Add(("@alm", alm));
        }

        if (filtro.TipoAlmacen is { } tipo)
        {
            almacen += " AND m.almacen_id IN (SELECT a2.id FROM inv_almacen a2 WHERE a2.empresa_id = @e AND a2.tipo = @tipoalm)";
            p.Add(("@tipoalm", tipo));
        }

        p.Add(("@ini", Truncar(periodo.Inicio)));
        p.Add(("@fin", Truncar(periodo.FinExcluido)));
        return await sql.ListarAsync(
            "WITH par AS (SELECT m.sucursal_id, m.concepto_id, m.almacen_id, "
            + "SUM(CASE WHEN m.creado_en >= @ini AND m.sentido = 1 THEN m.cantidad ELSE 0 END) AS ent, SUM(CASE WHEN m.creado_en >= @ini AND m.sentido = -1 THEN m.cantidad ELSE 0 END) AS sal "
            + $"FROM inv_movimiento m WHERE {c}{almacen} AND m.creado_en < @fin GROUP BY m.sucursal_id, m.concepto_id, m.almacen_id), "
            + "ini AS (SELECT m.sucursal_id, m.concepto_id, m.almacen_id, m.existencia_resultante AS ex, ROW_NUMBER() OVER (PARTITION BY m.sucursal_id, m.concepto_id, m.almacen_id ORDER BY m.creado_en DESC, m.secuencia DESC) AS n "
            + $"FROM inv_movimiento m WHERE {c}{almacen} AND m.creado_en < @ini) "
            + "SELECT q.sucursal_id, q.concepto_id, q.almacen_id, a.nombre, COALESCE(i.ex, 0), q.ent, q.sal FROM par q JOIN inv_almacen a ON a.id = q.almacen_id "
            + "LEFT JOIN ini i ON i.sucursal_id = q.sucursal_id AND i.concepto_id = q.concepto_id AND i.almacen_id = q.almacen_id AND i.n = 1 WHERE COALESCE(i.ex, 0) <> 0 OR q.ent <> 0 OR q.sal <> 0",
            l => new FilaDeKardexResumido(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetString(3), l.GetDecimal(4), l.GetDecimal(5), l.GetDecimal(6), l.GetDecimal(4) + l.GetDecimal(5) - l.GetDecimal(6)),
            cancelacion, [.. p]);
    }

    public async Task<IReadOnlyList<FilaDeNegativo>> NegativosAsync(AlcanceDeReporte alcance, FiltroDeInventarioParaReporte filtro, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(filtro);
        var (c, p) = Condicion(alcance, filtro, "n", true);
        return await sql.ListarAsync(
            "SELECT n.id, n.sucursal_id, n.concepto_id, n.almacen_id, a.nombre, n.creado_en, n.cantidad, n.cantidad_regularizada, n.autorizacion_id, COALESCE(s.existencia, 0) "
            + "FROM inv_negativo_pendiente n JOIN inv_almacen a ON a.id = n.almacen_id "
            + "LEFT JOIN inv_saldo s ON s.sucursal_id = n.sucursal_id AND s.concepto_id = n.concepto_id AND s.almacen_id = n.almacen_id "
            + $"WHERE {c} AND n.estado = 'pendiente'",
            l => new FilaDeNegativo(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetGuid(3), l.GetString(4), ComandosSql.Fecha(l, 5), l.GetDecimal(6), l.GetDecimal(7), l.GetDecimal(6) - l.GetDecimal(7), ComandosSql.GuidONulo(l, 8), l.GetDecimal(9)),
            cancelacion, [.. p]);
    }

    public async Task<IReadOnlyList<FilaDeReserva>> ReservasAsync(AlcanceDeReporte alcance, FiltroDeInventarioParaReporte filtro, DateTimeOffset ahora, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(filtro);
        var (c, p) = Condicion(alcance, filtro, "r", true);
        return await sql.ListarAsync(
            "SELECT r.id, r.sucursal_id, r.concepto_id, r.almacen_id, a.nombre, r.creado_en, r.origen_tipo, r.origen_id, r.cantidad, r.cantidad_consumida, r.vigente_hasta, r.creado_por "
            + $"FROM inv_reserva r JOIN inv_almacen a ON a.id = r.almacen_id WHERE {c} AND r.estado = 'activa'",
            l =>
            {
                var vigente = ComandosSql.FechaONula(l, 10);
                return new FilaDeReserva(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetGuid(3), l.GetString(4), ComandosSql.Fecha(l, 5), l.GetString(6), l.GetGuid(7), l.GetDecimal(8), l.GetDecimal(9), l.GetDecimal(8) - l.GetDecimal(9), vigente, vigente is { } v && v < ahora, ComandosSql.GuidONulo(l, 11));
            },
            cancelacion, [.. p]);
    }

    private static DateTimeOffset Truncar(DateTimeOffset f) => new(f.UtcTicks - (f.UtcTicks % TimeSpan.TicksPerMillisecond), TimeSpan.Zero);
}
