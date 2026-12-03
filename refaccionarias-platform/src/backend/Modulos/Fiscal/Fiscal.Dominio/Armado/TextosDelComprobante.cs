namespace Plataforma.Fiscal.Dominio.Armado;

/// <summary>
/// Todo texto que entra al comprobante pasa por <see cref="TextoFiscal.Limpiar"/> con su máximo (SPEC-FIS-001 §6.1 punto 9). Los textos libres (nombres, serie, folio, descripción,
/// identificación y unidad) se usan limpios; las claves y los códigos no se corrigen: si la limpieza los cambiaría, son un error.
/// </summary>
internal static class TextosDelComprobante
{
    public static EncabezadoDeComprobante? Limpiar(EncabezadoDeComprobante e, out string? error)
    {
        string? primero = null;
        string Libre(string? valor, int maximo, string campo)
        {
            var limpio = TextoFiscal.Limpiar(valor, maximo, out var motivo);
            primero ??= limpio is null ? $"{campo}: {motivo}" : null;
            return limpio ?? string.Empty;
        }

        string? Opcional(string? valor, int maximo, string campo) => string.IsNullOrWhiteSpace(valor) ? null : Libre(valor, maximo, campo);

        string Clave(string? valor, string campo)
        {
            primero ??= TextoFiscal.EsClave(valor) ? null : $"{campo}: la clave no es válida.";
            return valor ?? string.Empty;
        }

        string? ClaveOpcional(string? valor, string campo) => string.IsNullOrEmpty(valor) ? null : Clave(valor, campo);

        var limpio = e with
        {
            Tipo = Clave(e.Tipo, "Tipo de comprobante"),
            Serie = Opcional(e.Serie, TextoFiscal.MaxSerie, "Serie"),
            Folio = Opcional(e.Folio, TextoFiscal.MaxFolio, "Folio"),
            FormaPago = ClaveOpcional(e.FormaPago, "Forma de pago"),
            MetodoPago = ClaveOpcional(e.MetodoPago, "Método de pago"),
            LugarExpedicion = Clave(e.LugarExpedicion, "Lugar de expedición"),
            Exportacion = Clave(e.Exportacion, "Exportación"),
            Emisor = new Emisor(
                Clave(e.Emisor.Rfc, "RFC del emisor"), Libre(e.Emisor.Nombre, TextoFiscal.MaxNombre, "Nombre del emisor"), Clave(e.Emisor.RegimenFiscal, "Régimen del emisor")),
            Receptor = new Receptor(
                Clave(e.Receptor.Rfc, "RFC del receptor"), Libre(e.Receptor.Nombre, TextoFiscal.MaxNombre, "Nombre del receptor"), Clave(e.Receptor.DomicilioFiscal, "Código postal del receptor"),
                Clave(e.Receptor.RegimenFiscal, "Régimen del receptor"), Clave(e.Receptor.UsoCfdi, "Uso del CFDI")),
            Relacionados = e.Relacionados is { } r ? new Relacionados(Clave(r.TipoRelacion, "Tipo de relación"), [.. r.Uuids.Select(u => Clave(u, "Folio fiscal relacionado"))]) : null,
            InformacionGlobal = e.InformacionGlobal is { } g ? new InformacionGlobal(Clave(g.Periodicidad, "Periodicidad"), Clave(g.Meses, "Meses"), Clave(g.Anio, "Año")) : null,
        };
        error = primero;
        return primero is null ? limpio : null;
    }

    /// <summary>Para un comprobante ya armado (o hecho a mano): cada texto debe estar ya limpio, o no se escribe ningún XML.</summary>
    public static IReadOnlyList<ErrorFiscal> Validar(Comprobante comprobante)
    {
        var errores = new List<ErrorFiscal>();
        var limpio = Limpiar(comprobante.Encabezado, out var error);
        var e = comprobante.Encabezado;
        if (limpio is null)
        {
            errores.Add(Falla(error!));
        }
        else if (limpio.Serie != e.Serie || limpio.Folio != e.Folio || limpio.Emisor != e.Emisor || limpio.Receptor != e.Receptor)
        {
            errores.Add(Falla("Un texto del encabezado no está limpio."));
        }

        for (var n = 0; n < comprobante.Conceptos.Count; n++)
        {
            var c = comprobante.Conceptos[n];
            var bien = TextoFiscal.EsClave(c.ClaveProdServ) && TextoFiscal.EsClave(c.ClaveUnidad) && TextoFiscal.EsClave(c.ObjetoImp)
                && TextoFiscal.EstaLimpio(c.Descripcion, TextoFiscal.MaxDescripcion)
                && (c.NoIdentificacion is null || TextoFiscal.EstaLimpio(c.NoIdentificacion, TextoFiscal.MaxNoIdentificacion))
                && (c.Unidad is null || TextoFiscal.EstaLimpio(c.Unidad, TextoFiscal.MaxUnidad))
                && c.Traslados.All(t => TextoFiscal.EsClave(t.Impuesto) && TextoFiscal.EsClave(t.TipoFactor));
            if (!bien)
            {
                errores.Add(Falla($"Concepto {n + 1}: un texto o una clave no es válido."));
            }
        }

        if (!comprobante.Traslados.All(t => TextoFiscal.EsClave(t.Impuesto) && TextoFiscal.EsClave(t.TipoFactor)))
        {
            errores.Add(Falla("Una clave del resumen de impuestos no es válida."));
        }

        return errores;
    }

    private static ErrorFiscal Falla(string mensaje) => new(ArmadorDeIngreso.ErrorDeTexto, mensaje);
}
