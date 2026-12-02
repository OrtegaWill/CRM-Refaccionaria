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
        catch (Exception ex) when (ex is not OperationCanceledException)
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

public sealed record EstadoDeRespaldoDto(DateTimeOffset? UltimoRespaldoEn, string Resultado, string Semaforo, double? DiscoUsoPorcentaje);

/// <summary>
/// Estado del respaldo (SPEC-CORE-002 §5.1 y §8): el semáforo está en rojo si el último respaldo falló, si nunca hubo uno o si tiene más de
/// 26 horas (DEC-121, SC-012). Lo calcula el servidor; la interfaz no lo recalcula.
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
        if (ultimas.Count == 0)
        {
            return new EstadoDeRespaldoDto(null, "sin-respaldo", "rojo", uso);
        }

        var ultimo = ultimas[0];
        var rojo = ultimo.Resultado != "correcto" || reloj.Ahora - ultimo.Fin > Antiguedad;
        return new EstadoDeRespaldoDto(correcto.Count > 0 ? correcto[0] : null, ultimo.Resultado == "correcto" ? "correcto" : "fallido", rojo ? "rojo" : "verde", uso);
    }
}
