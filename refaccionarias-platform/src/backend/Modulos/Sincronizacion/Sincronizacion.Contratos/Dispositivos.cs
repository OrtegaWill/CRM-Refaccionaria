namespace Plataforma.Sincronizacion.Contratos;

/// <summary>Lo que otros módulos pueden saber de una PC (la relación PC–caja la guarda POS, ADR-016 punto 7).</summary>
public sealed record DispositivoConsultado(Guid Id, Guid EmpresaId, Guid SucursalId, string Nombre, string Tipo, string Estado);

/// <summary>Contrato de SYN para otros módulos (SPEC-SYN-001 §11).</summary>
public interface IDispositivos
{
    /// <returns>La PC, o nulo si no existe o no pertenece a la empresa.</returns>
    Task<DispositivoConsultado?> ConsultarAsync(Guid empresaId, Guid dispositivoId, CancellationToken cancelacion);

    /// <returns>Verdadero si el tipo de la PC admite el módulo (tabla de configuración de tipos, DEC-095).</returns>
    Task<bool> AdmiteModuloAsync(Guid dispositivoId, string modulo, CancellationToken cancelacion);
}
