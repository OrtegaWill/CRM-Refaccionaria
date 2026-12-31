using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Anfitrion.Sucursal.Canal;
using Plataforma.Anfitrion.Sucursal.Configuracion;
using Plataforma.Anfitrion.Sucursal.Correlacion;
using Plataforma.Anfitrion.Sucursal.Errores;
using Plataforma.Anfitrion.Sucursal.Idempotencia;
using Plataforma.Anfitrion.Sucursal.Registro;
using Plataforma.Anfitrion.Sucursal.Web;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Api;

namespace Plataforma.Anfitrion.Sucursal;

/// <summary>Arranque del servidor de sucursal: configuración, módulos, canal de peticiones y rutas.</summary>
public static class AnfitrionSucursal
{
    /// <summary>Nombre del servicio de Windows. Lo usa el instalador al registrarlo.</summary>
    public const string NombreDelServicio = "PlataformaSucursal";

    /// <param name="constructor">Constructor de la aplicación web.</param>
    /// <param name="modulos">Módulos cargados.</param>
    /// <param name="delProducto">Módulos que el producto contiene y que se migran siempre; por omisión, <see cref="ModulosDeSucursal.DelProducto"/>.</param>
    public static WebApplication Construir(
        WebApplicationBuilder constructor,
        IReadOnlyList<IModulo> modulos,
        IReadOnlyList<ModuloDelProducto>? delProducto = null)
    {
        ArgumentNullException.ThrowIfNull(constructor);
        ArgumentNullException.ThrowIfNull(modulos);

        ServidorWeb.ConfigurarHttps(constructor);
        CabecerasDeSeguridad.Configurar(constructor);

        // Como servicio nativo de Windows (SPEC-INS-001 §8): fuera de un servicio de Windows no hace nada, y en uno fija la raíz de contenido
        // en la carpeta del ejecutable y avisa al administrador de servicios cuando el servidor arranca y se detiene.
        constructor.Host.UseWindowsService(opciones => opciones.ServiceName = NombreDelServicio);
        constructor.Logging.ClearProviders();
        constructor.Logging.AddJsonConsole(o => o.IncludeScopes = true);
        // El registro de acceso propio sustituye al de inicio y fin de petición de ASP.NET, que se emite antes de que
        // exista la correlación. Y el de la plataforma no depende de los niveles configurados para Microsoft.*.
        constructor.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
        constructor.Logging.AddFilter(RegistroDeAccesoMiddleware.Categoria, LogLevel.Information);
        // La ficha de descarga del móvil viaja en la ruta: el ámbito RequestPath del canal la lleva en toda línea (IT-1173, NFR-OBS-04).
        constructor.Services.AddLogging();
        var fabricaOriginal = constructor.Services.Last(d => d.ServiceType == typeof(ILoggerFactory));
        constructor.Services.Remove(fabricaOriginal);
        // Y en Debug o Trace el enrutado y Kestrel la escriben en mensaje, propiedades y excepción (IT-1295).
        constructor.Services.AddSingleton<ILoggerFactory>(sp => new FabricaDeRegistroSinFicha(new FabricaDeLineasSinFicha(
            (ILoggerFactory)(fabricaOriginal.ImplementationFactory?.Invoke(sp)
                ?? ActivatorUtilities.CreateInstance(sp, fabricaOriginal.ImplementationType!)))));

        constructor.Services.Configure<OpcionesPlataforma>(constructor.Configuration.GetSection(OpcionesPlataforma.Seccion));
        constructor.Services.AddSingleton<IReloj, RelojSistema>();
        constructor.Services.AddSingleton<IGeneradorIdentificador, GeneradorIdentificador>();
        constructor.Services.AgregarConexionDeOperacion();

        var fuente = new FuenteDeRutas();
        constructor.Services.AddSingleton(fuente);
        constructor.Services.AddHostedService<VerificadorArranque>();
        constructor.Services.AddHostedService<VerificadorDeDispositivoAlArrancar>();

        // La terminal de desarrollo (token fijo) solo existe en desarrollo y pruebas. En producción las PC reales las identifica SYN
        // por su identificador y las prueba por su par de claves (ADR-016, IT-018): el servidor arranca sin ninguna terminal registrada.
        if (VerificadorDeDispositivoAlArrancar.EsEntornoDeDesarrollo(constructor.Environment))
        {
            CoreModulo.AgregarDispositivoDeDesarrolloDeCore(constructor.Services);
        }

        constructor.Services.AddSingleton<IVerificadorDeEsquema, VerificadorDeEsquema>();
        constructor.Services.AddHostedService<MigracionesAlArrancar>();

        foreach (var modulo in delProducto ?? ModulosDeSucursal.DelProducto)
        {
            constructor.Services.AddSingleton(modulo);
        }

        foreach (var modulo in modulos)
        {
            constructor.Services.AddSingleton(modulo);
            modulo.RegistrarServicios(constructor.Services, constructor.Configuration);
        }

#if DEBUG
        // Candado 1 del simulador fiscal (SPEC-FIS-001 §6.1 punto 8): solo la compilación Debug lo referencia y lo registra; el candado 2 impide arrancar fuera de Development o Pruebas.
        constructor.Services.AddSingleton<Plataforma.Fiscal.Simulador.ProveedorSimulado>();
        constructor.Services.AddSingleton<Plataforma.Fiscal.Aplicacion.Proveedores.IProveedorTimbrado>(s => s.GetRequiredService<Plataforma.Fiscal.Simulador.ProveedorSimulado>());
#endif

        var aplicacion = constructor.Build();

        CabecerasDeSeguridad.Usar(aplicacion);
        aplicacion.UseMiddleware<CorrelacionMiddleware>();
        aplicacion.UseMiddleware<RegistroDeAccesoMiddleware>();
        aplicacion.UseMiddleware<ManejoErroresMiddleware>();

        // La aplicación web, en el mismo origen que la API (SPEC-INS-001 §8): antes del canal, que solo atiende rutas de la API.
        ServidorWeb.UsarAplicacionWeb(aplicacion);

        // Todo lo que llega a una ruta pasa antes por el canal de peticiones (arquitectura-core §3).
        aplicacion.UseMiddleware<CanalDePeticionesMiddleware>();

        // Idempotencia (arquitectura-core §3, paso 8): después del canal, que ya conoce la sesión.
        aplicacion.UseMiddleware<IdempotenciaMiddleware>();

        // Los módulos de pruebas se suman por inyección; en producción son exactamente los recibidos.
        foreach (var modulo in aplicacion.Services.GetServices<IModulo>())
        {
            // El módulo de cada ruta queda declarado aquí, en el grupo, y el canal lo lee de este metadato (SC-011).
            var grupo = aplicacion.MapGroup($"/api/v1/{modulo.Declaracion.Codigo}");
            grupo.WithMetadata(new MetadatoDeModulo(modulo.Declaracion.Codigo));
            modulo.MapearRutas(grupo);
        }

        fuente.Asignar(aplicacion);
        return aplicacion;
    }
}
