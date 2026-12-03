using Plataforma.Fiscal.Dominio.Armado;
using Plataforma.Ventas.Dominio;
using static Plataforma.Pruebas.Unitarias.Fiscal.DatosDePrueba;

namespace Plataforma.Pruebas.Unitarias.Fiscal;

/// <summary>Una combinación de la simulación del punto 10: impuesto incluido, descuentos, tasas y cantidades fraccionarias.</summary>
public sealed record CombinacionDeVentas(bool ConImpuestoIncluido, bool ConDescuentos, string Tasas, bool CantidadesFraccionarias)
{
    public override string ToString() => $"{(ConImpuestoIncluido ? "incluido" : "desglosado")}/{(ConDescuentos ? "descuentos" : "sin descuentos")}/{Tasas}/{(CantidadesFraccionarias ? "fracciones" : "enteras")}";
}

/// <summary>Una venta al azar calculada con la <see cref="CalculadoraDePrecios"/> real de VEN (no una copia), y sus líneas como las recibe FIS.</summary>
internal sealed record VentaAlAzar(ImportesDeDocumento Calculo, bool ConImpuestoIncluido, List<LineaParaFactura> Lineas, List<ImpuestoAplicable[]> ImpuestosDeLinea)
{
    public decimal Total => Calculo.Totales.Total;
}

internal static class GeneradorDeVentas
{
    private static readonly ImpuestoAplicable Iva16 = new(Iva, "IVA 16 %", 16m);
    private static readonly ImpuestoAplicable Iva8 = new(Iva, "IVA 8 %", 8m);
    private static readonly ImpuestoAplicable Iva0 = new(Iva, "IVA 0 %", 0m);
    private static readonly ImpuestoAplicable Exento = new(Iva, "Exento", 0m);
    private static readonly ImpuestoAplicable Ieps8 = new(Ieps, "IEPS 8 %", 8m);
    private static readonly decimal[] Porcentajes = [5m, 7.5m, 10m, 12m, 12.5m, 15m, 20m];

    public static IReadOnlyList<CombinacionDeVentas> Combinaciones { get; } =
    [
        .. from incluido in new[] { false, true }
           from descuentos in new[] { false, true }
           from tasas in new[] { "16", "16y8", "16-0-exento", "16mas-ieps" }
           from fracciones in new[] { false, true }
           select new CombinacionDeVentas(incluido, descuentos, tasas, fracciones),
    ];

    public static VentaAlAzar Generar(Random azar, CombinacionDeVentas combinacion)
    {
        var partidas = azar.Next(1, 31);
        var lineas = new List<LineaPorCalcular>();
        var impuestos = new List<ImpuestoAplicable[]>();
        for (var i = 0; i < partidas; i++)
        {
            var cantidad = combinacion.CantidadesFraccionarias ? azar.Next(1, 40_000) / 1000m : azar.Next(1, 21);
            var precio = azar.Next(100, 100_000) / 100m;
            var aplicables = Impuestos(azar, combinacion.Tasas);
            IReadOnlyList<DescuentoCandidato> candidatos = combinacion.ConDescuentos && azar.Next(3) == 0
                ? [new DescuentoCandidato(TiposDeDescuento.Producto, Porcentajes[azar.Next(Porcentajes.Length)])]
                : [];
            lineas.Add(new LineaPorCalcular(cantidad, precio, null, null, candidatos, aplicables));
            impuestos.Add(aplicables);
        }

        var calculo = CalculadoraDePrecios.Calcular(lineas, combinacion.ConImpuestoIncluido, new LimitesDeQuienVende(100m, 100m));
        return new VentaAlAzar(calculo, combinacion.ConImpuestoIncluido, DeVen(calculo), impuestos);
    }

    private static ImpuestoAplicable[] Impuestos(Random azar, string tasas) => tasas switch
    {
        "16" => [Iva16],
        "16y8" => azar.Next(2) == 0 ? [Iva16] : [Iva8],
        "16-0-exento" => azar.Next(3) switch { 0 => [Iva16], 1 => [Iva0], _ => [Exento] },
        _ => azar.Next(3) == 0 ? [Iva16, Ieps8] : [Iva16],
    };
}
