using Plataforma.Fiscal.Dominio.Armado;
using Plataforma.Ventas.Dominio;

namespace Plataforma.Pruebas.Unitarias.Fiscal;

/// <summary>
/// Datos de prueba de FIS. Todo es inventado: el RFC del emisor es el genérico de pruebas del SAT para personas morales (EKU9003173C9, publicado en la
/// documentación de los PAC del SAT y de uso general en ejemplos), y el receptor es «público en general» (XAXX010101000, guía de llenado S4). Los demás nombres son ficticios.
/// Las claves de impuesto (002 IVA, 003 IEPS) y de producto son las del catálogo público del SAT usadas solo como datos de la prueba.
/// </summary>
internal static class DatosDePrueba
{
    public const string Iva = "002";
    public const string Ieps = "003";

    public static EncabezadoDeComprobante Encabezado(string tipo = "I", Relacionados? relacionados = null, InformacionGlobal? global = null) =>
        new(
            tipo, "A", "1001", new DateTime(2026, 12, 3, 10, 30, 0, DateTimeKind.Unspecified), "01", "PUE", "64000", "01",
            new Emisor("EKU9003173C9", "ESCUELA KEMPER URGATE", "601"),
            global is null ? new Receptor("XAXX010101000", "PUBLICO EN GENERAL", "64000", "616", "S01") : ValoresDeLaGlobal.Receptor("64000"),
            relacionados, global);

    public static ImpuestoDeLinea Tasa(string impuesto, decimal porcentaje, decimal monto) => new(impuesto, "Tasa", porcentaje, monto);

    public static ImpuestoDeLinea Exento() => new(Iva, "Exento", 0m, 0m);

    public static LineaParaFactura Linea(decimal cantidad, decimal baseGravable, decimal descuento, params ImpuestoDeLinea[] impuestos) =>
        new("25171500", "P-1", "H87", "Pieza", "Refaccion de prueba", cantidad, baseGravable, descuento, "01", impuestos);

    public static LineaParaNotaDeCredito Devuelta(decimal cantidad, decimal importe, params ImpuestoDeLinea[] impuestos) =>
        new("25171500", "P-1", "H87", "Pieza", "Refaccion de prueba", cantidad, importe, "01", impuestos);

    /// <summary>Convierte el cálculo real de VEN en las líneas que recibe FIS.</summary>
    public static List<LineaParaFactura> DeVen(ImportesDeDocumento calculo) =>
    [
        .. calculo.Lineas.Select(l => new LineaParaFactura(
            "25171500", "P-1", "H87", "Pieza", "Refaccion de prueba", l.Cantidad, l.Base, l.Descuento.Monto, "01",
            [.. l.Impuestos.Select(i => i.Nombre == "Exento" ? new ImpuestoDeLinea(Iva, "Exento", 0m, 0m) : new ImpuestoDeLinea(i.Clave, "Tasa", i.Tasa, i.Monto))])),
    ];
}
