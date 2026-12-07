using Plataforma.Compartido;

namespace Plataforma.Terceros.Contratos;

/// <summary>Los datos mínimos de un prospecto (SPEC-CRM-002 §6.1): nombre y al menos un medio de contacto, teléfono o correo.</summary>
public sealed record DatosMinimosDeProspecto(string? Nombre, string? Telefono, string? Correo);

/// <summary>
/// Resultado del alta de un prospecto: <c>EsDuplicado = false</c> es «Registrado» (se creó el tercero) y <c>true</c> es «Duplicado»
/// (BR-TER-001: ya existía un tercero con el mismo teléfono; <c>TerceroId</c> es ese y no se creó nada).
/// </summary>
public sealed record ResultadoDeProspecto(Guid TerceroId, bool EsDuplicado);

/// <summary>
/// Roles y alta de prospectos para CRM, que no toca las tablas de TER (SPEC-CRM-002 §5; BR-CRM-001). Todo corre en la transacción ambiente de quien
/// llama (si no hay una, abre la suya) y con su sesión: una empresa distinta a la de la sesión no tiene terceros (<c>core.no_existe</c>). El permiso lo
/// comprueba la ruta de quien llama; TER deja la bitácora y los eventos de lo que escribe.
/// </summary>
public interface IRolesDeTercero
{
    /// <summary>
    /// Registra un prospecto con el rol <c>prospecto</c>, o devuelve el tercero que ya tiene el mismo teléfono (solo dígitos; teléfono principal o alterno de un
    /// contacto activo) sin crear nada. Sin nombre, o sin teléfono ni correo, o con un teléfono sin dígitos: <c>core.datos_invalidos</c>.
    /// </summary>
    Task<Resultado<ResultadoDeProspecto>> RegistrarProspectoAsync(Guid empresaId, DatosMinimosDeProspecto datos, CancellationToken cancelacion);

    /// <summary>
    /// Agrega el rol <c>cliente</c> o <c>prospecto</c> y devuelve los roles que quedan. Idempotente: si ya lo tenía no cambia nada. Un tercero ajeno o
    /// inexistente: <c>core.no_existe</c>; otro rol: <c>ter.tercero.rol_no_valido</c>.
    /// </summary>
    Task<Resultado<IReadOnlyList<string>>> AgregarRolAsync(Guid empresaId, Guid terceroId, string? rol, CancellationToken cancelacion);

    /// <summary>Los roles del tercero; nulo si no existe o es de otra empresa.</summary>
    Task<IReadOnlyList<string>?> RolesAsync(Guid empresaId, Guid terceroId, CancellationToken cancelacion);
}
