using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Estados de la emergencia en la sucursal (SPEC-SYN-005 §4). Activas (la venta suspendida): <c>ventaSuspendida</c> y <c>aplicando</c>.</summary>
public static class EstadosDeEmergenciaLocal
{
    public const string VentaSuspendida = "ventaSuspendida";

    /// <summary>La sucursal aplica lo de la época de emergencia (la ficha de los aplicadores). Sigue sin vender.</summary>
    public const string Aplicando = "aplicando";

    /// <summary>La orden <c>reanudarVenta</c> la cerró (IT-683): ya no suspende.</summary>
    public const string Aplicada = "aplicada";
}

/// <summary>Lee el cuerpo <c>{ emergenciaId, epoca }</c> de <c>suspenderVenta</c> y <c>reanudarVenta</c>.</summary>
internal static class CuerpoDeEmergencia
{
    public static (Guid EmergenciaId, int Epoca)? Leer(string texto)
    {
        var cuerpo = JsonElement.Parse(texto);
        return cuerpo.ValueKind == JsonValueKind.Object
            && cuerpo.TryGetProperty("emergenciaId", out var e) && e.TryGetGuid(out var emergenciaId) && emergenciaId != Guid.Empty
            && cuerpo.TryGetProperty("epoca", out var p) && p.TryGetInt32(out var epoca) && epoca >= 1
            ? (emergenciaId, epoca)
            : null;
    }
}

/// <summary>
/// Orden <c>suspenderVenta</c> (SPEC-SYN-005 §5 y §6 paso 4; ADR-015 puntos 1 y 2; IT-597): deja la venta de la sucursal del enlace suspendida con la
/// emergencia que la pidió. Corre en la transacción de <see cref="EjecutarOrdenesDelCentral"/>. Idempotente: la misma emergencia otra vez no cambia
/// nada; con otra emergencia ya activa la venta sigue suspendida (una sola fila activa). Bitácora de la sucursal con quién la pidió.
/// </summary>
public sealed class SuspenderVentaPorOrden(IConexionOperacion operacion, ContextoDeOrdenDelCentral contexto, IReloj reloj, IGeneradorIdentificador identificadores)
    : IOrdenDelCentral
{
    public const string EntidadDeBitacora = "emergencia_local";

    public string Tipo => TiposDeOrden.SuspenderVenta;

    public async Task<ResultadoDeOrden> EjecutarAsync(OrdenDelCentral orden, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(orden);
        if (CuerpoDeEmergencia.Leer(orden.Cuerpo) is not { } leido)
        {
            return new ResultadoDeOrden(EstadosDeOrden.Rechazada, "cuerpo_no_valido");
        }

        var (emergenciaId, epoca) = leido;

        var sql = new ComandosSql(operacion);
        var activas = await sql.ListarAsync(
            "SELECT emergencia_id FROM syn_emergencia_local WHERE sucursal_activa = @s AND empresa_id = @e FOR UPDATE",
            l => l.GetGuid(0), cancelacion, ("@s", contexto.SucursalId), ("@e", contexto.EmpresaId));
        Guid? activa = activas.Count > 0 ? activas[0] : null;
        if (activa is not null)
        {
            return new ResultadoDeOrden(EstadosDeOrden.Ejecutada, activa == emergenciaId ? "ya_suspendida" : "ya_suspendida_por_otra");
        }

        // IT-683: si reanudarVenta de esta emergencia llegó antes (mismo latido, otro orden), su fila ya está aplicada y no se suspende otra vez.
        var propia = await sql.PrimeroAsync(
            "SELECT estado FROM syn_emergencia_local WHERE emergencia_id = @m AND sucursal_id = @s AND empresa_id = @e", l => l.GetString(0), cancelacion,
            ("@m", emergenciaId), ("@s", contexto.SucursalId), ("@e", contexto.EmpresaId));
        if (propia is not null)
        {
            return new ResultadoDeOrden(EstadosDeOrden.Ejecutada, propia == EstadosDeEmergenciaLocal.Aplicada ? "ya_reanudada" : "ya_suspendida");
        }

        var ahora = reloj.Ahora;
        var id = identificadores.Nuevo();
        _ = await sql.EjecutarAsync(
            "INSERT INTO syn_emergencia_local (id, empresa_id, sucursal_id, emergencia_id, epoca, estado, orden_id, solicitada_por, creado_en) "
            + "VALUES (@id, @e, @s, @m, @epoca, 'ventaSuspendida', @orden, @u, @ahora)",
            cancelacion, ("@id", id), ("@e", contexto.EmpresaId), ("@s", contexto.SucursalId), ("@m", emergenciaId), ("@epoca", epoca), ("@orden", orden.Id),
            ("@u", orden.SolicitadaPor), ("@ahora", ahora));
        await EscritorDeBitacora.EscribirAsync(
            operacion, EntidadDeBitacora, id, "suspender_venta", null,
            EscritorDeBitacora.Serializar(new Dictionary<string, object?>
            {
                ["estado"] = EstadosDeEmergenciaLocal.VentaSuspendida,
                ["emergenciaId"] = emergenciaId,
                ["epoca"] = epoca,
                ["ordenId"] = orden.Id,
                ["solicitadaPor"] = orden.SolicitadaPor,
            }),
            null, null, null, cancelacion, contexto.EmpresaId, contexto.SucursalId, ahora);
        return new ResultadoDeOrden(EstadosDeOrden.Ejecutada, null);
    }
}

/// <summary>
/// Orden <c>reanudarVenta</c> (SPEC-SYN-005 §8; ADR-015 punto 9.5; DEC-278; IT-683): el central cerró la conciliación de esa emergencia. Corre en la
/// transacción de <see cref="EjecutarOrdenesDelCentral"/>. La fila de esa emergencia pasa a <c>aplicada</c>; si no existe (la orden de suspender no ha
/// llegado o llega en el mismo latido después), se inserta ya <c>aplicada</c>: un <c>suspenderVenta</c> tardío de la misma emergencia no suspende.
/// Con otra emergencia activa la venta sigue suspendida. Idempotente. Bitácora de la sucursal con quién la pidió.
/// </summary>
public sealed class ReanudarVentaPorOrden(IConexionOperacion operacion, ContextoDeOrdenDelCentral contexto, IReloj reloj, IGeneradorIdentificador identificadores)
    : IOrdenDelCentral
{
    public string Tipo => TiposDeOrden.ReanudarVenta;

    public async Task<ResultadoDeOrden> EjecutarAsync(OrdenDelCentral orden, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(orden);
        if (CuerpoDeEmergencia.Leer(orden.Cuerpo) is not { } leido)
        {
            return new ResultadoDeOrden(EstadosDeOrden.Rechazada, "cuerpo_no_valido");
        }

        var (emergenciaId, epoca) = leido;

        var sql = new ComandosSql(operacion);
        // Mismo orden de bloqueo que suspenderVenta: la fila activa de la sucursal, después la de esta emergencia.
        var activas = await sql.ListarAsync(
            "SELECT emergencia_id FROM syn_emergencia_local WHERE sucursal_activa = @s AND empresa_id = @e FOR UPDATE",
            l => l.GetGuid(0), cancelacion, ("@s", contexto.SucursalId), ("@e", contexto.EmpresaId));
        // Sin fila, el valor por omisión de la tupla: Estado nulo.
        var filas = await sql.ListarAsync(
            "SELECT id, estado FROM syn_emergencia_local WHERE emergencia_id = @m AND sucursal_id = @s AND empresa_id = @e FOR UPDATE",
            l => (Id: l.GetGuid(0), Estado: (string?)l.GetString(1)), cancelacion, ("@m", emergenciaId), ("@s", contexto.SucursalId), ("@e", contexto.EmpresaId));
        var propia = filas.Count > 0 ? filas[0] : default;
        if (propia.Estado == EstadosDeEmergenciaLocal.Aplicada)
        {
            return new ResultadoDeOrden(EstadosDeOrden.Ejecutada, "ya_reanudada");
        }

        var ahora = reloj.Ahora;
        Guid id;
        string? anterior = null;
        if (propia.Estado is null)
        {
            id = identificadores.Nuevo();
            _ = await sql.EjecutarAsync(
                "INSERT INTO syn_emergencia_local (id, empresa_id, sucursal_id, emergencia_id, epoca, estado, orden_id, solicitada_por, creado_en) "
                + "VALUES (@id, @e, @s, @m, @epoca, 'aplicada', @orden, @u, @ahora)",
                cancelacion, ("@id", id), ("@e", contexto.EmpresaId), ("@s", contexto.SucursalId), ("@m", emergenciaId), ("@epoca", epoca), ("@orden", orden.Id),
                ("@u", orden.SolicitadaPor), ("@ahora", ahora));
        }
        else
        {
            id = propia.Id;
            anterior = propia.Estado;
            _ = await sql.EjecutarAsync(
                "UPDATE syn_emergencia_local SET estado = 'aplicada', version = version + 1 WHERE id = @id AND sucursal_id = @s AND empresa_id = @e",
                cancelacion, ("@id", id), ("@s", contexto.SucursalId), ("@e", contexto.EmpresaId));
        }

        var otra = activas.Any(a => a != emergenciaId);
        await EscritorDeBitacora.EscribirAsync(
            operacion, SuspenderVentaPorOrden.EntidadDeBitacora, id, "reanudar_venta",
            anterior is null ? null : EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["estado"] = anterior }),
            EscritorDeBitacora.Serializar(new Dictionary<string, object?>
            {
                ["estado"] = EstadosDeEmergenciaLocal.Aplicada,
                ["emergenciaId"] = emergenciaId,
                ["epoca"] = epoca,
                ["ordenId"] = orden.Id,
                ["solicitadaPor"] = orden.SolicitadaPor,
                ["sigueSuspendidaPorOtra"] = otra,
            }),
            null, null, null, cancelacion, contexto.EmpresaId, contexto.SucursalId, ahora);
        return new ResultadoDeOrden(EstadosDeOrden.Ejecutada, otra ? "sigue_suspendida_por_otra" : null);
    }
}

/// <summary>
/// La guardia de la venta en la sucursal (ADR-015 punto 1; IT-597): hay una fila activa (<c>ventaSuspendida</c> o <c>aplicando</c>) de
/// <c>syn_emergencia_local</c> de esa empresa y esa sucursal. Lee en la transacción de la operación si hay una.
/// </summary>
public sealed class EmergenciaDeLaSucursalEnSyn(IConexionOperacion operacion) : IEmergenciaDeLaSucursal
{
    public async Task<bool> SuspendidaAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion)
    {
        var resultado = await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await new ComandosSql(operacion).ContarAsync(
                "SELECT COUNT(*) FROM syn_emergencia_local WHERE sucursal_activa = @s AND empresa_id = @e", ct, ("@s", sucursalId), ("@e", empresaId))),
            cancelacion);
        return resultado.Valor > 0;
    }
}
