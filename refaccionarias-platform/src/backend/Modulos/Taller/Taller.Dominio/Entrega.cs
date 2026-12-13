namespace Plataforma.Taller.Dominio;

/// <summary>El estado de cobro de un documento vigente de la orden, como lo dice VEN al entregar.</summary>
public sealed record DocumentoAlEntregar(Guid Id, string Clase, string Estado, bool ACredito, decimal SaldoPorPagar);

/// <summary>Una línea de la orden para decidir si admite garantía: lo cobrado por los cierres vigentes y lo clasificado como no cobrado.</summary>
public sealed record LineaParaGarantia(Guid Id, string Tipo, string Estado, decimal Cobrada, decimal NoCobrada);

/// <summary>Lo propuesto por los parámetros de la empresa para un tipo de línea; nulo si el parámetro está vacío (N2).</summary>
public sealed record GarantiaPropuesta(int? Dias, decimal? Uso);

/// <summary>La vigencia calculada de una garantía.</summary>
public sealed record VigenciaDeGarantia(DateOnly Desde, DateOnly? HastaFecha, decimal? UsoInicial, decimal? HastaUso);

/// <summary>
/// Entrega de la unidad, condición de pago y garantías (SPEC-TAL-004 §6.1 puntos 7, 8 y 10; BR-TAL-013, BR-TAL-015; SPEC-TAL-001 OC-19; IT-553). Reglas puras.
/// </summary>
public static class Entrega
{
    public const string SinCobro = "sin_cobro";
    public const string Pagado = "pagado";
    public const string Credito = "credito";
    public const string ConSaldo = "con_saldo";
    public const string DocumentoCancelado = "cancelado";
    public const int NombreMaximo = 200;
    public const int MotivoMaximo = 300;
    public const int CondicionesMaximo = 1000;

    /// <summary>Entregar y pasar a crédito solo en <c>lista_entrega</c> (fila 18).</summary>
    public static bool AdmiteEntregar(string estado) => estado == EstadosDeOrden.ListaEntrega;

    /// <summary>
    /// La condición de pago (BR-TAL-013) y el saldo. El principal cancelado se decide antes (422). Un complementario cancelado no cuenta: no tiene saldo vivo y no hay cierre que lo reponga
    /// (duda E2 de la ficha). Sin documentos vivos, <c>sin_cobro</c>; con saldo, <c>con_saldo</c> (pide autorización); a crédito en alguno, <c>credito</c>; si no, <c>pagado</c>.
    /// </summary>
    public static (string Condicion, decimal Saldo) CondicionDePago(IReadOnlyList<DocumentoAlEntregar> documentos)
    {
        ArgumentNullException.ThrowIfNull(documentos);
        var vivos = documentos.Where(d => d.Estado != DocumentoCancelado).ToList();
        if (vivos.Count == 0)
        {
            return (SinCobro, 0m);
        }

        var saldo = vivos.Sum(d => d.SaldoPorPagar);
        if (saldo > 0m)
        {
            return (ConSaldo, saldo);
        }

        return (vivos.Any(d => d.ACredito) ? Credito : Pagado, 0m);
    }

    /// <summary>Si el documento principal vigente está cancelado: primero se vuelve a cerrar (422 <c>tal.entrega.documento_cancelado</c>).</summary>
    public static bool PrincipalCancelado(IReadOnlyList<DocumentoAlEntregar> documentos) =>
        documentos.Any(d => d.Clase == Cierre.Principal && d.Estado == DocumentoCancelado);

    /// <summary><c>pagada_en</c> se escribe si al entregar estaba cubierto: pagado o a crédito (duda E4).</summary>
    public static bool Cubierta(string condicion) => condicion is Pagado or Credito;

    /// <summary>Una garantía por línea <c>realizada</c> de mano de obra o refacción con cantidad cobrada o clasificada (BR-TAL-015).</summary>
    public static bool AdmiteGarantia(LineaParaGarantia linea)
    {
        ArgumentNullException.ThrowIfNull(linea);
        return linea.Estado == Refacciones.Realizada
            && linea.Tipo is LineasDeOrden.ManoObra or LineasDeOrden.Refaccion
            && (linea.Cobrada > 0m || linea.NoCobrada > 0m);
    }

    /// <summary>Si lo capturado difiere de lo propuesto (pide <c>tal.garantia.registrar</c>). Con el parámetro vacío, capturar un valor ya es cambiarlo.</summary>
    public static bool DifiereDeLoPropuesto(int? dias, decimal? uso, GarantiaPropuesta propuesta)
    {
        ArgumentNullException.ThrowIfNull(propuesta);
        return dias != propuesta.Dias || uso != propuesta.Uso;
    }

    /// <summary>
    /// La vigencia (§6.1 punto 10; AC-TAL-20): hasta la fecha local de la entrega más <paramref name="dias"/>, y el día final cuenta (30 días desde el día 1: activa hasta el 31);
    /// por uso, la lectura de salida más <paramref name="uso"/>. Con los dos, vence el que llegue primero (se evalúa al consultar).
    /// </summary>
    public static VigenciaDeGarantia Vigencia(DateOnly fechaEntrega, int? dias, decimal? uso, decimal? lecturaSalida)
    {
        if (uso is not null && lecturaSalida is null)
        {
            throw new ArgumentException("La garantía por uso exige la lectura de salida.", nameof(lecturaSalida));
        }

        return new VigenciaDeGarantia(
            fechaEntrega, dias is { } d ? fechaEntrega.AddDays(d) : null, uso is null ? null : lecturaSalida, uso is { } u ? lecturaSalida!.Value + u : null);
    }

    /// <summary>Un parámetro de días (entero de 1 a 3650) o vacío; lo que no es válido cuenta como vacío.</summary>
    public static int? DiasPropuestos(string? valor) =>
        int.TryParse(valor, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var d) && d is >= 1 and <= 3650 ? d : null;

    /// <summary>Un parámetro de uso (decimal mayor que cero) o vacío; lo que no es válido cuenta como vacío.</summary>
    public static decimal? UsoPropuesto(string? valor) =>
        decimal.TryParse(valor, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var u) && u > 0m ? u : null;
}
