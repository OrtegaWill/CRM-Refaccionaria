using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Cuerpo de <c>syn.pc.rechazada</c> v1: los rechazos de desafío de una PC en una hora UTC cerrada, con el motivo (<c>suspendida</c> o <c>revocada</c>).</summary>
public sealed record CuerpoDePcRechazada(Guid DispositivoId, string Motivo, DateTimeOffset Primera, DateTimeOffset Ultima, int Cuantas);

/// <summary>
/// Rechazos de una PC suspendida o revocada (IT-695; enmienda de administración de PCs, «Historial de accesos»; SPEC-SYN-001 §7). La sucursal los suma por
/// PC, hora UTC y motivo en <c>syn_pc_rechazo</c>, en la misma transacción del desafío, y NO cuentan como intento (el límite del origen mira solo
/// <c>syn_desafio</c>). Cada hora cerrada sale una sola vez como <c>syn.pc.rechazada</c> v1 (<see cref="PublicarRechazosDePc"/>).
/// </summary>
public static class RechazosDePc
{
    public const string TipoDeEvento = "syn.pc.rechazada";
    public const int VersionDelEvento = 1;
    public const string Referencia = "syn.pc";

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>La hora UTC que contiene a <paramref name="momento"/> (minutos, segundos y fracción en cero).</summary>
    public static DateTime HoraDe(DateTimeOffset momento)
    {
        var utc = momento.UtcDateTime;
        return new DateTime(utc.Year, utc.Month, utc.Day, utc.Hour, 0, 0, DateTimeKind.Utc);
    }

    /// <summary>Suma un rechazo a la hora en curso de la PC, en la transacción en curso. Una hora ya publicada no cambia.</summary>
    public static Task SumarAsync(
        IConexionOperacion operacion, Guid id, Guid empresaId, Guid sucursalId, Guid dispositivoId, string motivo, DateTimeOffset ahora, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(operacion);
        var momento = Milisegundos(ahora);
        return new ComandosSql(operacion).EjecutarAsync(
            "INSERT INTO syn_pc_rechazo (id, empresa_id, sucursal_id, dispositivo_id, hora, motivo, primera, ultima, cuantas, creado_en) "
            + "VALUES (@id, @e, @s, @d, @hora, @m, @ahora, @ahora, 1, @ahora) "
            + "ON DUPLICATE KEY UPDATE ultima = IF(publicado_en IS NULL, GREATEST(ultima, @ahora), ultima), "
            + "cuantas = IF(publicado_en IS NULL, cuantas + 1, cuantas)",
            ct, ("@id", id), ("@e", empresaId), ("@s", sucursalId), ("@d", dispositivoId), ("@hora", HoraDe(ahora)), ("@m", motivo), ("@ahora", momento));
    }

    public static string Serializar(CuerpoDePcRechazada cuerpo) => JsonSerializer.Serialize(cuerpo, Json);

    public static CuerpoDePcRechazada? Leer(string datos)
    {
        try
        {
            return JsonSerializer.Deserialize<CuerpoDePcRechazada>(datos, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static DateTime Milisegundos(DateTimeOffset fecha)
    {
        var utc = fecha.UtcDateTime;
        return new DateTime(utc.Ticks - (utc.Ticks % TimeSpan.TicksPerMillisecond), DateTimeKind.Utc);
    }
}

/// <summary>
/// Sucursal: publica <c>syn.pc.rechazada</c> v1 por cada hora CERRADA (anterior a la hora en curso de <see cref="IReloj"/>) aún sin publicar y la marca, todo
/// en UNA transacción: filas <c>FOR UPDATE</c> → eventos → marca (el contador de la bandeja, último). La hora en curso nunca sale: aún puede sumar.
/// La llama <c>TareaDeRechazosDePc</c>. Devuelve cuántos eventos publicó.
/// </summary>
public sealed class PublicarRechazosDePc(IConexionOperacion operacion, IEventos eventos, IReloj reloj)
{
    /// <summary>Tope de horas por vuelta: lo demás sale en la siguiente.</summary>
    public const int PorVuelta = 500;

    private sealed record Fila(Guid Id, Guid EmpresaId, Guid SucursalId, Guid DispositivoId, string Motivo, DateTimeOffset Primera, DateTimeOffset Ultima, int Cuantas);

    public async Task<int> EjecutarAsync(CancellationToken cancelacion) =>
        (await operacion.EjecutarAsync(async ct => Resultado.Correcto(await VueltaAsync(ct)), cancelacion)).Valor;

    private async Task<int> VueltaAsync(CancellationToken ct)
    {
        var ahora = reloj.Ahora;
        var sql = new ComandosSql(operacion);
        var filas = await sql.ListarAsync(
            "SELECT id, empresa_id, sucursal_id, dispositivo_id, motivo, primera, ultima, cuantas FROM syn_pc_rechazo "
            + "WHERE publicado_en IS NULL AND hora < @hora ORDER BY hora, id LIMIT @tope FOR UPDATE",
            l => new Fila(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetGuid(3), l.GetString(4), ComandosSql.Fecha(l, 5), ComandosSql.Fecha(l, 6), l.GetInt32(7)),
            ct, ("@hora", RechazosDePc.HoraDe(ahora)), ("@tope", PorVuelta));
        foreach (var f in filas)
        {
            await eventos.PublicarAsync(
                new EventoNuevo(f.EmpresaId, f.SucursalId, RechazosDePc.TipoDeEvento, RechazosDePc.VersionDelEvento,
                    RechazosDePc.Serializar(new CuerpoDePcRechazada(f.DispositivoId, f.Motivo, f.Primera, f.Ultima, f.Cuantas)), ahora),
                ct);
            _ = await sql.EjecutarAsync(
                "UPDATE syn_pc_rechazo SET publicado_en = @ahora WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND publicado_en IS NULL",
                ct, ("@ahora", RechazosDePc.Milisegundos(ahora)), ("@id", f.Id), ("@e", f.EmpresaId), ("@s", f.SucursalId));
        }

        return filas.Count;
    }
}

/// <summary>
/// Central: guarda <c>syn.pc.rechazada</c> v1 en <c>syn_pc_rechazo_recibido</c>, tabla de solo inserción con llave = id del evento (el mismo evento otra vez no
/// agrega ni cambia nada). La empresa y la sucursal salen del sobre (BR-CORE-001). Una PC que en la copia del central es de otra empresa o sucursal va a
/// revisión (<c>OtraEmpresa</c>); una que aún no llegó, espera (<c>Falta</c>). Corre en la transacción que abre la aplicación, sin eco.
/// </summary>
public sealed class AplicadorDeRechazosDePc(IConexionOperacion operacion, IReloj reloj) : IAplicadorDeEvento
{
    private static readonly string[] Motivos = [MotivosDeDispositivo.Suspendida, MotivosDeDispositivo.Revocada];

    public IReadOnlyList<string> Tipos { get; } = [RechazosDePc.TipoDeEvento];

    public IReadOnlyList<int> Versiones { get; } = [RechazosDePc.VersionDelEvento];

    public IReadOnlyList<ReferenciaDeEvento> Claves(SobreDeEvento sobre)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        return RechazosDePc.Leer(sobre.Datos) is { } c ? [new ReferenciaDeEvento(RechazosDePc.Referencia, c.DispositivoId)] : [];
    }

    public async Task<ResultadoDeAplicacion> AplicarAsync(SobreDeEvento sobre, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        if (sobre.Tipo != RechazosDePc.TipoDeEvento || sobre.Version != RechazosDePc.VersionDelEvento)
        {
            return ResultadoDeAplicacion.Error($"Tipo o versión que SYN no aplica: {sobre.Tipo} v{sobre.Version}.");
        }

        if (RechazosDePc.Leer(sobre.Datos) is not { } c || c.DispositivoId == Guid.Empty || !Motivos.Contains(c.Motivo, StringComparer.Ordinal)
            || c.Cuantas < 1 || c.Ultima < c.Primera)
        {
            return ResultadoDeAplicacion.Error("syn.pc.rechazo_no_valido");
        }

        var sql = new ComandosSql(operacion);
        var pc = await sql.PrimeroAsync(
            "SELECT empresa_id, sucursal_id FROM syn_dispositivo WHERE id = @id",
            l => new { Empresa = l.GetGuid(0), Sucursal = l.GetGuid(1) }, cancelacion, ("@id", c.DispositivoId));
        if (pc is null)
        {
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(RechazosDePc.Referencia, c.DispositivoId));
        }

        if (pc.Empresa != sobre.EmpresaId || pc.Sucursal != sobre.SucursalId)
        {
            return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(RechazosDePc.Referencia, c.DispositivoId));
        }

        // Solo inserción: si el evento ya está, no se toca.
        _ = await sql.EjecutarAsync(
            "INSERT INTO syn_pc_rechazo_recibido (id, empresa_id, sucursal_id, dispositivo_id, motivo, primera, ultima, cuantas, recibido_en) "
            + "SELECT @id, @e, @s, @d, @m, @p, @u, @c, @ahora FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM syn_pc_rechazo_recibido WHERE id = @id)",
            cancelacion,
            ("@id", sobre.Id), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId), ("@d", c.DispositivoId), ("@m", c.Motivo),
            ("@p", RechazosDePc.Milisegundos(c.Primera)), ("@u", RechazosDePc.Milisegundos(c.Ultima)), ("@c", c.Cuantas),
            ("@ahora", RechazosDePc.Milisegundos(reloj.Ahora)));
        return ResultadoDeAplicacion.Aplicado;
    }
}
