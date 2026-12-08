using MySqlConnector;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>Los conteos reales de la base (<c>conteos.json</c>): solo lectura, por tabla. El validador de D2 los compara con lo que pide la especificación.</summary>
public static class ConteosDeLaBase
{
    /// <summary>Tablas de datos maestros que se cuentan (nombres fijos de las migraciones; no vienen del usuario).</summary>
    public static readonly string[] Tablas =
    [
        "core_usuario", "core_rol", "core_asignacion_rol", "core_motivo", "core_serie_folio", "syn_dispositivo",
        "cat_categoria", "cat_marca", "cat_unidad_medida", "cat_impuesto", "cat_lista_precio", "cat_concepto", "cat_precio",
        "ter_tercero", "ter_tercero_rol", "fin_linea_credito", "inv_almacen", "inv_saldo", "inv_movimiento", "pos_caja", "crm_etapa",
    ];

    public static async Task<SortedDictionary<string, long>> LeerAsync(string cadena, CancellationToken cancelacion)
    {
        var conteos = new SortedDictionary<string, long>(StringComparer.Ordinal);
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync(cancelacion);
        foreach (var tabla in Tablas)
        {
            await using var comando = new MySqlCommand($"SELECT COUNT(*) FROM `{tabla}`", conexion);
            conteos[tabla] = Convert.ToInt64(await comando.ExecuteScalarAsync(cancelacion), System.Globalization.CultureInfo.InvariantCulture);
        }

        return conteos;
    }
}
