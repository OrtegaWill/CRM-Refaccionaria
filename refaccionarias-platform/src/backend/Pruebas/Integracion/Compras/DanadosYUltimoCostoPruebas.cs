using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Compras;

/// <summary>C-02 (tope de lo dañado que entra a inventario) y C-04 (último costo por sucursal), DEC-213; SPEC-COM-001. Datos ficticios.</summary>
public sealed class DanadosYUltimoCostoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<MarcoDeCompras> MarcoAsync() => MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    private static async Task<string> DanadosAUnAlmacenAsync(MarcoDeCompras m)
    {
        var almacen = await m.E.AlmacenAsync(m.Admin, "DAN", "noVendible");
        Assert.Equal(HttpStatusCode.OK, (await m.E.ReemplazarAsync("/api/v1/core/parametros/com.danados_destino", m.Admin, new { nivel = "sucursal", valor = "noVendible" })).Estado);
        return almacen;
    }

    private static object Recepcion(Guid recepcion, Guid recepcionLinea, string compraLinea, decimal buenas, decimal danadas, string? destino, string? autorizacion = null) =>
        new { recepcionId = recepcion, autorizacionId = autorizacion, lineas = new[] { new { recepcionLineaId = recepcionLinea, compraLineaId = compraLinea, cantidadRecibida = buenas, cantidadDanada = danadas, almacenDanadosId = destino } } };

    private static Task<RespuestaHttp> RecibirAsync(MarcoDeCompras m, string compra, string linea, decimal buenas, decimal danadas, string? destino) =>
        m.RecibirAsync(m.Admin, compra, Recepcion(Guid.CreateVersion7(), Guid.CreateVersion7(), linea, buenas, danadas, destino));

    private static void PideAutorizacion(RespuestaHttp r, decimal piezas)
    {
        Assert.True(r.Estado == HttpStatusCode.PreconditionRequired, r.Texto);
        Assert.Equal("com.recepcion.autorizar", r.Cuerpo.GetProperty("accion").GetString());
        Assert.Equal(piezas, r.Cuerpo.GetProperty("valorSolicitado").GetDecimal());
    }

    [Fact(Timeout = 240_000)]
    public async Task C_02_DEC_216_el_detalle_de_la_compra_dice_a_donde_va_lo_danado_en_la_sucursal_aun_a_quien_solo_recibe()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var (compra, _) = await m.CompraAsync(10m, 5m, "FAC-D0");
        async Task<string?> DestinoAsync()
        {
            var r = await e.ObtenerAsync($"/api/v1/com/compras/{compra}", m.Almacenista);
            Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
            return r.Propiedad("danadosDestino");
        }

        // Sin valor en el parámetro, lo dañado es solo una diferencia.
        Assert.Equal("soloDiferencia", await DestinoAsync());
        _ = await DanadosAUnAlmacenAsync(m);
        Assert.Equal("noVendible", await DestinoAsync());
    }

    [Fact(Timeout = 240_000)]
    public async Task C_02_BR_COM_002_buenas_mas_danadas_no_pasan_de_lo_pendiente_sin_la_autorizacion_del_exceso()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var destino = await DanadosAUnAlmacenAsync(m);
        var (compra, linea) = await m.CompraAsync(10m, 5m, "FAC-D1");

        // El error de captura: 1000 dañadas en una compra de 10. No queda nada escrito.
        PideAutorizacion(await RecibirAsync(m, compra, linea, 0m, 1000m, destino), 990m);
        // Cada cantidad cabe por separado, la suma no.
        PideAutorizacion(await RecibirAsync(m, compra, linea, 8m, 3m, destino), 1m);
        Assert.Equal(0, await e.ContarAsync("com_recepcion"));
        Assert.Equal(0, await e.ContarAsync("inv_movimiento"));

        // La suma exacta pasa; lo dañado no baja lo pendiente y la reposición entra sin autorización.
        var justa = await RecibirAsync(m, compra, linea, 8m, 2m, destino);
        Assert.True(justa.Estado == HttpStatusCode.Created, justa.Texto);
        var reposicion = await RecibirAsync(m, compra, linea, 2m, 0m, null);
        Assert.True(reposicion.Estado == HttpStatusCode.Created, reposicion.Texto);
        Assert.Equal(10m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        Assert.Equal(2m, await e.ExistenciaAsync(m.Producto, destino));
    }

    [Fact(Timeout = 240_000)]
    public async Task C_02_BR_CORE_004_las_danadas_acumuladas_de_la_linea_no_pasan_de_lo_comprado_y_pasarse_queda_autorizado_y_en_bitacora()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var destino = await DanadosAUnAlmacenAsync(m);
        var (compra, linea) = await m.CompraAsync(10m, 5m, "FAC-D2");
        Assert.Equal(HttpStatusCode.Created, (await RecibirAsync(m, compra, linea, 0m, 4m, destino)).Estado);
        Assert.Equal(HttpStatusCode.Created, (await RecibirAsync(m, compra, linea, 0m, 4m, destino)).Estado);

        // Cuatro caben en lo pendiente (10), pero con las ocho anteriores son doce.
        var (recepcion, recepcionLinea) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        var pide = await m.RecibirAsync(m.Admin, compra, Recepcion(recepcion, recepcionLinea, linea, 0m, 4m, destino));
        PideAutorizacion(pide, 2m);
        Assert.Equal(8m, await e.ExistenciaAsync(m.Producto, destino));
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", m.Autoriza, new { motivo = "Llegaron golpeadas" })).Estado);

        // La autorización vale para lo que autorizó, no para otra cantidad de dañadas.
        var otraCantidad = await m.RecibirAsync(m.Admin, compra, Recepcion(recepcion, recepcionLinea, linea, 0m, 9m, destino, solicitud));
        Assert.Equal("core.autorizacion.no_valida", otraCantidad.Codigo);
        var pasa = await m.RecibirAsync(m.Admin, compra, Recepcion(recepcion, recepcionLinea, linea, 0m, 4m, destino, solicitud));
        Assert.True(pasa.Estado == HttpStatusCode.Created, pasa.Texto);
        Assert.Equal(2m, pasa.Cuerpo.GetProperty("lineas")[0].GetProperty("exceso").GetDecimal());
        Assert.Equal(12m, await e.ExistenciaAsync(m.Producto, destino));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'com_recepcion' AND accion = 'registrar' AND autorizacion_id = UUID_TO_BIN('{solicitud}')"));

        // Ya pasado el tope de dañadas, lo que llega bueno y cabe en lo pendiente no pide nada.
        var buenas = await RecibirAsync(m, compra, linea, 10m, 0m, null);
        Assert.True(buenas.Estado == HttpStatusCode.Created, buenas.Texto);
    }

    [Fact(Timeout = 240_000)]
    public async Task C_02_BR_CORE_004_la_autorizacion_queda_ligada_al_almacen_de_danados_y_el_titulo_dice_que_el_exceso_es_por_danadas()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var destino = await DanadosAUnAlmacenAsync(m);
        var otroDestino = await e.AlmacenAsync(m.Admin, "DAN2", "noVendible");
        var (compra, linea) = await m.CompraAsync(10m, 5m, "FAC-D5");
        async Task<string?> TituloAsync(string id) => (await e.ObtenerAsync($"/api/v1/core/autorizaciones/{id}", m.Autoriza)).Propiedad("descripcion");

        var (recepcion, recepcionLinea) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        var pide = await m.RecibirAsync(m.Admin, compra, Recepcion(recepcion, recepcionLinea, linea, 8m, 3m, destino));
        PideAutorizacion(pide, 1m);
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.Equal("Recibir de más por mercancía dañada", await TituloAsync(solicitud));
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", m.Autoriza, new { motivo = "Llegaron golpeadas" })).Estado);

        // Las mismas cantidades hacia otro almacén de dañados: no es lo que se autorizó y no entra nada.
        var otroAlmacen = await m.RecibirAsync(m.Admin, compra, Recepcion(recepcion, recepcionLinea, linea, 8m, 3m, otroDestino, solicitud));
        Assert.True(otroAlmacen.Codigo == "core.autorizacion.no_valida", otroAlmacen.Texto);
        Assert.Equal(0, await e.ContarAsync("inv_movimiento"));
        var pasa = await m.RecibirAsync(m.Admin, compra, Recepcion(recepcion, recepcionLinea, linea, 8m, 3m, destino, solicitud));
        Assert.True(pasa.Estado == HttpStatusCode.Created, pasa.Texto);

        // Con buenas de más, el título sigue siendo el de recibir más de lo comprado.
        var deMas = await RecibirAsync(m, compra, linea, 3m, 0m, null);
        PideAutorizacion(deMas, 1m);
        Assert.Equal("Recibir más de lo comprado", await TituloAsync(deMas.Propiedad("solicitudId")!));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_COM_002_BR_CORE_004_DEC_217_la_autorizacion_queda_ligada_al_almacen_de_destino_resuelto()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var otroAlmacen = await e.AlmacenAsync(m.Admin, "VEN2", "vendible");
        var (compra, linea) = await m.CompraAsync(10m, 5m, "FAC-D6");
        var (recepcion, recepcionLinea) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        object Cuerpo(string? almacen, string? autorizacion = null) =>
            new { recepcionId = recepcion, almacenId = almacen, autorizacionId = autorizacion, lineas = new[] { new { recepcionLineaId = recepcionLinea, compraLineaId = linea, cantidadRecibida = 12m, cantidadDanada = 0m } } };

        // Se pide sin almacén: se resuelve el de la compra.
        var pide = await m.RecibirAsync(m.Admin, compra, Cuerpo(null));
        PideAutorizacion(pide, 2m);
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", m.Autoriza, new { motivo = "Una caja traía más" })).Estado);

        var cambiado = await m.RecibirAsync(m.Admin, compra, Cuerpo(otroAlmacen, solicitud));
        Assert.True(cambiado.Codigo == "core.autorizacion.no_valida", cambiado.Texto);
        Assert.Equal(0, await e.ContarAsync("inv_movimiento"));

        // El mismo almacén dicho explícitamente es lo autorizado.
        var pasa = await m.RecibirAsync(m.Admin, compra, Cuerpo(m.Almacen, solicitud));
        Assert.True(pasa.Estado == HttpStatusCode.Created, pasa.Texto);
        Assert.Equal(12m, await e.ExistenciaAsync(m.Producto, m.Almacen));
    }

    [Fact(Timeout = 240_000)]
    public async Task C_02_con_una_linea_excedida_por_buenas_y_otra_por_danadas_el_titulo_es_recibir_mas_de_lo_comprado()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var destino = await DanadosAUnAlmacenAsync(m);
        var (compra, porBuenas, porDanadas) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        var alta = await e.PublicarAsync("/api/v1/com/compras", m.Admin, new
        {
            compraId = compra,
            proveedorId = m.Proveedor,
            documentoProveedor = "FAC-D7",
            almacenId = m.Almacen,
            lineas = new[] { MarcoDeCompras.LineaDeCompra(porBuenas, m.Producto, 10m, 5m), MarcoDeCompras.LineaDeCompra(porDanadas, m.Producto, 10m, 5m) },
        });
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);

        var pide = await m.RecibirAsync(m.Admin, compra.ToString(), new
        {
            recepcionId = Guid.CreateVersion7(),
            lineas = new[]
            {
                new { recepcionLineaId = Guid.CreateVersion7(), compraLineaId = porBuenas, cantidadRecibida = 12m, cantidadDanada = 0m, almacenDanadosId = destino },
                new { recepcionLineaId = Guid.CreateVersion7(), compraLineaId = porDanadas, cantidadRecibida = 8m, cantidadDanada = 3m, almacenDanadosId = destino },
            },
        });
        PideAutorizacion(pide, 3m);
        var solicitud = await e.ObtenerAsync($"/api/v1/core/autorizaciones/{pide.Propiedad("solicitudId")}", m.Autoriza);
        Assert.Equal("Recibir más de lo comprado", solicitud.Propiedad("descripcion"));
    }

    [Fact(Timeout = 240_000)]
    public async Task C_02_dos_recepciones_de_danadas_a_la_vez_no_acumulan_de_mas()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var destino = await DanadosAUnAlmacenAsync(m);
        var (compra, linea) = await m.CompraAsync(10m, 5m, "FAC-D3");

        Task<RespuestaHttp>[] pendientes = [];
        await m.RetenerLaCompraAsync(compra, async () =>
        {
            pendientes = [RecibirAsync(m, compra, linea, 0m, 6m, destino), RecibirAsync(m, compra, linea, 0m, 6m, destino)];
            await Task.Delay(800);
            Assert.All(pendientes, t => Assert.False(t.IsCompleted, "Las dos recepciones deben esperar el bloqueo de la compra."));
        });
        var rs = await Task.WhenAll(pendientes);

        Assert.True(rs.Count(r => r.Estado == HttpStatusCode.Created) == 1, string.Join(" | ", rs.Select(r => r.Texto)));
        PideAutorizacion(rs.Single(r => r.Estado != HttpStatusCode.Created), 2m);
        Assert.Equal(6m, await e.ExistenciaAsync(m.Producto, destino));
    }

    [Fact(Timeout = 240_000)]
    public async Task C_02_con_soloDiferencia_lo_danado_se_anota_sin_tope_porque_no_entra_a_inventario()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var (compra, linea) = await m.CompraAsync(10m, 5m, "FAC-D4");
        var r = await RecibirAsync(m, compra, linea, 10m, 1000m, null);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(0m, r.Cuerpo.GetProperty("lineas")[0].GetProperty("exceso").GetDecimal());
        Assert.Equal(1, await e.ContarAsync("inv_movimiento"));
    }

    [Fact(Timeout = 240_000)]
    public async Task C_04_FR_COM_001_el_ultimo_costo_es_el_de_la_sucursal_de_la_sesion()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var alta = await e.PublicarAsync("/api/v1/com/productos-proveedor", m.Admin, new { proveedorId = m.Proveedor, conceptoId = m.Producto });
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        var id = alta.Propiedad("id")!;
        _ = await m.RecibidaAsync(1m, 17.1234m, "FAC-U1");
        var ajena = await m.RecibidaAsync(1m, 2417.63m, "FAC-U2");

        // La más reciente pasa a ser de otra sucursal: su costo deja de salir.
        await e.EjecutarAsync($"UPDATE com_costo_historial SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE recepcion_linea_id = UUID_TO_BIN('{ajena.RecepcionLinea}')");
        var uno = await e.ObtenerAsync($"/api/v1/com/productos-proveedor/{id}", m.Admin);
        Assert.Equal(17.1234m, uno.Cuerpo.GetProperty("ultimoCosto").GetDecimal());
        var lista = await e.ObtenerAsync($"/api/v1/com/productos-proveedor?proveedorId={m.Proveedor}", m.Admin);
        Assert.Equal(17.1234m, lista.Cuerpo.GetProperty("datos")[0].GetProperty("ultimoCosto").GetDecimal());
        var cambio = await e.ReemplazarAsync($"/api/v1/com/productos-proveedor/{id}", m.Admin, new { codigoProveedor = "XYZ-77", version = 1 });
        Assert.True(cambio.Estado == HttpStatusCode.OK, cambio.Texto);
        Assert.Equal(17.1234m, cambio.Cuerpo.GetProperty("ultimoCosto").GetDecimal());

        // Sin recepciones en la sucursal de la sesión no hay último costo: el campo se omite.
        await e.EjecutarAsync($"UPDATE com_costo_historial SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}')");
        var sin = await e.ObtenerAsync($"/api/v1/com/productos-proveedor/{id}", m.Admin);
        Assert.Equal(HttpStatusCode.OK, sin.Estado);
        Assert.False(sin.Cuerpo.TryGetProperty("ultimoCosto", out _), sin.Texto);
        Assert.DoesNotContain("2417.63", sin.Texto, StringComparison.Ordinal);
    }

    [Fact(Timeout = 240_000)]
    public async Task H_19_DEC_224_FR_COM_001_el_ultimo_costo_salta_la_recepcion_corregida_a_cero()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var alta = await e.PublicarAsync("/api/v1/com/productos-proveedor", m.Admin, new { proveedorId = m.Proveedor, conceptoId = m.Producto });
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        var id = alta.Propiedad("id")!;
        async Task<decimal?> UltimoAsync()
        {
            var uno = await e.ObtenerAsync($"/api/v1/com/productos-proveedor/{id}", m.Admin);
            Assert.True(uno.Estado == HttpStatusCode.OK, uno.Texto);
            decimal? detalle = uno.Cuerpo.TryGetProperty("ultimoCosto", out var d) ? d.GetDecimal() : null;
            var lista = await e.ObtenerAsync($"/api/v1/com/productos-proveedor?proveedorId={m.Proveedor}", m.Admin);
            Assert.True(lista.Estado == HttpStatusCode.OK, lista.Texto);
            Assert.Equal(detalle, lista.Cuerpo.GetProperty("datos")[0].TryGetProperty("ultimoCosto", out var l) ? l.GetDecimal() : null);
            return detalle;
        }

        async Task CorregirAsync(string recepcion, string linea, decimal buenas, decimal danadas)
        {
            var r = await m.CorregirAutorizadaAsync(recepcion, Guid.CreateVersion7(), linea, buenas, danadas);
            Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        }

        var primera = await m.RecibidaAsync(5m, 17.1234m, "FAC-Z1");
        var segunda = await m.RecibidaAsync(4m, 23.4567m, "FAC-Z2");
        // La tercera llega con 3 buenas y 2 dañadas que solo se anotan.
        var (compra, compraLinea) = await m.CompraAsync(10m, 2417.63m, "FAC-Z3");
        var (tercera, terceraLinea) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        var recibida = await m.RecibirAsync(m.Admin, compra, Recepcion(tercera, terceraLinea, compraLinea, 3m, 2m, null));
        Assert.True(recibida.Estado == HttpStatusCode.Created, recibida.Texto);
        Assert.Equal(2417.63m, await UltimoAsync());

        // Corregida pero con cantidad vigente: sigue siendo la última.
        await CorregirAsync(tercera.ToString(), terceraLinea.ToString(), 1m, 2m);
        Assert.Equal(2417.63m, await UltimoAsync());
        // La suma de las correcciones la deja sin nada bueno recibido (lo dañado no escribe costo): se salta.
        await CorregirAsync(tercera.ToString(), terceraLinea.ToString(), 0m, 2m);
        Assert.Equal(23.4567m, await UltimoAsync());
        await CorregirAsync(segunda.Recepcion, segunda.RecepcionLinea, 0m, 0m);
        Assert.Equal(17.1234m, await UltimoAsync());
        // Sin ninguna con cantidad vigente no hay último costo: el campo se omite.
        await CorregirAsync(primera.Recepcion, primera.RecepcionLinea, 0m, 0m);
        Assert.Null(await UltimoAsync());

        // El historial no se reinterpreta: las tres filas siguen, marcadas.
        Assert.Equal(3, await e.ContarAsync("com_costo_historial", "corregido = 1"));
    }

    [Fact(Timeout = 240_000)]
    public async Task H_19_DEC_224_FR_COM_001_las_correcciones_de_otra_linea_no_le_quitan_el_ultimo_costo_a_la_que_conserva_cantidad()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var alta = await e.PublicarAsync("/api/v1/com/productos-proveedor", m.Admin, new { proveedorId = m.Proveedor, conceptoId = m.Producto });
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        var anterior = await m.RecibidaAsync(10m, 23.4567m, "FAC-Y1");
        var ultima = await m.RecibidaAsync(3m, 2417.63m, "FAC-Y2");

        // La anterior corrige 8 piezas, más de las que quedan vigentes en la última (1 de 3).
        foreach (var (recepcion, linea, buenas) in new[] { (anterior.Recepcion, anterior.RecepcionLinea, 2m), (ultima.Recepcion, ultima.RecepcionLinea, 1m) })
        {
            var r = await m.CorregirAutorizadaAsync(recepcion, Guid.CreateVersion7(), linea, buenas, 0m);
            Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        }

        var uno = await e.ObtenerAsync($"/api/v1/com/productos-proveedor/{alta.Propiedad("id")}", m.Admin);
        Assert.True(uno.Estado == HttpStatusCode.OK, uno.Texto);
        Assert.Equal(2417.63m, uno.Cuerpo.GetProperty("ultimoCosto").GetDecimal());
    }
}
