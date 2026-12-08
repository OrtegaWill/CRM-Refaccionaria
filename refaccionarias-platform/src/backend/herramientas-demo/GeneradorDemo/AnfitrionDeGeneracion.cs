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
        builder.ConfigureAppConfiguration(c =>
        {
            // R6, capa (b): ninguna fuente externa (appsettings*.json junto al ejecutable, variables de entorno con o sin DOTNET_ y ASPNETCORE_, línea de comandos)
            // puede cambiar lo que el servidor en proceso usa: solo vale lo que fija el generador. Las claves sensibles además se dejan vacías de forma explícita.
            c.Sources.Clear();
            c.AddInMemoryCollection(Fijas(cadena, migraciones));
        });
        builder.ConfigureLogging(l => l.ClearProviders());
        builder.ConfigureServices(servicios =>
        {
            servicios.RemoveAll<IReloj>();
            servicios.AddSingleton<IReloj>(reloj);
        });
    }

    /// <summary>La configuración completa del servidor en proceso: la cadena de la base DEMO, las tareas apagadas y vacías las claves de otras cuentas, enlace, llaves y terminal de desarrollo.</summary>
    internal static Dictionary<string, string?> Fijas(string cadena, string migraciones) =>
        new()
        {
            ["Plataforma:BaseDatos:CadenaConexionMigrar"] = string.Empty,
            ["Plataforma:BaseDatos:CadenaConexionOperar"] = string.Empty,
            ["Plataforma:Sincronizacion:Enlace:Url"] = string.Empty,
            ["Plataforma:Sincronizacion:Enlace:Codigo"] = string.Empty,
            ["Plataforma:Sincronizacion:ArchivoDeClaveDelEnlace"] = string.Empty,
            ["Plataforma:Secretos:ArchivoDeLlave"] = string.Empty,
            ["Plataforma:Dispositivo:Desarrollo:Token"] = string.Empty,
            ["Plataforma:Dispositivo:Desarrollo:SucursalId"] = string.Empty,
            ["Plataforma:Dispositivo:Desarrollo:DispositivoId"] = string.Empty,
            ["Plataforma:BaseDatos:CadenaConexion"] = cadena,
            ["Plataforma:Migraciones:Ruta"] = migraciones,
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "true",
            ["Plataforma:Ventas:TareasProgramadas"] = "false",
            ["Plataforma:Inventarios:TareasProgramadas"] = "false",
            ["Plataforma:Crm:TareasProgramadas"] = "false",
            ["Plataforma:Finanzas:TareasProgramadas"] = "false",
            ["Plataforma:Fiscal:TareasProgramadas"] = "false",
        };
}
