using System.Net;
using Microsoft.Extensions.Configuration;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// Limitador de rechazos de inicio de sesión (IT-005, m1; criterio 9 de IT-011): una terminal escribe hasta un tope de intentos
/// rechazados por ventana de tiempo; pasado el tope, el rechazo se responde igual y ya no se escribe. Los datos son ficticios.
/// </summary>
public sealed class LimitadorDeRechazosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Inicio = "/api/v1/core/sesiones";
    private const int Tope = 3;

    private Task<EscenarioDeSesion> NuevoAsync(int tope = Tope, int ventana = 60) =>
        EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?>
        {
            ["Plataforma:Sesion:RechazosPorVentana"] = tope.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Plataforma:Sesion:VentanaDeRechazosSegundos"] = ventana.ToString(System.Globalization.CultureInfo.InvariantCulture),
        });

    private static Task<HttpResponseMessage> Intentar(EscenarioDeSesion e, string usuario, string contrasena = "contrasena-incorrecta-999", string? terminal = EscenarioDeSesion.LaDeDesarrollo) =>
        e.PostAsync(Inicio, new { nombreAcceso = usuario, contrasena }, terminal);

    private static async Task<string> CuerpoSinCorrelacionAsync(HttpResponseMessage r)
    {
        var json = await EscenarioDeSesion.LeerJsonAsync(r);
        return string.Join("|", json.EnumerateObject().Where(p => p.Name != "correlacion").Select(p => $"{p.Name}={p.Value.GetRawText()}"));
    }

    [Fact]
    public async Task AC_IT011_9_pasado_el_limite_los_rechazos_dejan_de_escribirse_y_se_responde_igual()
    {
        using var e = await NuevoAsync();
        var respuestas = new List<HttpResponseMessage>();

        for (var i = 0; i < 7; i++)
        {
            respuestas.Add(await Intentar(e, "nadie"));
        }

        Assert.All(respuestas, r => Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode));
        Assert.Single((await Task.WhenAll(respuestas.Select(CuerpoSinCorrelacionAsync))).Distinct());
        Assert.Equal(Tope, await e.ContarAsync("core_sesion", "estado = 'rechazada'"));
    }

    [Fact]
    public async Task AC_IT011_9_al_terminar_la_ventana_la_terminal_vuelve_a_escribir_sus_rechazos()
    {
        using var e = await NuevoAsync();
        for (var i = 0; i < 6; i++)
        {
            await Intentar(e, "nadie");
        }

        Assert.Equal(Tope, await e.ContarAsync("core_sesion", "estado = 'rechazada'"));

        e.Reloj.Avanzar(TimeSpan.FromSeconds(59));
        await Intentar(e, "nadie");
        Assert.Equal(Tope, await e.ContarAsync("core_sesion", "estado = 'rechazada'"));

        e.Reloj.Avanzar(TimeSpan.FromSeconds(1));
        await Intentar(e, "nadie");
        Assert.Equal(Tope + 1, await e.ContarAsync("core_sesion", "estado = 'rechazada'"));
    }

    [Fact]
    public async Task AC_IT011_9_el_limite_es_por_terminal_y_las_terminales_desconocidas_comparten_un_solo_cupo()
    {
        using var e = await NuevoAsync();
        var otra = Guid.NewGuid();
        e.Verificador.Conocer("terminal-dos-ficticia", new(otra, EscenarioDeSesion.SucursalId, EstadoDeDispositivo.Activo));

        for (var i = 0; i < 6; i++)
        {
            await Intentar(e, "nadie");
        }

        for (var i = 0; i < 2; i++)
        {
            await Intentar(e, "nadie", terminal: "terminal-dos-ficticia");
        }

        for (var i = 0; i < 6; i++)
        {
            await Intentar(e, "nadie", terminal: "terminal-que-nadie-conoce-" + i);
        }

        Assert.Equal(Tope, await e.ContarAsync("core_sesion", $"estado = 'rechazada' AND dispositivo_id = UUID_TO_BIN('{EscenarioDeSesion.DispositivoId}')"));
        Assert.Equal(2, await e.ContarAsync("core_sesion", $"estado = 'rechazada' AND dispositivo_id = UUID_TO_BIN('{otra}')"));
        Assert.Equal(Tope, await e.ContarAsync("core_sesion", "estado = 'rechazada' AND dispositivo_id IS NULL"));
    }

    [Fact]
    public async Task AC_IT011_9_el_limite_solo_frena_la_escritura_y_no_el_bloqueo_por_intentos_de_una_cuenta()
    {
        using var e = await NuevoAsync();
        await e.CrearUsuarioAsync("ana");

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await Intentar(e, "ana")).StatusCode);
        }

        // Se escribieron tres rechazos, pero la cuenta contó los cinco fallos y quedó bloqueada.
        // El bloqueo deja además su propia fila en el historial (IT-015), que no pasa por el tope.
        Assert.Equal(Tope, await e.ContarAsync("core_sesion", "estado = 'rechazada' AND motivo <> 'bloqueo_temporal_aplicado'"));
        Assert.Equal(1, await e.ContarAsync("core_sesion", "motivo = 'bloqueo_temporal_aplicado'"));
        Assert.Equal(1, await e.ContarAsync("core_usuario", "bloqueado_hasta IS NOT NULL"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Intentar(e, "ana", EscenarioDeSesion.Contrasena)).StatusCode);

        e.Reloj.Avanzar(TimeSpan.FromMinutes(EscenarioDeSesion.BloqueoMinutos + 1));
        Assert.Equal(HttpStatusCode.OK, (await Intentar(e, "ana", EscenarioDeSesion.Contrasena)).StatusCode);
    }

    [Fact]
    public async Task AC_IT011_9_un_acceso_correcto_no_cuenta_para_el_limite_ni_se_frena_cuando_se_llego_a_el()
    {
        using var e = await NuevoAsync();
        await e.CrearUsuarioAsync("ana");
        for (var i = 0; i < 6; i++)
        {
            await Intentar(e, "nadie");
        }

        var buena = await Intentar(e, "ana", EscenarioDeSesion.Contrasena);

        Assert.Equal(HttpStatusCode.OK, buena.StatusCode);
        Assert.Equal(1, await e.ContarAsync("core_sesion", "estado = 'activa'"));
    }

    [Fact]
    public async Task AC_IT011_9_con_muchos_intentos_a_la_vez_se_escribe_exactamente_el_limite()
    {
        // Determinista: el limitador es una sección crítica y decide por orden de llegada; el total no depende de los hilos.
        using var e = await NuevoAsync();

        var respuestas = await Task.WhenAll(Enumerable.Range(0, 30).Select(i => Intentar(e, "nadie-" + i)));

        Assert.All(respuestas, r => Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode));
        Assert.Equal(Tope, await e.ContarAsync("core_sesion", "estado = 'rechazada'"));
    }

    [Theory]
    [InlineData("RechazosPorVentana", "0")]
    [InlineData("VentanaDeRechazosSegundos", "0")]
    public async Task AC_IT011_9_un_limite_o_una_ventana_fuera_de_rango_impiden_arrancar_con_el_motivo(string clave, string valor)
    {
        // El motivo se comprueba en el validador, que es determinista. Del arranque solo se comprueba que se detiene: el texto de una
        // excepción de arranque no es fiable cuando otras pruebas crean anfitriones al mismo tiempo (igual que en
        // DispositivoYConfiguracionDeArranquePruebas).
        var opciones = new Plataforma.Core.Aplicacion.OpcionesDeSesion();
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [$"Plataforma:Sesion:{clave}"] = valor }).Build()
            .GetSection(Plataforma.Core.Aplicacion.OpcionesDeSesion.Seccion).Bind(opciones);

        var resultado = new Plataforma.Core.Aplicacion.ValidadorDeOpcionesDeSesion().Validate(null, opciones);
        var arranque = await Record.ExceptionAsync(async () =>
        {
            using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { [$"Plataforma:Sesion:{clave}"] = valor });
        });

        Assert.True(resultado.Failed);
        Assert.Contains($"Plataforma:Sesion:{clave}", string.Join(" ", resultado.Failures!), StringComparison.Ordinal);
        Assert.NotNull(arranque);
    }
}
