using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Cómo terminó <c>recuperar-del-central</c>.</summary>
public enum FinDeRecuperacion
{
    /// <summary>Sin enlace vigente: nada que pedir.</summary>
    SinEnlace,

    /// <summary>El enlace no tiene época nueva (bitácora <c>enlace</c>/<c>epoca_nueva</c>): nada que pedir.</summary>
    SinEpocaNueva,

    /// <summary>Todas las páginas guardadas.</summary>
    Completa,

    /// <summary>Otra recuperación corre en este servidor.</summary>
    Ocupada,

    /// <summary>El latido o una página fallaron (red, 4xx/5xx, enlace suspendido o época rechazada). Lo guardado se queda; repetir sigue desde ahí.</summary>
    Falla,

    /// <summary>Una página trajo un sobre de otra organización, empresa o sucursal, o fuera de orden: esa página no se guardó.</summary>
    SobreAjeno,
}

/// <summary>Resultado de <c>recuperar-del-central</c>: cómo terminó, cuántos eventos guardó esta corrida y desde dónde pidió.</summary>
public sealed record ResultadoDeRecuperacion(FinDeRecuperacion Fin, long Guardados, int DesdeEpoca, long DesdeSecuencia, string? Detalle = null);

/// <summary>
/// En la sucursal: baja y guarda lo que perdió al restaurar un respaldo (SPEC-SYN-002 §8.9 punto 3; IT-649). Comando <c>recuperar-del-central</c>, a mano
/// (D1). Envía un latido (el central adopta la época nueva) y pide <c>GET /recuperacion</c> desde el corte hasta <c>siguiente</c> nulo. El corte sale de
/// la última bitácora <c>enlace</c>/<c>epoca_nueva</c> (época y última secuencia anteriores), leída por <see cref="IConsultaDeHistorial"/> de CORE.
/// Cada página se guarda en <c>syn_bandeja_entrada</c> como <c>recibido</c> en UNA transacción, sin pasar por la bandeja de salida (sin eco al central).
/// Reanudable: sigue desde el mayor (época, secuencia) ya guardado de épocas anteriores a la vigente, así que repetir no duplica. Un sobre de otra
/// organización, empresa o sucursal (o fuera de orden) deja su página sin guardar. Al terminar, bitácora <c>enlace</c>/<c>recuperacion</c>.
/// Aplicar lo guardado, folios y tarea automática: fuera (B2b en adelante).
/// </summary>
public sealed class RecuperarDelCentral(
    LlamadasDelEnlace llamadas, EnviarLatido latido, IConsultaDeHistorial historial, ICandadoPorClave candado, IOptions<OpcionesDelEnlace> opciones)
{
    public const string Candado = "syn.recuperacion";

    public const string AccionDeBitacora = "recuperacion";

    /// <summary>
    /// Mismo resumen que guarda el central al recibir (<c>RecepcionDelCentral</c>): SHA-256 del sobre normalizado por MySQL. Se repite aquí a propósito:
    /// el central no lo envía y el texto de aquel archivo no es de esta iteración.
    /// </summary>
    private const string Normalizado =
        "JSON_OBJECT('id', {0}id, 'tipo', {0}tipo, 'version', {0}version, 'dispositivoId', {0}dispositivo, 'usuarioId', {0}usuario, "
        + "'operacionId', {0}operacionTexto, 'epoca', {0}epoca, 'secuencia', {0}secuencia, 'ocurrio', {0}ocurrioTexto, 'datos', CAST({0}datos AS JSON))";

    private sealed record Pagina(IReadOnlyList<SobreDeEnlace> Eventos, PosicionDeRecuperacion? Siguiente);

    public async Task<ResultadoDeRecuperacion> EjecutarAsync(CancellationToken cancelacion)
    {
        if (await llamadas.LeerAsync(cancelacion) is not { } enlace)
        {
            return new ResultadoDeRecuperacion(FinDeRecuperacion.SinEnlace, 0, 0, 0);
        }

        if (await CorteAsync(enlace, cancelacion) is not { } corte)
        {
            return new ResultadoDeRecuperacion(FinDeRecuperacion.SinEpocaNueva, 0, 0, 0);
        }

        return await candado.EnExclusivaAsync(
            Candado, enlace.SucursalId.ToString(), ct => RecuperarAsync(enlace, corte, ct), new ResultadoDeRecuperacion(FinDeRecuperacion.Ocupada, 0, 0, 0), cancelacion);
    }

    /// <summary>La época y la última secuencia que tenía el respaldo, de la bitácora <c>epoca_nueva</c> más reciente del enlace. Nulo si no hay.</summary>
    private async Task<(int Epoca, long Secuencia)?> CorteAsync(EnlaceVigente enlace, CancellationToken cancelacion)
    {
        const int PorPagina = 200;
        for (var saltar = 0; ; saltar += PorPagina)
        {
            var (registros, total) = (await llamadas.Operacion.EjecutarAsync(
                async ct => Resultado.Correcto(await historial.ListarAsync(enlace.EmpresaId, ReglasDelEnlace.EntidadDeBitacora, enlace.Id, null, null, saltar, PorPagina, ct)),
                cancelacion)).Valor;
            if (registros.FirstOrDefault(r => r.Accion == AbrirEpocaNueva.AccionDeBitacora) is { ValoresAnteriores: { } anteriores })
            {
                return (anteriores.GetProperty("epoca").GetInt32(), anteriores.GetProperty("ultimaSecuencia").GetInt64());
            }

            if (registros.Count == 0 || saltar + registros.Count >= total)
            {
                return null;
            }
        }
    }

    private async Task<ResultadoDeRecuperacion> RecuperarAsync(EnlaceVigente enlace, (int Epoca, long Secuencia) corte, CancellationToken cancelacion)
    {
        // Lo ya guardado de épocas anteriores a la vigente: si pasa del corte, se sigue desde ahí (reanudar sin duplicar).
        var guardado = (await llamadas.Operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await new ComandosSql(llamadas.Operacion).ListarAsync(
                "SELECT epoca, secuencia FROM syn_bandeja_entrada WHERE sucursal_id = @s AND empresa_id = @e AND epoca < @vigente ORDER BY epoca DESC, secuencia DESC LIMIT 1",
                l => (Epoca: l.GetInt32(0), Secuencia: l.GetInt64(1)), ct, ("@s", enlace.SucursalId), ("@e", enlace.EmpresaId), ("@vigente", enlace.Epoca))),
            cancelacion)).Valor;
        var desde = guardado is [var g] && Despues(g, corte) ? g : corte;

        var vuelta = await latido.EjecutarAsync(cancelacion);
        if (vuelta != VueltaDelEnlace.Enviada)
        {
            return new ResultadoDeRecuperacion(FinDeRecuperacion.Falla, 0, desde.Epoca, desde.Secuencia, "latido: " + vuelta.ToString());
        }

        var limite = opciones.Value.EventosPorLote;
        var posicion = desde;
        long guardados = 0;
        try
        {
            while (true)
            {
                var ruta = "recuperacion?epoca=" + posicion.Epoca.ToString(CultureInfo.InvariantCulture) + "&secuencia=" + posicion.Secuencia.ToString(CultureInfo.InvariantCulture)
                    + "&limite=" + limite.ToString(CultureInfo.InvariantCulture);
                var respuesta = await llamadas.LlamarAsync(enlace, ruta, "{}", cancelacion, "GET");
                if (respuesta is null || respuesta.Estado != 200)
                {
                    return new ResultadoDeRecuperacion(
                        FinDeRecuperacion.Falla, guardados, desde.Epoca, desde.Secuencia, respuesta is null ? "enlace suspendido o revocado" : respuesta.Estado.ToString(CultureInfo.InvariantCulture) + " " + respuesta.Codigo);
                }

                var pagina = JsonSerializer.Deserialize<Pagina>(respuesta.Cuerpo, EnviarAlCentral.JsonOpciones)
                    ?? throw new JsonException("La página de recuperación vino vacía.");
                if (Ajeno(enlace, posicion, pagina) is { } motivo)
                {
                    return new ResultadoDeRecuperacion(FinDeRecuperacion.SobreAjeno, guardados, desde.Epoca, desde.Secuencia, motivo);
                }

                if (pagina.Eventos.Count > 0)
                {
                    await GuardarAsync(enlace, pagina.Eventos, cancelacion);
                    guardados += pagina.Eventos.Count;
                    posicion = (pagina.Eventos[^1].Epoca, pagina.Eventos[^1].Secuencia);
                }

                if (pagina.Siguiente is null)
                {
                    break;
                }

                // Una página no vacía avanza hasta su último evento; si el central pide seguir desde otra posición, sigue la suya, pero nunca hacia atrás.
                var siguiente = (pagina.Siguiente.Epoca, pagina.Siguiente.Secuencia);
                if (!Despues(siguiente, posicion) && siguiente != posicion)
                {
                    return new ResultadoDeRecuperacion(FinDeRecuperacion.SobreAjeno, guardados, desde.Epoca, desde.Secuencia, "siguiente hacia atrás");
                }

                if (pagina.Eventos.Count == 0 && siguiente == posicion)
                {
                    return new ResultadoDeRecuperacion(FinDeRecuperacion.Falla, guardados, desde.Epoca, desde.Secuencia, "página vacía sin avance");
                }

                posicion = siguiente;
            }
        }
        catch (Exception ex) when (ex is CentralNoDisponibleException or HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return new ResultadoDeRecuperacion(FinDeRecuperacion.Falla, guardados, desde.Epoca, desde.Secuencia, ex.GetType().Name);
        }

        await llamadas.Operacion.EjecutarAsync(
            async ct =>
            {
                await EscritorDeBitacora.EscribirAsync(
                    llamadas.Operacion, ReglasDelEnlace.EntidadDeBitacora, enlace.Id, AccionDeBitacora,
                    EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["epoca"] = desde.Epoca, ["secuencia"] = desde.Secuencia }),
                    EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["total"] = guardados, ["epoca"] = posicion.Epoca, ["secuencia"] = posicion.Secuencia }),
                    null, null, null, ct, enlace.EmpresaId, enlace.SucursalId, llamadas.Reloj.Ahora);
                return Resultado.Correcto();
            },
            cancelacion);
        return new ResultadoDeRecuperacion(FinDeRecuperacion.Completa, guardados, desde.Epoca, desde.Secuencia);
    }

    private static bool Despues((int Epoca, long Secuencia) a, (int Epoca, long Secuencia) b) => a.Epoca > b.Epoca || (a.Epoca == b.Epoca && a.Secuencia > b.Secuencia);

    /// <summary>Por qué la página no se puede guardar: un sobre de otra identidad, de la época vigente o posterior, o que no sigue en orden. Nulo si está bien.</summary>
    private static string? Ajeno(EnlaceVigente enlace, (int Epoca, long Secuencia) desde, Pagina pagina)
    {
        var anterior = desde;
        foreach (var e in pagina.Eventos)
        {
            if (e.OrganizacionId != enlace.OrganizacionId || e.EmpresaId != enlace.EmpresaId || e.SucursalId != enlace.SucursalId)
            {
                return "sobre de otra identidad: " + e.Id.ToString();
            }

            if (e.Epoca >= enlace.Epoca || e.Epoca < 1 || e.Secuencia < 1 || !Despues((e.Epoca, e.Secuencia), anterior))
            {
                return "sobre fuera de orden: " + e.Id.ToString();
            }

            anterior = (e.Epoca, e.Secuencia);
        }

        return null;
    }

    /// <summary>Una página, en UNA transacción: o quedan todos sus eventos o ninguno. Escribe directo en la bandeja de entrada: nada sale hacia el central.</summary>
    private async Task GuardarAsync(EnlaceVigente enlace, IReadOnlyList<SobreDeEnlace> eventos, CancellationToken cancelacion)
    {
        var ahora = llamadas.Reloj.Ahora;
        var hecho = await llamadas.Operacion.EjecutarAsync(
            async ct =>
            {
                var texto = new StringBuilder(
                    "INSERT INTO syn_bandeja_entrada (id, organizacion_id, empresa_id, sucursal_id, epoca, secuencia, operacion_id, tipo, version_tipo, cuerpo, resumen, "
                    + "ocurrio_en, usuario_id, dispositivo_id, recibido_en, estado) VALUES ");
                var parametros = new List<(string, object?)> { ("@org", enlace.OrganizacionId), ("@emp", enlace.EmpresaId), ("@suc", enlace.SucursalId), ("@ahora", ahora) };
                for (var i = 0; i < eventos.Count; i++)
                {
                    var e = eventos[i];
                    var p = "@p" + i.ToString(CultureInfo.InvariantCulture);
                    _ = texto.Append(i == 0 ? string.Empty : ", ")
                        .Append(CultureInfo.InvariantCulture, $"({p}idBinario, @org, @emp, @suc, {p}epoca, {p}secuencia, {p}operacionBinario, {p}tipo, {p}version, {p}datos, ")
                        .Append("UNHEX(SHA2(CAST(").Append(Normalizado.Replace("{0}", p, StringComparison.Ordinal)).Append(" AS CHAR), 256)), ")
                        .Append(CultureInfo.InvariantCulture, $"{p}ocurrio, {p}usuarioBinario, {p}dispositivoBinario, @ahora, 'recibido')");
                    parametros.AddRange(
                    [
                        (p + "id", e.Id.ToString()), (p + "tipo", e.Tipo), (p + "version", e.Version), (p + "dispositivo", e.DispositivoId?.ToString()),
                        (p + "usuario", e.UsuarioId?.ToString()), (p + "operacionTexto", e.OperacionId?.ToString()), (p + "epoca", e.Epoca), (p + "secuencia", e.Secuencia),
                        (p + "ocurrioTexto", e.Ocurrio.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture)), (p + "datos", e.Datos.GetRawText()),
                        (p + "idBinario", e.Id), (p + "operacionBinario", e.OperacionId), (p + "usuarioBinario", e.UsuarioId), (p + "dispositivoBinario", e.DispositivoId),
                        (p + "ocurrio", e.Ocurrio.UtcDateTime),
                    ]);
                }

                _ = await new ComandosSql(llamadas.Operacion).EjecutarAsync(texto.ToString(), ct, [.. parametros]);
                return Resultado.Correcto();
            },
            cancelacion);
        if (!hecho.EsCorrecto)
        {
            throw new InvalidOperationException("No se guardó la página de recuperación: " + hecho.Error?.Codigo);
        }
    }
}
