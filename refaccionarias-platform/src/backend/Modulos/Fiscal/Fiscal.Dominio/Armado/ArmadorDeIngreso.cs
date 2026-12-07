namespace Plataforma.Fiscal.Dominio.Armado;

/// <summary>
/// Armado de la factura individual desde una venta (SPEC-FIS-001 §6.1 puntos 9 y 10). FIS no recalcula la venta: toma la base, los impuestos y el descuento a seis decimales
/// y el total de VEN, y cuadra los centavos con el ajuste de F8. Función pura.
/// </summary>
public static class ArmadorDeIngreso
{
    public const string ErrorDeCuadre = "BR-CAT-006";
    public const string ErrorLineaEnCero = "fis.documento.linea_en_cero";
    public const string ErrorDeTexto = "fis.texto.no_valido";

    // El total a centavos del documento de VEN: el del CFDI nunca difiere de él.
    // Si el documento lleva precios con impuesto, el descuento de VEN trae el impuesto dentro.
    // <c>fis.ajuste_centavos_maximo</c>; sin valor, nada se ajusta.
    // Con <paramref name="descuentoPorConcepto"/> falso (proveedor sin descuento por concepto, SPEC-FIS-002 §6.1.1) el armado es a precio neto: descuento 0 e importe = base.
    public static ResultadoDeArmado Armar(EncabezadoDeComprobante encabezado, IReadOnlyList<LineaParaFactura> lineas, decimal totalDeVenta, bool preciosConImpuesto, int? topeDeCentavos, bool descuentoPorConcepto = true)
    {
        ArgumentNullException.ThrowIfNull(encabezado);
        ArgumentNullException.ThrowIfNull(lineas);
        if (TextosDelComprobante.Limpiar(encabezado, out var errorDeEncabezado) is not { } limpio)
        {
            return ResultadoDeArmado.Falla(ErrorDeTexto, errorDeEncabezado!);
        }

        var metas = new List<MetaDeLinea>();
        var trabajo = new List<LineaEnTrabajo>();
        for (var n = 0; n < lineas.Count; n++)
        {
            var l = lineas[n];
            var meta = Limpiar(l.ClaveProdServ, l.NoIdentificacion, l.ClaveUnidad, l.Unidad, l.Descripcion, l.ObjetoImpSinImpuestos, l.Impuestos, out var error);
            if (meta is null)
            {
                return ResultadoDeArmado.Falla(ErrorDeTexto, error!);
            }

            var tasas = l.Impuestos.Where(i => i.TipoFactor == "Tasa").Sum(i => i.Tasa);
            var descuento = l.Descuento;
            if (preciosConImpuesto && descuento > 0)
            {
                descuento = Math.Round(descuento * 100m / (100m + tasas), 6, MidpointRounding.AwayFromZero);
            }

            var baseMicros = Micros.De(l.Base);
            var descuentoMicros = descuentoPorConcepto ? Micros.De(descuento) : 0L;
            if (baseMicros <= 0)
            {
                return ResultadoDeArmado.Falla(ErrorLineaEnCero, $"La línea {n + 1} queda con importe en cero.");
            }

            metas.Add(meta);
            trabajo.Add(new LineaEnTrabajo
            {
                Indice = n,
                Cantidad = Micros.De(l.Cantidad),
                Base = baseMicros,
                Descuento = descuentoMicros,
                Importe = baseMicros + descuentoMicros,
                Impuestos = [.. l.Impuestos.Select(i => new ImpuestoEnTrabajo
                {
                    Impuesto = i.Impuesto,
                    TipoFactor = i.TipoFactor,
                    Tasa = i.TipoFactor == "Tasa" ? Micros.TasaDe(i.Tasa) : 0,
                    Monto = Micros.De(i.Monto),
                })],
            });
        }

        return Cerrar(limpio, metas, trabajo, totalDeVenta, topeDeCentavos);
    }

    internal static ResultadoDeArmado Cerrar(EncabezadoDeComprobante encabezado, List<MetaDeLinea> metas, List<LineaEnTrabajo> trabajo, decimal totalDeVenta, int? topeDeCentavos)
    {
        var v = Micros.De(totalDeVenta) / Micros.Centavo;
        var cuadre = Cuadre.Ajustar(trabajo, v, topeDeCentavos);
        if (!cuadre.Cuadra)
        {
            return ResultadoDeArmado.Falla(ErrorDeCuadre, $"El comprobante no cuadra con el total de la venta (diferencia de {cuadre.ErrorEnCentavos} centavos).");
        }

        var comprobante = Ensamblado.Armar(encabezado, metas, trabajo, cuadre.ErrorEnCentavos);
        var errores = Validacion.ValidadorDeComprobante.ValidarCuentas(comprobante, totalDeVenta);
        return errores.Count > 0 ? ResultadoDeArmado.Falla(ErrorDeCuadre, errores[0].Mensaje) : ResultadoDeArmado.Ok(comprobante);
    }

    internal static MetaDeLinea? Limpiar(string clave, string? noIdentificacion, string claveUnidad, string? unidad, string descripcion, string objetoImp, IReadOnlyList<ImpuestoDeLinea> impuestos, out string? error)
    {
        error = null;
        if (!TextoFiscal.EsClave(clave) || !TextoFiscal.EsClave(claveUnidad) || !TextoFiscal.EsClave(objetoImp) || !impuestos.All(i => TextoFiscal.EsClave(i.Impuesto) && TextoFiscal.EsClave(i.TipoFactor)))
        {
            error = "Una clave de la línea no es válida.";
            return null;
        }

        var d = TextoFiscal.Limpiar(descripcion, TextoFiscal.MaxDescripcion, out var md);
        if (d is null)
        {
            error = "Descripción: " + md;
            return null;
        }

        string? n = null;
        if (!string.IsNullOrWhiteSpace(noIdentificacion))
        {
            n = TextoFiscal.Limpiar(noIdentificacion, TextoFiscal.MaxNoIdentificacion, out var mn);
            if (n is null)
            {
                error = "Número de identificación: " + mn;
                return null;
            }
        }

        string? u = null;
        if (!string.IsNullOrWhiteSpace(unidad))
        {
            u = TextoFiscal.Limpiar(unidad, TextoFiscal.MaxUnidad, out var mu);
            if (u is null)
            {
                error = "Unidad: " + mu;
                return null;
            }
        }

        return new MetaDeLinea(clave, n, claveUnidad, u, d, objetoImp);
    }
}
