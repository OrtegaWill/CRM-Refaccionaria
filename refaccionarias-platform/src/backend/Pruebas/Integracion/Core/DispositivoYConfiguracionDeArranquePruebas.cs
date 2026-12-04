using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Compartido.Migraciones;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Api;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Api;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// El arranque y el verificador de terminal (IT-005 P1, tarea T5; criterio 9): fuera de desarrollo y pruebas, el servidor no
/// arranca con la implementación de desarrollo ni sin ninguna. Tampoco con una configuración de sesión fuera de rango.
/// </summary>
public sealed class DispositivoYConfiguracionDeArranquePruebas
{
    private static readonly string Token = EscenarioDeSesion.TokenDeDispositivo;

    /// <summary>
    /// En producción, con las migraciones al arrancar apagadas, el servidor solo verifica el esquema (ADR-014 D5) y exige cadena y
    /// carpeta. Estas pruebas no usan base: sustituyen la verificación por <see cref="EsquemaAlDia"/> y el candado 3
    /// del simulador por <see cref="SinSimulados"/>.
    /// </summary>
    private static readonly Dictionary<string, string?> ParaVerificar = new()
    {
        ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
        ["Plataforma:BaseDatos:CadenaConexion"] = "Server=127.0.0.1;Port=1;Database=no_se_usa;User=nadie;Password=nada",
        ["Plataforma:Migraciones:Ruta"] = AppContext.BaseDirectory,
    };

    private sealed class EsquemaAlDia : IVerificadorDeEsquema
    {
        public Task VerificarAsync(EjecutorMigraciones ejecutor, IEnumerable<ModuloDeclaracion> modulos, CancellationToken cancelacion) => Task.CompletedTask;
    }

    private sealed class SinSimulados : IVerificadorDeComprobantesSimulados
    {
        public Task VerificarAsync(CancellationToken cancelacion) => Task.CompletedTask;
    }

    private static readonly Dictionary<string, string?> ConToken = new()
    {
        ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
        ["Plataforma:BaseDatos:CadenaConexion"] = ParaVerificar["Plataforma:BaseDatos:CadenaConexion"],
        ["Plataforma:Migraciones:Ruta"] = AppContext.BaseDirectory,
        ["Plataforma:Dispositivo:Desarrollo:Token"] = Token,
        ["Plataforma:Dispositivo:Desarrollo:SucursalId"] = "00000000-0000-7000-8000-00000000f003",
        ["Plataforma:Dispositivo:Desarrollo:DispositivoId"] = "00000000-0000-7000-8000-00000000f0d1",
    };

    private static string Arrancar(FabricaAnfitrion fabrica)
    {
        using (fabrica)
        {
            try
            {
                using var cliente = fabrica.CreateClient();
                return string.Empty;
            }
            catch (Exception ex)
            {
                return ex.ToString();
            }
        }
    }

    private sealed class EntornoFalso(string nombre) : Microsoft.Extensions.Hosting.IHostEnvironment
    {
        public string EnvironmentName { get; set; } = nombre;

        public string ApplicationName { get; set; } = "Pruebas";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
    }

    private sealed class FalsoDeDesarrollo : IVerificadorDispositivo
    {
        public bool EsDeDesarrollo => true;

        public Task<DispositivoVerificado?> VerificarAsync(string? token, CancellationToken cancelacion) => Task.FromResult<DispositivoVerificado?>(null);
    }

    private static Plataforma.Anfitrion.Sucursal.Arranque.ArranqueInvalidoException ArranqueDirecto(string entorno, params IVerificadorDispositivo[] verificadores) =>
        Assert.Throws<Plataforma.Anfitrion.Sucursal.Arranque.ArranqueInvalidoException>(() =>
            new Plataforma.Anfitrion.Sucursal.Arranque.VerificadorDeDispositivoAlArrancar(verificadores, new EntornoFalso(entorno)).StartAsync(CancellationToken.None).GetAwaiter().GetResult());

    private static Task IniciarAsync(string entorno, params IVerificadorDispositivo[] verificadores) =>
        new Plataforma.Anfitrion.Sucursal.Arranque.VerificadorDeDispositivoAlArrancar(verificadores, new EntornoFalso(entorno)).StartAsync(CancellationToken.None);

    private sealed class VerificadorReal : IVerificadorDispositivo
    {
        public Task<DispositivoVerificado?> VerificarAsync(string? token, CancellationToken cancelacion) => Task.FromResult<DispositivoVerificado?>(null);
    }

    // ---- criterio 9 ----
    // El motivo exacto se comprueba sobre la pieza de arranque; el anfitrión completo solo se comprueba que falla o arranca,
    // porque cuando el anfitrión en memoria falla al iniciar, a veces la excepción que llega es otra por la limpieza del host.

    [Fact]
    public void AC_IT005_9_en_produccion_el_arranque_falla_si_no_hay_ninguna_implementacion_de_IVerificadorDispositivo()
    {
        var directo = ArranqueDirecto("Production");
        var anfitrion = Arrancar(new FabricaAnfitrion().ConEntorno("Production"));

        Assert.Contains("ninguna implementación de IVerificadorDispositivo", directo.Message, StringComparison.Ordinal);
        Assert.NotEqual(string.Empty, anfitrion);
    }

    [Fact]
    public void AC_IT005_9_en_produccion_el_arranque_falla_si_esta_registrada_la_implementacion_de_desarrollo()
    {
        var directo = ArranqueDirecto("Production", new FalsoDeDesarrollo());
        var anfitrion = Arrancar(new FabricaAnfitrion().ConConfiguracion(ConToken).ConEntorno("Production")
            .ConServicios(s => CoreModulo.AgregarDispositivoDeDesarrolloDeCore(s)));

        Assert.Contains("FalsoDeDesarrollo", directo.Message, StringComparison.Ordinal);
        Assert.Contains("solo de desarrollo", directo.Message, StringComparison.Ordinal);
        Assert.NotEqual(string.Empty, anfitrion);
    }

    [Fact]
    public void AC_IT005_9_en_produccion_la_de_desarrollo_registrada_junto_a_una_real_tambien_hace_fallar_el_arranque()
    {
        var directo = ArranqueDirecto("Production", new VerificadorReal(), new FalsoDeDesarrollo());
        var anfitrion = Arrancar(new FabricaAnfitrion().ConConfiguracion(ConToken).ConEntorno("Production")
            .ConServicios(s =>
            {
                s.AddSingleton<IVerificadorDispositivo, VerificadorReal>();
                CoreModulo.AgregarDispositivoDeDesarrolloDeCore(s);
            }));

        Assert.Single(directo.Problemas);
        Assert.NotEqual(string.Empty, anfitrion);
    }

    [Fact]
    public void AC_IT005_9_en_produccion_el_anfitrion_no_registra_por_su_cuenta_la_implementacion_de_desarrollo_aunque_haya_token()
    {
        // La configuración de desarrollo está puesta, pero el anfitrión solo registra la terminal de desarrollo en desarrollo y pruebas.
        using var fabrica = new FabricaAnfitrion().ConConfiguracion(ConToken).ConEntorno("Production")
            .ConServicios(s =>
            {
                s.AddSingleton<IVerificadorDispositivo, VerificadorReal>();
                s.AddSingleton<IVerificadorDeEsquema, EsquemaAlDia>();
                s.AddSingleton<IVerificadorDeComprobantesSimulados, SinSimulados>();
            });
        using var cliente = fabrica.CreateClient();

        // SYN registra el verificador de las PC reales; la implementación real que el anfitrión recibe convive con él (IT-018).
        Assert.Single(fabrica.Services.GetServices<IVerificadorDispositivo>().OfType<VerificadorReal>());
        Assert.DoesNotContain(fabrica.Services.GetServices<IVerificadorDispositivo>(), v => v.EsDeDesarrollo);
        // Desde IT-018 el anfitrión trae el verificador de SYN: producción arranca sin registrar ninguna terminal de desarrollo (criterio 9).
        Assert.Equal(string.Empty, Arrancar(new FabricaAnfitrion().ConConfiguracion(ConToken).ConEntorno("Production")
            .ConServicios(s =>
            {
                s.AddSingleton<IVerificadorDeEsquema, EsquemaAlDia>();
                s.AddSingleton<IVerificadorDeComprobantesSimulados, SinSimulados>();
            })));
    }

    [Fact]
    public async Task AC_IT005_9_en_produccion_una_implementacion_real_permite_arrancar()
    {
        var error = Arrancar(new FabricaAnfitrion().ConConfiguracion(ParaVerificar).ConEntorno("Production")
            .ConServicios(s =>
            {
                s.AddSingleton<IVerificadorDispositivo, VerificadorReal>();
                s.AddSingleton<IVerificadorDeEsquema, EsquemaAlDia>();
                s.AddSingleton<IVerificadorDeComprobantesSimulados, SinSimulados>();
            }));

        Assert.Equal(string.Empty, error);
        await IniciarAsync("Production", new VerificadorReal());
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_FIS_candado3_sin_conexion_con_la_base_reintenta_y_detiene_el_arranque()
    {
        var sinServidor = new Dictionary<string, string?>(ParaVerificar)
        {
            ["Plataforma:Migraciones:ReintentosDeConexion"] = "2",
            ["Plataforma:Migraciones:EsperaEntreReintentosSegundos"] = "0",
        };
        // La pieza real con los servicios reales, como si fuera producción: el anfitrión de pruebas no la ejecuta al arrancar.
        using var fabrica = new FabricaAnfitrion().ConConfiguracion(sinServidor);
        using var cliente = fabrica.CreateClient();
        var real = new VerificadorDeComprobantesSimulados(
            fabrica.Services.GetRequiredService<IServiceScopeFactory>(),
            fabrica.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>(),
            new EntornoFalso("Production"));

        var error = await Assert.ThrowsAnyAsync<Exception>(() => real.VerificarAsync(CancellationToken.None));
        var anfitrion = Arrancar(new FabricaAnfitrion().ConConfiguracion(sinServidor).ConEntorno("Production")
            .ConServicios(s =>
            {
                s.AddSingleton<IVerificadorDispositivo, VerificadorReal>();
                s.AddSingleton<IVerificadorDeEsquema, EsquemaAlDia>();
            }));

        Assert.Contains("tras 2 intento(s)", error.Message, StringComparison.Ordinal);
        Assert.Contains("candado 3", error.Message, StringComparison.Ordinal);
        Assert.NotEqual(string.Empty, anfitrion);
    }

    [Theory]
    [InlineData("Staging")]
    [InlineData("Test")]
    [InlineData("production")]
    [InlineData("")]
    public void AC_IT005_9_un_entorno_que_no_es_de_desarrollo_se_trata_como_produccion(string entorno)
    {
        Assert.Contains("solo de desarrollo", ArranqueDirecto(entorno, new FalsoDeDesarrollo()).Message, StringComparison.Ordinal);
        Assert.Contains("ninguna implementación", ArranqueDirecto(entorno).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Pruebas")]
    public async Task P1_en_desarrollo_y_pruebas_el_arranque_no_exige_nada_al_verificador(string entorno)
    {
        await IniciarAsync(entorno, new FalsoDeDesarrollo());
        await IniciarAsync(entorno);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Pruebas")]
    public async Task P1_en_desarrollo_y_pruebas_el_anfitrion_registra_la_terminal_de_desarrollo_y_arranca_con_o_sin_ella(string entorno)
    {
        using var con = new FabricaAnfitrion().ConConfiguracion(ConToken).ConEntorno(entorno);
        using var sin = new FabricaAnfitrion().ConEntorno(entorno);
        using var clienteCon = con.CreateClient();
        using var clienteSin = sin.CreateClient();

        var verificadores = con.Services.GetServices<IVerificadorDispositivo>().ToList();
        // Con SYN cargado hay además el verificador de las PC reales, que no se declara de desarrollo.
        var deDesarrollo = Assert.Single(verificadores, v => v.EsDeDesarrollo);
        Assert.NotNull(await deDesarrollo.VerificarAsync(Token, CancellationToken.None));
    }

    // ---- la terminal de desarrollo ----

    [Fact]
    public async Task P1_la_terminal_de_desarrollo_acepta_solo_su_token_y_lo_asocia_a_la_sucursal_configurada()
    {
        using var fabrica = new FabricaAnfitrion().ConConfiguracion(ConToken);
        using var cliente = fabrica.CreateClient();
        var verificador = fabrica.Services.GetServices<IVerificadorDispositivo>().Single(v => v.EsDeDesarrollo);

        var conocida = await verificador.VerificarAsync(Token, CancellationToken.None);

        Assert.Equal(EscenarioDeSesion.SucursalId, conocida!.SucursalId);
        Assert.Equal(EscenarioDeSesion.DispositivoId, conocida.DispositivoId);
        Assert.Equal(EstadoDeDispositivo.Activo, conocida.Estado);
        Assert.Null(await verificador.VerificarAsync(Token + "x", CancellationToken.None));
        Assert.Null(await verificador.VerificarAsync(Token.ToUpperInvariant(), CancellationToken.None));
        Assert.Null(await verificador.VerificarAsync(string.Empty, CancellationToken.None));
        Assert.Null(await verificador.VerificarAsync(null, CancellationToken.None));
    }

    [Fact]
    public async Task P1_sin_token_configurado_la_terminal_de_desarrollo_no_reconoce_a_nadie()
    {
        using var fabrica = new FabricaAnfitrion();
        using var cliente = fabrica.CreateClient();
        var verificador = fabrica.Services.GetServices<IVerificadorDispositivo>().Single(v => v.EsDeDesarrollo);

        Assert.Null(await verificador.VerificarAsync("cualquier-token-ficticio-de-treinta-y-dos-caracteres", CancellationToken.None));
        Assert.Null(await verificador.VerificarAsync(string.Empty, CancellationToken.None));
    }

    private static string ResolverTerminalDeDesarrollo(Dictionary<string, string?> configuracion)
    {
        var servicios = new ServiceCollection();
        servicios.AddSingleton<Microsoft.Extensions.Configuration.IConfiguration>(
            new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(configuracion).Build());
        CoreModulo.AgregarDispositivoDeDesarrolloDeCore(servicios);
        using var proveedor = servicios.BuildServiceProvider();
        try
        {
            _ = proveedor.GetRequiredService<IVerificadorDispositivo>();
            return string.Empty;
        }
        catch (InvalidOperationException ex)
        {
            return ex.Message;
        }
    }

    [Fact]
    public void P1_un_token_de_desarrollo_corto_o_sin_sucursal_impide_resolver_la_terminal_y_por_tanto_arrancar()
    {
        var corto = ResolverTerminalDeDesarrollo(new Dictionary<string, string?>(ConToken) { ["Plataforma:Dispositivo:Desarrollo:Token"] = "corto" });
        var sinSucursal = ResolverTerminalDeDesarrollo(new Dictionary<string, string?>(ConToken) { ["Plataforma:Dispositivo:Desarrollo:SucursalId"] = "00000000-0000-0000-0000-000000000000" });
        var correcta = ResolverTerminalDeDesarrollo(ConToken);

        Assert.Contains("al menos 32 caracteres", corto, StringComparison.Ordinal);
        Assert.Contains("SucursalId y DispositivoId son obligatorios", sinSucursal, StringComparison.Ordinal);
        Assert.Equal(string.Empty, correcta);
        Assert.NotEqual(string.Empty, Arrancar(new FabricaAnfitrion().ConConfiguracion(new Dictionary<string, string?>(ConToken) { ["Plataforma:Dispositivo:Desarrollo:Token"] = "corto" })));
    }

    // ---- configuración de la sesión ----

    [Theory]
    [InlineData("IteracionesContrasena", "10")]
    [InlineData("VidaAccesoMinutos", "0")]
    [InlineData("BloqueoMinutos", "0")]
    [InlineData("LongitudMinimaContrasena", "0")]
    [InlineData("VidaRenovacionMinutos", "5")]
    public void Una_configuracion_de_sesion_fuera_de_rango_impide_arrancar_con_el_motivo(string clave, string valor)
    {
        var configuracion = new Dictionary<string, string?> { [$"Plataforma:Sesion:{clave}"] = valor };
        var opciones = new Plataforma.Core.Aplicacion.OpcionesDeSesion();
        new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(configuracion).Build()
            .GetSection(Plataforma.Core.Aplicacion.OpcionesDeSesion.Seccion).Bind(opciones);

        var resultado = new Plataforma.Core.Aplicacion.ValidadorDeOpcionesDeSesion().Validate(null, opciones);

        Assert.True(resultado.Failed);
        Assert.Contains($"Plataforma:Sesion:{clave}", string.Join(" ", resultado.Failures!), StringComparison.Ordinal);
        Assert.NotEqual(string.Empty, Arrancar(new FabricaAnfitrion().ConConfiguracion(new Dictionary<string, string?>(configuracion)
        {
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
        })));
    }

    [Theory]
    [InlineData("LongitudMinimaContrasena", "9")]
    [InlineData("LongitudMaximaContrasena", "7")]
    public void IT015_m2_un_minimo_mayor_o_un_maximo_menor_que_la_temporal_de_8_impide_arrancar_con_un_mensaje_claro(string clave, string valor)
    {
        var configuracion = new Dictionary<string, string?> { [$"Plataforma:Sesion:{clave}"] = valor };
        var opciones = new Plataforma.Core.Aplicacion.OpcionesDeSesion();
        new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(configuracion).Build()
            .GetSection(Plataforma.Core.Aplicacion.OpcionesDeSesion.Seccion).Bind(opciones);

        var resultado = new Plataforma.Core.Aplicacion.ValidadorDeOpcionesDeSesion().Validate(null, opciones);

        Assert.True(resultado.Failed);
        Assert.Contains("la contraseña temporal mide 8 caracteres", string.Join(" ", resultado.Failures!), StringComparison.Ordinal);
        Assert.NotEqual(string.Empty, Arrancar(new FabricaAnfitrion().ConConfiguracion(new Dictionary<string, string?>(configuracion)
        {
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
        })));
    }

    [Theory]
    [InlineData("4", "8")]
    [InlineData("8", "8")]
    [InlineData("1", "200")]
    public void IT015_m2_los_limites_que_dejan_cabida_a_la_temporal_de_8_arrancan(string minimo, string maximo)
    {
        var opciones = new Plataforma.Core.Aplicacion.OpcionesDeSesion { LongitudMinimaContrasena = int.Parse(minimo, System.Globalization.CultureInfo.InvariantCulture), LongitudMaximaContrasena = int.Parse(maximo, System.Globalization.CultureInfo.InvariantCulture) };

        Assert.True(new Plataforma.Core.Aplicacion.ValidadorDeOpcionesDeSesion().Validate(null, opciones).Succeeded);
    }

    [Fact]
    public void Los_valores_por_omision_son_los_de_DEC_085()
    {
        using var fabrica = new FabricaAnfitrion();
        using var cliente = fabrica.CreateClient();

        var opciones = fabrica.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<Plataforma.Core.Aplicacion.OpcionesDeSesion>>().Value;

        Assert.Equal(TimeSpan.FromMinutes(15), opciones.VidaAcceso);
        Assert.Equal(TimeSpan.FromHours(10), opciones.VidaRenovacion);
        Assert.Equal(TimeSpan.FromMinutes(15), opciones.Bloqueo);
        Assert.Equal(600_000, opciones.IteracionesContrasena);
        Assert.Equal(4, opciones.LongitudMinimaContrasena);
        Assert.Equal(8, opciones.LongitudMaximaContrasena);
    }
}
