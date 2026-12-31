using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// <c>GET /unidades/{unidadId}/expediente</c> (SPEC-TAL-001 §6.1 punto 4 «Expediente»; IT-575, OC-20): la historia de la unidad **por empresa y no por sucursal** (BR-CORE-001), con las órdenes
/// de otros propietarios (BR-TER-004) y de otras sucursales de la misma empresa. La unidad y su propietario se piden a TER; las garantías, a <see cref="ConsultarGarantias"/>. Una orden cancelada
/// solo lleva folio, fecha, estado y motivo; las refacciones son lo consumido. Solo lectura.
/// </summary>
public sealed class ConsultarExpediente(
    ComandosSql sql, IContextoOperacion contexto, IPermisos permisos, IUnidades unidades, ITerceros terceros, ConsultarGarantias garantias)
{
    private sealed record Fila(Guid Id, string Folio, DateTimeOffset Fecha, string Estado, Guid ClienteId, string ClienteNombre, string MotivoIngreso, string? MotivoCancelacion, decimal? LecturaUso);

    private sealed record Linea(Guid OrdenId, string Tipo, string Codigo, string Descripcion, string Estado, decimal Autorizada, decimal Consumida);

    /// <summary>El expediente, o nulo si la unidad no es de la empresa de la sesión (404).</summary>
    public async Task<ExpedienteUnidad?> ConsultarAsync(Guid unidadId, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        var actor = Actor.De(contexto.SesionRequerida);
        var unidad = await unidades.ObtenerAsync(actor.EmpresaId, unidadId, ct);
        if (unidad is null)
        {
            return null;
        }

        var propietario = (await terceros.NombresAsync(actor.EmpresaId, [unidad.PropietarioActualId], ct)).GetValueOrDefault(unidad.PropietarioActualId) ?? string.Empty;
        (string, object?)[] k = [("@e", actor.EmpresaId), ("@u", unidadId)];
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM tal_orden WHERE empresa_id = @e AND unidad_id = @u", ct, k);
        var filas = await sql.ListarAsync(
            "SELECT o.id, o.folio, o.creado_en, o.estado, o.cliente_id, o.cliente_nombre, o.motivo_ingreso, o.motivo_cancelacion, r.lectura_uso FROM tal_orden o "
            + "LEFT JOIN tal_recepcion r ON r.orden_id = o.id AND r.empresa_id = @e WHERE o.empresa_id = @e AND o.unidad_id = @u ORDER BY o.creado_en DESC, o.id DESC LIMIT @tomar OFFSET @saltar",
            l => new Fila(
                l.GetGuid(0), l.GetString(1), ComandosSql.Fecha(l, 2), l.GetString(3), l.GetGuid(4), l.GetString(5), l.GetString(6), Utiles.TextoONulo(l, 7), Utiles.DecimalONulo(l, 8)),
            ct, [.. k, ("@tomar", pagina.Tamano), ("@saltar", pagina.Saltar)]);

        // De una orden cancelada no se lee nada más (ni trabajos ni refacciones).
        var vivas = filas.Where(f => f.Estado != EstadosDeOrden.Cancelada).Select(f => f.Id).ToList();
        var importes = await permisos.TieneAsync(PermisosDeTaller.ImporteConsultar, ct);
        var lineas = await LineasAsync(actor, vivas, ct);
        var totales = importes ? await TotalesAutorizadosAsync(actor, vivas, ct) : new Dictionary<Guid, decimal>();
        var datos = filas.Select(f => f.Estado == EstadosDeOrden.Cancelada
            ? new OrdenDeExpediente(f.Id, f.Folio, f.Fecha, EstadosDeOrden.ACamelCase(f.Estado), null, null, null, null, null, null, f.MotivoCancelacion ?? string.Empty)
            : new OrdenDeExpediente(
                f.Id, f.Folio, f.Fecha, EstadosDeOrden.ACamelCase(f.Estado), new ReferenciaDeTercero(f.ClienteId, f.ClienteNombre), f.MotivoIngreso, f.LecturaUso,
                [.. lineas.Where(l => l.OrdenId == f.Id && Tablero.TrabajoVisible(l.Tipo, l.Estado)).Select(l => new TrabajoDeExpediente(l.Codigo, l.Descripcion, l.Autorizada, l.Estado))],
                [.. lineas.Where(l => l.OrdenId == f.Id && Tablero.RefaccionVisible(l.Tipo, l.Consumida)).Select(l => new RefaccionDeExpediente(l.Codigo, l.Descripcion, l.Consumida))],
                importes ? totales.GetValueOrDefault(f.Id) : null, null)).ToList();

        var recomendaciones = await sql.ListarAsync(
            "SELECT h.id, h.orden_id, o.folio, h.descripcion, h.gravedad, h.creado_en FROM tal_hallazgo h JOIN tal_orden o ON o.id = h.orden_id "
            + "WHERE h.empresa_id = @e AND o.empresa_id = @e AND o.unidad_id = @u AND h.clase = 'recomendacion' AND h.estado = 'abierto' ORDER BY h.creado_en DESC, h.id DESC",
            l => new RecomendacionDeExpediente(l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetString(3), Utiles.TextoONulo(l, 4), ComandosSql.Fecha(l, 5)), ct, k);

        return new ExpedienteUnidad(
            new UnidadDeExpediente(unidad.Id, unidad.TipoUnidadId, unidad.Identificador, unidad.Descripcion, unidad.MedidaUso, unidad.LecturaUso, unidad.Estado),
            new ReferenciaDeTercero(unidad.PropietarioActualId, propietario), new OrdenesDeExpediente(total, pagina.Pagina, pagina.Tamano, datos), recomendaciones,
            await garantias.ActivasDeUnidadAsync(unidadId, ct));
    }

    private async Task<IReadOnlyList<Linea>> LineasAsync(Actor actor, List<Guid> ordenes, CancellationToken ct)
    {
        if (ordenes.Count == 0)
        {
            return [];
        }

        var nombres = ordenes.Select((_, i) => $"@o{i}").ToList();
        return await sql.ListarAsync(
            "SELECT orden_id, tipo, codigo, descripcion, estado, cantidad_autorizada, cantidad_consumida FROM tal_orden_linea "
            + $"WHERE empresa_id = @e AND orden_id IN ({string.Join(", ", nombres)}) ORDER BY orden_id, numero",
            l => new Linea(l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetString(3), l.GetString(4), l.GetDecimal(5), l.GetDecimal(6)),
            ct, [("@e", actor.EmpresaId), .. ordenes.Select((o, i) => (nombres[i], (object?)o))]);
    }

    /// <summary>La suma de las autorizaciones vigentes de cada orden: las que ninguna otra corrige (SPEC-TAL-002 §6.4).</summary>
    internal async Task<Dictionary<Guid, decimal>> TotalesAutorizadosAsync(Actor actor, IReadOnlyList<Guid> ordenes, CancellationToken ct)
    {
        if (ordenes.Count == 0)
        {
            return [];
        }

        var nombres = ordenes.Select((_, i) => $"@o{i}").ToList();
        var filas = await sql.ListarAsync(
            "SELECT a.orden_id, COALESCE(SUM(a.total_autorizado), 0) FROM tal_autorizacion a "
            + $"WHERE a.empresa_id = @e AND a.orden_id IN ({string.Join(", ", nombres)}) "
            + "AND NOT EXISTS (SELECT 1 FROM tal_autorizacion c WHERE c.corrige_id = a.id AND c.empresa_id = @e) GROUP BY a.orden_id",
            l => (Orden: l.GetGuid(0), Total: l.GetDecimal(1)), ct, [("@e", actor.EmpresaId), .. ordenes.Select((o, i) => (nombres[i], (object?)o))]);
        var totales = ordenes.Distinct().ToDictionary(o => o, _ => 0m);
        foreach (var f in filas)
        {
            totales[f.Orden] = f.Total;
        }

        return totales;
    }
}

/// <summary>
/// La sección «Órdenes de servicio» de la vista única del cliente (<c>ISeccionHistorialTercero</c>; SPEC-TAL-001 §6.1 punto 4): las mismas órdenes que el expediente, por empresa, de la más reciente
/// a la más antigua. El importe es el total autorizado, solo con <c>tal.importe.consultar</c>.
/// </summary>
public sealed class HistorialDeOrdenes(ComandosSql sql, IContextoOperacion contexto, IPermisos permisos, ConsultarExpediente expediente) : ISeccionHistorialTercero
{
    public string Modulo => DeclaracionTaller.Codigo;

    public string Titulo => "Órdenes de servicio";

    public string PermisoRequerido => PermisosDeTaller.OrdenConsultarTodas;

    public async Task<PaginaDeSeccion> ObtenerAsync(Guid empresaId, Guid terceroId, DateTimeOffset? desde, DateTimeOffset? hasta, int pagina, int tamano, CancellationToken cancelacion)
    {
        var actor = Actor.De(contexto.SesionRequerida);
        if (empresaId != actor.EmpresaId)
        {
            return new PaginaDeSeccion(0, []);
        }

        var condicion = "empresa_id = @e AND cliente_id = @t AND (@desde IS NULL OR creado_en >= @desde) AND (@hasta IS NULL OR creado_en < @hasta)";
        (string, object?)[] p = [("@e", actor.EmpresaId), ("@t", terceroId), ("@desde", desde?.UtcDateTime), ("@hasta", hasta?.UtcDateTime)];
        var total = (int)await sql.ContarAsync($"SELECT COUNT(*) FROM tal_orden WHERE {condicion}", cancelacion, p);
        var filas = await sql.ListarAsync(
            $"SELECT id, folio, creado_en, motivo_ingreso, estado FROM tal_orden WHERE {condicion} ORDER BY creado_en DESC, id DESC LIMIT @n OFFSET @o",
            l => (Id: l.GetGuid(0), Folio: l.GetString(1), Fecha: ComandosSql.Fecha(l, 2), Motivo: l.GetString(3), Estado: l.GetString(4)),
            cancelacion, [.. p, ("@n", tamano), ("@o", new ParametrosDePagina(Math.Max(pagina, 1), tamano).Saltar)]);
        var totales = await permisos.TieneAsync(PermisosDeTaller.ImporteConsultar, cancelacion)
            ? await expediente.TotalesAutorizadosAsync(actor, [.. filas.Where(f => f.Estado != EstadosDeOrden.Cancelada).Select(f => f.Id)], cancelacion)
            : null;
        return new PaginaDeSeccion(
            total,
            [.. filas.Select(f => new ElementoDeHistorial(
                "ordenServicio", f.Id, f.Folio, f.Fecha, f.Motivo, totales is not null && totales.TryGetValue(f.Id, out var t) ? t : null, EstadosDeOrden.ACamelCase(f.Estado)))]);
    }
}
