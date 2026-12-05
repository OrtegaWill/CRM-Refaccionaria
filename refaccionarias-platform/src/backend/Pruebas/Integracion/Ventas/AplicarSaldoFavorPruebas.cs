using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>Aplicar el saldo a favor del cliente a un documento (SPEC-VEN-003 §5.1; IT-050 parte 2). Datos ficticios; los códigos y las rutas van con literales propios (L4).</summary>
public sealed class AplicarSaldoFavorPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static string Ruta(string doc) => $"/api/v1/ven/documentos/{doc}/aplicar-saldo-favor";

    private static async Task GenerarSaldoAsync(MundoDeCorrecciones m, string producto, string cliente)
    {
        var doc = await m.VenderAsync([new(producto, 1m)], cliente);
        await m.CobrarAsync(doc, 100m);
        var linea = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{doc}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var r = await m.DevolverAutorizadaAsync(doc, [EscenarioCorrecciones.Linea(linea, 1m)], "saldoFavor");
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_VEN_52_AC_VEN003_aplicar_el_saldo_a_favor_usa_el_mas_antiguo_primero_sin_pasar_del_saldo_del_documento_ni_del_cliente()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = m.E;
        var p = await m.E.ProductoAsync(m.T, "SF-1", 100m, existencia: 30m);
        var cliente = await m.E.ClienteAsync(m.T, "Cliente con saldo");
        await GenerarSaldoAsync(m, p, cliente);
        await GenerarSaldoAsync(m, p, cliente);
        Assert.Equal(200m, await m.SaldoFavorAsync(cliente));
        var destino = await m.VenderAsync([new(p, 3m)], cliente);
        var version = await m.VersionAsync(destino);

        var primera = await m.E.ConClaveAsync(HttpMethod.Post, Ruta(destino), m.Cajero, new { aplicacionId = EscenarioVentas.NuevoId(), importe = 150m, version }, null);

        Assert.True(primera.Estado == HttpStatusCode.OK, primera.Texto);
        Assert.Equal((150m, 150m, 50m, false, version + 1), (
            primera.Cuerpo.GetProperty("aplicado").GetDecimal(), primera.Cuerpo.GetProperty("saldoPorPagar").GetDecimal(), primera.Cuerpo.GetProperty("saldoFavorRestante").GetDecimal(),
            primera.Cuerpo.GetProperty("pagado").GetBoolean(), primera.Cuerpo.GetProperty("version").GetInt32()));
        Assert.Equal(50m, await m.SaldoFavorAsync(cliente));
        var saldos = (await m.E.EnProcesoAsync(m.Cajero, async s => Plataforma.Compartido.Resultado.Correcto(await Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Plataforma.Finanzas.Contratos.ISaldosFavor>(s).ConsultarAsync(Guid.Parse(cliente), CancellationToken.None)))).Valor.Saldos;
        Assert.Equal([0m, 50m], saldos.OrderBy(x => x.CreadoEn).Select(x => x.Saldo));
        Assert.Equal(1, await m.E.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{destino}') AND importe_saldo_favor = 150.00 AND saldo_por_pagar = 150.00"));
        Assert.Equal(1, await m.E.ContarAsync("syn_bandeja_salida", "tipo = 'ven.documento.saldo_actualizado' AND cuerpo LIKE '%saldoFavor%'"));
        Assert.Equal(0, await m.E.ContarAsync("pos_pago"));

        // Más que el saldo del documento, y más que el saldo del cliente: ni una moneda de más, y el error dice cuánto hay.
        version = await m.VersionAsync(destino);
        var masQueElDocumento = await m.E.ConClaveAsync(HttpMethod.Post, Ruta(destino), m.Cajero, new { aplicacionId = EscenarioVentas.NuevoId(), importe = 160m, version }, null);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.documento.pago_excede_saldo"), (masQueElDocumento.Estado, masQueElDocumento.Codigo));
        var masQueElCliente = await m.E.ConClaveAsync(HttpMethod.Post, Ruta(destino), m.Cajero, new { aplicacionId = EscenarioVentas.NuevoId(), importe = 100m, version }, null);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.saldo_favor.insuficiente"), (masQueElCliente.Estado, masQueElCliente.Codigo));
        Assert.Equal(50m, masQueElCliente.Cuerpo.GetProperty("disponible").GetDecimal());
        Assert.Equal(50m, await m.SaldoFavorAsync(cliente));

        // Repetir el mismo aplicacionId con otra clave: 409 con el registro, y no se aplica otra vez.
        var id = EscenarioVentas.NuevoId();
        var buena = await m.E.ConClaveAsync(HttpMethod.Post, Ruta(destino), m.Cajero, new { aplicacionId = id, importe = 50m, version }, null);
        Assert.Equal(HttpStatusCode.OK, buena.Estado);
        var repetida = await m.E.ConClaveAsync(HttpMethod.Post, Ruta(destino), m.Cajero, new { aplicacionId = id, importe = 50m, version }, null);
        Assert.Equal((HttpStatusCode.Conflict, "ven.aplicacion.ya_registrada"), (repetida.Estado, repetida.Codigo));
        Assert.Equal(0m, await m.SaldoFavorAsync(cliente));
        Assert.Equal(100m, await m.E.ConsultarEscalarAsync<decimal>($"SELECT saldo_por_pagar FROM ven_documento WHERE id = UUID_TO_BIN('{destino}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN003_aplicar_el_saldo_no_usa_el_de_otro_cliente_ni_el_publico_en_general_y_publica_pagado_al_llegar_a_cero()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = m.E;
        var p = await m.E.ProductoAsync(m.T, "SF-2", 100m, existencia: 30m);
        var rico = await m.E.ClienteAsync(m.T, "Cliente con saldo");
        var pobre = await m.E.ClienteAsync(m.T, "Cliente sin saldo");
        await GenerarSaldoAsync(m, p, rico);

        var deOtro = await m.VenderAsync([new(p, 1m)], pobre);
        var ajeno = await m.E.ConClaveAsync(HttpMethod.Post, Ruta(deOtro), m.Cajero, new { aplicacionId = EscenarioVentas.NuevoId(), importe = 100m, version = await m.VersionAsync(deOtro) }, null);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.saldo_favor.insuficiente"), (ajeno.Estado, ajeno.Codigo));
        Assert.Equal(0m, ajeno.Cuerpo.GetProperty("disponible").GetDecimal());
        Assert.Equal(100m, await m.SaldoFavorAsync(rico));

        var mostrador = await m.VenderAsync([new(p, 1m)]);
        var sinCliente = await m.E.ConClaveAsync(HttpMethod.Post, Ruta(mostrador), m.Cajero, new { aplicacionId = EscenarioVentas.NuevoId(), importe = 100m, version = await m.VersionAsync(mostrador) }, null);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.saldo_favor.cliente_no_identificado"), (sinCliente.Estado, sinCliente.Codigo));

        var propio = await m.VenderAsync([new(p, 1m)], rico);
        var obsoleta = await m.E.ConClaveAsync(HttpMethod.Post, Ruta(propio), m.Cajero, new { aplicacionId = EscenarioVentas.NuevoId(), importe = 100m, version = 99 }, null);
        Assert.Equal((HttpStatusCode.Conflict, "core.version_obsoleta"), (obsoleta.Estado, obsoleta.Codigo));
        var completa = await m.E.ConClaveAsync(HttpMethod.Post, Ruta(propio), m.Cajero, new { aplicacionId = EscenarioVentas.NuevoId(), importe = 100m, version = await m.VersionAsync(propio) }, null);
        Assert.True(completa.Estado == HttpStatusCode.OK, completa.Texto);
        Assert.True(completa.Cuerpo.GetProperty("pagado").GetBoolean());
        Assert.Equal(1, await m.E.ContarAsync("syn_bandeja_salida", "tipo = 'ven.documento.pagado' AND cuerpo LIKE '%saldoFavor%'"));
        var sinSaldo = await m.E.ConClaveAsync(HttpMethod.Post, Ruta(propio), m.Cajero, new { aplicacionId = EscenarioVentas.NuevoId(), importe = 1m, version = await m.VersionAsync(propio) }, null);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.documento.sin_saldo"), (sinSaldo.Estado, sinSaldo.Codigo));
    }
}
