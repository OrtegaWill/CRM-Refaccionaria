using System.Text.Json;
using Plataforma.Caja.Contratos;
using Plataforma.Caja.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Caja.Aplicacion.Sincronizacion;

/// <summary>
/// Orden <c>reasignarPc</c> del portal (SPEC-SYN-002 §10, SPEC-SYN-003 §6; IT-694): pasa una PC a otra caja de la sucursal o la quita de la suya
/// (<c>cajaId</c> nulo). Corre en la transacción de la orden que abre SYN; POS no ve SYN, así que el tipo es literal y la empresa y la sucursal salen de
/// la orden (las del enlace). PC no activa: <c>syn.dispositivo.transicion_invalida</c>. Bloquea la caja actual de la PC y la destino (por id) y comprueba,
/// antes de escribir nada, las reglas de <see cref="ReglasDeReasignacion"/>. Quita primero y asigna después (llave única de la PC); bitácora
/// <c>pos_caja</c> y evento <c>pos.caja.actualizada</c> por caja cambiada. La misma caja: ejecutada sin cambios. Sin usuario de la sucursal: quien la
/// pidió es del portal y va en la bitácora como <c>solicitadaPor</c>.
/// </summary>
public sealed class ReasignarPcPorOrden(IConexionOperacion operacion, ComandosSql sql, IDispositivoDeLaSucursal dispositivos, RegistroDeCambios registro, IReloj reloj)
    : IOrdenDelCentral
{
    /// <summary>El tipo de la orden, literal: POS no referencia SYN.</summary>
    public const string TipoDeOrden = "reasignarPc";

    private const string Ejecutada = "ejecutada";
    private const string Rechazada = "rechazada";

    public string Tipo => TipoDeOrden;

    public async Task<ResultadoDeOrden> EjecutarAsync(OrdenDelCentral orden, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(orden);
        if (!Leer(orden.Cuerpo, out var pcId, out var cajaId))
        {
            return new ResultadoDeOrden(Rechazada, "cuerpo_no_valido");
        }

        var (e, s) = (orden.EmpresaId, orden.SucursalId);
        if (!await dispositivos.EsActivoDeLaSucursalAsync(e, s, pcId, cancelacion))
        {
            return new ResultadoDeOrden(Rechazada, ErroresCaja.CodigoPcNoActiva);
        }

        // Las dos cajas, bloqueadas en orden de id (la apertura de turno también bloquea la caja); los turnos, después y con bloqueo compartido.
        var bloqueadas = await sql.ListarAsync(
            "SELECT " + ReglasDeReasignacion.Columnas + " " + ReglasDeReasignacion.Filtro + " FOR UPDATE", ReglasDeReasignacion.Leer, cancelacion,
            ("@e", e), ("@s", s), ("@pc", pcId), ("@c", cajaId));
        var cajas = await ReglasDeReasignacion.ConTurnoAsync(sql, e, s, bloqueadas, true, cancelacion);
        var (actual, destino, error) = ReglasDeReasignacion.Evaluar(pcId, cajaId, cajas);
        if (error is not null)
        {
            return new ResultadoDeOrden(Rechazada, error.Codigo);
        }

        if (actual?.Id == destino?.Id)
        {
            return new ResultadoDeOrden(Ejecutada, null);
        }

        var ahora = Utiles.Truncar(reloj.Ahora);

        // Primero se quita y después se asigna: al revés, la llave única uq_pos_caja_sucursal_id_pc_id vería la PC en dos cajas.
        if (actual is not null)
        {
            await CambiarAsync(orden, actual, null, ahora, cancelacion);
        }

        if (destino is not null)
        {
            await CambiarAsync(orden, destino, pcId, ahora, cancelacion);
        }

        return new ResultadoDeOrden(Ejecutada, null);
    }

    private async Task CambiarAsync(OrdenDelCentral orden, CajaParaReasignar caja, Guid? pc, DateTimeOffset ahora, CancellationToken ct)
    {
        var (e, s) = (orden.EmpresaId, orden.SucursalId);
        _ = await sql.EjecutarAsync(
            "UPDATE pos_caja SET pc_id = @pc, actualizado_en = @ahora, actualizado_por = NULL, version = version + 1 WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
            ct, ("@pc", pc), ("@ahora", ahora), ("@id", caja.Id), ("@e", e), ("@s", s));
        var nueva = caja with { PcId = pc, Version = caja.Version + 1 };
        await EscritorDeBitacora.EscribirAsync(
            operacion, "pos_caja", caja.Id, "actualizar",
            EscritorDeBitacora.Serializar(Valores(caja)),
            EscritorDeBitacora.Serializar(new Dictionary<string, object?>(Valores(nueva)) { ["ordenId"] = orden.Id, ["solicitadaPor"] = orden.SolicitadaPor }),
            null, null, null, ct, e, s, ahora);
        await registro.EventoAsync(
            new Actor(e, s, Guid.Empty, null), EventosDeCaja.CajaActualizada,
            new { cajaId = nueva.Id, clave = nueva.Clave, nombre = nueva.Nombre, dispositivoId = nueva.PcId, activa = nueva.Activa, version = nueva.Version, creadoEn = nueva.CreadoEn },
            ct);
    }

    private static Dictionary<string, object?> Valores(CajaParaReasignar c) =>
        new() { ["clave"] = c.Clave, ["nombre"] = c.Nombre, ["dispositivoId"] = c.PcId, ["activa"] = c.Activa };

    /// <summary><c>{ dispositivoId, cajaId }</c>: la PC obligatoria y la caja presente, como identificador o <c>null</c> (quitar).</summary>
    private static bool Leer(string cuerpo, out Guid pcId, out Guid? cajaId)
    {
        pcId = Guid.Empty;
        cajaId = null;
        JsonElement leido;
        try
        {
            leido = JsonElement.Parse(cuerpo);
        }
        catch (JsonException)
        {
            return false;
        }

        if (leido.ValueKind != JsonValueKind.Object || !leido.TryGetProperty("dispositivoId", out var d) || d.ValueKind != JsonValueKind.String || !d.TryGetGuid(out pcId)
            || !leido.TryGetProperty("cajaId", out var c))
        {
            return false;
        }

        if (c.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (c.ValueKind != JsonValueKind.String || !c.TryGetGuid(out var caja))
        {
            return false;
        }

        cajaId = caja;
        return true;
    }
}
