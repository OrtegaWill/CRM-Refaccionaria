using System.Text.Json;
using System.Text.Json.Serialization;
using Plataforma.Compartido;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Caja.Aplicacion;

/// <summary>Quién opera y en qué empresa y sucursal. Sale de la sesión y nunca de lo que envía el cliente (BR-CORE-001 y 002).</summary>
public sealed record Actor(Guid EmpresaId, Guid SucursalId, Guid UsuarioId, Guid? DispositivoId)
{
    public static Actor De(SesionActual sesion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return new Actor(sesion.EmpresaId, sesion.SucursalId, sesion.UsuarioId, sesion.DispositivoId == Guid.Empty ? null : sesion.DispositivoId);
    }
}

/// <summary>Una persona tal como viaja siempre: <c>{ id, nombre }</c> (DEC-129 punto 3).</summary>
public sealed record PersonaDto(Guid Id, string Nombre);

/// <summary>
/// Escribe lo que toda operación de POS deja: la bitácora con el valor anterior y el nuevo (BR-CORE-003) y el evento en la bandeja de salida, ambos dentro de la
/// transacción de la operación (regla dura 11). Ningún valor que se anota lleva el efectivo esperado de un turno abierto (corte a ciegas) ni datos de tarjeta.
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

/// <summary>
/// Lo que POS necesita de CORE y CORE todavía no ofrece como contrato (SPEC-POS-001, dudas T1): cuál forma de pago es efectivo. Mientras CORE no agregue el
/// atributo <c>tipo</c> al catálogo <c>formas-pago</c> y un contrato para leerlo, la implementación provisional toma por efectivo la clave <c>efectivo</c>
/// (la del ejemplo de <c>catalogo-api.md</c> §5 y la del valor de prueba de CORE). Sin esa clave no hay efectivo: un retiro no tiene de dónde salir (comportamiento seguro).
/// </summary>
public interface IFormasDePago
{
    /// <returns>La clave de la forma de pago de efectivo de la empresa, o nulo si no hay.</returns>
    Task<string?> ClaveDeEfectivoAsync(Guid empresaId, CancellationToken cancelacion);
}

/// <inheritdoc />
public sealed class FormasDePagoProvisionales : IFormasDePago
{
    public const string ClaveDeEfectivo = "efectivo";

    public Task<string?> ClaveDeEfectivoAsync(Guid empresaId, CancellationToken cancelacion) => Task.FromResult<string?>(ClaveDeEfectivo);
}

/// <summary>
/// La zona horaria de la empresa, para saber si un turno es de un día anterior (§8). CORE la guarda pero aún no la ofrece a otros módulos: la implementación
/// provisional devuelve nulo y el día se toma en hora universal. Cuando CORE la exponga se reemplaza este puerto sin tocar los casos de uso.
/// </summary>
public interface IZonaDeLaEmpresa
{
    Task<string?> ZonaAsync(Guid empresaId, CancellationToken cancelacion);
}

/// <inheritdoc />
public sealed class ZonaDeLaEmpresaProvisional : IZonaDeLaEmpresa
{
    public Task<string?> ZonaAsync(Guid empresaId, CancellationToken cancelacion) => Task.FromResult<string?>(null);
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

    /// <summary>La llave única que la base reportó, para saber cuál regla se violó.</summary>
    public static bool EsLlave(Exception ex, string nombreDeLlave) =>
        RespuestasApi.EsLlaveRepetida(ex) && (ex.Message.Contains(nombreDeLlave, StringComparison.Ordinal) || ex.InnerException?.Message.Contains(nombreDeLlave, StringComparison.Ordinal) == true);

    public static bool DiaAnterior(DateTimeOffset abiertoEn, DateTimeOffset ahora, string? zona)
    {
        var tz = (string.IsNullOrWhiteSpace(zona) ? null : ZonasHorarias.Buscar(zona)) ?? TimeZoneInfo.Utc;
        return TimeZoneInfo.ConvertTime(abiertoEn, tz).Date < TimeZoneInfo.ConvertTime(ahora, tz).Date;
    }
}

internal static class Lectura
{
    public static decimal? DecimalONulo(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetDecimal(i);

    public static Guid? GuidONulo(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetGuid(i);

    public static string? TextoONulo(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetString(i);

    public static DateTimeOffset? FechaONula(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : Plataforma.Compartido.Datos.ComandosSql.Fecha(l, i);

    public static PersonaDto Persona(IReadOnlyDictionary<Guid, UsuarioResumen> usuarios, Guid? id) =>
        id is { } g && usuarios.TryGetValue(g, out var u) ? new PersonaDto(u.Id, u.Nombre) : new PersonaDto(id ?? Guid.Empty, "Sistema");
}

/// <summary>Una caja tal como la ve quien la consulta (<c>dispositivoId</c> es la PC de SYN asignada, o nulo).</summary>
public sealed record CajaDto(Guid Id, string Clave, string Nombre, Guid? DispositivoId, bool Activa, bool TurnoAbierto, int Version);

public sealed record CajaDeTurnoDto(Guid Id, string Clave, string Nombre);

public sealed record ImporteDeFormaDto(string FormaPagoId, decimal Importe);

public sealed record ResumenDeTurnoDto(int Cobros, int PendientesCapturados, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<ImporteDeFormaDto>? Esperado);

public sealed record TurnoDto(
    Guid Id, CajaDeTurnoDto Caja, PersonaDto Cajero, string Estado, DateTimeOffset AbiertoEn, decimal FondoInicial, DateTimeOffset? CerradoEn, int Reaperturas, bool DeDiaAnterior, ResumenDeTurnoDto Resumen, int Version);

public sealed record MotivoDeMovimientoDto(Guid Id, string? Descripcion);

public sealed record MovimientoDto(Guid Id, string Tipo, decimal Importe, MotivoDeMovimientoDto Motivo, string? Observaciones, PersonaDto CreadoPor, DateTimeOffset CreadoEn);

public sealed record DiferenciaDeFormaDto(string FormaPagoId, decimal Importe);

public sealed record ArqueoDto(
    Guid Id, string Tipo, DateTimeOffset DeclaradoEn, IReadOnlyList<ImporteDeFormaDto> Declarado,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<ImporteDeFormaDto>? Esperado,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<DiferenciaDeFormaDto>? Diferencia);

public sealed record CorteDto(
    Guid Id, string Tipo, string Estado, IReadOnlyList<ImporteDeFormaDto> Declarado, IReadOnlyList<ImporteDeFormaDto> Esperado, IReadOnlyList<DiferenciaDeFormaDto> Diferencia,
    decimal DiferenciaTotal, decimal Tolerancia, Guid? AutorizacionId, PersonaDto RealizadoPor, DateTimeOffset RealizadoEn, int Declaraciones);

public sealed record AdvertenciaDto(string Codigo, int? Cantidad, string? Mensaje);

public sealed record RespuestaDeCorteDto(CorteDto Corte, TurnoDto Turno, IReadOnlyList<AdvertenciaDto> Advertencias);
