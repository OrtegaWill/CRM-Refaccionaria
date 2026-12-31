using System.Globalization;
using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// Implementa <see cref="IConsultasTaller"/> (SPEC-TAL-005 §5.2; IT-578, OC-30) solo sobre tablas <c>tal_</c>; la zona de cada sucursal se pide a CORE. Sin sesión y de solo lectura.
/// </summary>
public sealed class ConsultasTaller(ComandosSql sql, IPeriodosDeReporte periodos, IReloj reloj, IIngresosPorOrigen ingresos) : IConsultasTaller
{
    public async Task<IngresosDelTaller> IngresosAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(periodo);
        var filas = await ingresos.PorTipoDeConceptoAsync(alcance, periodo, Cierre.OrigenDeDocumento, cancelacion);
        var manoDeObra = filas.FirstOrDefault(f => f.TipoConcepto == "servicio");
        var refacciones = filas.FirstOrDefault(f => f.TipoConcepto == "producto");
        return new IngresosDelTaller(manoDeObra?.VentaNeta ?? 0m, manoDeObra?.Documentos ?? 0L, refacciones?.VentaNeta ?? 0m, refacciones?.Documentos ?? 0L);
    }


    private static List<(string, object?)> Parametros(AlcanceDeReporte alcance)
    {
        List<(string, object?)> p = [("@e", alcance.EmpresaId)];
        p.AddRange(alcance.SucursalIds.Select((id, i) => ("@s" + i.ToString(CultureInfo.InvariantCulture), (object?)id)));
        if (alcance.SoloUsuarioId is { } propio)
        {
            p.Add(("@propio", propio));
        }

        return p;
    }

    /// <summary>Empresa y sucursal de la tabla <paramref name="tabla"/>.</summary>
    private static string Del(AlcanceDeReporte alcance, string tabla) =>
        $"{tabla}.empresa_id = @e AND {tabla}.sucursal_id IN ({string.Join(", ", alcance.SucursalIds.Select((_, i) => "@s" + i.ToString(CultureInfo.InvariantCulture)))})";

    /// <summary>Con un alcance propio, solo las órdenes del asesor.</summary>
    private static string Propias(AlcanceDeReporte alcance) => alcance.SoloUsuarioId is null ? string.Empty : " AND o.asesor_id = @propio";

    private async Task<TimeZoneInfo> ZonaAsync(Guid empresaId, Guid sucursalId, DateOnly dia, CancellationToken cancelacion)
    {
        var periodo = await periodos.ResolverAsync(empresaId, sucursalId, dia, dia, cancelacion);
        // La búsqueda del sistema no conoce los identificadores IANA en Windows sin ICU (NFR-COM-02).
        return ZonasHorarias.Buscar(periodo.Zona) ?? TimeZoneInfo.Utc;
    }

    private static DateOnly DiaLocal(DateTimeOffset instante, TimeZoneInfo zona) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instante, zona).DateTime);

    public async Task<IReadOnlyList<OrdenesPorEstado>> OrdenesAbiertasAsync(AlcanceDeReporte alcance, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        if (alcance.SucursalIds.Count == 0)
        {
            return [];
        }

        var filas = await sql.ListarAsync(
            $"SELECT o.estado, COUNT(*) FROM tal_orden o WHERE {Del(alcance, "o")} AND o.estado NOT IN ('entregada', 'cancelada'){Propias(alcance)} GROUP BY o.estado",
            l => (Estado: l.GetString(0), Numero: l.GetInt64(1)), cancelacion, [.. Parametros(alcance)]);
        return [.. EstadosDeOrden.Todos.Join(filas, e => e, f => f.Estado, (e, f) => new OrdenesPorEstado(EstadosDeOrden.ACamelCase(e), f.Numero))];
    }

    /// <summary>
    /// La primera llegada de cada orden a <paramref name="estado"/>, si cae dentro del periodo (<c>ev</c> es el renglón): una orden que vuelve al estado no se cuenta otra vez (P6).
    /// </summary>
    private static string PrimeraLlegada(AlcanceDeReporte alcance, string estado) =>
        $"FROM tal_orden_evento ev JOIN tal_orden o ON o.id = ev.orden_id WHERE {Del(alcance, "ev")} AND {Del(alcance, "o")} AND ev.estado_nuevo = '{estado}' "
        + "AND ev.momento >= @ini AND ev.momento < @fin AND NOT EXISTS (SELECT 1 FROM tal_orden_evento antes WHERE antes.orden_id = ev.orden_id AND antes.numero < ev.numero "
        + $"AND antes.estado_nuevo = '{estado}' AND {Del(alcance, "antes")}){Propias(alcance)}";

    private static List<(string, object?)> Parametros(AlcanceDeReporte alcance, PeriodoDeReporte periodo) =>
        [.. Parametros(alcance), ("@ini", periodo.Inicio.UtcDateTime), ("@fin", periodo.FinExcluido.UtcDateTime)];

    public async Task<long> OrdenesTerminadasAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(periodo);
        return alcance.SucursalIds.Count == 0
            ? 0
            : await sql.ContarAsync($"SELECT COUNT(*) {PrimeraLlegada(alcance, EstadosDeOrden.Terminada)}", cancelacion, [.. Parametros(alcance, periodo)]);
    }

    public async Task<PendientesDeAutorizacion> PendientesDeAutorizacionAsync(AlcanceDeReporte alcance, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        if (alcance.SucursalIds.Count == 0)
        {
            return new PendientesDeAutorizacion(0, 0m, []);
        }

        var filas = (await sql.ListarAsync(
            "SELECT pr.id, o.id, o.sucursal_id, CONCAT(o.folio, ' v', pr.version_numero), o.cliente_nombre, pr.total, pr.moneda, pr.enviado_en "
            + $"FROM tal_presupuesto pr JOIN tal_orden o ON o.id = pr.orden_id WHERE {Del(alcance, "pr")} AND {Del(alcance, "o")} AND pr.estado = 'enviado' "
            + $"AND o.estado <> 'cancelada' AND (pr.es_complementario = 1 OR o.estado = 'presupuestada'){Propias(alcance)} ORDER BY pr.enviado_en, pr.id",
            l => new PendienteDeAutorizacion(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetString(3), l.GetString(4), l.GetDecimal(5), l.GetString(6), ComandosSql.Fecha(l, 7), 0),
            cancelacion, [.. Parametros(alcance)])).ToList();

        var ahora = reloj.Ahora;
        var zonas = new Dictionary<Guid, TimeZoneInfo>();
        for (var i = 0; i < filas.Count; i++)
        {
            var f = filas[i];
            if (!zonas.TryGetValue(f.SucursalId, out var zona))
            {
                zonas[f.SucursalId] = zona = await ZonaAsync(alcance.EmpresaId, f.SucursalId, DateOnly.FromDateTime(ahora.UtcDateTime), cancelacion);
            }

            filas[i] = f with { Dias = DiaLocal(ahora, zona).DayNumber - DiaLocal(f.EnviadoEn, zona).DayNumber };
        }

        return new PendientesDeAutorizacion(filas.Count, filas.Sum(f => f.Importe), filas);
    }

    public async Task<CumplimientoDeFechas> CumplimientoDeFechasAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(periodo);
        if (alcance.SucursalIds.Count == 0)
        {
            return new CumplimientoDeFechas(0, 0, null);
        }

        // La fecha prometida puede cambiar después de llegar (se admite hasta la entrega): la vigente entonces es la «anterior» del primer cambio posterior, o la actual si no hubo (P7).
        var llegadas = await sql.ListarAsync(
            "SELECT o.sucursal_id, ev.momento, o.fecha_prometida, (SELECT cambio.detalle FROM tal_orden_evento cambio WHERE cambio.orden_id = ev.orden_id AND cambio.numero > ev.numero "
            + $"AND cambio.accion = 'editar' AND JSON_UNQUOTE(JSON_EXTRACT(cambio.detalle, '$.cambiaPromesa')) = 'true' AND {Del(alcance, "cambio")} ORDER BY cambio.numero LIMIT 1) "
            + PrimeraLlegada(alcance, EstadosDeOrden.ListaEntrega),
            l => (Sucursal: l.GetGuid(0), Llegada: ComandosSql.Fecha(l, 1), Actual: ComandosSql.FechaONula(l, 2), Cambio: l.IsDBNull(3) ? null : l.GetString(3)),
            cancelacion, [.. Parametros(alcance, periodo)]);

        var zonas = new Dictionary<Guid, TimeZoneInfo>();
        long aTiempo = 0, conFecha = 0;
        foreach (var f in llegadas)
        {
            var prometida = f.Cambio is null ? f.Actual : PromesaAnterior(f.Cambio);
            if (prometida is not { } promesa)
            {
                continue;
            }

            if (!zonas.TryGetValue(f.Sucursal, out var zona))
            {
                zonas[f.Sucursal] = zona = await ZonaAsync(alcance.EmpresaId, f.Sucursal, periodo.Desde, cancelacion);
            }

            conFecha++;
            if (DiaLocal(f.Llegada, zona) <= DiaLocal(promesa, zona))
            {
                aTiempo++;
            }
        }

        return new CumplimientoDeFechas(aTiempo, conFecha, conFecha == 0 ? null : (decimal)aTiempo / conFecha);
    }

    public async Task<ReingresosPorGarantia> ReingresosPorGarantiaAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(periodo);
        if (alcance.SucursalIds.Count == 0)
        {
            return new ReingresosPorGarantia(0, 0);
        }

        var reingresos = await sql.ContarAsync(
            $"SELECT COUNT(*) FROM tal_orden o WHERE {Del(alcance, "o")} AND o.tipo = 'garantia' AND o.estado <> 'cancelada' AND o.creado_en >= @ini AND o.creado_en < @fin{Propias(alcance)}",
            cancelacion, [.. Parametros(alcance, periodo)]);
        var entregadas = await sql.ContarAsync(
            $"SELECT COUNT(*) FROM tal_orden o WHERE {Del(alcance, "o")} AND o.entregada_en >= @ini AND o.entregada_en < @fin{Propias(alcance)}",
            cancelacion, [.. Parametros(alcance, periodo)]);
        return new ReingresosPorGarantia(reingresos, entregadas);
    }

    private static DateTimeOffset? PromesaAnterior(string detalle)
    {
        var json = JsonElement.Parse(detalle);
        return json.TryGetProperty("fechaPrometidaAnterior", out var v) && v.ValueKind == JsonValueKind.String ? v.GetDateTimeOffset() : null;
    }
}
