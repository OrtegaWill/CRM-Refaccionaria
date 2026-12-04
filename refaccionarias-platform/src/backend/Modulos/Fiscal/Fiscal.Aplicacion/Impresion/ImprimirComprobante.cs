using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Fiscal.Aplicacion.Comprobantes;

namespace Plataforma.Fiscal.Aplicacion.Impresion;

public sealed record PdfDeComprobante(string Uuid, byte[] Contenido);

/// <summary>
/// <c>GET /comprobantes/{id}/pdf</c> (SPEC-FIS-001 §6.1 punto 16). Se arma del XML timbrado guardado, comprobando su SHA-256 (<see cref="LecturaDeComprobantes.XmlAsync"/>); no se guarda.
/// Solo con timbre: un comprobante pendiente, por confirmar, rechazado o descartado responde 409 <c>fis.comprobante.sin_timbrar</c> (nunca un PDF que parezca factura sin folio fiscal).
/// Lo de otra empresa o sucursal no existe (404).
/// </summary>
public sealed class ImprimirComprobante(ComandosSql sql, LecturaDeComprobantes lectura)
{
    private static readonly string[] ConTimbre = ["timbrado", "cancelacionEnProceso", GeneradorDePdfDeComprobante.EstadoCancelado];

    public async Task<Resultado<PdfDeComprobante>> GenerarAsync(Guid empresaId, Guid sucursalId, Guid id, CancellationToken cancelacion)
    {
        var datos = await DatosAsync(empresaId, sucursalId, id, cancelacion);
        return datos.EsCorrecto
            ? Resultado.Correcto(new PdfDeComprobante(datos.Valor.Cfdi.Timbre.Uuid, GeneradorDePdfDeComprobante.Generar(datos.Valor)))
            : Resultado.Fallo<PdfDeComprobante>(datos.Error!);
    }

    /// <summary>Lo que se imprime, sin generar el PDF.</summary>
    public async Task<Resultado<DatosDeImpresion>> DatosAsync(Guid empresaId, Guid sucursalId, Guid id, CancellationToken cancelacion)
    {
        var fila = Utiles.Primero(await sql.ListarAsync(
            "SELECT estado, ambiente FROM fis_comprobante WHERE id = @i AND empresa_id = @e AND sucursal_id = @s",
            l => Tuple.Create(l.GetString(0), l.GetString(1)), cancelacion, ("@i", id), ("@e", empresaId), ("@s", sucursalId)));
        if (fila is null)
        {
            return Resultado.Fallo<DatosDeImpresion>(ErroresFiscales.NoExiste("Comprobante"));
        }

        var (estado, ambiente) = fila;
        if (!ConTimbre.Contains(estado))
        {
            return Resultado.Fallo<DatosDeImpresion>(ErroresFiscales.SinTimbrar());
        }

        var xml = await lectura.XmlAsync(empresaId, sucursalId, id, cancelacion);
        if (!xml.EsCorrecto)
        {
            return Resultado.Fallo<DatosDeImpresion>(xml.Error!);
        }

        var folios = await sql.ListarAsync(
            "SELECT DISTINCT documento_folio FROM fis_comprobante_documento WHERE comprobante_id = @i AND empresa_id = @e AND sucursal_id = @s ORDER BY documento_folio",
            l => l.GetString(0), cancelacion, ("@i", id), ("@e", empresaId), ("@s", sucursalId));
        return Resultado.Correcto(new DatosDeImpresion(CfdiImpreso.Leer(xml.Valor.Contenido), estado, ambiente, folios));
    }
}
