using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>Quién opera y en qué empresa y sucursal. Sale de la sesión y nunca de lo que envía el cliente (BR-CORE-001 y 002).</summary>
public sealed record Actor(Guid EmpresaId, Guid SucursalId, Guid UsuarioId, Guid? DispositivoId)
{
    public static Actor De(SesionActual sesion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return new Actor(sesion.EmpresaId, sesion.SucursalId, sesion.UsuarioId, sesion.DispositivoId == Guid.Empty ? null : sesion.DispositivoId);
    }
}

/// <summary>
/// Lo que toda operación de VEN deja: la bitácora (BR-CORE-003) y el evento en la bandeja de salida, dentro de la transacción de la operación (regla dura 11).
/// La bitácora nunca lleva costos: quien la lee no necesariamente puede verlos.
/// </summary>
public sealed class RegistroDeVentas(IBitacora bitacora, IEventos eventos, IReloj reloj)
{
    public const int VersionDeEvento = 1;

    public Task BitacoraAsync(
        string entidad, Guid id, string accion, IReadOnlyDictionary<string, object?>? anteriores, IReadOnlyDictionary<string, object?>? nuevos, CancellationToken cancelacion, Guid? autorizacionId = null) =>
        bitacora.RegistrarAsync(new EntradaDeBitacora(entidad, id, accion, anteriores, nuevos, autorizacionId), cancelacion);

    public Task EventoAsync(Actor actor, string tipo, object cuerpo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return eventos.PublicarAsync(
            new EventoNuevo(actor.EmpresaId, actor.SucursalId, tipo, VersionDeEvento, JsonSerializer.Serialize(cuerpo, RespuestasApi.OpcionesJson), reloj.Ahora), cancelacion);
    }
}

internal static class Utiles
{
    /// <summary>La hora, truncada al milisegundo que guarda <c>DATETIME(3)</c>, para que lo escrito y lo comparado coincidan.</summary>
    public static DateTimeOffset Truncar(DateTimeOffset f) => new(f.UtcTicks - (f.UtcTicks % TimeSpan.TicksPerMillisecond), TimeSpan.Zero);

    public const string ColumnasDeCreacion = "creado_en, creado_por, dispositivo_id";

    public const string ValoresDeCreacion = "@ahora, @u, @dsp";

    public const string AsignacionDeCambio = "actualizado_en = @ahora, actualizado_por = @u, version = version + 1";

    /// <summary>Parámetros de origen: <c>@ahora</c>, <c>@u</c> (usuario) y <c>@dsp</c> (terminal; nulo si no hay).</summary>
    public static (string, object?)[] Origen(Actor actor, DateTimeOffset ahora) => [("@ahora", Truncar(ahora)), ("@u", actor.UsuarioId), ("@dsp", actor.DispositivoId)];

    public static (string, object?)[] Con(this (string, object?)[] origen, params (string, object?)[] mas) => [.. origen, .. mas];

    /// <summary>Números como texto invariante y sin ceros de relleno, para huellas: 2, 2.0 y 2.0000 son lo mismo.</summary>
    public static string Texto(decimal? valor) => valor is { } v ? v.ToString("0.######", CultureInfo.InvariantCulture) : "-";

    public static string Sha256(string texto) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(texto)));

    /// <summary>Un identificador estable de lo que una autorización respalda: el mismo contenido da el mismo identificador al reenviar.</summary>
    public static Guid IdentificadorDe(string texto) => new(SHA256.HashData(Encoding.UTF8.GetBytes(texto))[..16]);

    /// <summary>Más decimales de los que guarda el modelo.</summary>
    public static bool PasaDe(decimal valor, int decimales) => decimal.Round(valor, decimales) != valor;

    public static decimal? DecimalONulo(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetDecimal(i);

    public static Guid? GuidONulo(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetGuid(i);

    public static string? TextoONulo(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetString(i);
}
