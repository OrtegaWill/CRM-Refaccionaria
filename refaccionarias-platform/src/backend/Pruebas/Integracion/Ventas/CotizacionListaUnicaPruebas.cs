using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-342 (H1 de precios, BR-CAT-007): un documento usa una sola lista y una sola forma de precio. Al convertir una cotización, las líneas nuevas salen de la lista cotizada;
/// un documento cuyas copias mezclan impuesto incluido y desglosado se rechaza. Datos ficticios.
/// </summary>
public sealed class CotizacionListaUnicaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/ven/cotizaciones";

    private sealed record Mundo(EscenarioDeSesion E, Tienda T, string Vendedor, string Cliente, string Producto, string Cotizacion, string Linea);

    /// <summary>Una cotización de una pieza a 100 con impuesto incluido, para un cliente sin lista propia (rige la de mostrador).</summary>
    private async Task<Mundo> CotizadoAsync()
    {
        var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var serie = await e.PublicarAsync("/api/v1/core/series", t.Admin, new { tipoDocumento = "ven.cotizacion", prefijo = "S1C-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        await e.ParametroAsync(t.Admin, "ven.cotizacion_vigencia_dias", "sucursal", "30");
        var vendedor = await e.UsuarioConLimitesAsync("vendedor", [.. EscenarioVentas.PermisosDeVender, "ven.cotizacion.crear"]);
        var cliente = await e.ClienteAsync(t, "Cliente Ficticio de Una Lista");
        var producto = await e.ProductoAsync(t, "LUN-1", 100m, existencia: 20m);
        var id = EscenarioVentas.NuevoId();
        var creada = await e.PublicarAsync(
            Ruta, vendedor, new { cotizacionId = id, clienteId = cliente, lineas = new[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = producto, cantidad = 1m } }, totalEsperado = 100m });
        Assert.True(creada.Estado == HttpStatusCode.Created, creada.Texto);
        return new Mundo(e, t, vendedor, cliente, producto, id, creada.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!);
    }

    /// <summary>La línea nueva va primero: el encabezado no puede depender del orden.</summary>
    private static object[] LineasConUnaNueva(Mundo m) =>
    [
        new { lineaId = EscenarioVentas.NuevoId(), conceptoId = m.Producto, cantidad = 1m },
        new { lineaId = EscenarioVentas.NuevoId(), conceptoId = m.Producto, cantidad = 1m, cotizacionLineaId = m.Linea },
    ];

    private static Task<RespuestaHttp> CalcularAsync(Mundo m, object[] lineas) =>
        m.E.PublicarAsync("/api/v1/ven/precios/calcular", m.Vendedor, new { cotizacionId = m.Cotizacion, lineas });

    private static Task<RespuestaHttp> VenderAsync(Mundo m, object[] lineas, decimal total) =>
        m.E.PublicarAsync("/api/v1/ven/documentos", m.Vendedor, new { documentoId = EscenarioVentas.NuevoId(), cotizacionId = m.Cotizacion, lineas, totalEsperado = total, aCredito = false });

    [Fact(Timeout = 300_000)]
    public async Task BR_CAT_007_al_convertir_la_linea_nueva_usa_la_lista_cotizada_aunque_el_cliente_ya_tenga_otra_desglosada()
    {
        var m = await CotizadoAsync();
        using var e = m.E;
        var otra = await e.PublicarAsync("/api/v1/cat/listas-precio", m.T.Admin, new { clave = "DESG", nombre = "Lista desglosada ficticia", impuestoIncluido = false });
        Assert.True(otra.Estado == HttpStatusCode.Created, otra.Texto);
        var precio = await e.PrecioAsync(m.T.Admin, m.Producto, otra.Propiedad("id")!, 70m);
        Assert.True(precio.Estado == HttpStatusCode.Created, precio.Texto);
        var asignada = await e.ReemplazarAsync(
            $"/api/v1/ter/terceros/{m.Cliente}/condiciones", m.T.Admin, new { cliente = new { listaPrecioId = otra.Propiedad("id"), version = 0 }, motivo = "Acuerdo comercial de prueba" });
        Assert.True(asignada.Estado == HttpStatusCode.OK, asignada.Texto);

        var calculo = await CalcularAsync(m, LineasConUnaNueva(m));
        Assert.True(calculo.Estado == HttpStatusCode.OK, calculo.Texto);
        Assert.True(calculo.Cuerpo.GetProperty("preciosConImpuesto").GetBoolean());
        Assert.All(calculo.Cuerpo.GetProperty("lineas").EnumerateArray(), l => Assert.Equal((m.T.Lista, 100m), (l.GetProperty("listaPrecioId").GetString(), l.GetProperty("precioLista").GetDecimal())));

        var venta = await VenderAsync(m, LineasConUnaNueva(m), 200m);
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
        Assert.Equal(2, await e.ContarAsync("ven_documento_linea", $"lista_precio_id = UUID_TO_BIN('{m.T.Lista}')"));
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"precios_con_impuesto = 1 AND lista_precio_id = UUID_TO_BIN('{m.T.Lista}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CAT_007_si_la_lista_cotizada_cambio_de_forma_no_se_mezcla_con_una_linea_nueva_y_lo_cotizado_solo_si_se_vende()
    {
        var m = await CotizadoAsync();
        using var e = m.E;
        var editada = await e.ReemplazarAsync($"/api/v1/cat/listas-precio/{m.T.Lista}", m.T.Admin, new { impuestoIncluido = false, version = 1 });
        Assert.True(editada.Estado == HttpStatusCode.OK, editada.Texto);

        var calculo = await CalcularAsync(m, LineasConUnaNueva(m));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (calculo.Estado, calculo.Codigo));
        Assert.Contains("BR-CAT-007", calculo.Texto, StringComparison.Ordinal);
        var venta = await VenderAsync(m, LineasConUnaNueva(m), 216m);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (venta.Estado, venta.Codigo));
        Assert.Equal(0, await e.ContarAsync("ven_documento"));

        // Lo cotizado conserva su copia: solo, se vende como se cotizó.
        var firme = await VenderAsync(m, [new { lineaId = EscenarioVentas.NuevoId(), conceptoId = m.Producto, cantidad = 1m, cotizacionLineaId = m.Linea }], 100m);
        Assert.True(firme.Estado == HttpStatusCode.Created, firme.Texto);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CAT_007_por_origen_dos_copias_firmes_con_formas_distintas_se_rechazan()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "LUN-2", 116m, existencia: 5m);
        var cliente = await e.ClienteAsync(t, "Cliente Ficticio por Origen");
        ImpuestoFirme[] iva = [new("IVA16", "IVA 16 %", 16m)];
        var incluida = new CopiaFirme(Guid.Parse(t.Lista), 116m, null, "ninguno", 0m, true, iva);
        LineaPorCalcularDeOrigen Linea(CopiaFirme? firme) => new(Guid.CreateVersion7(), Guid.Parse(producto), 1m, null, null, null, firme);

        // Dos copias firmes, y una firme contra una de la lista de hoy.
        LineaPorCalcularDeOrigen[][] mezclas = [[Linea(incluida), Linea(incluida with { PreciosConImpuesto = false })], [Linea(incluida with { PreciosConImpuesto = false }), Linea(null)]];
        foreach (var lineas in mezclas)
        {
            var r = await e.EnProcesoAsync(t.Admin, s => s.GetRequiredService<ICalculoPorOrigen>().CalcularAsync(new CalcularPorOrigenPeticion(Guid.Parse(cliente), lineas, false), CancellationToken.None));
            Assert.Equal("core.datos_invalidos", r.Error?.Codigo);
        }
    }
}
