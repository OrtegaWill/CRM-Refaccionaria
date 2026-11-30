using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Api;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// El arranque y el verificador de terminal (IT-005 P1, tarea T5; criterio 9): fuera de desarrollo y pruebas, el servidor no
/// arranca con la implementación de desarrollo ni sin ninguna. Tampoco con una configuración de sesión fuera de rango.
/// </summary>
public sealed class DispositivoYConfiguracionDeArranquePruebas
{
    private const string Token = "dispositivo-ficticio-de-desarrollo-0001";

    private static readonly Dictionary<string, string?> ConToken = new()
    {
        ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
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

    private sealed class VerificadorReal : IVerificadorDispositivo
    {
        public Task<DispositivoVerificado?> VerificarAsync(string? token, CancellationToken cancelacion) => Task.FromResult<DispositivoVerificado?>(null);
    }

    // ---- criterio 9 ----

    [Fact]
    public void AC_IT005_9_en_produccion_el_arranque_falla_si_no_hay_ninguna_implementacion_de_IVerificadorDispositivo()
    {
        var error = Arrancar(new FabricaAnfitrion().ConEntorno("Production"));

        Assert.Contains("IVerificadorDispositivo", error, StringComparison.Ordinal);
        Assert.Contains("ninguna implementación", error, StringComparison.Ordinal);
    }

    [Fact]
    public void AC_IT005_9_en_produccion_el_arranque_falla_si_esta_registrada_la_implementacion_de_desarrollo()
    {
        var error = Arrancar(new FabricaAnfitrion().ConConfiguracion(ConToken).ConEntorno("Production")
            .ConServicios(s => CoreModulo.AgregarDispositivoDeDesarrolloDeCore(s)));

        Assert.Contains("DispositivoDeDesarrollo", error, StringComparison.Ordinal);
        Assert.Contains("solo de desarrollo", error, StringComparison.Ordinal);
    }

    [Fact]
    public void AC_IT005_9_en_produccion_la_de_desarrollo_registrada_junto_a_una_real_tambien_hace_fallar_el_arranque()
    {
        var error = Arrancar(new FabricaAnfitrion().ConConfiguracion(ConToken).ConEntorno("Production")
            .ConServicios(s =>
            {
                s.AddSingleton<IVerificadorDispositivo, VerificadorReal>();
                CoreModulo.AgregarDispositivoDeDesarrolloDeCore(s);
            }));

        Assert.Contains("DispositivoDeDesarrollo", error, StringComparison.Ordinal);
    }

    [Fact]
    public void AC_IT005_9_en_produccion_el_anfitrion_no_registra_por_su_cuenta_la_implementacion_de_desarrollo_aunque_haya_token()
    {
        // La configuración de desarrollo está puesta, pero el anfitrión solo registra la terminal de desarrollo en desarrollo y pruebas.
        var error = Arrancar(new FabricaAnfitrion().ConConfiguracion(ConToken).ConEntorno("Production"));

        Assert.Contains("ninguna implementación", error, StringComparison.Ordinal);
        Assert.DoesNotContain("DispositivoDeDesarrollo", error, StringComparison.Ordinal);
    }

    [Fact]
    public void AC_IT005_9_en_produccion_una_implementacion_real_permite_arrancar()
    {
        var error = Arrancar(new FabricaAnfitrion().ConEntorno("Production")
            .ConServicios(s => s.AddSingleton<IVerificadorDispositivo, VerificadorReal>()));

        Assert.Equal(string.Empty, error);
    }

    [Theory]
    [InlineData("Staging")]
    [InlineData("Test")]
    [InlineData("production")]
    public void AC_IT005_9_un_entorno_que_no_es_de_desarrollo_se_trata_como_produccion(string entorno)
    {
        var error = Arrancar(new FabricaAnfitrion().ConConfiguracion(ConToken).ConEntorno(entorno)
            .ConServicios(s => CoreModulo.AgregarDispositivoDeDesarrolloDeCore(s)));

        Assert.Contains("solo de desarrollo", error, StringComparison.Ordinal);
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
        Assert.True(Assert.Single(verificadores).EsDeDesarrollo);
        Assert.NotNull(await verificadores[0].VerificarAsync(Token, CancellationToken.None));
    }

    // ---- la terminal de desarrollo ----

    [Fact]
    public async Task P1_la_terminal_de_desarrollo_acepta_solo_su_token_y_lo_asocia_a_la_sucursal_configurada()
    {
        using var fabrica = new FabricaAnfitrion().ConConfiguracion(ConToken);
        using var cliente = fabrica.CreateClient();
        var verificador = fabrica.Services.GetRequiredService<IVerificadorDispositivo>();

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
        var verificador = fabrica.Services.GetRequiredService<IVerificadorDispositivo>();

        Assert.Null(await verificador.VerificarAsync("cualquier-token-ficticio-de-treinta-y-dos-caracteres", CancellationToken.None));
        Assert.Null(await verificador.VerificarAsync(string.Empty, CancellationToken.None));
    }

    [Fact]
    public void P1_un_token_de_desarrollo_corto_o_sin_sucursal_impide_arrancar()
    {
        var corto = Arrancar(new FabricaAnfitrion().ConConfiguracion(new Dictionary<string, string?>(ConToken) { ["Plataforma:Dispositivo:Desarrollo:Token"] = "corto" }));
        var sinSucursal = Arrancar(new FabricaAnfitrion().ConConfiguracion(new Dictionary<string, string?>(ConToken) { ["Plataforma:Dispositivo:Desarrollo:SucursalId"] = "00000000-0000-0000-0000-000000000000" }));

        Assert.Contains("al menos 32 caracteres", corto, StringComparison.Ordinal);
        Assert.Contains("SucursalId y DispositivoId son obligatorios", sinSucursal, StringComparison.Ordinal);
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
        var error = Arrancar(new FabricaAnfitrion().ConConfiguracion(new Dictionary<string, string?>
        {
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
            [$"Plataforma:Sesion:{clave}"] = valor,
        }));

        Assert.Contains($"Plataforma:Sesion:{clave}", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Los_valores_de_prueba_por_omision_son_los_de_la_ficha()
    {
        using var fabrica = new FabricaAnfitrion();
        using var cliente = fabrica.CreateClient();

        var opciones = fabrica.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<Plataforma.Core.Aplicacion.OpcionesDeSesion>>().Value;

        Assert.Equal(TimeSpan.FromMinutes(15), opciones.VidaAcceso);
        Assert.Equal(TimeSpan.FromHours(12), opciones.VidaRenovacion);
        Assert.Equal(TimeSpan.FromMinutes(15), opciones.Bloqueo);
        Assert.Equal(600_000, opciones.IteracionesContrasena);
        Assert.Equal(10, opciones.LongitudMinimaContrasena);
    }
}
