using Plataforma.Core.Contratos;

namespace Plataforma.Core.Aplicacion;

/// <summary>
/// Los permisos de administración que declaran los módulos y exigen una asignación con alcance de toda la empresa (DEC-099,
/// punto 8). CORE no conoce los códigos de otros módulos: los recibe de sus declaraciones.
/// </summary>
public sealed class PermisosDeAdministracionDeclarados(IEnumerable<string> codigos) : IPermisosDeAdministracion
{
    private readonly HashSet<string> _codigos = new(codigos, StringComparer.Ordinal);

    public bool ExigeAlcanceDeEmpresa(string permiso) => _codigos.Contains(permiso) || PermisosDeCore.ExigeAlcanceDeEmpresa(permiso);
}
