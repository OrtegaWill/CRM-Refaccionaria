using System.Text.Json.Serialization;

namespace Plataforma.Inventarios.Contratos;

/// <summary>
/// Lo que otra sucursal de la misma empresa dice tener de un concepto (SPEC-INV-003 §5.3, FR-INV-016). <see cref="Disponible"/> (la cantidad exacta) solo va a quien tiene
/// <c>inv.existencia.consultar_red_cantidad</c>: para los demás se omite y queda <see cref="HayExistencia"/> (SC-035, B-01). Nunca lleva costos (RP-INV-07) y nunca incluye la sucursal propia.
/// <see cref="EstadoDato"/> es <c>vigente</c> o <c>atrasado</c>; sin umbral (<c>inv.red.minutos_atraso</c>, pendiente de dato) siempre es <c>vigente</c> y la fecha se muestra igual.
/// </summary>
public sealed record SucursalConExistencia(
    Guid SucursalId,
    string Nombre,
    bool HayExistencia,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Disponible,
    DateTimeOffset FechaCorte,
    int AntiguedadMin,
    string EstadoDato);

/// <summary>
/// La existencia de un concepto en las demás sucursales. <see cref="DisponibleEnRed"/> es falso cuando ninguna dice tener: la ficha deriva a cotización y INV no promete precio
/// ni fecha de entrega (BR-AUT-006); el tiempo entre sucursales solo se mostraría con dato del negocio y hoy no existe.
/// </summary>
public sealed record ExistenciaEnRedDeConcepto(Guid ConceptoId, string Codigo, string Nombre, bool DisponibleEnRed, IReadOnlyList<SucursalConExistencia> Sucursales);

/// <summary>
/// Existencia de otras sucursales para la ficha de AUT y el faltante de VEN (SPEC-INV-003 §5.3), de solo lectura y sin costos. Se acota a la empresa y la sucursal de la sesión.
/// Un identificador sin concepto en la empresa se omite del resultado.
/// </summary>
public interface IExistenciaEnRed
{
    Task<IReadOnlyList<ExistenciaEnRedDeConcepto>> ConsultarAsync(IReadOnlyCollection<Guid> conceptoIds, CancellationToken cancelacion);
}
