using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Plataforma.Compartido;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>
/// El servidor de sucursal real, en proceso (SPEC-DEMO-001 R2): <c>WebApplicationFactory&lt;Program&gt;</c> en entorno <c>Demo</c> (sin terminal de
/// desarrollo), con el reloj como único reemplazo. Las tareas periódicas se apagan por su propia configuración: no es un reemplazo, es operación
/// del servidor que no corresponde a una generación.
/// </summary>
public sealed class AnfitrionDeGeneracion(string cadena, string migraciones, RelojDeGeneracion reloj) : WebApplicationFactory<Program>
{
    public const string Entorno = "Demo";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Entorno);
        builder.UseContentRoot(AppContext.BaseDirectory);
        builder.ConfigureAppConfiguration(c => c.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Plataforma:BaseDatos:CadenaConexion"] = cadena,
            ["Plataforma:Migraciones:Ruta"] = migraciones,
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "true",
            ["Plataforma:Ventas:TareasProgramadas"] = "false",
            ["Plataforma:Inventarios:TareasProgramadas"] = "false",
            ["Plataforma:Crm:TareasProgramadas"] = "false",
            ["Plataforma:Finanzas:TareasProgramadas"] = "false",
            ["Plataforma:Fiscal:TareasProgramadas"] = "false",
        }));
        builder.ConfigureLogging(l => l.ClearProviders());
        builder.ConfigureServices(servicios =>
        {
            servicios.RemoveAll<IReloj>();
            servicios.AddSingleton<IReloj>(reloj);
        });
    }
}
