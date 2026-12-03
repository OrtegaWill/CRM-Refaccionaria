using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Plataforma.Caja.Api;
using Plataforma.Core.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>El arranque de POS exige el puerto de PC de SYN (IT-059, DEC-164). Sin base de datos.</summary>
public sealed class ArranqueDeCajaPruebas
{
    private static IHostedService Verificacion(IServiceCollection servicios)
    {
        var proveedor = servicios.BuildServiceProvider();
        var tipo = typeof(CajaModulo).Assembly.GetType("Plataforma.Caja.Api.VerificacionDeArranqueDeCaja", throwOnError: true)!;
        return (IHostedService)Activator.CreateInstance(tipo, proveedor.GetRequiredService<IServiceProviderIsService>())!;
    }

    [Fact(Timeout = 30_000)]
    public async Task AC_IT059_sin_la_implementacion_del_puerto_el_arranque_falla_con_mensaje_claro()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Verificacion(new ServiceCollection()).StartAsync(CancellationToken.None));
        Assert.Contains("IDispositivoDeLaSucursal", error.Message, StringComparison.Ordinal);
        Assert.Contains("SYN", error.Message, StringComparison.Ordinal);
    }

    [Fact(Timeout = 30_000)]
    public async Task AC_IT059_con_la_implementacion_del_puerto_el_arranque_pasa()
    {
        var servicios = new ServiceCollection();
        _ = servicios.AddSingleton<IDispositivoDeLaSucursal>(_ => null!);
        await Verificacion(servicios).StartAsync(CancellationToken.None);
    }
}
