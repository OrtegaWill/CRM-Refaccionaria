using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Compras.Aplicacion;

/// <summary>
/// Comprobaciones de los datos de COM después de migrar o restaurar (SPEC-CORE-002; PI-PLA-06 y 07): referencias huérfanas, folios (BR-CORE-006) y devoluciones a
/// proveedor contra lo recibido (BR-COM-003). Solo lee. BR-COM-002 no se revisa: la tolerancia vigente al recibir permite exceso sin autorización.
/// </summary>
public sealed class VerificacionDeDatosDeCompras(IConexionOperacion operacion, ComandosSql sql, ISeriesParaVerificacion series) : IVerificacionDeDatos
{
    private static readonly RelacionInterna[] Relaciones =
    [
        new("com_compra_linea", "compra_id", "com_compra"),
        new("com_compra_linea", "producto_proveedor_id", "com_producto_proveedor"),
        new("com_recepcion", "compra_id", "com_compra"),
        new("com_recepcion", "corrige_a_id", "com_recepcion"),
        new("com_recepcion_linea", "recepcion_id", "com_recepcion"),
        new("com_recepcion_linea", "compra_linea_id", "com_compra_linea"),
        new("com_recepcion_linea", "recepcion_linea_origen_id", "com_recepcion_linea"),
        new("com_devolucion", "recepcion_id", "com_recepcion"),
        new("com_devolucion_linea", "devolucion_id", "com_devolucion"),
        new("com_devolucion_linea", "recepcion_linea_id", "com_recepcion_linea"),
        new("com_costo_historial", "recepcion_linea_id", "com_recepcion_linea"),
        new("com_orden_linea", "orden_id", "com_orden"),
        new("com_orden", "compra_id", "com_compra"),
    ];

    private static readonly (string Tabla, string Tipo)[] Folios =
    [
        ("com_compra", FoliosDeCompras.Compra),
        ("com_recepcion", FoliosDeCompras.Recepcion),
        ("com_devolucion", FoliosDeCompras.Devolucion),
        ("com_orden", FoliosDeCompras.Orden),
    ];

    public string Modulo => "com";

    public async Task<IReadOnlyList<ComprobacionDeDatos>> ComprobarAsync(CancellationToken cancelacion) =>
        (await operacion.EjecutarAsync(
            async ct =>
            {
                var resultados = new List<ComprobacionDeDatos>(await ReferenciasHuerfanas.ComprobarAsync(sql, Modulo, Relaciones, ct));
                var guardadas = await series.ListarAsync(ct);
                foreach (var (tabla, tipo) in Folios)
                {
                    resultados.Add(await FoliosAsync(tabla, tipo, guardadas, ct));
                }
                resultados.Add(await DevolucionesAsync(ct));
                return Resultado.Correcto<IReadOnlyList<ComprobacionDeDatos>>(resultados);
            },
            cancelacion)).Valor;

    /// <summary>Por línea de recepción y origen, lo devuelto al proveedor no pasa de lo recibido (o dañado) más sus correcciones (BR-COM-003).</summary>
    private Task<ComprobacionDeDatos> DevolucionesAsync(CancellationToken ct) => ContrastarAsync(
        "com.devoluciones",
        "SELECT COUNT(*) FROM com_devolucion_linea",
        "SELECT BIN_TO_UUID(v.recepcion_linea_id) FROM (SELECT recepcion_linea_id, origen, SUM(cantidad) AS cantidad FROM com_devolucion_linea GROUP BY recepcion_linea_id, origen) v " +
        "JOIN com_recepcion_linea l ON l.id = v.recepcion_linea_id LEFT JOIN (SELECT recepcion_linea_origen_id AS id, SUM(cantidad_recibida) AS recibida, SUM(cantidad_danada) AS danada " +
        "FROM com_recepcion_linea WHERE recepcion_linea_origen_id IS NOT NULL GROUP BY recepcion_linea_origen_id) c ON c.id = l.id " +
        "WHERE v.cantidad > IF(v.origen = 'danada', l.cantidad_danada + COALESCE(c.danada, 0), l.cantidad_recibida + COALESCE(c.recibida, 0)) ",
        ct);


    /// <summary>Cuenta lo revisado y las filas que rompen la invariante; <paramref name="malos"/> devuelve una fila por falla con su folio o identificador.</summary>
    private async Task<ComprobacionDeDatos> ContrastarAsync(string codigo, string revisados, string malos, CancellationToken ct)
    {
        var fallas = await sql.ContarAsync($"SELECT COUNT(*) FROM ({malos}) m", ct);
        var muestras = fallas == 0 ? [] : await sql.ListarAsync($"{malos} LIMIT {ReferenciasHuerfanas.Muestras}", l => l.GetString(0), ct);
        return new ComprobacionDeDatos(codigo, await sql.ContarAsync(revisados, ct), fallas, muestras);
    }

    /// <summary>Folios repetidos en una sucursal, sin serie, o que la serie volvería a entregar (BR-CORE-006).</summary>
    private async Task<ComprobacionDeDatos> FoliosAsync(string tabla, string tipo, IReadOnlyList<SerieParaVerificacion> guardadas, CancellationToken ct)
    {
        var revisados = await sql.ContarAsync($"SELECT COUNT(*) FROM {tabla}", ct);
        var malos = new List<string>(await sql.ListarAsync(
            $"SELECT MIN(folio) FROM {tabla} GROUP BY sucursal_id, folio_serie, folio_numero HAVING COUNT(*) > 1 LIMIT 100", l => "repetido " + l.GetString(0), ct));
        foreach (var sucursal in await sql.ListarAsync($"SELECT DISTINCT sucursal_id FROM {tabla}", l => l.GetGuid(0), ct))
        {
            if (guardadas.FirstOrDefault(s => s.SucursalId == sucursal && s.TipoDocumento == tipo) is not { } serie)
            {
                malos.Add($"sin serie {tipo} en la sucursal {sucursal}");
                continue;
            }

            malos.AddRange(await sql.ListarAsync(
                $"SELECT folio FROM {tabla} WHERE sucursal_id = @s AND folio_serie = @p AND folio_numero >= @sig LIMIT 100",
                l => "adelante de la serie " + l.GetString(0), ct, ("@s", sucursal), ("@p", serie.Prefijo), ("@sig", serie.Siguiente)));
        }

        return new ComprobacionDeDatos($"{Modulo}.folios.{tabla}", revisados, malos.Count, [.. malos.Take(ReferenciasHuerfanas.Muestras)]);
    }
}
