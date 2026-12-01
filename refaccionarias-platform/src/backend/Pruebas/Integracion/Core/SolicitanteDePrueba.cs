using Plataforma.Core.Contratos;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// Quien pide, para las pruebas que llaman a los casos de uso sin pasar por una sesión: alguien con los tres permisos de
/// administración de CORE y sin tope, de modo que el control de escalada (DEC-091, punto 2) no estorba al armar un escenario.
/// Las pruebas del control usan solicitantes con menos permisos.
/// </summary>
internal static class SolicitanteDePrueba
{
    public static ConjuntoDePermisos Total { get; } = new(
        [
            new PermisoConcedido(PermisosDeCore.SucursalAdministrar, null),
            new PermisoConcedido(PermisosDeCore.UsuarioAdministrar, null),
            new PermisoConcedido(PermisosDeCore.RolAdministrar, null),
        ]);

    /// <summary>Quien además tiene, sin tope, los permisos dados (por ejemplo los de un módulo de prueba).</summary>
    public static ConjuntoDePermisos Con(IEnumerable<string> permisos) =>
        new([.. Total.Concedidos, .. permisos.Where(p => !Total.Tiene(p)).Distinct().Select(p => new PermisoConcedido(p, null))]);
}
