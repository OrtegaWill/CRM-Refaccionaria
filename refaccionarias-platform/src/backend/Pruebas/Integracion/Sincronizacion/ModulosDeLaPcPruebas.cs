using System.Net;
using Plataforma.Catalogo.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// DEC-125 punto 3 (IT-028): <c>GET /core/sesiones/permisos</c> trae <c>modulosDeLaPc</c> con los módulos que admite el tipo de la PC de la sesión,
/// para que la interfaz no muestre en el menú lo que el canal va a rechazar. Los literales son los de DEC-095 y DEC-124 (syn/0001 y siguientes, con syn/0010 para el taller (IT-388, T3 y T8) y syn/0016 para sus indicadores (IT-581)),
/// escritos aquí a mano; CORE y SYN no aparecen.
/// </summary>
public sealed class ModulosDeLaPcPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Theory(Timeout = 180_000)]
    [InlineData("caja", new[] { "aut", "cat", "crm", "fin", "fis", "pos", "rep", "tal", "ter", "ven" })]
    [InlineData("mostrador", new[] { "aut", "cat", "crm", "fis", "inv", "rep", "ter", "ven" })]
    [InlineData("almacen", new[] { "aut", "cat", "com", "inv", "tal", "ter" })]
    [InlineData("administracion", new[] { "*" })]
    [InlineData("taller", new[] { "aut", "cat", "rep", "tal", "ter" })]
    public async Task AC_IT028_5_cada_tipo_de_PC_responde_los_modulos_que_admite(string tipo, string[] esperados)
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var registrador = await e.AdministradorAsync("registrador");
        var pc = await e.NuevaPcActivaAsync(registrador, "PC " + tipo, tipo);
        await e.CrearUsuarioConRolAsync("usuario", [PermisosDeTerceros.TerceroConsultar, PermisosDeCatalogo.ProductoConsultar]);
        var (acceso, _) = await e.SesionConPcAsync("usuario", pc);

        var r = await e.ConPcAsync(HttpMethod.Get, "/api/v1/core/sesiones/permisos", acceso, pc);

        Assert.Equal(HttpStatusCode.OK, r.Estado);
        Assert.Equal(esperados, r.Cuerpo.GetProperty("modulosDeLaPc").EnumerateArray().Select(m => m.GetString()));
        Assert.True(r.Cuerpo.GetProperty("permisos").GetArrayLength() > 0);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT028_5_la_terminal_de_desarrollo_que_el_canal_admite_en_todo_responde_todos()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await e.CrearUsuarioConRolAsync("usuario", [PermisosDeTerceros.TerceroConsultar]);

        var r = await e.ObtenerAsync("/api/v1/core/sesiones/permisos", await e.TokenDeAsync("usuario"));

        Assert.Equal(HttpStatusCode.OK, r.Estado);
        Assert.Equal(["*"], r.Cuerpo.GetProperty("modulosDeLaPc").EnumerateArray().Select(m => m.GetString()));
    }
}
