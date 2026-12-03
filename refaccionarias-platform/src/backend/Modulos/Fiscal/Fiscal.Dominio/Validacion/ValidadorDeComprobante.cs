using Plataforma.Fiscal.Dominio.Armado;

namespace Plataforma.Fiscal.Dominio.Validacion;

/// <summary>
/// Validador propio del comprobante (SPEC-FIS-001 §6.1 punto 10; S1, validaciones de <c>Concepto</c> y <c>Traslado</c>; S3, pregunta 41). Función pura, independiente del armado:
/// calcula con <c>decimal</c> y sus propias funciones, no comparte ninguna con el cuadre. Corre antes de sellar y en el simulador: <see cref="Validar"/> revisa textos, cuentas y
/// el XML contra el esquema; <see cref="ValidarCuentas"/> es la parte que usan los armadores (el sellador comprueba el esquema antes de firmar).
/// </summary>
public static class ValidadorDeComprobante
{
    public const string ReglaDeLimites = "BR-CAT-006";

    private const decimal Doce = 0.000000000001m;

    public static IReadOnlyList<ErrorFiscal> Validar(Comprobante comprobante, decimal totalDeVenta)
    {
        var errores = ValidarCuentas(comprobante, totalDeVenta);
        return errores.Count > 0 ? errores : ValidadorDeEsquema.Validar(comprobante);
    }

    public static IReadOnlyList<ErrorFiscal> ValidarCuentas(Comprobante comprobante, decimal totalDeVenta)
    {
        ArgumentNullException.ThrowIfNull(comprobante);
        var errores = new List<ErrorFiscal>(TextosDelComprobante.Validar(comprobante));
        var d = comprobante.Decimales;
        for (var n = 0; n < comprobante.Conceptos.Count; n++)
        {
            foreach (var e in ValidarConcepto(comprobante.Conceptos[n], d))
            {
                errores.Add(e with { Mensaje = $"Concepto {n + 1}: {e.Mensaje}" });
            }
        }

        var subtotal = Redondear(comprobante.Conceptos.Sum(c => c.Importe));
        var descuento = Redondear(comprobante.Conceptos.Sum(c => c.Descuento ?? 0m));
        var grupos = comprobante.Conceptos.SelectMany(c => c.Traslados)
            .GroupBy(t => (t.Impuesto, t.TipoFactor, t.Tasa))
            .Select(g => (g.Key, Base: Redondear(g.Sum(t => t.Base)), Importe: g.Key.TipoFactor == "Tasa" ? Redondear(g.Sum(t => t.Importe ?? 0m)) : (decimal?)null))
            .ToList();
        var impuestos = grupos.Sum(g => g.Importe ?? 0m);

        if (comprobante.SubTotal != subtotal)
        {
            errores.Add(Falla($"El subtotal es {comprobante.SubTotal} y la suma de los importes redondeada es {subtotal}."));
        }

        if ((comprobante.Descuento ?? 0m) != descuento)
        {
            errores.Add(Falla($"El descuento es {comprobante.Descuento} y la suma de los descuentos redondeada es {descuento}."));
        }

        if (descuento > subtotal)
        {
            errores.Add(Falla("El descuento total excede el subtotal."));
        }

        if (comprobante.Traslados.Count != grupos.Count)
        {
            errores.Add(Falla("El resumen de impuestos no tiene los mismos grupos que los conceptos."));
        }
        else
        {
            foreach (var g in grupos)
            {
                var r = comprobante.Traslados.FirstOrDefault(t => t.Impuesto == g.Key.Impuesto && t.TipoFactor == g.Key.TipoFactor && t.Tasa == g.Key.Tasa);
                if (r is null || r.Base != g.Base || r.Importe != g.Importe)
                {
                    errores.Add(Falla($"El grupo {g.Key.Impuesto}/{g.Key.TipoFactor}/{g.Key.Tasa} del resumen no es la suma de sus conceptos."));
                }
            }
        }

        var hayTasa = grupos.Any(g => g.Importe is not null);
        if (comprobante.TotalImpuestosTrasladados != (hayTasa ? impuestos : null))
        {
            errores.Add(Falla("El total de impuestos trasladados no es la suma de los grupos."));
        }

        var total = subtotal - descuento + impuestos;
        if (comprobante.Total != total)
        {
            errores.Add(Falla($"El total del comprobante es {comprobante.Total} y subtotal − descuento + impuestos es {total}."));
        }

        if (comprobante.Total != totalDeVenta)
        {
            errores.Add(Falla($"El total del comprobante ({comprobante.Total}) no es el de la venta ({totalDeVenta})."));
        }

        return errores;
    }

    public static IReadOnlyList<ErrorFiscal> ValidarConcepto(ConceptoFiscal concepto, DecimalesEscritos escritos)
    {
        ArgumentNullException.ThrowIfNull(concepto);
        ArgumentNullException.ThrowIfNull(escritos);
        var errores = new List<ErrorFiscal>();
        var dc = escritos.Cantidad;
        var dv = escritos.ValorUnitario;
        var di = escritos.Importe;

        if (!Cabe(concepto.Cantidad, dc) || !Cabe(concepto.ValorUnitario, dv) || !Cabe(concepto.Importe, di) || !Cabe(concepto.Descuento ?? 0m, di))
        {
            errores.Add(Falla("Un campo lleva más decimales que los que se escriben."));
            return errores;
        }

        if (concepto.Cantidad <= 0 || concepto.ValorUnitario <= 0)
        {
            errores.Add(Falla("La cantidad y el valor unitario deben ser mayores que cero."));
            return errores;
        }

        var bajo = Truncar((concepto.Cantidad - Medio(dc)) * (concepto.ValorUnitario - Medio(dv)), di);
        var alto = Techo((concepto.Cantidad + Medio(dc) - Doce) * (concepto.ValorUnitario + Medio(dv) - Doce), di);
        if (concepto.Importe < bajo || concepto.Importe > alto)
        {
            errores.Add(Falla($"El importe {concepto.Importe} sale de los límites {bajo} a {alto} de cantidad por valor unitario."));
        }

        var descuento = concepto.Descuento ?? 0m;
        if (descuento < 0 || descuento > concepto.Importe)
        {
            errores.Add(Falla("El descuento debe estar entre cero y el importe."));
        }

        var baseEsperada = concepto.Importe - descuento;
        if ((concepto.Traslados.Count > 0) != string.Equals(concepto.ObjetoImp, "02", StringComparison.Ordinal))
        {
            errores.Add(Falla("ObjetoImp debe ser 02 si y solo si hay traslados."));
        }

        if (escritos.BasesRepartidas)
        {
            foreach (var impuesto in concepto.Traslados.GroupBy(t => t.Impuesto, StringComparer.Ordinal))
            {
                if (impuesto.Sum(t => t.Base) > baseEsperada)
                {
                    errores.Add(Falla($"Las bases del impuesto {impuesto.Key} suman más que importe − descuento ({baseEsperada})."));
                }
            }
        }

        foreach (var t in concepto.Traslados)
        {
            var baseValida = escritos.BasesRepartidas ? t.Base <= baseEsperada : t.Base == baseEsperada;
            if (t.Base <= 0 || !baseValida)
            {
                errores.Add(Falla($"La base del traslado {t.Base} debe ser mayor que cero y {(escritos.BasesRepartidas ? "no mayor que" : "igual a")} importe − descuento ({baseEsperada})."));
                continue;
            }

            if (string.Equals(t.TipoFactor, "Exento", StringComparison.Ordinal))
            {
                if (t.Tasa is not null || t.Importe is not null)
                {
                    errores.Add(Falla("Un traslado exento no lleva tasa ni importe."));
                }

                continue;
            }

            if (t.Tasa is null || t.Importe is null || !Cabe(t.Importe.Value, di))
            {
                errores.Add(Falla("Un traslado con tasa necesita tasa e importe, con los decimales escritos."));
                continue;
            }

            var bajoI = Truncar((t.Base - Medio(di)) * t.Tasa.Value, di);
            var altoI = Techo((t.Base + Medio(di) - Doce) * t.Tasa.Value, di);
            if (t.Importe < bajoI || t.Importe > altoI)
            {
                errores.Add(Falla($"El impuesto {t.Importe} sale de los límites {bajoI} a {altoI} de base por tasa."));
            }
        }

        return errores;
    }

    private static ErrorFiscal Falla(string mensaje) => new(ReglaDeLimites, mensaje);

    private static decimal Redondear(decimal x) => Math.Round(x, 2, MidpointRounding.AwayFromZero);

    private static bool Cabe(decimal valor, int decimales) => valor == Math.Round(valor, decimales, MidpointRounding.ToZero);

    /// <summary>10^−d ÷ 2.</summary>
    private static decimal Medio(int d) => 0.5m / Diez(d);

    private static decimal Diez(int d)
    {
        var r = 1m;
        for (var i = 0; i < d; i++)
        {
            r *= 10m;
        }

        return r;
    }

    private static decimal Truncar(decimal x, int d) => Math.Round(x, d, MidpointRounding.ToZero);

    private static decimal Techo(decimal x, int d)
    {
        var t = Math.Round(x, d, MidpointRounding.ToZero);
        return t < x ? t + (1m / Diez(d)) : t;
    }
}
