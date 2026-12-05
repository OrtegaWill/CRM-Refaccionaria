using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Finanzas.Aplicacion;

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
/// Escribe lo que toda operación de FIN deja: la bitácora con el valor anterior y el nuevo (BR-CORE-003) y el evento en la bandeja de salida, ambos dentro de la
/// transacción de quien llama (regla dura 11). Ningún valor que se anota lleva datos fiscales ni secretos.
/// </summary>
public sealed class RegistroDeCambios(IBitacora bitacora, IEventos eventos, IReloj reloj)
{
    public const int VersionDeEvento = 1;

    /// <summary><c>fin.documento_cobrar.registrado</c> va en versión 2: dice su origen y el documento puede no tener venta (SPEC-FIN-001 §14.4, T-SI-2).</summary>
    public const int VersionDeDocumentoRegistrado = 2;

    public Task BitacoraAsync(
        string entidad, Guid id, string accion, IReadOnlyDictionary<string, object?>? anteriores, IReadOnlyDictionary<string, object?>? nuevos, CancellationToken cancelacion, Guid? autorizacionId = null) =>
        bitacora.RegistrarAsync(new EntradaDeBitacora(entidad, id, accion, anteriores, nuevos, autorizacionId), cancelacion);

    public Task EventoAsync(Actor actor, string tipo, object cuerpo, CancellationToken cancelacion, int version = VersionDeEvento)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return eventos.PublicarAsync(
            new EventoNuevo(actor.EmpresaId, actor.SucursalId, tipo, version, JsonSerializer.Serialize(cuerpo, RespuestasApi.OpcionesJson), reloj.Ahora), cancelacion);
    }
}

internal static class Utiles
{
    /// <summary>La hora, truncada al milisegundo que guarda <c>DATETIME(3)</c>, para que lo escrito y lo comparado coincidan.</summary>
    public static DateTimeOffset Truncar(DateTimeOffset f) => new(f.UtcTicks - (f.UtcTicks % TimeSpan.TicksPerMillisecond), TimeSpan.Zero);

    public const string ColumnasDeCreacion = "creado_en, creado_por, dispositivo_id";

    public const string ValoresDeCreacion = "@ahora, @u, @dsp";

    public const string AsignacionDeCambio = "actualizado_en = @ahora, actualizado_por = @u, version = version + 1";

    /// <summary>Parámetros de origen: <c>@ahora</c>, <c>@u</c> (usuario; nulo en una tarea) y <c>@dsp</c> (terminal; nulo si no hay).</summary>
    public static (string, object?)[] Origen(Actor actor, DateTimeOffset ahora) => [("@ahora", Truncar(ahora)), ("@u", actor.UsuarioId), ("@dsp", actor.DispositivoId)];

    public static (string, object?)[] Con(this (string, object?)[] origen, params (string, object?)[] mas) => [.. origen, .. mas];

    /// <summary>Orden estable de identificadores: el de los bloqueos por identificador.</summary>
    public static int Comparar(Guid a, Guid b) => a.ToByteArray(bigEndian: true).AsSpan().SequenceCompareTo(b.ToByteArray(bigEndian: true));

    public static string Lista(string prefijo, int cantidad) => string.Join(", ", Enumerable.Range(0, cantidad).Select(i => $"{prefijo}{i}"));
}

internal static class Lectura
{
    public static decimal? DecimalONulo(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetDecimal(i);

    public static Guid? GuidONulo(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetGuid(i);

    public static string? TextoONulo(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetString(i);

    public static long? LargoONulo(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetInt64(i);

    public static DateTimeOffset? FechaONula(System.Data.Common.DbDataReader l, int i) => Plataforma.Compartido.Datos.ComandosSql.FechaONula(l, i);

    public static DateOnly Dia(System.Data.Common.DbDataReader l, int i) => DateOnly.FromDateTime(l.GetDateTime(i));
}

/// <summary>Una persona tal como viaja siempre: <c>{ id, nombre }</c>.</summary>
public sealed record PersonaDto(Guid Id, string Nombre);
