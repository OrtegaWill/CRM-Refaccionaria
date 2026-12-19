using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>
/// Parámetros de la línea base y de la conciliación (SPEC-SYN-002 §8.6, §8.10). Ninguno es dato del negocio: valores técnicos revisables.
/// </summary>
public sealed class OpcionesDeLineaBase
{
    public const string Seccion = "Plataforma:Sincronizacion:LineaBase";

    /// <summary>
    /// Límite de velocidad de subida en bytes por segundo (§8.6 paso 4). 0 = sin tope: el valor es D-02, «pendiente de dato»; no se inventa uno.
    /// </summary>
    public long BytesPorSegundo { get; set; }

    /// <summary>Si la tarea del servidor sube sola la línea base de un enlace «adoptar». Apagada: la dispara el procedimiento de alta (SYN-05, portal).</summary>
    public bool LineaBaseAutomatica { get; set; }

    /// <summary>Si la tarea del servidor concilia sola el día local cerrado (§8.10).</summary>
    public bool ConciliacionAutomatica { get; set; } = true;

    /// <summary>Cada cuánto despierta la tarea de conciliación (parámetro técnico).</summary>
    public int IntervaloDeConciliacionSegundos { get; set; } = 900;

    /// <summary>Hora local (HH:mm) desde la que se concilia el día cerrado: «cada noche» (§8.10). Parámetro técnico revisable.</summary>
    public string HoraDeConciliacion { get; set; } = "02:00";
}

/// <summary>
/// Punto de control de la toma de la línea base: se avisa justo después de anotar el corte y antes de exportar. Lo usan las pruebas de carrera
/// (CP-SYN-71) para liberar ventas detenidas en ese instante; en producción no hay observadores.
/// </summary>
public interface IObservadorDeLineaBase
{
    Task DespuesDelCorteAsync(long corte, CancellationToken cancelacion);
}

/// <summary>Una línea base preparada en la sucursal: identificador, corte y número de partes.</summary>
public sealed record LineaBaseTomada(Guid Id, long Corte, int Partes);

/// <summary>Totales de un módulo tal como viajan y se guardan: <c>{ modulo, totales }</c>.</summary>
public sealed record TotalesDeModuloDto(string Modulo, IReadOnlyDictionary<string, decimal> Totales);

/// <summary>
/// Toma la línea base de la sucursal que ya opera (SPEC-SYN-002 §8.6 pasos 3 y 4; ADR-017). Abre una lectura consistente (REPEATABLE READ con
/// <c>START TRANSACTION WITH CONSISTENT SNAPSHOT</c>) sobre la conexión de la operación: el <b>corte</b> es la última secuencia confirmada
/// (<c>syn_bandeja_contador</c>) leída en esa misma lectura, y cada <see cref="IExportadorDeLineaBase"/> exporta y totaliza por la misma
/// conexión, así que ve exactamente lo mismo. Las partes se guardan como <c>preparada</c> para que reanudar suba la misma instantánea. La
/// venta no se detiene: lo confirmado después del corte viaja por eventos. Antes de que el central acepte, abandonar no deja efecto.
/// Los exportadores deben leer por <see cref="IConexionOperacion"/> y no abrir otra conexión: es la única forma de ver la lectura consistente.
/// </summary>
public sealed class TomarLineaBase(
    IConexionOperacion operacion, IEnumerable<IExportadorDeLineaBase> exportadores, IEnumerable<IObservadorDeLineaBase> observadores,
    IGeneradorIdentificador identificadores, IReloj reloj)
{
    /// <summary>Los totales de «todo el historial» que se piden a los exportadores: <see cref="DateOnly.MinValue"/> a <see cref="DateOnly.MaxValue"/>.</summary>
    public static readonly DateOnly Desde = DateOnly.MinValue;

    public static readonly DateOnly Hasta = DateOnly.MaxValue;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record EnlaceParaBase(Guid Organizacion, Guid Empresa, Guid Sucursal, int Epoca, long Recibido, string Estado, string Modo);

    public async Task<Resultado<LineaBaseTomada>> EjecutarAsync(CancellationToken cancelacion)
    {
        var sql = new ComandosSql(operacion);
        var enlace = await sql.PrimeroAsync(
            "SELECT organizacion_id, empresa_id, sucursal_id, epoca, COALESCE(recibido_hasta, 0), estado, modo FROM syn_enlace WHERE vigente = 1",
            l => new EnlaceParaBase(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetInt32(3), l.GetInt64(4), l.GetString(5), l.GetString(6)),
            cancelacion);
        if (enlace is not { } e || e.Estado != "enlazado" || e.Modo != "adoptar")
        {
            return Resultado.Fallo<LineaBaseTomada>(ErroresSincronizacion.LineaBaseNoAplica());
        }

        if (e.Recibido > 0)
        {
            return Resultado.Fallo<LineaBaseTomada>(ErroresSincronizacion.LineaBaseYaHayEnvio());
        }

        // En el orden de registro de los módulos (CORE, CAT, INV…), que es el de sus dependencias: el central carga las partes en este orden y lo referido
        // llega antes que quien lo refiere (la empresa y los usuarios antes que el catálogo, los productos antes que el inventario; IT-524).
        var lista = exportadores.ToList();
        if (lista.Count == 0)
        {
            return Resultado.Fallo<LineaBaseTomada>(ErroresSincronizacion.LineaBaseSinExportadores());
        }

        var ahora = reloj.Ahora;
        var id = identificadores.Nuevo();

        // Repetir desde cero: la anterior sin aceptar se abandona (no deja efecto en la sucursal).
        _ = await sql.EjecutarAsync(
            "UPDATE syn_linea_base SET estado = 'abandonada', cerrada_en = @ahora, actualizado_en = @ahora, version = version + 1 WHERE sucursal_id = @s AND estado = 'preparada'",
            cancelacion, ("@ahora", ahora), ("@s", e.Sucursal));
        _ = await sql.EjecutarAsync(
            "UPDATE syn_linea_base_parte SET contenido = '' WHERE linea_base_id IN (SELECT id FROM syn_linea_base WHERE sucursal_id = @s AND estado = 'abandonada')", cancelacion, ("@s", e.Sucursal));

        _ = await sql.EjecutarAsync("SET TRANSACTION ISOLATION LEVEL REPEATABLE READ", cancelacion);
        _ = await sql.EjecutarAsync("START TRANSACTION WITH CONSISTENT SNAPSHOT", cancelacion);
        try
        {
            // El corte se lee DENTRO de la lectura consistente: lo que se confirme después no entra a la línea base ni se cuenta en el corte.
            var corte = await sql.ContarAsync(
                "SELECT COALESCE(MAX(ultima_secuencia), 0) FROM syn_bandeja_contador WHERE sucursal_id = @s", cancelacion, ("@s", e.Sucursal));
            foreach (var observador in observadores)
            {
                await observador.DespuesDelCorteAsync(corte, cancelacion);
            }

            _ = await sql.EjecutarAsync(
                "INSERT INTO syn_linea_base (id, organizacion_id, empresa_id, sucursal_id, epoca, corte, partes, totales, estado, creado_en, actualizado_en) "
                + "VALUES (@id, @o, @e, @s, @ep, @corte, 0, '[]', 'preparada', @ahora, @ahora)",
                cancelacion, ("@id", id), ("@o", e.Organizacion), ("@e", e.Empresa), ("@s", e.Sucursal), ("@ep", e.Epoca), ("@corte", corte), ("@ahora", ahora));

            var numero = 0;
            foreach (var exportador in lista)
            {
                await foreach (var bloque in exportador.ExportarAsync(e.Empresa, e.Sucursal, cancelacion))
                {
                    numero++;
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO syn_linea_base_parte (linea_base_id, numero, modulo, numero_modulo, resumen, contenido, confirmada) VALUES (@id, @n, @m, @nm, @r, @c, 0)",
                        cancelacion, ("@id", id), ("@n", numero), ("@m", bloque.Modulo), ("@nm", bloque.Numero), ("@r", ResumenDe(bloque.Contenido)), ("@c", bloque.Contenido));
                }
            }

            var totales = new List<TotalesDeModuloDto>();
            foreach (var exportador in lista)
            {
                var t = await exportador.TotalesAsync(e.Sucursal, Desde, Hasta, cancelacion);
                totales.Add(new TotalesDeModuloDto(exportador.Modulo, t.Totales));
            }

            _ = await sql.EjecutarAsync(
                "UPDATE syn_linea_base SET partes = @n, totales = @t WHERE id = @id", cancelacion, ("@n", numero), ("@t", JsonSerializer.Serialize(totales, Json)), ("@id", id));
            _ = await sql.EjecutarAsync("COMMIT", cancelacion);
            return Resultado.Correcto(new LineaBaseTomada(id, corte, numero));
        }
        catch
        {
            await RevertirSinLanzarAsync(sql);
            throw;
        }
    }

    public static byte[] ResumenDe(string contenido) => SHA256.HashData(Encoding.UTF8.GetBytes(contenido));

    public static string Hex(byte[] resumen) => Convert.ToHexStringLower(resumen);

    private static async Task RevertirSinLanzarAsync(ComandosSql sql)
    {
        try
        {
            _ = await sql.EjecutarAsync("ROLLBACK", CancellationToken.None);
        }
        catch (Exception ex) when (ex is MySqlConnector.MySqlException or InvalidOperationException)
        {
            // La conexión murió: la base ya revirtió la lectura.
        }
    }
}

/// <summary>Cómo terminó una vuelta de subida de la línea base.</summary>
public enum VueltaDeLineaBase
{
    SinEnlace,
    Suspendida,
    SinLineaBase,
    Falla,
    Aceptada,
    Rechazada,
    Abandonada,
}

public sealed record ResultadoDeSubida(VueltaDeLineaBase Vuelta, long? Corte = null, string? Diferencias = null);

/// <summary>
/// Sube la línea base preparada al central (SPEC-SYN-002 §8.6 pasos 4 y 5): abre (<c>POST /linea-base</c>, idempotente: el central dice qué partes
/// ya tiene), sube en orden las que faltan con su resumen (<c>PUT …/partes/{n}</c>; con el límite de velocidad parametrizado), y cierra
/// (<c>POST …/cerrar</c>). Con cuadre, guarda <c>recibido_hasta = corte</c> y marca enviado lo de secuencia ≤ corte: el envío empieza en corte + 1.
/// Sin cuadre, la línea base queda <c>rechazada</c> con las diferencias y se repite tomando otra. Una falla de red deja todo para reanudar.
/// </summary>
public sealed class SubirLineaBase(LlamadasDelEnlace llamadas, IOptions<OpcionesDeLineaBase> opciones)
{
    private sealed record Local(Guid Id, int Epoca, long Corte, int Partes, string Totales);

    public async Task<ResultadoDeSubida> EjecutarAsync(CancellationToken cancelacion)
    {
        if (await llamadas.LeerAsync(cancelacion) is not { } enlace)
        {
            return new ResultadoDeSubida(VueltaDeLineaBase.SinEnlace);
        }

        if (enlace.Estado != "enlazado")
        {
            return new ResultadoDeSubida(VueltaDeLineaBase.Suspendida);
        }

        var local = (await llamadas.Operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await new ComandosSql(llamadas.Operacion).PrimeroAsync(
                "SELECT id, epoca, corte, partes, CAST(totales AS CHAR) FROM syn_linea_base WHERE sucursal_id = @s AND estado = 'preparada'",
                l => new Local(l.GetGuid(0), l.GetInt32(1), l.GetInt64(2), l.GetInt32(3), l.GetString(4)), ct, ("@s", enlace.SucursalId))),
            cancelacion)).Valor;
        if (local is null)
        {
            return new ResultadoDeSubida(VueltaDeLineaBase.SinLineaBase);
        }

        try
        {
            return await SubirAsync(enlace, local, cancelacion);
        }
        catch (Exception ex) when (ex is CentralNoDisponibleException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            await llamadas.FallaAsync(enlace, null, cancelacion);
            return new ResultadoDeSubida(VueltaDeLineaBase.Falla);
        }
    }

    private async Task<ResultadoDeSubida> SubirAsync(EnlaceVigente enlace, Local local, CancellationToken cancelacion)
    {
        var apertura = JsonSerializer.Serialize(
            new { id = local.Id, epoca = local.Epoca, corte = local.Corte, partes = local.Partes, totales = JsonElement.Parse(local.Totales) }, EnviarAlCentral.JsonOpciones);
        var abierta = await llamadas.LlamarAsync(enlace, "linea-base", apertura, cancelacion);
        if (abierta is { Estado: 409, Codigo: ErroresSincronizacion.CodigoLineaBaseYaHayEnvio })
        {
            // El central ya recibió eventos de esta sucursal mientras se exportaba la base: la historia ya subió por eventos, la línea base no aplica.
            // Es un fin, no una falla: se abandona en local (sin efectos) para que el envío siga y la tarea no reintente.
            await CerrarLocalAsync(local, "abandonada", null, null, enlace, cancelacion);
            return new ResultadoDeSubida(VueltaDeLineaBase.Abandonada);
        }

        if (await FallaDeRespuestaAsync(enlace, abierta, 200, cancelacion) is { } falla)
        {
            return falla;
        }

        var recibidas = JsonElement.Parse(abierta!.Cuerpo).GetProperty("recibidas").EnumerateArray().Select(x => x.GetInt32()).ToHashSet();
        var sql = new ComandosSql(llamadas.Operacion);
        var partes = (await llamadas.Operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await sql.ListarAsync(
                "SELECT numero, modulo, numero_modulo, resumen FROM syn_linea_base_parte WHERE linea_base_id = @id ORDER BY numero",
                l => (Numero: l.GetInt32(0), Modulo: l.GetString(1), NumeroModulo: l.GetInt32(2), Resumen: (byte[])l.GetValue(3)), ct, ("@id", local.Id))),
            cancelacion)).Valor;
        foreach (var parte in partes)
        {
            if (recibidas.Contains(parte.Numero))
            {
                continue;
            }

            var contenido = (await llamadas.Operacion.EjecutarAsync(
                async ct => Resultado.Correcto((string?)await sql.EscalarAsync(
                    "SELECT contenido FROM syn_linea_base_parte WHERE linea_base_id = @id AND numero = @n", ct, ("@id", local.Id), ("@n", parte.Numero)) ?? string.Empty),
                cancelacion)).Valor;
            var cuerpo = JsonSerializer.Serialize(
                new { modulo = parte.Modulo, numero = parte.NumeroModulo, resumen = TomarLineaBase.Hex(parte.Resumen), contenido }, EnviarAlCentral.JsonOpciones);
            if (opciones.Value.BytesPorSegundo > 0)
            {
                // Límite de velocidad (§8.6 paso 4): tras cada parte se espera lo que su tamaño pide a esa velocidad.
                await Task.Delay(TimeSpan.FromSeconds((double)Encoding.UTF8.GetByteCount(cuerpo) / opciones.Value.BytesPorSegundo), cancelacion);
            }

            var respuesta = await llamadas.LlamarAsync(enlace, $"linea-base/{local.Id}/partes/{parte.Numero.ToString(CultureInfo.InvariantCulture)}", cuerpo, cancelacion, "PUT");
            if (await FallaDeRespuestaAsync(enlace, respuesta, 200, cancelacion) is { } fallo)
            {
                return fallo;
            }
        }

        var cierre = await llamadas.LlamarAsync(enlace, $"linea-base/{local.Id}/cerrar", "{}", cancelacion);
        if (cierre is { Estado: 422, Codigo: ErroresSincronizacion.CodigoLineaBaseNoCuadra })
        {
            var diferencias = JsonElement.Parse(cierre.Cuerpo).GetProperty("diferencias").GetRawText();
            await CerrarLocalAsync(local, "rechazada", null, diferencias, enlace, cancelacion);
            return new ResultadoDeSubida(VueltaDeLineaBase.Rechazada, local.Corte, diferencias);
        }

        if (await FallaDeRespuestaAsync(enlace, cierre, 200, cancelacion) is { } cerrada)
        {
            return cerrada;
        }

        await CerrarLocalAsync(local, "aceptada", local.Corte, null, enlace, cancelacion);
        return new ResultadoDeSubida(VueltaDeLineaBase.Aceptada, local.Corte);
    }

    private async Task<ResultadoDeSubida?> FallaDeRespuestaAsync(EnlaceVigente enlace, RespuestaDelCentral? respuesta, int esperado, CancellationToken cancelacion)
    {
        if (respuesta is null)
        {
            return new ResultadoDeSubida(VueltaDeLineaBase.Suspendida);
        }

        if (respuesta.Estado == esperado)
        {
            return null;
        }

        if (respuesta.Estado == 403 && await llamadas.AnotarEstadoAsync(enlace, respuesta.Codigo, cancelacion))
        {
            return new ResultadoDeSubida(VueltaDeLineaBase.Suspendida);
        }

        await llamadas.FallaAsync(enlace, respuesta.Estado is 429 or 503 ? respuesta.ReintentarTras : null, cancelacion);
        return new ResultadoDeSubida(VueltaDeLineaBase.Falla);
    }

    /// <summary>
    /// Aceptada: en una transacción, la línea base queda aceptada, el enlace sabe que el central tiene todo hasta el corte y lo ya cubierto por la
    /// línea base se marca enviado (la purga lo cuenta). Rechazada: solo el estado y las diferencias.
    /// </summary>
    private Task<Resultado> CerrarLocalAsync(Local local, string estado, long? corte, string? diferencias, EnlaceVigente enlace, CancellationToken cancelacion) =>
        llamadas.Operacion.EjecutarAsync(
            async ct =>
            {
                var ahora = llamadas.Reloj.Ahora;
                var sql = new ComandosSql(llamadas.Operacion);
                _ = await sql.EjecutarAsync(
                    "UPDATE syn_linea_base SET estado = @estado, diferencias = @d, cerrada_en = @ahora, actualizado_en = @ahora, version = version + 1 WHERE id = @id",
                    ct, ("@estado", estado), ("@d", diferencias), ("@ahora", ahora), ("@id", local.Id));
                if (estado == "abandonada")
                {
                    _ = await sql.EjecutarAsync("UPDATE syn_linea_base_parte SET contenido = '' WHERE linea_base_id = @id", ct, ("@id", local.Id));
                }

                if (corte is { } c)
                {
                    _ = await sql.EjecutarAsync(
                        "UPDATE syn_enlace SET recibido_hasta = @c, envio_detenido = CASE WHEN envio_detenido = @retencion THEN NULL ELSE envio_detenido END, ultima_llamada_en = @ahora, fallos_seguidos = 0, reintentar_en = NULL, actualizado_en = @ahora WHERE id = @id",
                        ct, ("@c", c), ("@retencion", MotivosDeEnvioDetenido.LineaBasePendiente), ("@ahora", ahora), ("@id", enlace.Id));
                    _ = await sql.EjecutarAsync(
                        "UPDATE syn_bandeja_salida SET estado = 'enviado', enviado_en = @ahora WHERE sucursal_id = @s AND epoca = @ep AND secuencia <= @c AND estado = 'pendiente'",
                        ct, ("@ahora", ahora), ("@s", enlace.SucursalId), ("@ep", enlace.Epoca), ("@c", c));
                    _ = await sql.EjecutarAsync("UPDATE syn_linea_base_parte SET contenido = '' WHERE linea_base_id = @id", ct, ("@id", local.Id));
                }

                return Resultado.Correcto();
            },
            cancelacion);
}

/// <summary>Abandona la línea base preparada (§8.6: antes de la versión 1 todo se puede abandonar sin efectos en la sucursal): solo cambia su propio estado.</summary>
public sealed class AbandonarLineaBase(IConexionOperacion operacion, IReloj reloj)
{
    public async Task<int> EjecutarAsync(CancellationToken cancelacion) =>
        (await operacion.EjecutarAsync(
            async ct =>
            {
                var ahora = reloj.Ahora;
                var sql = new ComandosSql(operacion);
                var n = await sql.EjecutarAsync(
                    "UPDATE syn_linea_base SET estado = 'abandonada', cerrada_en = @ahora, actualizado_en = @ahora, version = version + 1 WHERE estado = 'preparada' AND sucursal_id = (SELECT sucursal_id FROM syn_enlace WHERE vigente = 1 LIMIT 1)", ct, ("@ahora", ahora));
                _ = await sql.EjecutarAsync(
                    "UPDATE syn_linea_base_parte SET contenido = '' WHERE linea_base_id IN (SELECT id FROM syn_linea_base WHERE estado = 'abandonada' AND sucursal_id = (SELECT sucursal_id FROM syn_enlace WHERE vigente = 1 LIMIT 1))", ct);
                return Resultado.Correcto(n);
            },
            cancelacion)).Valor;
}

/// <summary>Cómo terminó <c>subir-linea-base</c>: la falla de regla (sin tocar nada) o la vuelta de la subida, con el corte, las partes y las diferencias.</summary>
public sealed record ResultadoDeLineaBaseAlAdoptar(ErrorRegla? Error, ResultadoDeSubida? Subida, long Corte, int Partes, bool Reanudada, bool YaAceptada = false);

/// <summary>
/// Camino del comando <c>subir-linea-base</c> (IT-727b; SPEC-SYN-002 §8.6 pasos 3 a 6; DEC-265): con un enlace vigente, enlazado y «adoptar», reanuda la línea base
/// preparada o toma una nueva, y la sube. Al aceptarse, <see cref="SubirLineaBase"/> quita la retención y fija <c>recibido_hasta = corte</c> en la misma
/// transacción; rechazada o abandonada, la retención sigue y no sale ningún evento desde la secuencia 1.
/// </summary>
public static class LineaBaseAlAdoptar
{
    private sealed record Estado(Guid Sucursal, string EstadoDelEnlace, string Modo);

    private sealed record Preparada(long Corte, int Partes);

    public static async Task<ResultadoDeLineaBaseAlAdoptar> EjecutarAsync(
        IConexionOperacion operacion, TomarLineaBase tomar, SubirLineaBase subir, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(operacion);
        ArgumentNullException.ThrowIfNull(tomar);
        ArgumentNullException.ThrowIfNull(subir);
        var sql = new ComandosSql(operacion);
        var enlace = (await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await sql.PrimeroAsync(
                "SELECT sucursal_id, estado, modo FROM syn_enlace WHERE vigente = 1", l => new Estado(l.GetGuid(0), l.GetString(1), l.GetString(2)), ct)),
            cancelacion)).Valor;
        if (enlace is not { EstadoDelEnlace: "enlazado", Modo: "adoptar" } e)
        {
            return new ResultadoDeLineaBaseAlAdoptar(ErroresSincronizacion.LineaBaseNoAplica(), null, 0, 0, false);
        }

        var preparada = await PreparadaAsync(operacion, sql, e.Sucursal, cancelacion);
        var reanudada = preparada is not null;
        if (preparada is null)
        {
            var tomada = await tomar.EjecutarAsync(cancelacion);
            if (!tomada.EsCorrecto)
            {
                // Correrlo otra vez con la línea base ya aceptada y sin retención no es un error: el envío por eventos ya está activo.
                var aceptada = tomada.Error!.Codigo == ErroresSincronizacion.CodigoLineaBaseYaHayEnvio && (await operacion.EjecutarAsync(
                    async ct => Resultado.Correcto(await sql.ContarAsync(
                        "SELECT COUNT(*) FROM syn_linea_base WHERE sucursal_id = @s AND estado = 'aceptada' "
                        + "AND (SELECT COUNT(*) FROM syn_enlace WHERE vigente = 1 AND envio_detenido = @r) = 0", ct,
                        ("@s", e.Sucursal), ("@r", MotivosDeEnvioDetenido.LineaBasePendiente))),
                    cancelacion)).Valor > 0;
                return new ResultadoDeLineaBaseAlAdoptar(aceptada ? null : tomada.Error, null, 0, 0, false, aceptada);
            }

            preparada = new Preparada(tomada.Valor.Corte, tomada.Valor.Partes);
        }

        var subida = await subir.EjecutarAsync(cancelacion);
        return new ResultadoDeLineaBaseAlAdoptar(null, subida, preparada.Corte, preparada.Partes, reanudada);
    }

    private static async Task<Preparada?> PreparadaAsync(IConexionOperacion operacion, ComandosSql sql, Guid sucursal, CancellationToken cancelacion)
    {
        return (await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await sql.PrimeroAsync(
                "SELECT corte, partes FROM syn_linea_base WHERE sucursal_id = @s AND estado = 'preparada'", l => new Preparada(l.GetInt64(0), l.GetInt32(1)), ct, ("@s", sucursal))),
            cancelacion)).Valor;
    }
}
