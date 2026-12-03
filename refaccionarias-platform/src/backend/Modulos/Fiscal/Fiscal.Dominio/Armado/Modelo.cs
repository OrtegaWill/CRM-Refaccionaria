namespace Plataforma.Fiscal.Dominio.Armado;

/// <summary>Un error de armado o de validación: el código es el de la regla o el de la especificación (BR-CAT-006, fis.documento.linea_en_cero…).</summary>
public sealed record ErrorFiscal(string Codigo, string Mensaje);

public sealed record Emisor(string Rfc, string Nombre, string RegimenFiscal);

public sealed record Receptor(string Rfc, string Nombre, string DomicilioFiscal, string RegimenFiscal, string UsoCfdi);

/// <summary>CFDI relacionados: la clave de relación y los folios fiscales (SPEC-FIS-001 §6.1 punto 13; la clave es dato del contador, F13).</summary>
public sealed record Relacionados(string TipoRelacion, IReadOnlyList<string> Uuids);

/// <summary>Nodo de información global (S4). Periodicidad, meses y año vienen del catálogo cargado.</summary>
public sealed record InformacionGlobal(string Periodicidad, string Meses, string Anio);

/// <summary>Los datos de cabecera que no salen de los conceptos. <see cref="Tipo"/> es «I» o «E». Todos los códigos del SAT entran como datos.</summary>
public sealed record EncabezadoDeComprobante(
    string Tipo,
    string? Serie,
    string? Folio,
    DateTime Fecha,
    string? FormaPago,
    string? MetodoPago,
    string LugarExpedicion,
    string Exportacion,
    Emisor Emisor,
    Receptor Receptor,
    Relacionados? Relacionados,
    InformacionGlobal? InformacionGlobal)
{
    public bool EsGlobal => InformacionGlobal is not null;
}

/// <summary>Los decimales con que se escribe cada campo (SPEC-FIS-001 §6.1 punto 10): individual y egreso, 6 y 6; global, 6 en cantidad y 2 en el resto.</summary>
public sealed record DecimalesEscritos(int Cantidad, int ValorUnitario, int Importe, bool BasesRepartidas = false)
{
    public static DecimalesEscritos Individual { get; } = new(6, 6, 6);

    /// <summary>En la global, un concepto con varias tasas reparte los centavos de su base entre ellas: cada base es una parte del importe, no todo (punto 10).</summary>
    public static DecimalesEscritos Global { get; } = new(6, 2, 2, true);
}

/// <summary>Un traslado de concepto. Con factor «Exento» no hay tasa ni importe. <see cref="Tasa"/> es la fracción (0.160000 = 16 %).</summary>
public sealed record TrasladoDeConcepto(string Impuesto, string TipoFactor, decimal? Tasa, decimal Base, decimal? Importe);

public sealed record ConceptoFiscal(
    string ClaveProdServ,
    string? NoIdentificacion,
    decimal Cantidad,
    string ClaveUnidad,
    string? Unidad,
    string Descripcion,
    decimal ValorUnitario,
    decimal Importe,
    decimal? Descuento,
    string ObjetoImp,
    IReadOnlyList<TrasladoDeConcepto> Traslados,
    decimal Ajuste = 0m);

/// <summary>Un grupo del resumen de impuestos: impuesto, factor y tasa (S1).</summary>
public sealed record GrupoDeTraslado(string Impuesto, string TipoFactor, decimal? Tasa, decimal Base, decimal? Importe);

public sealed record Comprobante(
    EncabezadoDeComprobante Encabezado,
    IReadOnlyList<ConceptoFiscal> Conceptos,
    decimal SubTotal,
    decimal? Descuento,
    IReadOnlyList<GrupoDeTraslado> Traslados,
    decimal? TotalImpuestosTrasladados,
    decimal Total,
    decimal AjusteTotal = 0m)
{
    public DecimalesEscritos Decimales => Encabezado.EsGlobal ? DecimalesEscritos.Global : DecimalesEscritos.Individual;
}

public sealed record ResultadoDeArmado(Comprobante? Comprobante, ErrorFiscal? Error)
{
    public static ResultadoDeArmado Ok(Comprobante c) => new(c, null);

    public static ResultadoDeArmado Falla(string codigo, string mensaje) => new(null, new ErrorFiscal(codigo, mensaje));
}

/// <summary>Un impuesto de una línea de la venta, como lo guarda VEN: tasa en porcentaje (16 = 16 %) y monto a seis decimales. Con factor «Exento» el monto es cero.</summary>
public sealed record ImpuestoDeLinea(string Impuesto, string TipoFactor, decimal Tasa, decimal Monto);

/// <summary>Una línea de la venta con sus importes a seis decimales (<c>LineaDeDocumento</c> de VEN).</summary>
public sealed record LineaParaFactura(
    string ClaveProdServ,
    string? NoIdentificacion,
    string ClaveUnidad,
    string? Unidad,
    string Descripcion,
    decimal Cantidad,
    decimal Base,
    decimal Descuento,
    string ObjetoImpSinImpuestos,
    IReadOnlyList<ImpuestoDeLinea> Impuestos);

/// <summary>Una línea devuelta: su importe a centavos (<c>ven_devolucion_linea.importe</c>) y los impuestos de la línea original (solo clave, factor y tasa).</summary>
public sealed record LineaParaNotaDeCredito(
    string ClaveProdServ,
    string? NoIdentificacion,
    string ClaveUnidad,
    string? Unidad,
    string Descripcion,
    decimal Cantidad,
    decimal Importe,
    string ObjetoImpSinImpuestos,
    IReadOnlyList<ImpuestoDeLinea> Impuestos);

/// <summary>Un grupo de impuesto de una venta, sumado a seis decimales, para la global.</summary>
public sealed record GrupoDeVenta(string Impuesto, string TipoFactor, decimal Tasa, decimal Base, decimal Importe);

/// <summary>Una venta que entra a la global: totales a centavos del documento y sus grupos de impuesto a seis decimales.</summary>
public sealed record VentaParaGlobal(string Folio, decimal Subtotal, decimal Impuestos, decimal Total, IReadOnlyList<GrupoDeVenta> Grupos, string? ObjetoImpSinImpuestos = null);

public sealed record VentaExcluida(string Folio, string Motivo);

public sealed record ResultadoDeGlobal(Comprobante? Comprobante, IReadOnlyList<VentaExcluida> Excluidas, ErrorFiscal? Error);
