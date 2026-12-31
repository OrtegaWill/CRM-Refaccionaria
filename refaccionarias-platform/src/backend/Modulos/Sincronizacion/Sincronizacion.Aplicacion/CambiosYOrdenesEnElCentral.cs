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

    /// <summary>
    /// Reasignar un equipo de sucursal con la misma huella (SPEC-SYN-001 §6.6; IT-858, DEC-338): <see cref="MoverPc"/> va a la sucursal de origen (comprueba
    /// suspendida y sin turno, cierra sesiones y revoca) y <see cref="RecibirPc"/> a la de destino, que el central emite solo al recibir <c>ejecutada</c> de la primera.
    /// </summary>
    public const string MoverPc = "moverPc";
    public const string RecibirPc = "recibirPc";

    public static IReadOnlyList<string> Permitidos { get; } = [SuspenderPc, RevocarPc, SuspenderVenta, ReanudarVenta, AltaPc, RenombrarPc, ReasignarPc, ReactivarPc, MoverPc, RecibirPc];

    public static bool Es(string? tipo) => tipo is not null && Permitidos.Contains(tipo, StringComparer.Ordinal);

    /// <summary>
    /// Las que el portal emite sobre una PC que ya está en la copia del central (<see cref="EmitirOrden"/>, <c>OrdenarSobrePc</c>). <see cref="AltaPc"/>
    /// no, porque la PC aún no existe; <see cref="SuspenderVenta"/> y <see cref="ReanudarVenta"/> solo nacen en la emergencia.
    /// </summary>
    public static bool EsSobrePc(string? tipo) => tipo is SuspenderPc or RevocarPc or ReactivarPc or RenombrarPc or ReasignarPc;

    /// <summary>
    /// Las que <see cref="EmitirOrden"/> acepta: las de PC, el alta y <see cref="MoverPc"/> (solo desde <see cref="ReasignarPcDeSucursal"/>). Todas llevan
    /// <c>dispositivoId</c> en el cuerpo. <see cref="RecibirPc"/> no: solo nace al confirmar el origen (<see cref="ReasignacionAlConfirmarElOrigen"/>).
    /// </summary>
    public static bool LaEmiteElPortal(string? tipo) => EsSobrePc(tipo) || tipo is AltaPc or MoverPc;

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
public sealed class RecibirResultadoDeOrden(IConexionOperacion operacion, IReloj reloj, IGeneradorIdentificador identificadores, IOptions<OpcionesDeCambiosYOrdenes> opciones)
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
                const string Orden =
                    "SELECT estado, tipo, CAST(cuerpo AS CHAR), solicitada_por FROM syn_orden WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND organizacion_id = @o";
                (string Estado, string Tipo, string Cuerpo, Guid SolicitadaPor) Leer(System.Data.Common.DbDataReader l) => (l.GetString(0), l.GetString(1), l.GetString(2), l.GetGuid(3));

                // IT-858 ciclo 3 (IT-1189 #2): en moverPc la PC se bloquea ANTES que la orden (orden global estado → PC → órdenes, el de ReasignarPcDeSucursal).
                // Primero sin bloqueo, solo para saber la PC (el tipo y el dispositivoId de la orden no cambian); luego la PC y la orden, ya con bloqueo, que se
                // relee y es la que decide (si otro la resolvió mientras, se contesta lo de siempre: el mismo resultado o 409).
                var vista = await sql.ListarAsync(Orden, Leer, ct, ("@id", ordenId), ("@e", identidad.EmpresaId), ("@s", identidad.SucursalId), ("@o", identidad.OrganizacionId));
                if (vista.Count == 1 && vista[0].Tipo == TiposDeOrden.MoverPc && PcDeLaOrden(vista[0].Cuerpo) is { } pcDeLaOrden)
                {
                    _ = await sql.ListarAsync(
                        "SELECT id FROM syn_dispositivo WHERE id = @d AND empresa_id = @e AND sucursal_id = @s FOR UPDATE",
                        l => l.GetGuid(0), ct, ("@d", pcDeLaOrden), ("@e", identidad.EmpresaId), ("@s", identidad.SucursalId));
                }

                var filas = await sql.ListarAsync(
                    Orden + " FOR UPDATE", Leer, ct, ("@id", ordenId), ("@e", identidad.EmpresaId), ("@s", identidad.SucursalId), ("@o", identidad.OrganizacionId));
                if (filas.Count == 0)
                {
                    return Resultado.Correcto(RespuestaDeLineaBase.Sin(404, ErroresSincronizacion.OrdenNoExiste()));
                }

                var leida = filas[0];
                var estado = leida.Estado;

                // IT-858 M2: «ejecutada» tardía de moverPc (la orden ya venció en el central). Antes del 409: la PC ya se revocó en el origen; la orden
                // queda «ejecutada» con detalle «detenida: resultado tardío» (ck_syn_orden_estado no admite otro estado), la copia revocada y sin recibirPc.
                // Repetida, cae en «el mismo resultado se confirma sin cambios».
                if (leida.Tipo == TiposDeOrden.MoverPc && resultado.Estado == EstadosDeOrden.Ejecutada && estado == EstadosDeOrden.Vencida)
                {
                    await new ReasignacionAlConfirmarElOrigen(operacion, identificadores, opciones).DetenerPorResultadoTardioAsync(
                        sql, identidad, ordenId, leida.Cuerpo, leida.SolicitadaPor, reloj.Ahora, ct);
                    return Resultado.Correcto(RespuestaDeLineaBase.Con(new { id = ordenId, estado = resultado.Estado }));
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

                // IT-858: el destino recibe la PC solo cuando el origen confirma que la revocó, en esta misma transacción.
                if (leida.Tipo == TiposDeOrden.MoverPc && resultado.Estado == EstadosDeOrden.Ejecutada)
                {
                    await new ReasignacionAlConfirmarElOrigen(operacion, identificadores, opciones).EjecutarAsync(
                        sql, identidad, ordenId, leida.Cuerpo, leida.SolicitadaPor, resultado.Detalle, ahora, ct);
                }

                return Resultado.Correcto(RespuestaDeLineaBase.Con(new { id = ordenId, estado = resultado.Estado }));
            },
            cancelacion)).Valor;
    }

    private static Guid? PcDeLaOrden(string cuerpo)
    {
        var leido = JsonElement.Parse(cuerpo);
        return leido.ValueKind == JsonValueKind.Object && leido.TryGetProperty("dispositivoId", out var d) && d.TryGetGuid(out var pc) ? pc : null;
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

/// <summary>
/// <c>POST /pcs/{id}/reasignar-sucursal { sucursalDestinoId, motivo }</c> en el central (SPEC-SYN-001 §6.6; ADR-018 punto 12; IT-858, DEC-338). Con la PC de la
/// copia bloqueada (<c>FOR UPDATE</c>), en una transacción: PC de la empresa y sucursal de la sesión (si no, 404 <c>core.no_existe</c>), destino de la misma
/// empresa con enlace activo (si no, el mismo 404; suspendido o por enlazar, 409), PC <c>suspendida</c> y con huella (si no, 409
/// <c>syn.dispositivo.transicion_invalida</c>) y origen al corriente (si no, 409 <c>syn.pc.reasignacion.sucursal_no_al_corriente</c>). El turno abierto lo decide
/// la sucursal de origen al ejecutar <see cref="TiposDeOrden.MoverPc"/>. Repetir la misma petición devuelve la orden pendiente del mismo destino; otro destino
/// cancela la anterior que aún no se entregó. Autorización registrada (BR-CORE-004): bitácora <c>pc</c>/<c>reasignar_sucursal</c> con quién pide, origen,
/// destino, motivo y hora, en la misma transacción que la orden.
/// </summary>
public sealed class ReasignarPcDeSucursal(IConexionOperacion operacion, EmitirOrden emitir, IReloj reloj, NombresDePc nombres, ILicencias licencias)
{
    public const string EntidadDeBitacora = "pc";
    public const string AccionDeBitacora = "reasignar_sucursal";
    public const string AccionConfirmada = "reasignar_sucursal_confirmada";
    public const string AccionDetenida = "reasignar_sucursal_detenida";
    public const int LargoDeMotivo = 200;

    private const string Accion = "reasignar de sucursal";

    /// <summary><paramref name="clave"/>: la <c>Idempotency-Key</c> de la petición, o nula. Se guarda en la orden (<c>$.idempotencia</c>; el portal no la ve).</summary>
    public Task<Resultado<OrdenEmitidaDto>> EjecutarAsync(
        SesionDelPortal sesion, Guid sucursalOrigenId, Guid pcId, Guid sucursalDestinoId, string? motivo, Guid? clave, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var limpio = motivo?.Trim() ?? string.Empty;
        var errores = new List<DetalleError>();
        if (limpio.Length is 0 or > LargoDeMotivo)
        {
            errores.Add(new DetalleError("motivo", "El motivo es obligatorio, de 1 a 200 caracteres (BR-CORE-004)."));
        }

        if (sucursalDestinoId == Guid.Empty || sucursalDestinoId == sucursalOrigenId)
        {
            errores.Add(new DetalleError("sucursalDestinoId", "La sucursal destino es otra sucursal de la misma empresa."));
        }

        if (errores.Count > 0)
        {
            return Task.FromResult(Resultado.Fallo<OrdenEmitidaDto>(ErroresSincronizacion.DatosInvalidos(errores)));
        }

        return operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);

                // IT-858 ciclo 3 (IT-1189 #1): orden global estado de sucursal → PC → órdenes, como la aplicación de eventos (estado y luego PC). «Al corriente» se
                // lee primero, con el bloqueo compartido sobre el estado del origen: ningún latido lo cambia hasta que esta transacción termine, así que sigue
                // valiendo al emitir moverPc. El origen viene de la ruta (la sesión), no de la PC: no hace falta leerla antes. El 409 se responde en su lugar de siempre.
                var alCorriente = await AlCorrienteAsync(sql, sesion.EmpresaId, sucursalOrigenId, ct);
                var pcs = await sql.ListarAsync(
                    "SELECT estado, huella IS NOT NULL, nombre, tipo FROM syn_dispositivo WHERE id = @d AND empresa_id = @e AND sucursal_id = @s FOR UPDATE",
                    l => (Estado: l.GetString(0), ConHuella: l.GetInt64(1) == 1, Nombre: l.GetString(2), Tipo: l.GetString(3)), ct,
                    ("@d", pcId), ("@e", sesion.EmpresaId), ("@s", sucursalOrigenId));
                if (pcs.Count == 0)
                {
                    return Resultado.Fallo<OrdenEmitidaDto>(ErroresSincronizacion.NoExiste("PC"));
                }

                var pcTexto = pcId.ToString("D", System.Globalization.CultureInfo.InvariantCulture);
                var destinoTexto = sucursalDestinoId.ToString("D", System.Globalization.CultureInfo.InvariantCulture);

                // m4 (opción b): la misma clave del mismo usuario y la misma PC devuelve la misma orden, en el estado en que esté (aunque ya se resolviera).
                if (clave is { } k)
                {
                    var previas = await sql.ListarAsync(
                        "SELECT id, estado, vence_en, COALESCE(JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.sucursalDestinoId')), '') FROM syn_orden "
                        + "WHERE empresa_id = @e AND organizacion_id = @o AND sucursal_id = @s AND tipo = @t AND solicitada_por = @u "
                        + "AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.idempotencia')) = @k AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.dispositivoId')) = @d LIMIT 1",
                        l => (Id: l.GetGuid(0), Estado: l.GetString(1), VenceEn: ComandosSql.Fecha(l, 2), Destino: l.GetString(3)), ct,
                        ("@e", sesion.EmpresaId), ("@o", sesion.OrganizacionId), ("@s", sucursalOrigenId), ("@t", TiposDeOrden.MoverPc), ("@u", sesion.UsuarioId),
                        ("@k", k.ToString("D", System.Globalization.CultureInfo.InvariantCulture)), ("@d", pcTexto));
                    if (previas.Count == 1)
                    {
                        return string.Equals(previas[0].Destino, destinoTexto, StringComparison.OrdinalIgnoreCase)
                            ? Resultado.Correcto(new OrdenEmitidaDto(previas[0].Id, sucursalOrigenId, TiposDeOrden.MoverPc, previas[0].Estado, previas[0].VenceEn))
                            : Resultado.Fallo<OrdenEmitidaDto>(ErroresSincronizacion.DatosInvalidos(
                                [new DetalleError("Idempotency-Key", "La clave de idempotencia ya se usó con otra sucursal destino.")]));
                    }
                }

                var destinos = await sql.ListarAsync(
                    "SELECT estado FROM syn_sucursal_enlace WHERE empresa_id = @e AND organizacion_id = @o AND sucursal_id = @d AND estado <> 'revocado' LIMIT 1",
                    l => l.GetString(0), ct, ("@e", sesion.EmpresaId), ("@o", sesion.OrganizacionId), ("@d", sucursalDestinoId));
                if (destinos.Count == 0)
                {
                    return Resultado.Fallo<OrdenEmitidaDto>(ErroresSincronizacion.NoExiste("Sucursal"));
                }

                if (destinos[0] == "suspendido")
                {
                    return Resultado.Fallo<OrdenEmitidaDto>(ErroresSincronizacion.EnlaceSuspendido());
                }

                if (destinos[0] == "porEnlazar")
                {
                    return Resultado.Fallo<OrdenEmitidaDto>(ErroresSincronizacion.EnlaceNoActivo());
                }

                if (pcs[0].Estado != "suspendida")
                {
                    return Resultado.Fallo<OrdenEmitidaDto>(ErroresSincronizacion.TransicionInvalida(Accion, pcs[0].Estado));
                }

                // Sin huella (método anterior) no hay «misma huella» que llevar al destino: se da de alta allá con un código.
                if (!pcs[0].ConHuella)
                {
                    return Resultado.Fallo<OrdenEmitidaDto>(ErroresSincronizacion.TransicionInvalida(Accion, "sin huella"));
                }

                if (!alCorriente)
                {
                    return Resultado.Fallo<OrdenEmitidaDto>(ErroresSincronizacion.ReasignacionNoAlCorriente());
                }

                var ahora = reloj.Ahora;
                var pendientes = await sql.ListarAsync(
                    "SELECT id, vence_en, COALESCE(JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.sucursalDestinoId')), ''), entregada_en IS NULL FROM syn_orden "
                    + "WHERE empresa_id = @e AND organizacion_id = @o AND sucursal_id = @s AND tipo = @t AND estado = 'pendiente' AND vence_en > @ahora "
                    + "AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.dispositivoId')) = @d ORDER BY creado_en DESC, id DESC FOR UPDATE",
                    l => (Id: l.GetGuid(0), VenceEn: ComandosSql.Fecha(l, 1), Destino: l.GetString(2), SinEntregar: l.GetInt64(3) == 1), ct,
                    ("@e", sesion.EmpresaId), ("@o", sesion.OrganizacionId), ("@s", sucursalOrigenId), ("@t", TiposDeOrden.MoverPc), ("@ahora", ahora),
                    ("@d", pcTexto));
                if (pendientes.FirstOrDefault(p => string.Equals(p.Destino, destinoTexto, StringComparison.OrdinalIgnoreCase)) is { Id: var igual, VenceEn: var vence } && igual != Guid.Empty)
                {
                    return Resultado.Correcto(new OrdenEmitidaDto(igual, sucursalOrigenId, TiposDeOrden.MoverPc, EstadosDeOrden.Pendiente, vence));
                }

                // M1: lo que se puede saber del destino antes de que el origen revoque (si falla aquí, no se emite nada y la PC sigue en el origen). El
                // destino vuelve a comprobarlo al recibirla; si allá se rechaza o la orden vence, la PC queda revocada en el origen y se da de alta con un código.
                if (pcs[0].Tipo is "movil" or "tableta")
                {
                    return Resultado.Fallo<OrdenEmitidaDto>(ErroresSincronizacion.TipoNoValido());
                }

                if (await nombres.EnUsoAsync(sesion.EmpresaId, sucursalDestinoId, pcs[0].Nombre, pcId, ct))
                {
                    return Resultado.Fallo<OrdenEmitidaDto>(ErroresSincronizacion.NombreRepetido());
                }

                var cabe = await licencias.PuedeAgregarAsync(CodigosDeTope.Pcs, new LugarDelAlta(sesion.OrganizacionId, sesion.EmpresaId, sucursalDestinoId), repone: false, ct);
                if (!cabe.EsCorrecto)
                {
                    return Resultado.Fallo<OrdenEmitidaDto>(cabe.Error!);
                }

                foreach (var anterior in pendientes.Where(p => p.SinEntregar))
                {
                    await CancelarOrden.CancelarAsync(sql, operacion, sesion, sucursalOrigenId, anterior.Id, TiposDeOrden.MoverPc, ahora, ct);
                }

                object cuerpo = clave is { } conClave
                    ? new { dispositivoId = pcId, sucursalDestinoId, motivo = limpio, idempotencia = conClave }
                    : new { dispositivoId = pcId, sucursalDestinoId, motivo = limpio };
                var emitida = await emitir.EjecutarAsync(sesion, sucursalOrigenId, TiposDeOrden.MoverPc, cuerpo, null, ct);
                if (!emitida.EsCorrecto)
                {
                    return emitida;
                }

                await EscritorDeBitacora.EscribirAsync(
                    operacion, EntidadDeBitacora, pcId, AccionDeBitacora, null,
                    EscritorDeBitacora.Serializar(new Dictionary<string, object?>
                    {
                        ["sucursalOrigenId"] = sucursalOrigenId,
                        ["sucursalDestinoId"] = sucursalDestinoId,
                        ["motivo"] = limpio,
                        ["solicitadaPor"] = sesion.UsuarioId,
                        ["ordenId"] = emitida.Valor.Id,
                    }),
                    sesion.UsuarioId, null, null, ct, sesion.EmpresaId, sucursalOrigenId, ahora);
                return emitida;
            },
            cancelacion);
    }

    /// <summary>
    /// «Al corriente» (DEC-338): el último latido dice que no hay envíos pendientes (<c>pendientes = 0</c>), el central aplicó hasta la secuencia que la sucursal
    /// reportó y la sucursal confirmó todos los cambios del central. Sin latido (valores nulos), no está al corriente. Lectura con bloqueo compartido.
    /// </summary>
    internal static async Task<bool> AlCorrienteAsync(ComandosSql sql, Guid empresaId, Guid sucursalId, CancellationToken ct) =>
        await sql.ContarAsync(
            "SELECT COUNT(*) FROM syn_estado_sucursal e WHERE e.sucursal_id = @s AND e.empresa_id = @e AND e.pendientes = 0 AND e.aplicado_hasta >= e.secuencia_actual "
            + "AND e.cambios_confirmados_hasta >= COALESCE((SELECT c.ultimo FROM syn_cambio_contador c WHERE c.sucursal_id = @s), 0) FOR SHARE",
            ct, ("@s", sucursalId), ("@e", empresaId)) == 1;
}

/// <summary>
/// En el central, dentro de la transacción de <see cref="RecibirResultadoDeOrden"/>, cuando el origen contesta <c>ejecutada</c> a <see cref="TiposDeOrden.MoverPc"/>
/// (IT-858, DEC-338): deja revocada la PC en la copia (la huella queda libre para el destino aunque el evento del origen llegue después) y emite
/// <see cref="TiposDeOrden.RecibirPc"/> a la sucursal destino con un id NUEVO (la copia del central no admite que un id cambie de sucursal), el nombre, el
/// tipo, la protección que contestó el origen y la huella en <c>resumen</c> (se quita del cuerpo al resolverse y nunca sale al portal). Bitácora
/// <c>pc</c>/<c>reasignar_sucursal_confirmada</c> con de dónde viene la PC. Si algo no cuadra no emite nada y deja <c>reasignar_sucursal_detenida</c>.
/// </summary>
internal sealed class ReasignacionAlConfirmarElOrigen(IConexionOperacion operacion, IGeneradorIdentificador identificadores, IOptions<OpcionesDeCambiosYOrdenes> opciones)
{
    public async Task EjecutarAsync(
        ComandosSql sql, IdentidadDelEnlace identidad, Guid ordenId, string cuerpo, Guid solicitadaPor, string? proteccion, DateTimeOffset ahora, CancellationToken ct)
    {
        var leido = JsonElement.Parse(cuerpo);
        if (!leido.TryGetProperty("dispositivoId", out var d) || !d.TryGetGuid(out var pcId)
            || !leido.TryGetProperty("sucursalDestinoId", out var s) || !s.TryGetGuid(out var destinoId))
        {
            await DetenerAsync(Guid.Empty, ordenId, "cuerpo_no_valido", identidad, solicitadaPor, ahora, ct);
            return;
        }

        var motivo = leido.TryGetProperty("motivo", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;
        if (proteccion is not { Length: > 0 and <= 10 })
        {
            await DetenerAsync(pcId, ordenId, "sin_proteccion", identidad, solicitadaPor, ahora, ct);
            return;
        }

        var pcs = await sql.ListarAsync(
            "SELECT nombre, tipo, huella FROM syn_dispositivo WHERE id = @d AND empresa_id = @e AND sucursal_id = @s FOR UPDATE",
            l => (Nombre: l.GetString(0), Tipo: l.GetString(1), Huella: l.IsDBNull(2) ? null : (byte[])l.GetValue(2)), ct,
            ("@d", pcId), ("@e", identidad.EmpresaId), ("@s", identidad.SucursalId));
        if (pcs.Count == 0 || pcs[0].Huella is not { Length: 32 } huella)
        {
            await DetenerAsync(pcId, ordenId, "sin_huella", identidad, solicitadaPor, ahora, ct);
            return;
        }

        var destinos = await sql.ListarAsync(
            "SELECT organizacion_id FROM syn_sucursal_enlace WHERE empresa_id = @e AND organizacion_id = @o AND sucursal_id = @d AND estado <> 'revocado' LIMIT 1",
            l => l.GetGuid(0), ct, ("@e", identidad.EmpresaId), ("@o", identidad.OrganizacionId), ("@d", destinoId));
        if (destinos.Count == 0)
        {
            await DetenerAsync(pcId, ordenId, "destino_sin_enlace", identidad, solicitadaPor, ahora, ct);
            return;
        }

        _ = await sql.EjecutarAsync(
            "UPDATE syn_dispositivo SET estado = 'revocada', actualizado_en = @ahora WHERE id = @d AND empresa_id = @e AND sucursal_id = @s AND estado <> 'revocada'",
            ct, ("@ahora", ahora), ("@d", pcId), ("@e", identidad.EmpresaId), ("@s", identidad.SucursalId));
        var nuevoId = identificadores.Nuevo();
        var ordenDestino = identificadores.Nuevo();
        var cuerpoDestino = JsonSerializer.Serialize(new
        {
            dispositivoId = nuevoId,
            nombre = pcs[0].Nombre,
            tipo = pcs[0].Tipo,
            proteccion,
            resumen = Convert.ToHexString(huella),
            reasignadaDesde = new { dispositivoId = pcId, sucursalId = identidad.SucursalId, ordenId },
            motivo,
        });
        await OrdenesDelCentral.RegistrarAsync(
            sql, ordenDestino, destinos[0], identidad.EmpresaId, destinoId, TiposDeOrden.RecibirPc, cuerpoDestino, solicitadaPor,
            ahora.AddHours(opciones.Value.VigenciaDeOrdenHoras), ahora, ct);
        await EscritorDeBitacora.EscribirAsync(
            operacion, ReasignarPcDeSucursal.EntidadDeBitacora, pcId, ReasignarPcDeSucursal.AccionConfirmada, null,
            EscritorDeBitacora.Serializar(new Dictionary<string, object?>
            {
                ["sucursalOrigenId"] = identidad.SucursalId,
                ["sucursalDestinoId"] = destinoId,
                ["dispositivoIdNuevo"] = nuevoId,
                ["ordenOrigenId"] = ordenId,
                ["ordenDestinoId"] = ordenDestino,
                ["motivo"] = motivo,
            }),
            solicitadaPor, null, null, ct, identidad.EmpresaId, identidad.SucursalId, ahora);
    }

    /// <summary>
    /// M2: «ejecutada» de <see cref="TiposDeOrden.MoverPc"/> cuando el central ya la había vencido. La PC ya no está en el origen: la orden pasa a
    /// <c>ejecutada</c> con detalle <see cref="DetalleTardio"/> (no «vencida»), la copia queda revocada y la bitácora <c>reasignar_sucursal_detenida</c> dice «resultado tardío».
    /// No se emite <see cref="TiposDeOrden.RecibirPc"/>: el portal ya la daba por vencida; se da de alta en el destino con un código.
    /// </summary>
    public const string DetalleTardio = "detenida: resultado tardío";

    public async Task DetenerPorResultadoTardioAsync(
        ComandosSql sql, IdentidadDelEnlace identidad, Guid ordenId, string cuerpo, Guid solicitadaPor, DateTimeOffset ahora, CancellationToken ct)
    {
        const string detalle = DetalleTardio;
        _ = await sql.EjecutarAsync(
            "UPDATE syn_orden SET estado = @estado, detalle = @detalle, version = version + 1 WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
            ct, ("@estado", EstadosDeOrden.Ejecutada), ("@detalle", detalle), ("@id", ordenId), ("@e", identidad.EmpresaId), ("@s", identidad.SucursalId));
        await EscritorDeBitacora.EscribirAsync(
            operacion, EmitirOrden.EntidadDeBitacora, ordenId, "resultado",
            EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["estado"] = EstadosDeOrden.Vencida }),
            EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["estado"] = EstadosDeOrden.Ejecutada, ["detalle"] = detalle, ["enlaceId"] = identidad.EnlaceId }),
            null, null, null, ct, identidad.EmpresaId, identidad.SucursalId, ahora);
        var leido = JsonElement.Parse(cuerpo);
        var pcId = leido.TryGetProperty("dispositivoId", out var d) && d.TryGetGuid(out var g) ? g : Guid.Empty;
        _ = await sql.EjecutarAsync(
            "UPDATE syn_dispositivo SET estado = 'revocada', actualizado_en = @ahora WHERE id = @d AND empresa_id = @e AND sucursal_id = @s AND estado <> 'revocada'",
            ct, ("@ahora", ahora), ("@d", pcId), ("@e", identidad.EmpresaId), ("@s", identidad.SucursalId));
        await DetenerAsync(pcId, ordenId, "resultado_tardio", identidad, solicitadaPor, ahora, ct, "resultado tardío");
    }

    private Task DetenerAsync(
        Guid pcId, Guid ordenId, string causa, IdentidadDelEnlace identidad, Guid solicitadaPor, DateTimeOffset ahora, CancellationToken ct, string? motivo = null) =>
        EscritorDeBitacora.EscribirAsync(
            operacion, ReasignarPcDeSucursal.EntidadDeBitacora, pcId == Guid.Empty ? ordenId : pcId, ReasignarPcDeSucursal.AccionDetenida, null,
            EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["causa"] = causa, ["motivo"] = motivo ?? causa, ["ordenOrigenId"] = ordenId }),
            solicitadaPor, null, null, ct, identidad.EmpresaId, identidad.SucursalId, ahora);
}
