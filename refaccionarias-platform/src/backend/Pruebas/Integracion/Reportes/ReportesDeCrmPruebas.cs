using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Crm;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Terceros.Contratos;
using Xunit;
using ModulosApagados = Plataforma.Pruebas.Integracion.Transversales.ModulosApagados;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-509, SPEC-REP-002 §5.4, BR-REP-001, BR-CORE-001 y BR-CORE-003: indicadores de CRM por HTTP con cifras escritas a mano (literales propios, L4). Datos ficticios; hoy es el 30 nov 2026 y la
/// moneda de la empresa del escenario es USD. Las compras las da un puerto de prueba (en producción, VEN).
/// </summary>
public sealed class ReportesDeCrmPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly DateOnly Hoy = new(2026, 11, 30);

    private static Task<string> LectorAsync(EscenarioDeSesion e) => EscenarioCatalogo.UsuarioAsync(e, "rep-crm", "rep.crm.consultar");

    private static List<JsonElement> Filas(RespuestaHttp r)
    {
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return [.. r.Cuerpo.GetProperty("datos").EnumerateArray()];
    }

    [Fact(Timeout = 280_000)]
    public async Task FR_CRM_014_oportunidades_por_etapa_cuenta_las_abiertas_de_la_sucursal_y_no_suma_otra_moneda_al_total()
    {
        using var e = await EscenarioEmbudo.CrearAsync(MySql, RutaDeMigracionesDelProducto, new ComprasFalsas());
        _ = await e.EtapasAsync(await e.ConfiguradorAsync("config"));
        var gerente = await e.GerenteOpAsync("gerente");
        var cliente = await e.NuevoTerceroAsync(gerente, "Cliente Uno Ficticio");
        await e.OportunidadAsync(gerente, cliente, 100.10m, "USD");
        await e.OportunidadAsync(gerente, cliente, 200.20m, "USD");
        await e.OportunidadAsync(gerente, cliente, 2417.63m, "MXN");
        var ganada = await e.OportunidadAsync(gerente, cliente, 700.00m, "USD");
        await e.GanarAsync(gerente, ganada);
        var otraSucursal = await e.OportunidadAsync(gerente, cliente, 5000.00m, "USD");
        var otraEmpresa = await e.OportunidadAsync(gerente, cliente, 7000.00m, "USD");
        await e.MoverAAsync(otraSucursal, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId);
        await e.MoverAAsync(otraEmpresa, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId);

        var r = await e.ObtenerAsync("/api/v1/rep/crm-oportunidades", await LectorAsync(e));

        Assert.Equal(
            [("Contacto", "MXN", 1, 2417.63m), ("Contacto", "USD", 2, 300.30m), ("Propuesta", "USD", 0, 0m)],
            Filas(r).Select(f => (f.GetProperty("etapa").GetString()!, f.GetProperty("moneda").GetString()!, f.GetProperty("oportunidades").GetInt32(), f.GetProperty("importeEstimado").GetDecimal())));
        var t = r.Cuerpo.GetProperty("totales");
        Assert.Equal((3, 300.30m), (t.GetProperty("oportunidades").GetInt32(), t.GetProperty("importeEstimado").GetDecimal()));
        Assert.Equal("rep.crm.otras_monedas", Assert.Single(r.Cuerpo.GetProperty("avisos").EnumerateArray()).GetProperty("codigo").GetString());
    }

    [Fact(Timeout = 280_000)]
    public async Task FR_CRM_014_sin_compra_lista_solo_clientes_con_compra_anterior_y_ninguna_en_los_ultimos_N_dias()
    {
        var compras = new ComprasFalsas();
        using var e = await EscenarioEmbudo.CrearAsync(MySql, RutaDeMigracionesDelProducto, compras);
        var gerente = await e.GerenteOpAsync("gerente");
        _ = await e.TerceroOkAsync(gerente.Token, "Cliente A Nunca", roles: ["cliente"]);
        var borde = await e.TerceroOkAsync(gerente.Token, "Cliente B Borde", roles: ["cliente"]);
        var reciente = await e.TerceroOkAsync(gerente.Token, "Cliente C Reciente", roles: ["cliente"]);
        var antigua = await e.TerceroOkAsync(gerente.Token, "Cliente D Antigua", roles: ["cliente"]);
        var proveedor = await e.TerceroOkAsync(gerente.Token, "Proveedor E", roles: ["proveedor"]);
        compras.Ultimas[Guid.Parse(borde)] = new CompraDeTercero(Guid.CreateVersion7(), "F-B", Hoy.AddDays(-30), 123.45m, "USD");
        compras.Ultimas[Guid.Parse(reciente)] = new CompraDeTercero(Guid.CreateVersion7(), "F-C", Hoy.AddDays(-29), 50.00m, "USD");
        compras.Ultimas[Guid.Parse(antigua)] = new CompraDeTercero(Guid.CreateVersion7(), "F-D", Hoy.AddDays(-100), 67.89m, "USD");
        compras.Ultimas[Guid.Parse(proveedor)] = new CompraDeTercero(Guid.CreateVersion7(), "F-E", Hoy.AddDays(-200), 11.00m, "USD");
        var lector = await LectorAsync(e);

        var r = await e.ObtenerAsync("/api/v1/rep/crm-sin-compra?dias=30", lector);

        Assert.Equal(
            [("Cliente D Antigua", "2026-08-22", 100, "F-D", 67.89m), ("Cliente B Borde", "2026-10-31", 30, "F-B", 123.45m)],
            Filas(r).Select(f => (f.GetProperty("cliente").GetString()!, f.GetProperty("ultimaCompra").GetString()!, f.GetProperty("diasSinCompra").GetInt32(), f.GetProperty("folio").GetString()!, f.GetProperty("importe").GetDecimal())));
        Assert.Equal(2, r.Cuerpo.GetProperty("totales").GetProperty("clientes").GetInt32());
        Assert.All(compras.Alcances, a => Assert.Equal(new AlcanceDeCompras(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId), a));

        // N lo elige quien consulta: no hay valor por omisión.
        foreach (var consulta in new[] { "", "?dias=0", "?dias=3651", "?dias=abc" })
        {
            var mala = await e.ObtenerAsync("/api/v1/rep/crm-sin-compra" + consulta, lector);
            Assert.True(mala.Estado == HttpStatusCode.UnprocessableEntity, $"{consulta}: {mala.Texto}");
        }
    }

    [Fact(Timeout = 280_000)]
    public async Task FR_CRM_014_sin_ningun_modulo_de_compras_el_reporte_de_sin_compra_es_403_y_no_inventa_la_lista()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCrm.Ajustes, servicios: s => s.RemoveAll<IComprasDeTerceros>());

        var r = await e.ObtenerAsync("/api/v1/rep/crm-sin-compra?dias=30", await LectorAsync(e));

        Assert.Equal((HttpStatusCode.Forbidden, "core.modulo.deshabilitado"), (r.Estado, r.Codigo));
    }

    [Fact(Timeout = 280_000)]
    public async Task FR_CRM_014_por_vencer_cuenta_las_abiertas_de_hoy_a_hoy_mas_N_por_responsable()
    {
        using var e = await EscenarioEmbudo.CrearAsync(MySql, RutaDeMigracionesDelProducto, new ComprasFalsas());
        var ana = await e.VendedorAsync("ana");
        var beto = await e.VendedorAsync("beto");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Uno Ficticio");
        foreach (var dias in new[] { 0, 3, 7, 8 })
        {
            _ = await e.TareaOkAsync(ana, cliente, "Tarea ficticia", dias);
        }

        _ = await e.TareaOkAsync(beto, cliente, "Tarea ficticia", 2);
        var vencida = await e.TareaOkAsync(beto, cliente, "Tarea vencida", 1);
        await e.EjecutarAsync($"UPDATE crm_tarea SET fecha_compromiso = '2026-11-29' WHERE id = UUID_TO_BIN('{vencida}')");
        var cerrada = await e.TareaOkAsync(beto, cliente, "Tarea cerrada", 1);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/crm/tareas/{cerrada}/cerrar", beto.Token, new { resultado = "Listo", version = 1 })).Estado);
        var otraSucursal = await e.TareaOkAsync(beto, cliente, "Tarea de otra sucursal", 1);
        await e.EjecutarAsync($"UPDATE crm_tarea SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE id = UUID_TO_BIN('{otraSucursal}')");
        var lector = await LectorAsync(e);

        var r = await e.ObtenerAsync("/api/v1/rep/crm-por-vencer?dias=7", lector);

        Assert.Equal(
            [(ana.Id, 3, 1, "2026-11-30"), (beto.Id, 1, 0, "2026-12-02")],
            Filas(r).Select(f => (f.GetProperty("responsable").GetProperty("id").GetGuid(), f.GetProperty("actividades").GetInt32(), f.GetProperty("vencenHoy").GetInt32(), f.GetProperty("proximoVencimiento").GetString()!)));
        var t = r.Cuerpo.GetProperty("totales");
        Assert.Equal((2, 4, 1), (t.GetProperty("responsables").GetInt32(), t.GetProperty("actividades").GetInt32(), t.GetProperty("vencenHoy").GetInt32()));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await e.ObtenerAsync("/api/v1/rep/crm-por-vencer", lector)).Estado);
    }

    [Fact(Timeout = 280_000)]
    public async Task BR_CORE_003_sin_rep_crm_consultar_es_403_y_con_CRM_apagado_no_se_listan()
    {
        using var e = await EscenarioEmbudo.CrearAsync(MySql, RutaDeMigracionesDelProducto, new ComprasFalsas());
        var lector = await LectorAsync(e);
        var sinPermiso = await EscenarioCatalogo.UsuarioAsync(e, "rep-nada", "crm.actividad.consultar_todas", "rep.ventas.consultar");
        string[] reportes = ["crm-oportunidades", "crm-sin-compra?dias=30", "crm-por-vencer?dias=7"];
        foreach (var reporte in reportes)
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/rep/" + reporte, sinPermiso)).Estado);
            Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync("/api/v1/rep/" + reporte, lector)).Estado);
        }

        Assert.Empty(await DeCrmAsync(e, sinPermiso));
        Assert.Equal(["crm-oportunidades", "crm-por-vencer", "crm-sin-compra"], await DeCrmAsync(e, lector));

        await ModulosApagados.DeshabilitarAsync(e, "crm");

        Assert.Empty(await DeCrmAsync(e, lector));
        foreach (var reporte in reportes)
        {
            var r = await e.ObtenerAsync("/api/v1/rep/" + reporte, lector);
            Assert.Equal((HttpStatusCode.Forbidden, "core.modulo.deshabilitado"), (r.Estado, r.Codigo));
        }
    }

    private static async Task<List<string>> DeCrmAsync(EscenarioDeSesion e, string token) =>
    [
        .. (await e.ObtenerAsync("/api/v1/rep", token)).Cuerpo.GetProperty("datos").EnumerateArray().Where(x => x.GetProperty("grupo").GetString() == "CRM")
            .Select(x => x.GetProperty("reporte").GetString()!).Order(StringComparer.Ordinal),
    ];
}
