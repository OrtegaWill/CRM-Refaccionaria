using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Estados de una conciliación (SPEC-SYN-002 §8.10): cuadra, alerta (diferencia sin eventos pendientes) o repetir (diferencia con eventos pendientes de aplicar).</summary>
public static class EstadosDeConciliacion
{
    public const string Cuadra = "cuadra";
    public const string Alerta = "alerta";
    public const string Repetir = "repetir";

    /// <summary>Tipo de alerta en la bitácora y en <c>syn_estado_sucursal.alerta</c> (SC-034, T-d).</summary>
    public const string AlertaDeConciliacion = "alerta_conciliacion";

    /// <summary>Renglón de bitácora al apagarse la alerta porque todos los días cuadran (SC-039).</summary>
    public const string AlertaResuelta = "alerta_conciliacion_resuelta";
}

/// <summary>Cuerpo de <c>POST /conciliaciones</c>: el día local cerrado y los totales de cada módulo.</summary>
public sealed record ConciliacionDeSucursal(string? Dia, IReadOnlyList<TotalesDeModuloDto>? Modulos);

/// <summary>Cómo terminó la conciliación de un día en la sucursal.</summary>
public enum VueltaDeConciliacion
{
    SinEnlace,
    Suspendida,
    SinModulos,
    Aplazada,
    Falla,
    Cuadra,
    Alerta,
    Repetir,
}

public sealed record ResultadoDeConciliacion(VueltaDeConciliacion Vuelta, DateOnly? Dia = null, int Diferencias = 0);

/// <summary>
/// Conciliación diaria, lado del central (SPEC-SYN-002 §8.10): compara los totales que manda la sucursal con los de cada módulo del central para ese
/// día. Una diferencia con eventos pendientes de aplicar (<c>syn_bandeja_entrada</c> sin aplicar ni descartar) no es alerta: se marca <c>repetir</c>.
/// Una diferencia sin pendientes es una alerta (bitácora y marca en el estado de la sucursal). Se apaga sola cuando ningún día de la sucursal queda sin
/// cuadrar (SC-039); una petición sin módulos no comprueba nada y no apaga nada. Primer bloqueo: la fila de <c>syn_estado_sucursal</c>.
/// </summary>
public sealed class RecibirConciliacion(IConexionOperacion operacion, IEnumerable<IExportadorDeLineaBase> exportadores, IReloj reloj)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<RespuestaDeLineaBase> EjecutarAsync(IdentidadDelEnlace identidad, ConciliacionDeSucursal peticion, CancellationToken cancelacion)
    {
        if (!DateOnly.TryParseExact(peticion.Dia, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia) || peticion.Modulos is null
            || peticion.Modulos.Any(m => m is null || string.IsNullOrWhiteSpace(m.Modulo) || m.Totales is null))
        {
            return RespuestaDeLineaBase.Sin(400, Dominio.ErroresSincronizacion.PeticionMalFormada());
        }

        var ahora = reloj.Ahora;
        await EstadoDeLaSucursal.AsegurarAsync(operacion, identidad, ahora, cancelacion);
        return (await operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                _ = await sql.ContarAsync("SELECT recibido_hasta FROM syn_estado_sucursal WHERE sucursal_id = @s FOR UPDATE", ct, ("@s", identidad.SucursalId));
                var pendientes = await sql.ContarAsync(
                    "SELECT COUNT(*) FROM syn_bandeja_entrada WHERE sucursal_id = @s AND estado NOT IN ('aplicado', 'descartado')", ct, ("@s", identidad.SucursalId));
                var porModulo = exportadores.ToDictionary(e => e.Modulo, StringComparer.Ordinal);
                var todas = new List<DiferenciaDeTotal>();
                var filas = new List<(string Modulo, string Sucursal, string? Central, IReadOnlyList<DiferenciaDeTotal> Diferencias)>();
                foreach (var modulo in peticion.Modulos)
                {
                    IReadOnlyList<DiferenciaDeTotal> diferencias;
                    string? delCentral = null;
                    if (porModulo.TryGetValue(modulo.Modulo, out var exportador))
                    {
                        var totales = await exportador.TotalesAsync(identidad.SucursalId, dia, dia, ct);
                        delCentral = JsonSerializer.Serialize(totales.Totales, Json);
                        diferencias = ComparadorDeTotales.Comparar(modulo.Modulo, modulo.Totales, totales.Totales);
                    }
                    else
                    {
                        diferencias = [new DiferenciaDeTotal(modulo.Modulo, "sin_exportador", null, null)];
                    }

                    todas.AddRange(diferencias);
                    filas.Add((modulo.Modulo, JsonSerializer.Serialize(modulo.Totales, Json), delCentral, diferencias));
                }

                var estado = todas.Count == 0 ? EstadosDeConciliacion.Cuadra : pendientes > 0 ? EstadosDeConciliacion.Repetir : EstadosDeConciliacion.Alerta;
                var diaRepetido = estado == EstadosDeConciliacion.Alerta && await sql.ContarAsync(
                    "SELECT COUNT(*) FROM syn_conciliacion WHERE sucursal_id = @s AND empresa_id = @e AND dia = @dia AND estado = 'alerta'",
                    ct, ("@s", identidad.SucursalId), ("@e", identidad.EmpresaId), ("@dia", dia.ToDateTime(TimeOnly.MinValue))) > 0;
                foreach (var fila in filas)
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO syn_conciliacion (id, empresa_id, sucursal_id, dia, modulo, totales_sucursal, totales_central, diferencia, estado, creado_en, actualizado_en) "
                        + "VALUES (@id, @e, @s, @dia, @m, @ts, @tc, @d, @estado, @ahora, @ahora) "
                        + "ON DUPLICATE KEY UPDATE totales_sucursal = VALUES(totales_sucursal), totales_central = VALUES(totales_central), diferencia = VALUES(diferencia), "
                        + "estado = VALUES(estado), actualizado_en = VALUES(actualizado_en)",
                        ct, ("@id", Guid.CreateVersion7()), ("@e", identidad.EmpresaId), ("@s", identidad.SucursalId), ("@dia", dia.ToDateTime(TimeOnly.MinValue)), ("@m", fila.Modulo),
                        ("@ts", fila.Sucursal), ("@tc", fila.Central), ("@d", fila.Diferencias.Count == 0 ? null : JsonSerializer.Serialize(fila.Diferencias, Json)),
                        ("@estado", estado), ("@ahora", ahora));
                }

                if (estado == EstadosDeConciliacion.Alerta)
                {
                    await EstadoDeLaSucursal.AlertarConciliacionAsync(
                        operacion, identidad, diaRepetido, new Dictionary<string, object?> { ["dia"] = peticion.Dia, ["diferencias"] = todas.Count }, ahora, ct);
                }
                else if (estado == EstadosDeConciliacion.Cuadra && filas.Count > 0)
                {
                    await EstadoDeLaSucursal.ApagarConciliacionAsync(operacion, identidad, new Dictionary<string, object?> { ["dia"] = peticion.Dia }, ahora, ct);
                }

                return Resultado.Correcto(RespuestaDeLineaBase.Con(new { dia = peticion.Dia, diferencias = todas, estado, repetir = estado == EstadosDeConciliacion.Repetir }));
            },
            cancelacion)).Valor;
    }
}

/// <summary>
/// El cálculo de los totales de un día local cerrado (SPEC-SYN-002 §8.10), compartido por <see cref="ConciliarDelDia"/> y por el comando <c>conciliar-base</c>
/// (IT-836): una sola lógica para que la base de producción y una restaurada se calculen igual. Solo lee, a través de los exportadores que se le dan; no
/// escribe, no publica eventos ni llama al central.
/// </summary>
public static class CalculoDeConciliacion
{
    /// <summary>Los totales de cada módulo para el día, en orden ordinal por módulo.</summary>
    public static async Task<List<TotalesDeModuloDto>> TotalesDelDiaAsync(
        IEnumerable<IExportadorDeLineaBase> exportadores, Guid sucursalId, DateOnly dia, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(exportadores);
        var totales = new List<TotalesDeModuloDto>();
        foreach (var exportador in exportadores.OrderBy(e => e.Modulo, StringComparer.Ordinal))
        {
            totales.Add(new TotalesDeModuloDto(exportador.Modulo, (await exportador.TotalesAsync(sucursalId, dia, dia, cancelacion)).Totales));
        }

        return totales;
    }
}

/// <summary>
/// Hora del último intento de conciliar cada día, termine como termine (IT-1351). Vive en memoria, una por proceso: al reiniciar se pierde y cuesta,
/// a lo más, una vuelta cortada por cada día que falla.
/// </summary>
public sealed class IntentosDeConciliacion
{
    private readonly ConcurrentDictionary<(Guid SucursalId, DateOnly Dia), DateTime> _ultimos = new();

    public void Anotar(Guid sucursalId, DateOnly dia, DateTimeOffset ahora) => _ultimos[(sucursalId, dia)] = ahora.UtcDateTime;

    /// <summary>En UTC, como <c>actualizado_en</c>; nulo si no se ha intentado desde que arrancó el proceso.</summary>
    public DateTime? Ultimo(Guid sucursalId, DateOnly dia) => _ultimos.TryGetValue((sucursalId, dia), out var hora) ? hora : null;
}

/// <summary>
/// Conciliación diaria, lado de la sucursal (SPEC-SYN-002 §8.10): envía los totales del día local cerrado de cada <see cref="IExportadorDeLineaBase"/>
/// (<c>TotalesAsync(sucursal, día, día)</c>). El día lo da la zona de la sucursal (<see cref="IZonaDeLaSucursal"/>: la de la sucursal o, si no la hay,
/// la de la empresa). No concilia con eventos sin enviar ni con una línea base sin resolver: los totales no pueden coincidir todavía. Lo que el central
/// marcó <c>repetir</c> se manda otra vez en la siguiente vuelta, y un día en <c>alerta</c>, a las 24 horas de su último intento (SC-039). Cada vuelta
/// manda primero ayer y como máximo <c>MaximoDeDiasPorVuelta</c> días, y se corta si el central no está disponible (IT-1347).
/// </summary>
public sealed class ConciliarDelDia(
    LlamadasDelEnlace llamadas, IEnumerable<IExportadorDeLineaBase> exportadores, IZonaDeLaSucursal zona, IntentosDeConciliacion intentos)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Lo que se espera para repetir un día en alerta: la tarea pasa cada pocos minutos y sin esto lo reenviaría en cada vuelta.</summary>
    private static readonly TimeSpan EsperaDelDiaEnAlerta = TimeSpan.FromHours(24);

    /// <summary>Tope técnico de días que se intentan en una vuelta (IT-1347); el resto sale en las vueltas siguientes.</summary>
    private const int MaximoDeDiasPorVuelta = 7;

    /// <summary>
    /// El día local cerrado (el de ayer en la zona de la sucursal), los marcados <c>repetir</c> y los que están en <c>alerta</c> desde hace 24 horas o más.
    /// El último intento es el del día, no el de cada módulo: la fila de un módulo que ya no existe no se actualiza y repetiría el día en cada vuelta.
    /// Ayer se envía primero, porque solo se agrega mientras es ayer; después los demás, hasta el máximo por vuelta, por su último intento, el más antiguo
    /// primero (IT-1351): sin intento anotado vale su último guardado y, a igualdad, la fecha. Así, un día que siempre falla no tapa a los demás. La primera
    /// falla por central no disponible termina la vuelta; la falla propia de un día no. Los resultados salen en orden de día.
    /// </summary>
    public async Task<IReadOnlyList<ResultadoDeConciliacion>> EjecutarDelDiaCerradoAsync(CancellationToken cancelacion)
    {
        if (await llamadas.LeerAsync(cancelacion) is not { } enlace)
        {
            return [new ResultadoDeConciliacion(VueltaDeConciliacion.SinEnlace)];
        }

        var hoy = await zona.FechaLocalDeSucursalAsync(enlace.EmpresaId, enlace.SucursalId, llamadas.Reloj.Ahora, cancelacion);
        var elegibles = (await llamadas.Operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await new ComandosSql(llamadas.Operacion).ListarAsync(
                "SELECT dia, MAX(actualizado_en) FROM syn_conciliacion WHERE sucursal_id = @s AND empresa_id = @e GROUP BY dia "
                + "HAVING SUM(estado = 'repetir') > 0 OR (SUM(estado = 'alerta') > 0 AND MAX(actualizado_en) <= @limite)",
                l => (Dia: DateOnly.FromDateTime(l.GetDateTime(0)), Guardado: l.GetDateTime(1)), ct,
                ("@s", enlace.SucursalId), ("@e", enlace.EmpresaId), ("@limite", llamadas.Reloj.Ahora - EsperaDelDiaEnAlerta))),
            cancelacion)).Valor;
        var dias = elegibles.OrderBy(d => intentos.Ultimo(enlace.SucursalId, d.Dia) ?? d.Guardado).ThenBy(d => d.Dia).Select(d => d.Dia).ToList();
        var ayer = hoy.AddDays(-1);
        var tocaAyer = dias.Remove(ayer);
        if (!tocaAyer)
        {
            var yaHecho = (await llamadas.Operacion.EjecutarAsync(
                async ct => Resultado.Correcto(await new ComandosSql(llamadas.Operacion).ContarAsync(
                    "SELECT COUNT(*) FROM syn_conciliacion WHERE sucursal_id = @s AND dia = @d", ct, ("@s", enlace.SucursalId), ("@d", ayer.ToDateTime(TimeOnly.MinValue)))),
                cancelacion)).Valor > 0;
            tocaAyer = !yaHecho;
        }

        if (tocaAyer)
        {
            dias.Insert(0, ayer);
        }

        var resultados = new List<ResultadoDeConciliacion>();
        foreach (var dia in dias.Take(MaximoDeDiasPorVuelta))
        {
            var (resultado, centralNoDisponible) = await IntentarAsync(dia, cancelacion);
            resultados.Add(resultado);
            if (centralNoDisponible)
            {
                break;
            }
        }

        return [.. resultados.OrderBy(r => r.Dia)];
    }

    public async Task<ResultadoDeConciliacion> EjecutarAsync(DateOnly dia, CancellationToken cancelacion) => (await IntentarAsync(dia, cancelacion)).Resultado;

    /// <summary>
    /// Concilia un día. <c>CentralNoDisponible</c> (sin respuesta, tiempo agotado, 429, 502, 503 o 504) distingue la falla que no es de ese día.
    /// </summary>
    private async Task<(ResultadoDeConciliacion Resultado, bool CentralNoDisponible)> IntentarAsync(DateOnly dia, CancellationToken cancelacion)
    {
        if (await llamadas.LeerAsync(cancelacion) is not { } enlace)
        {
            return (new ResultadoDeConciliacion(VueltaDeConciliacion.SinEnlace, dia), false);
        }

        if (enlace.Estado != "enlazado")
        {
            return (new ResultadoDeConciliacion(VueltaDeConciliacion.Suspendida, dia), false);
        }

        var lista = exportadores.OrderBy(e => e.Modulo, StringComparer.Ordinal).ToList();
        if (lista.Count == 0)
        {
            return (new ResultadoDeConciliacion(VueltaDeConciliacion.SinModulos, dia), false);
        }

        var sinEnviar = await llamadas.EventosSinEnviarAsync(enlace.SucursalId, cancelacion);
        if (sinEnviar > 0 || await llamadas.HayLineaBaseSinResolverAsync(enlace.SucursalId, cancelacion))
        {
            return (new ResultadoDeConciliacion(VueltaDeConciliacion.Aplazada, dia), false);
        }

        // Antes de calcular: cuenta como intento aunque el cálculo o la llamada fallen.
        intentos.Anotar(enlace.SucursalId, dia, llamadas.Reloj.Ahora);
        try
        {
            var totales = await CalculoDeConciliacion.TotalesDelDiaAsync(lista, enlace.SucursalId, dia, cancelacion);

            var cuerpo = JsonSerializer.Serialize(new { dia = dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), modulos = totales }, Json);
            var respuesta = await llamadas.LlamarAsync(enlace, "conciliaciones", cuerpo, cancelacion);
            if (respuesta is null)
            {
                return (new ResultadoDeConciliacion(VueltaDeConciliacion.Suspendida, dia), false);
            }

            if (respuesta.Estado == 403 && await llamadas.AnotarEstadoAsync(enlace, respuesta.Codigo, cancelacion))
            {
                return (new ResultadoDeConciliacion(VueltaDeConciliacion.Suspendida, dia), false);
            }

            if (respuesta.Estado != 200)
            {
                await llamadas.FallaAsync(enlace, respuesta.Estado is 429 or 503 ? respuesta.ReintentarTras : null, cancelacion);
                return (new ResultadoDeConciliacion(VueltaDeConciliacion.Falla, dia), respuesta.Estado is 429 or 502 or 503 or 504);
            }

            var cuerpoCentral = JsonElement.Parse(respuesta.Cuerpo);
            var estado = cuerpoCentral.GetProperty("estado").GetString()!;
            var diferencias = cuerpoCentral.GetProperty("diferencias").GetArrayLength();
            await GuardarAsync(enlace, dia, totales, estado, cuerpoCentral.GetProperty("diferencias").GetRawText(), cancelacion);
            var vuelta = estado switch
            {
                EstadosDeConciliacion.Cuadra => VueltaDeConciliacion.Cuadra,
                EstadosDeConciliacion.Alerta => VueltaDeConciliacion.Alerta,
                _ => VueltaDeConciliacion.Repetir,
            };
            return (new ResultadoDeConciliacion(vuelta, dia, diferencias), false);
        }
        catch (Exception ex) when (ex is CentralNoDisponibleException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            await llamadas.FallaAsync(enlace, null, cancelacion);
            return (new ResultadoDeConciliacion(VueltaDeConciliacion.Falla, dia), ex is CentralNoDisponibleException or TaskCanceledException);
        }
    }

    private Task<Resultado> GuardarAsync(EnlaceVigente enlace, DateOnly dia, List<TotalesDeModuloDto> totales, string estado, string diferencias, CancellationToken cancelacion) =>
        llamadas.Operacion.EjecutarAsync(
            async ct =>
            {
                var ahora = llamadas.Reloj.Ahora;
                var sql = new ComandosSql(llamadas.Operacion);
                foreach (var modulo in totales)
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO syn_conciliacion (id, empresa_id, sucursal_id, dia, modulo, totales_sucursal, diferencia, estado, creado_en, actualizado_en) "
                        + "VALUES (@id, @e, @s, @dia, @m, @ts, @d, @estado, @ahora, @ahora) "
                        + "ON DUPLICATE KEY UPDATE totales_sucursal = VALUES(totales_sucursal), diferencia = VALUES(diferencia), estado = VALUES(estado), actualizado_en = VALUES(actualizado_en)",
                        ct, ("@id", Guid.CreateVersion7()), ("@e", enlace.EmpresaId), ("@s", enlace.SucursalId), ("@dia", dia.ToDateTime(TimeOnly.MinValue)), ("@m", modulo.Modulo),
                        ("@ts", JsonSerializer.Serialize(modulo.Totales, Json)), ("@d", diferencias == "[]" ? null : diferencias), ("@estado", estado), ("@ahora", ahora));
                }

                return Resultado.Correcto();
            },
            cancelacion);
}
