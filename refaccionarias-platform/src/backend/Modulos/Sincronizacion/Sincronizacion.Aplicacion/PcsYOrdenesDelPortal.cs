using System.Globalization;
using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Una PC de la copia del central (SPEC-SYN-003 §6, fila PCs). Nunca lleva la clave pública ni otro secreto.</summary>
public sealed record PcDelPortalDto(Guid Id, Guid SucursalId, string Nombre, string Tipo, string Estado, DateTimeOffset? ActivadaEn);

/// <summary>Una orden vista desde el portal (SPEC-SYN-003 §6, fila Órdenes). <c>Estado</c> dice <c>vencida</c> si sigue pendiente con su hora pasada.</summary>
public sealed record OrdenDelPortalDto(
    Guid Id, Guid SucursalId, string Tipo, string Estado, JsonElement Cuerpo, Guid SolicitadaPor, DateTimeOffset CreadaEn, DateTimeOffset VenceEn,
    DateTimeOffset? EntregadaEn, DateTimeOffset? ResueltaEn, string? Detalle);

/// <summary>
/// Consultas del portal sobre PCs y órdenes (IT-656). Cada par empresa y sucursal sale del alcance de la sesión del portal, nunca de la petición: lo que
/// esté fuera de esos pares no se ve (404 en la ruta). Lee solo tablas de SYN.
/// </summary>
public sealed class ConsultarPcsYOrdenes(IConexionOperacion operacion, IReloj reloj)
{
    private const int Tope = 500;

    /// <summary>Lo que se muestra como estado: una pendiente con su hora pasada es <c>vencida</c>, salvo <c>suspenderVenta</c> con su emergencia abierta (IT-597 D1) y <c>reanudarVenta</c>, que no vence (IT-683).</summary>
    private const string EstadoVisible =
        "CASE WHEN o.estado = 'pendiente' AND o.vence_en <= @ahora AND o.tipo <> 'reanudarVenta' AND NOT (o.tipo = 'suspenderVenta' AND EXISTS (SELECT 1 FROM syn_emergencia m "
        + "WHERE m.orden_id = o.id AND m.estado IN ('emergencia', 'conciliando'))) THEN 'vencida' ELSE o.estado END";

    private const string ColumnasDeOrden =
        "o.id, o.sucursal_id, o.tipo, " + EstadoVisible + " AS estado_visible, CAST(o.cuerpo AS CHAR) AS cuerpo_texto, o.solicitada_por, o.creado_en, o.vence_en, "
        + "o.entregada_en, o.resuelta_en, o.detalle";

    public static IReadOnlyList<string> Estados { get; } =
        [EstadosDeOrden.Pendiente, EstadosDeOrden.Ejecutada, EstadosDeOrden.Rechazada, EstadosDeOrden.Vencida, EstadosDeOrden.Cancelada];

    /// <summary>Las PCs de una sucursal en la copia del central, por nombre.</summary>
    public Task<IReadOnlyList<PcDelPortalDto>> PcsAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion) =>
        new ComandosSql(operacion).ListarAsync(
            "SELECT id, sucursal_id, nombre, tipo, estado, activada_en FROM syn_dispositivo WHERE empresa_id = @e AND sucursal_id = @s ORDER BY nombre, id",
            l => new PcDelPortalDto(l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetString(3), l.GetString(4), l.IsDBNull(5) ? null : ComandosSql.Fecha(l, 5)),
            cancelacion, ("@e", empresaId), ("@s", sucursalId));

    /// <summary>La sucursal de una PC, buscada solo entre las sucursales dadas; fuera de ellas, nulo.</summary>
    public Task<Guid?> SucursalDePcAsync(IReadOnlyCollection<(Guid EmpresaId, Guid SucursalId)> sucursales, Guid pcId, CancellationToken cancelacion) =>
        SucursalDeAsync("syn_dispositivo", sucursales, pcId, cancelacion);

    /// <summary>La sucursal de una orden, buscada solo entre las sucursales dadas; fuera de ellas, nulo.</summary>
    public Task<Guid?> SucursalDeOrdenAsync(IReadOnlyCollection<(Guid EmpresaId, Guid SucursalId)> sucursales, Guid ordenId, CancellationToken cancelacion) =>
        SucursalDeAsync("syn_orden", sucursales, ordenId, cancelacion);

    /// <summary>Las órdenes de las sucursales dadas, las más recientes primero; <paramref name="estado"/> filtra por el estado visible.</summary>
    public async Task<IReadOnlyList<OrdenDelPortalDto>> OrdenesAsync(
        IReadOnlyCollection<(Guid EmpresaId, Guid SucursalId)> sucursales, string? estado, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sucursales);
        if (sucursales.Count == 0)
        {
            return [];
        }

        var (filtro, parametros) = Alcance(sucursales);
        parametros.Add(("@ahora", reloj.Ahora));
        var porEstado = string.Empty;
        if (estado is not null)
        {
            porEstado = " WHERE t.estado_visible = @estado";
            parametros.Add(("@estado", estado));
        }

        return await new ComandosSql(operacion).ListarAsync(
            $"SELECT * FROM (SELECT {ColumnasDeOrden} FROM syn_orden o WHERE {filtro}) t{porEstado} ORDER BY t.creado_en DESC, t.id DESC LIMIT "
            + Tope.ToString(CultureInfo.InvariantCulture),
            Leer, cancelacion, [.. parametros]);
    }

    /// <summary>Una orden de la empresa y la sucursal dadas, con su estado visible.</summary>
    internal static Task<OrdenDelPortalDto?> OrdenAsync(ComandosSql sql, Guid empresaId, Guid sucursalId, Guid ordenId, DateTimeOffset ahora, CancellationToken ct) =>
        sql.PrimeroAsync(
            $"SELECT {ColumnasDeOrden} FROM syn_orden o WHERE o.id = @id AND o.empresa_id = @e AND o.sucursal_id = @s",
            Leer, ct, ("@id", ordenId), ("@e", empresaId), ("@s", sucursalId), ("@ahora", ahora));

    private static OrdenDelPortalDto Leer(System.Data.Common.DbDataReader l) => new(
        l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetString(3), JsonElement.Parse(l.GetString(4)), l.GetGuid(5), ComandosSql.Fecha(l, 6), ComandosSql.Fecha(l, 7),
        l.IsDBNull(8) ? null : ComandosSql.Fecha(l, 8), l.IsDBNull(9) ? null : ComandosSql.Fecha(l, 9), l.IsDBNull(10) ? null : l.GetString(10));

    private async Task<Guid?> SucursalDeAsync(string tabla, IReadOnlyCollection<(Guid EmpresaId, Guid SucursalId)> sucursales, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sucursales);
        if (sucursales.Count == 0)
        {
            return null;
        }

        var (filtro, parametros) = Alcance(sucursales);
        parametros.Add(("@id", id));
        var filas = await new ComandosSql(operacion).ListarAsync(
            $"SELECT o.sucursal_id FROM {tabla} o WHERE o.id = @id AND {filtro}", l => l.GetGuid(0), cancelacion, [.. parametros]);
        return filas.Count == 0 ? null : filas[0];
    }

    private static (string Filtro, List<(string, object?)> Parametros) Alcance(IReadOnlyCollection<(Guid EmpresaId, Guid SucursalId)> sucursales)
    {
        var parametros = new List<(string, object?)>();
        var condiciones = new List<string>();
        foreach (var (empresaId, sucursalId) in sucursales.Distinct())
        {
            var i = condiciones.Count.ToString(CultureInfo.InvariantCulture);
            condiciones.Add($"(o.empresa_id = @e{i} AND o.sucursal_id = @s{i})");
            parametros.Add(("@e" + i, empresaId));
            parametros.Add(("@s" + i, sucursalId));
        }

        return ("(" + string.Join(" OR ", condiciones) + ")", parametros);
    }
}

/// <summary>
/// <c>POST /pcs/{id}/suspender|revocar</c> (SPEC-SYN-003 §6; IT-656): la PC debe estar en la copia del central, en la empresa y la sucursal del
/// alcance (si no, 404). Con su fila bloqueada, una orden igual aún pendiente y vigente se devuelve en lugar de emitir otra (D3); si no, se emite con
/// <see cref="EmitirOrden"/> en la misma transacción (bitácora <c>orden</c>/<c>emitir</c>).
/// </summary>
public sealed class OrdenarSobrePc(IConexionOperacion operacion, EmitirOrden emitir, IReloj reloj)
{
    public Task<Resultado<OrdenEmitidaDto>> EjecutarAsync(SesionDelPortal sesion, Guid sucursalId, Guid pcId, string tipo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                var pc = await sql.PrimeroAsync(
                    "SELECT estado FROM syn_dispositivo WHERE id = @d AND empresa_id = @e AND sucursal_id = @s FOR UPDATE",
                    l => l.GetString(0), ct, ("@d", pcId), ("@e", sesion.EmpresaId), ("@s", sucursalId));
                if (pc is null)
                {
                    return Resultado.Fallo<OrdenEmitidaDto>(ErroresSincronizacion.NoExiste("PC"));
                }

                var igual = await sql.ListarAsync(
                    "SELECT id, vence_en FROM syn_orden WHERE empresa_id = @e AND organizacion_id = @o AND sucursal_id = @s AND tipo = @t AND estado = 'pendiente' "
                    + "AND vence_en > @ahora AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.dispositivoId')) = @d ORDER BY creado_en, id LIMIT 1",
                    l => (Id: l.GetGuid(0), VenceEn: ComandosSql.Fecha(l, 1)), ct,
                    ("@e", sesion.EmpresaId), ("@o", sesion.OrganizacionId), ("@s", sucursalId), ("@t", tipo), ("@ahora", reloj.Ahora),
                    ("@d", pcId.ToString("D", CultureInfo.InvariantCulture)));
                return igual.Count == 1
                    ? Resultado.Correcto(new OrdenEmitidaDto(igual[0].Id, sucursalId, tipo, EstadosDeOrden.Pendiente, igual[0].VenceEn))
                    : await emitir.EjecutarAsync(sesion, sucursalId, tipo, pcId, ct);
            },
            cancelacion);
    }
}

/// <summary>
/// <c>DELETE /ordenes/{id}</c> (SPEC-SYN-003 §6; IT-656): no borra la fila, la deja <c>cancelada</c> con bitácora <c>orden</c>/<c>cancelar</c>, solo si
/// está pendiente, vigente y sin entregar (D1: ningún latido la incluyó) y no es <c>suspenderVenta</c> (D2); si no, 409. La fila se bloquea: el
/// latido también la bloquea antes de entregarla, así que no se cancela una orden que va en camino.
/// </summary>
public sealed class CancelarOrden(IConexionOperacion operacion, IReloj reloj)
{
    public Task<Resultado<OrdenDelPortalDto>> EjecutarAsync(SesionDelPortal sesion, Guid sucursalId, Guid ordenId, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                var ahora = reloj.Ahora;
                var filas = await sql.ListarAsync(
                    "SELECT tipo, estado, vence_en, entregada_en IS NOT NULL FROM syn_orden WHERE id = @id AND empresa_id = @e AND organizacion_id = @o AND sucursal_id = @s FOR UPDATE",
                    l => (Tipo: l.GetString(0), Estado: l.GetString(1), VenceEn: ComandosSql.Fecha(l, 2), Entregada: l.GetInt64(3) == 1), ct,
                    ("@id", ordenId), ("@e", sesion.EmpresaId), ("@o", sesion.OrganizacionId), ("@s", sucursalId));
                if (filas.Count == 0)
                {
                    return Resultado.Fallo<OrdenDelPortalDto>(ErroresSincronizacion.NoExiste("Orden"));
                }

                var orden = filas[0];
                if (orden.Tipo == TiposDeOrden.SuspenderVenta || TiposDeOrden.NuncaVence(orden.Tipo) || orden.Estado != EstadosDeOrden.Pendiente || orden.Entregada || orden.VenceEn <= ahora)
                {
                    return Resultado.Fallo<OrdenDelPortalDto>(ErroresSincronizacion.OrdenNoCancelable());
                }

                _ = await sql.EjecutarAsync(
                    "UPDATE syn_orden SET estado = 'cancelada', resuelta_en = @ahora, version = version + 1 WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                    ct, ("@ahora", ahora), ("@id", ordenId), ("@e", sesion.EmpresaId), ("@s", sucursalId));
                await EscritorDeBitacora.EscribirAsync(
                    operacion, EmitirOrden.EntidadDeBitacora, ordenId, "cancelar",
                    EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["estado"] = orden.Estado }),
                    EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["estado"] = EstadosDeOrden.Cancelada, ["tipo"] = orden.Tipo }),
                    sesion.UsuarioId, null, null, ct, sesion.EmpresaId, sucursalId, ahora);
                return Resultado.Correcto((await ConsultarPcsYOrdenes.OrdenAsync(sql, sesion.EmpresaId, sucursalId, ordenId, ahora, ct))!);
            },
            cancelacion);
    }
}
