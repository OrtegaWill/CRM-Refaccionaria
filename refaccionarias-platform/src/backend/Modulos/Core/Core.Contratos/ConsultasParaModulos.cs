using System.Text.Json;

namespace Plataforma.Core.Contratos;

/// <summary>Un usuario tal como lo ve otro módulo: identificador y nombre (IT-023: condiciones de cliente, historial).</summary>
public sealed record UsuarioResumen(Guid Id, string Nombre);

/// <summary>
/// Consulta de usuarios para los módulos de negocio. Los módulos no leen las tablas de CORE: piden lo que necesitan por este contrato
/// (por ejemplo, TER para validar el vendedor de las condiciones de un cliente).
/// </summary>
public interface IUsuarios
{
    /// <summary>Verdadero si el usuario existe, está activo y pertenece a la organización de la empresa.</summary>
    Task<bool> ExisteActivoEnEmpresaAsync(Guid empresaId, Guid usuarioId, CancellationToken cancelacion);

    /// <summary>Los usuarios con esos identificadores. Un identificador que no existe no aparece.</summary>
    Task<IReadOnlyDictionary<Guid, UsuarioResumen>> ObtenerAsync(IEnumerable<Guid> usuarioIds, CancellationToken cancelacion);
}

/// <summary>
/// Datos de la empresa que otro módulo necesita sin leer las tablas de CORE (DEC-125 punto 6): hoy, si sus precios llevan impuesto, que se
/// decide en la primera configuración.
/// </summary>
public interface IConfiguracionDeEmpresa
{
    /// <returns>Verdadero si la empresa captura sus precios con impuesto; falso si no; nulo si la empresa no existe.</returns>
    Task<bool?> PreciosConImpuestoAsync(Guid empresaId, CancellationToken cancelacion);
}

/// <summary>Un renglón de la bitácora de una entidad, tal como lo ve el módulo dueño de la entidad.</summary>
public sealed record RegistroDeHistorial(
    Guid Id,
    DateTimeOffset CreadoEn,
    Guid? UsuarioId,
    string Entidad,
    Guid EntidadId,
    string Accion,
    JsonElement? ValoresAnteriores,
    JsonElement? ValoresNuevos,
    Guid? AutorizacionId);

/// <summary>
/// Consulta de la bitácora para el módulo dueño de la entidad (por ejemplo, el historial de un concepto, FR-CAT-014). Solo lee las
/// entidades que se piden, de la empresa de la sesión, de lo más reciente a lo más antiguo.
/// </summary>
public interface IConsultaDeHistorial
{
    Task<(IReadOnlyList<RegistroDeHistorial> Registros, int Total)> ListarAsync(
        Guid empresaId, string entidad, Guid entidadId, DateTimeOffset? desde, DateTimeOffset? hasta, int saltar, int tomar, CancellationToken cancelacion);
}
