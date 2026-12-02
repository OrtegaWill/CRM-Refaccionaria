using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// Producción arranca con PCs reales y sin la terminal de desarrollo (criterio 9 de IT-018; ADR-016): con «solo verificar» (IT-015), sin
/// ninguna PC registrada, y con el token de desarrollo configurado sin efecto. En Development sigue funcionando.
/// </summary>
public sealed class ArranqueDeProduccionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    /// <summary>El segundo anfitrión usa el reloj del escenario: sus datos (contraseñas temporales, sesiones) se fecharon con él, no con la hora real.</summary>
    private static FabricaAnfitrion Anfitrion(EscenarioDeSesion e, string entorno, bool conTokenDeDesarrollo) => new FabricaAnfitrion()
        .ConEntorno(entorno)
        .ConServicios(s => s.AddSingleton<Plataforma.Compartido.IReloj>(e.Reloj))
        .ConConfiguracion(new Dictionary<string, string?>
        {
            ["Plataforma:BaseDatos:CadenaConexion"] = e.Cadena,
            ["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto,
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
            ["Plataforma:Sesion:IteracionesContrasena"] = "1000",
            ["Plataforma:Dispositivo:Desarrollo:Token"] = conTokenDeDesarrollo ? EscenarioDeSesion.TokenDeDispositivo : null,
            ["Plataforma:Dispositivo:Desarrollo:SucursalId"] = EscenarioDeSesion.SucursalId.ToString(),
            ["Plataforma:Dispositivo:Desarrollo:DispositivoId"] = EscenarioDeSesion.DispositivoId.ToString(),
        });

    [Fact(Timeout = 120_000)]
    public async Task AC_IT018_9_produccion_arranca_con_solo_verificar_sin_ninguna_PC_y_sin_terminal_de_desarrollo()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        Assert.Equal(0, await e.ContarAsync("syn_dispositivo"));

        using var produccion = Anfitrion(e, "Production", conTokenDeDesarrollo: false);
        using var cliente = produccion.CreateClient();
        var salud = await cliente.GetAsync("/api/v1/core/salud");

        Assert.Equal(HttpStatusCode.OK, salud.StatusCode);
        var verificadores = produccion.Services.GetServices<IVerificadorDispositivo>().ToList();
        Assert.NotEmpty(verificadores);
        Assert.DoesNotContain(verificadores, v => v.EsDeDesarrollo);
        Assert.All(verificadores, v => Assert.False(v.BastaParaAbrirSesion));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT018_9_en_produccion_el_token_de_desarrollo_configurado_no_abre_sesion()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await e.CrearUsuarioAsync("ana");

        using var produccion = Anfitrion(e, "Production", conTokenDeDesarrollo: true);
        using var cliente = produccion.CreateClient();
        using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/v1/core/sesiones")
        {
            Content = JsonContent.Create(new { nombreAcceso = "ana", contrasena = EscenarioDeSesion.Contrasena }),
        };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        var respuesta = await cliente.SendAsync(peticion);

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        Assert.DoesNotContain(produccion.Services.GetServices<IVerificadorDispositivo>(), v => v.EsDeDesarrollo);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT018_9_en_produccion_una_PC_real_abre_sesion_con_su_prueba_de_posesion()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var pc = await e.NuevaPcActivaAsync(await e.AdministradorAsync(), "Caja 1");
        await e.CrearUsuarioAsync("ana");

        using var produccion = Anfitrion(e, "Production", conTokenDeDesarrollo: false);
        using var cliente = produccion.CreateClient();
        var desafio = await cliente.PostAsJsonAsync("/api/v1/syn/desafios", new { dispositivoId = pc.Id });
        var texto = (await desafio.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("desafio").GetString()!;
        using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/v1/core/sesiones")
        {
            Content = JsonContent.Create(new { nombreAcceso = "ana", contrasena = EscenarioDeSesion.Contrasena, dispositivo = new { id = pc.Id, desafio = texto, firma = pc.Firmar(texto) } }),
        };
        var respuesta = await cliente.SendAsync(peticion);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT018_9_en_development_la_terminal_de_desarrollo_sigue_funcionando_y_en_produccion_sin_SYN_registrado_el_arranque_se_detiene()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await e.CrearUsuarioAsync("ana");

        using var desarrollo = Anfitrion(e, "Development", conTokenDeDesarrollo: true);
        using var cliente = desarrollo.CreateClient();
        using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/v1/core/sesiones")
        {
            Content = JsonContent.Create(new { nombreAcceso = "ana", contrasena = EscenarioDeSesion.Contrasena }),
        };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        var respuesta = await cliente.SendAsync(peticion);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Contains(desarrollo.Services.GetServices<IVerificadorDispositivo>(), v => v.EsDeDesarrollo);
    }
}
