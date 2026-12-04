using System.Globalization;
using Plataforma.Compartido.Datos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Caja.Aplicacion;

/// <summary>
/// Implementa <see cref="IPagosRecibidosDeDocumento"/> (SPEC-FIS-001 §6.1, C2) sobre <c>pos_pago</c>. No lee la sesión: la empresa y la sucursal son datos. Solo los pagos
/// recibidos (importe positivo) de documentos de venta, netos de cambio; los reembolsos son renglones negativos y no salen. No lee ni calcula nada del corte.
/// </summary>
public sealed class ConsultarPagosRecibidos(ComandosSql sql) : IPagosRecibidosDeDocumento
{
    public async Task<IReadOnlyList<PagoRecibidoDeDocumento>> PorDocumentosAsync(
        Guid empresaId, Guid sucursalId, IReadOnlyCollection<Guid> documentoIds, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(documentoIds);
        if (documentoIds.Count == 0)
        {
            return [];
        }

        var parametros = new List<(string, object?)> { ("@e", empresaId), ("@s", sucursalId), ("@t", RegistroDePagos.DocumentoDeVenta) };
        parametros.AddRange(documentoIds.Distinct().Select((id, i) => ("@d" + i.ToString(CultureInfo.InvariantCulture), (object?)id)));
        var documentos = string.Join(", ", parametros.Skip(3).Select(p => p.Item1));
        return await sql.ListarAsync(
            $"SELECT pagado_id, forma_pago_id, importe - cambio FROM pos_pago WHERE pagado_tipo = @t AND pagado_id IN ({documentos}) AND empresa_id = @e AND sucursal_id = @s AND importe > 0 "
            + "ORDER BY pagado_id, creado_en, id",
            l => new PagoRecibidoDeDocumento(l.GetGuid(0), l.GetString(1), l.GetDecimal(2)), cancelacion, [.. parametros]);
    }
}
