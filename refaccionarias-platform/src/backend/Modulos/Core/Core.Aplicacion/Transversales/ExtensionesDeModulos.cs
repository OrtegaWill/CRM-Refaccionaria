using Plataforma.Core.Contratos;

namespace Plataforma.Core.Aplicacion.Transversales;

/// <summary>
/// Reúne lo que los módulos habilitados declaran para CORE sin que CORE los conozca (IT-062): los tipos de motivo y los validadores de las
/// referencias de los parámetros. Cada módulo los registra en su <c>RegistrarServicios</c>; un módulo deshabilitado no los registra.
/// </summary>
public sealed class ExtensionesDeModulos(IEnumerable<IDeclaraTiposDeMotivo> declaraciones, IEnumerable<IReferenciaDeParametro> referencias)
{
    /// <summary>Los tipos de motivo declarados, sin repetir clave, ordenados por nombre.</summary>
    public IReadOnlyList<TipoDeMotivoDeclarado> TiposDeMotivo() =>
        [.. declaraciones.SelectMany(d => d.Tipos)
            .GroupBy(x => x.Clave, StringComparer.Ordinal).Select(g => g.First()).OrderBy(x => x.Nombre, StringComparer.CurrentCulture)];

    /// <summary>El validador que declara esa clave de referencia, o nulo si ningún módulo habilitado la declara.</summary>
    public IReferenciaDeParametro? Referencia(string clave) =>
        referencias.FirstOrDefault(r => string.Equals(r.Clave, clave, StringComparison.Ordinal));
}
