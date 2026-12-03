namespace Plataforma.Fiscal.Dominio.Armado;

/// <summary>Lo que no cambia de una línea al cuadrar: claves y textos ya limpios.</summary>
internal sealed record MetaDeLinea(string ClaveProdServ, string? NoIdentificacion, string ClaveUnidad, string? Unidad, string Descripcion, string ObjetoImpSinImpuestos);

/// <summary>Convierte las líneas en trabajo (millonésimas) al comprobante con sus totales, según el punto 10: totales redondeados una sola vez al final.</summary>
internal static class Ensamblado
{
    public static Comprobante Armar(EncabezadoDeComprobante encabezado, IReadOnlyList<MetaDeLinea> metas, IReadOnlyList<LineaEnTrabajo> lineas, long ajusteTotalEnCentavos)
    {
        var conceptos = new List<ConceptoFiscal>(lineas.Count);
        foreach (var l in lineas)
        {
            var m = metas[l.Indice];
            var traslados = l.Impuestos
                .Select(i => i.EsTasa
                    ? new TrasladoDeConcepto(i.Impuesto, i.TipoFactor, Micros.A(i.Tasa), Micros.A(l.Base), Micros.A(i.Monto))
                    : new TrasladoDeConcepto(i.Impuesto, i.TipoFactor, null, Micros.A(l.Base), null))
                .ToList();
            var importe = Micros.A(l.Importe);
            var valorUnitario = Math.Round(importe / Micros.A(l.Cantidad), 6, MidpointRounding.AwayFromZero);
            conceptos.Add(new ConceptoFiscal(
                m.ClaveProdServ, m.NoIdentificacion, Micros.A(l.Cantidad), m.ClaveUnidad, m.Unidad, m.Descripcion, valorUnitario, importe,
                l.Descuento > 0 ? Micros.A(l.Descuento) : null, traslados.Count > 0 ? "02" : m.ObjetoImpSinImpuestos, traslados, Micros.A(l.Ajuste)));
        }

        var a = lineas.Sum(l => l.Importe);
        var b = lineas.Sum(l => l.Descuento);
        var grupos = Cuadre.Grupos(lineas).OrderBy(g => g.Key.Impuesto, StringComparer.Ordinal).ThenBy(g => g.Key.Factor, StringComparer.Ordinal).ThenBy(g => g.Key.Tasa).ToList();
        var resumen = grupos.Select(g => g.Key.Factor == "Tasa"
            ? new GrupoDeTraslado(g.Key.Impuesto, g.Key.Factor, Micros.A(g.Key.Tasa), Centavos(g.Value.Base), Centavos(g.Value.Importe))
            : new GrupoDeTraslado(g.Key.Impuesto, g.Key.Factor, null, Centavos(g.Value.Base), null)).ToList();
        var totalTraslados = resumen.Where(g => g.Importe is not null).Sum(g => g.Importe!.Value);
        var subtotal = Centavos(a);
        var descuento = Centavos(b);
        return new Comprobante(
            encabezado, conceptos, subtotal, descuento > 0 ? descuento : null, resumen, resumen.Any(g => g.Importe is not null) ? totalTraslados : null,
            subtotal - descuento + totalTraslados, ajusteTotalEnCentavos / 100m);
    }

    private static decimal Centavos(long micros) => Micros.Centavos(micros) / 100m;
}
