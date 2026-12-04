using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Inventarios.Aplicacion;

/// <summary>
/// Quién opera y en qué empresa y sucursal. Sale de la sesión y nunca de lo que envía el cliente (BR-CORE-001 y 002). Una tarea programada opera sin usuario
/// ni terminal: ambos nulos.
/// </summary>
public sealed record Actor(Guid EmpresaId, Guid SucursalId, Guid? UsuarioId, Guid? DispositivoId)
{
    public static Actor De(SesionActual sesion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return new Actor(sesion.EmpresaId, sesion.SucursalId, sesion.UsuarioId, sesion.DispositivoId == Guid.Empty ? null : sesion.DispositivoId);
    }
}

/// <summary>
/// Escribe lo que toda operación de INV deja: la bitácora con el valor anterior y el nuevo (BR-CORE-003) y el evento en la bandeja de salida, ambos
/// dentro de la transacción de la operación (regla dura 11). La bitácora no lleva costos ni secretos. El evento sí lleva el costo y el registro completo
/// (catalogo-api §7, DEC-139): ningún evento se expone por HTTP y el central lo necesita para valuar el inventario.
/// </summary>
public sealed class RegistroDeCambios(IBitacora bitacora, IEventos eventos, IReloj reloj)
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

    /// <summary>Escapa los comodines de <c>LIKE</c> en un texto que se busca tal cual.</summary>
    public static string EscaparLike(string texto) =>
        texto.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);

    public static bool Presente(IReadOnlySet<string>? campos, string nombre) => campos is not null && campos.Contains(nombre);

    /// <summary>La base rechazó la escritura porque la llave primaria ya existe (el identificador que mandó la terminal).</summary>
    public static bool EsLlavePrimaria(Exception ex) =>
        RespuestasApi.EsLlaveRepetida(ex) && (ex.Message.Contains("PRIMARY", StringComparison.Ordinal) || ex.InnerException?.Message.Contains("PRIMARY", StringComparison.Ordinal) == true);

    public const string ColumnasDeCreacion = "creado_en, creado_por, dispositivo_id";

    public const string ValoresDeCreacion = "@ahora, @u, @dsp";

    public const string AsignacionDeCambio = "actualizado_en = @ahora, actualizado_por = @u, version = version + 1";

    /// <summary>Parámetros de origen: <c>@ahora</c>, <c>@u</c> (usuario; nulo en una tarea) y <c>@dsp</c> (terminal; nulo si no hay).</summary>
    public static (string, object?)[] Origen(Actor actor, DateTimeOffset ahora) => [("@ahora", Truncar(ahora)), ("@u", actor.UsuarioId), ("@dsp", actor.DispositivoId)];

    public static (string, object?)[] Con(this (string, object?)[] origen, params (string, object?)[] mas) => [.. origen, .. mas];

    /// <summary>Un identificador estable de lo que una autorización respalda: la misma operación da el mismo identificador al reenviarla.</summary>
    public static Guid IdentificadorDe(string texto) => new(SHA256.HashData(Encoding.UTF8.GetBytes(texto))[..16]);

    /// <summary>Cantidades y costos como texto invariante, para identificadores y huellas.</summary>
    public static string Texto(decimal valor) => valor.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Orden total y estable de identificadores, el mismo en todas las operaciones: es el orden de los bloqueos (modelo-fisico §7).</summary>
    public static int Comparar(Guid a, Guid b) => a.ToByteArray(bigEndian: true).AsSpan().SequenceCompareTo(b.ToByteArray(bigEndian: true));

    public static string Estado(bool activo) => activo ? "activo" : "inactivo";

    /// <summary>Cantidades, costos y precios de un evento: siempre con cuatro decimales (catalogo-api §7).</summary>
    public static decimal Cuatro(decimal valor) => Math.Round(valor, 4, MidpointRounding.AwayFromZero) + 0.0000m;

    public static decimal? Cuatro(decimal? valor) => valor is { } v ? Cuatro(v) : null;
}

internal static class Lectura
{
    public static decimal? DecimalONulo(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetDecimal(i);

    public static Guid? GuidONulo(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetGuid(i);

    public static string? TextoONulo(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetString(i);

    public static DateTimeOffset? FechaONula(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : Plataforma.Compartido.Datos.ComandosSql.Fecha(l, i);
}

/// <summary>Una persona tal como viaja siempre: <c>{ id, nombre }</c> (DEC-129 punto 3).</summary>
public sealed record PersonaDto(Guid Id, string Nombre);
