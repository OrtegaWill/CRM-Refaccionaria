using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// IT-463 (SPEC-INV-003 §5.1; BR-CORE-001 y 002): <c>GET /inv/sucursales-red</c>. Solo las activas de la empresa de la sesión, sin la propia, con id y nombre,
/// ordenadas por nombre. Pide <c>inv.traspaso.solicitar</c> o <c>inv.traspaso.autorizar</c>. Datos ficticios; literales propios (L4).
/// Sembrado: S1 «Sucursal Uno» (la de la sesión), S2 «Sucursal Dos» (activa), S3 «Sucursal Tres» (otra empresa), y aquí «Alfa Ficticia» (activa),
/// «Beta Ficticia» (suspendida) y «Gamma Ficticia» (dada de baja).
/// </summary>
public sealed class SucursalesRedPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/inv/sucursales-red";

    private static readonly Guid SucursalDeOtraEmpresa = EscenarioDeSesion.SucursalDeOtraEmpresaId;

    private sealed record Marco(EscenarioDeSesion E, Guid Alfa, Guid Beta, Guid Gamma);

    private async Task<Marco> PrepararAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var origen = new OrigenDelCambio((await e.CrearUsuarioAsync("origen-red")).Id, null);
        var alfa = await CrearAsync(e, origen, "A1", "Alfa Ficticia");
        var beta = await CrearAsync(e, origen, "B1", "Beta Ficticia");
        var gamma = await CrearAsync(e, origen, "G1", "Gamma Ficticia");
        await e.EnOperacionAsync(s => s.GetRequiredService<SuspenderSucursal>().EjecutarAsync(EscenarioDeSesion.EmpresaId, beta, Guid.Empty, origen, CancellationToken.None));
        await e.EnOperacionAsync(s => s.GetRequiredService<DarDeBajaSucursal>().EjecutarAsync(EscenarioDeSesion.EmpresaId, gamma, Guid.Empty, origen, CancellationToken.None));
        return new Marco(e, alfa, beta, gamma);
    }

    private static async Task<Guid> CrearAsync(EscenarioDeSesion e, OrigenDelCambio origen, string codigo, string nombre)
    {
        var r = await e.EnOperacionAsync(s => s.GetRequiredService<CrearSucursal>().EjecutarAsync(EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, codigo, nombre, origen, CancellationToken.None));
        return r.Valor.Id;
    }

    private static Task<RespuestaHttp> PedirAsync(Marco m, string token) =>
        m.E.EnviarAsync(HttpMethod.Get, Ruta, token);

    [Fact(Timeout = 120_000)]
    public async Task IT_463_lista_solo_las_activas_de_la_empresa_sin_la_propia_ordenadas_por_nombre_con_id_y_nombre()
    {
        var m = await PrepararAsync();
        var token = await m.E.UsuarioAsync("solicita", "inv.traspaso.solicitar");

        var r = await PedirAsync(m, token);

        Assert.Equal(HttpStatusCode.OK, r.Estado);
        var elementos = r.Json!.Value.EnumerateArray().ToList();
        Assert.Equal(2, elementos.Count);
        Assert.Equal(m.Alfa.ToString(), elementos[0].GetProperty("id").GetString());
        Assert.Equal("Alfa Ficticia", elementos[0].GetProperty("nombre").GetString());
        Assert.Equal(EscenarioDeSesion.OtraSucursalId.ToString(), elementos[1].GetProperty("id").GetString());
        Assert.Equal("Sucursal Dos", elementos[1].GetProperty("nombre").GetString());
        foreach (var elemento in elementos)
        {
            Assert.Equal(["id", "nombre"], elemento.EnumerateObject().Select(p => p.Name).ToArray());
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task IT_463_no_incluye_la_sucursal_de_la_sesion_ni_suspendidas_ni_dadas_de_baja_ni_de_otra_empresa()
    {
        var m = await PrepararAsync();
        var token = await m.E.UsuarioAsync("solicita", "inv.traspaso.solicitar");

        var texto = (await PedirAsync(m, token)).Texto;

        Assert.DoesNotContain(EscenarioDeSesion.SucursalId.ToString(), texto);
        Assert.DoesNotContain(m.Beta.ToString(), texto);
        Assert.DoesNotContain(m.Gamma.ToString(), texto);
        Assert.DoesNotContain(SucursalDeOtraEmpresa.ToString(), texto);
        Assert.DoesNotContain("Sucursal Uno", texto);
        Assert.DoesNotContain("Sucursal Tres", texto);
    }

    [Fact(Timeout = 120_000)]
    public async Task IT_463_sin_ninguno_de_los_dos_permisos_de_traspaso_responde_403()
    {
        var m = await PrepararAsync();
        var token = await m.E.UsuarioAsync("sin-traspasos", "inv.existencia.consultar");

        var r = await PedirAsync(m, token);

        Assert.Equal(HttpStatusCode.Forbidden, r.Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task IT_463_con_solo_solicitar_responde_200()
    {
        var m = await PrepararAsync();
        var token = await m.E.UsuarioAsync("solo-solicita", "inv.traspaso.solicitar");

        Assert.Equal(HttpStatusCode.OK, (await PedirAsync(m, token)).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task IT_463_con_solo_autorizar_responde_200()
    {
        var m = await PrepararAsync();
        var token = await m.E.UsuarioAsync("solo-autoriza", "inv.traspaso.autorizar");

        Assert.Equal(HttpStatusCode.OK, (await PedirAsync(m, token)).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task IT_463_la_respuesta_es_exactamente_la_lista_de_id_y_nombre()
    {
        var m = await PrepararAsync();
        var token = await m.E.UsuarioAsync("solicita", "inv.traspaso.solicitar");

        var texto = (await PedirAsync(m, token)).Texto;

        var esperado = $"[{{\"id\":\"{m.Alfa}\",\"nombre\":\"Alfa Ficticia\"}},{{\"id\":\"{EscenarioDeSesion.OtraSucursalId}\",\"nombre\":\"Sucursal Dos\"}}]";
        Assert.Equal(esperado, JsonSerializer.Serialize(JsonSerializer.Deserialize<JsonElement>(texto)));
    }
}
