namespace Plataforma.Fiscal.Dominio.Armado;

/// <summary>
/// Armado del egreso (nota de crédito) por una devolución (SPEC-FIS-001 §6.1 puntos 10 y 13, BR-FIS-003): un concepto por línea devuelta, sin descuento, desde su importe a
/// centavos y no desde la base y los impuestos a centavos de VEN. Función pura.
/// </summary>
public static class ArmadorDeEgreso
{
    // <c>ven_devolucion.importe</c>: el total del egreso es siempre este.
    public static ResultadoDeArmado Armar(EncabezadoDeComprobante encabezado, IReadOnlyList<LineaParaNotaDeCredito> lineas, decimal totalDeDevolucion, int? topeDeCentavos)
    {
        ArgumentNullException.ThrowIfNull(encabezado);
        ArgumentNullException.ThrowIfNull(lineas);
        if (TextosDelComprobante.Limpiar(encabezado, out var errorDeEncabezado) is not { } limpio)
        {
            return ResultadoDeArmado.Falla(ArmadorDeIngreso.ErrorDeTexto, errorDeEncabezado!);
        }

        var metas = new List<MetaDeLinea>();
        var trabajo = new List<LineaEnTrabajo>();
        foreach (var l in lineas)
        {
            if (l.Importe == 0m)
            {
                continue;
            }

            var meta = ArmadorDeIngreso.Limpiar(l.ClaveProdServ, l.NoIdentificacion, l.ClaveUnidad, l.Unidad, l.Descripcion, l.ObjetoImpSinImpuestos, l.Impuestos, out var error);
            if (meta is null)
            {
                return ResultadoDeArmado.Falla(ArmadorDeIngreso.ErrorDeTexto, error!);
            }

            var tasa = l.Impuestos.Where(i => i.TipoFactor == "Tasa").ToList();
            var t = tasa.Sum(i => i.Tasa);
            var baseDecimal = Math.Round(l.Importe * 100m / (100m + t), 6, MidpointRounding.AwayFromZero);
            var montos = new Dictionary<ImpuestoDeLinea, decimal>();
            decimal otros = 0m;
            for (var i = 1; i < tasa.Count; i++)
            {
                var m = Math.Round(l.Importe * tasa[i].Tasa / (100m + t), 6, MidpointRounding.AwayFromZero);
                montos[tasa[i]] = m;
                otros += m;
            }

            if (tasa.Count > 0)
            {
                montos[tasa[0]] = l.Importe - baseDecimal - otros;
            }

            var baseMicros = Micros.De(baseDecimal);
            if (baseMicros <= 0)
            {
                return ResultadoDeArmado.Falla(ArmadorDeIngreso.ErrorLineaEnCero, "Una línea devuelta queda con importe en cero.");
            }

            metas.Add(meta);
            trabajo.Add(new LineaEnTrabajo
            {
                Indice = metas.Count - 1,
                Cantidad = Micros.De(l.Cantidad),
                Base = baseMicros,
                Importe = baseMicros,
                Descuento = 0,
                Impuestos = [.. l.Impuestos.Select(i => new ImpuestoEnTrabajo
                {
                    Impuesto = i.Impuesto,
                    TipoFactor = i.TipoFactor,
                    Tasa = i.TipoFactor == "Tasa" ? Micros.TasaDe(i.Tasa) : 0,
                    Monto = montos.TryGetValue(i, out var monto) ? Micros.De(monto) : 0,
                })],
            });
        }

        if (trabajo.Count == 0)
        {
            return ResultadoDeArmado.Falla(ArmadorDeIngreso.ErrorLineaEnCero, "La devolución no trae importe.");
        }

        return ArmadorDeIngreso.Cerrar(limpio, metas, trabajo, totalDeDevolucion, topeDeCentavos);
    }
}
