using Plataforma.Compartido;

namespace Plataforma.Core.Contratos;

/// <summary>Severidades de un aviso (SPEC-CORE-003 §4). La crítica no se oculta con «leer todos».</summary>
public static class SeveridadDeAviso
{
    public const string Info = "info";
    public const string Atencion = "atencion";
    public const string Critica = "critica";
}

/// <summary>Tipo y versión del evento que se publica al guardar un aviso (SPEC-CORE-003 §6, punto 1).</summary>
public static class EventosDeAvisos
{
    public const string Publicado = "core.aviso.publicado";
    public const int VersionPublicado = 1;
}

/// <summary>
/// Un aviso para la bandeja (SPEC-CORE-003 §5; SC-035, T-02). Empresa y sucursal llegan como datos porque también publica una tarea sin sesión.
/// Exactamente uno de <paramref name="UsuarioId"/> y <paramref name="RolId"/>: el rol es el id de <c>core_rol</c>, no su nombre.
/// El módulo que avisa redacta el texto y no incluye costos, márgenes ni datos fiscales o personales completos (BR-CORE-003).
/// </summary>
/// <param name="EmpresaId">Empresa del aviso; el módulo que llama la toma de su sesión o de su tarea.</param>
/// <param name="SucursalId">Sucursal donde se ve el aviso.</param>
/// <param name="UsuarioId">Destinatario, si va a una persona.</param>
/// <param name="RolId">Rol destinatario (id de <c>core_rol</c>), si va a un rol.</param>
/// <param name="EnlaceTipo">Opcional, junto con <paramref name="EnlaceId"/>: lo que el módulo de origen sabe abrir.</param>
/// <param name="EnlaceId">Identificador del enlace.</param>
/// <param name="Tipo">Código del módulo y asunto, por ejemplo <c>crm.tarea.vencida</c>. CORE lo trata como opaco, salvo su primer segmento: el módulo emisor (DEC-204).</param>
/// <param name="Titulo">Hasta 120 caracteres.</param>
/// <param name="Mensaje">Hasta 500 caracteres.</param>
/// <param name="Severidad"><see cref="SeveridadDeAviso"/>; nulo equivale a <c>info</c>.</param>
/// <param name="ClaveUnica">Hasta 160 caracteres; única por empresa. Publicar otra vez con la misma clave es un éxito sin efecto.</param>
/// <param name="VenceEn">Nulo: no caduca.</param>
public sealed record PublicarAviso(
    Guid EmpresaId,
    Guid SucursalId,
    string Tipo,
    string Titulo,
    string Mensaje,
    Guid? UsuarioId,
    Guid? RolId,
    string? Severidad = null,
    string? EnlaceTipo = null,
    Guid? EnlaceId = null,
    string? ClaveUnica = null,
    DateTimeOffset? VenceEn = null);

/// <summary>
/// Publica avisos en la bandeja de CORE. Es el único camino: no hay ruta pública para publicar. Inserta en la transacción ambiente del que llama, como
/// <see cref="IBitacora"/> (SC-035, T-03 a): sin una transacción en curso falla sin escribir. Desde una tarea programada, quien llama abre su propia
/// transacción por aviso y se apoya en la clave única.
/// </summary>
public interface IAvisos
{
    /// <returns>
    /// Correcto cuando el aviso se guardó, ya existía con la misma clave única en la empresa, o el módulo emisor está deshabilitado (DEC-204): en esos dos
    /// últimos casos no se escribe nada ni se publica evento. <c>core.datos_invalidos</c> si falta o sobra el destino, o el texto o la severidad no valen;
    /// son errores del módulo emisor y no deben capturarse sin más.
    /// </returns>
    Task<Resultado> PublicarAsync(PublicarAviso aviso, CancellationToken cancelacion);
}
