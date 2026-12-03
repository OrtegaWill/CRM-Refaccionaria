using System.Data.Common;
using Plataforma.Compartido.Datos;

namespace Plataforma.Fiscal.Aplicacion.Comprobantes;

/// <summary>Un documento de venta que el comprobante ampara, sustituye o corrige.</summary>
public sealed record DocumentoDeComprobanteDto(Guid DocumentoId, string Papel, decimal Total, bool Activo);

/// <summary>
/// El comprobante como lo devuelve la API (SPEC-FIS-001 §6.1 punto 6). Esta parte trae el encabezado y sus documentos; relacionados, rechazo en palabras y acciones llegan con las
/// consultas (cuarto encargo de IT-072). Nunca lleva XML, certificado ni llave.
/// </summary>
public sealed record ComprobanteDto(
    Guid Id,
    string Tipo,
    string Estado,
    bool RequiereAtencion,
    string? AtencionMotivo,
    string Ambiente,
    string Serie,
    string Folio,
    DateTime Fecha,
    string? Uuid,
    DateTimeOffset? TimbradoEn,
    string EmisorRfc,
    string EmisorNombre,
    Guid? ReceptorTerceroId,
    string ReceptorRfc,
    string ReceptorNombre,
    string UsoCfdi,
    string? FormaPago,
    string? MetodoPago,
    string Moneda,
    decimal Subtotal,
    decimal Descuento,
    decimal Impuestos,
    decimal Total,
    string? RechazoCodigo,
    string? RechazoMensaje,
    IReadOnlyList<DocumentoDeComprobanteDto> Documentos,
    int Version,
    DateTimeOffset CreadoEn);

/// <summary>Lee comprobantes de la sucursal. Siempre filtra por empresa y sucursal (BR-CORE-001): lo ajeno no existe.</summary>
public sealed class LecturaDeComprobantes(ComandosSql sql)
{
    private const string Columnas =
        "id, tipo, estado, requiere_atencion, atencion_motivo, ambiente, serie, folio, fecha, uuid, timbrado_en, emisor_rfc, emisor_nombre, receptor_tercero_id, receptor_rfc, receptor_nombre, " +
        "uso_cfdi, forma_pago, metodo_pago, moneda, subtotal, descuento, impuestos, total, rechazo_codigo, rechazo_mensaje, version, creado_en";

    public async Task<ComprobanteDto?> ObtenerAsync(Guid empresaId, Guid sucursalId, Guid id, CancellationToken cancelacion)
    {
        var fila = Utiles.Primero(await sql.ListarAsync(
            $"SELECT {Columnas} FROM fis_comprobante WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", Leer, cancelacion, ("@i", id), ("@e", empresaId), ("@s", sucursalId)));
        if (fila is null)
        {
            return null;
        }

        var documentos = await sql.ListarAsync(
            "SELECT documento_venta_id, papel, total, activo FROM fis_comprobante_documento WHERE comprobante_id = @i AND empresa_id = @e AND sucursal_id = @s ORDER BY documento_venta_id",
            l => new DocumentoDeComprobanteDto(l.GetGuid(0), l.GetString(1), l.GetDecimal(2), l.GetBoolean(3)), cancelacion, ("@i", id), ("@e", empresaId), ("@s", sucursalId));
        return fila with { Documentos = documentos };
    }

    /// <summary>El comprobante vivo que ampara el documento (fila <c>activo = 1</c> con papel <c>ampara</c>), o nulo.</summary>
    public async Task<Guid?> QuienAmparaAsync(Guid empresaId, Guid sucursalId, Guid documentoId, CancellationToken cancelacion) =>
        (await sql.ListarAsync(
            "SELECT comprobante_id FROM fis_comprobante_documento WHERE ampara_activo = @d AND empresa_id = @e AND sucursal_id = @s",
            l => Tuple.Create(l.GetGuid(0)), cancelacion, ("@d", documentoId), ("@e", empresaId), ("@s", sucursalId))) is [var t, ..] ? t.Item1 : null;

    private static ComprobanteDto Leer(DbDataReader l) => new(
        l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetBoolean(3), Utiles.TextoONulo(l, 4), l.GetString(5), l.GetString(6), l.GetString(7), l.GetDateTime(8), Utiles.TextoONulo(l, 9),
        Utiles.FechaONula(l, 10), l.GetString(11), l.GetString(12), Utiles.GuidONulo(l, 13), l.GetString(14), l.GetString(15), l.GetString(16), Utiles.TextoONulo(l, 17), Utiles.TextoONulo(l, 18),
        l.GetString(19), l.GetDecimal(20), l.GetDecimal(21), l.GetDecimal(22), l.GetDecimal(23), Utiles.TextoONulo(l, 24), Utiles.TextoONulo(l, 25), [], l.GetInt32(26), Utiles.Fecha(l, 27));
}
