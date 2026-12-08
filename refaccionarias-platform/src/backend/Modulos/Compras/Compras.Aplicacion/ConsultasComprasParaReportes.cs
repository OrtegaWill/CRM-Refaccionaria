using System.Globalization;
using Plataforma.Compartido.Datos;
using Plataforma.Compras.Contratos;
using Plataforma.Core.Contratos;

namespace Plataforma.Compras.Aplicacion;

/// <summary>
/// Implementa <see cref="IConsultasCompras"/> (SPEC-REP-002 §5.1) solo sobre tablas de COM. Todo se filtra por la empresa y las sucursales del alcance (BR-CORE-001, BR-CORE-002); el alcance llega como dato.
/// Compras = Σ cantidad recibida × costo de la línea de recepción (las correcciones llevan cantidad en negativo) menos Σ cantidad devuelta × costo de la recepción. Pendiente = ordenado − recibido de una orden
/// <c>enviada</c>; la cancelada, la cerrada, la borrador y la autorizada no cuentan.
/// </summary>
public sealed class ConsultasComprasParaReportes(ComandosSql sql) : IConsultasCompras
{
    private static string Sucursales(AlcanceDeReporte alcance, string alias, List<(string, object?)> parametros)
    {
        parametros.Add(("@e", alcance.EmpresaId));
        parametros.AddRange(alcance.SucursalIds.Select((s, i) => ("@s" + i.ToString(CultureInfo.InvariantCulture), (object?)s)));
        return $"{alias}.empresa_id = @e AND {alias}.sucursal_id IN ({string.Join(", ", alcance.SucursalIds.Select((_, i) => "@s" + i.ToString(CultureInfo.InvariantCulture)))})";
    }

    public async Task<IReadOnlyList<FilaDeCompraPorProveedor>> ComprasPorProveedorAsync(AlcanceDeReporte alcance, FiltroDeComprasParaReporte filtro, PeriodoDeReporte periodo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(filtro);
        ArgumentNullException.ThrowIfNull(periodo);
        if (alcance.SucursalIds.Count == 0)
        {
            return [];
        }

        var parametros = new List<(string, object?)> { ("@ini", periodo.Inicio.UtcDateTime), ("@fin", periodo.FinExcluido.UtcDateTime) };
        var donde = Sucursales(alcance, "r", parametros) + " AND r.creado_en >= @ini AND r.creado_en < @fin";
        if (filtro.ProveedorId is { } p)
        {
            donde += " AND c.proveedor_id = @prov";
            parametros.Add(("@prov", p));
        }

        if (filtro.ConceptoId is { } k)
        {
            donde += " AND cl.concepto_id = @con";
            parametros.Add(("@con", k));
        }

        if (filtro.AlmacenId is { } a)
        {
            donde += " AND r.almacen_id = @alm";
            parametros.Add(("@alm", a));
        }

        var conCosto = alcance.ConCosto;
        var recibidas = await sql.ListarAsync(
            "SELECT r.sucursal_id, c.proveedor_id, cl.concepto_id, r.almacen_id, SUM(rl.cantidad_recibida), " + (conCosto ? "SUM(rl.cantidad_recibida * rl.costo_unitario)" : "CAST(0 AS DECIMAL(14,2))")
            + " FROM com_recepcion r JOIN com_recepcion_linea rl ON rl.recepcion_id = r.id AND rl.empresa_id = r.empresa_id AND rl.sucursal_id = r.sucursal_id "
            + "JOIN com_compra c ON c.id = r.compra_id AND c.empresa_id = r.empresa_id AND c.sucursal_id = r.sucursal_id "
            + "JOIN com_compra_linea cl ON cl.id = rl.compra_linea_id AND cl.empresa_id = r.empresa_id AND cl.sucursal_id = r.sucursal_id "
            + $"WHERE {donde} GROUP BY r.sucursal_id, c.proveedor_id, cl.concepto_id, r.almacen_id",
            l => (Clave: (l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetGuid(3)), Cantidad: l.GetDecimal(4), Importe: l.GetDecimal(5)), cancelacion, [.. parametros]);

        var dParametros = new List<(string, object?)> { ("@ini", periodo.Inicio.UtcDateTime), ("@fin", periodo.FinExcluido.UtcDateTime) };
        var dDonde = Sucursales(alcance, "d", dParametros) + " AND d.creado_en >= @ini AND d.creado_en < @fin";
        if (filtro.ProveedorId is { } p2)
        {
            dDonde += " AND c.proveedor_id = @prov";
            dParametros.Add(("@prov", p2));
        }

        if (filtro.ConceptoId is { } k2)
        {
            dDonde += " AND cl.concepto_id = @con";
            dParametros.Add(("@con", k2));
        }

        if (filtro.AlmacenId is { } a2)
        {
            dDonde += " AND r.almacen_id = @alm";
            dParametros.Add(("@alm", a2));
        }

        var devueltas = await sql.ListarAsync(
            "SELECT r.sucursal_id, c.proveedor_id, cl.concepto_id, r.almacen_id, SUM(dl.cantidad), " + (conCosto ? "SUM(dl.cantidad * dl.costo_recepcion)" : "CAST(0 AS DECIMAL(14,2))")
            + " FROM com_devolucion d JOIN com_devolucion_linea dl ON dl.devolucion_id = d.id AND dl.empresa_id = d.empresa_id AND dl.sucursal_id = d.sucursal_id "
            + "JOIN com_recepcion_linea rl ON rl.id = dl.recepcion_linea_id AND rl.empresa_id = d.empresa_id AND rl.sucursal_id = d.sucursal_id "
            + "JOIN com_recepcion r ON r.id = rl.recepcion_id AND r.empresa_id = d.empresa_id AND r.sucursal_id = d.sucursal_id "
            + "JOIN com_compra c ON c.id = r.compra_id AND c.empresa_id = d.empresa_id AND c.sucursal_id = d.sucursal_id "
            + "JOIN com_compra_linea cl ON cl.id = rl.compra_linea_id AND cl.empresa_id = d.empresa_id AND cl.sucursal_id = d.sucursal_id "
            + $"WHERE {dDonde} GROUP BY r.sucursal_id, c.proveedor_id, cl.concepto_id, r.almacen_id",
            l => (Clave: (l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetGuid(3)), Cantidad: l.GetDecimal(4), Importe: l.GetDecimal(5)), cancelacion, [.. dParametros]);

        var claves = recibidas.Select(x => x.Clave).Concat(devueltas.Select(x => x.Clave)).Distinct().ToList();
        var resultado = new List<FilaDeCompraPorProveedor>(claves.Count);
        foreach (var c in claves)
        {
            var r = recibidas.FirstOrDefault(x => x.Clave == c);
            var d = devueltas.FirstOrDefault(x => x.Clave == c);
            resultado.Add(new FilaDeCompraPorProveedor(
                c.Item1, c.Item2, c.Item3, c.Item4, r.Cantidad, d.Cantidad, conCosto ? r.Importe : null, conCosto ? d.Importe : null, conCosto ? r.Importe - d.Importe : null));
        }

        // Orden total y determinista (REP pagina sobre él): sucursal, proveedor, concepto y almacén, comparados por su texto (el orden de los bytes del identificador).
        resultado.Sort((a, b) => string.CompareOrdinal(Clave(a), Clave(b)));
        return resultado;
    }

    public async Task<IReadOnlyList<FilaPendienteDeRecibir>> PendientesDeRecibirAsync(AlcanceDeReporte alcance, FiltroDeComprasParaReporte filtro, DateOnly hoy, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(filtro);
        if (alcance.SucursalIds.Count == 0)
        {
            return [];
        }

        var parametros = new List<(string, object?)>();
        var donde = Sucursales(alcance, "o", parametros) + " AND o.estado = 'enviada' AND ol.empresa_id = o.empresa_id AND ol.sucursal_id = o.sucursal_id";
        if (filtro.ProveedorId is { } p)
        {
            donde += " AND o.proveedor_id = @prov";
            parametros.Add(("@prov", p));
        }

        if (filtro.ConceptoId is { } k)
        {
            donde += " AND ol.concepto_id = @con";
            parametros.Add(("@con", k));
        }

        if (filtro.AlmacenId is { } a)
        {
            donde += " AND o.almacen_id = @alm";
            parametros.Add(("@alm", a));
        }

        // Lo recibido de la línea: Σ de las líneas de recepción (con correcciones en negativo) de la línea de la compra de la orden con el mismo número de línea.
        const string Recibido =
            "COALESCE((SELECT SUM(rl.cantidad_recibida) FROM com_compra c JOIN com_compra_linea cl ON cl.compra_id = c.id JOIN com_recepcion_linea rl ON rl.compra_linea_id = cl.id "
            + "WHERE c.orden_id = o.id AND c.empresa_id = o.empresa_id AND c.sucursal_id = o.sucursal_id AND cl.orden = ol.orden), 0)";
        var filas = await sql.ListarAsync(
            "SELECT o.sucursal_id, o.id, o.folio, o.proveedor_id, ol.id, ol.concepto_id, o.almacen_id, ol.cantidad, " + Recibido + ", o.fecha_entrega_esperada "
            + $"FROM com_orden o JOIN com_orden_linea ol ON ol.orden_id = o.id WHERE {donde} AND ol.cantidad > {Recibido} ORDER BY o.folio, ol.orden",
            l => new FilaPendienteDeRecibir(
                l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetGuid(3), l.GetGuid(4), l.GetGuid(5), l.IsDBNull(6) ? null : l.GetGuid(6), l.GetDecimal(7), l.GetDecimal(8), l.GetDecimal(7) - l.GetDecimal(8),
                l.IsDBNull(9) ? null : DateOnly.FromDateTime(l.GetDateTime(9)), 0),
            cancelacion, [.. parametros]);
        return
        [
            .. filas.Select(f => f with { DiasDeAtraso = f.FechaEsperada is { } e && hoy.DayNumber > e.DayNumber ? hoy.DayNumber - e.DayNumber : 0 }),
        ];
    }

    public async Task<IReadOnlyList<FilaAbierta>> OrdenesAbiertasAsync(AlcanceDeReporte alcance, DateTimeOffset ahora, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        if (alcance.SucursalIds.Count == 0)
        {
            return [];
        }

        var conCosto = alcance.ConCosto;
        var pr = new List<(string, object?)>();
        var dr = Sucursales(alcance, "r", pr);
        // Atendido por las órdenes no canceladas que citan la línea (el mismo criterio de COM al listar requisiciones).
        const string Atendido =
            "COALESCE((SELECT SUM(ol.cantidad) FROM com_orden_linea ol JOIN com_orden o2 ON o2.id = ol.orden_id WHERE ol.requisicion_linea_id = x.id AND o2.estado <> 'cancelada' AND o2.empresa_id = r.empresa_id AND o2.sucursal_id = r.sucursal_id), 0)";
        var requisiciones = await sql.ListarAsync(
            "SELECT r.sucursal_id, r.id, r.folio, r.creado_en, EXISTS (SELECT 1 FROM com_requisicion_linea x WHERE x.requisicion_id = r.id AND " + Atendido + " > 0) "
            + $"FROM com_requisicion r WHERE {dr} AND r.estado_accion IS NULL AND EXISTS (SELECT 1 FROM com_requisicion_linea x WHERE x.requisicion_id = r.id AND x.cantidad > {Atendido}) ORDER BY r.creado_en, r.id",
            l => new FilaAbierta(l.GetGuid(0), "requisicion", l.GetGuid(1), l.GetString(2), Convert.ToInt32(l.GetValue(4), CultureInfo.InvariantCulture) == 1 ? "enAtencion" : "registrada", null, Fecha(l.GetDateTime(3)), 0, null),
            cancelacion, [.. pr]);

        var po = new List<(string, object?)>();
        var d = Sucursales(alcance, "o", po);
        var ordenes = await sql.ListarAsync(
            "SELECT o.sucursal_id, o.id, o.folio, o.estado, o.proveedor_id, o.creado_en, " + (conCosto ? "o.importe_total" : "NULL") + $" FROM com_orden o WHERE {d} AND o.estado IN ('borrador', 'autorizada', 'enviada') ORDER BY o.creado_en, o.id",
            l => new FilaAbierta(l.GetGuid(0), "orden", l.GetGuid(1), l.GetString(2), l.GetString(3), l.GetGuid(4), Fecha(l.GetDateTime(5)), 0, l.IsDBNull(6) ? null : l.GetDecimal(6)),
            cancelacion, [.. po]);
        return [.. requisiciones.Concat(ordenes).Select(f => f with { AntiguedadEnDias = Math.Max(0, (int)Math.Floor((ahora - f.Creado).TotalDays)) })];
    }

    private static string Clave(FilaDeCompraPorProveedor f) => $"{f.SucursalId}|{f.ProveedorId}|{f.ConceptoId}|{f.AlmacenId}";

    private static DateTimeOffset Fecha(DateTime utc) => new(DateTime.SpecifyKind(utc, DateTimeKind.Utc), TimeSpan.Zero);
}
