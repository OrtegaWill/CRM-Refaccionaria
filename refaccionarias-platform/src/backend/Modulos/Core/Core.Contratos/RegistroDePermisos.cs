using Plataforma.Compartido.Modulos;

namespace Plataforma.Core.Contratos;

/// <summary>
/// Da de alta o actualiza en <c>core_permiso</c> los permisos que declaran los módulos (hueco 5 de SC-010). Nunca borra: un permiso
/// que un módulo ya no declara se queda. También concede los permisos nuevos a los roles semilla que la declaración nombra.
/// El anfitrión lo llama una vez al arrancar, después de las migraciones.
/// </summary>
public interface IRegistroDePermisos
{
    /// <returns>Cuántos permisos se dieron de alta o se actualizaron, y cuántas concesiones a roles semilla se agregaron.</returns>
    Task<(int Permisos, int Concesiones)> RegistrarAsync(IEnumerable<ModuloDeclaracion> modulos, CancellationToken cancelacion);
}
