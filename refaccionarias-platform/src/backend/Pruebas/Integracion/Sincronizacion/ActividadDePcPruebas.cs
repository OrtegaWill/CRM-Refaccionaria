using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// La última actividad de una PC se anota solo cuando la sesión es válida y es de esa PC (IT-212; auditoría SY-3; DEC-094). El
/// identificador de la PC no es secreto (ADR-016): presentarlo solo no prueba que esa PC operó. Datos ficticios.
/// </summary>
public sealed class ActividadDePcPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Permisos = "/api/v1/core/sesiones/permisos";

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    private static Task<long> ConActividadAsync(EscenarioDeSesion e, PcDePrueba pc) =>
        e.ContarAsync("syn_dispositivo", $"id = UUID_TO_BIN('{pc.Id}') AND ultima_actividad_en IS NOT NULL");

    [Theory(Timeout = 120_000)]
    [InlineData(null)]
    [InlineData("token-que-no-existe")]
    public async Task DEC_094_una_peticion_sin_sesion_valida_no_anota_actividad_de_la_PC(string? acceso)
    {
        using var e = await EscenarioAsync();
        using var pc = await e.NuevaPcActivaAsync(await e.AdministradorAsync(), "Caja 1");

        var r = await e.EnviarAsync(HttpMethod.Get, Permisos, acceso, dispositivo: pc.Id.ToString());

        Assert.Equal(HttpStatusCode.Unauthorized, r.Estado);
        Assert.Equal(0, await ConActividadAsync(e, pc));
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_094_una_sesion_de_otra_PC_no_anota_actividad_de_la_PC_presentada()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdministradorAsync();
        using var propia = await e.NuevaPcActivaAsync(admin, "A");
        using var ajena = await e.NuevaPcActivaAsync(admin, "B");
        await e.CrearUsuarioConRolAsync("cajera", []);
        var (acceso, _) = await e.SesionConPcAsync("cajera", propia);

        var r = await e.ConPcAsync(HttpMethod.Get, Permisos, acceso, ajena);

        Assert.Equal(HttpStatusCode.Forbidden, r.Estado);
        Assert.Equal("core.sesion.dispositivo_no_autorizado", r.Codigo);
        Assert.Equal(0, await ConActividadAsync(e, ajena));
        Assert.Equal(0, await ConActividadAsync(e, propia));
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_094_con_sesion_de_la_PC_la_actividad_se_anota_aunque_falte_el_permiso()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdministradorAsync();
        using var pc = await e.NuevaPcActivaAsync(admin, "Caja 1");
        await e.CrearUsuarioConRolAsync("cajera", []);
        var (acceso, _) = await e.SesionConPcAsync("cajera", pc);

        var r = await e.ConPcAsync(HttpMethod.Get, EscenarioSincronizacion.RutaDe(pc.Id.ToString()), acceso, pc);

        Assert.Equal(HttpStatusCode.Forbidden, r.Estado);
        Assert.Equal(1, await ConActividadAsync(e, pc));
    }
}
