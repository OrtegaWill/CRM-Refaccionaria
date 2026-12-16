using System.Globalization;
using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Una PC de la copia del central (SPEC-SYN-003 §6, fila PCs). Nunca lleva la clave pública ni otro secreto.</summary>
public sealed record PcDelPortalDto(Guid Id, Guid SucursalId, string Nombre, string Tipo, string Estado, DateTimeOffset? ActivadaEn);

/// <summary>
/// Una orden vista desde el portal (SPEC-SYN-003 §6, fila Órdenes). <c>Estado</c> dice <c>vencida</c> si sigue pendiente con su hora pasada. <c>Cuerpo</c>
/// trae solo <see cref="ConsultarPcsYOrdenes.CamposVisibles"/> (IT-691): nunca el <c>resumen</c> del código ni otra cosa que se agregue después.
/// </summary>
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

    /// <summary>Lo único del cuerpo de una orden que sale al portal (IT-691; SPEC-SYN-002 §10).</summary>
    public static IReadOnlyList<string> CamposVisibles { get; } = ["dispositivoId", "nombre", "tipo", "cajaId"];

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
        l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetString(3), Visible(l.GetString(4)), l.GetGuid(5), ComandosSql.Fecha(l, 6), ComandosSql.Fecha(l, 7),
        l.IsDBNull(8) ? null : ComandosSql.Fecha(l, 8), l.IsDBNull(9) ? null : ComandosSql.Fecha(l, 9), l.IsDBNull(10) ? null : l.GetString(10));

    /// <summary>El cuerpo con solo los campos visibles, por lista blanca (lo que no está en ella no sale).</summary>
    private static JsonElement Visible(string cuerpo)
    {
        var leido = JsonElement.Parse(cuerpo);
        var visible = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (leido.ValueKind == JsonValueKind.Object)
        {
            foreach (var campo in leido.EnumerateObject().Where(c => CamposVisibles.Contains(c.Name, StringComparer.Ordinal)))
            {
                visible[campo.Name] = campo.Value;
            }
        }

        return JsonSerializer.SerializeToElement(visible);
    }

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

/// <summary>Qué hacer con las órdenes pendientes de la misma PC al pedir otra (IT-691; SPEC-SYN-002 §10, SPEC-SYN-003 §6).</summary>
public enum PoliticaDeOrden
{
    /// <summary>Suspender, revocar, reactivar: si la última pendiente vigente de esa PC (de cualquier tipo) es del mismo tipo, se devuelve esa; si no, otra.</summary>
    Reutilizar,

    /// <summary>Renombrar, reasignar: se cancelan (bitácora <c>cancelar</c>) las del mismo tipo y PC pendientes, vigentes y sin entregar, y se emite otra.</summary>
    Reemplazar,
}

/// <summary>La PC en la copia del central, tal como la ve la comprobación previa (la sucursal tiene la última palabra).</summary>
public sealed record PcDeLaCopia(Guid Id, Guid SucursalId, string Nombre, string Tipo, string Estado);

/// <summary>
/// Lo que se pide sobre una PC: tipo de la lista (<see cref="TiposDeOrden"/>), cuerpo objeto con <c>dispositivoId</c> (<see cref="Cuerpo"/> nulo =
/// <c>{ dispositivoId }</c>), política, comprobación previa sobre la copia (corre en la transacción con la PC bloqueada; un error la rechaza sin emitir) y
/// vigencia (nula = la de las opciones).
/// </summary>
public sealed record PeticionDeOrdenSobrePc(
    Guid PcId, string Tipo, PoliticaDeOrden Politica, object? Cuerpo = null, Func<PcDeLaCopia, CancellationToken, Task<ErrorRegla?>>? Comprobar = null,
    TimeSpan? Vigencia = null);

/// <summary>
/// <c>POST /pcs/{id}/suspender|revocar|reactivar|…</c> (SPEC-SYN-003 §6; IT-656, IT-691): la PC debe estar en la copia del central, en la empresa y la
/// sucursal del alcance (si no, 404). Con su fila bloqueada: comprobación previa, política (<see cref="PoliticaDeOrden"/>) y, si toca, emisión con
/// <see cref="EmitirOrden"/> en la misma transacción (bitácora <c>orden</c>/<c>emitir</c>).
/// </summary>
public sealed class OrdenarSobrePc(IConexionOperacion operacion, EmitirOrden emitir, IReloj reloj)
{
    /// <summary>La de siempre (suspender y revocar): política <see cref="PoliticaDeOrden.Reutilizar"/>, sin comprobación previa.</summary>
    public Task<Resultado<OrdenEmitidaDto>> EjecutarAsync(SesionDelPortal sesion, Guid sucursalId, Guid pcId, string tipo, CancellationToken cancelacion) =>
        EjecutarAsync(sesion, sucursalId, new PeticionDeOrdenSobrePc(pcId, tipo, PoliticaDeOrden.Reutilizar), cancelacion);

    public Task<Resultado<OrdenEmitidaDto>> EjecutarAsync(SesionDelPortal sesion, Guid sucursalId, PeticionDeOrdenSobrePc peticion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(peticion);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                var pc = await sql.PrimeroAsync(
                    "SELECT id, sucursal_id, nombre, tipo, estado FROM syn_dispositivo WHERE id = @d AND empresa_id = @e AND sucursal_id = @s FOR UPDATE",
                    l => new PcDeLaCopia(l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetString(3), l.GetString(4)), ct,
                    ("@d", peticion.PcId), ("@e", sesion.EmpresaId), ("@s", sucursalId));
                if (pc is null)
                {
                    return Resultado.Fallo<OrdenEmitidaDto>(ErroresSincronizacion.NoExiste("PC"));
                }

                if (peticion.Comprobar is not null && await peticion.Comprobar(pc, ct) is { } rechazo)
                {
                    return Resultado.Fallo<OrdenEmitidaDto>(rechazo);
                }

                var ahora = reloj.Ahora;
                var deLaPc = ("@d", (object?)peticion.PcId.ToString("D", CultureInfo.InvariantCulture));
                if (peticion.Politica == PoliticaDeOrden.Reutilizar)
                {
                    // Solo la ÚLTIMA pendiente vigente de la PC, de cualquier tipo: suspender, reactivar y volver a suspender son tres órdenes.
                    var ultima = await sql.ListarAsync(
                        "SELECT id, tipo, vence_en FROM syn_orden WHERE empresa_id = @e AND organizacion_id = @o AND sucursal_id = @s AND estado = 'pendiente' "
                        + "AND vence_en > @ahora AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.dispositivoId')) = @d ORDER BY creado_en DESC, id DESC LIMIT 1",
                        l => (Id: l.GetGuid(0), Tipo: l.GetString(1), VenceEn: ComandosSql.Fecha(l, 2)), ct,
                        ("@e", sesion.EmpresaId), ("@o", sesion.OrganizacionId), ("@s", sucursalId), ("@ahora", ahora), deLaPc);
                    if (ultima.Count == 1 && ultima[0].Tipo == peticion.Tipo)
                    {
                        return Resultado.Correcto(new OrdenEmitidaDto(ultima[0].Id, sucursalId, peticion.Tipo, EstadosDeOrden.Pendiente, ultima[0].VenceEn));
                    }
                }
                else
                {
                    var anteriores = await sql.ListarAsync(
                        "SELECT id FROM syn_orden WHERE empresa_id = @e AND organizacion_id = @o AND sucursal_id = @s AND tipo = @t AND estado = 'pendiente' "
                        + "AND entregada_en IS NULL AND vence_en > @ahora AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.dispositivoId')) = @d ORDER BY creado_en, id FOR UPDATE",
                        l => l.GetGuid(0), ct, ("@e", sesion.EmpresaId), ("@o", sesion.OrganizacionId), ("@s", sucursalId), ("@t", peticion.Tipo), ("@ahora", ahora), deLaPc);
                    foreach (var anterior in anteriores)
                    {
                        await CancelarOrden.CancelarAsync(sql, operacion, sesion, sucursalId, anterior, peticion.Tipo, ahora, ct);
                    }
                }

                return peticion.Cuerpo is null
                    ? await emitir.EjecutarAsync(sesion, sucursalId, peticion.Tipo, new { dispositivoId = peticion.PcId }, peticion.Vigencia, ct)
                    : await emitir.EjecutarAsync(sesion, sucursalId, peticion.Tipo, peticion.Cuerpo, peticion.Vigencia, ct);
            },
            cancelacion);
    }

    /// <summary>Deja <c>cancelada</c> una orden pendiente ya bloqueada, sin <c>resumen</c> en el cuerpo, con bitácora <c>orden</c>/<c>cancelar</c>.</summary>
    internal static async Task CancelarAsync(
        ComandosSql sql, IConexionOperacion operacion, SesionDelPortal sesion, Guid sucursalId, Guid ordenId, string tipo, DateTimeOffset ahora, CancellationToken ct)
    {
        _ = await sql.EjecutarAsync(
            "UPDATE syn_orden SET estado = 'cancelada', resuelta_en = @ahora, cuerpo = " + CuerpoDeOrden.SinResumen + ", version = version + 1 "
            + "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
            ct, ("@ahora", ahora), ("@id", ordenId), ("@e", sesion.EmpresaId), ("@s", sucursalId));
        await EscritorDeBitacora.EscribirAsync(
            operacion, EmitirOrden.EntidadDeBitacora, ordenId, "cancelar",
            EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["estado"] = EstadosDeOrden.Pendiente }),
            EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["estado"] = EstadosDeOrden.Cancelada, ["tipo"] = tipo }),
            sesion.UsuarioId, null, null, ct, sesion.EmpresaId, sucursalId, ahora);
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

                await CancelarAsync(sql, operacion, sesion, sucursalId, ordenId, orden.Tipo, ahora, ct);
                return Resultado.Correcto((await ConsultarPcsYOrdenes.OrdenAsync(sql, sesion.EmpresaId, sucursalId, ordenId, ahora, ct))!);
            },
            cancelacion);
    }

    /// <summary>Deja <c>cancelada</c> una orden pendiente ya bloqueada, sin <c>resumen</c> en el cuerpo, con bitácora <c>orden</c>/<c>cancelar</c>.</summary>
    internal static async Task CancelarAsync(
        ComandosSql sql, IConexionOperacion operacion, SesionDelPortal sesion, Guid sucursalId, Guid ordenId, string tipo, DateTimeOffset ahora, CancellationToken ct)
    {
        _ = await sql.EjecutarAsync(
            "UPDATE syn_orden SET estado = 'cancelada', resuelta_en = @ahora, cuerpo = " + CuerpoDeOrden.SinResumen + ", version = version + 1 "
            + "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
            ct, ("@ahora", ahora), ("@id", ordenId), ("@e", sesion.EmpresaId), ("@s", sucursalId));
        await EscritorDeBitacora.EscribirAsync(
            operacion, EmitirOrden.EntidadDeBitacora, ordenId, "cancelar",
            EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["estado"] = EstadosDeOrden.Pendiente }),
            EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["estado"] = EstadosDeOrden.Cancelada, ["tipo"] = tipo }),
            sesion.UsuarioId, null, null, ct, sesion.EmpresaId, sucursalId, ahora);
    }
}
