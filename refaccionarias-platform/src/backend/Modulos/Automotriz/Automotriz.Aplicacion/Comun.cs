using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Automotriz.Aplicacion;

/// <summary>Los cerrojos de empresa de AUT (<c>aut_cerrojo</c>): una fila por empresa y nombre, bloqueada hasta confirmar o revertir. Siempre se toman antes que cualquier fila.</summary>
internal static class Cerrojos
{
    public const string Version = "version";
    public const string Sustitucion = "sustitucion";

    /// <summary>
    /// Crea la fila si falta y la deja bloqueada en exclusiva, en <b>una sola sentencia</b>. No partirla en «INSERT IGNORE» y «SELECT … FOR UPDATE» (IT-065): ante la
    /// fila ya existente, el primero deja un bloqueo compartido, y dos transacciones que lo tengan a la vez se interbloquean al pedir el exclusivo. Con
    /// «ON DUPLICATE KEY UPDATE», InnoDB pide el exclusivo de entrada y quien llega después espera en fila. La actualización no cambia nada.
    /// </summary>
    public static async Task TomarAsync(ComandosSql sql, IReloj reloj, Guid empresaId, string nombre, CancellationToken ct) =>
        _ = await sql.EjecutarAsync(
            "INSERT INTO aut_cerrojo (empresa_id, nombre, creado_en) VALUES (@e, @n, @ahora) ON DUPLICATE KEY UPDATE nombre = nombre",
            ct, ("@e", empresaId), ("@n", nombre), ("@ahora", Utiles.Truncar(reloj.Ahora)));
}

/// <summary>Busca un ciclo en las sustituciones (BR-AUT-004): «A sustituida por B» es la arista A a B.</summary>
internal static class CiclosDeSustitucion
{
    public static bool Tiene(IEnumerable<(string Origen, string Destino)> aristas)
    {
        var salidas = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var entradas = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (o, d) in aristas)
        {
            if (!salidas.TryGetValue(o, out var l))
            {
                salidas[o] = l = [];
            }

            l.Add(d);
            entradas[d] = entradas.GetValueOrDefault(d) + 1;
            _ = entradas.TryAdd(o, 0);
        }

        // Kahn: si al quitar los nodos sin entradas quedan nodos, hay ciclo.
        var cola = new Queue<string>(entradas.Where(k => k.Value == 0).Select(k => k.Key));
        var quitados = 0;
        while (cola.Count > 0)
        {
            var n = cola.Dequeue();
            quitados++;
            if (salidas.TryGetValue(n, out var siguientes))
            {
                foreach (var s in siguientes)
                {
                    if (--entradas[s] == 0)
                    {
                        cola.Enqueue(s);
                    }
                }
            }
        }

        return quitados < entradas.Count;
    }
}

/// <summary>
/// Escribe lo que toda operación de AUT deja: la bitácora con el valor anterior y el nuevo (BR-CORE-003) y el evento en la bandeja de salida, ambos dentro
/// de la transacción de la operación (regla dura 11). Los valores que se anotan nunca llevan secretos.
/// </summary>
public sealed class RegistroDeCambios(IBitacora bitacora, IEventos eventos, IReloj reloj)
{
    public const int VersionDeEvento = 1;

    public Task BitacoraAsync(
        string entidad, Guid id, string accion, IReadOnlyDictionary<string, object?>? anteriores, IReadOnlyDictionary<string, object?>? nuevos, CancellationToken cancelacion) =>
        bitacora.RegistrarAsync(new EntradaDeBitacora(entidad, id, accion, anteriores, nuevos), cancelacion);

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
            if (!Equals(anterior, valor))
            {
                anteriores[campo] = anterior;
                nuevos[campo] = valor;
            }
        }

        return (anteriores, nuevos);
    }
}

internal static class Utiles
{
    /// <summary>La hora, truncada al milisegundo que guarda <c>DATETIME(3)</c>, para que lo escrito y lo comparado coincidan.</summary>
    public static DateTimeOffset Truncar(DateTimeOffset f) => new(f.UtcTicks - (f.UtcTicks % TimeSpan.TicksPerMillisecond), TimeSpan.Zero);

    /// <summary>Escapa los comodines de <c>LIKE</c> en un texto que se busca tal cual.</summary>
    public static string EscaparLike(string texto) =>
        texto.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);

    /// <summary>El cuerpo trajo ese campo (aunque sea <c>null</c>, que lo borra).</summary>
    public static bool Presente(IReadOnlySet<string>? campos, string nombre) => campos is not null && campos.Contains(nombre);

    public const string ColumnasDeCreacion = "creado_en, creado_por, dispositivo_id";

    public const string ValoresDeCreacion = "@ahora, @u, @dsp";

    public const string AsignacionDeCambio = "actualizado_en = @ahora, actualizado_por = @u, version = version + 1";

    /// <summary>Parámetros de origen: <c>@ahora</c>, <c>@u</c> (usuario) y <c>@dsp</c> (terminal; nulo si la sesión no tiene).</summary>
    public static (string, object?)[] Origen(SesionActual sesion, DateTimeOffset ahora) =>
        [("@ahora", Truncar(ahora)), ("@u", sesion.UsuarioId), ("@dsp", sesion.DispositivoId == Guid.Empty ? null : sesion.DispositivoId)];

    public static (string, object?)[] Con(this (string, object?)[] origen, params (string, object?)[] mas) => [.. origen, .. mas];

    /// <summary>El primer elemento o el valor por omisión, sin recorrer una lista que ya se indexa.</summary>
    public static T? Primero<T>(this IReadOnlyList<T> lista) => lista.Count > 0 ? lista[0] : default;

    public static string OrigenDe(Guid? empresaId) => empresaId is null ? "plataforma" : "empresa";
}

internal static class Lectura
{
    public static Guid? GuidONulo(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetGuid(i);

    public static string? TextoONulo(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetString(i);

    public static int? EnteroONulo(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetInt32(i);

    public static DateTimeOffset? FechaONula(System.Data.Common.DbDataReader l, int i) => l.IsDBNull(i) ? null : new DateTimeOffset(DateTime.SpecifyKind(l.GetDateTime(i), DateTimeKind.Utc));
}

/// <summary>
/// Los pedazos de SQL que deciden qué filas ve una empresa y cuáles son efectivas. Los comparten todas las consultas de AUT (y las de búsqueda de la parte 3)
/// para que «visible» y «efectiva» signifiquen lo mismo en todas partes (BR-AUT-001; SPEC-AUT-001 §5.1, «Efectividad»).
/// </summary>
public static class SqlDeAutomotriz
{
    /// <summary>Parámetro de la empresa de la sesión que usan todos los fragmentos.</summary>
    public const string ParametroEmpresa = "@e";

    /// <summary>La fila es de la empresa de la sesión o de la plataforma (empresa nula): lo único que una empresa ve.</summary>
    public static string Visible(string alias) => $"({alias}.empresa_id = @e OR {alias}.empresa_id IS NULL)";

    /// <summary>La versión activa del alcance de la fila: <c>LEFT JOIN</c> que acompaña a <see cref="Efectiva"/>.</summary>
    public static string UnirVersionActiva(string alias, string aliasVersion) =>
        $"LEFT JOIN aut_version_catalogo {aliasVersion} ON {aliasVersion}.alcance_clave = {alias}.alcance_clave AND {aliasVersion}.estado = 'activa'";

    /// <summary>
    /// Una aplicación o referencia cruzada es efectiva si no está retirada y, o es de captura manual (sin versión), o su rango de versiones contiene el
    /// número de la versión activa de su alcance. Sin versión activa, lo que viene de una versión no es efectivo.
    /// </summary>
    public static string Efectiva(string alias, string aliasVersion) =>
        $"({alias}.estado = 'vigente' AND ({alias}.version_desde IS NULL OR ({aliasVersion}.numero IS NOT NULL AND {alias}.version_desde <= {aliasVersion}.numero AND ({alias}.version_hasta IS NULL OR {alias}.version_hasta > {aliasVersion}.numero))))";
}
