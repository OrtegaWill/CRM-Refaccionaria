using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Aplicacion.Sincronizacion;

/// <summary>
/// En el central: guarda <c>core.sesion.registrada</c> v1 en <c>core_acceso_de_sucursal</c> (IT-690), en la transacción que abre SYN y sin publicar. La tabla es de solo
/// inserción y su llave es el id del evento: el mismo evento otra vez no agrega fila ni cambia la que hay. La sucursal del cuerpo debe ser la del sobre y pertenecer a la
/// empresa del sobre; si no, <c>OtraEmpresa</c> (a revisión). Una sucursal que el central aún no tiene es <c>Falta</c>. La PC no se comprueba: es de SYN.
/// </summary>
public sealed class AplicadorDeAccesosDeSucursal(ComandosSql sql, IReloj reloj) : IAplicadorDeEvento
{
    private static readonly JsonSerializerOptions Opciones = new(JsonSerializerDefaults.Web);
    private static readonly string[] Resultados = [EventoDeSesionRegistrada.Iniciada, EventoDeSesionRegistrada.Cerrada, EventoDeSesionRegistrada.Rechazada];

    public IReadOnlyList<string> Tipos { get; } = [EventoDeSesionRegistrada.Tipo];

    public IReadOnlyList<int> Versiones { get; } = [EventoDeSesionRegistrada.Version];

    public IReadOnlyList<ReferenciaDeEvento> Claves(SobreDeEvento sobre)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        return Leer(sobre.Datos) is { } cuerpo ? [new ReferenciaDeEvento("core.sesion", cuerpo.SesionId)] : [];
    }

    public async Task<ResultadoDeAplicacion> AplicarAsync(SobreDeEvento sobre, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        if (sobre.Tipo != EventoDeSesionRegistrada.Tipo || sobre.Version != EventoDeSesionRegistrada.Version)
        {
            return ResultadoDeAplicacion.Error($"Tipo o versión que CORE no aplica: {sobre.Tipo} v{sobre.Version}.");
        }

        if (Leer(sobre.Datos) is not { } cuerpo || !Valido(cuerpo))
        {
            return ResultadoDeAplicacion.Error($"El cuerpo de {sobre.Tipo} no es válido.");
        }

        if (cuerpo.SucursalId != sobre.SucursalId)
        {
            return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento("core.sucursal", cuerpo.SucursalId));
        }

        var empresa = await sql.EscalarAsync("SELECT empresa_id FROM core_sucursal WHERE id = @s", cancelacion, ("@s", cuerpo.SucursalId));
        if (empresa is null)
        {
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("core.sucursal", cuerpo.SucursalId));
        }

        if ((Guid)empresa != sobre.EmpresaId)
        {
            return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento("core.sucursal", cuerpo.SucursalId));
        }

        // Solo inserción (BR-CORE-003): si el evento ya está, no se toca. La llave primaria es el id del evento.
        _ = await sql.EjecutarAsync(
            "INSERT INTO core_acceso_de_sucursal (id, empresa_id, sucursal_id, dispositivo_id, sesion_id, usuario_id, resultado, motivo, ocurrio, recibido_en) "
            + "SELECT @id, @e, @s, @d, @sesion, @u, @r, @m, @o, @ahora FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM core_acceso_de_sucursal WHERE id = @id)",
            cancelacion,
            ("@id", sobre.Id), ("@e", sobre.EmpresaId), ("@s", cuerpo.SucursalId), ("@d", cuerpo.DispositivoId), ("@sesion", cuerpo.SesionId), ("@u", cuerpo.UsuarioId),
            ("@r", cuerpo.Resultado), ("@m", cuerpo.Motivo), ("@o", Milisegundos(cuerpo.Ocurrio)), ("@ahora", Milisegundos(reloj.Ahora)));
        return ResultadoDeAplicacion.Aplicado;
    }

    private static CuerpoDeSesionRegistrada? Leer(string datos)
    {
        try
        {
            return JsonSerializer.Deserialize<CuerpoDeSesionRegistrada>(datos, Opciones);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool Valido(CuerpoDeSesionRegistrada c) =>
        c.SesionId != Guid.Empty && c.SucursalId != Guid.Empty && c.DispositivoId != Guid.Empty
        && Resultados.Contains(c.Resultado, StringComparer.Ordinal)
        && (c.Resultado == EventoDeSesionRegistrada.Iniciada
            ? c.Motivo is null
            : !string.IsNullOrWhiteSpace(c.Motivo) && c.Motivo.Length <= EventoDeSesionRegistrada.LongitudMaximaDelMotivo);

    private static DateTime Milisegundos(DateTimeOffset fecha)
    {
        var utc = fecha.UtcDateTime;
        return new DateTime(utc.Ticks - (utc.Ticks % TimeSpan.TicksPerMillisecond), DateTimeKind.Utc);
    }
}

/// <summary>Consulta del historial de accesos de una PC en el central (<see cref="IAccesosDeSucursal"/>, IT-690). Siempre con la empresa en el filtro.</summary>
public sealed class ConsultaDeAccesosDeSucursal(ComandosSql sql) : IAccesosDeSucursal
{
    public Task<IReadOnlyList<AccesoDePc>> ListarDePcAsync(
        Guid empresaId, Guid sucursalId, Guid dispositivoId, CursorDeAccesos? antesDe, int tamano, CancellationToken cancelacion)
    {
        var limite = Math.Clamp(tamano, 1, EventoDeSesionRegistrada.TamanoMaximo);
        var cursor = antesDe is null ? 0 : 1;
        var fecha = antesDe is null ? DateTime.UnixEpoch : antesDe.Ocurrio.UtcDateTime;
        var id = antesDe?.Id ?? Guid.Empty;
        return sql.ListarAsync(
            "SELECT id, sucursal_id, dispositivo_id, sesion_id, usuario_id, resultado, motivo, ocurrio FROM core_acceso_de_sucursal "
            + "WHERE empresa_id = @e AND sucursal_id = @s AND dispositivo_id = @d AND (@cursor = 0 OR ocurrio < @fecha OR (ocurrio = @fecha AND id < @id)) "
            + "ORDER BY ocurrio DESC, id DESC LIMIT @limite",
            l => new AccesoDePc(
                l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetGuid(3), ComandosSql.GuidONulo(l, 4), l.GetString(5), ComandosSql.TextoONulo(l, 6), ComandosSql.Fecha(l, 7)),
            cancelacion,
            ("@e", empresaId), ("@s", sucursalId), ("@d", dispositivoId), ("@cursor", cursor), ("@fecha", fecha), ("@id", id), ("@limite", limite));
    }
}
