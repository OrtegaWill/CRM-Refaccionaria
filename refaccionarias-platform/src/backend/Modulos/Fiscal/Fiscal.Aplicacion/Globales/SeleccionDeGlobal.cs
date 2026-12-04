using Plataforma.Compartido;
using Plataforma.Fiscal.Dominio.Armado;
using Plataforma.Fiscal.Dominio.Xml;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Fiscal.Aplicacion.Globales;

/// <summary>Una venta del periodo que no entra a la global, con el motivo (código) por el que no entra. Ninguna venta desaparece en silencio (SPEC-FIS-001 §6.1 punto 12).</summary>
public sealed record VentaExcluidaDeGlobal(Guid DocumentoId, string Folio, string Motivo);

/// <summary>Una venta que entra a la global: el documento y su forma para el armado.</summary>
public sealed record VentaIncluidaEnGlobal(DocumentoParaIntegracion Documento, VentaParaGlobal Venta);

/// <summary>La correspondencia de un impuesto de la venta (clave y tasa de la línea) con el del SAT (<c>fis_impuesto</c>).</summary>
public sealed record ImpuestoCorrespondido(string ImpuestoClave, decimal Tasa, string ImpuestoSat, string TipoFactor);

/// <summary>Las ventas del periodo repartidas: las que entran, en orden (FechaLocal, folio), y las que no, con su motivo.</summary>
public sealed record SeleccionDeVentas(IReadOnlyList<VentaIncluidaEnGlobal> Incluidas, IReadOnlyList<VentaExcluidaDeGlobal> Excluidas);

/// <summary>
/// Reglas puras de la factura global (SPEC-FIS-001 §6.1 punto 12): periodicidad y periodo, qué ventas entran y cómo se parte. Sin base de datos: la orquestación vive en
/// <see cref="FacturaGlobal"/>. Los motivos son códigos de error del contrato; los de la global, <see cref="MotivosDeGlobal"/>.
/// </summary>
public static class SeleccionDeGlobal
{
    public const string Diaria = "diaria";
    public const string Mensual = "mensual";

    /// <summary>
    /// La descripción con que el catálogo <c>c_Periodicidad</c> nombra cada periodicidad admitida; la clave sale del catálogo cargado, no de aquí. La semanal no se ofrece mientras el
    /// contador no defina la semana que cruza de mes (F5).
    /// </summary>
    public static IReadOnlyDictionary<string, string> DescripcionEnCatalogo { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [Diaria] = "Diario",
        [Mensual] = "Mensual",
    };

    /// <summary>Valida la periodicidad del parámetro y que el periodo sea uno completo de ella. Nulo si es válido.</summary>
    public static ErrorRegla? ValidarPeriodo(string? periodicidad, DateOnly desde, DateOnly hasta)
    {
        if (string.IsNullOrWhiteSpace(periodicidad) || !DescripcionEnCatalogo.ContainsKey(periodicidad))
        {
            return ErroresDeGlobal.SinPeriodicidad();
        }

        var valido = periodicidad == Diaria
            ? desde == hasta
            : desde.Day == 1 && hasta == desde.AddMonths(1).AddDays(-1);
        return valido ? null : ErroresDeGlobal.PeriodoNoValido(periodicidad);
    }

    /// <summary>El periodo está cerrado si <paramref name="hasta"/> es anterior a hoy en la zona de la sucursal.</summary>
    public static bool EstaCerrado(DateOnly hasta, DateOnly hoyEnLaSucursal) => hasta < hoyEnLaSucursal;

    /// <summary>
    /// Reparte las ventas del periodo (punto 12, «qué entra» y «qué no entra»). Entra lo <c>confirmado</c>, en pesos, de contado, sin saldo por pagar, con total mayor que cero, no
    /// devuelto por completo, sin comprobante vivo que lo ampare y con todos sus impuestos correspondidos (o, sin impuestos, con un mismo ObjetoImp en sus líneas). <c>Incluidas</c> + <c>Excluidas</c> = las ventas recibidas.
    /// </summary>
    public static SeleccionDeVentas Seleccionar(
        IReadOnlyList<DocumentoParaIntegracion> documentos, IReadOnlySet<Guid> amparados, IReadOnlyList<ImpuestoCorrespondido> impuestos,
        IReadOnlyDictionary<Guid, string>? objetoPorConcepto = null)
    {
        ArgumentNullException.ThrowIfNull(documentos);
        ArgumentNullException.ThrowIfNull(amparados);
        ArgumentNullException.ThrowIfNull(impuestos);
        var incluidas = new List<VentaIncluidaEnGlobal>();
        var excluidas = new List<VentaExcluidaDeGlobal>();
        foreach (var integrado in documentos.OrderBy(d => d.FechaLocal).ThenBy(d => d.Documento.Folio, StringComparer.Ordinal).ThenBy(d => d.Documento.Id))
        {
            var d = integrado.Documento;
            var motivo = Motivo(d, amparados);
            VentaParaGlobal? venta = null;
            if (motivo is null)
            {
                venta = Venta(d, impuestos, objetoPorConcepto ?? new Dictionary<Guid, string>());
                motivo = venta is null ? ErroresFiscales.CodigoClavesFaltantes : null;
            }

            if (motivo is not null)
            {
                excluidas.Add(new VentaExcluidaDeGlobal(d.Id, d.Folio, motivo));
            }
            else
            {
                incluidas.Add(new VentaIncluidaEnGlobal(integrado, venta!));
            }
        }

        return new SeleccionDeVentas(incluidas, excluidas);
    }

    /// <summary>Parte las ventas en grupos de a lo más <paramref name="maximo"/>, conservando el orden (FechaLocal, folio) (T8).</summary>
    public static IReadOnlyList<IReadOnlyList<VentaIncluidaEnGlobal>> Partir(IReadOnlyList<VentaIncluidaEnGlobal> incluidas, int maximo)
    {
        ArgumentNullException.ThrowIfNull(incluidas);
        ArgumentOutOfRangeException.ThrowIfLessThan(maximo, 1);
        return [.. incluidas.Chunk(maximo).Select(p => (IReadOnlyList<VentaIncluidaEnGlobal>)p)];
    }

    /// <summary>La venta de mayor importe de una parte; su forma de pago es la de la global (S4). En empate, la primera en el orden del periodo.</summary>
    public static VentaIncluidaEnGlobal MayorImporte(IReadOnlyList<VentaIncluidaEnGlobal> parte)
    {
        ArgumentNullException.ThrowIfNull(parte);
        var mayor = parte[0];
        foreach (var v in parte)
        {
            if (v.Documento.Documento.Total > mayor.Documento.Documento.Total)
            {
                mayor = v;
            }
        }

        return mayor;
    }

    private static string? Motivo(DocumentoVentaDetalle d, IReadOnlySet<Guid> amparados)
    {
        if (!string.Equals(d.Estado, "confirmado", StringComparison.Ordinal))
        {
            return ErroresFiscales.CodigoDocumentoCancelado;
        }

        if (d.Devuelto.Total)
        {
            return ErroresFiscales.CodigoDevueltoPorCompleto;
        }

        if (!string.Equals(d.Moneda, FormatoFiscal.Moneda, StringComparison.Ordinal))
        {
            return ErroresFiscales.CodigoMonedaNoAdmitida;
        }

        if (d.ACredito)
        {
            return MotivosDeGlobal.ACredito;
        }

        if (d.SaldoPorPagar > 0)
        {
            return ErroresFiscales.CodigoPendienteDeCobro;
        }

        if (d.Total <= 0)
        {
            return MotivosDeGlobal.TotalEnCero;
        }

        return amparados.Contains(d.Id) ? MotivosDeGlobal.ConComprobante : null;
    }

    /// <summary>Los grupos de impuesto de la venta por (impuesto del SAT, factor, tasa), con la base y el monto sumados de sus líneas a seis decimales. Nulo si falta una correspondencia.</summary>
    private static VentaParaGlobal? Venta(DocumentoVentaDetalle d, IReadOnlyList<ImpuestoCorrespondido> impuestos, IReadOnlyDictionary<Guid, string> objetos)
    {
        var grupos = new Dictionary<(string Impuesto, string Factor, decimal Tasa), (decimal Base, decimal Importe)>();
        foreach (var linea in d.Lineas)
        {
            foreach (var i in linea.Impuestos)
            {
                var c = impuestos.FirstOrDefault(x => string.Equals(x.ImpuestoClave, i.Clave, StringComparison.Ordinal) && x.Tasa == i.Tasa);
                if (c is null)
                {
                    return null;
                }

                var llave = (c.ImpuestoSat, c.TipoFactor, i.Tasa);
                var suma = grupos.GetValueOrDefault(llave);
                grupos[llave] = (suma.Base + linea.Base, suma.Importe + i.Monto);
            }
        }

        var lista = grupos.Select(g => new GrupoDeVenta(g.Key.Impuesto, g.Key.Factor, g.Key.Tasa, g.Value.Base, g.Value.Importe)).ToList();
        if (lista.Count > 0)
        {
            return new VentaParaGlobal(d.Folio, d.Total - d.Impuestos, d.Impuestos, d.Total, lista);
        }

        // Sin impuestos: el ObjetoImp sale de los datos (puntos 10 y 12). La global lleva un concepto por venta: si falta en una línea o las líneas difieren, la venta no entra (BR-FIS-005) [CONT].
        var distintos = d.Lineas.Select(l => objetos.GetValueOrDefault(l.ConceptoId)).Distinct(StringComparer.Ordinal).ToList();
        return distintos is [{ } objeto] ? new VentaParaGlobal(d.Folio, d.Total - d.Impuestos, d.Impuestos, d.Total, lista, objeto) : null;
    }
}

/// <summary>Motivos propios de la global por los que una venta del periodo no entra.</summary>
public static class MotivosDeGlobal
{
    public const string ACredito = "fis.global.a_credito";
    public const string TotalEnCero = "fis.global.total_en_cero";
    public const string ConComprobante = "fis.global.con_comprobante";
}

/// <summary>Errores de la global (SPEC-FIS-001 §6.1 punto 6, tabla de errores propios).</summary>
public static class ErroresDeGlobal
{
    public const string CodigoSinPeriodicidad = "fis.global.sin_periodicidad";
    public const string CodigoPeriodoAbierto = "fis.global.periodo_abierto";
    public const string CodigoPeriodoNoValido = "fis.global.periodo_no_valido";
    public const string CodigoSinDocumentos = "fis.global.sin_documentos";
    public const string CodigoPropuestaDesactualizada = "fis.global.propuesta_desactualizada";

    public static ErrorRegla SinPeriodicidad() =>
        new(CodigoSinPeriodicidad, "No está definida la periodicidad de la factura global (fis.global_periodicidad): no se emite global hasta que el contador la confirme (F5).");

    public static ErrorRegla PeriodoNoValido(string periodicidad) =>
        new(CodigoPeriodoNoValido, periodicidad == SeleccionDeGlobal.Diaria
            ? "Con periodicidad diaria, el periodo es un solo día: desde y hasta deben ser iguales."
            : "Con periodicidad mensual, el periodo es un mes completo: del primer al último día del mismo mes.");

    public static ErrorRegla PeriodoAbierto() =>
        new(CodigoPeriodoAbierto, "El periodo aún no termina en la zona de la sucursal: la global se emite con el periodo cerrado (SPEC-FIS-001 §6.1 punto 12).");

    public const string CodigoPeriodoYaEmitido = "fis.global.periodo_ya_emitido";

    public static ErrorRegla PeriodoYaEmitido() =>
        new(CodigoPeriodoYaEmitido, "El periodo ya tiene factura global: las ventas que llegaron después quedan en «ventas sin comprobante» y no se agregan solas (F5).");

    public static ErrorRegla SinDocumentos() => new(CodigoSinDocumentos, "Ninguna venta del periodo entra a la global; revise las excluidas y su motivo.");

    public static ErrorRegla PropuestaDesactualizada(object propuesta) =>
        new ErrorRegla(CodigoPropuestaDesactualizada, "Las ventas del periodo cambiaron desde la propuesta: revise la propuesta nueva y vuelva a confirmar.")
        {
            Datos = new Dictionary<string, object?> { ["propuesta"] = propuesta },
        };
}
