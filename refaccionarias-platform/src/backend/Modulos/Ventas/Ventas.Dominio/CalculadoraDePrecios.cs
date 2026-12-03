using Plataforma.Core.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Ventas.Dominio;

/// <summary>Tipos de descuento de una línea (<c>ven_documento_linea.descuento_tipo</c>) y su orden de desempate (SPEC-VEN-001 §5 paso 3, duda N3).</summary>
public static class TiposDeDescuento
{
    public const string Ninguno = "ninguno";
    public const string Cliente = "cliente";
    public const string Producto = "producto";
    public const string Categoria = "categoria";
    public const string Volumen = "volumen";
    public const string Promocion = "promocion";
    public const string Manual = "manual";

    public const string NoEsElMayor = "noEsElMayor";
    public const string FueraDeVigencia = "fueraDeVigencia";
    public const string SobreTope = "sobreTope";

    /// <summary>En empate gana el primero: promoción, volumen, producto, categoría, cliente y manual. El manual solo gana si es estrictamente mayor.</summary>
    public static readonly IReadOnlyList<string> Desempate = [Promocion, Volumen, Producto, Categoria, Cliente, Manual];

    public static int Orden(string tipo)
    {
        for (var i = 0; i < Desempate.Count; i++)
        {
            if (Desempate[i] == tipo)
            {
                return i;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(tipo), tipo, "No es un tipo de descuento.");
    }
}

/// <summary>Qué excepción de la política pide una línea (SPEC-VEN-001 §6.1, tabla de autorizaciones). Precio y margen comparten acción.</summary>
public enum TipoDeExcepcion
{
    Descuento,
    Precio,
    Margen,
}

/// <summary>Un impuesto del concepto, con su tasa en porcentaje (16 = 16 %).</summary>
public sealed record ImpuestoAplicable(string Clave, string Nombre, decimal Tasa);

/// <summary>Un descuento automático que podría aplicar a la línea. Con <paramref name="MotivoNoAplicable"/> (fuera de vigencia o sobre su tope) se lista pero nunca gana (BR-VEN-005).</summary>
public sealed record DescuentoCandidato(string Tipo, decimal Porcentaje, string? MotivoNoAplicable = null);

/// <summary>
/// Una línea por calcular. <paramref name="PrecioManual"/> sustituye al de lista y excluye todo descuento (duda N6); el costo promedio y el margen mínimo solo sirven
/// para saber si el precio queda bajo el margen (BR-VEN-006) y nunca salen en el resultado.
/// </summary>
public sealed record LineaPorCalcular(
    decimal Cantidad,
    decimal PrecioLista,
    decimal? PrecioManual,
    decimal? DescuentoManual,
    IReadOnlyList<DescuentoCandidato> Candidatos,
    IReadOnlyList<ImpuestoAplicable> Impuestos,
    decimal? CostoPromedio = null,
    decimal? MargenMinimo = null);

/// <summary>Lo que quien vende puede hacer sin autorización. Un límite sin definir vale 0, nunca «sin tope» (DEC-131 punto 2).</summary>
public sealed record LimitesDeQuienVende(decimal DescuentoManual, decimal PrecioManual)
{
    public static LimitesDeQuienVende SinDefinir { get; } = new(0m, 0m);

    /// <summary>El límite que rige: el del rol o, si el rol no lo define, cero.</summary>
    public static decimal Efectivo(decimal? limiteDelRol) => limiteDelRol ?? 0m;
}

/// <summary>Una excepción de la política que la confirmación exigirá autorizar.</summary>
public sealed record ExcepcionDeLinea(TipoDeExcepcion Tipo, decimal Valor, decimal Limite)
{
    public string Accion => Tipo switch
    {
        TipoDeExcepcion.Descuento => PermisosDeVentas.DescuentoAutorizar,
        TipoDeExcepcion.Precio => PermisosDeVentas.PrecioAutorizar,
        _ => PermisosDeVentas.MargenAutorizar,
    };

    public UnidadDeValor Unidad => Tipo == TipoDeExcepcion.Margen ? UnidadDeValor.Importe : UnidadDeValor.Porcentaje;
}

/// <summary>
/// Los importes de una línea, a seis decimales y sin llevarlos a centavos (DEC-142). <paramref name="Importe"/> es cantidad por precio menos el descuento; con el precio con
/// impuesto incluido ya lo trae y <c>Base + Σ impuestos = Importe</c>; desglosado, <c>Base = Importe</c>. <paramref name="Total"/> es lo que la línea aporta al total del documento.
/// </summary>
public sealed record LineaConImportes(
    decimal Cantidad,
    decimal PrecioLista,
    decimal PrecioUsado,
    bool PrecioEsManual,
    IReadOnlyList<CandidatoDeDescuento> Descuentos,
    DescuentoElegido Descuento,
    decimal PrecioAplicado,
    decimal ImporteBruto,
    decimal Base,
    IReadOnlyList<ImpuestoCalculado> Impuestos,
    decimal Importe,
    decimal Total,
    decimal PrecioUnitarioSinImpuesto,
    IReadOnlyList<ExcepcionDeLinea> Excepciones);

/// <summary>El cálculo de un documento: sus líneas y sus totales a centavos.</summary>
public sealed record ImportesDeDocumento(IReadOnlyList<LineaConImportes> Lineas, TotalesDeCalculo Totales);

/// <summary>
/// Cálculo de precio, descuento e impuestos (SPEC-VEN-001 §5 y §6.1; BR-VEN-004 a 006; BR-CAT-006 y 007). Función pura: no lee datos ni el reloj.
/// <para><b>Redondeo (DEC-142, sustituye a DEC-131 punto 5):</b> nada se lleva a centavos por línea. Los importes de la línea se guardan a seis decimales
/// (<c>DECIMAL(18,6)</c>, diccionario de datos, «Precisiones de cálculo») y el documento suma esos importes tal cual: solo el total, los impuestos y el descuento del documento
/// se llevan a centavos, con la mitad hacia arriba. El subtotal es el total menos los impuestos, para que <c>total = subtotal + impuestos</c> siempre.</para>
/// </summary>
public static class CalculadoraDePrecios
{
    public const int DecimalesDeLinea = 6;
    public const int DecimalesDeDocumento = 2;
    public const int DecimalesDePrecio = 4;

    /// <summary>Lleva un importe de línea a los seis decimales con que se guarda.</summary>
    public static decimal ALinea(decimal valor) => Math.Round(valor, DecimalesDeLinea, MidpointRounding.AwayFromZero);

    /// <summary>Lleva a centavos, mitad hacia arriba, un importe del documento (lo que se cobra, se abona o se debe).</summary>
    public static decimal ACentavos(decimal valor) => Math.Round(valor, DecimalesDeDocumento, MidpointRounding.AwayFromZero);

    public static ImportesDeDocumento Calcular(IReadOnlyList<LineaPorCalcular> lineas, bool preciosConImpuesto, LimitesDeQuienVende limites)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(limites);
        var calculadas = lineas.Select(l => CalcularLinea(l, preciosConImpuesto, limites)).ToList();
        return new ImportesDeDocumento(calculadas, Totalizar(calculadas));
    }

    /// <summary>Los totales del documento: la suma exacta de los importes de las líneas, llevada a centavos una sola vez. Nunca se suman centavos ya redondeados por línea.</summary>
    public static TotalesDeCalculo Totalizar(IReadOnlyList<LineaConImportes> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        var total = ACentavos(lineas.Sum(l => l.Total));
        var impuestos = ACentavos(lineas.Sum(l => l.Impuestos.Sum(i => i.Monto)));
        var descuento = ACentavos(lineas.Sum(l => l.Descuento.Monto));
        return new TotalesDeCalculo(total - impuestos, descuento, impuestos, total);
    }

    public static LineaConImportes CalcularLinea(LineaPorCalcular linea, bool preciosConImpuesto, LimitesDeQuienVende limites)
    {
        ArgumentNullException.ThrowIfNull(linea);
        ArgumentNullException.ThrowIfNull(limites);
        if (linea.Cantidad <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(linea), "La cantidad debe ser mayor que cero.");
        }

        if (linea.PrecioManual is not null && linea.DescuentoManual is not null)
        {
            throw new ArgumentException("Una línea no lleva precio y descuento a mano a la vez (BR-VEN-004).", nameof(linea));
        }

        var manual = linea.PrecioManual is not null;
        var precio = linea.PrecioManual ?? linea.PrecioLista;
        if (precio < 0 || linea.PrecioLista < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(linea), "El precio no puede ser negativo.");
        }

        var (descuentos, elegido) = Elegir(linea);
        var bruto = ALinea(linea.Cantidad * precio);
        var importe = ALinea(linea.Cantidad * precio * (100m - elegido.Porcentaje) / 100m);
        var tasas = linea.Impuestos.Sum(i => i.Tasa);
        decimal baseGravable;
        var montos = new decimal[linea.Impuestos.Count];
        if (preciosConImpuesto)
        {
            // El importe ya trae el impuesto: se saca la base y el sobrante de los seis decimales va en el primer impuesto, para que base + impuestos = importe.
            baseGravable = tasas == 0 ? importe : ALinea(importe * 100m / (100m + tasas));
            for (var i = 1; i < montos.Length; i++)
            {
                montos[i] = ALinea(importe * linea.Impuestos[i].Tasa / (100m + tasas));
            }

            if (montos.Length > 0)
            {
                montos[0] = importe - baseGravable - montos.Skip(1).Sum();
            }
        }
        else
        {
            baseGravable = importe;
            for (var i = 0; i < montos.Length; i++)
            {
                montos[i] = ALinea(baseGravable * linea.Impuestos[i].Tasa / 100m);
            }
        }

        var impuestos = linea.Impuestos.Select((i, n) => new ImpuestoCalculado(i.Clave, i.Nombre, i.Tasa, montos[n])).ToList();
        var total = preciosConImpuesto ? importe : baseGravable + montos.Sum();
        var sinImpuesto = baseGravable / linea.Cantidad;
        return new LineaConImportes(
            linea.Cantidad, linea.PrecioLista, precio, manual, descuentos, elegido with { Monto = bruto - importe },
            Math.Round(importe / linea.Cantidad, DecimalesDePrecio, MidpointRounding.AwayFromZero), bruto, baseGravable, impuestos, importe, total, sinImpuesto,
            Excepciones(linea, elegido, sinImpuesto, limites));
    }

    /// <summary>
    /// Un solo descuento por línea, el mayor; nunca se suman (BR-VEN-004, regla dura 7). Con precio a mano no hay descuento alguno. Un candidato fuera de vigencia o sobre
    /// su tope no se aplica ni se recorta (BR-VEN-005). En empate gana el primero de <see cref="TiposDeDescuento.Desempate"/>.
    /// </summary>
    private static (IReadOnlyList<CandidatoDeDescuento> Descuentos, DescuentoElegido Elegido) Elegir(LineaPorCalcular linea)
    {
        var ninguno = new DescuentoElegido(TiposDeDescuento.Ninguno, 0m, 0m);
        if (linea.PrecioManual is not null)
        {
            return ([], ninguno);
        }

        var candidatos = linea.Candidatos.ToList();
        if (linea.DescuentoManual is { } porcentajeManual)
        {
            candidatos.Add(new DescuentoCandidato(TiposDeDescuento.Manual, porcentajeManual));
        }

        foreach (var c in candidatos)
        {
            if (c.Porcentaje is < 0 or > 100)
            {
                throw new ArgumentOutOfRangeException(nameof(linea), "Un descuento va de 0 a 100.");
            }
        }

        var ordenados = candidatos.OrderBy(c => TiposDeDescuento.Orden(c.Tipo)).ThenByDescending(c => c.Porcentaje).ToList();
        var ganador = ordenados.Where(c => c.MotivoNoAplicable is null && c.Porcentaje > 0).OrderByDescending(c => c.Porcentaje).ThenBy(c => TiposDeDescuento.Orden(c.Tipo)).FirstOrDefault();
        var lista = ordenados
            .Select(c => new CandidatoDeDescuento(c.Tipo, c.Porcentaje, ReferenceEquals(c, ganador), ReferenceEquals(c, ganador) ? null : c.MotivoNoAplicable ?? TiposDeDescuento.NoEsElMayor))
            .ToList();
        return (lista, ganador is null ? ninguno : new DescuentoElegido(ganador.Tipo, ganador.Porcentaje, 0m));
    }

    private static List<ExcepcionDeLinea> Excepciones(LineaPorCalcular linea, DescuentoElegido elegido, decimal precioSinImpuesto, LimitesDeQuienVende limites)
    {
        var excepciones = new List<ExcepcionDeLinea>();

        // El descuento a mano solo pide autorización si es el elegido y pasa del límite de quien vende (BR-VEN-005).
        if (elegido.Tipo == TiposDeDescuento.Manual && elegido.Porcentaje > limites.DescuentoManual)
        {
            excepciones.Add(new ExcepcionDeLinea(TipoDeExcepcion.Descuento, elegido.Porcentaje, limites.DescuentoManual));
        }

        // El precio a mano se mide por su diferencia contra la lista, en porcentaje y en valor absoluto.
        if (linea.PrecioManual is { } precioManual && precioManual != linea.PrecioLista)
        {
            var diferencia = linea.PrecioLista == 0 ? 100m : Math.Round(Math.Abs(precioManual - linea.PrecioLista) * 100m / linea.PrecioLista, 4, MidpointRounding.AwayFromZero);
            if (diferencia > limites.PrecioManual)
            {
                excepciones.Add(new ExcepcionDeLinea(TipoDeExcepcion.Precio, diferencia, limites.PrecioManual));
            }
        }

        // Margen = (precio sin impuesto − costo promedio) ÷ precio sin impuesto, con el precio ya descontado (BR-VEN-006). Solo con costo mayor que cero y mínimo definido.
        // El valor es el precio y el límite 0: dar el mínimo revelaría el costo (duda T9).
        if (linea.CostoPromedio is { } costo && costo > 0 && linea.MargenMinimo is { } minimo
            && (precioSinImpuesto <= 0 || (precioSinImpuesto - costo) * 100m / precioSinImpuesto < minimo))
        {
            excepciones.Add(new ExcepcionDeLinea(TipoDeExcepcion.Margen, Math.Round(precioSinImpuesto, DecimalesDePrecio, MidpointRounding.AwayFromZero), 0m));
        }

        return excepciones;
    }
}
