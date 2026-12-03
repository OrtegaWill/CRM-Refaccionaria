using System.Globalization;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Aplicacion.Transversales;

/// <summary>
/// Implementa <see cref="IConsultasAutorizaciones"/> sobre <c>core_autorizacion</c> (SPEC-REP-001 §2.5). No lee la sesión: el alcance y los permisos del lector llegan como dato. Filtra por empresa, sucursal
/// y <c>solicitada_en</c> (índice de core/0013) y nunca aplica una función a esa columna. Una pendiente con <c>vence_en</c> pasado se muestra vencida. Una solicitud reservada (DEC-153) solo muestra
/// valor, unidad y descripción a quien tiene el permiso de su acción.
/// </summary>
public sealed class ConsultasDeAutorizacionesParaReportes(ComandosSql sql) : IConsultasAutorizaciones
{
    private const string EstadoEfectivo = "CASE WHEN a.estado = 'pendiente' AND a.vence_en < @ahora THEN 'vencida' ELSE a.estado END";

    private static (string Sql, List<(string, object?)> Parametros) Donde(AlcanceDeReporte alcance, PeriodoDeReporte periodo)
    {
        var parametros = new List<(string, object?)> { ("@e", alcance.EmpresaId), ("@ini", periodo.Inicio), ("@fin", periodo.FinExcluido) };
        var sucursales = string.Join(", ", alcance.SucursalIds.Select((_, i) => "@s" + i.ToString(CultureInfo.InvariantCulture)));
        for (var i = 0; i < alcance.SucursalIds.Count; i++)
        {
            parametros.Add(("@s" + i.ToString(CultureInfo.InvariantCulture), alcance.SucursalIds[i]));
        }

        return ($" WHERE a.empresa_id = @e AND a.sucursal_id IN ({sucursales}) AND a.solicitada_en >= @ini AND a.solicitada_en < @fin", parametros);
    }

    public async Task<FilasDeReporte<FilaDeExcepcion, TotalesDeExcepciones>> ExcepcionesAsync(
        AlcanceDeReporte alcance, PeriodoDeReporte periodo, FiltroDeExcepciones filtro, PaginaDeReporte pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(periodo);
        ArgumentNullException.ThrowIfNull(filtro);
        ArgumentNullException.ThrowIfNull(pagina);
        var (donde, parametros) = Donde(alcance, periodo);
        parametros.Add(("@ahora", filtro.Ahora));
        if (filtro.Accion is not null)
        {
            donde += " AND a.accion = @acc";
            parametros.Add(("@acc", filtro.Accion));
        }

        if (filtro.Estado is not null)
        {
            donde += $" AND ({EstadoEfectivo}) = @est";
            parametros.Add(("@est", filtro.Estado));
        }

        if (filtro.SolicitanteId is { } sol)
        {
            donde += " AND a.solicitante_id = @sol";
            parametros.Add(("@sol", sol));
        }

        if (filtro.AutorizadorId is { } aut)
        {
            donde += " AND a.autorizador_id = @aut";
            parametros.Add(("@aut", aut));
        }

        if (filtro.SoloAutoautorizadas)
        {
            donde += " AND a.autoautorizada = 1";
        }

        var texto = string.IsNullOrWhiteSpace(pagina.Orden) ? "-solicitadaEn" : pagina.Orden;
        var desc = texto.StartsWith('-');
        var columna = (desc ? texto[1..] : texto) switch
        {
            "accion" => "a.accion",
            "motivo" => "a.motivo",
            "estado" => EstadoEfectivo,
            "resueltaEn" => "a.resuelta_en",
            "notaResolucion" => "a.nota_resolucion",
            "autoautorizada" => "a.autoautorizada",
            _ => "a.solicitada_en",
        };
        var filas = await sql.ListarAsync(
            $"SELECT a.id, a.solicitada_en, a.accion, a.descripcion, a.valor_solicitado, a.unidad, a.motivo, a.solicitante_id, a.autorizador_id, {EstadoEfectivo}, a.resuelta_en, a.nota_resolucion, a.autoautorizada, a.reservada "
            + "FROM core_autorizacion a" + donde + $" ORDER BY {columna} {(desc ? "DESC" : "ASC")}, a.id LIMIT @n OFFSET @o",
            l =>
            {
                var oculta = l.GetBoolean(13) && !filtro.AccionesVisibles.Contains(l.GetString(2));
                return new FilaDeExcepcion(
                    l.GetGuid(0), ComandosSql.Fecha(l, 1), l.GetString(2), oculta ? FilasDeAutorizacion.DescripcionReservada : ComandosSql.TextoONulo(l, 3), oculta || l.IsDBNull(4) ? null : l.GetDecimal(4),
                    oculta ? null : l.GetString(5), ComandosSql.TextoONulo(l, 6), l.GetGuid(7), ComandosSql.GuidONulo(l, 8), l.GetString(9), l.IsDBNull(10) ? null : ComandosSql.Fecha(l, 10), ComandosSql.TextoONulo(l, 11), l.GetBoolean(12));
            },
            cancelacion, [.. parametros, ("@n", pagina.Tomar), ("@o", pagina.Saltar)]);

        var porEstado = await sql.ListarAsync(
            $"SELECT {EstadoEfectivo}, COUNT(*), SUM(a.autoautorizada) FROM core_autorizacion a" + donde + " GROUP BY 1",
            l => (Estado: l.GetString(0), N: l.GetInt64(1), Auto: Convert.ToInt64(l.GetValue(2), CultureInfo.InvariantCulture)), cancelacion, [.. parametros]);
        long Cuantas(string e) => porEstado.Where(x => x.Estado == e).Sum(x => x.N);
        var totales = new TotalesDeExcepciones(Cuantas("pendiente"), Cuantas("aprobada"), Cuantas("rechazada"), Cuantas("vencida"), Cuantas("usada"), porEstado.Sum(x => x.Auto));
        return new FilasDeReporte<FilaDeExcepcion, TotalesDeExcepciones>(filas, (int)porEstado.Sum(x => x.N), totales);
    }

    public async Task<IReadOnlyList<OpcionDeAutorizacion>> OpcionesAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, string filtro, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(periodo);
        var (donde, parametros) = Donde(alcance, periodo);
        return filtro switch
        {
            "solicitanteId" => await sql.ListarAsync("SELECT DISTINCT a.solicitante_id FROM core_autorizacion a" + donde, l => new OpcionDeAutorizacion(l.GetGuid(0), null), cancelacion, [.. parametros]),
            "autorizadorId" => await sql.ListarAsync("SELECT DISTINCT a.autorizador_id FROM core_autorizacion a" + donde + " AND a.autorizador_id IS NOT NULL", l => new OpcionDeAutorizacion(l.GetGuid(0), null), cancelacion, [.. parametros]),
            "accion" => await sql.ListarAsync("SELECT DISTINCT a.accion FROM core_autorizacion a" + donde, l => new OpcionDeAutorizacion(null, l.GetString(0)), cancelacion, [.. parametros]),
            _ => [],
        };
    }
}
