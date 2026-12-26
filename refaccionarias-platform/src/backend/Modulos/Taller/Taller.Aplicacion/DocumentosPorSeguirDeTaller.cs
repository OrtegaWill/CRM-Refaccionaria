using System.Data.Common;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// Las versiones de presupuesto de taller como documentos por seguir de CRM (SPEC-TAL-005 §5.1, <see cref="IDocumentosPorSeguir"/>; IT-577, OC-29). Sin sesión: empresa, sucursal y
/// responsable llegan como datos; solo lectura. Lista la versión enviada sin respuesta (de una orden <c>presupuestada</c> o complementaria, DEC-265: nunca de una orden cancelada) y, en una
/// orden <c>rechazada</c>, la última versión rechazada (queda en la vista de abiertos). Las reemplazadas no se listan. Responsable = quien la envió (P2); cliente = el de la orden (P1).
/// </summary>
public sealed class PresupuestosPorSeguir(ComandosSql sql, IZonaDeLaSucursal zona, IReloj reloj) : IDocumentosPorSeguir
{
    private const string Columnas = "pr.id, CONCAT(o.folio, ' v', pr.version_numero) AS folio, o.cliente_id, o.cliente_nombre, pr.enviado_por, pr.total, pr.moneda, pr.vigente_hasta, pr.estado";

    public string Modulo => DeclaracionTaller.Codigo;

    public string Tipo => "tal.presupuesto";

    public string Titulo => "Presupuestos de taller";

    public string PermisoRequerido => PermisosDeTaller.PresupuestoElaborar;

    public string PermisoVerTodos => PermisosDeTaller.OrdenConsultarTodas;

    public bool CreaTareaPorVencer => false;

    private static DateTime Dia(DateOnly d) => d.ToDateTime(TimeOnly.MinValue);

    private static DocumentoPorSeguir Leer(DbDataReader l, DateOnly? hoy)
    {
        DateOnly? vigente = l.IsDBNull(7) ? null : DateOnly.FromDateTime(l.GetDateTime(7));
        var estado = l.GetString(8) switch
        {
            Presupuestos.Enviado => hoy is { } h && vigente < h ? "vencida" : "presupuestada",
            "autorizado" => "autorizada",
            "rechazado" => "rechazada",
            "reemplazado" => "reemplazada",
            _ => "descartada",
        };
        return new DocumentoPorSeguir(l.GetGuid(0), l.GetString(1), l.GetGuid(2), l.GetString(3), ComandosSql.GuidONulo(l, 4), l.GetDecimal(5), l.GetString(6), vigente, estado);
    }

    private static List<(string, object?)> Parametros(AlcanceDeSeguimiento alcance) => [("@e", alcance.EmpresaId), ("@s", alcance.SucursalId)];

    /// <summary>Las condiciones comunes: empresa y sucursal en las dos tablas, el responsable del alcance y los filtros pedidos.</summary>
    private static string Comun(AlcanceDeSeguimiento alcance, FiltroDeSeguimiento? filtro, List<(string, object?)> p)
    {
        var donde = "pr.empresa_id = @e AND pr.sucursal_id = @s AND o.empresa_id = @e AND o.sucursal_id = @s";
        if (alcance.SoloResponsableId is { } propio)
        {
            donde += " AND pr.enviado_por = @propio";
            p.Add(("@propio", propio));
        }

        if (filtro?.ResponsableId is { } responsable)
        {
            donde += " AND pr.enviado_por = @resp";
            p.Add(("@resp", responsable));
        }

        if (filtro?.TerceroId is { } tercero)
        {
            donde += " AND o.cliente_id = @cli";
            p.Add(("@cli", tercero));
        }

        return donde;
    }

    public async Task<PaginaDeDocumentosPorSeguir> ListarAsync(AlcanceDeSeguimiento alcance, FiltroDeSeguimiento filtro, int saltar, int tomar, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(filtro);
        var p = Parametros(alcance);
        var comun = Comun(alcance, filtro, p);
        p.Add(("@hoy", Dia(filtro.Hoy)));

        var vigencia = filtro.Vista switch
        {
            VistaDeSeguimiento.Vencidos => "pr.vigente_hasta >= @desdeV AND pr.vigente_hasta < @hoy",
            VistaDeSeguimiento.PorVencer => "pr.vigente_hasta >= @hoy AND pr.vigente_hasta <= @limite",
            VistaDeSeguimiento.Todos => "pr.vigente_hasta >= @desdeV",
            _ => "pr.vigente_hasta >= @hoy",
        };
        p.Add(("@desdeV", Dia(filtro.Hoy.AddDays(-filtro.DiasVencidos))));
        p.Add(("@limite", Dia(filtro.Hoy.AddDays(filtro.DiasPorVencer))));

        // Sin respuesta: desde el índice de vigencia del presupuesto.
        var consulta = $"SELECT {Columnas} FROM tal_presupuesto pr JOIN tal_orden o ON o.id = pr.orden_id WHERE {comun} AND pr.estado = 'enviado' AND {vigencia} "
            + "AND o.estado <> 'cancelada' AND (pr.es_complementario = 1 OR o.estado = 'presupuestada')";

        // Rechazadas: solo en abiertos; desde el índice de tablero (órdenes en «rechazada») y solo la última versión rechazada.
        if (filtro.Vista is VistaDeSeguimiento.Abiertos or VistaDeSeguimiento.Todos)
        {
            consulta += $" UNION ALL SELECT {Columnas} FROM tal_orden o JOIN tal_presupuesto pr ON pr.orden_id = o.id WHERE {comun} AND o.estado = 'rechazada' AND pr.estado = 'rechazado' "
                + "AND NOT EXISTS (SELECT 1 FROM tal_presupuesto n WHERE n.orden_id = pr.orden_id AND n.empresa_id = @e AND n.sucursal_id = @s AND n.estado = 'rechazado' AND n.version_numero > pr.version_numero)";
        }

        var total = (int)await sql.ContarAsync($"SELECT COUNT(*) FROM ({consulta}) x", cancelacion, [.. p]);
        if (tomar <= 0 || total == 0)
        {
            return new PaginaDeDocumentosPorSeguir(total, []);
        }

        var orden = filtro.Vista == VistaDeSeguimiento.Vencidos ? "vigente_hasta DESC, id DESC" : "vigente_hasta, id";
        var filas = await sql.ListarAsync(
            $"SELECT * FROM ({consulta}) x ORDER BY {orden} LIMIT @n OFFSET @o", l => Leer(l, filtro.Hoy), cancelacion, [.. p, ("@n", tomar), ("@o", Math.Max(0, saltar))]);
        return new PaginaDeDocumentosPorSeguir(total, filas);
    }

    public async Task<IReadOnlyDictionary<Guid, DocumentoPorSeguir>> ObtenerAsync(AlcanceDeSeguimiento alcance, IReadOnlyCollection<Guid> ids, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, DocumentoPorSeguir>();
        }

        var p = Parametros(alcance);
        var comun = Comun(alcance, null, p);
        var lista = string.Join(", ", ids.Select((_, i) => "@id" + i));
        p.AddRange(ids.Select((id, i) => ("@id" + i, (object?)id)));
        var hoy = await zona.FechaLocalDeSucursalAsync(alcance.EmpresaId, alcance.SucursalId, reloj.Ahora, cancelacion);

        // Cualquier versión enviada alguna vez, en cualquier estado; un borrador no es un documento por seguir.
        var filas = await sql.ListarAsync(
            $"SELECT {Columnas} FROM tal_presupuesto pr JOIN tal_orden o ON o.id = pr.orden_id WHERE {comun} AND pr.enviado_por IS NOT NULL AND pr.id IN ({lista})",
            l => Leer(l, hoy), cancelacion, [.. p]);
        return filas.ToDictionary(f => f.Id);
    }

    /// <summary>
    /// SPEC-TAL-005 §5.1 y P5. Convertidas: versiones cuya autorización vigente (no corregida) es total o parcial, fechadas en la primera vez que se autorizaron; perdidas: el rechazo total,
    /// igual. Vencidas: llegaron al día siguiente de su vigencia sin respuesta (sigue enviada, o se reemplazó o descartó ya vencida); se cuentan en ese día, y no como perdidas.
    /// </summary>
    public async Task<CierresDeDocumentos> CierresAsync(AlcanceDeSeguimiento alcance, PeriodoDeCierres periodo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(periodo);
        var p = Parametros(alcance);
        var propio = string.Empty;
        if (alcance.SoloResponsableId is { } responsable)
        {
            propio = " AND pr.enviado_por = @propio";
            p.Add(("@propio", responsable));
        }

        // Los minutos entre la medianoche universal y la local del primer día: la hora de un reemplazo se guarda en universal.
        var desfase = (int)(periodo.Inicio.UtcDateTime - Dia(periodo.Desde)).TotalMinutes;
        p.AddRange(
        [
            ("@ini", periodo.Inicio.UtcDateTime), ("@fin", periodo.FinExcluido.UtcDateTime), ("@desdeV", Dia(periodo.Desde.AddDays(-1))), ("@hastaV", Dia(periodo.Hasta.AddDays(-1))),
            ("@hoy", Dia(periodo.Hoy)), ("@off", desfase),
        ]);

        const string PrimeraVez = "(SELECT MIN(f.autorizada_en) FROM tal_autorizacion f WHERE f.presupuesto_id = c.presupuesto_id AND f.empresa_id = @e AND f.sucursal_id = @s "
            + "AND (f.resultado = 'rechazo') = (c.resultado = 'rechazo'))";
        var respondidas = (await sql.ListarAsync(
            "SELECT COALESCE(SUM(c.resultado <> 'rechazo'), 0), COALESCE(SUM(c.resultado = 'rechazo'), 0) FROM tal_autorizacion c "
            + "JOIN tal_presupuesto pr ON pr.id = c.presupuesto_id AND pr.empresa_id = @e AND pr.sucursal_id = @s "
            + $"WHERE c.empresa_id = @e AND c.sucursal_id = @s{propio} AND c.autorizada_en >= @ini "
            + "AND NOT EXISTS (SELECT 1 FROM tal_autorizacion sig WHERE sig.corrige_id = c.id AND sig.empresa_id = @e AND sig.sucursal_id = @s) "
            + $"AND {PrimeraVez} >= @ini AND {PrimeraVez} < @fin",
            l => (Convertidas: (int)l.GetDecimal(0), Perdidas: (int)l.GetDecimal(1)), cancelacion, [.. p]))[0];

        var vencidas = (int)await sql.ContarAsync(
            "SELECT COUNT(*) FROM tal_presupuesto pr WHERE pr.empresa_id = @e AND pr.sucursal_id = @s AND pr.estado IN ('enviado', 'reemplazado', 'descartado') AND pr.enviado_por IS NOT NULL "
            + $"AND pr.vigente_hasta >= @desdeV AND pr.vigente_hasta <= @hastaV AND pr.vigente_hasta < @hoy{propio} "
            + "AND (pr.estado = 'enviado' OR pr.actualizado_en >= DATE_ADD(DATE_ADD(pr.vigente_hasta, INTERVAL 1 DAY), INTERVAL @off MINUTE))",
            cancelacion, [.. p]);

        return new CierresDeDocumentos(respondidas.Convertidas, vencidas, respondidas.Perdidas);
    }
}

/// <summary>
/// Los trabajos recomendados del taller como documentos por seguir (SPEC-TAL-005 §5.1; IT-577, OC-29): hallazgos con clase <c>recomendacion</c> sin atender ni descartar, de órdenes en cualquier
/// estado. Responsable = el asesor de la orden (P2). El importe es la suma de las líneas rechazadas de la última versión que citan el hallazgo, 0.00 si no hay (P4). No vencen ni se cierran.
/// </summary>
public sealed class RecomendacionesPorSeguir(ComandosSql sql, IConfiguracionDeEmpresa empresas) : IDocumentosPorSeguir
{
    private const string Desde = "FROM tal_hallazgo h JOIN tal_orden o ON o.id = h.orden_id";

    public string Modulo => DeclaracionTaller.Codigo;

    public string Tipo => "tal.recomendacion";

    public string Titulo => "Trabajos recomendados";

    public string PermisoRequerido => PermisosDeTaller.PresupuestoElaborar;

    public string PermisoVerTodos => PermisosDeTaller.OrdenConsultarTodas;

    public bool CreaTareaPorVencer => false;

    private static List<(string, object?)> Parametros(AlcanceDeSeguimiento alcance) => [("@e", alcance.EmpresaId), ("@s", alcance.SucursalId)];

    private static string Comun(AlcanceDeSeguimiento alcance, FiltroDeSeguimiento? filtro, List<(string, object?)> p)
    {
        var donde = "h.empresa_id = @e AND h.sucursal_id = @s AND o.empresa_id = @e AND o.sucursal_id = @s AND h.clase = 'recomendacion'";
        if (alcance.SoloResponsableId is { } propio)
        {
            donde += " AND o.asesor_id = @propio";
            p.Add(("@propio", propio));
        }

        if (filtro?.ResponsableId is { } responsable)
        {
            donde += " AND o.asesor_id = @resp";
            p.Add(("@resp", responsable));
        }

        if (filtro?.TerceroId is { } tercero)
        {
            donde += " AND o.cliente_id = @cli";
            p.Add(("@cli", tercero));
        }

        return donde;
    }

    public async Task<PaginaDeDocumentosPorSeguir> ListarAsync(AlcanceDeSeguimiento alcance, FiltroDeSeguimiento filtro, int saltar, int tomar, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(filtro);

        // Las recomendaciones no vencen.
        if (filtro.Vista is not (VistaDeSeguimiento.Abiertos or VistaDeSeguimiento.Todos))
        {
            return new PaginaDeDocumentosPorSeguir(0, []);
        }

        var p = Parametros(alcance);
        var donde = Comun(alcance, filtro, p) + " AND h.estado = 'abierto'";
        var total = (int)await sql.ContarAsync($"SELECT COUNT(*) {Desde} WHERE {donde}", cancelacion, [.. p]);
        if (tomar <= 0 || total == 0)
        {
            return new PaginaDeDocumentosPorSeguir(total, []);
        }

        var filas = await LeerAsync(alcance, donde, "LIMIT @n OFFSET @o", [.. p, ("@n", tomar), ("@o", Math.Max(0, saltar))], cancelacion);
        return new PaginaDeDocumentosPorSeguir(total, filas);
    }

    public async Task<IReadOnlyDictionary<Guid, DocumentoPorSeguir>> ObtenerAsync(AlcanceDeSeguimiento alcance, IReadOnlyCollection<Guid> ids, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, DocumentoPorSeguir>();
        }

        var p = Parametros(alcance);
        var lista = string.Join(", ", ids.Select((_, i) => "@id" + i));
        var donde = Comun(alcance, null, p) + $" AND h.id IN ({lista})";
        p.AddRange(ids.Select((id, i) => ("@id" + i, (object?)id)));
        var filas = await LeerAsync(alcance, donde, string.Empty, p, cancelacion);
        return filas.ToDictionary(f => f.Id);
    }

    public Task<CierresDeDocumentos> CierresAsync(AlcanceDeSeguimiento alcance, PeriodoDeCierres periodo, CancellationToken cancelacion) => Task.FromResult(new CierresDeDocumentos(0, 0, 0));

    /// <summary>
    /// Una sola consulta: la página de hallazgos y, solo para ellos, las líneas rechazadas de la autorización vigente de la última versión que las tiene. Sin líneas rechazadas, 0.00 con la moneda
    /// de la empresa.
    /// </summary>
    private async Task<IReadOnlyList<DocumentoPorSeguir>> LeerAsync(AlcanceDeSeguimiento alcance, string donde, string limite, List<(string, object?)> p, CancellationToken cancelacion)
    {
        var moneda = await empresas.MonedaAsync(alcance.EmpresaId, cancelacion) ?? string.Empty;
        return await sql.ListarAsync(
            "WITH pagina AS (SELECT h.id, h.orden_id, CONCAT(o.folio, ' h', h.numero) AS folio, o.cliente_id, o.cliente_nombre, o.asesor_id, h.estado, h.creado_en "
            + $"{Desde} WHERE {donde} ORDER BY h.creado_en DESC, h.id DESC {limite}), "
            + "rechazadas AS (SELECT l.hallazgo_id, pl.importe, pr.moneda, DENSE_RANK() OVER (PARTITION BY l.hallazgo_id ORDER BY pr.version_numero DESC) AS puesto "
            + "FROM pagina x JOIN tal_orden_linea l ON l.orden_id = x.orden_id AND l.hallazgo_id = x.id AND l.empresa_id = @e AND l.sucursal_id = @s "
            + "JOIN tal_presupuesto_linea pl ON pl.orden_linea_id = l.id AND pl.empresa_id = @e AND pl.sucursal_id = @s "
            + "JOIN tal_presupuesto pr ON pr.id = pl.presupuesto_id AND pr.empresa_id = @e AND pr.sucursal_id = @s "
            + "JOIN tal_autorizacion a ON a.presupuesto_id = pr.id AND a.empresa_id = @e AND a.sucursal_id = @s "
            + "AND NOT EXISTS (SELECT 1 FROM tal_autorizacion sig WHERE sig.corrige_id = a.id AND sig.empresa_id = @e AND sig.sucursal_id = @s) "
            + "JOIN tal_autorizacion_linea al ON al.autorizacion_id = a.id AND al.orden_linea_id = l.id AND al.decision = 'rechazada' AND al.empresa_id = @e AND al.sucursal_id = @s), "
            + "suma AS (SELECT hallazgo_id, ROUND(SUM(importe), 2) AS importe, MAX(moneda) AS moneda FROM rechazadas WHERE puesto = 1 GROUP BY hallazgo_id) "
            + "SELECT x.id, x.folio, x.cliente_id, x.cliente_nombre, x.asesor_id, COALESCE(s.importe, 0.00), s.moneda, x.estado FROM pagina x LEFT JOIN suma s ON s.hallazgo_id = x.id "
            + "ORDER BY x.creado_en DESC, x.id DESC",
            l => new DocumentoPorSeguir(
                l.GetGuid(0), l.GetString(1), l.GetGuid(2), l.GetString(3), ComandosSql.GuidONulo(l, 4), decimal.Round(l.GetDecimal(5), 2, MidpointRounding.AwayFromZero),
                l.IsDBNull(6) ? moneda : l.GetString(6), null,
                l.GetString(7) switch { "atendido" => "atendida", "descartado" => "descartada", _ => "pendiente" }),
            cancelacion, [.. p]);
    }
}
