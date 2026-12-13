using System.Text.Json.Serialization;
using Plataforma.Taller.Dominio;

namespace Plataforma.Taller.Aplicacion;

// Condiciones de cierre y cierre técnico principal (SPEC-TAL-004 §6.1 puntos 5 y 6; IT-538, OC-18). Los importes solo viajan a quien tiene tal.importe.consultar; el costo nunca.

/// <summary>Cuerpo de <c>POST …/cerrar</c>. Los consumos no cobrados son los nuevos: lo clasificado antes para cancelar (<c>cierre_id</c> nulo) ya cuenta y no se vuelve a autorizar.</summary>
public sealed record CerrarOrdenPeticion(Guid? CierreId, IReadOnlyList<ConsumoPorClasificar>? ConsumosNoCobrados, decimal? TotalEsperado, Guid? AutorizacionId, int? Version);

/// <summary>Una condición evaluada, con la forma del <c>detalle</c> del 422 <c>BR-TAL-011</c>: lo que no aplica no viaja.</summary>
public sealed record CondicionDeCierreDto(
    string Condicion,
    bool Cumple,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<Guid>? Lineas,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<Guid>? Actividades,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Ronda,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Codigo)
{
    public static CondicionDeCierreDto De(CondicionDeCierre c) => new(c.Condicion, c.Cumple, c.Lineas, c.Actividades, c.Ronda, c.Codigo);
}

/// <summary>Una línea con sus cuatro cantidades. <see cref="NoCobrada"/> es lo ya clasificado; <see cref="Importe"/>, lo que cobraría (sin permiso de importes, no viaja).</summary>
public sealed record LineaDeCierreDto(
    Guid LineaId, string Tipo, string Estado, decimal Autorizada, decimal Consumida, decimal ACobrar, decimal NoCobrada,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Importe);

/// <summary>Totales del documento que nacería.</summary>
public sealed record TotalesDeCierreDto(decimal Subtotal, decimal Impuestos, decimal Total);

/// <summary>Un anticipo de la orden con saldo y lo que el cierre le aplicaría (del más antiguo al más reciente).</summary>
public sealed record AnticipoDeCierreDto(Guid AnticipoId, string Folio, decimal Saldo, decimal AAplicar);

/// <summary>Respuesta de <c>GET …/condiciones-cierre</c>. Sin <c>tal.importe.consultar</c> no viajan <c>documento</c>, <c>anticipos</c>, <c>porPagar</c> ni el importe de las líneas.</summary>
public sealed record CondicionesDeCierreRespuesta(
    bool Cumple,
    IReadOnlyList<CondicionDeCierreDto> Condiciones,
    IReadOnlyList<LineaDeCierreDto> Lineas,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TotalesDeCierreDto? Documento,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<AnticipoDeCierreDto>? Anticipos,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? PorPagar,
    int Version);

/// <summary>El documento del cierre; sin permiso de importes, solo el identificador y el folio.</summary>
public sealed record DocumentoDeCierreDto(
    Guid Id, string Folio,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Total,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? SaldoPorPagar);

/// <summary>Un anticipo aplicado por el cierre (el importe, solo con permiso de importes).</summary>
public sealed record AnticipoAplicadoDto(Guid AnticipoId, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Importe);

/// <summary>Respuesta de <c>POST …/cerrar</c> (200). <see cref="Advertencias"/> avisa, por ejemplo, del anticipo con saldo que se devuelve por caja.</summary>
public sealed record CierreRespuesta(
    Guid CierreId, string Estado, DocumentoDeCierreDto? Documento, IReadOnlyList<AnticipoAplicadoDto> AnticiposAplicados, IReadOnlyList<string> Advertencias, int Version);

// Cobro complementario (SPEC-TAL-004 §6.1 punto 6, «Después del cierre»; DEC-266; IT-539, OC-18b).

/// <summary>Una línea del cobro complementario: cuánto de lo consumido y no cobrado se cobra ahora.</summary>
public sealed record LineaComplementariaPeticion(Guid? LineaId, decimal? Cantidad);

/// <summary>Cuerpo de <c>POST …/cobro-complementario</c>.</summary>
public sealed record CobroComplementarioPeticion(Guid? CierreId, IReadOnlyList<LineaComplementariaPeticion>? Lineas, decimal? TotalEsperado, Guid? AutorizacionId, int? Version);

/// <summary>Una línea cobrada por el complementario.</summary>
public sealed record LineaComplementariaDto(Guid LineaId, decimal Cantidad);

/// <summary>Respuesta de <c>POST …/cobro-complementario</c> (200). El complementario no aplica anticipos (D5): si alguno tiene saldo, se avisa que se devuelve por caja.</summary>
public sealed record CobroComplementarioRespuesta(
    Guid CierreId, string Estado, DocumentoDeCierreDto Documento, IReadOnlyList<LineaComplementariaDto> Lineas, IReadOnlyList<string> Advertencias, int Version);
