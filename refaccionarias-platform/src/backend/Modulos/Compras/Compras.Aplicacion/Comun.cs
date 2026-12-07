using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Compras.Aplicacion;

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
/// Los campos de costo que COM anota en la bitácora. CORE oculta por nombre de campo en todas las entidades, por eso son propios de COM y no chocan con importes de venta o de caja.
/// </summary>
public static class CamposDeCostoEnBitacora
{
    public const string ImporteTotal = "importeTotalDeCompra";
    public const string CostoUnitario = "costoUnitarioDeCompra";
    public const string Importe = "importeDeCompra";
    public const string ImporteReferenciaDeDocumento = "importeReferenciaDeDocumentoProveedor";
    public const string DiferenciaDeDocumento = "diferenciaDeDocumentoProveedor";
}

/// <summary>La bitácora con el valor anterior y el nuevo (BR-CORE-003) y el evento en la bandeja de salida, ambos dentro de la transacción de la operación (regla dura 11). Un costo solo se anota con los nombres de <see cref="CamposDeCostoEnBitacora"/>.</summary>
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
    public const string ColumnasDeCreacion = "creado_en, creado_por, dispositivo_id";
    public const string ValoresDeCreacion = "@ahora, @u, @dsp";
    public const string AsignacionDeCambio = "actualizado_en = @ahora, actualizado_por = @u, version = version + 1";

    /// <summary>La hora, truncada al milisegundo que guarda <c>DATETIME(3)</c>.</summary>
    public static DateTimeOffset Truncar(DateTimeOffset f) => new(f.UtcTicks - (f.UtcTicks % TimeSpan.TicksPerMillisecond), TimeSpan.Zero);

    public static string EscaparLike(string texto) =>
        texto.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);

    /// <summary>Parámetros de origen: <c>@ahora</c>, <c>@u</c> y <c>@dsp</c> (terminal; nulo si no hay).</summary>
    public static (string, object?)[] Origen(Actor actor, DateTimeOffset ahora) => [("@ahora", Truncar(ahora)), ("@u", actor.UsuarioId), ("@dsp", actor.DispositivoId)];

    public static (string, object?)[] Con(this (string, object?)[] origen, params (string, object?)[] mas) => [.. origen, .. mas];

    /// <summary>Un identificador estable de lo que una autorización respalda: la misma operación da el mismo identificador al reenviarla.</summary>
    public static Guid IdentificadorDe(string texto) => new(SHA256.HashData(Encoding.UTF8.GetBytes(texto))[..16]);

    /// <summary>La huella de lo que la terminal envió: repetir el identificador con el mismo contenido devuelve lo guardado; con otro contenido, 409.</summary>
    public static string Huella(string texto) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(texto)));

    public static string Texto(decimal valor) => valor.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);

    public static string Parametros(string prefijo, int cuantos) => string.Join(", ", Enumerable.Range(0, cuantos).Select(i => prefijo + i));

    public static PersonaDto Persona(IReadOnlyDictionary<Guid, UsuarioResumen> usuarios, Guid? id) =>
        id is { } g && usuarios.TryGetValue(g, out var u) ? new PersonaDto(u.Id, u.Nombre) : new PersonaDto(id ?? Guid.Empty, "Sistema");
}

internal static class Lectura
{
    public static decimal? DecimalONulo(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetDecimal(i);

    public static Guid? GuidONulo(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetGuid(i);

    public static string? TextoONulo(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetString(i);
}

/// <summary>Una persona tal como viaja siempre: <c>{ id, nombre }</c>.</summary>
public sealed record PersonaDto(Guid Id, string Nombre);

/// <summary>Reintento de la operación completa ante un bloqueo mutuo o una espera agotada de MySQL (1213 y 1205): el mecanismo común de la plataforma, sin SAVEPOINT. Dentro de la transacción de otro no reintenta.</summary>
public static class Reintento
{
    public const string CodigoReintentable = "com.operacion.reintentable";

    public static async Task<TResultado> EjecutarAsync<TResultado>(IConexionOperacion operacion, Func<CancellationToken, Task<TResultado>> trabajo, CancellationToken cancelacion)
        where TResultado : Resultado
    {
        ArgumentNullException.ThrowIfNull(operacion);
        ArgumentNullException.ThrowIfNull(trabajo);
        if (operacion.Transaccion is not null)
        {
            return await operacion.EjecutarAsync(trabajo, cancelacion);
        }

        try
        {
            return await ReintentoDeOperacion.EjecutarAsync(operacion, "com", (_, ct) => operacion.EjecutarAsync(trabajo, ct), null, cancelacion);
        }
        catch (Exception ex) when (ErroresDeBloqueo.Es(ex))
        {
            var error = new ErrorRegla(CodigoReintentable, "La base estaba ocupada y la operación se revirtió completa: vuelva a enviarla.");
            var tipo = typeof(TResultado);
            if (tipo == typeof(Resultado))
            {
                return (TResultado)Resultado.Fallo(error);
            }

            var fallo = typeof(Resultado).GetMethods().Single(m => m.Name == nameof(Resultado.Fallo) && m.IsGenericMethodDefinition).MakeGenericMethod(tipo.GetGenericArguments()[0]);
            return (TResultado)fallo.Invoke(null, [error])!;
        }
    }
}

/// <summary>Folios de COM: series <c>com.compra</c>, <c>com.recepcion</c> y <c>com.devolucion</c>, con el texto que forma CORE.</summary>
public sealed class FoliosDeCompras(IFolios folios)
{
    public const string Compra = "com.compra";
    public const string Recepcion = "com.recepcion";
    public const string Devolucion = "com.devolucion";
    public const string Requisicion = "com.requisicion";
    public const string Orden = "com.orden";

    public Task<Resultado<FolioAsignado>> SiguienteAsync(Guid sucursalId, string tipoDocumento, CancellationToken cancelacion) =>
        folios.SiguienteAsync(sucursalId, tipoDocumento, cancelacion);
}

/// <summary>La unidad de medida de una línea. CAT no ofrece todavía un contrato con la clave y el nombre: viaja el identificador (ver LEEME).</summary>
public sealed record UnidadDto(Guid Id, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Clave, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Nombre);
