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
    public async Task<IReadOnlyList<OpcionDeAlmacen>> OpcionesDeAlmacenAsync(AlcanceDeReporte alcance, PeriodoDeReporte? periodo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        var (c, p) = Condicion(alcance, new FiltroDeInventarioParaReporte(), "x", false);
        var origen = "inv_saldo";
        if (periodo is not null)
        {
            origen = "inv_movimiento";
            c += " AND x.creado_en >= @ini AND x.creado_en < @fin";
            p.Add(("@ini", periodo.Inicio));
            p.Add(("@fin", periodo.FinExcluido));
        }

        return await sql.ListarAsync(
            $"SELECT DISTINCT a.id, a.nombre FROM {origen} x JOIN inv_almacen a ON a.id = x.almacen_id WHERE {c} ORDER BY a.nombre, a.id", l => new OpcionDeAlmacen(l.GetGuid(0), l.GetString(1)), cancelacion, [.. p]);
    }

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

        // Al cierre de un día: el último movimiento de cada producto y almacén con saldo da la existencia (se busca con el índice de kardex, un salto por par, no se ordena la tabla); el último del producto
        // en la sucursal, entre sus almacenes, da el costo (SC-013). Con costo el filtro de almacén se aplica al final: el costo puede venir del movimiento de otro almacén.
        var (cm, pm) = Condicion(alcance, filtro, "s", !alcance.ConCosto);
        var (condicionFinal, parametrosFinal) = Condicion(alcance, filtro, "r", true);
        if (alcance.ConCosto)
        {
            pm = parametrosFinal;
        }

        pm.Add(("@corte", Truncar(corte.Value)));
        var unionAlm = alcance.ConCosto ? string.Empty : " JOIN inv_almacen a ON a.id = s.almacen_id";
        var final = alcance.ConCosto ? " AND " + condicionFinal : string.Empty;
        var costoSel = alcance.ConCosto ? "FIRST_VALUE(mm.costo_promedio_resultante) OVER (PARTITION BY u.sucursal_id, u.concepto_id ORDER BY mm.creado_en DESC, mm.secuencia DESC)" : "NULL";
        var ceroCorte = filtro.IncluirCero ? string.Empty : " AND r.ex <> 0";
        return await sql.ListarAsync(
            "WITH ult AS (SELECT s.empresa_id, s.sucursal_id, s.concepto_id, s.almacen_id, "
            + "(SELECT m.secuencia FROM inv_movimiento m WHERE m.concepto_id = s.concepto_id AND m.almacen_id = s.almacen_id AND m.creado_en < @corte ORDER BY m.creado_en DESC, m.secuencia DESC LIMIT 1) AS sec "
            + $"FROM inv_saldo s{unionAlm} WHERE {cm}), "
            + $"r AS (SELECT u.empresa_id, u.sucursal_id, u.concepto_id, u.almacen_id, mm.existencia_resultante AS ex, {costoSel} AS c FROM ult u JOIN inv_movimiento mm ON mm.secuencia = u.sec) "
            + $"SELECT r.sucursal_id, r.concepto_id, r.almacen_id, a.nombre, r.ex, r.c FROM r JOIN inv_almacen a ON a.id = r.almacen_id WHERE r.empresa_id = @e{final}{ceroCorte}",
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
        // Última salida por producto y almacén con el índice de rotación (un salto por tipo) y, solo para los que pasan el corte, la última entrada con el índice de sentido.
        const string Cruce = "m.sucursal_id = {0}.sucursal_id AND m.concepto_id = {0}.concepto_id AND m.almacen_id = {0}.almacen_id";
        var porTipo = (string tipo) => $"(SELECT m.creado_en FROM inv_movimiento m WHERE {string.Format(CultureInfo.InvariantCulture, Cruce, "s")} AND m.tipo = '{tipo}' ORDER BY m.creado_en DESC LIMIT 1)";
        const string Mayor = "GREATEST(COALESCE(x.sv, x.sc), COALESCE(x.sc, x.sv))";
        return await sql.ListarAsync(
            $"SELECT x.sucursal_id, x.concepto_id, x.almacen_id, x.nombre, x.existencia, {Mayor} AS salida, (SELECT m.creado_en FROM inv_movimiento m WHERE {string.Format(CultureInfo.InvariantCulture, Cruce, "x")} AND m.sentido = 1 ORDER BY m.creado_en DESC LIMIT 1) AS entrada, x.costo "
            + $"FROM (SELECT s.sucursal_id, s.concepto_id, s.almacen_id, a.nombre, s.existencia, {porTipo("salida_venta")} AS sv, {porTipo("salida_consumo_orden")} AS sc, {costo} AS costo FROM inv_saldo s JOIN inv_almacen a ON a.id = s.almacen_id{union} "
            + $"WHERE {c} AND s.existencia > 0) x WHERE {Mayor} IS NULL OR {Mayor} < @desde",
            l => new FilaSinMovimiento(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetString(3), l.GetDecimal(4), ComandosSql.FechaONula(l, 5), ComandosSql.FechaONula(l, 6), DecimalONulo(l, 7)),
            cancelacion, [.. p]);
    }

    public async Task<IReadOnlyList<FilaDeKardexResumido>> KardexResumidoAsync(AlcanceDeReporte alcance, FiltroDeInventarioParaReporte filtro, PeriodoDeReporte periodo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(filtro);
        ArgumentNullException.ThrowIfNull(periodo);
        // El inicial es el último movimiento anterior al periodo de cada par con saldo (un salto por el índice de kardex); solo el periodo se recorre y se suma.
        var (c, p) = Condicion(alcance, filtro, "s", true);
        var (cm, _) = Condicion(alcance, filtro, "m", false);
        var almacen = filtro.AlmacenId is null ? string.Empty : " AND m.almacen_id = @alm";
        p.Add(("@ini", Truncar(periodo.Inicio)));
        p.Add(("@fin", Truncar(periodo.FinExcluido)));
        return await sql.ListarAsync(
            "WITH par AS (SELECT m.sucursal_id, m.concepto_id, m.almacen_id, "
            + "SUM(CASE WHEN m.sentido = 1 THEN m.cantidad ELSE 0 END) AS ent, SUM(CASE WHEN m.sentido = -1 THEN m.cantidad ELSE 0 END) AS sal "
            + $"FROM inv_movimiento m WHERE {cm}{almacen} AND m.creado_en >= @ini AND m.creado_en < @fin GROUP BY m.sucursal_id, m.concepto_id, m.almacen_id), "
            + "base AS (SELECT s.sucursal_id, s.concepto_id, s.almacen_id, a.nombre, "
            + "(SELECT m.secuencia FROM inv_movimiento m WHERE m.concepto_id = s.concepto_id AND m.almacen_id = s.almacen_id AND m.creado_en < @ini ORDER BY m.creado_en DESC, m.secuencia DESC LIMIT 1) AS sec "
            + $"FROM inv_saldo s JOIN inv_almacen a ON a.id = s.almacen_id WHERE {c}) "
            + "SELECT b.sucursal_id, b.concepto_id, b.almacen_id, b.nombre, COALESCE(i.existencia_resultante, 0), COALESCE(q.ent, 0), COALESCE(q.sal, 0) FROM base b "
            + "LEFT JOIN inv_movimiento i ON i.secuencia = b.sec LEFT JOIN par q ON q.sucursal_id = b.sucursal_id AND q.concepto_id = b.concepto_id AND q.almacen_id = b.almacen_id "
            + "WHERE COALESCE(i.existencia_resultante, 0) <> 0 OR COALESCE(q.ent, 0) <> 0 OR COALESCE(q.sal, 0) <> 0",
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

    /// <summary>Alcance de empresa y sucursales sobre la tabla con alias <paramref name="t"/> (SPEC-REP-002 §5.2: el alcance llega como dato, nunca del cliente).</summary>
    private static (string Sql, List<(string, object?)> Parametros) Alcance(AlcanceDeReporte alcance, string t)
    {
        var parametros = new List<(string, object?)> { ("@e", alcance.EmpresaId) };
        var nombres = alcance.SucursalIds.Select((_, i) => "@s" + i.ToString(CultureInfo.InvariantCulture)).ToList();
        parametros.AddRange(alcance.SucursalIds.Select((s, i) => (nombres[i], (object?)s)));
        return ($"{t}.empresa_id = @e AND {t}.sucursal_id IN ({string.Join(", ", nombres)})", parametros);
    }

    public async Task<IReadOnlyList<FilaDeTraspaso>> TraspasosAsync(AlcanceDeReporte alcance, FiltroDeTraspasosParaReporte filtro, PeriodoDeReporte? periodo, DateTimeOffset ahora, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(filtro);
        var (c, p) = Alcance(alcance, "t");
        c += " AND t.sucursal_destino_id IS NOT NULL AND t.enviado_en IS NOT NULL";
        if (filtro.Estado is { } estado)
        {
            c += " AND t.estado = @estado";
            p.Add(("@estado", estado));
        }

        if (filtro.SucursalDestinoId is { } destino)
        {
            c += " AND t.sucursal_destino_id = @dest";
            p.Add(("@dest", destino));
        }

        if (filtro.ConceptoId is { } concepto)
        {
            c += " AND EXISTS (SELECT 1 FROM inv_traspaso_linea f WHERE f.traspaso_id = t.id AND f.empresa_id = t.empresa_id AND f.sucursal_id = t.sucursal_id AND f.concepto_id = @conc)";
            p.Add(("@conc", concepto));
        }

        if (periodo is not null)
        {
            c += " AND t.enviado_en >= @ini AND t.enviado_en < @fin";
            p.Add(("@ini", Truncar(periodo.Inicio)));
            p.Add(("@fin", Truncar(periodo.FinExcluido)));
        }

        return await sql.ListarAsync(
            "SELECT t.id, t.sucursal_id, t.sucursal_destino_id, t.folio, t.estado, t.enviado_en, t.cerrado_en, SUM(l.cantidad_enviada), SUM(l.cantidad_recibida), SUM(l.cantidad_danada) "
            + "FROM inv_traspaso t JOIN inv_traspaso_linea l ON l.traspaso_id = t.id AND l.empresa_id = t.empresa_id AND l.sucursal_id = t.sucursal_id "
            + $"WHERE {c} GROUP BY t.id, t.sucursal_id, t.sucursal_destino_id, t.folio, t.estado, t.enviado_en, t.cerrado_en ORDER BY t.enviado_en, t.folio, t.id",
            l =>
            {
                var enviadoEn = ComandosSql.FechaONula(l, 5);
                var cerradoEn = ComandosSql.FechaONula(l, 6);
                var enviado = l.GetDecimal(7);
                var recibido = l.GetDecimal(8);
                int? dias = enviadoEn is { } e && cerradoEn is null && l.GetString(4) != "cerrado" ? Math.Max(0, (int)Math.Floor((ahora - e).TotalDays)) : null;
                return new FilaDeTraspaso(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetString(3), l.GetString(4), enviadoEn, cerradoEn, enviado, recibido, l.GetDecimal(9), enviado - recibido, dias);
            },
            cancelacion, [.. p]);
    }

    public async Task<IReadOnlyList<FilaEnTransito>> EnTransitoAsync(AlcanceDeReporte alcance, FiltroDeTraspasosParaReporte filtro, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(filtro);
        var (ce, p) = Alcance(alcance, "e");
        var (cs, _) = Alcance(alcance, "s");
        var extra = string.Empty;
        if (filtro.SucursalDestinoId is { } destino)
        {
            extra += " AND {t}.sucursal_id = @dest";
            p.Add(("@dest", destino));
        }

        if (filtro.ConceptoId is { } concepto)
        {
            extra += " AND l.concepto_id = @conc";
            p.Add(("@conc", concepto));
        }

        // Lo que viene en camino de otra sucursal es derivado de las líneas abiertas de la copia del destino (D-T06); lo de entre almacenes de la misma sucursal, de inv_saldo.en_transito. Los dos son disjuntos.
        var entrantes = await sql.ListarAsync(
            "SELECT e.sucursal_id, l.concepto_id, SUM(l.cantidad_enviada - l.cantidad_recibida - l.cantidad_danada) FROM inv_traspaso_entrante e "
            + "JOIN inv_traspaso_entrante_linea l ON l.traspaso_entrante_id = e.id AND l.empresa_id = e.empresa_id AND l.sucursal_id = e.sucursal_id "
            + $"WHERE {ce} AND e.estado <> 'cerrado'{extra.Replace("{t}", "e", StringComparison.Ordinal)} GROUP BY e.sucursal_id, l.concepto_id",
            l => new FilaEnTransito(l.GetGuid(0), l.GetGuid(1), l.GetDecimal(2)), cancelacion, [.. p]);
        var locales = await sql.ListarAsync(
            "SELECT s.sucursal_id, s.concepto_id, SUM(s.en_transito) FROM inv_saldo s "
            + $"WHERE {cs} AND s.en_transito <> 0{extra.Replace("{t}", "s", StringComparison.Ordinal).Replace("l.concepto_id", "s.concepto_id", StringComparison.Ordinal)} GROUP BY s.sucursal_id, s.concepto_id",
            l => new FilaEnTransito(l.GetGuid(0), l.GetGuid(1), l.GetDecimal(2)), cancelacion, [.. p]);
        return [.. entrantes.Concat(locales).GroupBy(f => (f.SucursalDestinoId, f.ConceptoId))
            .Select(g => new FilaEnTransito(g.Key.SucursalDestinoId, g.Key.ConceptoId, g.Sum(f => f.EnTransito))).Where(f => f.EnTransito > 0)
            .OrderBy(f => f.SucursalDestinoId).ThenBy(f => f.ConceptoId)];
    }

    public async Task<IReadOnlyList<FilaDeDiferenciaDeTraspaso>> DiferenciasDeTraspasoAsync(AlcanceDeReporte alcance, FiltroDeTraspasosParaReporte filtro, PeriodoDeReporte periodo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(filtro);
        ArgumentNullException.ThrowIfNull(periodo);
        var (c, p) = Alcance(alcance, "t");
        c += " AND t.sucursal_destino_id IS NOT NULL AND t.estado = 'cerrado' AND t.cerrado_en >= @ini AND t.cerrado_en < @fin AND l.cantidad_enviada - l.cantidad_recibida > 0";
        p.Add(("@ini", Truncar(periodo.Inicio)));
        p.Add(("@fin", Truncar(periodo.FinExcluido)));
        if (filtro.SucursalDestinoId is { } destino)
        {
            c += " AND t.sucursal_destino_id = @dest";
            p.Add(("@dest", destino));
        }

        if (filtro.ConceptoId is { } concepto)
        {
            c += " AND l.concepto_id = @conc";
            p.Add(("@conc", concepto));
        }

        var costo = alcance.ConCosto ? "l.costo_envio" : "NULL";
        return await sql.ListarAsync(
            $"SELECT t.id, t.folio, t.sucursal_id, t.sucursal_destino_id, l.concepto_id, l.cantidad_enviada, l.cantidad_recibida, l.cantidad_danada, {costo}, a.id, a.folio, a.estado, t.cerrado_en "
            + "FROM inv_traspaso t JOIN inv_traspaso_linea l ON l.traspaso_id = t.id AND l.empresa_id = t.empresa_id AND l.sucursal_id = t.sucursal_id "
            + "LEFT JOIN inv_ajuste a ON a.id = t.ajuste_id AND a.empresa_id = t.empresa_id AND a.sucursal_id = t.sucursal_id "
            + $"WHERE {c} ORDER BY t.cerrado_en, t.folio, l.concepto_id, l.id",
            l => new FilaDeDiferenciaDeTraspaso(
                l.GetGuid(0), l.GetString(1), l.GetGuid(2), l.GetGuid(3), l.GetGuid(4), l.GetDecimal(5), l.GetDecimal(6), l.GetDecimal(7), l.GetDecimal(5) - l.GetDecimal(6) - l.GetDecimal(7), DecimalONulo(l, 8),
                ComandosSql.GuidONulo(l, 9), l.IsDBNull(10) ? null : l.GetString(10), l.IsDBNull(11) ? null : l.GetString(11), ComandosSql.Fecha(l, 12)),
            cancelacion, [.. p]);
    }

    private static DateTimeOffset Truncar(DateTimeOffset f) => new(f.UtcTicks - (f.UtcTicks % TimeSpan.TicksPerMillisecond), TimeSpan.Zero);
}
