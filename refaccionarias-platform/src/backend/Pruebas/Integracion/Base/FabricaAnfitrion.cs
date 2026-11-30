using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Modulos;

namespace Plataforma.Pruebas.Integracion.Base;

/// <summary>Anfitrión de sucursal en memoria, con módulos de prueba opcionales.</summary>
public sealed class FabricaAnfitrion : WebApplicationFactory<Program>
{
    private readonly IModulo[] _modulosExtra;

    /// <summary>Todo lo que el anfitrión registra mientras corre.</summary>
    public ProveedorRegistroCapturado Registro { get; } = new();

    // Por omisión no toca ninguna base: las pruebas que la necesitan la configuran con ConConfiguracion.
    private IReadOnlyDictionary<string, string?> _configuracion = new Dictionary<string, string?>
    {
        ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
    };

    public FabricaAnfitrion(params IModulo[] modulosExtra)
    {
        _modulosExtra = modulosExtra;
    }

    public FabricaAnfitrion ConConfiguracion(IReadOnlyDictionary<string, string?> configuracion)
    {
        _configuracion = configuracion;
        return this;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Pruebas");
        builder.ConfigureAppConfiguration(c => c.AddInMemoryCollection(_configuracion));
        builder.ConfigureServices(servicios =>
        {
            servicios.AddSingleton<Microsoft.Extensions.Logging.ILoggerProvider>(Registro);
            foreach (var modulo in _modulosExtra)
            {
                servicios.AddSingleton(modulo);
            }
        });
    }
}
