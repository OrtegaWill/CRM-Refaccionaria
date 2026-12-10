using Plataforma.Core.Contratos;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>
/// Los instantes de un filtro por día completo en la zona de la sucursal, los dos días incluidos (IT-501, IT-505): desde el inicio de <c>desde</c> y antes del fin de <c>hasta</c>.
/// </summary>
internal static class DiasCompletos
{
    // Fuera de este rango el cálculo del día se sale del calendario; ningún documento cae ahí.
    private static readonly DateOnly PrimerDia = new(1000, 1, 2);
    private static readonly DateOnly UltimoDia = new(9998, 12, 31);

    public static async Task<(DateTimeOffset? Inicio, DateTimeOffset? FinExcluido)> ResolverAsync(
        IPeriodosDeReporte periodos, Guid empresaId, Guid sucursalId, DateOnly? desde, DateOnly? hasta, CancellationToken cancelacion)
    {
        async Task<PeriodoDeReporte> DiaAsync(DateOnly dia)
        {
            var acotado = dia < PrimerDia ? PrimerDia : dia > UltimoDia ? UltimoDia : dia;
            return await periodos.ResolverAsync(empresaId, sucursalId, acotado, acotado, cancelacion);
        }

        return (desde is { } d ? (await DiaAsync(d)).Inicio : null, hasta is { } h ? (await DiaAsync(h)).FinExcluido : null);
    }
}
