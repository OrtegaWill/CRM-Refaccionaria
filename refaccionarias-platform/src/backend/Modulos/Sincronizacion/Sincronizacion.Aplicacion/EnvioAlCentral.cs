using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Respuesta cruda del central a una llamada del enlace: estado, código de error si lo hubo, cuerpo y <c>Retry-After</c>.</summary>
public sealed record RespuestaDelCentral(int Estado, string? Codigo, string Cuerpo, TimeSpan? ReintentarTras);

/// <summary>Motivos por los que el envío se detiene hasta que una persona decida (SPEC-SYN-002 §7.1 y §9.3). Se guardan en <c>syn_enlace.envio_detenido</c>.</summary>
public static class MotivosDeEnvioDetenido
{
    public const string SecuenciaUsada = "secuencia_usada";
    public const string Epoca = "epoca";
    public const string IdentidadDistinta = "identidad_distinta";
    public const string VersionNoSoportada = "version_no_soportada";

    /// <summary>
    /// IT-727b: un enlace «adoptar» creado por el comando <c>enlazar-central</c> no envía nada hasta que la línea base de la historia previa la acepte el central
    /// (SPEC-SYN-002 §8.6). Solo la quita <c>subir-linea-base</c> al aceptarse; rechazar o abandonar la dejan puesta. El latido sigue saliendo.
    /// </summary>
    public const string LineaBasePendiente = "linea_base_pendiente";
}

/// <summary>Resultado de una vuelta del envío o del latido, para el registro y las pruebas.</summary>
public enum VueltaDelEnlace
{
    SinEnlace,
    Ocupada,
    Detenida,
    EnEspera,
    Suspendida,
    Revocada,
    Enviada,
    Falla,
}

/// <summary>Estado del envío que vive en el proceso: el token vigente y el tope de eventos tras un 413. Uno por servidor.</summary>
public sealed class EstadoDelEnvio
{
    private readonly Lock _candado = new();
    private string? _token;
    private DateTimeOffset _venceEn;

    private readonly System.Collections.Concurrent.ConcurrentDictionary<(Guid, string), bool> _anotados = new();

    /// <summary>IT-733: verdadero solo la primera vez por (enlace, motivo) desde que arrancó el proceso: evita una fila de bitácora por latido bajo la retención.</summary>
    public bool AnotarPrimeraVez(Guid enlaceId, string motivo) => _anotados.TryAdd((enlaceId, motivo), true);

    /// <summary>Tope de eventos reducido por un 413; nulo, el de las opciones.</summary>
    public int? TopeReducido { get; set; }

    public string? Token(DateTimeOffset ahora)
    {
        lock (_candado)
        {
            return _token is not null && _venceEn > ahora.AddMinutes(1) ? _token : null;
        }
    }

    public void Guardar(string? token, DateTimeOffset venceEn)
    {
        lock (_candado)
        {
            _token = token;
            _venceEn = venceEn;
        }
    }
}

/// <summary>Aviso de que la bandeja confirmó eventos nuevos: despierta la tarea de envío antes del intervalo (SPEC-SYN-002 §8.1 punto 1).</summary>
public sealed class SenalDeEnvio : IDisposable
{
    private readonly SemaphoreSlim _senal = new(0, 1);

    public void Avisar()
    {
        if (_senal.CurrentCount == 0)
        {
            try
            {
                _senal.Release();
            }
            catch (SemaphoreFullException)
            {
                // Ya había un aviso pendiente.
            }
        }
    }

    public Task<bool> EsperarAsync(TimeSpan tope, CancellationToken cancelacion) => _senal.WaitAsync(tope, cancelacion);

    public void Dispose() => _senal.Dispose();
}

internal sealed record EnlaceVigente(
    Guid Id, Uri Url, Guid OrganizacionId, Guid EmpresaId, Guid SucursalId, int Epoca, long RecibidoHasta, string Estado, string? EnvioDetenido, DateTimeOffset? ReintentarEn, int Fallos);

/// <summary>
/// Lo común del envío y del latido de la sucursal: leer el enlace, obtener el token (desafío firmado con la clave del enlace, ADR-016) y anotar
/// fallas, esperas y cambios de estado en <c>syn_enlace</c>.
/// </summary>
public sealed class LlamadasDelEnlace(
    IConexionOperacion operacion, IClienteDelCentral cliente, IAlmacenDeClaveDelEnlace almacen, EstadoDelEnvio estado, IReloj reloj, IOptions<OpcionesDelEnlace> opciones)
{
    internal const string Bitacora = ReglasDelEnlace.EntidadDeBitacora;

    internal IReloj Reloj => reloj;

    internal IConexionOperacion Operacion => operacion;

    /// <summary>Eventos de la bandeja que la sucursal aún no envía (la conciliación espera a que lleguen al central).</summary>
    internal async Task<long> EventosSinEnviarAsync(Guid sucursalId, CancellationToken cancelacion) =>
        (await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await new ComandosSql(operacion).ContarAsync(
                "SELECT COUNT(*) FROM syn_bandeja_salida WHERE sucursal_id = @s AND estado = 'pendiente'", ct, ("@s", sucursalId))),
            cancelacion)).Valor;

    internal async Task<bool> HayLineaBaseSinResolverAsync(Guid sucursalId, CancellationToken cancelacion) =>
        (await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await new ComandosSql(operacion).ContarAsync(
                "SELECT COUNT(*) FROM syn_linea_base WHERE sucursal_id = @s AND estado = 'preparada'", ct, ("@s", sucursalId))),
            cancelacion)).Valor > 0;

    internal async Task<EnlaceVigente?> LeerAsync(CancellationToken cancelacion) =>
        (await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await new ComandosSql(operacion).PrimeroAsync(
                "SELECT id, url_central, organizacion_id, empresa_id, sucursal_id, epoca, COALESCE(recibido_hasta, 0), estado, envio_detenido, reintentar_en, fallos_seguidos "
                + "FROM syn_enlace WHERE vigente = 1",
                l => new EnlaceVigente(
                    l.GetGuid(0), new Uri(l.GetString(1)), l.GetGuid(2), l.GetGuid(3), l.GetGuid(4), l.GetInt32(5), l.GetInt64(6), l.GetString(7),
                    ComandosSql.TextoONulo(l, 8), ComandosSql.FechaONula(l, 9), l.GetInt32(10)),
                ct)),
            cancelacion)).Valor;

    /// <summary>Llama al central con el token; ante 401 pide otro y repite una vez. Nulo si el enlace quedó suspendido o revocado al pedir el token.</summary>
    internal async Task<RespuestaDelCentral?> LlamarAsync(EnlaceVigente enlace, string ruta, string cuerpo, CancellationToken cancelacion, string metodo = "POST")
    {
        for (var intento = 0; intento < 2; intento++)
        {
            var token = estado.Token(reloj.Ahora) ?? await AccederAsync(enlace, cancelacion);
            if (token is null)
            {
                return null;
            }

            var respuesta = metodo == "POST"
                ? await cliente.LlamarAsync(enlace.Url, ruta, token, cuerpo, cancelacion)
                : await cliente.LlamarAsync(enlace.Url, metodo, ruta, token, cuerpo, cancelacion);
            if (respuesta.Estado != 401)
            {
                return respuesta;
            }

            estado.Guardar(null, default);
        }

        return new RespuestaDelCentral(401, ErroresSincronizacion.CodigoEnlaceNoValido, string.Empty, null);
    }

    private async Task<string?> AccederAsync(EnlaceVigente enlace, CancellationToken cancelacion)
    {
        var desafio = await cliente.LlamarAsync(enlace.Url, "desafios", null, JsonSerializer.Serialize(new { enlaceId = enlace.Id }), cancelacion);
        if (desafio.Estado != 200)
        {
            return await RechazoDeAccesoAsync(enlace, desafio, cancelacion);
        }

        var texto = JsonElement.Parse(desafio.Cuerpo).GetProperty("desafio").GetString()!;
        var privada = await almacen.LeerAsync(cancelacion) ?? throw new CentralNoDisponibleException("No se encontró la clave privada del enlace.");
        using var clave = ECDsa.Create();
        clave.ImportPkcs8PrivateKey(privada, out _);
        var firma = Convert.ToBase64String(clave.SignData(Encoding.UTF8.GetBytes(texto), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var acceso = await cliente.LlamarAsync(enlace.Url, "accesos", null, JsonSerializer.Serialize(new { enlaceId = enlace.Id, desafio = texto, firma }), cancelacion);
        if (acceso.Estado != 200)
        {
            return await RechazoDeAccesoAsync(enlace, acceso, cancelacion);
        }

        var cuerpo = JsonElement.Parse(acceso.Cuerpo);
        var token = cuerpo.GetProperty("token").GetString()!;
        estado.Guardar(token, cuerpo.GetProperty("venceEn").GetDateTimeOffset());
        return token;
    }

    private async Task<string?> RechazoDeAccesoAsync(EnlaceVigente enlace, RespuestaDelCentral respuesta, CancellationToken cancelacion)
    {
        if (respuesta.Estado == 403 && await AnotarEstadoAsync(enlace, respuesta.Codigo, cancelacion))
        {
            return null;
        }

        throw new CentralNoDisponibleException("El central no dio acceso al enlace (" + respuesta.Estado.ToString(CultureInfo.InvariantCulture) + ").");
    }

    /// <summary>403 de enlace suspendido o revocado: la sucursal deja de enviar y lo anota; sigue vendiendo (§7.1). Verdadero si era uno de esos.</summary>
    internal async Task<bool> AnotarEstadoAsync(EnlaceVigente enlace, string? codigo, CancellationToken cancelacion)
    {
        var nuevo = codigo switch
        {
            ErroresSincronizacion.CodigoEnlaceSuspendido => "suspendido",
            ErroresSincronizacion.CodigoEnlaceRevocado => "revocado",
            _ => null,
        };
        if (nuevo is null)
        {
            return false;
        }

        await ActualizarAsync(enlace, "estado = @valor, version = version + 1", ("@valor", nuevo), cancelacion, bitacora: nuevo);
        return true;
    }

    /// <summary>
    /// Detiene el envío hasta que una persona decida, con renglón de bitácora (alerta, SC-034 T-d). IT-733 (DEC-265): no pisa la retención
    /// <c>linea_base_pendiente</c>; el otro motivo queda solo en bitácora y el envío sigue retenido por la línea base.
    /// </summary>
    internal async Task DetenerAsync(EnlaceVigente enlace, string motivo, CancellationToken cancelacion)
    {
        var accion = "envio_detenido_" + motivo;
        var retenido = await operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                var retiene = await sql.ContarAsync(
                    "SELECT COUNT(*) FROM syn_enlace WHERE id = @id AND epoca = @e AND envio_detenido = @r", ct,
                    ("@id", enlace.Id), ("@e", enlace.Epoca), ("@r", MotivosDeEnvioDetenido.LineaBasePendiente)) > 0;
                if (retiene)
                {
                    // La fila no se toca (sin cambio de actualizado_en) y el motivo ajeno se anota UNA vez por motivo y por arranque del proceso (memoria de EstadoDelEnvio), no en cada latido.
                    var anotado = !estado.AnotarPrimeraVez(enlace.Id, motivo);
                    if (!anotado)
                    {
                        await EscritorDeBitacora.EscribirAsync(
                            operacion, Bitacora, enlace.Id, accion, null, EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["valor"] = motivo }),
                            null, null, null, ct, enlace.EmpresaId, enlace.SucursalId, reloj.Ahora);
                    }
                }

                return Resultado.Correcto(retiene);
            },
            cancelacion);
        if (retenido.Valor)
        {
            return;
        }

        await ActualizarAsync(
            enlace, "envio_detenido = CASE WHEN envio_detenido = '" + MotivosDeEnvioDetenido.LineaBasePendiente + "' THEN envio_detenido ELSE @valor END",
            ("@valor", motivo), cancelacion, bitacora: accion, deLaEpoca: true);
    }

    /// <summary>Falla de red o del central: espera creciente con tope y azar (§8.1 punto 4), o la que pidió el central con <c>Retry-After</c>.</summary>
    internal Task FallaAsync(EnlaceVigente enlace, TimeSpan? reintentarTras, CancellationToken cancelacion)
    {
        var o = opciones.Value;
        var fallos = enlace.Fallos + 1;
        var espera = reintentarTras ?? TimeSpan.FromSeconds(
            Math.Min(o.EsperaMaximaSegundos, o.IntervaloSegundos * Math.Pow(2, Math.Min(fallos - 1, 16))) * (0.5 + (Random.Shared.NextDouble() / 2)));
        return ActualizarAsync(
            enlace, "fallos_seguidos = fallos_seguidos + 1, reintentar_en = @valor", ("@valor", reloj.Ahora + espera), cancelacion);
    }

    /// <summary>
    /// Con <c>deLaEpoca</c>, solo si el enlace sigue en la época con que se armó la llamada (IT-618): lo que responde el central sobre una época que
    /// <c>nueva-epoca</c> ya cerró no toca la nueva (un hueco o una detención de la época vieja no se aplican a la renumerada).
    /// </summary>
    internal Task ActualizarAsync(
        EnlaceVigente enlace, string asignaciones, (string, object?) valor, CancellationToken cancelacion, string? bitacora = null, bool deLaEpoca = false) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                var ahora = reloj.Ahora;
                var cambiadas = await new ComandosSql(operacion).EjecutarAsync(
                    "UPDATE syn_enlace SET " + asignaciones + ", actualizado_en = @ahora WHERE id = @id" + (deLaEpoca ? " AND epoca = @epocaDeLaLlamada" : string.Empty),
                    ct, valor, ("@ahora", ahora), ("@id", enlace.Id), ("@epocaDeLaLlamada", enlace.Epoca));
                if (bitacora is not null && cambiadas > 0)
                {
                    await EscritorDeBitacora.EscribirAsync(
                        operacion, Bitacora, enlace.Id, bitacora, null, EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["valor"] = valor.Item2 }),
                        null, null, null, ct, enlace.EmpresaId, enlace.SucursalId, ahora);
                }

                return Resultado.Correcto();
            },
            cancelacion);
}

/// <summary>
/// Una vuelta del envío de la bandeja de salida al central (SPEC-SYN-002 §8.1). Una sola a la vez por servidor (candado con nombre). Lee desde
/// <c>recibido_hasta + 1</c> de la época vigente, en orden, hasta el tope de eventos o de bytes, sin partir una operación salvo que sola exceda
/// el tope. Con la confirmación guarda <c>recibido_hasta</c> y marca <c>enviado</c>; si la respuesta se pierde, la siguiente vuelta reenvía lo mismo.
/// Cada error de la tabla de §7.1 tiene su conducta. Ninguna operación de mostrador espera esta tarea (§4 punto 2).
/// </summary>
public sealed class EnviarAlCentral(LlamadasDelEnlace llamadas, ICandadoPorClave candado, EstadoDelEnvio estado, IOptions<OpcionesDelEnlace> opciones)
{
    public const string Candado = "syn.envio";

    public Task<VueltaDelEnlace> EjecutarAsync(CancellationToken cancelacion) =>
        candado.EnExclusivaAsync(Candado, "servidor", VueltaAsync, VueltaDelEnlace.Ocupada, cancelacion);

    private async Task<VueltaDelEnlace> VueltaAsync(CancellationToken cancelacion)
    {
        if (await llamadas.LeerAsync(cancelacion) is not { } enlace)
        {
            return VueltaDelEnlace.SinEnlace;
        }

        if (enlace.Estado != "enlazado")
        {
            return VueltaDelEnlace.Suspendida;
        }

        if (enlace.EnvioDetenido is not null)
        {
            return VueltaDelEnlace.Detenida;
        }

        if (enlace.ReintentarEn is { } cuando && cuando > llamadas.Reloj.Ahora)
        {
            return VueltaDelEnlace.EnEspera;
        }

        // SYN-04 (SPEC-SYN-002 §8.6): con una línea base preparada o en subida, lo de secuencia ≤ corte ya viaja en ella; el envío espera a que el central
        // la acepte (entonces empieza en corte + 1) o a que se abandone, para no duplicar la historia.
        if (await llamadas.HayLineaBaseSinResolverAsync(enlace.SucursalId, cancelacion))
        {
            return VueltaDelEnlace.EnEspera;
        }

        try
        {
            return await EnviarAsync(enlace, cancelacion);
        }
        catch (Exception ex) when (ex is CentralNoDisponibleException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            await llamadas.FallaAsync(enlace, null, cancelacion);
            return VueltaDelEnlace.Falla;
        }
    }

    private async Task<VueltaDelEnlace> EnviarAsync(EnlaceVigente enlace, CancellationToken cancelacion)
    {
        var recibido = enlace.RecibidoHasta;
        while (true)
        {
            var tope = estado.TopeReducido ?? opciones.Value.EventosPorLote;
            var (cuerpo, cuantos) = await LoteAsync(enlace, recibido, tope, cancelacion);
            if (cuantos == 0)
            {
                return VueltaDelEnlace.Enviada;
            }

            var respuesta = await llamadas.LlamarAsync(enlace, "eventos", cuerpo, cancelacion);
            if (respuesta is null)
            {
                return VueltaDelEnlace.Suspendida;
            }

            switch (respuesta.Estado, respuesta.Codigo)
            {
                case (200, _):
                    recibido = await ConfirmarAsync(enlace, JsonElement.Parse(respuesta.Cuerpo), cancelacion);
                    estado.TopeReducido = null;
                    if (await EpocaCambioAsync(enlace, cancelacion))
                    {
                        return VueltaDelEnlace.Enviada;
                    }

                    continue;
                case (409, ErroresSincronizacion.CodigoLoteConHueco):
                    // El central perdió algo (restauración): se reenvía desde lo que tiene (§7.1). Un hueco nunca se salta.
                    recibido = JsonElement.Parse(respuesta.Cuerpo).GetProperty("recibidoHasta").GetInt64();
                    await llamadas.ActualizarAsync(enlace, "recibido_hasta = @valor", ("@valor", recibido), cancelacion, deLaEpoca: true);
                    if (await EpocaCambioAsync(enlace, cancelacion))
                    {
                        return VueltaDelEnlace.Enviada;
                    }

                    continue;
                case (413, _) when cuantos > 1:
                    estado.TopeReducido = Math.Max(1, cuantos / 2);
                    continue;
                case (403, _) when await llamadas.AnotarEstadoAsync(enlace, respuesta.Codigo, cancelacion):
                    return VueltaDelEnlace.Suspendida;
                case (403, ErroresSincronizacion.CodigoIdentidadDistinta):
                    await llamadas.DetenerAsync(enlace, MotivosDeEnvioDetenido.IdentidadDistinta, cancelacion);
                    return VueltaDelEnlace.Detenida;
                case (409, ErroresSincronizacion.CodigoSecuenciaUsada):
                    await llamadas.DetenerAsync(enlace, MotivosDeEnvioDetenido.SecuenciaUsada, cancelacion);
                    return VueltaDelEnlace.Detenida;
                case (409, ErroresSincronizacion.CodigoLoteDeOtraEpoca):
                    // Época que ya no es la vigente (este es el servidor viejo, o se restauró sin correr nueva-epoca, §8.9): se detiene y se conserva todo.
                    await llamadas.DetenerAsync(enlace, MotivosDeEnvioDetenido.Epoca, cancelacion);
                    return VueltaDelEnlace.Detenida;
                case (422, ErroresSincronizacion.CodigoVersionNoSoportada):
                    await llamadas.DetenerAsync(enlace, MotivosDeEnvioDetenido.VersionNoSoportada, cancelacion);
                    return VueltaDelEnlace.Detenida;
                default:
                    await llamadas.FallaAsync(enlace, respuesta.Estado is 429 or 503 ? respuesta.ReintentarTras : null, cancelacion);
                    return VueltaDelEnlace.Falla;
            }
        }
    }

    /// <summary>IT-618: <c>nueva-epoca</c> corrió mientras la llamada viajaba; la vuelta termina y la siguiente envía la época nueva desde su inicio.</summary>
    private async Task<bool> EpocaCambioAsync(EnlaceVigente enlace, CancellationToken cancelacion) =>
        await llamadas.LeerAsync(cancelacion) is not { } actual || actual.Epoca != enlace.Epoca;

    private async Task<long> ConfirmarAsync(EnlaceVigente enlace, JsonElement cuerpo, CancellationToken cancelacion)
    {
        var recibido = cuerpo.GetProperty("recibidoHasta").GetInt64();
        var aplicado = cuerpo.GetProperty("aplicadoHasta").GetInt64();
        var purgable = cuerpo.GetProperty("purgableHasta").GetInt64();
        _ = await llamadas.Operacion.EjecutarAsync(
            async ct =>
            {
                var ahora = llamadas.Reloj.Ahora;
                var sql = new ComandosSql(llamadas.Operacion);
                _ = await sql.EjecutarAsync(
                    "UPDATE syn_enlace SET recibido_hasta = @r, aplicado_hasta = @a, purgable_hasta = @p, ultima_llamada_en = @ahora, fallos_seguidos = 0, reintentar_en = NULL, "
                    + "actualizado_en = @ahora WHERE id = @id AND epoca = @ep",
                    ct, ("@r", recibido), ("@a", aplicado), ("@p", purgable), ("@ahora", ahora), ("@id", enlace.Id), ("@ep", enlace.Epoca));
                _ = await sql.EjecutarAsync(
                    "UPDATE syn_bandeja_salida SET estado = 'enviado', enviado_en = @ahora WHERE sucursal_id = @s AND epoca = @ep AND secuencia <= @r AND estado = 'pendiente'",
                    ct, ("@ahora", ahora), ("@s", enlace.SucursalId), ("@ep", enlace.Epoca), ("@r", recibido));
                return Resultado.Correcto();
            },
            cancelacion);
        return recibido;
    }

    /// <summary>
    /// Arma el lote: desde <paramref name="recibido"/> + 1, hasta <paramref name="tope"/> eventos o el tope de bytes del cuerpo completo. Si el
    /// siguiente evento es de la misma operación que el último, recorta hasta el inicio de esa operación, salvo que sola exceda el tope.
    /// </summary>
    private async Task<(string Cuerpo, int Cuantos)> LoteAsync(EnlaceVigente enlace, long recibido, int tope, CancellationToken cancelacion)
    {
        var filas = (await llamadas.Operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await new ComandosSql(llamadas.Operacion).ListarAsync(
                "SELECT id, secuencia, operacion_id, tipo, version_tipo, cuerpo, ocurrio_en, creado_por, dispositivo_id FROM syn_bandeja_salida "
                + "WHERE sucursal_id = @s AND epoca = @ep AND secuencia > @r ORDER BY secuencia LIMIT @n",
                l => (Operacion: ComandosSql.GuidONulo(l, 2), Sobre: JsonSerializer.Serialize(
                    new SobreDeEnlace(
                        l.GetGuid(0), l.GetString(3), l.GetInt32(4), enlace.OrganizacionId, enlace.EmpresaId, enlace.SucursalId, ComandosSql.GuidONulo(l, 8),
                        ComandosSql.GuidONulo(l, 7), ComandosSql.GuidONulo(l, 2), enlace.Epoca, l.GetInt64(1), ComandosSql.Fecha(l, 6), JsonElement.Parse(l.GetString(5))),
                    JsonOpciones)),
                ct, ("@s", enlace.SucursalId), ("@ep", enlace.Epoca), ("@r", recibido), ("@n", tope + 1))),
            cancelacion)).Valor;
        if (filas.Count == 0)
        {
            return (string.Empty, 0);
        }

        var inicio = "{\"epoca\":" + enlace.Epoca.ToString(CultureInfo.InvariantCulture) + ",\"desde\":" + (recibido + 1).ToString(CultureInfo.InvariantCulture) + ",\"eventos\":[";
        var bytes = Encoding.UTF8.GetByteCount(inicio) + 2;
        var cuantos = 0;
        while (cuantos < Math.Min(tope, filas.Count))
        {
            var siguiente = Encoding.UTF8.GetByteCount(filas[cuantos].Sobre) + (cuantos == 0 ? 0 : 1);
            if (cuantos > 0 && bytes + siguiente > opciones.Value.BytesPorLote)
            {
                break;
            }

            bytes += siguiente;
            cuantos++;
        }

        // Nunca partir una operación (§8.1 punto 2), salvo que sola exceda el tope.
        if (cuantos < filas.Count && filas[cuantos].Operacion is { } op && filas[cuantos - 1].Operacion == op)
        {
            var primero = cuantos - 1;
            while (primero > 0 && filas[primero - 1].Operacion == op)
            {
                primero--;
            }

            if (primero > 0)
            {
                cuantos = primero;
            }
        }

        return (inicio + string.Join(",", filas.Take(cuantos).Select(f => f.Sobre)) + "]}", cuantos);
    }

    internal static readonly JsonSerializerOptions JsonOpciones = new(JsonSerializerDefaults.Web);
}

/// <summary>
/// Latido de la sucursal (SPEC-SYN-002 §7.1 y §9.3): va aparte del envío y sigue aunque no haya nada que enviar. Informa la secuencia, lo
/// pendiente y la hora local; con la respuesta guarda lo recibido, lo aplicado y lo purgable, y mide el desfase contra la hora del central: si pasa
/// de <c>syn.reloj.desfase_maximo_segundos</c>, lo marca en <c>syn_enlace</c> y deja bitácora (SC-034, T-d). Un enlace suspendido que vuelve a
/// dar acceso queda enlazado otra vez. Disco y respaldo se envían nulos: su medición llega con el instalador del central (pendiente).
/// </summary>
public sealed class EnviarLatido(LlamadasDelEnlace llamadas, IOptions<OpcionesDelEnlace> opciones)
{
    public const string AccionDesfase = "desfase_reloj";

    public async Task<VueltaDelEnlace> EjecutarAsync(CancellationToken cancelacion)
    {
        if (await llamadas.LeerAsync(cancelacion) is not { } enlace)
        {
            return VueltaDelEnlace.SinEnlace;
        }

        // Detenido por época (IT-618): el central ya la cerró; repetir el latido solo repetiría el 409. Lo destraba nueva-epoca o una persona.
        if (enlace.EnvioDetenido == MotivosDeEnvioDetenido.Epoca)
        {
            return VueltaDelEnlace.Detenida;
        }

        try
        {
            var (secuencia, pendientes, versiones) = (await llamadas.Operacion.EjecutarAsync(
                async ct =>
                {
                    var sql = new ComandosSql(llamadas.Operacion);
                    var ultima = await sql.ContarAsync("SELECT COALESCE(MAX(ultima_secuencia), 0) FROM syn_bandeja_contador WHERE sucursal_id = @s", ct, ("@s", enlace.SucursalId));
                    var sinEnviar = await sql.ContarAsync("SELECT COUNT(*) FROM syn_bandeja_salida WHERE sucursal_id = @s AND estado = 'pendiente'", ct, ("@s", enlace.SucursalId));
                    return Resultado.Correcto((ultima, sinEnviar, await VersionesParaElLatido.LeerAsync(sql, enlace.SucursalId, ct)));
                },
                cancelacion)).Valor;

            // Versiones (SYN-05, IT-503): la activa de cada ámbito y las rechazadas con su motivo, para que el portal las muestre (§8.5 punto 4). Las que
            // esperan confirmación (IT-705) van en CADA latido mientras esperen: es un estado, no un evento.
            var cuerpo = JsonSerializer.Serialize(
                new
                {
                    epoca = enlace.Epoca,
                    version = EnlazarSucursal.VersionDeLaAplicacion,
                    secuenciaActual = secuencia,
                    pendientes,
                    versiones = versiones.Activas,
                    rechazadas = versiones.Rechazadas,
                    enEspera = versiones.EnEspera,
                    reloj = llamadas.Reloj.Ahora,
                    disco = (object?)null,
                    respaldo = (object?)null,
                },
                EnviarAlCentral.JsonOpciones);
            var respuesta = await llamadas.LlamarAsync(enlace, "latido", cuerpo, cancelacion);
            if (respuesta is null)
            {
                return VueltaDelEnlace.Suspendida;
            }

            if (respuesta.Estado == 403 && await llamadas.AnotarEstadoAsync(enlace, respuesta.Codigo, cancelacion))
            {
                return VueltaDelEnlace.Suspendida;
            }

            if (respuesta.Estado == 409 && respuesta.Codigo == ErroresSincronizacion.CodigoLoteDeOtraEpoca)
            {
                // IT-618 (§8.9): el central ya cerró esta época; el servidor viejo deja de enviar y no recibe órdenes ni cambios.
                await llamadas.DetenerAsync(enlace, MotivosDeEnvioDetenido.Epoca, cancelacion);
                return VueltaDelEnlace.Detenida;
            }

            if (respuesta.Estado != 200)
            {
                await llamadas.FallaAsync(enlace, respuesta.Estado is 429 or 503 ? respuesta.ReintentarTras : null, cancelacion);
                return VueltaDelEnlace.Falla;
            }

            await GuardarAsync(enlace, JsonElement.Parse(respuesta.Cuerpo), versiones.Ids, cancelacion);
            return VueltaDelEnlace.Enviada;
        }
        catch (Exception ex) when (ex is CentralNoDisponibleException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            await llamadas.FallaAsync(enlace, null, cancelacion);
            return VueltaDelEnlace.Falla;
        }
    }

    private Task<Resultado> GuardarAsync(EnlaceVigente enlace, JsonElement cuerpo, IReadOnlyList<Guid> rechazadasInformadas, CancellationToken cancelacion) =>
        llamadas.Operacion.EjecutarAsync(
            async ct =>
            {
                var ahora = llamadas.Reloj.Ahora;
                var desfase = (int)Math.Round((ahora - cuerpo.GetProperty("horaCentral").GetDateTimeOffset()).TotalSeconds, MidpointRounding.AwayFromZero);
                var marca = Math.Abs(desfase) > opciones.Value.DesfaseMaximoSegundos;
                _ = await new ComandosSql(llamadas.Operacion).EjecutarAsync(
                    "UPDATE syn_enlace SET aplicado_hasta = @a, purgable_hasta = @p, desfase_segundos = @d, ultima_llamada_en = @ahora, fallos_seguidos = 0, reintentar_en = NULL, "
                    + "estado = IF(estado = 'suspendido', 'enlazado', estado), actualizado_en = @ahora WHERE id = @id AND epoca = @ep",
                    ct, ("@a", cuerpo.GetProperty("aplicadoHasta").GetInt64()), ("@p", cuerpo.GetProperty("purgableHasta").GetInt64()), ("@d", marca ? desfase : null),
                    ("@ahora", ahora), ("@id", enlace.Id), ("@ep", enlace.Epoca));
                await VersionesParaElLatido.GuardarAsync(new ComandosSql(llamadas.Operacion), enlace.Id, rechazadasInformadas, cuerpo, ct);

                // Cambios y órdenes (SYN-06, IT-584): si hay cambios para bajar y las órdenes recibidas (cada una se guarda una sola vez).
                await CambiosYOrdenesParaElLatido.GuardarAsync(new ComandosSql(llamadas.Operacion), enlace, cuerpo, ahora, ct);
                if (marca)
                {
                    await EscritorDeBitacora.EscribirAsync(
                        llamadas.Operacion, LlamadasDelEnlace.Bitacora, enlace.Id, AccionDesfase, null,
                        EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["desfaseSegundos"] = desfase }), null, null, null, ct, enlace.EmpresaId, enlace.SucursalId, ahora);
                }

                return Resultado.Correcto();
            },
            cancelacion);
}

/// <summary>
/// Estado del enlace para la barra superior (<c>GET /syn/estado</c>; SPEC-SYN-002 §10, SC-034 T-k): <c>no-configurado</c> sin enlace;
/// <c>enlazado</c>; <c>sin-conexion</c> si la última llamada falló; <c>suspendido</c>; <c>revocado</c> si el último enlace se revocó.
/// </summary>
public sealed class ConsultarEstadoDelEnlace(IConexionOperacion operacion)
{
    public async Task<EstadoDeConexionDto> EjecutarAsync(CancellationToken cancelacion)
    {
        var fila = (await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await new ComandosSql(operacion).PrimeroAsync(
                "SELECT estado, fallos_seguidos FROM syn_enlace ORDER BY vigente IS NULL, creado_en DESC, id DESC LIMIT 1", l => new FilaDeEstado(l.GetString(0), l.GetInt32(1)), ct)),
            cancelacion)).Valor;
        var central = fila switch
        {
            null => ConsultarEstadoDeConexion.CentralNoConfigurado,
            { Estado: "enlazado", Fallos: > 0 } => "sin-conexion",
            { Estado: var e } => e,
        };
        return new EstadoDeConexionDto(ConsultarEstadoDeConexion.Desconocido, central);
    }

    private sealed record FilaDeEstado(string Estado, int Fallos);
}
