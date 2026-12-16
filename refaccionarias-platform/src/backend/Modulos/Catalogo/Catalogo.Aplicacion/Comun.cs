using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Catalogo.Aplicacion;

/// <summary>
/// Escribe lo que toda operación de CAT deja: la bitácora con el valor anterior y el nuevo (BR-CORE-003) y el evento en la bandeja de
/// salida, ambos dentro de la transacción de la operación (regla dura 11). Los valores que se anotan nunca llevan secretos.
/// </summary>
public sealed class RegistroDeCambios(IBitacora bitacora, IEventos eventos, IReloj reloj)
{
    public const int VersionDeEvento = 1;

    public Task BitacoraAsync(
        string entidad, Guid id, string accion, IReadOnlyDictionary<string, object?>? anteriores, IReadOnlyDictionary<string, object?>? nuevos, CancellationToken cancelacion, Guid? autorizacionId = null) =>
        bitacora.RegistrarAsync(new EntradaDeBitacora(entidad, id, accion, anteriores, nuevos, autorizacionId), cancelacion);

    public Task EventoAsync(SesionActual sesion, string tipo, object cuerpo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return eventos.PublicarAsync(
            new EventoNuevo(sesion.EmpresaId, sesion.SucursalId, tipo, VersionDeEvento, JsonSerializer.Serialize(cuerpo, RespuestasApi.OpcionesJson), reloj.Ahora), cancelacion);
    }

    /// <summary>De dos fotos del mismo registro, solo lo que cambió: el valor anterior y el nuevo de cada campo.</summary>
    public static (Dictionary<string, object?> Anteriores, Dictionary<string, object?> Nuevos) Diferencia(
        IReadOnlyDictionary<string, object?> antes, IReadOnlyDictionary<string, object?> despues)
    {
        ArgumentNullException.ThrowIfNull(antes);
        ArgumentNullException.ThrowIfNull(despues);
        var anteriores = new Dictionary<string, object?>();
        var nuevos = new Dictionary<string, object?>();
        foreach (var (campo, valor) in despues)
        {
            antes.TryGetValue(campo, out var anterior);
            if (!Equals(anterior, valor) && !(anterior is IEnumerable<object> a && valor is IEnumerable<object> v && a.SequenceEqual(v)))
            {
                anteriores[campo] = anterior;
                nuevos[campo] = valor;
            }
        }

        return (anteriores, nuevos);
    }
}

/// <summary>
/// Quién opera desde el portal central sobre un dato de la empresa (IT-702, enmienda E8): la empresa ya cruzada con el alcance de la sesión del portal y su
/// usuario. La ruta del portal la traduce de <c>SesionDePortal</c>, como <see cref="SesionDeRevision"/>; <see cref="SesionActual"/> no se vuelve opcional.
/// Sin terminal ni sucursal.
/// </summary>
public sealed record SesionDeOficina(Guid EmpresaId, Guid UsuarioId);

internal static class Utiles
{
    /// <summary>La hora, truncada al milisegundo que guarda <c>DATETIME(3)</c>, para que lo escrito y lo comparado coincidan.</summary>
    public static DateTimeOffset Truncar(DateTimeOffset f) => new(f.UtcTicks - (f.UtcTicks % TimeSpan.TicksPerMillisecond), TimeSpan.Zero);

    /// <summary>Escapa los comodines de <c>LIKE</c> en un texto que se busca tal cual.</summary>
    public static string EscaparLike(string texto) =>
        texto.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);

    public static string ListaDeParametros(string prefijo, int cuantos) => string.Join(", ", Enumerable.Range(0, cuantos).Select(i => prefijo + i));

    public static (string, object?)[] Parametros<T>(string prefijo, IEnumerable<T> valores) =>
        [.. valores.Select((v, i) => (prefijo + i, (object?)v))];

    /// <summary>El cuerpo trajo ese campo (aunque sea <c>null</c>, que lo borra). Sin la lista de campos, solo cuenta el valor.</summary>
    public static bool Presente(IReadOnlySet<string>? campos, string nombre) => campos is not null && campos.Contains(nombre);

    public static string Estado(bool activo) => activo ? "activo" : "inactivo";

    /// <summary>Columnas y valores de origen de una fila nueva (modelo-logico §1).</summary>
    public const string ColumnasDeCreacion = "creado_en, creado_por, dispositivo_id";

    public const string ValoresDeCreacion = "@ahora, @u, @dsp";

    /// <summary>Asignaciones de cambio de una fila que se modifica: fecha, quién y versión.</summary>
    public const string AsignacionDeCambio = "actualizado_en = @ahora, actualizado_por = @u, version = version + 1";

    /// <summary>Parámetros de origen: <c>@ahora</c>, <c>@u</c> (usuario) y <c>@d</c> (terminal; nulo si la sesión no tiene).</summary>
    public static (string, object?)[] Origen(SesionActual sesion, DateTimeOffset ahora) =>
        [("@ahora", Truncar(ahora)), ("@u", sesion.UsuarioId), ("@dsp", sesion.DispositivoId == Guid.Empty ? null : sesion.DispositivoId)];

    /// <summary>Origen de una fila escrita desde el portal (enmienda E8): el usuario del portal y sin terminal.</summary>
    public static (string, object?)[] Origen(SesionDeOficina sesion, DateTimeOffset ahora) =>
        [("@ahora", Truncar(ahora)), ("@u", sesion.UsuarioId), ("@dsp", null)];

    public static (string, object?)[] Con(this (string, object?)[] origen, params (string, object?)[] mas) => [.. origen, .. mas];
}

internal static class Lectura
{
    public static decimal? DecimalONulo(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetDecimal(i);

    public static Guid? GuidONulo(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetGuid(i);

    public static string? TextoONulo(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetString(i);

    public static int? EnteroONulo(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetInt32(i);

    public static bool Bandera(System.Data.Common.DbDataReader l, int i) => l.GetBoolean(i);
}

/// <summary>Marca la operación que corre en segundo plano (la importación grande): no hay petición ni sesión, y los permisos se comprobaron al encolarla.</summary>
public sealed class ActorDeProceso
{
    public bool EnSegundoPlano { get; set; }
}

/// <summary>Los permisos de quien opera. En segundo plano no hay sesión que consultar: la importación se encoló con los permisos que exige y se aplican tal cual.</summary>
public sealed class PermisosDelActor(Plataforma.Core.Contratos.IPermisos permisos, ActorDeProceso actor)
{
    public Task<bool> TieneAsync(string permiso, CancellationToken cancelacion) => actor.EnSegundoPlano ? Task.FromResult(true) : permisos.TieneAsync(permiso, cancelacion);
}
