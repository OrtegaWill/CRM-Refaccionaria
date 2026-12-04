using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Fiscal.Aplicacion;

/// <summary>
/// Comprobaciones de los datos de FIS después de migrar o restaurar (SPEC-CORE-002; PI-PLA-06 y 07): referencias huérfanas, un documento amparado una sola vez
/// (BR-FIS-002) y XML timbrado completo de cada comprobante con timbre (SPEC-FIS-001). Solo lee.
/// </summary>
public sealed class VerificacionDeDatosDeFiscal(IConexionOperacion operacion, ComandosSql sql) : IVerificacionDeDatos
{
    private static readonly RelacionInterna[] Relaciones =
    [
        new("fis_comprobante", "sustituye_a_id", "fis_comprobante"),
        new("fis_comprobante_concepto", "comprobante_id", "fis_comprobante"),
        new("fis_comprobante_impuesto", "concepto_id", "fis_comprobante_concepto"),
        new("fis_comprobante_documento", "comprobante_id", "fis_comprobante"),
        new("fis_comprobante_relacion", "comprobante_id", "fis_comprobante"),
        new("fis_comprobante_relacion", "relacionado_id", "fis_comprobante"),
        new("fis_comprobante_xml", "comprobante_id", "fis_comprobante"),
        new("fis_cola", "comprobante_id", "fis_comprobante"),
        new("fis_bitacora", "comprobante_id", "fis_comprobante"),
    ];

    private static readonly (string Tabla, string Tipo)[] Folios =
    [
    ];

    public string Modulo => "fis";

    public async Task<IReadOnlyList<ComprobacionDeDatos>> ComprobarAsync(CancellationToken cancelacion) =>
        (await operacion.EjecutarAsync(
            async ct =>
            {
                var resultados = new List<ComprobacionDeDatos>(await ReferenciasHuerfanas.ComprobarAsync(sql, Modulo, Relaciones, ct));
                resultados.Add(await AmparoAsync(ct));
                resultados.Add(await XmlAsync(ct));
                return Resultado.Correcto<IReadOnlyList<ComprobacionDeDatos>>(resultados);
            },
            cancelacion)).Valor;

    /// <summary>Una venta la ampara a lo más un enlace activo, y un comprobante rechazado, descartado o cancelado no conserva enlaces activos (BR-FIS-002).</summary>
    private Task<ComprobacionDeDatos> AmparoAsync(CancellationToken ct) => ContrastarAsync(
        "fis.documentos.una_vez",
        "SELECT COUNT(DISTINCT documento_venta_id) FROM fis_comprobante_documento",
        "SELECT MIN(d.documento_folio) FROM fis_comprobante_documento d JOIN fis_comprobante c ON c.id = d.comprobante_id WHERE d.activo = 1 GROUP BY d.documento_venta_id " +
        "HAVING SUM(d.papel = 'ampara') > 1 OR SUM(c.estado IN ('rechazado', 'descartado', 'cancelado')) > 0 ",
        ct);

    /// <summary>Todo comprobante con timbre conserva su XML timbrado y el contenido coincide con su huella (SPEC-FIS-001).</summary>
    private Task<ComprobacionDeDatos> XmlAsync(CancellationToken ct) => ContrastarAsync(
        "fis.timbrados.xml",
        "SELECT COUNT(*) FROM fis_comprobante WHERE estado IN ('timbrado', 'cancelacionEnProceso', 'cancelado')",
        "SELECT CONCAT(c.serie, ' ', c.folio) FROM fis_comprobante c LEFT JOIN fis_comprobante_xml x ON x.comprobante_id = c.id AND x.tipo = 'timbrado' " +
        "WHERE c.estado IN ('timbrado', 'cancelacionEnProceso', 'cancelado') AND (x.id IS NULL OR x.sha256 <> UNHEX(SHA2(x.contenido, 256))) ",
        ct);


    /// <summary>Cuenta lo revisado y las filas que rompen la invariante; <paramref name="malos"/> devuelve una fila por falla con su folio o identificador.</summary>
    private async Task<ComprobacionDeDatos> ContrastarAsync(string codigo, string revisados, string malos, CancellationToken ct)
    {
        var fallas = await sql.ContarAsync($"SELECT COUNT(*) FROM ({malos}) m", ct);
        var muestras = fallas == 0 ? [] : await sql.ListarAsync($"{malos} LIMIT {ReferenciasHuerfanas.Muestras}", l => l.GetString(0), ct);
        return new ComprobacionDeDatos(codigo, await sql.ContarAsync(revisados, ct), fallas, muestras);
    }
}
