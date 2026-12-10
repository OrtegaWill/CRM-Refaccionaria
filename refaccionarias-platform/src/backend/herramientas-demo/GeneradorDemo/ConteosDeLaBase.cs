using MySqlConnector;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>Los conteos reales de la base (<c>conteos.json</c>): solo lectura, por tabla. El validador de D2 los compara con lo que pide la especificación.</summary>
public static class ConteosDeLaBase
{
    /// <summary>Un conteo por tabla de datos maestros, como sentencia completa de solo lectura (la regla de inmutabilidad de INV exige leer o insertar, nunca nombrar la tabla suelta).</summary>
    private static readonly (string Tabla, string Sql)[] Consultas =
    [
        ("core_usuario", "SELECT COUNT(*) FROM core_usuario"),
        ("core_rol", "SELECT COUNT(*) FROM core_rol"),
        ("core_asignacion_rol", "SELECT COUNT(*) FROM core_asignacion_rol"),
        ("core_motivo", "SELECT COUNT(*) FROM core_motivo"),
        ("core_serie_folio", "SELECT COUNT(*) FROM core_serie_folio"),
        ("syn_dispositivo", "SELECT COUNT(*) FROM syn_dispositivo"),
        ("cat_categoria", "SELECT COUNT(*) FROM cat_categoria"),
        ("cat_marca", "SELECT COUNT(*) FROM cat_marca"),
        ("cat_unidad_medida", "SELECT COUNT(*) FROM cat_unidad_medida"),
        ("cat_impuesto", "SELECT COUNT(*) FROM cat_impuesto"),
        ("cat_lista_precio", "SELECT COUNT(*) FROM cat_lista_precio"),
        ("cat_concepto", "SELECT COUNT(*) FROM cat_concepto"),
        ("cat_precio", "SELECT COUNT(*) FROM cat_precio"),
        ("ter_tercero", "SELECT COUNT(*) FROM ter_tercero"),
        ("ter_tercero_rol", "SELECT COUNT(*) FROM ter_tercero_rol"),
        ("fin_linea_credito", "SELECT COUNT(*) FROM fin_linea_credito"),
        ("inv_almacen", "SELECT COUNT(*) FROM inv_almacen"),
        ("inv_saldo", "SELECT COUNT(*) FROM inv_saldo"),
        ("inventario_movimientos", "SELECT COUNT(*) FROM inv_movimiento"),
        ("pos_caja", "SELECT COUNT(*) FROM pos_caja"),
        ("crm_etapa", "SELECT COUNT(*) FROM crm_etapa"),
        // IT-471: catálogos del SAT dentro de la base (solo la versión vigente).
        ("fis_catalogo_version.vigente", "SELECT COUNT(*) FROM fis_catalogo_version WHERE estado = 'vigente'"),
        ("fis_catalogo_valor", "SELECT COUNT(*) FROM fis_catalogo_valor v JOIN fis_catalogo_version r ON r.id = v.version_id WHERE r.estado = 'vigente'"),
        ("fis_catalogo_valor.catalogos", "SELECT COUNT(DISTINCT v.catalogo) FROM fis_catalogo_valor v JOIN fis_catalogo_version r ON r.id = v.version_id WHERE r.estado = 'vigente'"),
    ];

    public static async Task<SortedDictionary<string, long>> LeerAsync(string cadena, CancellationToken cancelacion)
    {
        var conteos = new SortedDictionary<string, long>(StringComparer.Ordinal);
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync(cancelacion);
        foreach (var (tabla, sql) in Consultas)
        {
            await using var comando = new MySqlCommand(sql, conexion);
            conteos[tabla] = Convert.ToInt64(await comando.ExecuteScalarAsync(cancelacion), System.Globalization.CultureInfo.InvariantCulture);
        }

        return conteos;
    }
}
