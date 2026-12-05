using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// IT-246 (DEC-212, N-06 y N-07; SPEC-SYN-001 §7): límite de desafíos por origen, intentos de activación contados por origen y por
/// código, y purga de los intentos viejos. Las cifras van como literales. Datos ficticios.
/// </summary>
public sealed class LimitesPorOrigenYCodigoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Encabezado = "X-Origen-De-Prueba";

    /// <summary>El servidor de prueba no tiene red: la dirección de origen la fija la prueba con un encabezado que solo existe aquí.</summary>
    private sealed class OrigenDePrueba : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (HttpContext http, RequestDelegate siguiente) =>
            {
                if (http.Request.Headers.TryGetValue(Encabezado, out var ip))
                {
                    http.Connection.RemoteIpAddress = IPAddress.Parse(ip.ToString());
                }

                await siguiente(http);
            });
            next(app);
        };
    }

    private Task<EscenarioDeSesion> EscenarioAsync() =>
        EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, servicios: s => s.AddSingleton<IStartupFilter, OrigenDePrueba>());

    private static string Ip(int n) => $"192.0.2.{n}";

    private static async Task<(HttpStatusCode Estado, JsonElement Cuerpo)> DesdeAsync(EscenarioDeSesion e, string ip, string ruta, object cuerpo)
    {
        using var peticion = new HttpRequestMessage(HttpMethod.Post, ruta) { Content = JsonContent.Create(cuerpo) };
        peticion.Headers.Add(Encabezado, ip);
        using var respuesta = await e.Cliente.SendAsync(peticion);
        return (respuesta.StatusCode, JsonElement.Parse(await respuesta.Content.ReadAsStringAsync()));
    }

    private static Task<(HttpStatusCode Estado, JsonElement Cuerpo)> DesafioDesdeAsync(EscenarioDeSesion e, string ip, PcDePrueba pc) =>
        DesdeAsync(e, ip, "/api/v1/syn/desafios", new { dispositivoId = pc.Id.ToString() });

    private static async Task<HttpStatusCode> ActivarDesdeAsync(EscenarioDeSesion e, string ip, string codigo, PcDePrueba pc) =>
        (await DesdeAsync(e, ip, "/api/v1/syn/activacion", new { codigo, clavePublica = new { kty = "EC", crv = "P-256", x = pc.X, y = pc.Y } })).Estado;

    private static async Task<(string Codigo, PcDePrueba Pc)> PendienteAsync(EscenarioDeSesion e, string token, string nombre)
    {
        var id = (await e.RegistrarAsync(token, nombre)).Propiedad("id")!;
        var codigo = (await e.GenerarCodigoAsync(token, id)).Propiedad("codigo")!;
        return (codigo, new PcDePrueba(Guid.Parse(id), EscenarioSincronizacion.NuevaClave()));
    }

    private static string Otro(string codigo) => codigo == "00000000" ? "11111111" : "00000000";

    [Fact(Timeout = 120_000)]
    public async Task DEC_212_N06_un_origen_con_cinco_desafios_sin_contestar_recibe_429_durante_15_minutos_y_los_demas_siguen()
    {
        using var e = await EscenarioAsync();
        using var pc = await e.NuevaPcActivaAsync(await e.AdministradorAsync(), "Caja 1");
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await DesafioDesdeAsync(e, Ip(1), pc)).Estado);
        }

        var sexto = await DesafioDesdeAsync(e, Ip(1), pc);
        var otroOrigen = await DesafioDesdeAsync(e, Ip(2), pc);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(14));
        var aunEspera = await DesafioDesdeAsync(e, Ip(1), pc);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        var libre = await DesafioDesdeAsync(e, Ip(1), pc);

        Assert.Equal(HttpStatusCode.TooManyRequests, sexto.Estado);
        Assert.Equal("syn.desafio.demasiados_intentos", sexto.Cuerpo.GetProperty("codigo").GetString());
        Assert.Equal("limite-excedido", sexto.Cuerpo.GetProperty("tipo").GetString());
        Assert.Equal(HttpStatusCode.OK, otroOrigen.Estado);
        Assert.Equal(HttpStatusCode.TooManyRequests, aunEspera.Estado);
        Assert.Equal(HttpStatusCode.OK, libre.Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_212_N06_los_desafios_contestados_con_una_firma_valida_no_cuentan_aunque_la_contrasena_falle()
    {
        using var e = await EscenarioAsync();
        using var pc = await e.NuevaPcActivaAsync(await e.AdministradorAsync(), "Caja 1");
        await e.CrearUsuarioAsync("ana");
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await e.IniciarConPcAsync("nadie", await e.PruebaAsync(pc), pc.Id.ToString())).Estado);
        }

        for (var i = 0; i < 8; i++)
        {
            await e.SesionConPcAsync("ana", pc);
        }

        Assert.Equal(HttpStatusCode.OK, (await e.DesafioAsync(pc.Id.ToString())).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_212_N06_contestar_con_una_firma_de_otra_clave_no_libera_el_cupo()
    {
        using var e = await EscenarioAsync();
        using var pc = await e.NuevaPcActivaAsync(await e.AdministradorAsync(), "Caja 1");
        using var intrusa = new PcDePrueba(pc.Id, EscenarioSincronizacion.NuevaClave());
        await e.CrearUsuarioAsync("ana");
        for (var i = 0; i < 5; i++)
        {
            var prueba = await e.PruebaAsync(intrusa);
            Assert.Equal(HttpStatusCode.Forbidden, (await e.IniciarConPcAsync("ana", prueba, pc.Id.ToString())).Estado);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await e.DesafioAsync(pc.Id.ToString())).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_212_N06_veinte_peticiones_simultaneas_del_mismo_origen_solo_emiten_cinco_desafios()
    {
        using var e = await EscenarioAsync();
        using var pc = await e.NuevaPcActivaAsync(await e.AdministradorAsync(), "Caja 1");

        var respuestas = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => DesafioDesdeAsync(e, Ip(1), pc))));

        Assert.Equal(5, respuestas.Count(r => r.Estado == HttpStatusCode.OK));
        Assert.Equal(15, respuestas.Count(r => r.Estado == HttpStatusCode.TooManyRequests));
        Assert.Equal(5, await e.ContarAsync("syn_desafio"));
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_212_N07_cinco_fallos_con_el_mismo_codigo_desde_origenes_distintos_ponen_en_espera_ese_codigo()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        var (codigo, pc) = await PendienteAsync(e, token, "Caja 1");
        var (codigoLibre, pcLibre) = await PendienteAsync(e, token, "Caja 2");
        using var liberar = pc;
        using var liberarLibre = pcLibre;
        // El código es correcto, pero la sucursal suspendida lo rechaza: así los cinco fallos llevan el mismo código.
        var sucursal = $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')";
        await e.EjecutarAsync($"UPDATE core_sucursal SET estado = 'suspendida' WHERE id = {sucursal}");
        for (var i = 1; i <= 5; i++)
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, await ActivarDesdeAsync(e, Ip(i), codigo, pc));
        }

        await e.EjecutarAsync($"UPDATE core_sucursal SET estado = 'activa' WHERE id = {sucursal}");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, await ActivarDesdeAsync(e, Ip(6), codigo, pc));
        Assert.Equal(5, await e.ContarAsync("syn_intento_activacion"));
        Assert.Equal(HttpStatusCode.Created, await ActivarDesdeAsync(e, Ip(6), codigoLibre, pcLibre));
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_212_N07_veinte_intentos_simultaneos_con_el_mismo_codigo_desde_origenes_distintos_solo_dejan_probar_cinco()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        var (codigo, pc) = await PendienteAsync(e, token, "Caja 1");
        using var liberar = pc;

        var respuestas = await Task.WhenAll(Enumerable.Range(1, 20).Select(i => Task.Run(() => ActivarDesdeAsync(e, Ip(i), Otro(codigo), pc))));

        Assert.All(respuestas, r => Assert.Equal(HttpStatusCode.UnprocessableEntity, r));
        Assert.Equal(5, await e.ContarAsync("syn_intento_activacion"));
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_212_N07_los_intentos_de_mas_de_30_minutos_se_purgan_y_los_que_aun_sostienen_una_espera_no()
    {
        using var e = await EscenarioAsync();
        _ = await e.AdministradorAsync();
        using var pc = new PcDePrueba(Guid.NewGuid(), EscenarioSincronizacion.NuevaClave());
        for (var i = 0; i < 4; i++)
        {
            await ActivarDesdeAsync(e, Ip(1), "00000000", pc);
        }

        e.Reloj.Avanzar(TimeSpan.FromMinutes(15));
        await ActivarDesdeAsync(e, Ip(1), "00000000", pc); // quinto fallo: espera hasta el minuto 30
        e.Reloj.Avanzar(TimeSpan.FromMinutes(14));
        await ActivarDesdeAsync(e, Ip(2), "22222222", pc); // minuto 29: otro origen dispara la purga
        var enEspera = await e.ContarAsync("syn_intento_activacion");
        await ActivarDesdeAsync(e, Ip(1), "33333333", pc); // sigue en espera: no se guarda
        var trasRechazo = await e.ContarAsync("syn_intento_activacion");
        e.Reloj.Avanzar(TimeSpan.FromMinutes(32));
        await ActivarDesdeAsync(e, Ip(3), "44444444", pc); // minuto 61: todo lo anterior pasa de 30 minutos

        Assert.Equal(6, enEspera);
        Assert.Equal(6, trasRechazo);
        Assert.Equal(1, await e.ContarAsync("syn_intento_activacion"));
    }
}
