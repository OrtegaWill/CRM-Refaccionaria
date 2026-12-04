using Microsoft.Extensions.Options;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Aplicacion.Transversales;

/// <summary>
/// Tareas programadas en lo mínimo (SPEC-CORE-002 §8): registrar cada ejecución con su resultado. Una tarea que falla se registra y no
/// detiene al servidor; el estado del respaldo se lee de aquí.
/// </summary>
public sealed class TareasProgramadas(IConexionOperacion operacion, ComandosSql sql, IReloj reloj, IGeneradorIdentificador identificadores) : ITareasProgramadas
{
    public async Task<bool> EjecutarAsync(string tarea, Func<CancellationToken, Task<string?>> trabajo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(trabajo);
        var inicio = reloj.Ahora;
        try
        {
            var detalle = await trabajo(cancelacion);
            await RegistrarAsync(tarea, true, detalle, inicio, reloj.Ahora, cancelacion);
            return true;
        }
        // Solo la parada del servidor se propaga: un tiempo agotado dentro de la tarea también es una falla.
        catch (Exception ex) when (ex is not OperationCanceledException || !cancelacion.IsCancellationRequested)
        {
            await RegistrarAsync(tarea, false, ex.GetType().Name, inicio, reloj.Ahora, cancelacion);
            return false;
        }
    }

    public async Task RegistrarAsync(string tarea, bool correcta, string? detalle, DateTimeOffset inicio, DateTimeOffset fin, CancellationToken cancelacion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tarea);
        _ = await operacion.EjecutarAsync(
            async ct =>
            {
                _ = await sql.EjecutarAsync(
                    "INSERT INTO core_tarea_ejecucion (id, tarea, inicio_en, fin_en, resultado, detalle, creado_en) VALUES (@id, @t, @i, @f, @r, @d, @ahora)",
                    ct, ("@id", identificadores.Nuevo()), ("@t", tarea), ("@i", inicio), ("@f", fin), ("@r", correcta ? "correcto" : "fallido"),
                    ("@d", detalle is { Length: > 500 } ? detalle[..500] : detalle), ("@ahora", reloj.Ahora));
                return Resultado.Correcto();
            },
            cancelacion);
    }
}

/// <summary>Última falla de una tarea programada cuya ejecución más reciente falló.</summary>
public sealed record TareaFallidaDto(string Tarea, DateTimeOffset FalloEn, string? Detalle);

public sealed record EstadoDeRespaldoDto(
    DateTimeOffset? UltimoRespaldoEn, string Resultado, string Semaforo, double? DiscoUsoPorcentaje, IReadOnlyList<TareaFallidaDto> TareasFallidas);

/// <summary>
/// Estado del respaldo (SPEC-CORE-002 §5.1 y §8): el semáforo está en rojo si el último respaldo falló, si nunca hubo uno o si tiene más de
/// 26 horas (DEC-121, SC-012). Lo calcula el servidor; la interfaz no lo recalcula. Con él viajan las demás tareas programadas cuya última
/// ejecución falló (§8, CP-CORE-56); una ejecución correcta posterior la quita de la lista y el registro queda en la tabla.
/// </summary>
public sealed class ConsultarEstadoDeRespaldo(ComandosSql sql, IReloj reloj, IMedidorDeDisco disco, IOptions<OpcionesDeArchivos> archivos)
{
    public const string Tarea = "respaldo";
    public static readonly TimeSpan Antiguedad = TimeSpan.FromHours(26);

    public async Task<EstadoDeRespaldoDto> EjecutarAsync(CancellationToken cancelacion)
    {
        var ultimas = await sql.ListarAsync(
            "SELECT resultado, fin_en FROM core_tarea_ejecucion WHERE tarea = @t ORDER BY fin_en DESC, id DESC LIMIT 1",
            l => (Resultado: l.GetString(0), Fin: ComandosSql.Fecha(l, 1)),
            cancelacion,
            ("@t", Tarea));
        var correcto = await sql.ListarAsync(
            "SELECT fin_en FROM core_tarea_ejecucion WHERE tarea = @t AND resultado = 'correcto' ORDER BY fin_en DESC LIMIT 1",
            l => ComandosSql.Fecha(l, 0),
            cancelacion,
            ("@t", Tarea));
        var uso = disco.PorcentajeDeUso(archivos.Value.Ruta);
        var fallidas = await TareasFallidasAsync(cancelacion);
        if (ultimas.Count == 0)
        {
            return new EstadoDeRespaldoDto(null, "sin-respaldo", "rojo", uso, fallidas);
        }

        var ultimo = ultimas[0];
        var rojo = ultimo.Resultado != "correcto" || reloj.Ahora - ultimo.Fin > Antiguedad;
        return new EstadoDeRespaldoDto(correcto.Count > 0 ? correcto[0] : null, ultimo.Resultado == "correcto" ? "correcto" : "fallido", rojo ? "rojo" : "verde", uso, fallidas);
    }

    // El respaldo no se repite aquí: tiene su propio semáforo.
    private async Task<IReadOnlyList<TareaFallidaDto>> TareasFallidasAsync(CancellationToken cancelacion) =>
        await sql.ListarAsync(
            "SELECT e.tarea, e.fin_en, e.detalle FROM (SELECT DISTINCT tarea FROM core_tarea_ejecucion WHERE tarea <> @t) n " +
            "JOIN core_tarea_ejecucion e ON e.id = (SELECT x.id FROM core_tarea_ejecucion x WHERE x.tarea = n.tarea ORDER BY x.fin_en DESC, x.id DESC LIMIT 1) " +
            "WHERE e.resultado = 'fallido' ORDER BY e.tarea",
            l => new TareaFallidaDto(l.GetString(0), ComandosSql.Fecha(l, 1), l.IsDBNull(2) ? null : l.GetString(2)),
            cancelacion,
            ("@t", Tarea));
}
