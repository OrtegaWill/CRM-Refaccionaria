using MySqlConnector;

namespace Plataforma.Herramientas.GeneradorDemo.Historial;

/// <summary>Los conteos de <c>conteos.json</c> y del manifiesto: los de maestros (D1) más los del historial, con sentencias de solo lectura.</summary>
public static class ConteosDelHistorial
{
    private static readonly (string Concepto, string Sql)[] Consultas =
    [
        ("ven_documento", "SELECT COUNT(*) FROM ven_documento"),
        ("ven_documento_linea", "SELECT COUNT(*) FROM ven_documento_linea"),
        ("ven_documento.cancelado", "SELECT COUNT(*) FROM ven_documento WHERE estado = 'cancelado'"),
        ("ven_devolucion", "SELECT COUNT(*) FROM ven_devolucion"),
        ("pos_turno", "SELECT COUNT(*) FROM pos_turno"),
        ("pos_corte", "SELECT COUNT(*) FROM pos_corte"),
        ("pos_pago", "SELECT COUNT(*) FROM pos_pago"),
        ("pos_movimiento_caja", "SELECT COUNT(*) FROM pos_movimiento_caja"),
        ("fis_comprobante", "SELECT COUNT(*) FROM fis_comprobante"),
        ("tal_orden", "SELECT COUNT(*) FROM tal_orden"),
    ];

    public static async Task<SortedDictionary<string, long>> LeerTodoAsync(string cadena, CancellationToken cancelacion)
    {
        var conteos = await ConteosDeLaBase.LeerAsync(cadena, cancelacion);
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync(cancelacion);
        foreach (var (concepto, sql) in Consultas)
        {
            await using var comando = new MySqlCommand(sql, conexion);
            conteos[concepto] = Convert.ToInt64(await comando.ExecuteScalarAsync(cancelacion), System.Globalization.CultureInfo.InvariantCulture);
        }

        return conteos;
    }

    /// <summary>Totales por día local (ventas confirmadas y su suma): la huella de reproducibilidad de AC-DEMO-11 y CP-DEMO-204.</summary>
    public static async Task<SortedDictionary<string, string>> TotalesPorDiaAsync(string cadena, CancellationToken cancelacion)
    {
        var totales = new SortedDictionary<string, string>(StringComparer.Ordinal);
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync(cancelacion);
        await using var comando = new MySqlCommand(
            "SELECT DATE_FORMAT(fecha_local, '%Y-%m-%d'), COUNT(*), CAST(SUM(total) AS CHAR) FROM ven_documento GROUP BY fecha_local ORDER BY fecha_local", conexion);
        await using var lector = await comando.ExecuteReaderAsync(cancelacion);
        while (await lector.ReadAsync(cancelacion))
        {
            totales[lector.GetString(0)] = $"{lector.GetInt64(1)}|{lector.GetString(2)}";
        }

        return totales;
    }
}
