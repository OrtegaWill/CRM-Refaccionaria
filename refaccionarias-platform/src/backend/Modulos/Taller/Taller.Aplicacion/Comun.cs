using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Taller.Dominio;

namespace Plataforma.Taller.Aplicacion;

/// <summary>Quién opera y en qué empresa y sucursal. Sale de la sesión y nunca de lo que envía el cliente (BR-CORE-001 y 002).</summary>
public sealed record Actor(Guid EmpresaId, Guid SucursalId, Guid UsuarioId, Guid? DispositivoId)
{
    public static Actor De(SesionActual sesion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return new Actor(sesion.EmpresaId, sesion.SucursalId, sesion.UsuarioId, sesion.DispositivoId == Guid.Empty ? null : sesion.DispositivoId);
    }
}

/// <summary>Lo que toda operación de TAL deja: la bitácora de CORE (BR-CORE-003), el renglón de <c>tal_orden_evento</c> y el evento en la bandeja de salida, dentro de la transacción (regla dura 11).</summary>
public sealed class RegistroDeTaller(ComandosSql sql, IBitacora bitacora, IEventos eventos, IReloj reloj, IGeneradorIdentificador identificadores)
{
    public const int VersionDeEvento = 1;

    public Task BitacoraAsync(string entidad, Guid id, string accion, IReadOnlyDictionary<string, object?>? anteriores, IReadOnlyDictionary<string, object?>? nuevos, CancellationToken cancelacion) =>
        bitacora.RegistrarAsync(new EntradaDeBitacora(entidad, id, accion, anteriores, nuevos), cancelacion);

    /// <summary>
    /// Publica el evento con el campo opcional <c>filas</c> (SPEC-SYN-002 §7.3; IT-661): la orden completa, o el técnico o la bahía, tal como quedaron en la transacción, para que el
    /// central los copie sin recalcular (<see cref="Sincronizacion.TablasDeTallerReplicadas"/>). Sin subir la versión del evento.
    /// </summary>
    public async Task EventoAsync(Actor actor, string tipo, object cuerpo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var json = JsonSerializer.SerializeToNode(cuerpo, RespuestasApi.OpcionesJson)!.AsObject();
        if (Sincronizacion.TablasDeTallerReplicadas.TiposConFilas.Contains(tipo, StringComparer.Ordinal))
        {
            json["filas"] = await Sincronizacion.TablasDeTallerReplicadas.LeerAsync(sql, actor.EmpresaId, tipo, JsonElement.Parse(json.ToJsonString()), cancelacion);
        }

        _ = await eventos.PublicarAsync(new EventoNuevo(actor.EmpresaId, actor.SucursalId, tipo, VersionDeEvento, json.ToJsonString(RespuestasApi.OpcionesJson), reloj.Ahora), cancelacion);
    }

    /// <summary>El último número de la bitácora de la orden, solo dentro de la empresa y la sucursal de <paramref name="actor"/> (BR-CORE-001 y 002); 0 si la orden no es de ahí.</summary>
    internal async Task<int> UltimoNumeroDeEventoAsync(Actor actor, Guid ordenId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return (int)await sql.ContarAsync(
            "SELECT COALESCE(MAX(numero), 0) FROM tal_orden_evento WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s", ct,
            ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
    }

    /// <summary>Inserta los renglones de <c>tal_orden_evento</c> que el dominio agregó (solo inserción; NFR-PRO-04). El número sigue al último de la orden, que debe estar bloqueada.</summary>
    public async Task RenglonesAsync(Actor actor, Guid ordenId, Orden orden, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(orden);
        foreach (var e in orden.Eventos)
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO tal_orden_evento (id, empresa_id, sucursal_id, orden_id, numero, accion, estado_anterior, estado_nuevo, detalle, nota, autorizacion_id, usuario_id, dispositivo_id, momento) "
                + "VALUES (@id, @e, @s, @o, @n, @a, @ea, @en, @d, @nota, @au, @u, @dsp, @m)",
                cancelacion,
                ("@id", identificadores.Nuevo()), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@o", ordenId), ("@n", e.Numero), ("@a", e.Accion), ("@ea", e.EstadoAnterior), ("@en", e.EstadoNuevo),
                ("@d", e.Detalle), ("@nota", e.Nota), ("@au", e.AutorizacionId), ("@u", e.UsuarioId), ("@dsp", e.DispositivoId), ("@m", e.Momento));
        }
    }
}

internal static class Utiles
{
    public const string ColumnasDeCreacion = "creado_en, creado_por, dispositivo_id";
    public const string ValoresDeCreacion = "@ahora, @u, @dsp";
    public const string AsignacionDeCambio = "actualizado_en = @ahora, actualizado_por = @u, version = version + 1";

    /// <summary>La hora, truncada al milisegundo que guarda <c>DATETIME(3)</c>.</summary>
    public static DateTimeOffset Truncar(DateTimeOffset f) => new(f.UtcTicks - (f.UtcTicks % TimeSpan.TicksPerMillisecond), TimeSpan.Zero);

    public static (string, object?)[] Origen(Actor actor, DateTimeOffset ahora) => [("@ahora", Truncar(ahora)), ("@u", actor.UsuarioId), ("@dsp", actor.DispositivoId)];

    public static (string, object?)[] Con(this (string, object?)[] origen, params (string, object?)[] mas) => [.. origen, .. mas];

    public static Guid? GuidONulo(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetGuid(i);

    public static string? TextoONulo(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetString(i);

    public static decimal? DecimalONulo(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetDecimal(i);

    /// <summary>Texto sin espacios en los extremos; vacío es nulo.</summary>
    public static string? Limpio(string? t) => string.IsNullOrWhiteSpace(t) ? null : t.Trim();

    /// <summary>SHA-256 en hexadecimal minúsculo (64 caracteres): la huella de un contenido canónico.</summary>
    public static string Sha256(string texto) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(texto)));

    /// <summary>Un identificador estable derivado de un texto (los primeros 16 bytes de su SHA-256): el documento de una autorización ligada a una huella (DEC-147).</summary>
    public static Guid IdentificadorDe(string texto) => new(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(texto))[..16]);

    /// <summary>Un decimal en forma canónica para huellas: hasta 6 decimales, sin ceros a la derecha y con punto.</summary>
    public static string Num(decimal? d) => d is { } v ? decimal.Round(v, 6).ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) : "-";

    public static string EscaparLike(string t) => t.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
}
