namespace Plataforma.Compras.Dominio;

/// <summary>Reglas puras de la orden de compra (SPEC-COM-002 §5.3; BR-COM-004, RP-COM-01 a 03).</summary>
public static class ReglasDeOrden
{
    public const string Borrador = "borrador";
    public const string Autorizada = "autorizada";
    public const string Enviada = "enviada";
    public const string Cancelada = "cancelada";
    public const string Cerrada = "cerrada";

    public const string SinRecibir = "sinRecibir";
    public const string Parcial = "parcial";
    public const string Recibida = "recibida";

    /// <summary>
    /// BR-COM-004: la orden pasa por sí sola si su importe cabe en el límite de quien la confirma (menor o IGUAL; un límite nulo es sin tope). Sin permiso, el límite es 0: toda orden de
    /// importe mayor que cero pide autorización de otra persona (DN-02).
    /// </summary>
    public static bool CabeEnElLimite(decimal importe, decimal? limite) => limite is null || importe <= limite.Value;

    /// <summary><c>estadoRecepcion</c> de una orden enviada o cerrada, derivado del estado de su compra; nulo si la compra no recibe (borrador, cancelada).</summary>
    public static string? EstadoDeRecepcion(string estadoDeLaCompra) => estadoDeLaCompra switch
    {
        ReglasDeCompra.Registrada => SinRecibir,
        ReglasDeCompra.Parcial => Parcial,
        ReglasDeCompra.Recibida => Recibida,
        ReglasDeCompra.Cerrada => Parcial,
        _ => null,
    };

    /// <summary>Cambiar una orden solo vale en <c>borrador</c> o <c>autorizada</c> (esta vuelve a borrador, RP-COM-02).</summary>
    public static bool AdmiteCambio(string estado) => estado is Borrador or Autorizada;

    public static bool AdmiteCancelar(string estado) => estado is Borrador or Autorizada or Enviada;
}
