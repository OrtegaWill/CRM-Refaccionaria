using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MySqlConnector;
using Plataforma.Anfitrion.Sucursal;
using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Compartido.Configuracion;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Dominio;
using Plataforma.Herramientas.PreparadorDemo.Preparacion;

namespace Plataforma.Herramientas.PreparadorDemo;

/// <summary>
/// Preparador de la demostración (SPEC-DEMO-001 §6.4, IT-445 fase B). <c>preparar --manifiesto &lt;archivo&gt;</c> con la configuración del servicio
/// instalado (variables de entorno de <c>servidor.env</c>): se niega ante lo que no es DEMO, asigna a cada usuario activo del manifiesto una contraseña
/// temporal con el caso de uso real <c>RestablecerContrasena</c> (en proceso, sin ruta HTTP; cambio obligatorio al entrar, DEMO-D4) e imprime la tabla
/// una sola vez, solo en la salida estándar. Nada se escribe en archivos ni en el registro. Repetirlo es seguro: emite temporales nuevas y las anteriores dejan de servir.
/// No genera el código de la PC: lo emite el instalador con <c>codigo-primera-pc</c> (§7.1 punto 4).
/// </summary>
public static class Preparador
{
    public const int Correcto = 0;
    public const int UsoIncorrecto = 2;
    public const int Proteccion = 3;
    public const int FallaDelCasoDeUso = 4;

    public const string Encabezado = "usuario · rol · contraseña temporal · vence";
    private const string Uso = "Uso: preparar --manifiesto <archivo>. La configuración (cadena de la base demo_) solo por el entorno del servicio instalado.";

    /// <summary>Claves fijas, como las del generador (<c>AnfitrionDeGeneracion.Fijas</c>): vacías las cuentas, enlaces, llaves y terminal de desarrollo que el preparador no usa.</summary>
    public static readonly IReadOnlyDictionary<string, string?> Fijas = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
    {
        ["Plataforma:BaseDatos:CadenaConexionMigrar"] = string.Empty,
        ["Plataforma:BaseDatos:CadenaConexionOperar"] = string.Empty,
        ["Plataforma:Sincronizacion:Enlace:Url"] = string.Empty,
        ["Plataforma:Sincronizacion:Enlace:Codigo"] = string.Empty,
        ["Plataforma:Sincronizacion:ArchivoDeClaveDelEnlace"] = string.Empty,
        ["Plataforma:Dispositivo:Desarrollo:Token"] = string.Empty,
        ["Plataforma:Dispositivo:Desarrollo:SucursalId"] = string.Empty,
        ["Plataforma:Dispositivo:Desarrollo:DispositivoId"] = string.Empty,
        ["Plataforma:Fiscal:CatalogosZip"] = string.Empty,
        ["Plataforma:Fiscal:CfdiExpress:Activo"] = "false",
        ["Logging:LogLevel:Default"] = "Warning",
        // La salida estándar es solo para la tabla: cualquier registro del anfitrión va a la de errores.
        ["Logging:Console:LogToStandardErrorThreshold"] = "Trace",
    };

    /// <summary>
    /// R6, capa (b), como el generador: se quitan todas las fuentes (appsettings*.json, entorno con o sin prefijos, línea de comandos) y solo quedan
    /// las variables permitidas del servicio (<see cref="GuardaDeEntorno.Permitidas"/>) y las claves <see cref="Fijas"/>.
    /// </summary>
    public static void Configurar(IConfigurationBuilder configuracion, IReadOnlyDictionary<string, string?> entorno)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        ArgumentNullException.ThrowIfNull(entorno);
        var valores = new Dictionary<string, string?>(Fijas, StringComparer.OrdinalIgnoreCase);
        foreach (var nombre in GuardaDeEntorno.Permitidas)
        {
            if (entorno.TryGetValue(nombre, out var valor) && valor is not null)
            {
                valores[nombre.Replace("__", ":", StringComparison.Ordinal)] = valor;
            }
        }

        configuracion.Sources.Clear();
        configuracion.AddInMemoryCollection(valores);
    }

    public static async Task<int> EjecutarAsync(string[] args, TextWriter salida, TextWriter errores, CancellationToken cancelacion = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(salida);
        ArgumentNullException.ThrowIfNull(errores);
        if (args is not ["preparar", "--manifiesto", { Length: > 0 } archivo])
        {
            await errores.WriteLineAsync(Uso);
            return UsoIncorrecto;
        }

        // R6: antes de leer nada más. Una variable Plataforma__* que el instalador no escribe (cadena de migrar, enlace, terminal de desarrollo…)
        // cambiaría el anfitrión en proceso; las permitidas son exactamente las de servidor.env.
        var ajenas = GuardaDeEntorno.VariablesAjenas(GuardaDeEntorno.EntornoDelProceso());
        if (ajenas.Count > 0)
        {
            await errores.WriteLineAsync("Hay variables de entorno de la plataforma que el instalador no escribe (" + string.Join(", ", ajenas) + "): el preparador se niega y no cambia nada (R6).");
            return Proteccion;
        }

        var (manifiesto, errorDeManifiesto) = ManifiestoDeLaDemo.Leer(archivo);
        if (manifiesto is null)
        {
            await errores.WriteLineAsync(errorDeManifiesto);
            return UsoIncorrecto;
        }

        // Sin argumentos; la configuración, solo la del servicio (las variables permitidas) más las claves fijas.
        var constructor = WebApplication.CreateBuilder();
        Configurar(constructor.Configuration, GuardaDeEntorno.EntornoDelProceso());

        var cadena = constructor.Configuration[ClavesConfiguracion.CadenaConexion];
        if (GuardaDeEntorno.BaseDemo(cadena) is not { } baseDemo)
        {
            await errores.WriteLineAsync($"La base configurada no empieza con «{GuardaDeEntorno.PrefijoDeBase}»: el preparador se niega y no cambia nada (R6).");
            return Proteccion;
        }

        try
        {
            var (usuarios, discrepancia) = await BaseDeLaDemo.CotejarAsync(cadena!, manifiesto, cancelacion);
            if (usuarios is null)
            {
                await errores.WriteLineAsync($"El manifiesto no coincide con la base «{baseDemo}»: {discrepancia} El preparador se niega y no cambia nada.");
                return Proteccion;
            }

            await using var anfitrion = AnfitrionSucursal.Construir(constructor, ModulosDeSucursal.Todos);
            foreach (var verificador in anfitrion.Services.GetServices<IHostedService>().OfType<VerificadorArranque>())
            {
                await verificador.StartAsync(cancelacion);
            }

            // Las temporales solo viven en memoria hasta imprimirlas; si un usuario falla no se imprime ninguna (se repite el preparador).
            var filas = new List<string>(usuarios.Count);
            await using var alcance = anfitrion.Services.CreateAsyncScope();
            var restablecer = alcance.ServiceProvider.GetRequiredService<RestablecerContrasena>();
            foreach (var usuario in usuarios)
            {
                var emitida = await restablecer.EjecutarAsync(usuario.OrganizacionId, usuario.EmpresaId, usuario.UsuarioId, OrigenDelCambio.Anonimo, cancelacion);
                if (!emitida.EsCorrecto)
                {
                    await errores.WriteLineAsync($"No se pudo asignar la contraseña de {usuario.Usuario.NombreAcceso} ({emitida.Error!.Codigo}). Repita el preparador; no se mostró ninguna contraseña.");
                    return FallaDelCasoDeUso;
                }

                var vence = emitida.Valor.VenceEn.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
                filas.Add($"{usuario.Usuario.NombreAcceso} · {usuario.Usuario.Rol} · {emitida.Valor.ContrasenaTemporal} · {vence}");
            }

            await salida.WriteLineAsync(Encabezado);
            foreach (var fila in filas)
            {
                await salida.WriteLineAsync(fila);
            }

            await salida.FlushAsync(cancelacion);
            return Correcto;
        }
        catch (MySqlException ex) when (ex.ErrorCode is MySqlErrorCode.NoSuchTable or MySqlErrorCode.UnknownDatabase)
        {
            await errores.WriteLineAsync($"La base «{baseDemo}» no tiene el esquema de la plataforma o no existe: el preparador se niega y no cambia nada.");
            return Proteccion;
        }
        catch (ArranqueInvalidoException ex)
        {
            await errores.WriteLineAsync("El servidor no está bien configurado: " + string.Join(" | ", ex.Problemas));
            return FallaDelCasoDeUso;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Solo el tipo: ni el mensaje ni la traza (podrían llevar la cadena de conexión).
            await errores.WriteLineAsync($"Falla inesperada del preparador ({ex.GetType().Name}); no se mostró ninguna contraseña.");
            return FallaDelCasoDeUso;
        }
    }
}
