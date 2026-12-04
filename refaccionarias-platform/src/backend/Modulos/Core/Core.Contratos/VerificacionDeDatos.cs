using Plataforma.Compartido.Datos;

namespace Plataforma.Core.Contratos;

/// <summary>Lo que dio una comprobación de datos: cuántas filas se revisaron, cuántas fallan y algunas de ellas (identificadores o folios, nunca datos personales).</summary>
public sealed record ComprobacionDeDatos(string Codigo, long Revisados, long Fallas, IReadOnlyList<string> Muestras)
{
    public bool Pasa => Fallas == 0;
}

/// <summary>
/// Verificación de los datos de un módulo después de migrar o restaurar (lista de liberación 4.2, 4.5 y 5.3; PI-PLA-06 y 07). Cada módulo revisa solo sus
/// tablas, corre sin sesión, sobre toda la base de la sucursal, y solo lee: nunca corrige un dato.
/// </summary>
public interface IVerificacionDeDatos
{
    /// <summary>Código del módulo, como en su declaración.</summary>
    string Modulo { get; }

    Task<IReadOnlyList<ComprobacionDeDatos>> ComprobarAsync(CancellationToken cancelacion);
}

/// <summary>Una serie de folios tal como está guardada.</summary>
public sealed record SerieParaVerificacion(Guid SucursalId, string TipoDocumento, string Prefijo, long Siguiente);

/// <summary>Las series de folios, para que cada módulo contraste sus documentos con ellas sin leer las tablas de CORE.</summary>
public interface ISeriesParaVerificacion
{
    /// <summary>Se llama dentro de la transacción de quien verifica.</summary>
    Task<IReadOnlyList<SerieParaVerificacion>> ListarAsync(CancellationToken cancelacion);
}

/// <summary>Una referencia entre dos tablas del mismo módulo: <c>Hija.Columna</c> apunta a <c>Padre.id</c>.</summary>
public sealed record RelacionInterna(string Hija, string Columna, string Padre);

/// <summary>
/// Busca referencias huérfanas. La restauración de un respaldo carga los datos sin revisar las llaves foráneas, así que se comprueban con una consulta.
/// Cada módulo pasa solo relaciones entre sus propias tablas.
/// </summary>
public static class ReferenciasHuerfanas
{
    public const int Muestras = 5;

    public static async Task<IReadOnlyList<ComprobacionDeDatos>> ComprobarAsync(ComandosSql sql, string modulo, IEnumerable<RelacionInterna> relaciones, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(relaciones);
        var resultados = new List<ComprobacionDeDatos>();
        foreach (var r in relaciones)
        {
            var desde = $" FROM {r.Hija} h LEFT JOIN {r.Padre} p ON p.id = h.{r.Columna} WHERE h.{r.Columna} IS NOT NULL AND p.id IS NULL";
            var revisados = await sql.ContarAsync($"SELECT COUNT({r.Columna}) FROM {r.Hija}", cancelacion);
            var fallas = await sql.ContarAsync("SELECT COUNT(*)" + desde, cancelacion);
            var muestras = fallas == 0 ? [] : await sql.ListarAsync($"SELECT h.{r.Columna}" + desde + " LIMIT " + Muestras, l => l.GetGuid(0).ToString(), cancelacion);
            resultados.Add(new ComprobacionDeDatos($"{modulo}.huerfanas.{r.Hija}.{r.Columna}", revisados, fallas, muestras));
        }

        return resultados;
    }
}
