namespace Plataforma.Fiscal.Dominio.Armado;

/// <summary>
/// Armado de la factura global (SPEC-FIS-001 §6.1 puntos 10 y 12): un concepto por venta con los importes a centavos del documento y dos decimales. Con varias tasas, los centavos
/// de la base y de los impuestos se reparten por el mayor residuo de sus sumas a seis decimales y, en empate, la tasa menor primero. Una venta que no pasa el validador se excluye con su motivo.
/// </summary>
public static class ArmadorDeGlobal
{
    public const string MotivoNoPasaElValidador = "fis.global.no_pasa_validador";

    // Con <see cref="EncabezadoDeComprobante.InformacionGlobal"/> y los valores de <see cref="ValoresDeLaGlobal"/>.
    public static ResultadoDeGlobal Armar(EncabezadoDeComprobante encabezado, IReadOnlyList<VentaParaGlobal> ventas)
    {
        ArgumentNullException.ThrowIfNull(encabezado);
        ArgumentNullException.ThrowIfNull(ventas);
        if (TextosDelComprobante.Limpiar(encabezado, out var errorDeEncabezado) is not { } limpio)
        {
            return new ResultadoDeGlobal(null, [], new ErrorFiscal(ArmadorDeIngreso.ErrorDeTexto, errorDeEncabezado!));
        }

        var conceptos = new List<ConceptoFiscal>();
        var incluidas = new List<VentaParaGlobal>();
        var excluidas = new List<VentaExcluida>();
        foreach (var v in ventas)
        {
            var folio = TextoFiscal.Limpiar(v.Folio, TextoFiscal.MaxNoIdentificacion, out var motivoDelFolio);
            if (folio is null || !v.Grupos.All(g => TextoFiscal.EsClave(g.Impuesto) && TextoFiscal.EsClave(g.TipoFactor)))
            {
                excluidas.Add(new VentaExcluida(v.Folio, folio is null ? "Folio: " + motivoDelFolio : "Una clave de impuesto no es válida."));
                continue;
            }

            // Sin impuestos, ObjetoImp sale de los datos de la venta (punto 9, [CONT]); no hay valor de respaldo.
            if (v.Grupos.Count == 0 && !TextoFiscal.EsClave(v.ObjetoImpSinImpuestos))
            {
                excluidas.Add(new VentaExcluida(v.Folio, "BR-FIS-005: la venta no tiene impuestos y no está definido su objeto de impuesto."));
                continue;
            }

            var concepto = ConceptoDeVenta(v with { Folio = folio });
            var errores = Validacion.ValidadorDeComprobante.ValidarConcepto(concepto, DecimalesEscritos.Global);
            if (errores.Count > 0 || v.Subtotal + v.Impuestos != v.Total)
            {
                excluidas.Add(new VentaExcluida(v.Folio, errores.Count > 0 ? errores[0].Mensaje : "El total de la venta no es la suma de su subtotal y sus impuestos."));
                continue;
            }

            conceptos.Add(concepto);
            incluidas.Add(v);
        }

        if (conceptos.Count == 0)
        {
            return new ResultadoDeGlobal(null, excluidas, new ErrorFiscal(MotivoNoPasaElValidador, "Ninguna venta entra a la global."));
        }

        var grupos = conceptos.SelectMany(c => c.Traslados)
            .GroupBy(t => (t.Impuesto, t.TipoFactor, t.Tasa))
            .OrderBy(g => g.Key.Impuesto, StringComparer.Ordinal).ThenBy(g => g.Key.TipoFactor, StringComparer.Ordinal).ThenBy(g => g.Key.Tasa)
            .Select(g => new GrupoDeTraslado(g.Key.Impuesto, g.Key.TipoFactor, g.Key.Tasa, g.Sum(t => t.Base), g.Key.TipoFactor == "Tasa" ? g.Sum(t => t.Importe ?? 0m) : null))
            .ToList();
        var subtotal = conceptos.Sum(c => c.Importe);
        var impuestos = grupos.Where(g => g.Importe is not null).Sum(g => g.Importe!.Value);
        var comprobante = new Comprobante(limpio, conceptos, subtotal, null, grupos, grupos.Any(g => g.Importe is not null) ? impuestos : null, subtotal + impuestos);
        var totalDeVentas = incluidas.Sum(v => v.Total);
        var final = Validacion.ValidadorDeComprobante.ValidarCuentas(comprobante, totalDeVentas);
        return final.Count > 0
            ? new ResultadoDeGlobal(null, excluidas, new ErrorFiscal(MotivoNoPasaElValidador, final[0].Mensaje))
            : new ResultadoDeGlobal(comprobante, excluidas, null);
    }

    internal static ConceptoFiscal ConceptoDeVenta(VentaParaGlobal v)
    {
        var grupos = v.Grupos.OrderBy(g => g.Impuesto, StringComparer.Ordinal).ThenBy(g => g.Tasa).ToList();
        var subtotal = Micros.De(v.Subtotal) / Micros.Centavo;

        // Los centavos de la base se reparten entre las tasas de cada impuesto. Si lo suyo, a centavos, queda a un centavo o menos del subtotal, cubre toda la venta y suma el subtotal del
        // documento, que VEN no obtiene redondeando esa suma; otro (un IEPS sobre parte de la venta) suma lo suyo (punto 10).
        var bases = new long[grupos.Count];
        foreach (var impuesto in grupos.Select(g => g.Impuesto).Distinct(StringComparer.Ordinal))
        {
            var indices = Enumerable.Range(0, grupos.Count).Where(i => grupos[i].Impuesto == impuesto).ToList();
            var microsDelImpuesto = indices.Sum(i => Micros.De(grupos[i].Base));
            var objetivo = Math.Abs(Micros.Centavos(microsDelImpuesto) - subtotal) <= 1 ? subtotal : Micros.Centavos(microsDelImpuesto);
            var partes = Repartir(objetivo, indices.Select(i => Micros.De(grupos[i].Base)).ToList(), indices.Select(i => grupos[i].Tasa).ToList());
            for (var k = 0; k < indices.Count; k++)
            {
                bases[indices[k]] = partes[k];
            }
        }

        var conImpuesto = grupos.Select((g, i) => (Grupo: g, Indice: i)).Where(x => x.Grupo.TipoFactor == "Tasa").ToList();
        var montos = Repartir(Micros.De(v.Impuestos) / Micros.Centavo, conImpuesto.Select(x => Micros.De(x.Grupo.Importe)).ToList(), conImpuesto.Select(x => x.Grupo.Tasa).ToList());
        var traslados = new List<TrasladoDeConcepto>();
        var k2 = 0;
        for (var n = 0; n < grupos.Count; n++)
        {
            var g = grupos[n];
            traslados.Add(g.TipoFactor == "Tasa"
                ? new TrasladoDeConcepto(g.Impuesto, g.TipoFactor, g.Tasa / 100m, bases[n] / 100m, montos[k2++] / 100m)
                : new TrasladoDeConcepto(g.Impuesto, g.TipoFactor, null, bases[n] / 100m, null));
        }

        return new ConceptoFiscal(
            ValoresDeLaGlobal.ClaveProdServ, v.Folio, 1m, ValoresDeLaGlobal.ClaveUnidad, null, ValoresDeLaGlobal.Descripcion, v.Subtotal, v.Subtotal, null,
            traslados.Count > 0 ? "02" : v.ObjetoImpSinImpuestos!, traslados);
    }

    /// <summary>Reparte <paramref name="centavos"/> entre los grupos por el mayor residuo de sus sumas en millonésimas; en empate, la tasa menor primero.</summary>
    internal static List<long> Repartir(long centavos, IReadOnlyList<long> micros, IReadOnlyList<decimal> tasas)
    {
        var partes = micros.Select(m => Micros.Piso(m, Micros.Centavo)).ToList();
        var resto = centavos - partes.Sum();
        if (partes.Count == 0)
        {
            return partes;
        }

        var orden = Enumerable.Range(0, partes.Count)
            .OrderByDescending(i => Micros.Mod(micros[i], Micros.Centavo)).ThenBy(i => tasas[i]).ToList();
        if (resto < 0)
        {
            orden.Reverse();
        }

        var paso = resto > 0 ? 1 : -1;
        for (var n = 0; n < Math.Abs(resto); n++)
        {
            partes[orden[n % orden.Count]] += paso;
        }

        return partes;
    }
}
