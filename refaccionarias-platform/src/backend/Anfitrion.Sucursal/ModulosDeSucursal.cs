using Plataforma.Compartido.Modulos;
using Plataforma.Core.Api;

namespace Plataforma.Anfitrion.Sucursal;

/// <summary>Módulos que el anfitrión de sucursal carga. Cada iteración que agrega un módulo lo agrega aquí.</summary>
public static class ModulosDeSucursal
{
    public static IReadOnlyList<IModulo> Todos { get; } = [new CoreModulo()];
}
