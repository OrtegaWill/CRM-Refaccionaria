namespace Plataforma.Terceros.Contratos;

/// <summary>Un contacto de un tercero tal como lo ve otro módulo (SPEC-CRM-001 §6.1 punto 2). Sin teléfono ni correo: quien los necesite los lee en TER.</summary>
public sealed record ContactoResumen(Guid Id, Guid TerceroId, string Nombre, bool Activo);

/// <summary>Contactos para los módulos que enlazan uno (CRM). Un contacto de otra empresa no aparece, igual que uno inexistente.</summary>
public interface IContactos
{
    Task<IReadOnlyDictionary<Guid, ContactoResumen>> ObtenerAsync(Guid empresaId, IReadOnlyCollection<Guid> contactoIds, CancellationToken cancelacion);
}
