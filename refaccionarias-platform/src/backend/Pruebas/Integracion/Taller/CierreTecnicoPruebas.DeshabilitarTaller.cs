using System.Net;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Transversales;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-582 (PI-TAL-10; AC-CORE-08; FR-CORE-015, BR-CORE-008): deshabilitar el taller con órdenes entregadas. No se abren órdenes nuevas, la historia sigue visible (lectura histórica, DEC-212) y
/// ni el documento de venta originado en la orden ni el inventario cambian. Literales del contrato escritos aquí (L4); datos ficticios.
/// </summary>
public sealed partial class CierreTecnicoPruebas
{
    [Fact(Timeout = 300_000)]
    public async Task PI_TAL_10_AC_CORE_08_deshabilitar_el_taller_con_ordenes_entregadas_conserva_la_historia_y_los_documentos()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        var x = c.X;
        var quien = await EntregadoresAsync(e);
        var caja = await CajaAsync(e, x.T);
        _ = await AnticipoAsync(e, caja, x.M.Cliente, x.Orden, 750m);
        var documento = await CerradaAsync(c);
        var entregada = await EntregarAsync(c, quien.Asesor, 1500m);
        Assert.True(entregada.Estado == HttpStatusCode.OK, entregada.Texto);

        var vendedor = await e.UsuarioConLimitesAsync("vendedor", [.. EscenarioVentas.Todos, "rep.ventas.consultar"]); // AC-VEN-T10: lee una venta de otro
        var folio = (await e.ObtenerAsync(Orden(x), x.M.Asesor)).Propiedad("folio")!;
        var rutaDocumento = $"/api/v1/ven/documentos/{documento}";
        var historia = new[] { Orden(x), $"{Orden(x)}/bitacora", $"{Orden(x)}/recepcion", $"{Orden(x)}/lineas", $"{Orden(x)}/autorizaciones", $"{Orden(x)}/actividades" };
        var antes = new List<string>();
        foreach (var ruta in historia)
        {
            var r = await e.ObtenerAsync(ruta, x.Jefe);
            Assert.True(r.Estado == HttpStatusCode.OK, ruta + " " + r.Texto);
            antes.Add(r.Texto);
        }

        var documentoAntes = await e.ObtenerAsync(rutaDocumento, vendedor);
        Assert.True(documentoAntes.Estado == HttpStatusCode.OK, documentoAntes.Texto);
        var ordenes = await e.ContarAsync("tal_orden");
        var documentos = await e.ContarAsync("ven_documento");
        var movimientos = await e.ContarAsync("inv_movimiento");

        await e.DeshabilitarAsync("tal");

        // Sin órdenes nuevas: la apertura y todo lo que no es lectura histórica responden 403.
        var nueva = await x.M.AbrirAsync();
        Assert.Equal((HttpStatusCode.Forbidden, "core.modulo.deshabilitado"), (nueva.Estado, nueva.Codigo));
        Assert.True(await e.ExigirRutasNegadasAsync(x.Jefe, "tal") > 0);
        Assert.Equal(ordenes, await e.ContarAsync("tal_orden"));

        // La historia sigue visible: en la ficha del cliente y en cada parte de la orden, igual que antes.
        var delCliente = await e.ObtenerAsync($"{EscenarioTaller.Ruta}?clienteId={x.M.Cliente}", x.M.Asesor);
        Assert.True(delCliente.Estado == HttpStatusCode.OK, delCliente.Texto);
        var fila = delCliente.Cuerpo.GetProperty("datos").EnumerateArray().Single();
        Assert.Equal((folio, "entregada"), (fila.GetProperty("folio").GetString(), fila.GetProperty("estado").GetString()));
        for (var i = 0; i < historia.Length; i++)
        {
            var r = await e.ObtenerAsync(historia[i], x.Jefe);
            Assert.True(r.Estado == HttpStatusCode.OK, historia[i] + " " + r.Texto);
            if (i > 0) // El detalle puede dejar de ofrecer acciones; el resto se compara tal cual.
            {
                Assert.Equal((historia[i], antes[i]), (historia[i], r.Texto));
            }
        }

        Assert.Equal("entregada", (await e.ObtenerAsync(Orden(x), x.M.Asesor)).Propiedad("estado"));

        // Documentos intactos.
        var documentoDespues = await e.ObtenerAsync(rutaDocumento, vendedor);
        Assert.Equal((HttpStatusCode.OK, documentoAntes.Texto), (documentoDespues.Estado, documentoDespues.Texto));
        Assert.Equal(documentos, await e.ContarAsync("ven_documento"));
        Assert.Equal(movimientos, await e.ContarAsync("inv_movimiento"));
        Assert.Equal(1, await e.ContarAsync("tal_entrega"));
    }
}
