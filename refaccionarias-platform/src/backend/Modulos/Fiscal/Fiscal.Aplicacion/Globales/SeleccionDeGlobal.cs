using System.Text.Json;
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

    /// <summary>
    /// Los comprobantes de mayor importe de una parte (DEC-354 punto 3). Con varios, ninguno gana por su posición: el orden (folio, identificador) solo sirve para mostrarlos
    /// siempre igual y no decide nada.
    /// </summary>
    public static IReadOnlyList<VentaIncluidaEnGlobal> Mayores(IReadOnlyList<VentaIncluidaEnGlobal> parte)
    {
        ArgumentNullException.ThrowIfNull(parte);
        var mayor = parte.Max(v => v.Documento.Documento.Total);
        return [.. parte.Where(v => v.Documento.Documento.Total == mayor)
            .OrderBy(v => v.Documento.Documento.Folio, StringComparer.Ordinal).ThenBy(v => v.Documento.Documento.Id)];
    }

    /// <summary>La venta de mayor importe cuando es una sola. Con empate falla: no hay desempate silencioso (DEC-354); la forma se decide con <see cref="Mayores"/>.</summary>
    public static VentaIncluidaEnGlobal MayorImporte(IReadOnlyList<VentaIncluidaEnGlobal> parte) => Mayores(parte).Single();

    /// <summary>
    /// Si el periodo tuvo algún cobro (DEC-354 punto 4): una venta confirmada con algo cobrado, entre o no a la global. Sin ninguno es <c>fis.global.sin_cobros</c>;
    /// con cobros pero todo excluido, <c>fis.global.sin_documentos</c>.
    /// </summary>
    public static bool TieneCobros(IReadOnlyList<DocumentoParaIntegracion> documentos)
    {
        ArgumentNullException.ThrowIfNull(documentos);
        return documentos.Any(d => string.Equals(d.Documento.Estado, "confirmado", StringComparison.Ordinal) && d.Documento.Total > d.Documento.SaldoPorPagar);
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
    public const string CodigoSinCobros = "fis.global.sin_cobros";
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

    public static ErrorRegla SinCobros() => new(CodigoSinCobros, "El periodo no tuvo ningún cobro: no se emite una factura global en cero (DEC-354).");

    public static ErrorRegla PropuestaDesactualizada(object propuesta) =>
        new ErrorRegla(CodigoPropuestaDesactualizada, "Las ventas del periodo cambiaron desde la propuesta: revise la propuesta nueva y vuelva a confirmar.")
        {
            Datos = new Dictionary<string, object?> { ["propuesta"] = propuesta },
        };
}

/// <summary>Un comprobante de mayor importe entre los empatados de una parte.</summary>
public sealed record ComprobanteEmpatado(Guid DocumentoId, string Folio, decimal Importe);

/// <summary>Una clave de forma de pago que se puede elegir y los comprobantes mayores que la usaron.</summary>
public sealed record OpcionDeFormaDePago(string Clave, IReadOnlyList<ComprobanteEmpatado> Comprobantes);

/// <summary>La forma de una parte de la global: <see cref="Forma"/> si no hay duda; si no, las <see cref="Opciones"/> entre las que elige una persona.</summary>
public sealed record FormaDeParte(string? Forma, IReadOnlyList<OpcionDeFormaDePago> Opciones)
{
    public bool Pendiente => Forma is null;
}

/// <summary>Reglas puras de la forma de pago (DEC-354): valen para cada comprobante y para la global; la global por cobros las reutiliza.</summary>
public static class ReglasDeFormaDePago
{
    /// <summary>El renglón de prueba de <c>core/0005</c>: sus cobros no dicen si fueron de débito o de crédito y nunca se convierten (DEC-354 punto 5).</summary>
    public const string TarjetaHistorica = "tarjeta";

    /// <summary>Crédito y débito (DEC-354 punto 1): entre ellas se elige cuando la tarjeta histórica no tiene clave configurada.</summary>
    public static IReadOnlyList<string> ClavesDeTarjetaHistorica { get; } = ["04", "28"];

    /// <summary>
    /// Las claves con las que se pudo cubrir el mayor importe de un comprobante. <paramref name="sumas"/> va por clave del SAT; <paramref name="sinClave"/> es lo cobrado con
    /// <see cref="TarjetaHistorica"/> sin clave: se prueba con cada candidata. Una sola: es la forma. Varias: empate. Ninguna: no se conocen los pagos.
    /// </summary>
    public static IReadOnlyList<string> Ganadoras(IReadOnlyDictionary<string, decimal> sumas, decimal sinClave, IReadOnlyList<string> candidatas)
    {
        ArgumentNullException.ThrowIfNull(sumas);
        ArgumentNullException.ThrowIfNull(candidatas);
        var ganadoras = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var candidata in sinClave > 0 ? candidatas : [string.Empty])
        {
            var total = new Dictionary<string, decimal>(sumas, StringComparer.Ordinal);
            if (sinClave > 0)
            {
                total[candidata] = total.GetValueOrDefault(candidata) + sinClave;
            }

            if (total.Count > 0)
            {
                var mayor = total.Values.Max();
                ganadoras.UnionWith(total.Where(s => s.Value == mayor).Select(s => s.Key));
            }
        }

        return [.. ganadoras];
    }

    /// <summary>
    /// La forma de una parte a partir de sus comprobantes de mayor importe, cada uno con sus claves ganadoras. Si todos dan la misma y única, es esa; si alguno está
    /// empatado o difieren entre sí, queda por elegir.
    /// </summary>
    public static FormaDeParte DeLaParte(IReadOnlyList<(ComprobanteEmpatado Comprobante, IReadOnlyList<string> Claves)> mayores)
    {
        ArgumentNullException.ThrowIfNull(mayores);
        var claves = mayores.SelectMany(m => m.Claves).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        return claves is [var unica]
            ? new FormaDeParte(unica, [])
            : new FormaDeParte(null, [.. claves.Select(c => new OpcionDeFormaDePago(c, [.. mayores.Where(m => m.Claves.Contains(c, StringComparer.Ordinal)).Select(m => m.Comprobante)]))]);
    }
}

/// <summary>Una parte del periodo que no se emitió por tener la forma por elegir, con las ventas que le tocaban.</summary>
public sealed record ParteRetenida(int Parte, IReadOnlyList<Guid> Documentos);

/// <summary>Lo retenido se guarda en las globales que sí salieron, para distinguirlo de una venta que llegó tarde (F5).</summary>
public static class PartesRetenidas
{
    private static readonly JsonSerializerOptions Opciones = new(JsonSerializerDefaults.Web);

    public static string? Escribir(IReadOnlyList<ParteRetenida> partes)
    {
        ArgumentNullException.ThrowIfNull(partes);
        return partes.Count == 0 ? null : JsonSerializer.Serialize(partes, Opciones);
    }

    /// <summary>Las partes todavía sin global viva, según las globales vivas del periodo (número de parte y lo que cada una guardó).</summary>
    public static IReadOnlyList<ParteRetenida> Pendientes(IReadOnlyList<(int Parte, string? Retenidas)> vivas)
    {
        ArgumentNullException.ThrowIfNull(vivas);
        var emitidas = vivas.Select(v => v.Parte).ToHashSet();
        return [.. vivas.Where(v => v.Retenidas is not null)
            .SelectMany(v => JsonSerializer.Deserialize<List<ParteRetenida>>(v.Retenidas!, Opciones)!)
            .Where(r => !emitidas.Contains(r.Parte))
            .GroupBy(r => r.Parte)
            .OrderBy(g => g.Key)
            .Select(g => new ParteRetenida(g.Key, [.. g.SelectMany(r => r.Documentos).Distinct()]))];
    }
}
