using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Estados de la emergencia en la sucursal (SPEC-SYN-005 §4). Esta ficha trae solo la venta suspendida (IT-597).</summary>
public static class EstadosDeEmergenciaLocal
{
    public const string VentaSuspendida = "ventaSuspendida";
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
        var cuerpo = JsonElement.Parse(orden.Cuerpo);
        if (!cuerpo.TryGetProperty("emergenciaId", out var e) || !e.TryGetGuid(out var emergenciaId) || emergenciaId == Guid.Empty
            || !cuerpo.TryGetProperty("epoca", out var p) || !p.TryGetInt32(out var epoca) || epoca < 1)
        {
            return new ResultadoDeOrden(EstadosDeOrden.Rechazada, "cuerpo_no_valido");
        }

        var sql = new ComandosSql(operacion);
        var activas = await sql.ListarAsync(
            "SELECT emergencia_id FROM syn_emergencia_local WHERE sucursal_activa = @s AND empresa_id = @e FOR UPDATE",
            l => l.GetGuid(0), cancelacion, ("@s", contexto.SucursalId), ("@e", contexto.EmpresaId));
        Guid? activa = activas.Count > 0 ? activas[0] : null;
        if (activa is not null
            || await sql.ContarAsync(
                "SELECT COUNT(*) FROM syn_emergencia_local WHERE emergencia_id = @m AND sucursal_id = @s AND empresa_id = @e", cancelacion,
                ("@m", emergenciaId), ("@s", contexto.SucursalId), ("@e", contexto.EmpresaId)) > 0)
        {
            return new ResultadoDeOrden(EstadosDeOrden.Ejecutada, activa == emergenciaId || activa is null ? "ya_suspendida" : "ya_suspendida_por_otra");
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
/// La guardia de la venta en la sucursal (ADR-015 punto 1; IT-597): hay una fila activa de <c>syn_emergencia_local</c> de esa empresa y esa
/// sucursal. Lee en la transacción de la operación si hay una.
/// </summary>
public sealed class EmergenciaDeLaSucursalEnSyn(IConexionOperacion operacion) : IEmergenciaDeLaSucursal
{
    public async Task<bool> VentaSuspendidaAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion)
    {
        var resultado = await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await new ComandosSql(operacion).ContarAsync(
                "SELECT COUNT(*) FROM syn_emergencia_local WHERE sucursal_activa = @s AND empresa_id = @e", ct, ("@s", sucursalId), ("@e", empresaId))),
            cancelacion);
        return resultado.Valor > 0;
    }
}
