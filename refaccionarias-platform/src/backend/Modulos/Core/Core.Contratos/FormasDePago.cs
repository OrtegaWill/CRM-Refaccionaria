namespace Plataforma.Core.Contratos;

/// <summary>
/// Una forma de pago del catálogo <c>formas-pago</c> de CORE tal como la necesita POS (SPEC-POS-001 duda T1). <see cref="Tipo"/> es <c>efectivo</c>, <c>electronico</c> u
/// <c>otro</c>; una forma sin tipo se trata como <c>otro</c>. <see cref="RequiereReferencia"/> es verdadero si exige el folio de aprobación de la terminal bancaria.
/// </summary>
public sealed record FormaDePagoInfo(string Clave, string Descripcion, string Tipo, bool RequiereReferencia, bool Activa)
{
    public const string TipoEfectivo = "efectivo";
    public const string TipoElectronico = "electronico";
    public const string TipoOtro = "otro";

    public bool EsEfectivo => Tipo == TipoEfectivo;
}

/// <summary>Consulta en proceso de las formas de pago de una empresa. Los módulos no leen <c>core_forma_pago</c>. Una forma de otra empresa no existe para quien pregunta; una sin empresa es de todas.</summary>
public interface IFormasDePago
{
    /// <summary>La forma con esa clave (activa o no), o nulo si no existe para la empresa.</summary>
    Task<FormaDePagoInfo?> ObtenerAsync(Guid empresaId, string clave, CancellationToken cancelacion);

    /// <summary>
    /// La clave de la forma de tipo efectivo de la empresa con la clave menor, <b>activa o no</b>, o nulo si no hay: una forma que se desactiva con el turno abierto no hace
    /// desaparecer el fondo ni los movimientos de caja, y con varias formas de efectivo siempre es la misma.
    /// </summary>
    Task<string?> ClaveDeEfectivoAsync(Guid empresaId, CancellationToken cancelacion);
}
