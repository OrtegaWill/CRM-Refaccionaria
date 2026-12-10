using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Aplicacion;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>Lo que controla la prueba del exportador y del aplicador de ventas de prueba (IT-430): tamaño de bloque, diferencia inyectada y el gancho del corte.</summary>
public sealed class EstadoDeExportadorDePrueba
{
    /// <summary>Filas por bloque exportado.</summary>
    public int FilasPorBloque { get; set; } = 2;

    /// <summary>Se suma al importe que informa <c>TotalesAsync</c> del servidor que tenga este estado (se le pone solo al central: totales distintos inyectados).</summary>
    public decimal DiferenciaEnLosTotales { get; set; }

    /// <summary>Se llama justo después de anotar el corte (barrera de la carrera de CP-SYN-71).</summary>
    public Func<long, Task>? DespuesDelCorte { get; set; }
}

/// <summary>El observador de la toma de la línea base que usan las pruebas: delega en el estado.</summary>
internal sealed class ObservadorDePrueba(EstadoDeExportadorDePrueba estado) : IObservadorDeLineaBase
{
    public Task DespuesDelCorteAsync(long corte, CancellationToken cancelacion) => estado.DespuesDelCorte?.Invoke(corte) ?? Task.CompletedTask;
}

/// <summary>
/// Módulo solo de pruebas (IT-430) que imita a un módulo con ventas: el exportador de línea base (sucursal), su carga (central) y sus totales, y el
/// aplicador del evento de venta. Escribe en <c>prueba_venta</c> con INSERT sin tolerar repetidos: una venta que llegara por la línea base y por
/// eventos fallaría, y el evento iría a revisión. Datos ficticios.
/// </summary>
public static class ModuloDeVentasDePrueba
{
    public const string Modulo = "pruebad";
    public const string EventoDeVenta = "pruebad.venta.confirmada";
    public const string ClaveVenta = "pruebad.venta";
    public const string TablaDeVentas = "CREATE TABLE prueba_venta (id BINARY(16) PRIMARY KEY, sucursal_id BINARY(16) NOT NULL, importe DECIMAL(14,2) NOT NULL, fecha_local DATE NOT NULL)";

    public static Action<IServiceCollection> Servicios(EstadoDeExportadorDePrueba estado) => s =>
    {
        _ = s.AddSingleton(estado);
        _ = s.AddScoped<IExportadorDeLineaBase, ExportadorDeVentasDePrueba>();
        _ = s.AddScoped<IAplicadorDeEvento, AplicadorDeVentasDePrueba>();
        _ = s.AddSingleton<IObservadorDeLineaBase, ObservadorDePrueba>();
    };

    public static string Cuerpo(Guid id, Guid sucursal, decimal importe, string fecha) =>
        "{\"id\":\"" + id + "\",\"sucursal\":\"" + sucursal + "\",\"importe\":" + importe.ToString(CultureInfo.InvariantCulture) + ",\"fecha\":\"" + fecha + "\"}";

    internal static Task InsertarAsync(ComandosSql sql, Guid sucursal, JsonElement venta, CancellationToken ct) =>
        sql.EjecutarAsync(
            "INSERT INTO prueba_venta (id, sucursal_id, importe, fecha_local) VALUES (@id, @s, @i, @f)", ct,
            ("@id", Guid.Parse(venta.GetProperty("id").GetString()!)), ("@s", venta.TryGetProperty("sucursal", out var propia) ? Guid.Parse(propia.GetString()!) : sucursal), ("@i", venta.GetProperty("importe").GetDecimal()),
            ("@f", DateTime.ParseExact(venta.GetProperty("fecha").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture)));
}

internal sealed class ExportadorDeVentasDePrueba(IConexionOperacion operacion, EstadoDeExportadorDePrueba estado) : IExportadorDeLineaBase
{
    public string Modulo => ModuloDeVentasDePrueba.Modulo;

    public async IAsyncEnumerable<BloqueDeLineaBase> ExportarAsync(Guid empresaId, Guid sucursalId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancelacion)
    {
        var filas = await new ComandosSql(operacion).ListarAsync(
            "SELECT BIN_TO_UUID(id), importe, DATE_FORMAT(fecha_local, '%Y-%m-%d') FROM prueba_venta WHERE sucursal_id = @s ORDER BY id",
            l => ModuloDeVentasDePrueba.Cuerpo(Guid.Parse(l.GetString(0)), sucursalId, l.GetDecimal(1), l.GetString(2)), cancelacion, ("@s", sucursalId));
        var numero = 0;
        foreach (var grupo in filas.Chunk(Math.Max(estado.FilasPorBloque, 1)))
        {
            numero++;
            yield return new BloqueDeLineaBase(Modulo, numero, "[" + string.Join(",", grupo) + "]");
        }
    }

    public async Task CargarAsync(BloqueDeLineaBase bloque, ContextoDeCarga contexto, CancellationToken cancelacion)
    {
        var sql = new ComandosSql(operacion);
        foreach (var venta in JsonElement.Parse(bloque.Contenido).EnumerateArray())
        {
            await ModuloDeVentasDePrueba.InsertarAsync(sql, Guid.Empty, venta, cancelacion);
        }
    }

    public async Task<TotalesDeModulo> TotalesAsync(Guid sucursalId, DateOnly desde, DateOnly hasta, CancellationToken cancelacion)
    {
        var sql = new ComandosSql(operacion);
        var todo = desde == DateOnly.MinValue && hasta == DateOnly.MaxValue;
        var (cuantas, importe) = (await sql.ListarAsync(
            "SELECT COUNT(*), COALESCE(SUM(importe), 0) FROM prueba_venta WHERE sucursal_id = @s AND (@todo = 1 OR fecha_local BETWEEN @d AND @h)",
            l => (l.GetInt64(0), l.GetDecimal(1)), cancelacion,
            ("@s", sucursalId), ("@todo", todo ? 1 : 0), ("@d", desde.ToDateTime(TimeOnly.MinValue)), ("@h", todo ? DateTime.MaxValue.Date : hasta.ToDateTime(TimeOnly.MinValue))))[0];
        return new TotalesDeModulo(Modulo, new Dictionary<string, decimal> { ["ventas"] = cuantas, ["importe"] = importe + estado.DiferenciaEnLosTotales });
    }
}

internal sealed class AplicadorDeVentasDePrueba(IConexionOperacion operacion) : IAplicadorDeEvento
{
    public IReadOnlyList<string> Tipos { get; } = [ModuloDeVentasDePrueba.EventoDeVenta];

    public IReadOnlyList<int> Versiones { get; } = [1];

    public IReadOnlyList<ReferenciaDeEvento> Claves(SobreDeEvento sobre) =>
        [new(ModuloDeVentasDePrueba.ClaveVenta, Guid.Parse(JsonElement.Parse(sobre.Datos).GetProperty("id").GetString()!))];

    public async Task<ResultadoDeAplicacion> AplicarAsync(SobreDeEvento sobre, CancellationToken cancelacion)
    {
        await ModuloDeVentasDePrueba.InsertarAsync(new ComandosSql(operacion), sobre.SucursalId, JsonElement.Parse(sobre.Datos), cancelacion);
        return ResultadoDeAplicacion.Aplicado;
    }
}
