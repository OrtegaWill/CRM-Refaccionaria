using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using MySqlConnector;

namespace Plataforma.Compartido.Migraciones;

/// <summary>
/// Una relación que un guion declara para comprobar antes de ejecutarse: columna hija y columna del registro al que apunta. <c>SoloSucursal</c>: el central no lleva
/// esa llave, así que ahí no se comprueba.
/// </summary>
public sealed record RelacionDeclarada(string Tabla, string Columna, string Referida, string ColumnaReferida, bool SoloSucursal);

/// <summary>
/// Comprobación previa de filas huérfanas (IT-1301, NFR-INT-04). Un guion que agrega llaves foráneas declara cada relación en una línea
/// <c>-- huerfanas: tabla.columna -> referida.columna</c> (<c>-- huerfanas solo sucursal: …</c> si el central no lleva la llave). Antes de ejecutarlo se buscan las filas de todas las relaciones que apuntan a un registro que no existe:
/// si hay alguna, el guion no se ejecuta y el error dice tabla, columna, total e identificadores. Nunca corrige ni borra filas, ni muestra otra columna que los identificadores.
/// </summary>
public static partial class ComprobacionDeHuerfanas
{
    /// <summary>Filas que se listan, como máximo, por relación; el total siempre se dice completo.</summary>
    public const int FilasPorRelacion = 20;

    [GeneratedRegex(@"^\s*--\s*hu[eé]rfan[ao]s?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
    private static partial Regex PareceDeclaracion();

    [GeneratedRegex(@"^-- huerfanas(?<solo> solo sucursal)?: (?<tabla>[a-z0-9_]+)\.(?<columna>[a-z0-9_]+) -> (?<referida>[a-z0-9_]+)\.(?<columnaReferida>[a-z0-9_]+)$", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex Declaracion();

    /// <summary>Las relaciones que declara el guion. Una declaración mal escrita detiene la migración: ignorarla dejaría la llave sin comprobar.</summary>
    public static IReadOnlyList<RelacionDeclarada> Leer(string modulo, GuionMigracion guion)
    {
        ArgumentNullException.ThrowIfNull(guion);
        var relaciones = new List<RelacionDeclarada>();
        foreach (var linea in guion.Contenido.Split('\n').Select(l => l.TrimEnd()).Where(l => PareceDeclaracion().IsMatch(l)))
        {
            var partes = Declaracion().Match(linea);
            if (!partes.Success)
            {
                throw new MigracionInvalidaException(
                    $"Módulo '{modulo}': el guion {guion.Archivo} declara mal una relación por comprobar: «{linea.Trim()}». Se escribe «-- huerfanas: tabla.columna -> referida.columna» o «-- huerfanas solo sucursal: tabla.columna -> referida.columna».");
            }

            relaciones.Add(new RelacionDeclarada(
                partes.Groups["tabla"].Value, partes.Groups["columna"].Value, partes.Groups["referida"].Value, partes.Groups["columnaReferida"].Value,
                partes.Groups["solo"].Success));
        }

        return relaciones;
    }

    /// <summary>Lanza <see cref="MigracionInvalidaException"/> si alguna relación declarada para este modo tiene filas huérfanas. Solo lee.</summary>
    public static async Task ComprobarAsync(MySqlConnection conexion, string modulo, GuionMigracion guion, bool modoCentral, TimeSpan tiempoDeComando, CancellationToken cancelacion)
    {
        var hallazgos = new List<string>();
        try
        {
            foreach (var relacion in Leer(modulo, guion).Where(r => !(modoCentral && r.SoloSucursal)))
            {
                if (await BuscarAsync(conexion, relacion, tiempoDeComando, cancelacion) is { } hallazgo)
                {
                    hallazgos.Add(hallazgo);
                }
            }
        }
        catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.CommandTimeoutExpired)
        {
            throw new MigracionInvalidaException(
                $"Módulo '{modulo}': no se aplicó el guion {guion.Archivo}: se agotó el tiempo de comando ({(int)tiempoDeComando.TotalSeconds} s) al buscar filas huérfanas. "
                + "El disco o el servidor MySQL están lentos; el guion no se ejecutó y no cambió nada.");
        }
        catch (MySqlException ex)
        {
            throw new MigracionInvalidaException($"Módulo '{modulo}': no se aplicó el guion {guion.Archivo}: falló la búsqueda de filas huérfanas: {ex.Message}");
        }

        if (hallazgos.Count > 0)
        {
            // En una sola línea (el instalador muestra solo el final de la salida) y sin el signo igual (el central oculta los mensajes que parecen una cadena de conexión).
            throw new MigracionInvalidaException(
                $"Módulo '{modulo}': no se aplicó el guion {guion.Archivo} porque hay filas que apuntan a un registro que no existe. Este guion no cambió ni borró nada. "
                + "No continúe; haga un respaldo y avise al soporte con este mensaje. Filas: " + string.Join(" | ", hallazgos) + ".");
        }
    }

    private static async Task<string?> BuscarAsync(MySqlConnection conexion, RelacionDeclarada r, TimeSpan tiempoDeComando, CancellationToken cancelacion)
    {
        // Los nombres ya pasaron por la expresión estricta de Declaracion(): no traen comillas ni espacios.
        var huerfanas = $"FROM `{r.Tabla}` h WHERE h.`{r.Columna}` IS NOT NULL AND NOT EXISTS (SELECT 1 FROM `{r.Referida}` p WHERE p.`{r.ColumnaReferida}` = h.`{r.Columna}`)";
        var segundos = (int)Math.Ceiling(tiempoDeComando.TotalSeconds);

        await using var contar = new MySqlCommand("SELECT COUNT(*) " + huerfanas, conexion) { CommandTimeout = segundos };
        var total = Convert.ToInt64(await contar.ExecuteScalarAsync(cancelacion), CultureInfo.InvariantCulture);
        if (total == 0)
        {
            return null;
        }

        var texto = new StringBuilder(string.Create(CultureInfo.InvariantCulture, $"{r.Tabla}.{r.Columna} -> {r.Referida}, {total} {(total == 1 ? "fila" : "filas")}"));
        if (total > FilasPorRelacion)
        {
            texto.Append(CultureInfo.InvariantCulture, $" (se listan {FilasPorRelacion})");
        }

        var filas = string.Create(CultureInfo.InvariantCulture, $"SELECT BIN_TO_UUID(h.id), BIN_TO_UUID(h.`{r.Columna}`) {huerfanas} ORDER BY h.id LIMIT {FilasPorRelacion}");
        await using var listar = new MySqlCommand(filas, conexion) { CommandTimeout = segundos };
        await using var lector = await listar.ExecuteReaderAsync(cancelacion);
        var separador = ": ";
        while (await lector.ReadAsync(cancelacion))
        {
            texto.Append(separador).Append("fila ").Append(lector.GetString(0)).Append(" (busca ").Append(lector.GetString(1)).Append(')');
            separador = ", ";
        }

        return texto.ToString();
    }
}
