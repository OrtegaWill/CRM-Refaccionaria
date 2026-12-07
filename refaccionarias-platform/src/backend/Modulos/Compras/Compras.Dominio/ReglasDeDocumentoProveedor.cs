namespace Plataforma.Compras.Dominio;

/// <summary>Reglas puras del documento del proveedor (SPEC-COM-002 §5.4; RP-COM-05; DN-10, DN-11).</summary>
public static class ReglasDeDocumentoProveedor
{
    public const string Factura = "factura";
    public const string NotaCredito = "notaCredito";
    public const string Vigente = "vigente";
    public const string Cancelado = "cancelado";
    public const string OrigenRecepcion = "com.recepcion";
    public const string OrigenDevolucion = "com.devolucion";

    public static bool EsTipo(string? tipo) => tipo is Factura or NotaCredito;

    /// <summary>La factura liga recepciones; la nota de crédito, devoluciones.</summary>
    public static string OrigenDe(string tipo) => tipo == Factura ? OrigenRecepcion : OrigenDevolucion;

    /// <summary><c>diferencia = subtotal − importe de referencia</c>, en dos decimales.</summary>
    public static decimal Diferencia(decimal subtotal, decimal importeDeReferencia) => Math.Round(subtotal - importeDeReferencia, 2, MidpointRounding.AwayFromZero);

    /// <summary>RP-COM-05: pide autorización si el valor absoluto de la diferencia pasa de la tolerancia (la diferencia igual a la tolerancia pasa).</summary>
    public static bool FueraDeTolerancia(decimal diferencia, decimal tolerancia) => Math.Abs(diferencia) > tolerancia;

    /// <summary>Dos decimales como máximo (el sistema no redondea lo que dice el documento).</summary>
    public static bool TieneDosDecimales(decimal valor) => Math.Round(valor, 2) == valor;
}
