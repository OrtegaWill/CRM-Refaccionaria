using System.Data.Common;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Taller.Dominio;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// Garantías otorgadas al entregar (SPEC-TAL-004 §6.1 punto 10; IT-554, OC-19b). <c>activa</c> se calcula al consultar con la fecha local de la sucursal (nunca la fecha UTC) y la última
/// lectura de la unidad en TER; no hay tarea que la venza. Solo lectura.
/// </summary>
public sealed class ConsultarGarantias(IContextoOperacion contexto, ComandosSql sql, IZonaDeLaSucursal zona, IReloj reloj, IUnidades unidades)
{
    private const string Columnas =
        "g.id, g.orden_id, o.folio, g.unidad_id, g.orden_linea_id, g.tipo, l.descripcion, g.desde, g.vigente_hasta_fecha, g.vigente_hasta_uso, g.condiciones";

    private const string Origen =
        "FROM tal_garantia g JOIN tal_orden o ON o.id = g.orden_id JOIN tal_orden_linea l ON l.id = g.orden_linea_id "
        + "WHERE g.empresa_id = @e AND g.sucursal_id = @s AND o.empresa_id = @e AND o.sucursal_id = @s AND l.empresa_id = @e AND l.sucursal_id = @s";

    private sealed record Fila(
        Guid Id, Guid OrdenId, string Folio, Guid UnidadId, Guid LineaId, string Tipo, string Descripcion, DateOnly Desde, DateOnly? HastaFecha, decimal? HastaUso, string? Condiciones);

    private static Fila Leer(DbDataReader l) => new(
        l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetGuid(3), l.GetGuid(4), l.GetString(5), l.GetString(6), DateOnly.FromDateTime(l.GetDateTime(7)),
        l.IsDBNull(8) ? null : DateOnly.FromDateTime(l.GetDateTime(8)), l.IsDBNull(9) ? null : l.GetDecimal(9), Utiles.TextoONulo(l, 10));

    /// <summary>
    /// <c>GET /garantias</c>: de la sucursal, de la más reciente a la más antigua. Sin <paramref name="activas"/> se pagina en SQL y <c>activa</c> se calcula solo para la página.
    /// Con <paramref name="activas"/>, la fecha se filtra en SQL y el uso, que depende de la lectura en TER, aquí; por eso la página se arma después de calcular <c>activa</c>. Las activas (<c>activas=true</c>) se ordenan antes de paginar por la que vence antes (IT-648).
    /// </summary>
    public async Task<PaginaDeDatos<GarantiaConsultadaDto>> ListarAsync(Guid? unidadId, Guid? clienteId, bool? activas, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        var actor = Actor.De(contexto.SesionRequerida);
        var hoy = await zona.FechaLocalAsync(reloj.Ahora, ct);
        var donde = Origen;
        var p = new List<(string, object?)> { ("@e", actor.EmpresaId), ("@s", actor.SucursalId) };
        if (unidadId is { } u)
        {
            donde += " AND g.unidad_id = @u";
            p.Add(("@u", u));
        }

        if (clienteId is { } c)
        {
            donde += " AND o.cliente_id = @c";
            p.Add(("@c", c));
        }

        if (activas == true)
        {
            donde += " AND (g.vigente_hasta_fecha IS NULL OR g.vigente_hasta_fecha >= @hoy)";
            p.Add(("@hoy", hoy.ToDateTime(TimeOnly.MinValue)));
        }

        var consulta = $"SELECT {Columnas} {donde} ORDER BY g.desde DESC, g.id DESC";
        if (activas is null)
        {
            var total = (int)await sql.ContarAsync($"SELECT COUNT(*) {donde}", ct, [.. p]);
            var dePagina = await sql.ListarAsync($"{consulta} LIMIT @tomar OFFSET @saltar", Leer, ct, [.. p, ("@tomar", pagina.Tamano), ("@saltar", pagina.Saltar)]);
            return new PaginaDeDatos<GarantiaConsultadaDto>(await ConEstadoAsync(actor, dePagina, hoy, ct), pagina.Pagina, pagina.Tamano, total);
        }

        var filas = await sql.ListarAsync(consulta, Leer, ct, [.. p]);
        var todas = await ConEstadoAsync(actor, filas, hoy, ct);
        var elegidas = todas.Where(g => g.Activa == activas.Value).ToList();
        if (activas == true)
        {
            // Sin fecha al final y, a igualdad, sin uso al final (mismo orden que la pantalla).
            elegidas = [.. elegidas.OrderBy(g => g.VigenteHastaFecha ?? DateOnly.MaxValue).ThenBy(g => g.VigenteHastaUso ?? decimal.MaxValue).ThenBy(g => g.Id)];
        }

        var datos = elegidas.Skip(pagina.Saltar).Take(pagina.Tamano).ToList();
        return new PaginaDeDatos<GarantiaConsultadaDto>(datos, pagina.Pagina, pagina.Tamano, elegidas.Count);
    }

    /// <summary>Las garantías activas de una unidad en la empresa, para la recepción y el expediente (SPEC-TAL-001 OC-20, que aún no existe; duda R4).</summary>
    public async Task<IReadOnlyList<GarantiaConsultadaDto>> ActivasDeUnidadAsync(Guid unidadId, CancellationToken ct)
    {
        var actor = Actor.De(contexto.SesionRequerida);
        var hoy = await zona.FechaLocalAsync(reloj.Ahora, ct);
        var filas = await sql.ListarAsync(
            $"SELECT {Columnas} FROM tal_garantia g JOIN tal_orden o ON o.id = g.orden_id JOIN tal_orden_linea l ON l.id = g.orden_linea_id "
            + "WHERE g.empresa_id = @e AND o.empresa_id = @e AND l.empresa_id = @e AND g.unidad_id = @u AND (g.vigente_hasta_fecha IS NULL OR g.vigente_hasta_fecha >= @hoy) "
            + "ORDER BY g.desde DESC, g.id DESC",
            Leer, ct, ("@e", actor.EmpresaId), ("@u", unidadId), ("@hoy", hoy.ToDateTime(TimeOnly.MinValue)));
        return [.. (await ConEstadoAsync(actor, filas, hoy, ct)).Where(g => g.Activa)];
    }

    private async Task<List<GarantiaConsultadaDto>> ConEstadoAsync(Actor actor, IReadOnlyList<Fila> filas, DateOnly hoy, CancellationToken ct)
    {
        // Una sola llamada por lote: solo las unidades con límite de uso necesitan la lectura de TER.
        Guid[] conLimiteDeUso = [.. filas.Where(f => f.HastaUso is not null).Select(f => f.UnidadId).Distinct()];
        var lecturas = conLimiteDeUso.Length > 0
            ? await unidades.LecturasAsync(actor.EmpresaId, conLimiteDeUso, ct)
            : new Dictionary<Guid, decimal?>();

        return [.. filas.Select(f =>
        {
            var estado = Garantias.Estado(hoy, f.HastaFecha, lecturas.GetValueOrDefault(f.UnidadId), f.HastaUso);
            return new GarantiaConsultadaDto(
                f.Id, f.OrdenId, f.Folio, f.UnidadId, f.LineaId, ArmadoDePresupuesto.TipoApi(f.Tipo), f.Descripcion, f.Desde, f.HastaFecha, f.HastaUso, estado.Activa, estado.MotivoInactiva,
                f.Condiciones);
        })];
    }
}
