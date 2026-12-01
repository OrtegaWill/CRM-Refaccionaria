using System.Data.Common;

namespace Plataforma.Compartido.Datos;

/// <summary>
/// SQL directo sobre la conexión y la transacción de la operación, para las tablas que un módulo accede sin el ORM (parámetros con
/// nombre, sin concatenar valores). Cada llamada usa la transacción en curso; los valores <see cref="DateTimeOffset"/> se guardan en
/// hora universal.
/// </summary>
public sealed class ComandosSql(IConexionOperacion operacion)
{
    public async Task<int> EjecutarAsync(string sql, CancellationToken cancelacion, params (string Nombre, object? Valor)[] parametros)
    {
        await using var comando = Crear(sql, parametros);
        await AbrirAsync(cancelacion);
        return await comando.ExecuteNonQueryAsync(cancelacion);
    }

    public async Task<IReadOnlyList<T>> ListarAsync<T>(
        string sql, Func<DbDataReader, T> mapa, CancellationToken cancelacion, params (string Nombre, object? Valor)[] parametros)
    {
        ArgumentNullException.ThrowIfNull(mapa);
        await using var comando = Crear(sql, parametros);
        await AbrirAsync(cancelacion);
        await using var lector = await comando.ExecuteReaderAsync(cancelacion);
        var filas = new List<T>();
        while (await lector.ReadAsync(cancelacion))
        {
            filas.Add(mapa(lector));
        }

        return filas;
    }

    public async Task<T?> PrimeroAsync<T>(
        string sql, Func<DbDataReader, T> mapa, CancellationToken cancelacion, params (string Nombre, object? Valor)[] parametros)
        where T : class =>
        (await ListarAsync(sql, mapa, cancelacion, parametros)) is { Count: > 0 } filas ? filas[0] : null;

    public async Task<object?> EscalarAsync(string sql, CancellationToken cancelacion, params (string Nombre, object? Valor)[] parametros)
    {
        await using var comando = Crear(sql, parametros);
        await AbrirAsync(cancelacion);
        var valor = await comando.ExecuteScalarAsync(cancelacion);
        return valor is DBNull ? null : valor;
    }

    public async Task<long> ContarAsync(string sql, CancellationToken cancelacion, params (string Nombre, object? Valor)[] parametros) =>
        Convert.ToInt64(await EscalarAsync(sql, cancelacion, parametros) ?? 0L, System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Lee una fecha de la base como hora universal.</summary>
    public static DateTimeOffset Fecha(DbDataReader lector, int indice) =>
        new(DateTime.SpecifyKind(lector.GetDateTime(indice), DateTimeKind.Utc));

    public static DateTimeOffset? FechaONula(DbDataReader lector, int indice) =>
        lector.IsDBNull(indice) ? null : Fecha(lector, indice);

    public static Guid? GuidONulo(DbDataReader lector, int indice) => lector.IsDBNull(indice) ? null : lector.GetGuid(indice);

    public static string? TextoONulo(DbDataReader lector, int indice) => lector.IsDBNull(indice) ? null : lector.GetString(indice);

    private async Task AbrirAsync(CancellationToken cancelacion)
    {
        if (operacion.Conexion.State != System.Data.ConnectionState.Open)
        {
            await operacion.Conexion.OpenAsync(cancelacion);
        }
    }

    private DbCommand Crear(string sql, (string Nombre, object? Valor)[] parametros)
    {
        var comando = operacion.Conexion.CreateCommand();
        comando.CommandText = sql;
        comando.Transaction = operacion.Transaccion;
        foreach (var (nombre, valor) in parametros)
        {
            var parametro = comando.CreateParameter();
            parametro.ParameterName = nombre;
            parametro.Value = valor switch
            {
                null => DBNull.Value,
                DateTimeOffset f => f.UtcDateTime,
                _ => valor,
            };
            comando.Parameters.Add(parametro);
        }

        return comando;
    }
}
