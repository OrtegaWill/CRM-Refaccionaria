using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Fiscal.Aplicacion.Comprobantes;

/// <summary>
/// <see cref="IRestriccionesDeDocumento"/> (SPEC-FIS-001 §6.1 punto 7; CP-FIS-74): una venta con una fila <c>activo = 1</c> en <c>fis_comprobante_documento</c> (amparada, en sustitución o
/// corregida por un egreso vivo) no se cancela. VEN la llama dentro de «Cancelar» con su documento bloqueado; la lectura toma un bloqueo compartido para ver lo ya confirmado, aunque la
/// transacción de VEN haya empezado antes (punto 7, «Carrera entre facturar y cancelar la venta»). Solo lectura.
/// </summary>
public sealed class RestriccionFiscalDeDocumento(IContextoOperacion contexto, ComandosSql sql) : IRestriccionesDeDocumento
{
    public async Task<RestriccionDeDocumento> PuedeCancelarAsync(Guid documentoId, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var factura = Utiles.Primero(await sql.ListarAsync(
            "SELECT c.serie, c.folio FROM fis_comprobante_documento d JOIN fis_comprobante c ON c.id = d.comprobante_id AND c.empresa_id = d.empresa_id AND c.sucursal_id = d.sucursal_id " +
            "WHERE d.documento_venta_id = @d AND d.empresa_id = @e AND d.sucursal_id = @s AND d.activo = 1 ORDER BY d.papel, c.creado_en, c.id LIMIT 1 FOR SHARE",
            l => l.GetString(0) + l.GetString(1), cancelacion, ("@d", documentoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
        return factura is null
            ? new RestriccionDeDocumento(true, null)
            : new RestriccionDeDocumento(false, $"La venta está en la factura {factura}. Cancele antes la factura o registre una devolución.");
    }
}

/// <summary>
/// <see cref="IProcesosAbiertos"/> (SPEC-FIS-001 §6.1 punto 3): con comprobantes <c>pendiente</c>, <c>porConfirmar</c> o <c>cancelacionEnProceso</c> FIS no se deshabilita. Las consultas
/// y descargas siguen disponibles; VEN, POS y FIN no se enteran.
/// </summary>
public sealed class ProcesosFiscalesAbiertos(ComandosSql sql) : IProcesosAbiertos
{
    public string Modulo => Contratos.DeclaracionFiscal.Codigo;

    public async Task<IReadOnlyList<string>> DescribirAsync(Guid empresaId, CancellationToken cancelacion)
    {
        var filas = await sql.ListarAsync(
            "SELECT estado, COUNT(*) FROM fis_comprobante WHERE empresa_id = @e AND estado IN ('pendiente', 'porConfirmar', 'cancelacionEnProceso') GROUP BY estado ORDER BY estado",
            l => Tuple.Create(l.GetString(0), l.GetInt64(1)), cancelacion, ("@e", empresaId));
        return [.. filas.Select(f => f.Item1 switch
        {
            "pendiente" => $"{f.Item2} comprobante(s) fiscal(es) en cola sin timbrar.",
            "porConfirmar" => $"{f.Item2} comprobante(s) fiscal(es) por confirmar con el proveedor.",
            _ => $"{f.Item2} comprobante(s) fiscal(es) con la cancelación en proceso.",
        })];
    }
}
