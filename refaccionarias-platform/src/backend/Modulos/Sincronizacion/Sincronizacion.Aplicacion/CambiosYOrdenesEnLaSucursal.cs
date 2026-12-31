using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Resultado de una vuelta de cambios o de órdenes en la sucursal, para el registro y las pruebas.</summary>
public enum VueltaDeCambios
{
    SinEnlace,
    Ocupada,
    AlDia,
    Aplicados,
    Detenida,
    Falla,
}

/// <summary>Lo del latido de la sucursal que toca a cambios y órdenes: guarda si hay cambios y las órdenes recibidas (una sola vez cada una).</summary>
internal static class CambiosYOrdenesParaElLatido
{
    public static async Task GuardarAsync(ComandosSql sql, EnlaceVigente enlace, JsonElement respuesta, DateTimeOffset ahora, CancellationToken ct)
    {
        var hay = respuesta.TryGetProperty("hayCambios", out var h) && h.ValueKind == JsonValueKind.True;
        _ = await sql.EjecutarAsync("UPDATE syn_enlace SET hay_cambios = @h WHERE id = @id", ct, ("@h", hay ? 1 : 0), ("@id", enlace.Id));
        if (!respuesta.TryGetProperty("ordenes", out var ordenes) || ordenes.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var orden in ordenes.EnumerateArray())
        {
            if (!orden.TryGetProperty("id", out var id) || !id.TryGetGuid(out var ordenId) || !orden.TryGetProperty("tipo", out var tipo) || tipo.GetString() is not { Length: > 0 and <= 100 } texto
                || !orden.TryGetProperty("venceEn", out var vence) || !vence.TryGetDateTimeOffset(out var venceEn))
            {
                continue;
            }

            var cuerpo = orden.TryGetProperty("cuerpo", out var c) && c.ValueKind == JsonValueKind.Object ? c.GetRawText() : "{}";
            Guid? solicitada = orden.TryGetProperty("solicitadaPor", out var s) && s.TryGetGuid(out var u) ? u : null;

            // IT-691: la hora de emisión del central ordena la ejecución (SPEC-SYN-002 §10); un central anterior no la manda y queda nula.
            DateTime? emitida = orden.TryGetProperty("emitidaEn", out var em) && em.TryGetDateTimeOffset(out var emitidaEn) ? emitidaEn.UtcDateTime : null;
            _ = await sql.EjecutarAsync(
                "INSERT IGNORE INTO syn_orden_recibida (id, empresa_id, sucursal_id, tipo, cuerpo, solicitada_por, vence_en, emitida_en, estado, recibida_en) "
                + "VALUES (@id, @e, @s, @t, @c, @u, @vence, @emitida, 'pendiente', @ahora)",
                ct, ("@id", ordenId), ("@e", enlace.EmpresaId), ("@s", enlace.SucursalId), ("@t", texto), ("@c", cuerpo), ("@u", solicitada), ("@vence", venceEn.UtcDateTime),
                ("@emitida", emitida), ("@ahora", ahora));
        }
    }
}

/// <summary>
/// Baja y aplica los cambios del central (SPEC-SYN-002 §8.8; IT-584). Una vuelta a la vez por sucursal (candado). Pide <c>GET /cambios?desde=cursor</c>
/// y aplica cada cambio, en orden, con el <see cref="IAplicadorDeCambio"/> de su tipo y versión, en UNA transacción con el avance del cursor: si el
/// aplicador no devuelve <c>Aplicado</c>, lanza o no existe, nada se guarda, el cursor no avanza y el motivo queda en <c>syn_enlace.cambios_detenidos</c>
/// con bitácora (D2: nunca se salta). Un cambio de otra empresa o sucursal, o fuera de orden, también detiene. Se reintenta en cada vuelta. Pide la
/// página siguiente mientras la respuesta traiga <c>siguiente</c>; solo con <c>siguiente</c> nulo apaga <c>hay_cambios</c> (IT-625).
/// </summary>
public sealed class BajarCambios(
    LlamadasDelEnlace llamadas, IEnumerable<IAplicadorDeCambio> aplicadores, ICandadoPorClave candado, AplicacionEnCurso aplicacion, IOptions<OpcionesDeCambiosYOrdenes> opciones)
{
    public const string Candado = "syn.cambios";

    public const string AccionDetenidos = "cambios_detenidos";

    private sealed record Cambio(SobreDeCambio Sobre);

    public async Task<VueltaDeCambios> EjecutarAsync(CancellationToken cancelacion)
    {
        if (await llamadas.LeerAsync(cancelacion) is not { Estado: "enlazado" } enlace)
        {
            return VueltaDeCambios.SinEnlace;
        }

        return await candado.EnExclusivaAsync(Candado, enlace.SucursalId.ToString(), ct => VueltaAsync(enlace, ct), VueltaDeCambios.Ocupada, cancelacion);
    }

    private async Task<VueltaDeCambios> VueltaAsync(EnlaceVigente enlace, CancellationToken cancelacion)
    {
        var sql = new ComandosSql(llamadas.Operacion);
        var (cursor, hay, detenidos) = (await llamadas.Operacion.EjecutarAsync(
            async ct => Resultado.Correcto((await sql.ListarAsync(
                "SELECT COALESCE(cursor_cambios, 0), hay_cambios, cambios_detenidos FROM syn_enlace WHERE id = @id",
                l => (Cursor: l.GetInt64(0), Hay: l.GetInt32(1) == 1, Detenidos: ComandosSql.TextoONulo(l, 2)), ct, ("@id", enlace.Id)))[0]),
            cancelacion)).Valor;
        if (!hay && detenidos is null)
        {
            return VueltaDeCambios.AlDia;
        }

        var limite = opciones.Value.CambiosPorPagina;
        var aplicados = 0;
        try
        {
            while (true)
            {
                var respuesta = await llamadas.LlamarAsync(
                    enlace, "cambios?desde=" + cursor.ToString(CultureInfo.InvariantCulture) + "&limite=" + limite.ToString(CultureInfo.InvariantCulture), "{}", cancelacion, "GET");
                if (respuesta is null || (respuesta.Estado == 403 && await llamadas.AnotarEstadoAsync(enlace, respuesta.Codigo, cancelacion)))
                {
                    return VueltaDeCambios.Falla;
                }

                if (respuesta.Estado != 200)
                {
                    await llamadas.FallaAsync(enlace, respuesta.Estado is 429 or 503 ? respuesta.ReintentarTras : null, cancelacion);
                    return VueltaDeCambios.Falla;
                }

                // IT-625: se sigue `siguiente`, no el tamaño de la página (el central la corta por bytes, IT-617). Sin la propiedad, falla (D2).
                var pagina = JsonElement.Parse(respuesta.Cuerpo);
                var cambios = pagina.GetProperty("cambios").EnumerateArray().Select(Leer).ToList();
                var siguiente = pagina.GetProperty("siguiente");
                var antes = cursor;
                foreach (var cambio in cambios)
                {
                    if (await AplicarAsync(enlace, cursor, cambio.Sobre, cancelacion) is { } motivo)
                    {
                        await DetenerAsync(enlace, cambio.Sobre, motivo, cancelacion);
                        return VueltaDeCambios.Detenida;
                    }

                    cursor = cambio.Sobre.Cursor;
                    aplicados++;
                }

                if (siguiente.ValueKind == JsonValueKind.Null)
                {
                    await llamadas.Operacion.EjecutarAsync(
                        async ct =>
                        {
                            _ = await sql.EjecutarAsync("UPDATE syn_enlace SET hay_cambios = 0, cambios_detenidos = NULL WHERE id = @id", ct, ("@id", enlace.Id));
                            return Resultado.Correcto();
                        },
                        cancelacion);
                    return aplicados > 0 ? VueltaDeCambios.Aplicados : VueltaDeCambios.AlDia;
                }

                // Hay más, pero la página no avanzó el cursor (vacía) o `siguiente` no es un número: falla de la vuelta, nunca un ciclo sin fin (D3).
                if (siguiente.ValueKind != JsonValueKind.Number || cambios.Count == 0 || cursor == antes)
                {
                    await llamadas.FallaAsync(enlace, null, cancelacion);
                    return VueltaDeCambios.Falla;
                }

                // La página siguiente se pide desde el cursor local, lo que de verdad se aplicó (D1).
            }
        }
        catch (Exception ex) when (ex is CentralNoDisponibleException or TaskCanceledException or JsonException or KeyNotFoundException or FormatException)
        {
            await llamadas.FallaAsync(enlace, null, cancelacion);
            return VueltaDeCambios.Falla;
        }
    }

    private static Cambio Leer(JsonElement c) => new(new SobreDeCambio(
        c.GetProperty("id").GetGuid(), c.GetProperty("tipo").GetString()!, c.GetProperty("version").GetInt32(), c.GetProperty("organizacionId").GetGuid(),
        c.GetProperty("empresaId").GetGuid(), c.GetProperty("sucursalId").GetGuid(), c.GetProperty("cursor").GetInt64(), c.GetProperty("ocurrio").GetDateTimeOffset(),
        c.GetProperty("datos").GetRawText()));

    /// <summary>Aplica un cambio y avanza el cursor en la misma transacción. Devuelve el motivo si no se aplicó (nada quedó guardado).</summary>
    private async Task<string?> AplicarAsync(EnlaceVigente enlace, long cursor, SobreDeCambio cambio, CancellationToken cancelacion)
    {
        if (cambio.EmpresaId != enlace.EmpresaId || cambio.SucursalId != enlace.SucursalId || cambio.OrganizacionId != enlace.OrganizacionId)
        {
            return "identidad_distinta";
        }

        if (cambio.Cursor != cursor + 1)
        {
            return "fuera_de_orden";
        }

        var aplicador = aplicadores.FirstOrDefault(a => a.Tipos.Contains(cambio.Tipo, StringComparer.Ordinal) && a.Versiones.Contains(cambio.Version));
        if (aplicador is null)
        {
            return "sin_aplicador";
        }

        string? motivo = null;
        try
        {
            aplicacion.Activa = true;
            var resultado = await llamadas.Operacion.EjecutarAsync(
                async ct =>
                {
                    var aplicado = await aplicador.AplicarAsync(cambio, ct);
                    if (aplicado.Tipo != TipoDeAplicacion.Aplicado)
                    {
                        motivo = aplicado.Tipo switch
                        {
                            TipoDeAplicacion.Falta => "falta:" + aplicado.Referencia?.Tipo,
                            TipoDeAplicacion.OtraEmpresa => "otra_empresa:" + aplicado.Referencia?.Tipo,
                            _ => "error:" + aplicado.Detalle,
                        };
                        return Resultado.Fallo(ErroresSincronizacion.OperacionDetenida());
                    }

                    // El cursor avanza solo desde el que se leyó: dos vueltas a la vez no aplican lo mismo dos veces.
                    var movido = await new ComandosSql(llamadas.Operacion).EjecutarAsync(
                        "UPDATE syn_enlace SET cursor_cambios = @c, cambios_detenidos = NULL WHERE id = @id AND COALESCE(cursor_cambios, 0) = @antes",
                        ct, ("@c", cambio.Cursor), ("@id", enlace.Id), ("@antes", cursor));
                    if (movido != 1)
                    {
                        motivo = "cursor_movido";
                        return Resultado.Fallo(ErroresSincronizacion.OperacionDetenida());
                    }

                    return Resultado.Correcto();
                },
                cancelacion);
            return resultado.EsCorrecto ? null : motivo ?? "error";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return "error:" + ex.GetType().Name;
        }
        finally
        {
            aplicacion.Activa = false;
        }
    }

    private Task<Resultado> DetenerAsync(EnlaceVigente enlace, SobreDeCambio cambio, string motivo, CancellationToken cancelacion)
    {
        var texto = (motivo + " " + cambio.Tipo + " v" + cambio.Version.ToString(CultureInfo.InvariantCulture) + " cursor " + cambio.Cursor.ToString(CultureInfo.InvariantCulture)).Trim();
        texto = texto.Length > 500 ? texto[..500] : texto;
        return llamadas.Operacion.EjecutarAsync(
            async ct =>
            {
                var ahora = llamadas.Reloj.Ahora;
                var cambiado = await new ComandosSql(llamadas.Operacion).EjecutarAsync(
                    "UPDATE syn_enlace SET cambios_detenidos = @m, actualizado_en = @ahora WHERE id = @id AND (cambios_detenidos IS NULL OR cambios_detenidos <> @m)",
                    ct, ("@m", texto), ("@ahora", ahora), ("@id", enlace.Id));
                if (cambiado == 1)
                {
                    await EscritorDeBitacora.EscribirAsync(
                        llamadas.Operacion, LlamadasDelEnlace.Bitacora, enlace.Id, AccionDetenidos, null,
                        EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["motivo"] = motivo, ["cambioId"] = cambio.Id, ["tipo"] = cambio.Tipo, ["cursor"] = cambio.Cursor }),
                        null, null, null, ct, enlace.EmpresaId, enlace.SucursalId, ahora);
                }

                return Resultado.Correcto();
            },
            cancelacion);
    }
}

/// <summary>La organización, la empresa y la sucursal del enlace, para las órdenes de SYN que se ejecutan en esta vuelta (también van en <see cref="OrdenDelCentral"/>).</summary>
public sealed class ContextoDeOrdenDelCentral
{
    public Guid OrganizacionId { get; set; }

    public Guid EmpresaId { get; set; }

    public Guid SucursalId { get; set; }
}

/// <summary>
/// Ejecuta en la sucursal las órdenes que llegaron en el latido (SPEC-SYN-002 §7.2 y §10; IT-584). Cada una en su transacción, con su fila
/// bloqueada: vencida (por la hora de la sucursal) no se ejecuta; fuera de la lista cerrada (<see cref="TiposDeOrden"/>) o sin quien la ejecute, se
/// rechaza sin tocar nada, aunque haya un <see cref="IOrdenDelCentral"/> de ese tipo. Bitácora de la sucursal con quién la pidió. Después contesta
/// <c>POST /ordenes/{id}/resultado</c>; la que no se pudo informar se informa en la siguiente vuelta.
/// </summary>
public sealed class EjecutarOrdenesDelCentral(
    LlamadasDelEnlace llamadas, IEnumerable<IOrdenDelCentral> ordenes, ContextoDeOrdenDelCentral contexto, ICandadoPorClave candado)
{
    public const string Candado = "syn.orden";

    public const string EntidadDeBitacora = "orden_central";

    private sealed record Recibida(Guid Id, string Tipo, string Cuerpo, Guid? SolicitadaPor, DateTimeOffset VenceEn, string Estado);

    private sealed record PorInformar(Guid Id, string Estado, string? Detalle);

    public async Task<VueltaDeCambios> EjecutarAsync(CancellationToken cancelacion)
    {
        if (await llamadas.LeerAsync(cancelacion) is not { Estado: "enlazado" } enlace)
        {
            return VueltaDeCambios.SinEnlace;
        }

        return await candado.EnExclusivaAsync(Candado, enlace.SucursalId.ToString(), ct => VueltaAsync(enlace, ct), VueltaDeCambios.Ocupada, cancelacion);
    }

    private async Task<VueltaDeCambios> VueltaAsync(EnlaceVigente enlace, CancellationToken cancelacion)
    {
        contexto.OrganizacionId = enlace.OrganizacionId;
        contexto.EmpresaId = enlace.EmpresaId;
        contexto.SucursalId = enlace.SucursalId;
        var sql = new ComandosSql(llamadas.Operacion);
        var pendientes = (await llamadas.Operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await sql.ListarAsync(
                "SELECT id FROM syn_orden_recibida WHERE sucursal_id = @s AND empresa_id = @e AND estado = 'pendiente' ORDER BY COALESCE(emitida_en, recibida_en), id",
                l => l.GetGuid(0), ct, ("@s", enlace.SucursalId), ("@e", enlace.EmpresaId))),
            cancelacion)).Valor;
        foreach (var id in pendientes)
        {
            await UnaAsync(enlace, id, cancelacion);
        }

        return await InformarAsync(enlace, cancelacion);
    }

    private Task<Resultado> UnaAsync(EnlaceVigente enlace, Guid id, CancellationToken cancelacion) =>
        llamadas.Operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(llamadas.Operacion);
                var orden = await sql.PrimeroAsync(
                    "SELECT id, tipo, CAST(cuerpo AS CHAR), solicitada_por, vence_en, estado FROM syn_orden_recibida WHERE id = @id AND sucursal_id = @s AND empresa_id = @e FOR UPDATE",
                    l => new Recibida(l.GetGuid(0), l.GetString(1), l.GetString(2), ComandosSql.GuidONulo(l, 3), ComandosSql.Fecha(l, 4), l.GetString(5)),
                    ct, ("@id", id), ("@s", enlace.SucursalId), ("@e", enlace.EmpresaId));
                if (orden is null || orden.Estado != EstadosDeOrden.Pendiente)
                {
                    return Resultado.Correcto();
                }

                var ahora = llamadas.Reloj.Ahora;
                ResultadoDeOrden resultado;
                // IT-597 D1: suspenderVenta no vence en la sucursal; solo detiene la venta y el central la manda solo con su emergencia abierta.
                // IT-683: reanudarVenta tampoco; si venciera, la venta quedaría suspendida para siempre.
                if (orden.VenceEn <= ahora && orden.Tipo != TiposDeOrden.SuspenderVenta && !TiposDeOrden.NuncaVence(orden.Tipo))
                {
                    resultado = new ResultadoDeOrden(EstadosDeOrden.Vencida, null);
                }
                else if (!TiposDeOrden.Es(orden.Tipo) || ordenes.FirstOrDefault(o => o.Tipo == orden.Tipo) is not { } ejecutor)
                {
                    resultado = new ResultadoDeOrden(EstadosDeOrden.Rechazada, "fuera_de_lista");
                }
                else
                {
                    try
                    {
                        resultado = await ejecutor.EjecutarAsync(
                            new OrdenDelCentral(orden.Id, orden.Tipo, orden.Cuerpo, orden.SolicitadaPor)
                            {
                                OrganizacionId = enlace.OrganizacionId,
                                EmpresaId = enlace.EmpresaId,
                                SucursalId = enlace.SucursalId,
                            },
                            ct);
                    }
                    catch (InvalidOperationException ex)
                    {
                        resultado = new ResultadoDeOrden(EstadosDeOrden.Rechazada, ex.Message);
                    }
                }

                var estado = EstadosDeOrden.EsFinal(resultado.Estado) ? resultado.Estado : EstadosDeOrden.Rechazada;
                var detalle = resultado.Detalle is { Length: > 500 } largo ? largo[..500] : resultado.Detalle;
                _ = await sql.EjecutarAsync(
                    "UPDATE syn_orden_recibida SET estado = @estado, detalle = @detalle, resuelta_en = @ahora, cuerpo = " + CuerpoDeOrden.SinResumen + ", version = version + 1 WHERE id = @id",
                    ct, ("@estado", estado), ("@detalle", detalle), ("@ahora", ahora), ("@id", orden.Id));
                await EscritorDeBitacora.EscribirAsync(
                    llamadas.Operacion, EntidadDeBitacora, orden.Id, estado, null,
                    EscritorDeBitacora.Serializar(new Dictionary<string, object?>
                    {
                        ["tipo"] = orden.Tipo,
                        ["cuerpo"] = SinResumen(orden.Cuerpo), // IT-691: nunca el SHA-256 del código (SPEC-SYN-003 §6).
                        ["solicitadaPor"] = orden.SolicitadaPor,
                        ["detalle"] = detalle,
                        ["enlaceId"] = enlace.Id,
                    }),
                    null, null, null, ct, enlace.EmpresaId, enlace.SucursalId, ahora);
                return Resultado.Correcto();
            },
            cancelacion);

    /// <summary>El cuerpo sin <c>resumen</c>, para la bitácora.</summary>
    private static string SinResumen(string cuerpo)
    {
        var leido = JsonElement.Parse(cuerpo);
        return leido.ValueKind != JsonValueKind.Object || !leido.TryGetProperty("resumen", out _)
            ? cuerpo
            : JsonSerializer.Serialize(leido.EnumerateObject().Where(c => c.Name != "resumen").ToDictionary(c => c.Name, c => c.Value, StringComparer.Ordinal));
    }

    private async Task<VueltaDeCambios> InformarAsync(EnlaceVigente enlace, CancellationToken cancelacion)
    {
        var sql = new ComandosSql(llamadas.Operacion);
        var lista = (await llamadas.Operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await sql.ListarAsync(
                "SELECT id, estado, detalle FROM syn_orden_recibida WHERE sucursal_id = @s AND empresa_id = @e AND estado <> 'pendiente' AND informada = 0 ORDER BY resuelta_en, id",
                l => new PorInformar(l.GetGuid(0), l.GetString(1), ComandosSql.TextoONulo(l, 2)), ct, ("@s", enlace.SucursalId), ("@e", enlace.EmpresaId))),
            cancelacion)).Valor;
        try
        {
            foreach (var orden in lista)
            {
                var respuesta = await llamadas.LlamarAsync(
                    enlace, "ordenes/" + orden.Id.ToString() + "/resultado", JsonSerializer.Serialize(new { estado = orden.Estado, detalle = orden.Detalle }, EnviarAlCentral.JsonOpciones),
                    cancelacion);
                if (respuesta is null || (respuesta.Estado == 403 && await llamadas.AnotarEstadoAsync(enlace, respuesta.Codigo, cancelacion)))
                {
                    return VueltaDeCambios.Falla;
                }

                // 404 o 409: el central ya no espera nada de esta orden (no es suya o ya tiene otro resultado); no se reintenta para siempre.
                if (respuesta.Estado is not (200 or 404 or 409))
                {
                    await llamadas.FallaAsync(enlace, respuesta.Estado is 429 or 503 ? respuesta.ReintentarTras : null, cancelacion);
                    return VueltaDeCambios.Falla;
                }

                await llamadas.Operacion.EjecutarAsync(
                    async ct =>
                    {
                        _ = await sql.EjecutarAsync("UPDATE syn_orden_recibida SET informada = 1 WHERE id = @id", ct, ("@id", orden.Id));
                        return Resultado.Correcto();
                    },
                    cancelacion);
            }
        }
        catch (Exception ex) when (ex is CentralNoDisponibleException or TaskCanceledException)
        {
            await llamadas.FallaAsync(enlace, null, cancelacion);
            return VueltaDeCambios.Falla;
        }

        return lista.Count > 0 ? VueltaDeCambios.Aplicados : VueltaDeCambios.AlDia;
    }
}

/// <summary>Orden <c>suspenderPc</c>, <c>revocarPc</c> o <c>reactivarPc</c> (SPEC-SYN-002 §10; CP-SYN-87): cambia el estado de una PC de la sucursal del enlace, sin usuario de la sucursal (la pidió el portal).</summary>
public abstract class OrdenSobrePc(IRepositorioDispositivos dispositivos, ContextoDeOrdenDelCentral contexto, IReloj reloj, IEventos eventos) : IOrdenDelCentral
{
    public abstract string Tipo { get; }

    protected ContextoDeOrdenDelCentral Contexto => contexto;

    protected abstract Resultado Aplicar(Dispositivo pc, DateTimeOffset ahora);

    /// <summary>Comprobación antes de cambiar la PC (ya bloqueada), en la misma transacción; un fallo rechaza la orden con su código.</summary>
    protected virtual Task<Resultado> AntesDeAplicarAsync(Dispositivo pc, CancellationToken cancelacion) => Task.FromResult(Resultado.Correcto());

    public async Task<ResultadoDeOrden> EjecutarAsync(OrdenDelCentral orden, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(orden);
        var cuerpo = JsonElement.Parse(orden.Cuerpo);
        if (!cuerpo.TryGetProperty("dispositivoId", out var d) || !d.TryGetGuid(out var id))
        {
            return new ResultadoDeOrden(EstadosDeOrden.Rechazada, "cuerpo_no_valido");
        }

        var pc = await dispositivos.BuscarParaModificarAsync(contexto.EmpresaId, contexto.SucursalId, id, cancelacion);
        if (pc is null)
        {
            return new ResultadoDeOrden(EstadosDeOrden.Rechazada, ErroresSincronizacion.CodigoNoExiste);
        }

        var previo = await AntesDeAplicarAsync(pc, cancelacion);
        if (!previo.EsCorrecto)
        {
            return new ResultadoDeOrden(EstadosDeOrden.Rechazada, previo.Error!.Codigo);
        }

        var cambiada = Aplicar(pc, reloj.Ahora);
        if (!cambiada.EsCorrecto)
        {
            return new ResultadoDeOrden(EstadosDeOrden.Rechazada, cambiada.Error!.Codigo);
        }

        await dispositivos.GuardarAsync(cancelacion);

        // IT-609: el central conoce el estado nuevo de la PC (syn.pc.actualizada, en la misma transacción que la orden).
        await PcsEnElCentral.PublicarAsync(eventos, pc, reloj.Ahora, cancelacion);
        return new ResultadoDeOrden(EstadosDeOrden.Ejecutada, null);
    }
}

public sealed class SuspenderPcPorOrden(IRepositorioDispositivos dispositivos, ContextoDeOrdenDelCentral contexto, IReloj reloj, IEventos eventos)
    : OrdenSobrePc(dispositivos, contexto, reloj, eventos)
{
    public override string Tipo => TiposDeOrden.SuspenderPc;

    protected override Resultado Aplicar(Dispositivo pc, DateTimeOffset ahora) => pc.Suspender(ahora, OrigenDelCambio.Servidor);
}

public sealed class RevocarPcPorOrden(IRepositorioDispositivos dispositivos, ContextoDeOrdenDelCentral contexto, IReloj reloj, IEventos eventos, ICierreDeSesionesDePc cierre, IReloj relojDelCierre)
    : OrdenSobrePc(dispositivos, contexto, reloj, eventos)
{
    public override string Tipo => TiposDeOrden.RevocarPc;

    // IT-846: la orden de revocar también cierra las sesiones de la PC, en la transacción de la orden.
    protected override async Task<Resultado> AntesDeAplicarAsync(Dispositivo pc, CancellationToken cancelacion)
    {
        _ = await cierre.CerrarAsync(pc.Id, relojDelCierre.Ahora, cancelacion);
        return Resultado.Correcto();
    }

    protected override Resultado Aplicar(Dispositivo pc, DateTimeOffset ahora) => pc.Revocar(ahora, OrigenDelCambio.Servidor);
}

/// <summary>
/// Orden <c>reactivarPc</c> (DEC-280; SPEC-SYN-002 §10; IT-691): solo desde <c>suspendida</c>. Vuelve a ocupar lugar, así que antes pide a la licencia
/// (<see cref="ILicencias"/>, como <c>ReactivarDispositivo</c>, IT-685 D2); tope lleno: rechazada <c>core.licencia.tope_alcanzado</c>. En otro estado,
/// el dominio la rechaza (<c>syn.dispositivo.transicion_invalida</c>) sin preguntar a la licencia.
/// </summary>
public sealed class ReactivarPcPorOrden(IRepositorioDispositivos dispositivos, ContextoDeOrdenDelCentral contexto, IReloj reloj, IEventos eventos, ILicencias licencias)
    : OrdenSobrePc(dispositivos, contexto, reloj, eventos)
{
    public override string Tipo => TiposDeOrden.ReactivarPc;

    protected override Task<Resultado> AntesDeAplicarAsync(Dispositivo pc, CancellationToken cancelacion) =>
        pc.Estado == EstadoDePc.Suspendida
            ? licencias.PuedeAgregarAsync(CodigosDeTope.Pcs, new LugarDelAlta(Contexto.OrganizacionId, Contexto.EmpresaId, pc.SucursalId), repone: false, cancelacion)
            : Task.FromResult(Resultado.Correcto());

    protected override Resultado Aplicar(Dispositivo pc, DateTimeOffset ahora) => pc.Reactivar(ahora, OrigenDelCambio.Servidor);
}

/// <summary>
/// Orden <c>moverPc</c> en la sucursal de origen (SPEC-SYN-001 §6.6; IT-858, DEC-338). En la transacción de la orden: PC de la empresa y sucursal del enlace
/// con su fila bloqueada (<c>FOR UPDATE</c>; si no, <c>core.no_existe</c>), <c>suspendida</c> y con huella (si no, <c>syn.dispositivo.transicion_invalida</c>) y
/// sin turno de caja abierto (<see cref="ITurnoAbiertoDelEquipo"/>, que lee con bloqueo compartido y espera a una apertura sin confirmar; sin POS, sin
/// turno; si lo hay, <c>syn.pc.reasignacion.turno_abierto</c>). Después cierra sus sesiones, la revoca y publica <c>syn.pc.actualizada</c>. Contesta
/// <c>ejecutada</c> con la protección de la llave en el detalle: el central la lleva al destino. La bitácora de la orden guarda quién la pidió, el destino y el motivo.
/// </summary>
public sealed class MoverPcPorOrden(
    IRepositorioDispositivos dispositivos, ContextoDeOrdenDelCentral contexto, IReloj reloj, IEventos eventos, IEnumerable<ITurnoAbiertoDelEquipo> turnos,
    ICierreDeSesionesDePc cierre) : IOrdenDelCentral
{
    private const string Accion = "reasignar de sucursal";

    public string Tipo => TiposDeOrden.MoverPc;

    public async Task<ResultadoDeOrden> EjecutarAsync(OrdenDelCentral orden, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(orden);
        var cuerpo = JsonElement.Parse(orden.Cuerpo);
        if (cuerpo.ValueKind != JsonValueKind.Object || !cuerpo.TryGetProperty("dispositivoId", out var d) || !d.TryGetGuid(out var id))
        {
            return new ResultadoDeOrden(EstadosDeOrden.Rechazada, "cuerpo_no_valido");
        }

        var pc = await dispositivos.BuscarPorIdParaModificarAsync(id, cancelacion);
        if (pc is null || pc.EmpresaId != contexto.EmpresaId || pc.SucursalId != contexto.SucursalId)
        {
            return new ResultadoDeOrden(EstadosDeOrden.Rechazada, ErroresSincronizacion.CodigoNoExiste);
        }

        if (pc.Estado != EstadoDePc.Suspendida || pc.Huella is null || pc.Proteccion is not { } proteccion)
        {
            return new ResultadoDeOrden(EstadosDeOrden.Rechazada, ErroresSincronizacion.TransicionInvalida(Accion, pc.Estado.ToString()).Codigo);
        }

        foreach (var turno in turnos)
        {
            if (await turno.TieneTurnoAbiertoAsync(contexto.EmpresaId, contexto.SucursalId, pc.Id, cancelacion))
            {
                return new ResultadoDeOrden(EstadosDeOrden.Rechazada, ErroresSincronizacion.CodigoReasignacionTurnoAbierto);
            }
        }

        var ahora = reloj.Ahora;
        _ = await cierre.CerrarAsync(pc.Id, ahora, cancelacion);
        var revocada = pc.Revocar(ahora, OrigenDelCambio.Servidor);
        if (!revocada.EsCorrecto)
        {
            return new ResultadoDeOrden(EstadosDeOrden.Rechazada, revocada.Error!.Codigo);
        }

        await dispositivos.GuardarAsync(cancelacion);
        await PcsEnElCentral.PublicarAsync(eventos, pc, ahora, cancelacion);
        return new ResultadoDeOrden(EstadosDeOrden.Ejecutada, ProteccionDeLlaves.Nombre(proteccion));
    }
}

/// <summary>
/// Orden <c>recibirPc</c> en la sucursal destino (SPEC-SYN-001 §6.6; IT-858, DEC-338): el central la emite solo cuando el origen ya revocó el equipo. Da de
/// alta una PC nueva (id que fijó el central) y la deja <c>activa</c> con la misma huella y protección (<see cref="Dispositivo.Registrar"/> y
/// <see cref="Dispositivo.AutorizarConHuella"/>), sin código. Pide lugar en la licencia como un alta. Rechaza con su código: cuerpo no válido, tipo no
/// admitido, nombre ya usado por otra PC no revocada (<c>syn.dispositivo.nombre_repetido</c>) o huella vigente en otra PC (<c>syn.activacion.no_valida</c>).
/// Publica <c>syn.pc.actualizada</c>; la bitácora de la orden dice de dónde viene la PC (<c>reasignadaDesde</c>).
/// </summary>
public sealed class RecibirPcPorOrden(
    IRepositorioDispositivos dispositivos, ContextoDeOrdenDelCentral contexto, IReloj reloj, IEventos eventos, ILicencias licencias) : IOrdenDelCentral
{
    public string Tipo => TiposDeOrden.RecibirPc;

    public async Task<ResultadoDeOrden> EjecutarAsync(OrdenDelCentral orden, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(orden);
        if (Leer(orden.Cuerpo) is not { } recibida)
        {
            return Rechazada("cuerpo_no_valido");
        }

        if (await dispositivos.BuscarPorIdAsync(recibida.DispositivoId, cancelacion) is not null)
        {
            return Rechazada(ErroresSincronizacion.CodigoPcYaActivada);
        }

        if (await dispositivos.BuscarPorHuellaAsync(recibida.Huella, cancelacion) is { Estado: not EstadoDePc.Revocada })
        {
            return Rechazada(ErroresSincronizacion.CodigoActivacionNoValida);
        }

        var ahora = reloj.Ahora;
        var registrada = Dispositivo.Registrar(recibida.DispositivoId, contexto.EmpresaId, contexto.SucursalId, recibida.Nombre, recibida.Tipo, ahora, OrigenDelCambio.Servidor);
        if (!registrada.EsCorrecto)
        {
            return Rechazada(registrada.Error!.Codigo);
        }

        var pc = registrada.Valor;
        if (!await dispositivos.ExisteTipoAsync(pc.Tipo, cancelacion))
        {
            return Rechazada(ErroresSincronizacion.CodigoTipoNoValido);
        }

        if (await dispositivos.ExisteNombreAsync(pc.SucursalId, pc.Nombre, cancelacion))
        {
            return Rechazada(ErroresSincronizacion.CodigoNombreRepetido);
        }

        var cabe = await licencias.PuedeAgregarAsync(CodigosDeTope.Pcs, new LugarDelAlta(contexto.OrganizacionId, contexto.EmpresaId, contexto.SucursalId), repone: false, cancelacion);
        if (!cabe.EsCorrecto)
        {
            return Rechazada(cabe.Error!.Codigo);
        }

        var autorizada = pc.AutorizarConHuella(recibida.Huella, recibida.Proteccion, new DescripcionDePc(null, null, null), ahora, OrigenDelCambio.Servidor);
        if (!autorizada.EsCorrecto)
        {
            return Rechazada(autorizada.Error!.Codigo);
        }

        try
        {
            await dispositivos.AgregarAsync(pc, cancelacion);
        }
        catch (ConflictoDeUnicidadException)
        {
            return Rechazada(ErroresSincronizacion.CodigoNombreRepetido);
        }

        await PcsEnElCentral.PublicarAsync(eventos, pc, ahora, cancelacion);
        return new ResultadoDeOrden(EstadosDeOrden.Ejecutada, null);
    }

    private static ResultadoDeOrden Rechazada(string codigo) => new(EstadosDeOrden.Rechazada, codigo);

    private sealed record Recibida(Guid DispositivoId, string? Nombre, string? Tipo, HuellaDeEquipo Huella, ProteccionDeLlave Proteccion);

    private static Recibida? Leer(string cuerpo)
    {
        var leido = JsonElement.Parse(cuerpo);
        if (leido.ValueKind != JsonValueKind.Object
            || !leido.TryGetProperty("dispositivoId", out var d) || !d.TryGetGuid(out var id) || id == Guid.Empty
            || !leido.TryGetProperty("resumen", out var r) || r.ValueKind != JsonValueKind.String || r.GetString() is not { Length: 64 } hex
            || !leido.TryGetProperty("proteccion", out var p) || p.ValueKind != JsonValueKind.String || p.GetString() is not ("tpm" or "software" or "archivo"))
        {
            return null;
        }

        byte[] bytes;
        try
        {
            bytes = Convert.FromHexString(hex);
        }
        catch (FormatException)
        {
            return null;
        }

        return HuellaDeEquipo.Crear(bytes) is { } huella
            ? new Recibida(id, Texto(leido, "nombre"), Texto(leido, "tipo"), huella, ProteccionDeLlaves.DeNombre(p.GetString()!))
            : null;
    }

    private static string? Texto(JsonElement leido, string campo) =>
        leido.TryGetProperty(campo, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
