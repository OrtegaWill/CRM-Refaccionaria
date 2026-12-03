using System.Globalization;
using Plataforma.Caja.Contratos;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Caja.Aplicacion;

/// <summary>
/// Implementa <see cref="IConsultasCaja"/> (SPEC-REP-001 §2.4) sobre las tablas de POS. No lee la sesión. Corte a ciegas (DEC-153, DEC-157): jamás calcula el esperado de un turno abierto o reabierto
/// (solo se lee de un corte vigente, que un turno abierto no tiene) y los pagos de turnos abiertos solo salen si se piden. Un turno pertenece al día en que se abrió; un corte anulado no cuenta.
/// </summary>
public sealed class ConsultasCajaParaReportes(ComandosSql sql) : IConsultasCaja
{
    private const string Medidas =
        "COUNT(*), COALESCE(SUM(CASE WHEN p.importe > 0 THEN p.importe - p.cambio ELSE 0 END), 0), COALESCE(-SUM(CASE WHEN p.importe < 0 THEN p.importe ELSE 0 END), 0), "
        + "COALESCE(SUM(CASE WHEN p.pagado_tipo = 'ven.documento' THEN (CASE WHEN p.importe > 0 THEN p.importe - p.cambio ELSE p.importe END) ELSE 0 END), 0), "
        + "COALESCE(SUM(CASE WHEN p.pagado_tipo = 'fin.abono' THEN (CASE WHEN p.importe > 0 THEN p.importe - p.cambio ELSE p.importe END) ELSE 0 END), 0), "
        + "COALESCE(SUM(CASE WHEN p.importe > 0 THEN p.cambio ELSE 0 END), 0)";

    private static (string Sucursales, List<(string, object?)> Parametros) Alcance(AlcanceDeReporte alcance)
    {
        var parametros = new List<(string, object?)> { ("@e", alcance.EmpresaId) };
        parametros.AddRange(alcance.SucursalIds.Select((s, i) => ("@s" + i.ToString(CultureInfo.InvariantCulture), (object?)s)));
        return (string.Join(", ", alcance.SucursalIds.Select((_, i) => "@s" + i.ToString(CultureInfo.InvariantCulture))), parametros);
    }

    private static DateTimeOffset Truncar(DateTimeOffset f) => new(f.UtcTicks - (f.UtcTicks % TimeSpan.TicksPerMillisecond), TimeSpan.Zero);

    public async Task<IReadOnlyList<OpcionDeCaja>> OpcionesAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, string filtro, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(periodo);
        var (sucursales, p) = Alcance(alcance);
        var c = $"t.empresa_id = @e AND t.sucursal_id IN ({sucursales}) AND t.abierto_en >= @ini AND t.abierto_en < @fin";
        p.Add(("@ini", Truncar(periodo.Inicio)));
        p.Add(("@fin", Truncar(periodo.FinExcluido)));
        if (alcance.SoloUsuarioId is { } solo)
        {
            c += " AND t.usuario_id = @solo";
            p.Add(("@solo", solo));
        }

        return filtro switch
        {
            "cajaId" => await sql.ListarAsync(
                $"SELECT DISTINCT ca.id, ca.nombre FROM pos_turno t JOIN pos_caja ca ON ca.id = t.caja_id WHERE {c} ORDER BY ca.nombre, ca.id", l => new OpcionDeCaja(l.GetGuid(0), l.GetString(1)), cancelacion, [.. p]),
            "cajeroId" => await sql.ListarAsync($"SELECT DISTINCT t.usuario_id FROM pos_turno t WHERE {c}", l => new OpcionDeCaja(l.GetGuid(0), null), cancelacion, [.. p]),
            _ => [],
        };
    }

    // ---- cortes ----

    public async Task<FilasDeReporte<FilaDeCorte, TotalesDeCortes>> CortesAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, FiltroDeCortes filtro, PaginaDeReporte pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(periodo);
        ArgumentNullException.ThrowIfNull(filtro);
        ArgumentNullException.ThrowIfNull(pagina);
        var (sucursales, p) = Alcance(alcance);
        var c = $"t.empresa_id = @e AND t.sucursal_id IN ({sucursales}) AND t.abierto_en >= @ini AND t.abierto_en < @fin";
        p.Add(("@ini", Truncar(periodo.Inicio)));
        p.Add(("@fin", Truncar(periodo.FinExcluido)));
        if (filtro.CajaId is { } caja)
        {
            c += " AND t.caja_id = @caja";
            p.Add(("@caja", caja));
        }

        if ((alcance.SoloUsuarioId ?? filtro.CajeroId) is { } cajero)
        {
            c += " AND t.usuario_id = @cajero";
            p.Add(("@cajero", cajero));
        }

        if (filtro.SoloConDiferencia)
        {
            c += " AND t.estado <> 'abierto' AND c.diferencia_total IS NOT NULL AND c.diferencia_total <> 0";
        }

        const string Desde = " FROM pos_turno t JOIN pos_caja ca ON ca.id = t.caja_id LEFT JOIN pos_corte c ON c.turno_id = t.id AND c.tipo = 'corte' AND c.estado = 'vigente' WHERE ";
        var turnos = await sql.ListarAsync(
            "SELECT t.id, t.caja_id, ca.nombre, t.usuario_id, t.estado, t.abierto_en, t.cerrado_en, t.fondo_inicial, t.reaperturas, c.id, c.diferencia_total, c.tolerancia, c.autorizacion_id, c.creado_por, c.motivo, c.declaraciones, "
            + "(SELECT SUM(f.esperado) FROM pos_corte_forma f WHERE f.corte_id = c.id), (SELECT SUM(f.declarado) FROM pos_corte_forma f WHERE f.corte_id = c.id)" + Desde + c,
            l => (Id: l.GetGuid(0), Caja: l.GetGuid(1), CajaNombre: l.GetString(2), Cajero: l.GetGuid(3), Estado: l.GetString(4), Abierto: ComandosSql.Fecha(l, 5), Cerrado: ComandosSql.FechaONula(l, 6), Fondo: l.GetDecimal(7),
                Reaperturas: l.GetInt32(8), Corte: ComandosSql.GuidONulo(l, 9), Diferencia: l.IsDBNull(10) ? (decimal?)null : l.GetDecimal(10), Tolerancia: l.IsDBNull(11) ? (decimal?)null : l.GetDecimal(11),
                Autorizacion: ComandosSql.GuidONulo(l, 12), CortadoPor: ComandosSql.GuidONulo(l, 13), Motivo: ComandosSql.TextoONulo(l, 14), Declaraciones: l.IsDBNull(15) ? 0 : l.GetInt32(15),
                Esperado: l.IsDBNull(16) ? (decimal?)null : l.GetDecimal(16), Declarado: l.IsDBNull(17) ? (decimal?)null : l.GetDecimal(17)),
            cancelacion, [.. p]);
        var formas = (await sql.ListarAsync(
            "SELECT t.id, f.forma_pago_id, f.declarado, f.esperado, f.diferencia FROM pos_corte_forma f JOIN pos_corte c ON c.id = f.corte_id AND c.tipo = 'corte' AND c.estado = 'vigente' "
            + $"JOIN pos_turno t ON t.id = c.turno_id JOIN pos_caja ca ON ca.id = t.caja_id WHERE {c} AND t.estado <> 'abierto' ORDER BY f.forma_pago_id",
            l => (Turno: l.GetGuid(0), Forma: new FormaDeCorte(l.GetString(1), l.GetDecimal(2), l.IsDBNull(3) ? null : l.GetDecimal(3), l.IsDBNull(4) ? null : l.GetDecimal(4))),
            cancelacion, [.. p])).ToLookup(f => f.Turno, f => f.Forma);

        // Un turno abierto o reabierto sale sin esperado, declarado ni diferencia para todos: lo único que se muestra de él es que existe.
        var filas = turnos.Select(t =>
        {
            var abierto = t.Estado == "abierto";
            return new FilaDeCorte(
                t.Id, t.Caja, t.CajaNombre, t.Cajero, t.Estado, t.Abierto, t.Cerrado, t.Fondo, abierto ? null : t.Esperado, abierto ? null : t.Declarado, abierto ? null : t.Diferencia,
                abierto ? null : t.Tolerancia, abierto ? null : t.Autorizacion, abierto ? null : t.CortadoPor, abierto ? null : t.Motivo, abierto ? 0 : t.Declaraciones, t.Reaperturas, abierto ? [] : [.. formas[t.Id]]);
        }).ToList();
        var totales = new TotalesDeCortes(
            filas.Count, filas.Count(f => f.Estado == "abierto"), filas.Sum(f => f.Esperado ?? 0m), filas.Sum(f => f.Declarado ?? 0m), filas.Sum(f => f.Diferencia ?? 0m),
            filas.Where(f => f.Diferencia < 0).Sum(f => -f.Diferencia!.Value), filas.Where(f => f.Diferencia > 0).Sum(f => f.Diferencia!.Value));
        var descendente = (pagina.Orden ?? "-abiertoEn").StartsWith('-');
        var clave = (pagina.Orden ?? "-abiertoEn").TrimStart('-');
        Func<FilaDeCorte, IComparable?> llave = clave switch
        {
            "caja" => f => f.Caja,
            "estado" => f => f.Estado,
            "cerradoEn" => f => f.CerradoEn,
            "fondoInicial" => f => f.FondoInicial,
            "esperado" => f => f.Esperado,
            "declarado" => f => f.Declarado,
            "diferencia" => f => f.Diferencia,
            "tolerancia" => f => f.Tolerancia,
            "motivo" => f => f.Motivo,
            "declaraciones" => f => f.Declaraciones,
            "reaperturas" => f => f.Reaperturas,
            _ => f => f.AbiertoEn,
        };
        var comparador = Comparer<FilaDeCorte>.Create((a, b) =>
        {
            var r = Comparer<IComparable?>.Default.Compare(llave(a), llave(b));
            return (descendente ? -r : r) is var x and not 0 ? x : a.TurnoId.CompareTo(b.TurnoId);
        });
        var pag = filas.Order(comparador).Skip(pagina.Saltar).Take(pagina.Tomar).ToList();
        return new FilasDeReporte<FilaDeCorte, TotalesDeCortes>(pag, filas.Count, totales);
    }

    // ---- cobros ----

    private static (string Condicion, List<(string, object?)> Parametros) CondicionDeCobros(AlcanceDeReporte alcance, FiltroDeCobros filtro, DateTimeOffset inicio, DateTimeOffset fin, bool incluirAbiertos)
    {
        var (sucursales, p) = Alcance(alcance);
        var c = $"p.empresa_id = @e AND p.sucursal_id IN ({sucursales}) AND p.creado_en >= @ini AND p.creado_en < @fin";
        p.Add(("@ini", Truncar(inicio)));
        p.Add(("@fin", Truncar(fin)));
        if (filtro.FormaPagoId is { } forma)
        {
            c += " AND p.forma_pago_id = @forma";
            p.Add(("@forma", forma));
        }

        if (filtro.PagadoTipo is { } tipo)
        {
            c += " AND p.pagado_tipo = @pt";
            p.Add(("@pt", tipo));
        }

        if (filtro.CajaId is { } caja)
        {
            c += " AND t.caja_id = @caja";
            p.Add(("@caja", caja));
        }

        if ((alcance.SoloUsuarioId ?? filtro.CajeroId) is { } cajero)
        {
            c += " AND t.usuario_id = @cajero";
            p.Add(("@cajero", cajero));
        }

        if (!incluirAbiertos)
        {
            c += " AND t.estado <> 'abierto'";
        }

        return (c, p);
    }

    private const string DesdeCobros = " FROM pos_pago p JOIN pos_turno t ON t.id = p.turno_id JOIN pos_caja ca ON ca.id = t.caja_id WHERE ";

    public async Task<(IReadOnlyList<FilaDeCobro> Filas, TotalesDeCobros Totales)> CobrosAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, FiltroDeCobros filtro, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(periodo);
        ArgumentNullException.ThrowIfNull(filtro);
        static (long, decimal, decimal, decimal, decimal, decimal) Leer(System.Data.Common.DbDataReader l, int o) =>
            (l.GetInt64(o), l.GetDecimal(o + 1), l.GetDecimal(o + 2), l.GetDecimal(o + 3), l.GetDecimal(o + 4), l.GetDecimal(o + 5));
        var filas = new List<FilaDeCobro>();
        FilaDeCobro Fila(string? clave, Guid? id, string? grupo, DateOnly? dia, DateTimeOffset? abierto, (long, decimal, decimal, decimal, decimal, decimal) m) =>
            new(clave, id, grupo, dia, abierto, m.Item1, m.Item2, m.Item3, m.Item2 - m.Item3, m.Item4, m.Item5, m.Item6);
        if (filtro.Agrupar == AgrupacionDeCobros.Dia)
        {
            foreach (var dia in periodo.Dias)
            {
                var (cd, pd) = CondicionDeCobros(alcance, filtro, dia.Inicio, dia.Fin, filtro.IncluirTurnosAbiertos);
                var r = await sql.ListarAsync("SELECT " + Medidas + DesdeCobros + cd, l => Leer(l, 0), cancelacion, [.. pd]);
                filas.Add(Fila(null, null, null, dia.Fecha, null, r[0]));
            }
        }
        else
        {
            var (c, p) = CondicionDeCobros(alcance, filtro, periodo.Inicio, periodo.FinExcluido, filtro.IncluirTurnosAbiertos);
            var (grupo, columnas) = filtro.Agrupar switch
            {
                AgrupacionDeCobros.FormaPago => ("p.forma_pago_id", "p.forma_pago_id, NULL, NULL"),
                AgrupacionDeCobros.Caja => ("t.caja_id, ca.nombre", "NULL, t.caja_id, ca.nombre"),
                AgrupacionDeCobros.Cajero => ("t.usuario_id", "NULL, t.usuario_id, NULL"),
                _ => ("p.turno_id, ca.nombre, t.abierto_en", "NULL, p.turno_id, ca.nombre"),
            };
            var abiertoEn = filtro.Agrupar == AgrupacionDeCobros.Turno ? ", t.abierto_en" : ", NULL";
            var r = await sql.ListarAsync(
                $"SELECT {columnas}{abiertoEn}, {Medidas}{DesdeCobros}{c} GROUP BY {grupo}",
                l => (Clave: filtro.Agrupar == AgrupacionDeCobros.FormaPago ? l.GetString(0) : null, Id: filtro.Agrupar == AgrupacionDeCobros.FormaPago ? null : ComandosSql.GuidONulo(l, 1), Grupo: ComandosSql.TextoONulo(l, 2),
                    Abierto: filtro.Agrupar == AgrupacionDeCobros.Turno ? ComandosSql.FechaONula(l, 3) : null, Medidas: Leer(l, 4)),
                cancelacion, [.. p]);
            filas.AddRange(r.Select(x => Fila(x.Clave, x.Id, x.Grupo, null, x.Abierto, x.Medidas)));
        }

        var (ct, pt) = CondicionDeCobros(alcance, filtro, periodo.Inicio, periodo.FinExcluido, filtro.IncluirTurnosAbiertos);
        var total = (await sql.ListarAsync("SELECT " + Medidas + DesdeCobros + ct, l => Leer(l, 0), cancelacion, [.. pt]))[0];
        var excluidos = 0;
        if (!filtro.IncluirTurnosAbiertos)
        {
            var (ce, pe) = CondicionDeCobros(alcance, filtro, periodo.Inicio, periodo.FinExcluido, true);
            excluidos = (int)await sql.ContarAsync("SELECT COUNT(DISTINCT p.turno_id)" + DesdeCobros + ce + " AND t.estado = 'abierto'", cancelacion, [.. pe]);
        }

        return (filas, new TotalesDeCobros(total.Item1, total.Item2, total.Item3, total.Item2 - total.Item3, total.Item4, total.Item5, total.Item6, excluidos));
    }

    // ---- turnos ----

    public async Task<IReadOnlyList<TurnoParaReporte>> TurnosAsync(AlcanceDeReporte alcance, IReadOnlyCollection<Guid> turnoIds, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(turnoIds);
        var resultado = new List<TurnoParaReporte>();
        foreach (var lote in turnoIds.Distinct().Chunk(1000))
        {
            var (sucursales, p) = Alcance(alcance);
            p.AddRange(lote.Select((id, i) => ("@t" + i.ToString(CultureInfo.InvariantCulture), (object?)id)));
            resultado.AddRange(await sql.ListarAsync(
                "SELECT t.id, t.caja_id, ca.nombre, t.usuario_id, t.estado = 'abierto' FROM pos_turno t JOIN pos_caja ca ON ca.id = t.caja_id "
                + $"WHERE t.empresa_id = @e AND t.sucursal_id IN ({sucursales}) AND t.id IN ({string.Join(", ", lote.Select((_, i) => "@t" + i.ToString(CultureInfo.InvariantCulture)))})",
                l => new TurnoParaReporte(l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetGuid(3), l.GetInt32(4) != 0),
                cancelacion, [.. p]));
        }

        return resultado;
    }

    public async Task<IReadOnlyList<Guid>> TurnosDeCajaAsync(AlcanceDeReporte alcance, Guid cajaId, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        var (sucursales, p) = Alcance(alcance);
        p.Add(("@caja", cajaId));
        return await sql.ListarAsync($"SELECT t.id FROM pos_turno t WHERE t.empresa_id = @e AND t.sucursal_id IN ({sucursales}) AND t.caja_id = @caja", l => l.GetGuid(0), cancelacion, [.. p]);
    }

    public async Task<int> TurnosAbiertosAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(periodo);
        var (sucursales, p) = Alcance(alcance);
        p.Add(("@ini", Truncar(periodo.Inicio)));
        p.Add(("@fin", Truncar(periodo.FinExcluido)));
        return (int)await sql.ContarAsync($"SELECT COUNT(*) FROM pos_turno t WHERE t.empresa_id = @e AND t.sucursal_id IN ({sucursales}) AND t.estado = 'abierto' AND t.abierto_en >= @ini AND t.abierto_en < @fin", cancelacion, [.. p]);
    }
}
