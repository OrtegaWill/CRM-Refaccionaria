using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MySqlConnector;
using Plataforma.Automotriz.Contratos;
using Plataforma.Caja.Api;
using Plataforma.Caja.Contratos;
using Plataforma.Catalogo.Api;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Configuracion;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Migraciones;
using Plataforma.Compartido.Modulos;
using Plataforma.Compras.Api;
using Plataforma.Compras.Contratos;
using Plataforma.Core.Api;
using Plataforma.Core.Api.Emergencia;
using Plataforma.Core.Api.Portal;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Crm.Api;
using Plataforma.Crm.Contratos;
using Plataforma.Finanzas.Api;
using Plataforma.Finanzas.Contratos;
using Plataforma.Fiscal.Api;
using Plataforma.Fiscal.Contratos;
using Plataforma.Inventarios.Api;
using Plataforma.Inventarios.Contratos;
using Plataforma.Reportes.Contratos;
using Plataforma.Sincronizacion.Api;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Contratos;
using Plataforma.Taller.Api;
using Plataforma.Taller.Contratos;
using Plataforma.Terceros.Api;
using Plataforma.Terceros.Contratos;
using Plataforma.Ventas.Api;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Anfitrion.Central;

/// <summary>
/// Arranque del central (SPEC-SYN-002 §14; SC-034, T-a). Migra los mismos módulos del producto que la sucursal, con el mismo ejecutor, y
/// sirve solo la salud, las rutas del enlace (<c>/api/v1/syn/enlace/*</c>) y las de acceso del portal (<c>/api/v1/portal/*</c>, IT-586), las de la sesión de emergencia de las PCs (<c>/api/v1/syn/emergencia/sesion*</c>, IT-650), más los archivos del portal si su carpeta existe (IT-646): ninguna ruta de operación ni de sesión de PC. Su canal es
/// propio y delgado: correlación, formato de error de <c>catalogo-api.md</c> §1, gzip en ambos sentidos y límite de cuerpo por ruta.
/// Solo existe simulado, en proceso y en la CI (DEC-138).
/// </summary>
public static class AnfitrionCentral
{
    public const string RutaDeSalud = "/api/v1/salud";

    /// <summary>
    /// Direcciones o redes (CIDR) de los proxies inversos de confianza (SPEC-SYN-003 §8.7: el proxy termina TLS; IT-606). Solo de ellos se cree
    /// <c>X-Forwarded-For</c> y <c>X-Forwarded-Proto</c>; sin ninguna, no se cree ningún encabezado y el origen es la conexión.
    /// </summary>
    public const string SeccionProxiesDeConfianza = "Plataforma:Central:ProxiesDeConfianza";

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
        // SPEC-SYN-002 §14: en las peticiones solo se admite gzip (IT-1259).
        constructor.Services.AddRequestDecompression(o =>
        {
            _ = o.DecompressionProviders.Remove("br");
            _ = o.DecompressionProviders.Remove("deflate");
        });
        constructor.Services.AddResponseCompression(o =>
        {
            o.EnableForHttps = true;
            o.Providers.Add<GzipCompressionProvider>();
        });
        constructor.Services.AddHostedService<MigracionesDelCentral>();
        CabecerasDeSeguridadDelCentral.Configurar(constructor);
        var proxies = ProxiesDeConfianza(constructor.Configuration);
        foreach (var modulo in Cargados)
        {
            modulo.RegistrarServicios(constructor.Services, constructor.Configuration);
        }

        // Permisos que exigen alcance de toda la empresa (DEC-099): los de todos los módulos del producto. CORE los toma de los IModulo registrados, y el
        // central no registra los módulos como IModulo: sin esto, una asignación de sucursal daría desde el portal los de SYN (IT-614).
        constructor.Services.AddSingleton<IPermisosDeAdministracion>(new PermisosDeAdministracionDeclarados(
            DelProducto.SelectMany(d => d.Permisos).Where(p => p.ExigeAlcanceDeEmpresa).Select(p => p.Codigo)));

        // CAT e INV (SPEC-SYN-002 §8.5 y §8.6; IT-524): versión de catálogo, línea base y aplicador de INV, después de CORE. Sin sus tareas en segundo plano.
        CatalogoModulo.RegistrarParaElCentral(constructor.Services);
        InventariosModulo.RegistrarParaElCentral(constructor.Services);
        constructor.Services.AddScoped<Plataforma.Inventarios.Aplicacion.ExistenciaDelPortal>(); // Solo el central (IT-741).
        VentasModulo.RegistrarParaElCentral(constructor.Services); // Sección de versión de las reglas de descuento (SPEC-SYN-002 §7.2; IT-527), después de CAT.
        CajaModulo.RegistrarParaElCentral(constructor.Services); // Aplicador de pos.* (SPEC-SYN-002 §8.3; IT-653).
        TercerosModulo.RegistrarParaElCentral(constructor.Services); // Aplicador de ter.* y línea base de TER (SPEC-SYN-002 §8.3 y §8.6; IT-657).
        FinanzasModulo.RegistrarParaElCentral(constructor.Services); // Aplicador de fin.* (SPEC-SYN-002 §8.3; IT-658).
        ComprasModulo.RegistrarParaElCentral(constructor.Services); // Aplicador de com.* (SPEC-SYN-002 §8.3; IT-659).
        TallerModulo.RegistrarParaElCentral(constructor.Services); // Aplicador de tal.* (SPEC-SYN-002 §8.3; IT-661).
        FiscalModulo.RegistrarParaElCentral(constructor.Services); // Aplicador de fis.comprobante.* (SPEC-SYN-002 §8.3; IT-664): copia, nunca encola ni timbra.
        CrmModulo.RegistrarParaElCentral(constructor.Services); // Aplicador de crm.* (SPEC-SYN-002 §8.3; IT-753).
        constructor.Services.AddSingleton<IIdentificadoresGenericos, Plataforma.Fiscal.Aplicacion.IdentificadoresGenericosDeFiscal>(); // RFC genéricos para el aplicador de TER (IT-657).

        // Aplicación de lo recibido de las sucursales (SPEC-SYN-002 §8.3; IT-419): solo en el central.
        SincronizacionModulo.AgregarAplicacionDelCentral(constructor.Services);

        // Estado de las sucursales en el portal (SPEC-SYN-003 §7.5; IT-623, D5): solo en el central, por eso no va en SincronizacionModulo.
        constructor.Services.AddOptions<OpcionesDeMonitoreo>().Bind(constructor.Configuration.GetSection(OpcionesDeMonitoreo.Seccion));
        constructor.Services.AddScoped<ConsultarEstadoDeSucursales>();

        // Portal central, orden 1 (SPEC-SYN-003 §8.1 a §8.4 y §8.6; IT-586): acceso con segundo factor y sesión por cookie. Solo aquí.
        RutasDelPortal.RegistrarServicios(constructor.Services, constructor.Configuration);

        var aplicacion = constructor.Build();
        if (proxies is not null)
        {
            // Primero, para que el origen de los límites del portal y de la bitácora ya sea el del cliente detrás del proxy.
            aplicacion.UseForwardedHeaders(proxies);
        }

        CabecerasDeSeguridadDelCentral.Usar(aplicacion);
        aplicacion.UseMiddleware<CanalDelCentral>();
        aplicacion.UseRequestDecompression();
        aplicacion.UseResponseCompression();

        // Archivos del portal (SPEC-SYN-003 §8.7; IT-646): solo si su carpeta existe; navegación al índice y encabezados estrictos fuera de /api.
        ArchivosDelPortal.Usar(aplicacion);
        aplicacion.MapGet(RutaDeSalud, SaludAsync);
        RutasDelEnlace.Mapear(aplicacion.MapGroup(RutasDelEnlace.RutaBase));
        var portal = aplicacion.MapGroup(RutasDelPortal.RutaBase);
        RutasDelPortal.Mapear(portal);

        // Rutas del portal de los demás módulos (IT-614, D2): el filtro de sesión del portal de CORE se aplica aquí, al grupo de cada módulo.
        RutasDelPortalDeSincronizacion.Mapear(portal.MapGroup(string.Empty).ConSesionDePortal());
        RutasDeCredencialDeEmergenciaDelPortal.Mapear(portal.MapGroup(string.Empty).ConSesionDePortal());
        RutasDeAltasUrgentesDelPortal.Mapear(portal.MapGroup(string.Empty).ConSesionDePortal());
        RutasDeLecturasDePreciosDelPortal.Mapear(portal.MapGroup(string.Empty).ConSesionDePortal());
        RutasDeExistenciaDelPortal.Mapear(portal.MapGroup(string.Empty).ConSesionDePortal()); // Existencia en red (SPEC-SYN-003 §6 y §7.4; IT-741).
        RutasDePoliticasDelPortal.Mapear(portal.MapGroup(string.Empty).ConSesionDePortal());

        // Sesión de emergencia de las PCs (SPEC-SYN-005 §5; IT-650): sin sesión, solo aquí. SYN emite el desafío y CORE abre la sesión con la credencial central.
        var emergencia = aplicacion.MapGroup(RutasDeEmergenciaCentral.RutaBase);
        RutasDeEmergenciaCentral.Mapear(emergencia);
        RutasDeSesionDeEmergencia.Mapear(emergencia);
        return aplicacion;
    }

    /// <summary>
    /// Opciones de encabezados reenviados con solo los proxies configurados, o <see langword="null"/> si no hay ninguno. Con las listas vacías el middleware
    /// de ASP.NET Core confía en cualquiera, y por omisión confía en la dirección local: por eso se vacían y, sin proxies, no se instala.
    /// </summary>
    internal static ForwardedHeadersOptions? ProxiesDeConfianza(IConfiguration configuracion)
    {
        var entradas = configuracion.GetSection(SeccionProxiesDeConfianza).GetChildren().Select(h => h.Value).Append(configuracion[SeccionProxiesDeConfianza])
            .SelectMany(v => (v ?? string.Empty).Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .ToList();
        if (entradas.Count == 0)
        {
            return null;
        }

        var opciones = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto, ForwardLimit = 1 };
        opciones.KnownProxies.Clear();
        opciones.KnownIPNetworks.Clear();
        foreach (var entrada in entradas)
        {
            if (entrada.Contains('/', StringComparison.Ordinal) && System.Net.IPNetwork.TryParse(entrada, out var red))
            {
                opciones.KnownIPNetworks.Add(red);
            }
            else if (IPAddress.TryParse(entrada, out var direccion))
            {
                opciones.KnownProxies.Add(direccion);
            }
            else
            {
                throw new InvalidOperationException("Dirección de proxy no válida en " + SeccionProxiesDeConfianza + ".");
            }
        }

        return opciones;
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
    /// <summary>
    /// Las declaraciones de tablas de todos los módulos del producto, para conceder privilegios a la cuenta de la aplicación (SPEC-INS-002 §3). Copia de
    /// <c>CuentasDeBaseDeDatos.Declaraciones</c> de la sucursal, que el central no referencia; una prueba vigila que no diverjan (IT-713, criterio 5).
    /// </summary>
    public static IReadOnlyList<DeclaracionDeTablas> Tablas { get; } =
    [
        TablasDeCore.Declaracion, TablasDeSincronizacion.Declaracion, TablasDeCatalogo.Declaracion, TablasDeTerceros.Declaracion, TablasDeInventarios.Declaracion,
        TablasDeAutomotriz.Declaracion, TablasDeVentas.Declaracion, TablasDeCaja.Declaracion, TablasDeFinanzas.Declaracion, TablasDeCompras.Declaracion, TablasDeReportes.Declaracion, TablasDeCrm.Declaracion, TablasFiscales.Declaracion, TablasDeTaller.Declaracion,
    ];

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var cadena = configuracion[ClavesConfiguracion.CadenaConexion];
        var ruta = configuracion["Plataforma:Migraciones:Ruta"];
        if (string.IsNullOrWhiteSpace(cadena) || string.IsNullOrWhiteSpace(ruta))
        {
            throw new InvalidOperationException("Falta Plataforma:BaseDatos:CadenaConexion o Plataforma:Migraciones:Ruta.");
        }

        // Dos cuentas (SPEC-INS-002 §3): migrar con la de migrar si hay una; con una sola cadena todo sigue como antes.
        var cadenaMigrar = configuracion[ComandosDelCentral.CadenaMigrar];
        var conDosCuentas = !string.IsNullOrWhiteSpace(cadenaMigrar);
        var reintentos = new ReintentosDeConexion(5, ReintentosDeConexion.EsperaPorOmision);
        var ejecutor = new EjecutorMigraciones(conDosCuentas ? cadenaMigrar! : cadena, Path.GetFullPath(ruta, entorno.ContentRootPath), reloj, reintentos, modoCentral: true);
        if (string.Equals(configuracion["Plataforma:Migraciones:EjecutarAlArrancar"], "false", StringComparison.OrdinalIgnoreCase))
        {
            await ejecutor.VerificarAsync(AnfitrionCentral.DelProducto, cancellationToken);
        }
        else
        {
            var aplicadas = await ejecutor.EjecutarAsync(AnfitrionCentral.DelProducto, cancellationToken);
            registro.LogInformation("Central: migraciones aplicadas: {Cantidad}", aplicadas.Count);
            if (conDosCuentas)
            {
                await ConcederPrivilegiosAsync(cadenaMigrar!, cadena, reintentos, cancellationToken);
            }
        }

        await using var alcance = servicios.CreateAsyncScope();
        if (alcance.ServiceProvider.GetService<IRegistroDePermisos>() is { } permisos)
        {
            _ = await permisos.RegistrarAsync(AnfitrionCentral.DelProducto, cancellationToken);
        }
    }

    /// <summary>
    /// Concede a la cuenta de la aplicación sus privilegios tabla por tabla, ya terminada la migración. La cuenta es la de <c>CadenaConexionOperar</c> (la
    /// pone el comando <c>migrar</c>) o, si no está, la principal. Los mensajes nunca llevan cadenas de conexión.
    /// </summary>
    private async Task ConcederPrivilegiosAsync(string cadenaMigrar, string cadenaPrincipal, ReintentosDeConexion reintentos, CancellationToken cancelacion)
    {
        var cadenaOperar = configuracion[ComandosDelCentral.CadenaOperar] is { Length: > 0 } o ? o : cadenaPrincipal;
        var baseDatos = new MySqlConnectionStringBuilder(cadenaMigrar).Database;
        try
        {
            // La cuenta de la aplicación entra sin base: aún puede no tener privilegio alguno sobre ella.
            var sinBase = new MySqlConnectionStringBuilder(CadenaConexionPlataforma.Normalizar(cadenaOperar)) { Database = string.Empty }.ConnectionString;
            await using var comoOperar = await reintentos.AbrirAsync(sinBase, cancelacion);
            await using var comoMigrar = await reintentos.AbrirAsync(CadenaConexionPlataforma.Normalizar(cadenaMigrar), cancelacion);
            var resumen = await ConcesionDePrivilegios.ConcederAsync(
                comoMigrar, comoOperar, baseDatos, Tablas, AnfitrionCentral.DelProducto.Select(d => d.Codigo), cancelacion);
            registro.LogInformation(
                "Central: privilegios de la cuenta de la aplicación: {Concedidos} concedidos, {Quitados} quitados, {SinDeclarar} tablas sin declarar", resumen.Concedidos, resumen.Quitados, resumen.TablasSinDeclarar);
        }
        catch (MySqlException ex)
        {
            throw new InvalidOperationException($"No se pudieron conceder los privilegios de la cuenta de la aplicación (código {(int)ex.ErrorCode}).", ex);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
