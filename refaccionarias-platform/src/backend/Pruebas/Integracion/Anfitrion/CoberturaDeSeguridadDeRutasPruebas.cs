using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Plataforma.Compartido;
using Plataforma.Compartido.Modulos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Anfitrion;

/// <summary>
/// IT-674: guarda de seguridad que recorre todas las rutas mapeadas de los anfitriones de sucursal y central. (1) Ninguna ruta sin acceso
/// declarado ni pública fuera de la lista razonada; (2) toda escritura de la sucursal declara un permiso concreto o figura, con su motivo, en
/// una lista cerrada; (3) <c>nosniff</c>, sin <c>Server</c> y sin trazas en un 500. Literales propios (L4); datos ficticios.
/// </summary>
public sealed partial class CoberturaDeSeguridadDeRutasPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private static readonly string[] Escrituras = ["POST", "PUT", "PATCH", "DELETE"];

    /// <summary>Sucursal: rutas sin sesión, cada una con su motivo. Toda otra <c>SinSesion</c> hace fallar la prueba.</summary>
    private static readonly Dictionary<string, string> PublicasDeSucursal = new(StringComparer.Ordinal)
    {
        ["GET /api/v1/core/salud"] = "salud del servidor, sin datos de operación",
        ["POST /api/v1/core/sesiones"] = "inicio de sesión",
        ["POST /api/v1/core/sesiones/renovar"] = "renovación con el token de renovación, que la ruta verifica",
        ["POST /api/v1/syn/activacion"] = "activación de la PC con el código de un solo uso",
        ["POST /api/v1/syn/activacion/equipo"] = "autorización del equipo por la huella de su certificado de conexión, con el código de un solo uso (IT-844)",
        ["POST /api/v1/syn/activacion/movil"] = "autorización de un teléfono o tableta con el código de un solo uso (IT-854)",
        ["GET /api/v1/syn/activacion/movil/{ficha}"] = "única descarga del archivo del móvil, con una ficha al azar de 5 minutos (IT-854)",
        ["GET /api/v1/syn/equipo"] = "estado del equipo por la huella de su certificado de conexión; no devuelve la huella ni el código (IT-844)",
        ["POST /api/v1/syn/desafios"] = "desafío de la PC antes de iniciar sesión",
    };

    /// <summary>Sucursal: escrituras con sesión y sin permiso, razonadas: actúan solo sobre la sesión o los avisos del propio usuario.</summary>
    private static readonly Dictionary<string, string> EscriturasDeLaPropiaSesion = new(StringComparer.Ordinal)
    {
        ["DELETE /api/v1/core/sesiones"] = "cerrar la propia sesión",
        ["POST /api/v1/core/sesiones/verificar"] = "reconfirmar la propia contraseña",
        ["POST /api/v1/core/sesiones/contrasena"] = "cambiar la propia contraseña",
        ["POST /api/v1/core/avisos/{id:guid}/leer"] = "marcar leído un aviso propio",
        ["POST /api/v1/core/avisos/leer-todos"] = "marcar leídos los avisos propios",
    };

    /// <summary>Motivo del grupo de INV que pide un permiso de CORE (IT-676, DEC-265).</summary>
    private const string DeCoreSinDependencia = "permiso de CORE (core.sucursal.administrar); INV no declara dependencia con core, DEC-155";

    /// <summary>Motivo del grupo de POS que pide un permiso de CORE (IT-677, DEC-265): POS solo declara dependencia con ven.</summary>
    private const string DeCoreSinDependenciaEnPos = "permiso de CORE (core.sucursal.administrar); POS no declara dependencia con core, DEC-155";

    /// <summary>
    /// Sucursal: escrituras toleradas por diseño (IT-675, DEC-265): el caso de uso decide el permiso según el dato o acepta uno u otro, así
    /// que la ruta no puede declarar uno solo. Si alguna llega a declarar permiso, la prueba falla para sacarla de aquí.
    /// </summary>
    private static readonly Dictionary<string, string> ToleradasPorDiseno = new(StringComparer.Ordinal)
    {
        ["POST /api/v1/core/autorizaciones/{id:guid}/aprobar"] = "permiso dinámico: el de la acción de la solicitud, y con credenciales el del autorizador presencial",
        ["POST /api/v1/core/autorizaciones/{id:guid}/rechazar"] = "permiso dinámico: el de la acción de la solicitud, y con credenciales el del autorizador presencial",
        ["POST /api/v1/core/archivos"] = "permiso dinámico: el de carga de la entidad vinculada que llega en la petición",
        ["POST /api/v1/ter/terceros/{id:guid}/roles"] = "permiso dinámico: crear para el rol cliente, editar para los demás",
        ["POST /api/v1/ter/terceros/{id:guid}/contactos"] = "permiso dinámico: editar contacto o editar tercero",
        ["PUT /api/v1/ter/terceros/{id:guid}/contactos/{contactoId:guid}"] = "permiso dinámico: editar contacto o editar tercero",
        ["DELETE /api/v1/ter/terceros/{id:guid}/contactos/{contactoId:guid}"] = "permiso dinámico: editar contacto o editar tercero",
        ["POST /api/v1/ter/terceros/{id:guid}/direcciones"] = "permiso dinámico: editar contacto o editar tercero",
        ["PUT /api/v1/ter/terceros/{id:guid}/direcciones/{direccionId:guid}"] = "permiso dinámico: editar contacto o editar tercero",
        ["DELETE /api/v1/ter/terceros/{id:guid}/direcciones/{direccionId:guid}"] = "permiso dinámico: editar contacto o editar tercero",
        ["POST /api/v1/inv/traspasos/{id:guid}/cerrar"] = "uno u otro: recibir traspaso entre almacenes, autorizar traspaso hacia otra sucursal (IT-676)",
        ["POST /api/v1/ven/precios/calcular"] = "uno u otro: ven.venta.crear o ven.cotizacion.crear (IT-677)",
        // Permiso de otro módulo (IT-676, DEC-265): se podrán declarar si INV llega a depender de core; no son «uno u otro».
        ["POST /api/v1/inv/almacenes"] = DeCoreSinDependencia,
        ["PUT /api/v1/inv/almacenes/{id:guid}"] = DeCoreSinDependencia,
        ["POST /api/v1/inv/ubicaciones"] = DeCoreSinDependencia,
        ["PUT /api/v1/inv/ubicaciones/{id:guid}"] = DeCoreSinDependencia,
        // Lo mismo en POS (IT-677): core.sucursal.administrar y POS solo depende de ven.
        ["POST /api/v1/pos/cajas"] = DeCoreSinDependenciaEnPos,
        ["PUT /api/v1/pos/cajas/{id:guid}"] = DeCoreSinDependenciaEnPos,
    };

    /// <summary>
    /// Sucursal: escrituras que hoy no declaran permiso en la ruta (lo comprueba el caso de uso o el manejador). NO es lista blanca: se
    /// reportaron al coordinador (IT-674) para que decida; la prueba las imprime en cada corrida y falla si aparece otra o si una ya
    /// declara permiso (para sacarla de aquí). No se inventó ningún permiso.
    /// </summary>
    private static readonly string[] PendientesDePermisoEnLaRuta = [];

    /// <summary>
    /// Central: rutas que responden sin sesión del portal ni credencial de enlace, cada una con su motivo. Toda otra debe responder 401 o 403
    /// a una petición anónima.
    /// </summary>
    private static readonly Dictionary<string, string> PublicasDelCentral = new(StringComparer.Ordinal)
    {
        ["GET /api/v1/salud"] = "salud del central, sin datos de operación",
        ["POST /api/v1/portal/sesiones"] = "inicio de sesión del portal",
        ["POST /api/v1/portal/sesiones/segundo-factor"] = "segundo factor del inicio de sesión",
        ["POST /api/v1/portal/invitaciones/aceptar"] = "aceptar una invitación con su token de un solo uso",
        ["POST /api/v1/syn/enlace/alta"] = "alta del enlace con el código de un solo uso",
        ["POST /api/v1/syn/enlace/desafios"] = "desafío del enlace antes de la credencial",
        ["POST /api/v1/syn/enlace/accesos"] = "acceso del enlace con el desafío firmado",
        ["POST /api/v1/syn/emergencia/sesion/desafio"] = "desafío de la sesión de emergencia",
        ["POST /api/v1/syn/emergencia/sesion"] = "sesión de emergencia con la credencial central",
    };

    private static string Clave(RouteEndpoint e) =>
        string.Join(",", e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["*"]) + " " + e.RoutePattern.RawText;

    private static List<RouteEndpoint> Rutas(IServiceProvider servicios) =>
        [.. servicios.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()];

    private static List<RouteEndpoint> RutasDeSucursal(FabricaAnfitrion fabrica)
    {
        using var cliente = fabrica.CreateClient();
        return Rutas(fabrica.Services);
    }

    [Fact(Timeout = 120_000)]
    public async Task IT674_1_toda_ruta_de_la_sucursal_declara_acceso_y_las_publicas_estan_en_la_lista_razonada()
    {
        await Task.Yield();
        using var fabrica = new FabricaAnfitrion();
        var rutas = RutasDeSucursal(fabrica);
        Assert.True(rutas.Count > 400, $"Se esperaban todas las rutas de la sucursal y se encontraron {rutas.Count}.");

        var sinAcceso = rutas.Where(e => e.Metadata.GetMetadata<MetadatoAcceso>() is not { Acceso.EsValido: true }).Select(Clave).ToList();
        var publicas = rutas.Where(e => e.Metadata.GetMetadata<MetadatoAcceso>()?.Acceso.SinSesion == true).Select(Clave).ToList();

        Assert.True(sinAcceso.Count == 0, "Rutas sin acceso declarado: " + string.Join("; ", sinAcceso));
        var fuera = publicas.Where(p => !PublicasDeSucursal.ContainsKey(p)).ToList();
        Assert.True(fuera.Count == 0, "Rutas públicas fuera de la lista razonada (reportar al coordinador, no inventar permiso): " + string.Join("; ", fuera));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT674_2_toda_escritura_de_la_sucursal_declara_un_permiso_concreto()
    {
        await Task.Yield();
        using var fabrica = new FabricaAnfitrion();
        var sinPermiso = RutasDeSucursal(fabrica)
            .Where(e => (e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? []).Any(m => Escrituras.Contains(m)))
            .Where(e => e.Metadata.GetMetadata<MetadatoAcceso>()?.Acceso is { SinSesion: false, Permiso: null })
            .Select(Clave)
            .ToList();

        var pendientes = sinPermiso.Where(PendientesDePermisoEnLaRuta.Contains).ToList();
        salida.WriteLine($"IT-674: {pendientes.Count} escrituras sin permiso en la ruta, reportadas al coordinador:");
        foreach (var p in pendientes)
        {
            salida.WriteLine("  " + p);
        }

        var nuevas = sinPermiso.Where(p => !EscriturasDeLaPropiaSesion.ContainsKey(p) && !ToleradasPorDiseno.ContainsKey(p) && !PendientesDePermisoEnLaRuta.Contains(p)).ToList();
        Assert.True(nuevas.Count == 0, "Escrituras sin permiso concreto (reportar al coordinador, no inventar permiso): " + string.Join("; ", nuevas));
        var resueltas = PendientesDePermisoEnLaRuta.Where(p => !sinPermiso.Contains(p)).ToList();
        Assert.True(resueltas.Count == 0, "Ya declaran permiso o ya no existen; quitarlas de la lista de pendientes: " + string.Join("; ", resueltas));
        var toleradasConPermiso = ToleradasPorDiseno.Keys.Where(p => !sinPermiso.Contains(p)).ToList();
        Assert.True(toleradasConPermiso.Count == 0, "IT-675: ya declaran permiso o ya no existen; quitarlas de las toleradas por diseño: " + string.Join("; ", toleradasConPermiso));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT674_1_toda_ruta_del_central_rechaza_al_anonimo_salvo_la_lista_razonada()
    {
        await using var central = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var rutas = Rutas(central.Servicios);
        Assert.True(rutas.Count > 30, $"Se esperaban todas las rutas del central y se encontraron {rutas.Count}.");

        // Directo al servidor de pruebas, sin la red simulada del escenario (que interpreta los cuerpos del enlace).
        using var cliente = ((TestServer)central.Servicios.GetRequiredService<IServer>()).CreateClient();
        var abiertas = new List<string>();
        foreach (var ruta in rutas)
        {
            var clave = Clave(ruta);
            if (PublicasDelCentral.ContainsKey(clave))
            {
                continue;
            }

            var metodo = ruta.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods[0];
            using var peticion = new HttpRequestMessage(new HttpMethod(metodo), Concretar(ruta.RoutePattern.RawText!));
            if (Escrituras.Contains(metodo))
            {
                peticion.Content = new StringContent("{}", Encoding.UTF8, "application/json");
            }

            using var respuesta = await cliente.SendAsync(peticion);
            if (respuesta.StatusCode is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden))
            {
                abiertas.Add($"{clave} → {(int)respuesta.StatusCode}");
            }
        }

        Assert.True(abiertas.Count == 0, "Rutas del central que no rechazan al anónimo (reportar al coordinador): " + string.Join("; ", abiertas));
        var claves = rutas.Select(Clave).ToHashSet(StringComparer.Ordinal);
        var sobrantes = PublicasDelCentral.Keys.Where(k => !claves.Contains(k)).ToList();
        Assert.True(sobrantes.Count == 0, "La lista razonada del central nombra rutas que ya no existen: " + string.Join("; ", sobrantes));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT674_3_la_sucursal_pone_nosniff_en_la_api_los_errores_y_los_404_y_no_filtra_trazas()
    {
        using var fabrica = new FabricaAnfitrion(new ModuloPrueba());
        using var cliente = fabrica.CreateClient();
        foreach (var ruta in new[] { "/api/v1/prueba/eco", "/api/v1/prueba/error", "/api/v1/no-existe-674", "/api/v1/core/sesiones/permisos" })
        {
            using var respuesta = await cliente.GetAsync(ruta);
            Assert.True(respuesta.Headers.TryGetValues("X-Content-Type-Options", out var valores), $"{ruta} sin X-Content-Type-Options");
            Assert.Equal("nosniff", Assert.Single(valores));
            Assert.False(respuesta.Headers.Contains("Server"), $"{ruta} filtra Server");
            if (ruta.EndsWith("/error", StringComparison.Ordinal))
            {
                Assert.Equal(HttpStatusCode.InternalServerError, respuesta.StatusCode);
                SinTraza(await respuesta.Content.ReadAsStringAsync());
            }
        }

        Assert.False(fabrica.Services.GetRequiredService<IOptions<KestrelServerOptions>>().Value.AddServerHeader, "Kestrel de la sucursal envía Server");
    }

    [Fact(Timeout = 240_000)]
    public async Task IT674_3_el_central_pone_nosniff_y_un_500_no_filtra_trazas()
    {
        var falla = new RelojQueFalla(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
        await using var central = await EscenarioCentral.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, servicios: s => s.AddSingleton<IReloj>(falla));

        foreach (var ruta in new[] { "/api/v1/salud", "/api/v1/portal/sesiones/actual", "/api/v1/no-existe-674" })
        {
            using var respuesta = await central.Cliente.GetAsync(ruta);
            Assert.True(respuesta.Headers.TryGetValues("X-Content-Type-Options", out var valores), $"{ruta} sin X-Content-Type-Options");
            Assert.Equal("nosniff", Assert.Single(valores));
            Assert.False(respuesta.Headers.Contains("Server"), $"{ruta} filtra Server");
        }

        falla.Fallar = true;
        using var cuerpo = new StringContent("{\"correo\":\"anonimo@prueba.invalid\",\"contrasena\":\"x\"}", Encoding.UTF8, "application/json");
        using var error = await central.Cliente.PostAsync("/api/v1/portal/sesiones", cuerpo);
        Assert.Equal(HttpStatusCode.InternalServerError, error.StatusCode);
        Assert.Equal("nosniff", Assert.Single(error.Headers.GetValues("X-Content-Type-Options")));
        SinTraza(await error.Content.ReadAsStringAsync());
        Assert.False(central.Servicios.GetRequiredService<IOptions<KestrelServerOptions>>().Value.AddServerHeader, "Kestrel del central envía Server");
    }

    private static void SinTraza(string texto)
    {
        Assert.DoesNotContain("   at ", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("Exception", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("Password", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("reloj-674", texto, StringComparison.Ordinal);
    }

    /// <summary>Sustituye cada parámetro de la plantilla por un valor válido para su restricción.</summary>
    private static string Concretar(string plantilla) => Parametro().Replace(plantilla, m => m.Groups[2].Value switch
    {
        ":guid" => "00000000-0000-7000-8000-000000067401",
        ":int" or ":long" => "1",
        _ => "x674",
    });

    [GeneratedRegex(@"\{([^:}]+)((?::[a-z]+)?)\}")]
    private static partial Regex Parametro();

    private sealed class RelojQueFalla(DateTimeOffset ahora) : IReloj
    {
        public bool Fallar { get; set; }

        public DateTimeOffset Ahora => Fallar ? throw new InvalidOperationException("reloj-674 Password=secreta") : ahora;
    }
}
