using System.Net;
using Plataforma.Catalogo.Contratos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Terceros;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Compras;

/// <summary>Hallazgos CO-1 a CO-4 (IT-241) y CO-6 (IT-256) de las auditorías de cobertura (SPEC-COM-001 §5.1). Datos ficticios; los costos distintivos no aparecen en ningún otro lado.</summary>
public sealed class AuditoriaDeComprasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<MarcoDeCompras> MarcoAsync() => MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    [Fact(Timeout = 240_000)]
    public async Task SPEC_COM_001_CO_1_el_almacen_de_la_compra_debe_existir_y_estar_activo_al_crear_y_al_cambiar()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var apagado = await e.AlmacenAsync(m.Admin, "APAGADO");
        await e.EjecutarAsync($"UPDATE inv_almacen SET activo = 0 WHERE id = UUID_TO_BIN('{apagado}')");

        foreach (var malo in new[] { Guid.CreateVersion7().ToString(), apagado })
        {
            var r = await e.PublicarAsync("/api/v1/com/compras", m.Admin, Compra(m, Guid.CreateVersion7(), Guid.CreateVersion7(), "FAC-ALM", malo));
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
            Assert.Equal("com.almacen.no_valido", r.Codigo);
            Assert.Equal("almacenId", r.Cuerpo.GetProperty("detalle")[0].GetProperty("campo").GetString());
        }

        Assert.Equal(0, await e.ContarAsync("com_compra"));

        var (compra, _) = await m.CompraAsync(1m, 1m, "FAC-ALM2");
        foreach (var malo in new[] { Guid.CreateVersion7().ToString(), apagado })
        {
            var r = await e.ReemplazarAsync($"/api/v1/com/compras/{compra}", m.Admin, new { almacenId = malo, version = 1 });
            Assert.Equal("com.almacen.no_valido", r.Codigo);
        }

        Assert.Equal(1, await e.ContarAsync("com_compra", $"almacen_id = UUID_TO_BIN('{m.Almacen}') AND version = 1"));

        // El almacén es opcional: quitarlo sigue valiendo; y una compra cuyo almacén se desactivó después se puede editar si no lo cambia.
        await e.EjecutarAsync($"UPDATE inv_almacen SET activo = 0 WHERE id = UUID_TO_BIN('{m.Almacen}')");
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync($"/api/v1/com/compras/{compra}", m.Admin, new { almacenId = m.Almacen, observaciones = "igual", version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync($"/api/v1/com/compras/{compra}", m.Admin, new { almacenId = (string?)null, version = 2 })).Estado);
        Assert.Equal(1, await e.ContarAsync("com_compra", "almacen_id IS NULL AND version = 3"));
    }

    [Fact(Timeout = 240_000)]
    public async Task SPEC_COM_001_CO_2_cambiar_el_proveedor_sin_lineas_no_conserva_el_producto_del_proveedor_anterior()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var otro = await e.TerceroOkAsync(m.Admin, "Proveedor Ficticio Dos", "XYZ020202XX2", ["proveedor"]);
        var producto = await e.PublicarAsync("/api/v1/com/productos-proveedor", m.Admin, new { proveedorId = m.Proveedor, conceptoId = m.Producto });
        Assert.True(producto.Estado == HttpStatusCode.Created, producto.Texto);
        var compraId = Guid.CreateVersion7();
        var linea = Guid.CreateVersion7();
        var creada = await e.PublicarAsync("/api/v1/com/compras", m.Admin, new
        {
            compraId,
            proveedorId = m.Proveedor,
            documentoProveedor = "FAC-PP",
            lineas = new[] { new { lineaId = linea, conceptoId = m.Producto, cantidad = 1m, costoUnitario = 1m, productoProveedorId = producto.Propiedad("id") } },
        });
        Assert.True(creada.Estado == HttpStatusCode.Created, creada.Texto);

        var r = await e.ReemplazarAsync($"/api/v1/com/compras/{compraId}", m.Admin, new { proveedorId = otro, version = 1 });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
        Assert.Equal("core.datos_invalidos", r.Codigo);
        Assert.Equal("lineas.productoProveedorId", r.Cuerpo.GetProperty("detalle")[0].GetProperty("campo").GetString());
        Assert.Equal(1, await e.ContarAsync("com_compra", $"proveedor_id = UUID_TO_BIN('{m.Proveedor}') AND version = 1"));

        // Con líneas sin el producto del proveedor anterior, el cambio pasa.
        var conLineas = await e.ReemplazarAsync($"/api/v1/com/compras/{compraId}", m.Admin, new { proveedorId = otro, lineas = new[] { MarcoDeCompras.LineaDeCompra(linea, m.Producto, 1m, 1m) }, version = 1 });
        Assert.True(conLineas.Estado == HttpStatusCode.OK, conLineas.Texto);

        // Y si ninguna línea trae producto de proveedor, no hace falta mandarlas.
        var regreso = await e.ReemplazarAsync($"/api/v1/com/compras/{compraId}", m.Admin, new { proveedorId = m.Proveedor, version = 2 });
        Assert.True(regreso.Estado == HttpStatusCode.OK, regreso.Texto);
    }

    [Fact(Timeout = 240_000)]
    public async Task SPEC_COM_001_CO_3_un_identificador_de_linea_ya_usado_es_un_422_y_no_deja_nada()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var usada = await m.RecibidaAsync(5m, 3m, "FAC-R1");

        // Compra nueva con el identificador de una línea de otra compra.
        var alta = await e.PublicarAsync("/api/v1/com/compras", m.Admin, Compra(m, Guid.CreateVersion7(), Guid.Parse(usada.CompraLinea), "FAC-R2", m.Almacen));
        AssertLineaUsada(alta, "lineas[0].lineaId");
        Assert.Equal(1, await e.ContarAsync("com_compra"));

        // Cambio de compra: las líneas anteriores siguen ahí.
        var (compra, linea) = await m.CompraAsync(5m, 3m, "FAC-R3");
        var cambio = await e.ReemplazarAsync($"/api/v1/com/compras/{compra}", m.Admin, new { lineas = new[] { MarcoDeCompras.LineaDeCompra(Guid.Parse(usada.CompraLinea), m.Producto, 9m, 3m) }, version = 1 });
        AssertLineaUsada(cambio, "lineas[0].lineaId");
        Assert.Equal(1, await e.ContarAsync("com_compra_linea", $"id = UUID_TO_BIN('{linea}') AND cantidad = 5"));
        Assert.Equal(1, await e.ContarAsync("com_compra", $"id = UUID_TO_BIN('{compra}') AND version = 1"));

        // Recepción con el identificador de una línea de otra recepción: ni existencia, ni movimiento, ni recepción.
        var recepcion = await m.RecibirAsync(m.Admin, compra, new { recepcionId = Guid.CreateVersion7(), lineas = new[] { new { recepcionLineaId = usada.RecepcionLinea, compraLineaId = linea, cantidadRecibida = 2m, cantidadDanada = 0m } } });
        AssertLineaUsada(recepcion, "lineas[0].recepcionLineaId");
        Assert.Equal(1, await e.ContarAsync("com_recepcion"));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "origen_tipo = 'com.recepcion_linea'"));
        Assert.Equal(5m, await e.ExistenciaAsync(m.Producto, m.Almacen));

        // Devolución con el identificador de una línea de otra devolución.
        var devolucionLinea = Guid.CreateVersion7();
        var primera = await m.DevolverAsync(m.Admin, MarcoDeCompras.CuerpoDeDevolucion(Guid.CreateVersion7(), usada.Recepcion, usada.RecepcionLinea, 1m, m.Motivo, devolucionLinea: devolucionLinea));
        Assert.True(primera.Estado == HttpStatusCode.Created, primera.Texto);
        var segunda = await m.DevolverAsync(m.Admin, MarcoDeCompras.CuerpoDeDevolucion(Guid.CreateVersion7(), usada.Recepcion, usada.RecepcionLinea, 1m, m.Motivo, devolucionLinea: devolucionLinea));
        AssertLineaUsada(segunda, "lineas[0].devolucionLineaId");
        Assert.Equal(1, await e.ContarAsync("com_devolucion"));
        Assert.Equal(4m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 240_000)]
    public async Task SPEC_COM_001_CO_6_una_linea_ya_usada_despues_de_una_buena_revierte_toda_la_recepcion_y_la_devolucion()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var usada = await m.RecibidaAsync(5m, 3m, "FAC-U1");
        var devolucionUsada = Guid.CreateVersion7();
        var previa = await m.DevolverAsync(m.Admin, MarcoDeCompras.CuerpoDeDevolucion(Guid.CreateVersion7(), usada.Recepcion, usada.RecepcionLinea, 1m, m.Motivo, devolucionLinea: devolucionUsada));
        Assert.True(previa.Estado == HttpStatusCode.Created, previa.Texto);

        var compraId = Guid.CreateVersion7();
        var (una, otra) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        var creada = await e.PublicarAsync("/api/v1/com/compras", m.Admin, new
        {
            compraId,
            proveedorId = m.Proveedor,
            documentoProveedor = "FAC-U2",
            almacenId = m.Almacen,
            lineas = new[] { MarcoDeCompras.LineaDeCompra(una, m.Producto, 2m, 3m), MarcoDeCompras.LineaDeCompra(otra, m.Producto, 2m, 3m) },
        });
        Assert.True(creada.Estado == HttpStatusCode.Created, creada.Texto);
        var bitacoraDeRecepciones = await e.ContarAsync("core_bitacora", "entidad = 'com_recepcion'");

        var recepcionId = Guid.CreateVersion7();
        var buena = Guid.CreateVersion7();
        object Recepcion(Guid segunda) => new
        {
            recepcionId,
            lineas = new[]
            {
                new { recepcionLineaId = buena, compraLineaId = una, cantidadRecibida = 2m, cantidadDanada = 0m },
                new { recepcionLineaId = segunda, compraLineaId = otra, cantidadRecibida = 2m, cantidadDanada = 0m },
            },
        };

        AssertLineaUsada(await m.RecibirAsync(m.Admin, compraId.ToString(), Recepcion(Guid.Parse(usada.RecepcionLinea))), "lineas[1].recepcionLineaId");
        Assert.Equal(1, await e.ContarAsync("com_recepcion"));
        Assert.Equal(1, await e.ContarAsync("com_recepcion_linea"));
        Assert.Equal(1, await e.ContarAsync("com_costo_historial"));
        Assert.Equal(bitacoraDeRecepciones, await e.ContarAsync("core_bitacora", "entidad = 'com_recepcion'"));
        Assert.Equal(1, await e.ContarAsync("com_compra", $"id = UUID_TO_BIN('{compraId}') AND version = 1"));
        Assert.Equal(4m, await e.ExistenciaAsync(m.Producto, m.Almacen));

        // Con un identificador nuevo, la misma recepción entra: la rechazada no dejó nada ocupado.
        var buenaSegunda = Guid.CreateVersion7();
        var corregida = await m.RecibirAsync(m.Admin, compraId.ToString(), Recepcion(buenaSegunda));
        Assert.True(corregida.Estado == HttpStatusCode.Created, corregida.Texto);

        var devolucion = await m.DevolverAsync(m.Admin, new
        {
            devolucionId = Guid.CreateVersion7(),
            recepcionId,
            motivoId = m.Motivo,
            lineas = new[]
            {
                new { devolucionLineaId = Guid.CreateVersion7(), recepcionLineaId = buena, cantidad = 1m, origen = "vendible" },
                new { devolucionLineaId = devolucionUsada, recepcionLineaId = buenaSegunda, cantidad = 1m, origen = "vendible" },
            },
        });
        AssertLineaUsada(devolucion, "lineas[1].devolucionLineaId");
        Assert.Equal(1, await e.ContarAsync("com_devolucion"));
        Assert.Equal(1, await e.ContarAsync("com_devolucion_linea"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'com_devolucion'"));
        Assert.Equal(8m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_003_CO_4_la_bitacora_del_cambio_de_compra_dice_importe_y_lineas_cambiadas_y_oculta_los_costos()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var conCosto = await EscenarioCatalogo.UsuarioAsync(e, "auditor-costos", PermisosDeCore.BitacoraConsultar, PermisosDeCatalogo.CostoConsultar);
        var sinCosto = await EscenarioCatalogo.UsuarioAsync(e, "auditor", PermisosDeCore.BitacoraConsultar);
        var compraId = Guid.CreateVersion7();
        var (igual, cambiada, quitada, nueva) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        var creada = await e.PublicarAsync("/api/v1/com/compras", m.Admin, new
        {
            compraId,
            proveedorId = m.Proveedor,
            documentoProveedor = "FAC-BIT",
            lineas = new[] { MarcoDeCompras.LineaDeCompra(igual, m.Producto, 1m, 10m), MarcoDeCompras.LineaDeCompra(cambiada, m.Producto, 2m, 2417.63m), MarcoDeCompras.LineaDeCompra(quitada, m.Producto, 3m, 5m) },
        });
        Assert.True(creada.Estado == HttpStatusCode.Created, creada.Texto);

        var cambio = await e.ReemplazarAsync($"/api/v1/com/compras/{compraId}", m.Admin, new
        {
            lineas = new[] { MarcoDeCompras.LineaDeCompra(igual, m.Producto, 1m, 10m), MarcoDeCompras.LineaDeCompra(cambiada, m.Producto, 4m, 3571.29m), MarcoDeCompras.LineaDeCompra(nueva, m.Producto, 1m, 7m) },
            version = 1,
        });
        Assert.True(cambio.Estado == HttpStatusCode.OK, cambio.Texto);
        var ruta = $"/api/v1/core/bitacora?desde={Uri.EscapeDataString(e.Reloj.Ahora.AddDays(-1).ToString("O"))}"
            + $"&hasta={Uri.EscapeDataString(e.Reloj.Ahora.AddDays(1).ToString("O"))}&entidad=com_compra&entidadId={compraId}&accion=actualizar";

        var visible = await e.ObtenerAsync(ruta, conCosto);
        var oculto = await e.ObtenerAsync(ruta, sinCosto);

        Assert.True(visible.Estado == HttpStatusCode.OK, visible.Texto);
        var antes = visible.Cuerpo.GetProperty("datos")[0].GetProperty("valoresAnteriores");
        var despues = visible.Cuerpo.GetProperty("datos")[0].GetProperty("valoresNuevos");
        Assert.Equal(4860.26m, antes.GetProperty("importeTotalDeCompra").GetDecimal());
        Assert.Equal(14302.16m, despues.GetProperty("importeTotalDeCompra").GetDecimal());
        Assert.Equal([cambiada.ToString(), quitada.ToString()], antes.GetProperty("lineasCambiadas").EnumerateArray().Select(l => l.GetProperty("lineaId").GetString()));
        Assert.Equal([cambiada.ToString(), nueva.ToString()], despues.GetProperty("lineasCambiadas").EnumerateArray().Select(l => l.GetProperty("lineaId").GetString()));
        Assert.Equal(2m, antes.GetProperty("lineasCambiadas")[0].GetProperty("cantidad").GetDecimal());
        Assert.Equal(4m, despues.GetProperty("lineasCambiadas")[0].GetProperty("cantidad").GetDecimal());
        Assert.Equal(2417.63m, antes.GetProperty("lineasCambiadas")[0].GetProperty("costoUnitarioDeCompra").GetDecimal());
        Assert.Equal(3571.29m, despues.GetProperty("lineasCambiadas")[0].GetProperty("costoUnitarioDeCompra").GetDecimal());
        Assert.Equal(14285.16m, despues.GetProperty("lineasCambiadas")[0].GetProperty("importeDeCompra").GetDecimal());

        Assert.True(oculto.Estado == HttpStatusCode.OK, oculto.Texto);
        foreach (var costo in new[] { "2417.63", "3571.29", "4835.26", "14285.16", "4860.26", "14302.16" })
        {
            Assert.DoesNotContain(costo, oculto.Texto, StringComparison.Ordinal);
        }

        var sin = oculto.Cuerpo.GetProperty("datos")[0].GetProperty("valoresNuevos");
        Assert.Equal("[oculto]", sin.GetProperty("importeTotalDeCompra").GetString());
        Assert.Equal("[oculto]", sin.GetProperty("lineasCambiadas")[0].GetProperty("costoUnitarioDeCompra").GetString());
        Assert.Equal("[oculto]", sin.GetProperty("lineasCambiadas")[0].GetProperty("importeDeCompra").GetString());
        Assert.Equal(4m, sin.GetProperty("lineasCambiadas")[0].GetProperty("cantidad").GetDecimal());
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_003_la_bitacora_del_cambio_de_compra_guarda_fecha_del_documento_y_observaciones()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var auditor = await EscenarioCatalogo.UsuarioAsync(e, "auditor", PermisosDeCore.BitacoraConsultar);
        var compraId = Guid.CreateVersion7();
        var creada = await e.PublicarAsync("/api/v1/com/compras", m.Admin, new
        {
            compraId,
            proveedorId = m.Proveedor,
            documentoProveedor = "FAC-OBS",
            fechaDocumento = "2026-01-05",
            observaciones = "Nota ficticia anterior",
            lineas = new[] { MarcoDeCompras.LineaDeCompra(Guid.CreateVersion7(), m.Producto, 1m, 10m) },
        });
        Assert.True(creada.Estado == HttpStatusCode.Created, creada.Texto);

        var cambio = await e.ReemplazarAsync($"/api/v1/com/compras/{compraId}", m.Admin, new { fechaDocumento = "2026-02-14", observaciones = "Nota ficticia nueva", version = 1 });
        Assert.True(cambio.Estado == HttpStatusCode.OK, cambio.Texto);
        var ruta = $"/api/v1/core/bitacora?desde={Uri.EscapeDataString(e.Reloj.Ahora.AddDays(-1).ToString("O"))}"
            + $"&hasta={Uri.EscapeDataString(e.Reloj.Ahora.AddDays(1).ToString("O"))}&entidad=com_compra&entidadId={compraId}&accion=actualizar";
        var bitacora = await e.ObtenerAsync(ruta, auditor);

        Assert.True(bitacora.Estado == HttpStatusCode.OK, bitacora.Texto);
        var antes = bitacora.Cuerpo.GetProperty("datos")[0].GetProperty("valoresAnteriores");
        var despues = bitacora.Cuerpo.GetProperty("datos")[0].GetProperty("valoresNuevos");
        Assert.Equal(("2026-01-05", "Nota ficticia anterior"), (antes.GetProperty("fechaDocumento").GetString(), antes.GetProperty("observaciones").GetString()));
        Assert.Equal(("2026-02-14", "Nota ficticia nueva"), (despues.GetProperty("fechaDocumento").GetString(), despues.GetProperty("observaciones").GetString()));
    }

    private static object Compra(MarcoDeCompras m, Guid compraId, Guid lineaId, string documento, string almacen) =>
        new { compraId, proveedorId = m.Proveedor, documentoProveedor = documento, almacenId = almacen, lineas = new[] { MarcoDeCompras.LineaDeCompra(lineaId, m.Producto, 1m, 1m) } };

    private static void AssertLineaUsada(RespuestaHttp r, string campo)
    {
        Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity, r.Texto);
        Assert.Equal("core.datos_invalidos", r.Codigo);
        Assert.Equal(campo, r.Cuerpo.GetProperty("detalle")[0].GetProperty("campo").GetString());
    }
}
