using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Aplicacion.Transversales;

/// <summary>
/// Reúne lo que los módulos habilitados declaran para CORE sin que CORE los conozca (IT-062): los tipos de motivo y los validadores de las
/// referencias de los parámetros. Busca, en el ensamblado de cada módulo, las clases que implementan los contratos de CORE.
/// </summary>
public sealed class ExtensionesDeModulos(IEnumerable<IModulo> modulos, IServiceProvider proveedor)
{
    private static IEnumerable<Type> TiposDe<T>(IEnumerable<IModulo> modulos) =>
        modulos.Select(m => m.GetType().Assembly).Distinct().SelectMany(a => a.GetTypes())
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(T).IsAssignableFrom(t)).OrderBy(t => t.FullName, StringComparer.Ordinal);

    /// <summary>Los tipos de motivo declarados, sin repetir clave, ordenados por nombre.</summary>
    public IReadOnlyList<TipoDeMotivoDeclarado> TiposDeMotivo() =>
        [.. TiposDe<IDeclaraTiposDeMotivo>(modulos)
            .SelectMany(t => ((IDeclaraTiposDeMotivo)ActivatorUtilities.CreateInstance(proveedor, t)).Tipos)
            .GroupBy(x => x.Clave, StringComparer.Ordinal).Select(g => g.First()).OrderBy(x => x.Nombre, StringComparer.CurrentCulture)];

    /// <summary>El validador que declara esa clave de referencia, o nulo si ningún módulo habilitado la declara.</summary>
    public IReferenciaDeParametro? Referencia(string clave) =>
        TiposDe<IReferenciaDeParametro>(modulos).Select(t => (IReferenciaDeParametro)ActivatorUtilities.CreateInstance(proveedor, t))
            .FirstOrDefault(r => string.Equals(r.Clave, clave, StringComparison.Ordinal));
}
