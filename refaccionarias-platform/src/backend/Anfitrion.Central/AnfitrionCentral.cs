using System.Text.Json;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MySqlConnector;
using Plataforma.Automotriz.Contratos;
using Plataforma.Caja.Contratos;
using Plataforma.Catalogo.Api;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Configuracion;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Migraciones;
using Plataforma.Compartido.Modulos;
using Plataforma.Compras.Contratos;
using Plataforma.Core.Api;
using Plataforma.Core.Api.Portal;
using Plataforma.Core.Contratos;
using Plataforma.Crm.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Fiscal.Contratos;
using Plataforma.Inventarios.Api;
using Plataforma.Inventarios.Contratos;
using Plataforma.Reportes.Contratos;
using Plataforma.Sincronizacion.Api;
using Plataforma.Sincronizacion.Contratos;
using Plataforma.Taller.Contratos;
using Plataforma.Terceros.Contratos;
using Plataforma.Ventas.Api;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Anfitrion.Central;

/// <summary>
/// Arranque del central (SPEC-SYN-002 §14; SC-034, T-a). Migra los mismos módulos del producto que la sucursal, con el mismo ejecutor, y
/// sirve solo la salud, las rutas del enlace (<c>/api/v1/syn/enlace/*</c>) y las de acceso del portal (<c>/api/v1/portal/*</c>, IT-586): ninguna ruta de operación ni de sesión de PC. Su canal es
/// propio y delgado: correlación, formato de error de <c>catalogo-api.md</c> §1, gzip en ambos sentidos y límite de cuerpo por ruta.
/// Solo existe simulado, en proceso y en la CI (DEC-138).
/// </summary>
public static class AnfitrionCentral
{
    public const string RutaDeSalud = "/api/v1/salud";

    /// <summary>Los módulos del producto: se migran todos, igual que en la sucursal (estrategia-migraciones §2, regla 4).</summary>
    public static IReadOnlyList<ModuloDeclaracion> DelProducto { get; } =
    [
        DeclaracionCore.Declaracion, DeclaracionSincronizacion.Declaracion, DeclaracionCatalogo.Declaracion, DeclaracionTerceros.Declaracion,
        DeclaracionInventarios.Declaracion, DeclaracionAutomotriz.Declaracion, DeclaracionVentas.Declaracion, DeclaracionCaja.Declaracion,
        DeclaracionFinanzas.Declaracion, DeclaracionCompras.Declaracion, DeclaracionReportes.Declaracion, DeclaracionCrm.Declaracion,
        DeclaracionFiscal.Declaracion, DeclaracionTaller.Declaracion,
    ];

    /// <summary>
    /// Módulos cuyos servicios carga el central completos: CORE (sucursales, permisos) y SYN (el enlace). CAT e INV se cargan además sin sus tareas de la
    /// sucursal (<see cref="Construir"/>; IT-524). Los demás llegan con la aplicación de eventos.
    /// </summary>
    public static IReadOnlyList<IModulo> Cargados { get; } = [new CoreModulo(), new SincronizacionModulo()];

    public static WebApplication Construir(WebApplicationBuilder constructor)
    {
        ArgumentNullException.ThrowIfNull(constructor);
        constructor.Logging.ClearProviders();
        constructor.Logging.AddJsonConsole(o => o.IncludeScopes = true);

        constructor.Services.TryAddSingleton<IReloj, RelojSistema>();
        constructor.Services.TryAddSingleton<IGeneradorIdentificador, GeneradorIdentificador>();
        constructor.Services.AgregarConexionDeOperacion();
        constructor.Services.AddRequestDecompression();
        constructor.Services.AddResponseCompression(o =>
        {
            o.EnableForHttps = true;
            o.Providers.Add<GzipCompressionProvider>();
        });
        constructor.Services.AddHostedService<MigracionesDelCentral>();
        foreach (var modulo in Cargados)
        {
            modulo.RegistrarServicios(constructor.Services, constructor.Configuration);
        }

        // CAT e INV (SPEC-SYN-002 §8.5 y §8.6; IT-524): versión de catálogo, línea base y aplicador de INV, después de CORE. Sin sus tareas en segundo plano.
        CatalogoModulo.RegistrarParaElCentral(constructor.Services);
        InventariosModulo.RegistrarParaElCentral(constructor.Services);
        VentasModulo.RegistrarParaElCentral(constructor.Services); // Sección de versión de las reglas de descuento (SPEC-SYN-002 §7.2; IT-527), después de CAT.

        // Aplicación de lo recibido de las sucursales (SPEC-SYN-002 §8.3; IT-419): solo en el central.
        SincronizacionModulo.AgregarAplicacionDelCentral(constructor.Services);

        // Portal central, orden 1 (SPEC-SYN-003 §8.1 a §8.4 y §8.6; IT-586): acceso con segundo factor y sesión por cookie. Solo aquí.
        RutasDelPortal.RegistrarServicios(constructor.Services, constructor.Configuration);

        var aplicacion = constructor.Build();
        aplicacion.UseMiddleware<CanalDelCentral>();
        aplicacion.UseRequestDecompression();
        aplicacion.UseResponseCompression();
        aplicacion.MapGet(RutaDeSalud, SaludAsync);
        RutasDelEnlace.Mapear(aplicacion.MapGroup(RutasDelEnlace.RutaBase));
        RutasDelPortal.Mapear(aplicacion.MapGroup(RutasDelPortal.RutaBase));
        return aplicacion;
    }

    private static async Task<IResult> SaludAsync(IConfiguration configuracion, CancellationToken cancelacion)
    {
        var baseDeDatos = "ok";
        try
        {
            await using var conexion = new MySqlConnection(CadenaConexionPlataforma.Normalizar(configuracion[ClavesConfiguracion.CadenaConexion] ?? string.Empty));
            await conexion.OpenAsync(cancelacion);
        }
        catch (Exception ex) when (ex is MySqlException or ArgumentException or InvalidOperationException)
        {
            baseDeDatos = "sin-conexion";
        }

        return Results.Json(new { estado = baseDeDatos == "ok" ? "ok" : "degradado", modo = "central", baseDeDatos }, statusCode: baseDeDatos == "ok" ? 200 : 503);
    }
}

/// <summary>
/// Canal del central: pone la correlación (<c>X-Correlacion</c>) en la respuesta y en la bitácora, y convierte cualquier excepción en el
/// error uniforme de <c>catalogo-api.md</c> §1 sin detalles internos.
/// </summary>
public sealed class CanalDelCentral(RequestDelegate siguiente, ILogger<CanalDelCentral> registro)
{
    private const string Encabezado = "X-Correlacion";

    public async Task InvokeAsync(HttpContext contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var correlacion = Guid.CreateVersion7().ToString();
        contexto.Response.Headers[Encabezado] = correlacion;
        contexto.RequestServices.GetRequiredService<IConexionOperacion>().Auditoria.Correlacion = correlacion;
        try
        {
            await siguiente(contexto);
        }
        catch (Exception ex) when (!contexto.Response.HasStarted && ex is not OperationCanceledException)
        {
            registro.LogError(ex, "Error no controlado en el central ({Correlacion})", correlacion);
            contexto.Response.Clear();
            contexto.Response.Headers[Encabezado] = correlacion;
            contexto.Response.StatusCode = StatusCodes.Status500InternalServerError;
            contexto.Response.ContentType = "application/json";
            await contexto.Response.WriteAsync(JsonSerializer.Serialize(new
            {
                tipo = "error-interno",
                codigo = "core.error_interno",
                mensaje = "Ocurrió un error interno; repórtelo con la correlación.",
                detalle = Array.Empty<object>(),
                correlacion,
            }));
        }
    }
}

/// <summary>
/// Aplica las migraciones de todos los módulos del producto antes de atender (las mismas que la sucursal, con el mismo número) y registra
/// los permisos que declaran. Con <c>Plataforma:Migraciones:EjecutarAlArrancar = false</c> solo verifica. Al conectar reintenta de forma acotada.
/// </summary>
public sealed class MigracionesDelCentral(IConfiguration configuracion, IReloj reloj, IHostEnvironment entorno, IServiceProvider servicios, ILogger<MigracionesDelCentral> registro)
    : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var cadena = configuracion[ClavesConfiguracion.CadenaConexion];
        var ruta = configuracion["Plataforma:Migraciones:Ruta"];
        if (string.IsNullOrWhiteSpace(cadena) || string.IsNullOrWhiteSpace(ruta))
        {
            throw new InvalidOperationException("Falta Plataforma:BaseDatos:CadenaConexion o Plataforma:Migraciones:Ruta.");
        }

        var ejecutor = new EjecutorMigraciones(cadena, Path.GetFullPath(ruta, entorno.ContentRootPath), reloj, new ReintentosDeConexion(5, ReintentosDeConexion.EsperaPorOmision));
        if (string.Equals(configuracion["Plataforma:Migraciones:EjecutarAlArrancar"], "false", StringComparison.OrdinalIgnoreCase))
        {
            await ejecutor.VerificarAsync(AnfitrionCentral.DelProducto, cancellationToken);
        }
        else
        {
            var aplicadas = await ejecutor.EjecutarAsync(AnfitrionCentral.DelProducto, cancellationToken);
            registro.LogInformation("Central: migraciones aplicadas: {Cantidad}", aplicadas.Count);
        }

        await using var alcance = servicios.CreateAsyncScope();
        if (alcance.ServiceProvider.GetService<IRegistroDePermisos>() is { } permisos)
        {
            _ = await permisos.RegistrarAsync(AnfitrionCentral.DelProducto, cancellationToken);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
