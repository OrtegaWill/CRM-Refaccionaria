namespace Plataforma.Inventarios.Dominio;

/// <summary>Tipos de movimiento del libro (diccionario de datos §1, SC-013) y el sentido que cada uno tiene.</summary>
public static class TiposDeMovimiento
{
    public const string EntradaCompra = "entrada_compra";
    public const string EntradaTraspaso = "entrada_traspaso";
    public const string EntradaDevolucionCliente = "entrada_devolucion_cliente";
    public const string EntradaDevolucionTaller = "entrada_devolucion_taller";
    public const string EntradaApertura = "entrada_apertura";
    public const string SalidaVenta = "salida_venta";
    public const string SalidaTraspaso = "salida_traspaso";
    public const string SalidaMerma = "salida_merma";
    public const string SalidaDevolucionProveedor = "salida_devolucion_proveedor";
    public const string SalidaConsumoOrden = "salida_consumo_orden";
    public const string AjusteConteo = "ajuste_conteo";
    public const string EntradaAjuste = "entrada_ajuste";
    public const string SalidaAjuste = "salida_ajuste";

    private static readonly HashSet<string> Entradas =
    [
        EntradaCompra, EntradaTraspaso, EntradaDevolucionCliente, EntradaDevolucionTaller, EntradaApertura, EntradaAjuste,
    ];

    private static readonly HashSet<string> Salidas =
    [
        SalidaVenta, SalidaTraspaso, SalidaMerma, SalidaDevolucionProveedor, SalidaConsumoOrden, SalidaAjuste,
    ];

    /// <summary>Tipos que admite el movimiento manual (DEC-129 punto 9): no nacen de un documento de otro módulo.</summary>
    public static IReadOnlySet<string> Manuales { get; } = new HashSet<string> { EntradaAjuste, SalidaAjuste, SalidaMerma };

    public static bool Existe(string? tipo) => tipo is not null && (Entradas.Contains(tipo) || Salidas.Contains(tipo) || tipo == AjusteConteo);

    /// <summary>+1 entrada, −1 salida; nulo para <c>ajuste_conteo</c>, cuyo sentido lo da el signo de la diferencia.</summary>
    public static int? SentidoDe(string tipo) => Entradas.Contains(tipo) ? 1 : Salidas.Contains(tipo) ? -1 : null;

    /// <summary>
    /// Pares permitidos original → compensación (BR-INV-001, IT-960), de los que usan hoy COM (<c>salida_ajuste</c> y devolución a proveedor), VEN (<c>entrada_devolucion_cliente</c>)
    /// y TAL (<c>entrada_devolucion_taller</c>). Lo consumido por una orden admite también la entrada de cliente, que usan las pruebas de propiedad del libro. Un original que no
    /// está aquí (apertura, traspaso, merma, ajustes) no se compensa por este contrato.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlySet<string>> CompensacionesPermitidas { get; } = new Dictionary<string, IReadOnlySet<string>>
    {
        [EntradaCompra] = new HashSet<string> { SalidaDevolucionProveedor, SalidaAjuste },
        [SalidaVenta] = new HashSet<string> { EntradaDevolucionCliente },
        [SalidaConsumoOrden] = new HashSet<string> { EntradaDevolucionTaller, EntradaDevolucionCliente },
    };

    public static bool CompensaA(string tipoOriginal, string tipoCompensacion) =>
        CompensacionesPermitidas.TryGetValue(tipoOriginal, out var permitidos) && permitidos.Contains(tipoCompensacion);
}

/// <summary>Tipos de origen que INV mismo produce (el resto los pone quien llama, con la forma <c>modulo.entidad</c>).</summary>
public static class OrigenesDeInventario
{
    public const string Manual = "inv.manual";
    public const string Apertura = "inv.apertura";
    public const string LineaDeAjuste = "inv.ajuste_linea";
    public const string LineaDeTraspaso = "inv.traspaso_linea";
    public const string RecepcionDeTraspaso = "inv.traspaso_recepcion";
}

/// <summary>Costo promedio ponderado por producto y sucursal (BR-INV-008, DEC-045, SC-013). Los costos se guardan con 4 decimales.</summary>
public static class CostoPromedio
{
    public const int Decimales = 4;

    public static decimal Redondear(decimal valor) => Math.Round(valor, Decimales, MidpointRounding.AwayFromZero);

    /// <summary>
    /// <c>(existencia × promedio + cantidad × costo de entrada) ÷ (existencia + cantidad)</c> con la existencia previa de <b>todos los almacenes de la sucursal</b>. Si la
    /// existencia previa es cero o negativa, o no había costo, el promedio pasa a ser el de la entrada (SPEC-INV-001 §7).
    /// </summary>
    public static decimal DespuesDeEntrada(decimal existenciaPrevia, decimal? costoPrevio, decimal cantidad, decimal costoDeEntrada)
    {
        if (existenciaPrevia <= 0 || costoPrevio is null)
        {
            return Redondear(costoDeEntrada);
        }

        return Redondear(((existenciaPrevia * costoPrevio.Value) + (cantidad * costoDeEntrada)) / (existenciaPrevia + cantidad));
    }
}

/// <summary>Cantidades de un saldo (BR-INV-004). Disponible no se guarda: se deriva.</summary>
public static class Saldos
{
    public static decimal Disponible(decimal existencia, decimal reservado) => existencia - reservado;

    /// <summary>Lo que falta para surtir <paramref name="cantidad"/> con el disponible dado: nada si alcanza; un disponible negativo cuenta como cero.</summary>
    public static decimal Faltante(decimal cantidad, decimal disponible) => Math.Max(cantidad - Math.Max(disponible, 0m), 0m);
}

/// <summary>Estados de una reserva y de un negativo pendiente.</summary>
public static class EstadosDeReserva
{
    public const string Activa = "activa";
    public const string Consumida = "consumida";
    public const string Liberada = "liberada";
}
