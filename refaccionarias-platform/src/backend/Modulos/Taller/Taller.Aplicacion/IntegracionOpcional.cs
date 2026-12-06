using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// Acceso a un contrato cuyo módulo puede faltar (arquitectura-modular §2 regla 3 y §6; columna «Si falta» de la matriz §4). <see cref="ObtenerAsync"/> devuelve
/// la implementación solo si el módulo está cargado y habilitado para la sesión; si no, devuelve nulo y quien llama sigue lo que dice la matriz (omite la función o
/// responde su error 422 propio), nunca un 500. Sin sesión (segundo plano) no se puede preguntar la habilitación por empresa: devuelve la implementación si está cargada.
/// Copia propia de TAL (SPEC-TAL-001 §6.1, T1-1), igual a la de VEN, caja, compras y automotriz.
/// </summary>
public interface IIntegracionOpcional<T>
    where T : class
{
    Task<T?> ObtenerAsync(CancellationToken cancelacion);
}

/// <inheritdoc />
public sealed class IntegracionOpcional<T>(string codigoModulo, IServiceProvider servicios, IModulosHabilitados habilitados, IContextoOperacion contexto) : IIntegracionOpcional<T>
    where T : class
{
    public async Task<T?> ObtenerAsync(CancellationToken cancelacion)
    {
        var implementacion = servicios.GetService<T>();
        if (implementacion is null)
        {
            return null;
        }

        var sesion = contexto.Sesion;
        if (sesion is null)
        {
            return implementacion;
        }

        return await habilitados.EstaHabilitadoAsync(codigoModulo, sesion, cancelacion) ? implementacion : null;
    }
}

public static class IntegracionOpcionalExtensiones
{
    /// <summary>Registra <see cref="IIntegracionOpcional{T}"/> para un contrato que implementa el módulo <paramref name="codigoModulo"/>.</summary>
    public static IServiceCollection AgregarIntegracionOpcional<T>(this IServiceCollection servicios, string codigoModulo)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(servicios);
        return servicios.AddScoped<IIntegracionOpcional<T>>(p =>
            new IntegracionOpcional<T>(codigoModulo, p, p.GetRequiredService<IModulosHabilitados>(), p.GetRequiredService<IContextoOperacion>()));
    }
}
