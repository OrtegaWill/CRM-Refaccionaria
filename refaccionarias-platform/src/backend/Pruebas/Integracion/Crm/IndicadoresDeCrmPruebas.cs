using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Crm;

/// <summary>
/// SPEC-CRM-002 §5 y §6 puntos 5 y 6, FR-CRM-014 (IT-435): <c>oportunidadesPorEtapa</c> y <c>clientesSinCompra</c> en <c>GET /indicadores</c>. N lo elige quien consulta, sin valor por omisión.
/// Hoy de las pruebas: 2026-11-30. Rutas, fechas y totales con literales propios (L4). Datos ficticios.
/// </summary>
public sealed class IndicadoresDeCrmPruebas(MySqlDesechable mysql) : PruebaDeCrm(mysql)
{
    private static readonly DateOnly Hoy = new(2026, 11, 30);

    private static string Ruta(EscenarioDeSesion e, string extra = "") => $"/api/v1/crm/indicadores?desde={e.Dia(-30)}&hasta={e.Dia(0)}{extra}";

    private static CompraDeTercero Compra(DateOnly fecha, string folio) => new(Guid.NewGuid(), folio, fecha, 123.45m, "MXN");

    [Fact(Timeout = 180_000)]
    public async Task FR_CRM_014_las_oportunidades_por_etapa_cuentan_solo_abiertas_de_la_sucursal_por_etapa()
    {
        using var e = await EscenarioEmbudo.CrearAsync(MySql, RutaDeMigracionesDelProducto, new ComprasFalsas());
        var config = await e.ConfiguradorAsync("config");
        var et = await e.EtapasAsync(config);
        var gerente = await e.GerenteOpAsync("gerente");
        var ana = await e.VendedorOpAsync("ana");
        var cliente = await e.NuevoTerceroAsync(gerente, "Cliente Uno Ficticio");
        await e.OportunidadAsync(gerente, cliente, 10m, "MXN");
        await e.OportunidadAsync(ana, cliente, 20m, "USD");
        var avanzada = await e.OportunidadAsync(gerente, cliente, 30m, "MXN");
        await e.AvanzarAsync(gerente, avanzada, et.Propuesta, 50);
        await e.GanarAsync(gerente, await e.OportunidadAsync(gerente, cliente, 40m, "MXN"));
        await e.PerderAsync(gerente, await e.OportunidadAsync(gerente, cliente, 50m, "MXN"));
        var ajena = await e.OportunidadAsync(gerente, cliente, 60m, "MXN");
        await e.MoverAAsync(ajena, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId);

        var r = await e.ObtenerAsync(Ruta(e), gerente.Token);

        Assert.Equal(HttpStatusCode.OK, r.Estado);
        var porEtapa = r.Cuerpo.GetProperty("oportunidadesPorEtapa").EnumerateArray().Select(x => (x.GetProperty("etapa").GetProperty("nombre").GetString(), x.GetProperty("oportunidades").GetInt32())).ToList();
        Assert.Equal([("Contacto", 2), ("Propuesta", 1)], porEtapa);
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_CRM_304_sin_N_no_se_calcula_ni_se_llama_a_compras_y_un_N_invalido_se_rechaza_sin_llamar()
    {
        var compras = new ComprasFalsas();
        using var e = await EscenarioEmbudo.CrearAsync(MySql, RutaDeMigracionesDelProducto, compras);
        var gerente = await e.GerenteOpAsync("gerente");
        _ = await e.NuevoTerceroAsync(gerente, "Cliente Uno Ficticio");

        var sinN = await e.ObtenerAsync(Ruta(e), gerente.Token);
        var cero = await e.ObtenerAsync(Ruta(e, "&diasSinCompra=0"), gerente.Token);
        var negativo = await e.ObtenerAsync(Ruta(e, "&diasSinCompra=-5"), gerente.Token);
        var texto = await e.ObtenerAsync(Ruta(e, "&diasSinCompra=abc"), gerente.Token);
        var enorme = await e.ObtenerAsync(Ruta(e, "&diasSinCompra=2000000000"), gerente.Token);

        Assert.Equal(HttpStatusCode.OK, sinN.Estado);
        Assert.Equal(JsonValueKind.Null, sinN.Cuerpo.GetProperty("clientesSinCompra").ValueKind);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (cero.Estado, cero.Codigo));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (enorme.Estado, enorme.Codigo));
        Assert.Equal(HttpStatusCode.BadRequest, negativo.Estado);
        Assert.Equal(HttpStatusCode.BadRequest, texto.Estado);
        Assert.Empty(compras.Alcances);
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_CRM_305_y_306_sin_compra_es_nunca_compro_o_la_ultima_fue_hace_N_dias_o_mas_solo_clientes_y_con_el_alcance_de_la_sesion()
    {
        var compras = new ComprasFalsas();
        using var e = await EscenarioEmbudo.CrearAsync(MySql, RutaDeMigracionesDelProducto, compras);
        var gerente = await e.GerenteOpAsync("gerente");
        var nunca = await e.TerceroOkAsync(gerente.Token, "Cliente A Nunca", roles: ["cliente"]);
        var enElBorde = await e.TerceroOkAsync(gerente.Token, "Cliente B Borde", roles: ["cliente"]);
        var reciente = await e.TerceroOkAsync(gerente.Token, "Cliente C Reciente", roles: ["cliente"]);
        var antigua = await e.TerceroOkAsync(gerente.Token, "Cliente D Antigua", roles: ["cliente"]);
        var proveedor = await e.TerceroOkAsync(gerente.Token, "Proveedor E Sin Compra", roles: ["proveedor"]);
        compras.Ultimas[Guid.Parse(enElBorde)] = Compra(Hoy.AddDays(-10), "F-B");
        compras.Ultimas[Guid.Parse(reciente)] = Compra(Hoy.AddDays(-9), "F-C");
        compras.Ultimas[Guid.Parse(antigua)] = Compra(Hoy.AddDays(-100), "F-D");

        var r = await e.ObtenerAsync(Ruta(e, "&diasSinCompra=10"), gerente.Token);

        Assert.Equal(HttpStatusCode.OK, r.Estado);
        var sin = r.Cuerpo.GetProperty("clientesSinCompra");
        Assert.Equal((10, 3), (sin.GetProperty("dias").GetInt32(), sin.GetProperty("total").GetInt32()));
        var filas = sin.GetProperty("elementos").EnumerateArray().ToList();
        Assert.Equal([nunca, enElBorde, antigua], filas.Select(f => f.GetProperty("terceroId").GetString()));
        Assert.Equal(JsonValueKind.Null, filas[0].GetProperty("ultimaCompra").ValueKind);
        Assert.Equal(("F-B", "2026-11-20", 123.45m, "MXN"), (filas[1].GetProperty("ultimaCompra").GetProperty("folio").GetString(), filas[1].GetProperty("ultimaCompra").GetProperty("fecha").GetString(),
            filas[1].GetProperty("ultimaCompra").GetProperty("total").GetDecimal(), filas[1].GetProperty("ultimaCompra").GetProperty("moneda").GetString()));
        Assert.DoesNotContain(proveedor, r.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain(reciente, r.Texto, StringComparison.Ordinal);
        Assert.NotEmpty(compras.Alcances);
        Assert.All(compras.Alcances, a => Assert.Equal(new AlcanceDeCompras(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId), a));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_CRM_307_el_paginado_de_clientes_sin_compra_es_estable_y_su_total_es_el_de_todas_las_paginas()
    {
        using var e = await EscenarioEmbudo.CrearAsync(MySql, RutaDeMigracionesDelProducto, new ComprasFalsas());
        var gerente = await e.GerenteOpAsync("gerente");
        var ids = new List<string>();
        foreach (var nombre in new[] { "Cliente 1", "Cliente 2", "Cliente 3" })
        {
            ids.Add(await e.TerceroOkAsync(gerente.Token, nombre, roles: ["cliente"]));
        }

        var primera = await e.ObtenerAsync(Ruta(e, "&diasSinCompra=30&pagina=1&tamano=2"), gerente.Token);
        var segunda = await e.ObtenerAsync(Ruta(e, "&diasSinCompra=30&pagina=2&tamano=2"), gerente.Token);

        Assert.Equal(3, primera.Cuerpo.GetProperty("clientesSinCompra").GetProperty("total").GetInt32());
        Assert.Equal(3, segunda.Cuerpo.GetProperty("clientesSinCompra").GetProperty("total").GetInt32());
        var nombres = primera.Cuerpo.GetProperty("clientesSinCompra").GetProperty("elementos").EnumerateArray().Concat(segunda.Cuerpo.GetProperty("clientesSinCompra").GetProperty("elementos").EnumerateArray())
            .Select(x => x.GetProperty("nombre").GetString()).ToList();
        Assert.Equal(["Cliente 1", "Cliente 2", "Cliente 3"], nombres);
        Assert.Equal(1, segunda.Cuerpo.GetProperty("clientesSinCompra").GetProperty("elementos").GetArrayLength());
    }
}
