using System.Text.Json;
using Microsoft.Extensions.Options;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>
/// Parámetros del flujo de cambios y de las órdenes (SPEC-SYN-002 §8.8 y §10; IT-584). Valores técnicos revisables, ninguno es dato del negocio.
/// </summary>
public sealed class OpcionesDeCambiosYOrdenes
{
    public const string Seccion = "Plataforma:Sincronizacion:CambiosYOrdenes";

    /// <summary>Cambios por página de <c>GET /cambios</c> cuando la sucursal no pide <c>limite</c>, y lo que pide la sucursal.</summary>
    public int CambiosPorPagina { get; set; } = 200;

    /// <summary>Tope de <c>limite</c> que acepta el central.</summary>
    public int CambiosPorPaginaMaximo { get; set; } = 1000;

    /// <summary>
    /// Tope de bytes de los cuerpos de una página de <c>GET /cambios</c> (IT-617, D4): un cambio de existencia con 1,000 conceptos mide unos 78 KB, así que 200 cambios
    /// serían unos 16 MB y 1,000 unos 78 MB. La página se corta antes de pasar el tope, siempre con al menos un cambio, y <c>siguiente</c> dice que hay más. Valor técnico revisable.
    /// </summary>
    public int BytesPorPaginaMaximo { get; set; } = 8 * 1024 * 1024;

    /// <summary>
    /// Vigencia de una orden desde que se emite (IT-584, D3): parámetro técnico revisable, sin valor de negocio. Un día deja que una sucursal sin red
    /// por horas la reciba; pasado ese plazo, la orden ya no se ejecuta y el portal la ve vencida.
    /// </summary>
    public int VigenciaDeOrdenHoras { get; set; } = 24;

    /// <summary>Órdenes por latido.</summary>
    public int OrdenesPorLatido { get; set; } = 20;

    /// <summary>Si la tarea del envío baja cambios y ejecuta órdenes tras el latido. Las pruebas la apagan con el envío automático.</summary>
    public bool Automatico { get; set; } = true;
}

/// <summary>
/// Lista cerrada de órdenes del central (SPEC-SYN-002 §10). Esta versión trae suspender y revocar una PC (IT-584) y suspender la venta por una
/// emergencia (IT-597, SPEC-SYN-005 §5) y reanudarla al cerrar la conciliación (IT-683, DEC-278); las demás de §10 se agregan con su ficha. No existe una orden que ejecute texto, SQL ni archivos. La sucursal no ejecuta un tipo fuera de esta lista aunque haya quien lo implemente.
/// </summary>
public static class TiposDeOrden
{
    public const string SuspenderPc = "suspenderPc";
    public const string RevocarPc = "revocarPc";
    public const string SuspenderVenta = "suspenderVenta";
    public const string ReanudarVenta = "reanudarVenta";

    /// <summary>Administración de PCs desde el portal (DEC-280, DEC-281; IT-691). Mientras no tengan ejecutor, la sucursal las rechaza <c>fuera_de_lista</c>.</summary>
    public const string AltaPc = "altaPc";
    public const string RenombrarPc = "renombrarPc";
    public const string ReasignarPc = "reasignarPc";
    public const string ReactivarPc = "reactivarPc";

    public static IReadOnlyList<string> Permitidos { get; } = [SuspenderPc, RevocarPc, SuspenderVenta, ReanudarVenta, AltaPc, RenombrarPc, ReasignarPc, ReactivarPc];

    public static bool Es(string? tipo) => tipo is not null && Permitidos.Contains(tipo, StringComparer.Ordinal);

    /// <summary>
    /// Las que el portal emite sobre una PC que ya está en la copia del central (<see cref="EmitirOrden"/>, <c>OrdenarSobrePc</c>). <see cref="AltaPc"/>
    /// no, porque la PC aún no existe; <see cref="SuspenderVenta"/> y <see cref="ReanudarVenta"/> solo nacen en la emergencia.
    /// </summary>
    public static bool EsSobrePc(string? tipo) => tipo is SuspenderPc or RevocarPc or ReactivarPc or RenombrarPc or ReasignarPc;

    /// <summary>Las que <see cref="EmitirOrden"/> acepta: las de PC y el alta. Todas llevan <c>dispositivoId</c> en el cuerpo.</summary>
    public static bool LaEmiteElPortal(string? tipo) => EsSobrePc(tipo) || tipo is AltaPc;

    /// <summary>
    /// <see cref="ReanudarVenta"/> no vence nunca, ni en el central ni en la sucursal, y el portal no la cancela (IT-683): si venciera, la sucursal
    /// quedaría sin vender para siempre. Solo nace en el paso 5 de la conciliación.
    /// </summary>
    public static bool NuncaVence(string? tipo) => tipo is ReanudarVenta;
}

/// <summary>Estados de una orden en el central y en la sucursal.</summary>
public static class EstadosDeOrden
{
    public const string Pendiente = "pendiente";
    public const string Ejecutada = "ejecutada";
    public const string Rechazada = "rechazada";
    public const string Vencida = "vencida";

    /// <summary>Solo del central (IT-656): la canceló el portal antes de que un latido la entregara. La sucursal nunca la contesta.</summary>
    public const string Cancelada = "cancelada";

    /// <summary>Los resultados que puede contestar la sucursal. <see cref="Cancelada"/> no es uno de ellos (IT-656, mutación 4).</summary>
    public static bool EsFinal(string? estado) => estado is Ejecutada or Rechazada or Vencida;
}

public sealed record OrdenEmitidaDto(Guid Id, Guid SucursalId, string Tipo, string Estado, DateTimeOffset VenceEn);

/// <summary>SQL común de las órdenes resueltas (IT-691): al resolverse, el cuerpo pierde <c>resumen</c> (el SHA-256 del código de activación).</summary>
public static class CuerpoDeOrden
{
    /// <summary>Expresión SQL para <c>SET cuerpo = …</c>: quita <c>$.resumen</c> (sin la ruta, deja el cuerpo igual).</summary>
    public const string SinResumen = "JSON_REMOVE(cuerpo, '$.resumen')";
}

/// <summary>
/// En el central: registra un cambio para una sucursal destino (SPEC-SYN-002 §8.8; IT-584, D1). Corre en la transacción del que llama. El cursor sale
/// del contador de la sucursal con su fila bloqueada (nunca <c>MAX + 1</c>): consecutivo, sin huecos. La organización sale del enlace de la sucursal.
/// </summary>
public sealed class RegistroDeCambios(IConexionOperacion operacion, IReloj reloj, IGeneradorIdentificador identificadores) : IRegistroDeCambios
{
    public Task<long> RegistrarAsync(Guid empresaId, Guid sucursalDestinoId, string tipo, int version, string datos, CancellationToken cancelacion)
    {
        if (string.IsNullOrWhiteSpace(tipo) || tipo.Length > 100 || version < 1)
        {
            throw new InvalidOperationException("syn.cambio: tipo de 1 a 100 caracteres y versión de 1 en adelante.");
        }

        if (JsonElement.Parse(datos).ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException("syn.cambio: el cuerpo es un objeto JSON.");
        }

        return RegistrarEnLaOperacionAsync(empresaId, sucursalDestinoId, tipo, version, datos, cancelacion);
    }

    public async Task<IReadOnlyList<Guid>> DestinosAsync(Guid empresaId, Guid sucursalOrigenId, CancellationToken cancelacion) =>
        (await operacion.EjecutarAsync(
            async ct => Resultado.Correcto<IReadOnlyList<Guid>>(await new ComandosSql(operacion).ListarAsync(
                "SELECT DISTINCT sucursal_id FROM syn_sucursal_enlace WHERE empresa_id = @e AND sucursal_id <> @s AND estado <> 'revocado' ORDER BY sucursal_id",
                l => l.GetGuid(0), ct, ("@e", empresaId), ("@s", sucursalOrigenId))),
            cancelacion)).Valor;

    private async Task<long> RegistrarEnLaOperacionAsync(Guid empresaId, Guid sucursalDestinoId, string tipo, int version, string datos, CancellationToken cancelacion) =>
        (await operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                var enlaces = await sql.ListarAsync(
                    "SELECT organizacion_id FROM syn_sucursal_enlace WHERE empresa_id = @e AND sucursal_id = @s AND estado <> 'revocado' LIMIT 1",
                    l => l.GetGuid(0), ct, ("@e", empresaId), ("@s", sucursalDestinoId));
                var organizacion = enlaces.Count == 1 ? enlaces[0] : throw new InvalidOperationException("syn.cambio: la sucursal destino no tiene enlace con la empresa.");
                _ = await sql.EjecutarAsync(
                    "INSERT INTO syn_cambio_contador (sucursal_id, ultimo) VALUES (@s, 1) ON DUPLICATE KEY UPDATE ultimo = ultimo + 1", ct, ("@s", sucursalDestinoId));
                var cursor = await sql.ContarAsync("SELECT ultimo FROM syn_cambio_contador WHERE sucursal_id = @s FOR UPDATE", ct, ("@s", sucursalDestinoId));
                var ahora = reloj.Ahora;
                _ = await sql.EjecutarAsync(
                    "INSERT INTO syn_cambio (id, organizacion_id, empresa_id, sucursal_id, cursor_cambio, tipo, version_tipo, cuerpo, ocurrio_en, creado_en) "
                    + "VALUES (@id, @o, @e, @s, @c, @t, @v, @d, @ahora, @ahora)",
                    ct, ("@id", identificadores.Nuevo()), ("@o", organizacion), ("@e", empresaId), ("@s", sucursalDestinoId), ("@c", cursor), ("@t", tipo), ("@v", version),
                    ("@d", datos), ("@ahora", ahora));
                return Resultado.Correcto(cursor);
            },
            cancelacion)).Valor;
}

/// <summary>
/// <c>GET /cambios?desde&amp;limite</c> en el central (SPEC-SYN-002 §7.1, §8.8): los cambios de la sucursal y la empresa del token con cursor mayor que
/// <c>desde</c>, en orden. <c>desde</c> es lo que la sucursal ya aplicó: se guarda como confirmado para que el latido sepa si hay más. <c>siguiente</c>
/// es el <c>desde</c> de la página que sigue, o nulo si no hay más.
/// </summary>
public sealed class ServirCambios(IConexionOperacion operacion, IReloj reloj, IOptions<OpcionesDeCambiosYOrdenes> opciones)
{
    private sealed record Fila(Guid Id, string Tipo, int Version, Guid OrganizacionId, Guid EmpresaId, Guid SucursalId, long Cursor, DateTimeOffset Ocurrio, string Datos);

    public async Task<RespuestaDeLineaBase> EjecutarAsync(IdentidadDelEnlace identidad, long? desde, int? limite, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(identidad);
        var o = opciones.Value;
        var tope = limite ?? o.CambiosPorPagina;
        if (desde is not >= 0 || tope < 1 || tope > o.CambiosPorPaginaMaximo)
        {
            return RespuestaDeLineaBase.Sin(422, ErroresSincronizacion.CambiosNoValidos());
        }

        await EstadoDeLaSucursal.AsegurarAsync(operacion, identidad, reloj.Ahora, cancelacion);
        var (filas, cortada) = (await operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                _ = await sql.EjecutarAsync(
                    "UPDATE syn_estado_sucursal SET cambios_confirmados_hasta = GREATEST(cambios_confirmados_hasta, "
                    + "LEAST(@desde, COALESCE((SELECT ultimo FROM syn_cambio_contador WHERE sucursal_id = @s), 0))) WHERE sucursal_id = @s AND empresa_id = @e",
                    ct, ("@desde", desde), ("@s", identidad.SucursalId), ("@e", identidad.EmpresaId));
                // Primero los tamaños: la página se corta por bytes sin leer cuerpos que no van a salir (D4). Siempre al menos uno.
                var tamanos = await sql.ListarAsync(
                    "SELECT cursor_cambio, LENGTH(cuerpo) FROM syn_cambio WHERE sucursal_id = @s AND empresa_id = @e AND organizacion_id = @o AND cursor_cambio > @desde "
                    + "ORDER BY cursor_cambio LIMIT @l",
                    l => (Cursor: l.GetInt64(0), Bytes: l.GetInt64(1)), ct, ("@s", identidad.SucursalId), ("@e", identidad.EmpresaId), ("@o", identidad.OrganizacionId),
                    ("@desde", desde), ("@l", tope));
                if (tamanos.Count == 0)
                {
                    return Resultado.Correcto<(IReadOnlyList<Fila> Filas, bool Cortada)>(([], false));
                }

                var cuantos = 1;
                for (var acumulado = tamanos[0].Bytes; cuantos < tamanos.Count && acumulado + tamanos[cuantos].Bytes <= o.BytesPorPaginaMaximo; cuantos++)
                {
                    acumulado += tamanos[cuantos].Bytes;
                }

                var leidas = await sql.ListarAsync(
                    "SELECT id, tipo, version_tipo, organizacion_id, empresa_id, sucursal_id, cursor_cambio, ocurrio_en, CAST(cuerpo AS CHAR) FROM syn_cambio "
                    + "WHERE sucursal_id = @s AND empresa_id = @e AND organizacion_id = @o AND cursor_cambio > @desde AND cursor_cambio <= @hasta ORDER BY cursor_cambio",
                    l => new Fila(l.GetGuid(0), l.GetString(1), l.GetInt32(2), l.GetGuid(3), l.GetGuid(4), l.GetGuid(5), l.GetInt64(6), ComandosSql.Fecha(l, 7), l.GetString(8)),
                    ct, ("@s", identidad.SucursalId), ("@e", identidad.EmpresaId), ("@o", identidad.OrganizacionId), ("@desde", desde), ("@hasta", tamanos[cuantos - 1].Cursor));
                return Resultado.Correcto<(IReadOnlyList<Fila> Filas, bool Cortada)>((leidas, cuantos < tamanos.Count || tamanos.Count == tope));
            },
            cancelacion)).Valor;
        var cambios = filas.Select(f => new
        {
            id = f.Id,
            tipo = f.Tipo,
            version = f.Version,
            organizacionId = f.OrganizacionId,
            empresaId = f.EmpresaId,
            sucursalId = f.SucursalId,
            cursor = f.Cursor,
            ocurrio = f.Ocurrio,
            datos = JsonElement.Parse(f.Datos),
        }).ToList();
        return RespuestaDeLineaBase.Con(new { cambios, siguiente = cortada ? filas[^1].Cursor : (long?)null });
    }
}

/// <summary>
/// En el central: el portal emite una orden para una sucursal de su empresa (SPEC-SYN-002 §10; IT-584, IT-691). Solo las de
/// <see cref="TiposDeOrden.LaEmiteElPortal"/>, con un cuerpo objeto que lleve <c>dispositivoId</c>; vence a la vigencia dada o, sin ella, a las
/// <see cref="OpcionesDeCambiosYOrdenes.VigenciaDeOrdenHoras"/> (D3). Con el enlace suspendido no se emite: 409 <c>syn.enlace.suspendido</c>
/// (SPEC-SYN-003 §6). Bitácora del central con el usuario del portal, en la misma transacción, solo con tipo, PC y vencimiento (nunca el cuerpo).
/// </summary>
public sealed class EmitirOrden(IConexionOperacion operacion, IReloj reloj, IGeneradorIdentificador identificadores, IOptions<OpcionesDeCambiosYOrdenes> opciones)
{
    public const string EntidadDeBitacora = "orden";

    /// <summary>La de siempre: orden sobre una PC con cuerpo <c>{ dispositivoId }</c> y la vigencia por omisión.</summary>
    public Task<Resultado<OrdenEmitidaDto>> EjecutarAsync(SesionDelPortal sesion, Guid sucursalId, string? tipo, Guid dispositivoId, CancellationToken cancelacion) =>
        dispositivoId == Guid.Empty || !TiposDeOrden.EsSobrePc(tipo)
            ? Task.FromResult(Resultado.Fallo<OrdenEmitidaDto>(ErroresSincronizacion.OrdenNoPermitida()))
            : EjecutarAsync(sesion, sucursalId, tipo, new { dispositivoId }, null, cancelacion);

    /// <summary>Genérica (IT-691): <paramref name="cuerpo"/> se serializa tal cual; <paramref name="vigencia"/> nula = la de las opciones.</summary>
    public Task<Resultado<OrdenEmitidaDto>> EjecutarAsync(
        SesionDelPortal sesion, Guid sucursalId, string? tipo, object cuerpo, TimeSpan? vigencia, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(cuerpo);
        var texto = JsonSerializer.Serialize(cuerpo);
        var leido = JsonElement.Parse(texto);
        if (!TiposDeOrden.LaEmiteElPortal(tipo) || leido.ValueKind != JsonValueKind.Object || !leido.TryGetProperty("dispositivoId", out var d)
            || !d.TryGetGuid(out var dispositivoId) || dispositivoId == Guid.Empty || vigencia is { Ticks: <= 0 })
        {
            return Task.FromResult(Resultado.Fallo<OrdenEmitidaDto>(ErroresSincronizacion.OrdenNoPermitida()));
        }

        return operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                var enlaces = await sql.ListarAsync(
                    "SELECT organizacion_id, estado FROM syn_sucursal_enlace WHERE empresa_id = @e AND organizacion_id = @o AND sucursal_id = @s AND estado <> 'revocado' LIMIT 1",
                    l => (Organizacion: l.GetGuid(0), Estado: l.GetString(1)), ct, ("@e", sesion.EmpresaId), ("@o", sesion.OrganizacionId), ("@s", sucursalId));
                if (enlaces.Count == 0)
                {
                    return Resultado.Fallo<OrdenEmitidaDto>(ErroresSincronizacion.NoExiste("Sucursal"));
                }

                if (enlaces[0].Estado == "suspendido")
                {
                    return Resultado.Fallo<OrdenEmitidaDto>(ErroresSincronizacion.EnlaceSuspendido());
                }

                if (enlaces[0].Estado == "porEnlazar")
                {
                    return Resultado.Fallo<OrdenEmitidaDto>(ErroresSincronizacion.EnlaceNoActivo());
                }

                var ahora = reloj.Ahora;
                var id = identificadores.Nuevo();
                var vence = ahora.Add(vigencia ?? TimeSpan.FromHours(opciones.Value.VigenciaDeOrdenHoras));
                await OrdenesDelCentral.RegistrarAsync(sql, id, enlaces[0].Organizacion, sesion.EmpresaId, sucursalId, tipo!, texto, sesion.UsuarioId, vence, ahora, ct);
                await EscritorDeBitacora.EscribirAsync(
                    operacion, EntidadDeBitacora, id, "emitir", null,
                    EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["tipo"] = tipo, ["dispositivoId"] = dispositivoId, ["venceEn"] = vence }),
                    sesion.UsuarioId, null, null, ct, sesion.EmpresaId, sucursalId, ahora);
                return Resultado.Correcto(new OrdenEmitidaDto(id, sucursalId, tipo!, EstadosDeOrden.Pendiente, vence));
            },
            cancelacion);
    }
}

/// <summary>Escribe una orden pendiente en la transacción de quien llama (IT-597): <see cref="EmitirOrden"/> y la apertura de la emergencia.</summary>
internal static class OrdenesDelCentral
{
    public static async Task RegistrarAsync(
        ComandosSql sql, Guid id, Guid organizacionId, Guid empresaId, Guid sucursalId, string tipo, string cuerpo, Guid solicitadaPor, DateTimeOffset venceEn, DateTimeOffset ahora,
        CancellationToken ct)
    {
        if (!TiposDeOrden.Es(tipo))
        {
            throw new InvalidOperationException("syn.orden: el tipo no está en la lista cerrada.");
        }

        _ = await sql.EjecutarAsync(
            "INSERT INTO syn_orden (id, organizacion_id, empresa_id, sucursal_id, tipo, cuerpo, solicitada_por, vence_en, estado, creado_en) "
            + "VALUES (@id, @o, @e, @s, @t, @c, @u, @vence, 'pendiente', @ahora)",
            ct, ("@id", id), ("@o", organizacionId), ("@e", empresaId), ("@s", sucursalId), ("@t", tipo), ("@c", cuerpo), ("@u", solicitadaPor), ("@vence", venceEn), ("@ahora", ahora));
    }
}

/// <summary>
/// <c>POST /ordenes/{id}/resultado</c> en el central (SPEC-SYN-002 §7.1): solo una orden de la sucursal y la empresa del token (otra: 404). Pendiente
/// pasa al estado que contesta la sucursal, con bitácora; el mismo resultado repetido se confirma sin cambios; otro resultado sobre una ya resuelta, 409.
/// </summary>
public sealed class RecibirResultadoDeOrden(IConexionOperacion operacion, IReloj reloj)
{
    public async Task<RespuestaDeLineaBase> EjecutarAsync(IdentidadDelEnlace identidad, Guid ordenId, ResultadoDeOrden resultado, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(identidad);
        ArgumentNullException.ThrowIfNull(resultado);
        if (!EstadosDeOrden.EsFinal(resultado.Estado) || resultado.Detalle is { Length: > 500 })
        {
            return RespuestaDeLineaBase.Sin(422, ErroresSincronizacion.ResultadoDeOrdenNoValido());
        }

        return (await operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                var estado = await sql.PrimeroAsync(
                    "SELECT estado FROM syn_orden WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND organizacion_id = @o FOR UPDATE",
                    l => l.GetString(0), ct, ("@id", ordenId), ("@e", identidad.EmpresaId), ("@s", identidad.SucursalId), ("@o", identidad.OrganizacionId));
                if (estado is null)
                {
                    return Resultado.Correcto(RespuestaDeLineaBase.Sin(404, ErroresSincronizacion.OrdenNoExiste()));
                }

                if (estado != EstadosDeOrden.Pendiente)
                {
                    return Resultado.Correcto(estado == resultado.Estado
                        ? RespuestaDeLineaBase.Con(new { id = ordenId, estado })
                        : RespuestaDeLineaBase.Sin(409, ErroresSincronizacion.OrdenYaResuelta()));
                }

                var ahora = reloj.Ahora;
                _ = await sql.EjecutarAsync(
                    "UPDATE syn_orden SET estado = @estado, detalle = @detalle, resuelta_en = @ahora, cuerpo = " + CuerpoDeOrden.SinResumen + ", version = version + 1 "
                    + "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                    ct, ("@estado", resultado.Estado), ("@detalle", resultado.Detalle), ("@ahora", ahora), ("@id", ordenId), ("@e", identidad.EmpresaId), ("@s", identidad.SucursalId));
                await EscritorDeBitacora.EscribirAsync(
                    operacion, EmitirOrden.EntidadDeBitacora, ordenId, "resultado",
                    EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["estado"] = estado }),
                    EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["estado"] = resultado.Estado, ["detalle"] = resultado.Detalle, ["enlaceId"] = identidad.EnlaceId }),
                    null, null, null, ct, identidad.EmpresaId, identidad.SucursalId, ahora);
                return Resultado.Correcto(RespuestaDeLineaBase.Con(new { id = ordenId, estado = resultado.Estado }));
            },
            cancelacion)).Valor;
    }
}

/// <summary>
/// Lo del latido del central que toca a cambios y órdenes: si hay cambios sin confirmar y las órdenes vigentes de la sucursal (las vencidas se marcan).
/// IT-597 D1: <c>suspenderVenta</c> no vence mientras su emergencia esté en <c>emergencia</c> o <c>conciliando</c> (la sucursal tampoco la vence): un
/// servidor caído más de un día la recibe al volver; si venciera, venderían los dos. IT-683: <c>reanudarVenta</c> no vence nunca.
/// </summary>
internal static class CambiosYOrdenesDelLatido
{
    public static async Task<(bool HayCambios, IReadOnlyList<object> Ordenes)> LeerAsync(ComandosSql sql, IdentidadDelEnlace identidad, int tope, DateTimeOffset ahora, CancellationToken ct)
    {
        var hayCambios = await sql.ContarAsync(
            "SELECT EXISTS (SELECT 1 FROM syn_cambio c JOIN syn_estado_sucursal e ON e.sucursal_id = c.sucursal_id "
            + "WHERE c.sucursal_id = @s AND c.empresa_id = @e AND c.cursor_cambio > e.cambios_confirmados_hasta)",
            ct, ("@s", identidad.SucursalId), ("@e", identidad.EmpresaId)) > 0;
        _ = await sql.EjecutarAsync(
            "UPDATE syn_orden o SET o.estado = 'vencida', o.resuelta_en = @ahora, o.cuerpo = JSON_REMOVE(o.cuerpo, '$.resumen'), o.version = o.version + 1 "
            + "WHERE o.sucursal_id = @s AND o.empresa_id = @e AND o.estado = 'pendiente' AND o.vence_en <= @ahora "
            + "AND o.tipo <> 'reanudarVenta' " // IT-683: no vence nunca.
            + "AND NOT (o.tipo = 'suspenderVenta' AND EXISTS (SELECT 1 FROM syn_emergencia m WHERE m.orden_id = o.id AND m.estado IN ('emergencia', 'conciliando')))",
            ct, ("@ahora", ahora), ("@s", identidad.SucursalId), ("@e", identidad.EmpresaId));
        // IT-656: lectura con bloqueo (ve lo último confirmado y frena una cancelación del portal hasta que el latido confirme); las que salen quedan
        // entregadas en esta misma transacción, aunque la respuesta se pierda (D1). Una cancelada ya no es pendiente y no sale.
        var filas = await sql.ListarAsync(
            "SELECT id, tipo, CAST(cuerpo AS CHAR), solicitada_por, vence_en, creado_en FROM syn_orden "
            + "WHERE sucursal_id = @s AND empresa_id = @e AND organizacion_id = @o AND estado = 'pendiente' ORDER BY creado_en, id LIMIT @l FOR UPDATE",
            l => (Id: l.GetGuid(0), Tipo: l.GetString(1), Cuerpo: l.GetString(2), SolicitadaPor: l.GetGuid(3), VenceEn: ComandosSql.Fecha(l, 4), EmitidaEn: ComandosSql.Fecha(l, 5)),
            ct, ("@s", identidad.SucursalId), ("@e", identidad.EmpresaId), ("@o", identidad.OrganizacionId), ("@l", tope));
        foreach (var f in filas)
        {
            _ = await sql.EjecutarAsync(
                "UPDATE syn_orden SET entregada_en = @ahora WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND entregada_en IS NULL",
                ct, ("@ahora", ahora), ("@id", f.Id), ("@e", identidad.EmpresaId), ("@s", identidad.SucursalId));
        }

        var ordenes = filas.Select(f => (object)new
        {
            id = f.Id,
            tipo = f.Tipo,
            cuerpo = JsonElement.Parse(f.Cuerpo),
            solicitadaPor = f.SolicitadaPor,
            venceEn = f.VenceEn,

            // IT-691: la sucursal ejecuta por orden de emisión (SPEC-SYN-002 §10), no por la hora en que las recibió (las de un latido llegan juntas).
            emitidaEn = f.EmitidaEn,
        }).ToList();
        return (hayCambios, ordenes);
    }
}
