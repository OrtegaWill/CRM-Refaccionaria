namespace Plataforma.Inventarios.Contratos;

/// <summary>Un almacén de la sucursal de la sesión, tal como lo ven los módulos que mueven inventario (COM, VEN, TAL).</summary>
public sealed record AlmacenConsultado(Guid Id, bool Activo, bool Vendible);

/// <summary>
/// Contrato en proceso de INV sobre almacenes (IT-046; SPEC-COM-001 §5.1): existencia del almacén, si está activo y si es vendible, y el único almacén vendible activo de la sucursal.
/// Solo lee; siempre de la empresa y la sucursal de la sesión (BR-CORE-001 y 002): un almacén de otra sucursal no existe para quien pregunta.
/// </summary>
public interface IAlmacenes
{
    /// <summary>El almacén de la sucursal de la sesión; nulo si no existe o es de otra sucursal o empresa.</summary>
    Task<AlmacenConsultado?> ObtenerAsync(Guid almacenId, CancellationToken cancelacion);

    /// <summary>El identificador del único almacén vendible activo de la sucursal; nulo si no hay ninguno o hay más de uno.</summary>
    Task<Guid?> UnicoVendibleAsync(CancellationToken cancelacion);

    /// <summary>El identificador del único almacén no vendible activo de la sucursal (destino por omisión de una devolución de VEN); nulo si no hay ninguno o hay más de uno.</summary>
    Task<Guid?> UnicoNoVendibleAsync(CancellationToken cancelacion);
}
