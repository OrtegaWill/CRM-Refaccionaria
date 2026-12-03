using System.Globalization;
using System.Text.RegularExpressions;
using MySqlConnector;

namespace Plataforma.Compartido.Datos;

/// <summary>Resultado de una concesión: cuántos privilegios se concedieron y cuántos se quitaron.</summary>
public sealed record ResumenDeConcesion(int Concedidos, int Quitados, int TablasSinDeclarar);

/// <summary>
/// Concede a la cuenta de operar sus privilegios tabla por tabla, a partir de las declaraciones de los módulos (IT-055, modelo-fisico.md §6).
/// MySQL no deja quitar un privilegio de tabla concedido a nivel de base, por eso nunca se concede a nivel de base. Es repetible y converge:
/// primero concede lo que falta, después quita lo que sobra (incluido cualquier privilegio a nivel de base de una instalación con una sola
/// cuenta). Nunca quita antes de conceder, y si la migración que la precede falla no se llama: la cuenta conserva lo que ya tenía.
/// Se ejecuta con la cuenta de migrar, que lleva <c>GRANT OPTION</c> sobre su base.
/// </summary>
public static partial class ConcesionDePrivilegios
{
    [GeneratedRegex("^[A-Za-z0-9_$]{1,64}$")]
    private static partial Regex NombreValido();

    /// <summary>Pide al servidor la cuenta exacta (usuario y anfitrión) con la que entra la conexión dada: es la que se concede.</summary>
    public static async Task<(string Usuario, string Anfitrion)> CuentaDeLaConexionAsync(MySqlConnection conexion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(conexion);
        await using var comando = new MySqlCommand("SELECT CURRENT_USER()", conexion);
        var cuenta = Convert.ToString(await comando.ExecuteScalarAsync(cancelacion), CultureInfo.InvariantCulture) ?? string.Empty;
        var corte = cuenta.LastIndexOf('@');
        return corte <= 0 ? throw new InvalidOperationException("MySQL no devolvió la cuenta de la conexión.") : (cuenta[..corte], cuenta[(corte + 1)..]);
    }

    /// <summary>Los privilegios que corresponden a cada tabla existente: lo declarado, y lectura de las tablas de control de migraciones.</summary>
    public static Dictionary<string, OperacionesDeTabla> Deseados(
        IEnumerable<DeclaracionDeTablas> declaraciones, IEnumerable<string> modulosDelProducto, IReadOnlySet<string> existentes)
    {
        var deseados = new Dictionary<string, OperacionesDeTabla>(StringComparer.Ordinal);
        foreach (var tabla in declaraciones.SelectMany(d => d.Tablas).Where(t => existentes.Contains(t.Nombre)))
        {
            deseados[tabla.Nombre] = tabla.Operaciones | OperacionesDeTabla.Leer;
        }

        foreach (var control in modulosDelProducto.Select(m => m + "_migracion").Where(existentes.Contains))
        {
            deseados[control] = OperacionesDeTabla.Leer;
        }

        return deseados;
    }

    public static async Task<ResumenDeConcesion> ConcederAsync(
        MySqlConnection migrar, string baseDatos, string usuario, string anfitrion,
        IEnumerable<DeclaracionDeTablas> declaraciones, IEnumerable<string> modulosDelProducto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(migrar);
        ArgumentNullException.ThrowIfNull(declaraciones);
        ArgumentNullException.ThrowIfNull(modulosDelProducto);
        if (!NombreValido().IsMatch(baseDatos))
        {
            throw new InvalidOperationException("El nombre de la base no es válido para conceder privilegios.");
        }

        var cuenta = $"'{usuario.Replace("'", "''", StringComparison.Ordinal)}'@'{anfitrion.Replace("'", "''", StringComparison.Ordinal)}'";
        var existentes = (await Leer(migrar, "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE'", cancelacion))
            .Select(f => f[0]).ToHashSet(StringComparer.Ordinal);
        var deseados = Deseados(declaraciones, modulosDelProducto, existentes);

        var actuales = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var fila in await Leer(
                     migrar, "SELECT table_name, privilege_type FROM information_schema.table_privileges WHERE grantee = @g AND table_schema = DATABASE()", cancelacion, ("@g", cuenta)))
        {
            if (!actuales.TryGetValue(fila[0], out var conjunto))
            {
                actuales[fila[0]] = conjunto = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }

            conjunto.Add(fila[1]);
        }

        var concedidos = 0;
        foreach (var (tabla, operaciones) in deseados.OrderBy(d => d.Key, StringComparer.Ordinal))
        {
            var faltan = Nombres(operaciones).Where(p => !(actuales.GetValueOrDefault(tabla)?.Contains(p) ?? false)).ToList();
            if (faltan.Count > 0)
            {
                await Ejecutar(migrar, $"GRANT {string.Join(", ", faltan)} ON `{baseDatos}`.`{tabla}` TO {cuenta}", cancelacion);
                concedidos += faltan.Count;
            }
        }

        var quitados = 0;
        foreach (var (tabla, privilegios) in actuales.OrderBy(a => a.Key, StringComparer.Ordinal))
        {
            var deseado = deseados.TryGetValue(tabla, out var d) ? Nombres(d).ToHashSet(StringComparer.OrdinalIgnoreCase) : [];
            var sobran = privilegios.Where(p => !deseado.Contains(p)).OrderBy(p => p, StringComparer.Ordinal).ToList();
            if (sobran.Count > 0 && existentes.Contains(tabla))
            {
                await Ejecutar(migrar, $"REVOKE {string.Join(", ", sobran)} ON `{baseDatos}`.`{tabla}` FROM {cuenta}", cancelacion);
                quitados += sobran.Count;
            }
        }

        // Una instalación de una sola cuenta le dio todo a nivel de base: se quita al final, cuando ya tiene sus privilegios por tabla.
        var nivelBase = await Leer(
            migrar, "SELECT COUNT(*) FROM information_schema.schema_privileges WHERE grantee = @g AND table_schema = DATABASE()", cancelacion, ("@g", cuenta));
        if (nivelBase.Count > 0 && int.Parse(nivelBase[0][0], CultureInfo.InvariantCulture) > 0)
        {
            await Ejecutar(migrar, $"REVOKE ALL PRIVILEGES ON `{baseDatos}`.* FROM {cuenta}", cancelacion);
            quitados += int.Parse(nivelBase[0][0], CultureInfo.InvariantCulture);
        }

        var sinDeclarar = existentes.Count(t => !deseados.ContainsKey(t));
        return new ResumenDeConcesion(concedidos, quitados, sinDeclarar);
    }

    private static IEnumerable<string> Nombres(OperacionesDeTabla o)
    {
        if (o.HasFlag(OperacionesDeTabla.Leer))
        {
            yield return "SELECT";
        }

        if (o.HasFlag(OperacionesDeTabla.Insertar))
        {
            yield return "INSERT";
        }

        if (o.HasFlag(OperacionesDeTabla.Actualizar))
        {
            yield return "UPDATE";
        }

        if (o.HasFlag(OperacionesDeTabla.Borrar))
        {
            yield return "DELETE";
        }
    }

    private static async Task Ejecutar(MySqlConnection conexion, string sql, CancellationToken cancelacion)
    {
        await using var comando = new MySqlCommand(sql, conexion);
        await comando.ExecuteNonQueryAsync(cancelacion);
    }

    private static async Task<List<string[]>> Leer(MySqlConnection conexion, string sql, CancellationToken cancelacion, params (string Nombre, object Valor)[] parametros)
    {
        await using var comando = new MySqlCommand(sql, conexion);
        foreach (var (nombre, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nombre, valor);
        }

        await using var lector = await comando.ExecuteReaderAsync(cancelacion);
        var filas = new List<string[]>();
        while (await lector.ReadAsync(cancelacion))
        {
            filas.Add(Enumerable.Range(0, lector.FieldCount).Select(i => Convert.ToString(lector.GetValue(i), CultureInfo.InvariantCulture) ?? string.Empty).ToArray());
        }

        return filas;
    }
}
