using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Terceros.Contratos;
using Xunit;
using static Plataforma.Pruebas.Integracion.Crm.EscenarioOportunidades;
using ModulosApagados = Plataforma.Pruebas.Integracion.Transversales.ModulosApagados;

namespace Plataforma.Pruebas.Integracion.Crm;

/// <summary>El puerto de compras de prueba (lo que en producción implementa VEN): guarda las compras que se le dan y lo que le pidieron. Datos ficticios, a mano (L4).</summary>
internal sealed class ComprasFalsas : IComprasDeTerceros
{
    public Dictionary<Guid, CompraDeTercero> Ultimas { get; } = [];

    public List<AlcanceDeCompras> Alcances { get; } = [];

    public string Modulo => "ven";

    public Task<IReadOnlyDictionary<Guid, CompraDeTercero>> UltimasComprasAsync(AlcanceDeCompras alcance, IReadOnlyCollection<Guid> terceroIds, CancellationToken cancelacion)
    {
        Alcances.Add(alcance);
        return Task.FromResult<IReadOnlyDictionary<Guid, CompraDeTercero>>(Ultimas.Where(u => terceroIds.Contains(u.Key)).ToDictionary(u => u.Key, u => u.Value));
    }

    public Task<IReadOnlyDictionary<Guid, ComprasDeUnTercero>> ComprasEnPeriodoAsync(AlcanceDeCompras alcance, IReadOnlyCollection<Guid> terceroIds, DateOnly desde, DateOnly hasta, CancellationToken cancelacion) =>
        throw new NotSupportedException();

    public Task<PaginaDeTercerosSinCompra> SinCompraAsync(AlcanceDeCompras alcance, DateOnly hoy, int dias, int saltar, int tomar, CancellationToken cancelacion) => throw new NotSupportedException();
}

/// <summary>Apoyo de las pruebas de embudo e indicadores (IT-435, SPEC-CRM-002 §6 puntos 5 y 6). Rutas, códigos y totales con literales propios (L4).</summary>
internal static class EscenarioEmbudo
{
    public static Task<EscenarioDeSesion> CrearAsync(MySqlDesechable mysql, string rutaDeMigraciones, ComprasFalsas compras) =>
        EscenarioDeSesion.CrearAsync(mysql, rutaDeMigraciones, EscenarioCrm.Ajustes, servicios: s =>
        {
            s.RemoveAll<IComprasDeTerceros>();
            s.AddSingleton<IComprasDeTerceros>(compras);
        });

    public static async Task<string> OportunidadAsync(this EscenarioDeSesion e, UsuarioCrm quien, string tercero, decimal monto, string moneda, int? probabilidad = null)
    {
        var r = await e.PublicarAsync("/api/v1/crm/oportunidades", quien.Token, new { terceroId = tercero, titulo = "Oportunidad ficticia", montoEstimado = monto, moneda, probabilidad });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    public static async Task AvanzarAsync(this EscenarioDeSesion e, UsuarioCrm quien, string id, string etapa, int probabilidad)
    {
        var r = await e.PublicarAsync(Ruta(id, "avanzar"), quien.Token, new { etapaId = etapa, probabilidad, version = 1 });
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
    }

    public static async Task GanarAsync(this EscenarioDeSesion e, UsuarioCrm quien, string id)
    {
        var r = await e.PublicarAsync(Ruta(id, "ganar"), quien.Token, new { version = 1 });
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
    }

    public static async Task PerderAsync(this EscenarioDeSesion e, UsuarioCrm quien, string id)
    {
        var r = await e.PublicarAsync(Ruta(id, "perder"), quien.Token, new { motivoId = await e.MotivoAsync(), version = 1 });
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
    }

    public static JsonElement Etapa(this RespuestaHttp r, string nombre) =>
        r.Cuerpo.GetProperty("etapas").EnumerateArray().Single(x => x.GetProperty("etapa").GetProperty("nombre").GetString() == nombre);

    public static JsonElement Moneda(this JsonElement etapa, string moneda) =>
        etapa.GetProperty("totales").EnumerateArray().Single(x => x.GetProperty("moneda").GetString() == moneda);
}

/// <summary>
/// SPEC-CRM-002 §5 y §6 punto 5, AC-CRM-06 (IT-435): el embudo suma por etapa y por moneda sin mezclar, no cuenta las cerradas, y respeta empresa, sucursal y visibilidad por responsable (T-09).
/// </summary>
public sealed class EmbudoPruebas(MySqlDesechable mysql) : PruebaDeCrm(mysql)
{
    private const string Ruta = "/api/v1/crm/embudo";

    [Fact(Timeout = 180_000)]
    public async Task AC_CRM_06_el_embudo_suma_por_etapa_y_por_moneda_sin_mezclarlas_y_rotula_el_ponderado()
    {
        using var e = await EscenarioEmbudo.CrearAsync(MySql, RutaDeMigracionesDelProducto, new ComprasFalsas());
        var config = await e.ConfiguradorAsync("config");
        var et = await e.EtapasAsync(config);
        var gerente = await e.GerenteOpAsync("gerente");
        var cliente = await e.NuevoTerceroAsync(gerente, "Cliente Uno Ficticio");
        await e.OportunidadAsync(gerente, cliente, 1000.00m, "MXN", 10);
        await e.OportunidadAsync(gerente, cliente, 500.50m, "MXN", 20);
        await e.OportunidadAsync(gerente, cliente, 200.00m, "USD", 50);
        var avanzada = await e.OportunidadAsync(gerente, cliente, 300.00m, "MXN", 10);
        await e.AvanzarAsync(gerente, avanzada, et.Propuesta, 60);

        var r = await e.ObtenerAsync(Ruta, gerente.Token);

        Assert.Equal(HttpStatusCode.OK, r.Estado);
        Assert.Equal(["Contacto", "Propuesta"], r.Cuerpo.GetProperty("etapas").EnumerateArray().Select(x => x.GetProperty("etapa").GetProperty("nombre").GetString()));
        var contacto = r.Etapa("Contacto");
        var mxn = contacto.Moneda("MXN");
        Assert.Equal((2, 1500.50m, 200.10m), (mxn.GetProperty("oportunidades").GetInt32(), mxn.GetProperty("montoEstimado").GetDecimal(), mxn.GetProperty("ponderado").GetDecimal()));
        var usd = contacto.Moneda("USD");
        Assert.Equal((1, 200.00m, 100.00m), (usd.GetProperty("oportunidades").GetInt32(), usd.GetProperty("montoEstimado").GetDecimal(), usd.GetProperty("ponderado").GetDecimal()));
        Assert.Equal(2, contacto.GetProperty("totales").GetArrayLength());
        var propuesta = r.Etapa("Propuesta").Moneda("MXN");
        Assert.Equal((1, 300.00m, 180.00m), (propuesta.GetProperty("oportunidades").GetInt32(), propuesta.GetProperty("montoEstimado").GetDecimal(), propuesta.GetProperty("ponderado").GetDecimal()));
        Assert.Equal(1, r.Etapa("Propuesta").GetProperty("totales").GetArrayLength());
        Assert.Contains("Estimación", r.Cuerpo.GetProperty("rotuloDelPonderado").GetString(), StringComparison.Ordinal);
        Assert.Contains("no-store", r.Original.Headers.CacheControl?.ToString(), StringComparison.Ordinal);
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_CRM_301_las_ganadas_y_perdidas_no_entran_al_embudo()
    {
        using var e = await EscenarioEmbudo.CrearAsync(MySql, RutaDeMigracionesDelProducto, new ComprasFalsas());
        var config = await e.ConfiguradorAsync("config");
        _ = await e.EtapasAsync(config);
        var gerente = await e.GerenteOpAsync("gerente");
        var cliente = await e.NuevoTerceroAsync(gerente, "Cliente Uno Ficticio");
        await e.OportunidadAsync(gerente, cliente, 100.00m, "MXN", 10);
        var ganada = await e.OportunidadAsync(gerente, cliente, 700.00m, "MXN", 10);
        var perdida = await e.OportunidadAsync(gerente, cliente, 900.00m, "MXN", 10);
        await e.GanarAsync(gerente, ganada);
        await e.PerderAsync(gerente, perdida);

        var r = await e.ObtenerAsync(Ruta, gerente.Token);

        var mxn = r.Etapa("Contacto").Moneda("MXN");
        Assert.Equal((1, 100.00m, 10.00m), (mxn.GetProperty("oportunidades").GetInt32(), mxn.GetProperty("montoEstimado").GetDecimal(), mxn.GetProperty("ponderado").GetDecimal()));
        Assert.DoesNotContain("Ganada", r.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("Perdida", r.Texto, StringComparison.Ordinal);
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_CRM_302_cada_quien_ve_lo_suyo_el_gerente_la_sucursal_y_nadie_otra_sucursal_ni_otra_empresa()
    {
        using var e = await EscenarioEmbudo.CrearAsync(MySql, RutaDeMigracionesDelProducto, new ComprasFalsas());
        var config = await e.ConfiguradorAsync("config");
        _ = await e.EtapasAsync(config);
        var ana = await e.VendedorOpAsync("ana");
        var beto = await e.VendedorOpAsync("beto");
        var gerente = await e.GerenteOpAsync("gerente");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Uno Ficticio");
        await e.OportunidadAsync(ana, cliente, 100.00m, "MXN", 10);
        await e.OportunidadAsync(beto, cliente, 40.00m, "MXN", 10);
        var otraSucursal = await e.OportunidadAsync(ana, cliente, 5000.00m, "MXN", 10);
        var otraEmpresa = await e.OportunidadAsync(ana, cliente, 7000.00m, "MXN", 10);
        await e.MoverAAsync(otraSucursal, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId);
        await e.MoverAAsync(otraEmpresa, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId);

        var deAna = (await e.ObtenerAsync(Ruta, ana.Token)).Etapa("Contacto").Moneda("MXN");
        var deBeto = (await e.ObtenerAsync(Ruta, beto.Token)).Etapa("Contacto").Moneda("MXN");
        var deGerente = (await e.ObtenerAsync(Ruta, gerente.Token)).Etapa("Contacto").Moneda("MXN");

        Assert.Equal((1, 100.00m), (deAna.GetProperty("oportunidades").GetInt32(), deAna.GetProperty("montoEstimado").GetDecimal()));
        Assert.Equal((1, 40.00m), (deBeto.GetProperty("oportunidades").GetInt32(), deBeto.GetProperty("montoEstimado").GetDecimal()));
        Assert.Equal((2, 140.00m), (deGerente.GetProperty("oportunidades").GetInt32(), deGerente.GetProperty("montoEstimado").GetDecimal()));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_CRM_303_sin_permiso_es_403_y_con_CRM_apagado_queda_negado()
    {
        using var e = await EscenarioEmbudo.CrearAsync(MySql, RutaDeMigracionesDelProducto, new ComprasFalsas());
        var soloRegistra = await e.VendedorAsync("registra");
        var (_, sinPermisos) = await e.UsuarioSinPermisosConSesionAsync();
        var gerente = await e.GerenteOpAsync("gerente");

        var registra = await e.ObtenerAsync(Ruta, soloRegistra.Token);
        var nada = await e.ObtenerAsync(Ruta, sinPermisos);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(Ruta, gerente.Token)).Estado);
        await ModulosApagados.DeshabilitarAsync(e, "crm");
        var apagado = await e.ObtenerAsync(Ruta, gerente.Token);

        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (registra.Estado, registra.Codigo));
        Assert.Equal(HttpStatusCode.Forbidden, nada.Estado);
        Assert.Equal((HttpStatusCode.Forbidden, "core.modulo.deshabilitado"), (apagado.Estado, apagado.Codigo));
    }
}
