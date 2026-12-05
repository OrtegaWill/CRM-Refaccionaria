using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Compras;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Crm;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>
/// <c>pruebas-integracion.md</c> §4, PI-PLA-01 a PI-PLA-03 (IT-128): el producto es una plataforma. Los módulos se apagan por la API y todo lo demás es real
/// (sin sustitutos de FIN ni de INV). La parte de «ninguna pantalla» es de la interfaz y no se comprueba aquí. Datos ficticios.
/// </summary>
public sealed class PlataformaSinExtensionesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 300_000)]
    public async Task PI_PLA_01_ferreteria_sin_automotriz_ni_taller_opera_catalogo_inventario_compras_ventas_caja_y_credito_y_niega_sus_rutas()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        await e.DeshabilitarAsync("tal", "aut");

        // Catálogo.
        var tornillo = await e.ProductoAsync(m.T, "FERRE-1", 100m);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"/api/v1/cat/conceptos/{tornillo}", m.T.Admin)).Estado);

        // Compras e inventario: la existencia nace de una recepción.
        var comprador = await EscenarioFinanzas.UsuarioFinAsync(e, "comprador", [.. EscenarioInventarios.Todos, .. EscenarioTerceros.Todos, .. MarcoDeCompras.PermisosDeCom]);
        await e.SerieAsync(comprador, "com.compra");
        await e.SerieAsync(comprador, "com.recepcion");
        var proveedor = await e.TerceroOkAsync(comprador, "Proveedor Ferretero Ficticio", roles: ["proveedor"]);
        var compra = Guid.CreateVersion7();
        var linea = Guid.CreateVersion7();
        var pedida = await e.PublicarAsync(
            "/api/v1/com/compras", comprador,
            new { compraId = compra, proveedorId = proveedor, documentoProveedor = "FAC-F1", almacenId = m.T.Almacen, lineas = new[] { MarcoDeCompras.LineaDeCompra(linea, tornillo, 10m, 40m) } });
        Assert.True(pedida.Estado == HttpStatusCode.Created, pedida.Texto);
        var recibida = await e.PublicarAsync($"/api/v1/com/compras/{compra}/recepciones", comprador, MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), linea.ToString(), 10m));
        Assert.True(recibida.Estado == HttpStatusCode.Created, recibida.Texto);
        Assert.Equal(10m, await e.ExistenciaAsync(tornillo, m.T.Almacen));

        // Ventas y caja.
        await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        var contado = EscenarioVentas.NuevoId();
        var cobrada = await e.ConClaveAsync(
            HttpMethod.Post, "/api/v1/pos/ventas", m.Cajero,
            new { documentoId = contado, lineas = new[] { new { lineaId = Guid.CreateVersion7(), conceptoId = tornillo, cantidad = 2m } }, totalEsperado = 200m, aCredito = false, pagos = new[] { MarcoDeCobro.Pago("efectivo", 200m) } },
            Guid.NewGuid().ToString());
        Assert.True(cobrada.Estado == HttpStatusCode.Created, cobrada.Texto);
        Assert.Equal(8m, await e.ExistenciaAsync(tornillo, m.T.Almacen));
        Assert.Equal(1, await e.ContarAsync("pos_pago", $"pagado_id = UUID_TO_BIN('{contado}')"));

        // Crédito.
        var cliente = await e.ClienteAsync(m.T, "Cliente Ferretero Ficticio");
        var fin = await EscenarioFinanzas.UsuarioFinAsync(e, "credito");
        await e.LineaOkAsync(fin, cliente, 1000m, 30);
        var aCredito = await e.CalcularYVenderAsync(m.T.Admin, EscenarioVentas.NuevoId(), [new(tornillo, 3m)], cliente, aCredito: true);
        Assert.True(aCredito.Estado == HttpStatusCode.Created, aCredito.Texto);
        Assert.Equal(5m, await e.ExistenciaAsync(tornillo, m.T.Almacen));
        Assert.Equal(1, await e.ContarAsync("fin_documento_cobrar", $"tercero_id = UUID_TO_BIN('{cliente}')"));

        // Nada automotriz ni de taller disponible (TAL todavía no publica rutas: si llega a publicarlas, quedan cubiertas).
        Assert.True(await e.ExigirRutasNegadasAsync(m.T.Admin, "aut") > 10);
        _ = await e.ExigirRutasNegadasAsync(m.T.Admin, "tal");
    }

    /// <summary>
    /// <c>pruebas-integracion.md</c> §4, PI-PLA-02 (IT-169): empresa de servicios sin inventarios. Ya cubierta aquí; no hace falta otra prueba.
    /// </summary>
    [Fact(Timeout = 300_000)]
    public async Task PI_PLA_02_empresa_de_servicios_sin_inventarios_vende_servicios_y_conceptos_sin_validar_existencias()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync(conAlmacenDeVenta: false);
        await e.DeshabilitarAsync("tal", "com", "inv");
        var servicio = await e.ProductoAsync(t, "SERV-1", 100m, tipo: "servicio");
        var concepto = await e.ProductoAsync(t, "SINEXIST-1", 50m);

        var id = EscenarioVentas.NuevoId();
        var venta = await e.CalcularYVenderAsync(t.Admin, id, [new(servicio, 2m), new(concepto, 7m)]);

        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
        Assert.Equal(550m, venta.Cuerpo.GetProperty("total").GetDecimal());
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{id}')"));
        Assert.Equal(2, await e.ContarAsync("ven_documento_linea", $"documento_id = UUID_TO_BIN('{id}')"));
        Assert.Equal(0, await e.ContarAsync("inv_movimiento"));
        Assert.Equal(0, await e.ContarAsync("inv_saldo"));
        Assert.True(await e.ExigirRutasNegadasAsync(t.Admin, "inv") > 10);
        Assert.True(await e.ExigirRutasNegadasAsync(t.Admin, "com") > 5);
    }

    [Fact(Timeout = 300_000)]
    public async Task PI_PLA_03_AC_CRM_03_solo_terceros_y_crm_interacciones_y_tareas_funcionan_y_lo_demas_queda_negado()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCrm.Ajustes);
        string[] apagados = ["tal", "fis", "pos", "rep", "com", "ven", "fin", "aut", "inv"];
        await e.DeshabilitarAsync(apagados);
        Assert.Equal(apagados.Length, await e.ContarAsync("core_modulo_habilitado", "habilitado = 0"));
        // CAT queda encendido: TER lo requiere desde DEC-115 punto 3 (migración core/0006), así que «solo terceros y CRM» incluye el catálogo.
        var sinCatalogo = await e.PublicarAsync("/api/v1/core/modulos/cat/deshabilitar", await e.TokenDeAsync("modulos"));
        Assert.Equal("core.modulo.requerido_por", sinCatalogo.Codigo);
        Assert.Equal(["ter"], sinCatalogo.Cuerpo.GetProperty("detalle").EnumerateArray().Select(d => d.GetProperty("campo").GetString()));
        var ana = await e.VendedorAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente de Relación Ficticio");

        var interaccion = await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = cliente, tipo = "llamada", resumen = "Pidió una visita" });
        Assert.True(interaccion.Estado == HttpStatusCode.Created, interaccion.Texto);
        var tarea = await e.TareaOkAsync(ana, cliente, "Programar la visita", 1);
        var pendientes = await e.ObtenerAsync("/api/v1/crm/pendientes", ana.Token);
        var cerrada = await e.PublicarAsync($"/api/v1/crm/tareas/{tarea}/cerrar", ana.Token, new { resultado = "Visita hecha", version = 1 });

        Assert.Equal(HttpStatusCode.OK, pendientes.Estado);
        Assert.True(cerrada.Estado == HttpStatusCode.OK, cerrada.Texto);
        Assert.Equal(1, (await e.ObtenerAsync($"/api/v1/crm/interacciones?terceroId={cliente}", ana.Token)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"/api/v1/crm/tareas/{tarea}", ana.Token)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"/api/v1/ter/terceros/{cliente}", ana.Token)).Estado);
        foreach (var modulo in new[] { "inv", "ven", "pos", "fin" })
        {
            Assert.True(await e.ExigirRutasNegadasAsync(ana.Token, modulo) > 0, modulo);
        }

        // Las lecturas históricas de VEN siguen sin el módulo (DEC-212): el canal ya no las niega por módulo.
        Assert.NotEqual("core.modulo.deshabilitado", (await e.ObtenerAsync("/api/v1/ven/documentos", ana.Token)).Codigo);
    }
}
