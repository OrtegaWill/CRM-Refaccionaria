using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Modulos;

namespace Plataforma.Pruebas.Integracion.Anfitrion;

/// <summary>Anfitrión de sucursal en memoria, con módulos de prueba opcionales.</summary>
internal sealed class FabricaAnfitrion : WebApplicationFactory<Program>
{
    private readonly IModulo[] _modulosExtra;

    public FabricaAnfitrion(params IModulo[] modulosExtra)
    {
        _modulosExtra = modulosExtra;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Pruebas");
        builder.ConfigureServices(servicios =>
        {
            foreach (var modulo in _modulosExtra)
            {
                servicios.AddSingleton(modulo);
            }
        });
    }
}
