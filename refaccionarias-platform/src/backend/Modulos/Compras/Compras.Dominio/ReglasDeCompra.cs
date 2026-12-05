namespace Plataforma.Compras.Dominio;

/// <summary>Reglas puras de compras y recepciones (SPEC-COM-001 §5.1): importes, pendiente, exceso y estado derivado.</summary>
public static class ReglasDeCompra
{
    public const string Registrada = "registrada";
    public const string Parcial = "parcial";
    public const string Recibida = "recibida";
    public const string Cerrada = "cerrada";
    public const string Cancelada = "cancelada";

    /// <summary>El importe de una línea: <c>redondear2(cantidad × costo)</c>, mitad hacia arriba (T10).</summary>
    public static decimal ImporteDeLinea(decimal cantidad, decimal costoUnitario) => Math.Round(cantidad * costoUnitario, 2, MidpointRounding.AwayFromZero);

    /// <summary>Lo que falta por recibir: <c>max(0, cantidad − Σ recibida)</c>. Lo dañado no cuenta (duda N2).</summary>
    public static decimal Pendiente(decimal cantidad, decimal recibida) => Math.Max(0m, cantidad - recibida);

    /// <summary>BR-COM-002: lo que pasa de lo comprado una vez sumada esta recepción (nunca negativo).</summary>
    public static decimal Exceso(decimal cantidad, decimal recibidaPrevia, decimal cantidadRecibida) => Math.Max(0m, recibidaPrevia + cantidadRecibida - cantidad);

    /// <summary>
    /// BR-COM-002 cuando lo dañado entra a inventario (<c>com.danados_destino = noVendible</c>; C-02, DEC-213): buenas más dañadas de la recepción no pasan de lo pendiente, y las dañadas
    /// acumuladas de la línea no pasan de lo comprado. Es el mayor de los dos excesos; sin dañadas en esta recepción, el de siempre.
    /// </summary>
    public static decimal ExcesoConDanadosEnInventario(decimal cantidad, decimal recibidaPrevia, decimal danadaPrevia, decimal cantidadRecibida, decimal cantidadDanada) =>
        cantidadDanada <= 0m
            ? Exceso(cantidad, recibidaPrevia, cantidadRecibida)
            : Math.Max(Exceso(cantidad, recibidaPrevia, cantidadRecibida + cantidadDanada), Exceso(cantidad, danadaPrevia, cantidadDanada));

    /// <summary>La tolerancia en piezas: un porcentaje de la cantidad comprada, a cuatro decimales (parámetro <c>com.tolerancia_recepcion</c>).</summary>
    public static decimal ToleranciaEnPiezas(decimal cantidad, decimal porcentaje) => Math.Round(cantidad * porcentaje / 100m, 4, MidpointRounding.AwayFromZero);

    /// <summary>El estado de una compra no cerrada ni cancelada: sin recepciones <c>registrada</c>; con pendiente <c>parcial</c>; sin pendiente en ninguna línea <c>recibida</c>.</summary>
    public static string EstadoDerivado(bool conRecepciones, IEnumerable<decimal> pendientes) =>
        !conRecepciones ? Registrada : pendientes.All(p => p <= 0m) ? Recibida : Parcial;
}
