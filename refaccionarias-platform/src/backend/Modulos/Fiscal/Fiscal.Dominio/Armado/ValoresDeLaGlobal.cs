namespace Plataforma.Fiscal.Dominio.Armado;

/// <summary>
/// Los valores fijos de la factura global (SPEC-FIS-001 §6.1 punto 12), en un solo lugar. Fuente: guía de llenado del CFDI global del SAT (S4),
/// <c>http://omawww.sat.gob.mx/tramitesyservicios/Paginas/documentos/Guia_llenado_CFDI_global.pdf</c>. Se comprueban contra el catálogo cargado.
/// </summary>
public static class ValoresDeLaGlobal
{
    public const string RfcReceptor = "XAXX010101000";
    public const string NombreReceptor = "PUBLICO EN GENERAL";
    public const string RegimenReceptor = "616";
    public const string UsoCfdi = "S01";
    public const string Metodo = "PUE";
    public const string Exportacion = "01";
    public const string ClaveProdServ = "01010101";
    public const string ClaveUnidad = "ACT";
    public const string Descripcion = "Venta";
    public const string TipoDeComprobante = "I";

    /// <summary>El receptor de la global: su código postal es el de expedición.</summary>
    public static Receptor Receptor(string codigoPostalDeExpedicion) =>
        new(RfcReceptor, NombreReceptor, codigoPostalDeExpedicion, RegimenReceptor, UsoCfdi);
}
