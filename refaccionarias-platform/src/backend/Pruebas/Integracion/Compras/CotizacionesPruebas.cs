using System.Net;
using Plataforma.Compras.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Terceros;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Compras;

/// <summary>
/// IT-400 (C2), SPEC-COM-002 §5.2, FR-COM-007, US-COM-011, AC-V1B-03. Los literales de permisos, rutas, errores, eventos y marcas son los del contrato escritos a mano (L4). Los costos y plazos son
/// de ejemplo (los del criterio AC-V1B-03), no datos del negocio. Las vigencias usan fechas lejanas (2099 y 2000) para no depender del día en que corre la prueba.
/// </summary>
public sealed class CotizacionesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Vigente = "2099-12-31";
    private const string Vencida = "2000-01-01";

    private sealed record Marco(MarcoDeCompras C, string Comprador, string SinCosto, string Solicita, string P2, string P3)
    {
        public EscenarioDeSesion E => C.E;
    }

    private async Task<Marco> MarcoAsync()
    {
        var c = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = c.E;
        var serie = await e.PublicarAsync("/api/v1/core/series", c.Admin, new { tipoDocumento = "com.requisicion", prefijo = "RQ-", siguiente = 1, longitud = 5 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        _ = await e.CrearUsuarioConRolAsync("comprador", ["com.compra.registrar", "cat.costo.consultar"]);
        _ = await e.CrearUsuarioConRolAsync("sincosto", ["com.compra.registrar"]);
        _ = await e.CrearUsuarioConRolAsync("solicita", ["com.requisicion.registrar"]);
        return new Marco(
            c, await e.TokenDeAsync("comprador"), await e.TokenDeAsync("sincosto"), await e.TokenDeAsync("solicita"),
            await e.TerceroOkAsync(c.Admin, "Proveedor Ficticio Dos", "ABC010101XX2", ["proveedor"]), await e.TerceroOkAsync(c.Admin, "Proveedor Ficticio Tres", "ABC010101XX3", ["proveedor"]));
    }

    private static object Cuerpo(Guid id, string proveedor, string concepto, decimal costo, int? plazo, string? vigenteHasta, string? requisicion = null, Guid? requisicionLinea = null, decimal cantidad = 10m) =>
        new
        {
            cotizacionId = id,
            proveedorId = proveedor,
            requisicionId = requisicion,
            referenciaProveedor = "COT-1",
            fecha = "2026-12-01",
            vigenteHasta,
            plazoEntregaDias = plazo,
            lineas = new[] { new { lineaId = Guid.CreateVersion7(), conceptoId = concepto, cantidad, costoUnitario = costo, requisicionLineaId = requisicionLinea } },
        };

    private static async Task<string> RegistrarAsync(Marco m, string proveedor, decimal costo, int? plazo, string? vigenteHasta, string? requisicion = null)
    {
        var id = Guid.CreateVersion7();
        var r = await m.E.ConClaveAsync(HttpMethod.Post, "/api/v1/com/cotizaciones-proveedor", m.Comprador, Cuerpo(id, proveedor, m.C.Producto, costo, plazo, vigenteHasta, requisicion), Guid.NewGuid().ToString());
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return id.ToString();
    }

    private static async Task<(string Id, string LineaId)> RequisicionAsync(Marco m)
    {
        var id = Guid.CreateVersion7();
        var linea = Guid.CreateVersion7();
        var r = await m.E.ConClaveAsync(
            HttpMethod.Post, "/api/v1/com/requisiciones", m.Solicita, new { requisicionId = id, lineas = new[] { new { lineaId = linea, conceptoId = m.C.Producto, cantidad = 10m } } }, Guid.NewGuid().ToString());
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return (id.ToString(), linea.ToString());
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_V1B_03_la_comparacion_marca_menor_costo_y_menor_plazo_lista_aparte_la_vencida_sin_marca_y_no_crea_orden_ni_compra()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var (requisicion, _) = await RequisicionAsync(m);
        var p1 = await RegistrarAsync(m, m.C.Proveedor, 100m, 5, Vigente, requisicion);
        var p2 = await RegistrarAsync(m, m.P2, 95m, 9, Vigente, requisicion);
        var p3 = await RegistrarAsync(m, m.P3, 90m, 3, Vencida, requisicion);

        var r = await e.ObtenerAsync($"/api/v1/com/cotizaciones-proveedor/comparacion?requisicionId={requisicion}", m.Comprador);
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        var renglones = r.Cuerpo.GetProperty("renglones");
        Assert.Equal(2, renglones.GetArrayLength());
        var menorCosto = renglones.EnumerateArray().Single(x => x.GetProperty("menorCosto").GetBoolean());
        var menorPlazo = renglones.EnumerateArray().Single(x => x.GetProperty("menorPlazo").GetBoolean());
        Assert.Equal(p2, menorCosto.GetProperty("cotizacionId").GetString());
        Assert.Equal(95m, menorCosto.GetProperty("costoUnitario").GetDecimal());
        Assert.Equal(m.C.Producto, menorCosto.GetProperty("conceptoId").GetString());
        Assert.Equal("Proveedor Ficticio Dos", menorCosto.GetProperty("proveedor").GetProperty("nombre").GetString());
        Assert.Equal(p1, menorPlazo.GetProperty("cotizacionId").GetString());
        Assert.Equal(5, menorPlazo.GetProperty("plazoEntregaDias").GetInt32());
        var vencidas = r.Cuerpo.GetProperty("vencidas");
        Assert.Equal(1, vencidas.GetArrayLength());
        Assert.Equal(p3, vencidas[0].GetProperty("cotizacionId").GetString());
        Assert.False(vencidas[0].GetProperty("menorCosto").GetBoolean());
        Assert.False(vencidas[0].GetProperty("menorPlazo").GetBoolean());

        // Lo mismo por concepto; el sistema solo marca: no crea compra ni elige ninguna.
        var porConcepto = await e.ObtenerAsync($"/api/v1/com/cotizaciones-proveedor/comparacion?conceptoId={m.C.Producto}", m.Comprador);
        Assert.Equal(2, porConcepto.Cuerpo.GetProperty("renglones").GetArrayLength());
        Assert.Equal(0, await e.ContarAsync("com_compra"));

        // Sin requisición ni concepto: 422; requisición inexistente: 404; sin cat.costo.consultar: 403.
        Assert.Equal("core.datos_invalidos", (await e.ObtenerAsync("/api/v1/com/cotizaciones-proveedor/comparacion", m.Comprador)).Codigo);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/com/cotizaciones-proveedor/comparacion?requisicionId={Guid.NewGuid()}", m.Comprador)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"/api/v1/com/cotizaciones-proveedor/comparacion?requisicionId={requisicion}", m.SinCosto)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"/api/v1/com/cotizaciones-proveedor/comparacion?requisicionId={requisicion}", m.Solicita)).Estado);

        // Una descartada sale de la comparación y el menor costo pasa al siguiente.
        var d = await e.ConClaveAsync(HttpMethod.Post, $"/api/v1/com/cotizaciones-proveedor/{p2}/descartar", m.Comprador, new { version = 1 }, Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.OK, d.Estado);
        var tras = (await e.ObtenerAsync($"/api/v1/com/cotizaciones-proveedor/comparacion?requisicionId={requisicion}", m.Comprador)).Cuerpo.GetProperty("renglones");
        Assert.Equal(1, tras.GetArrayLength());
        Assert.Equal(p1, tras[0].GetProperty("cotizacionId").GetString());
        Assert.True(tras[0].GetProperty("menorCosto").GetBoolean());
    }

    [Fact(Timeout = 240_000)]
    public async Task FR_COM_007_alta_con_costos_bitacora_y_evento_idempotente_y_409_con_otro_contenido()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var id = Guid.CreateVersion7();
        var cuerpo = Cuerpo(id, m.C.Proveedor, m.C.Producto, 95.5m, 9, Vigente);

        var r = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/com/cotizaciones-proveedor", m.Comprador, cuerpo, "k-ct-1");
        Assert.Equal(HttpStatusCode.Created, r.Estado);
        Assert.Equal($"/api/v1/com/cotizaciones-proveedor/{id}", r.Original.Headers.Location!.ToString());
        Assert.Equal("MXN", r.Propiedad("moneda"));
        Assert.False(r.Cuerpo.GetProperty("descartada").GetBoolean());
        Assert.False(r.Cuerpo.GetProperty("vencida").GetBoolean());
        Assert.Equal(95.5m, r.Cuerpo.GetProperty("lineas")[0].GetProperty("costoUnitario").GetDecimal());
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'com_cotizacion_proveedor' AND accion = 'registrar'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.cotizacion_proveedor.registrada'"));

        // Misma clave, otra clave con el mismo contenido y cinco a la vez: una sola cotización y un solo evento.
        Assert.Equal(r.Texto, (await e.ConClaveAsync(HttpMethod.Post, "/api/v1/com/cotizaciones-proveedor", m.Comprador, cuerpo, "k-ct-1")).Texto);
        Assert.Equal(id.ToString(), (await e.ConClaveAsync(HttpMethod.Post, "/api/v1/com/cotizaciones-proveedor", m.Comprador, cuerpo, "k-ct-2")).Propiedad("id"));
        var cinco = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => e.ConClaveAsync(HttpMethod.Post, "/api/v1/com/cotizaciones-proveedor", m.Comprador, cuerpo, "k-ct-1")));
        Assert.All(cinco, x => Assert.Equal(id.ToString(), x.Propiedad("id")));
        Assert.Equal(1, await e.ContarAsync("com_cotizacion_proveedor"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.cotizacion_proveedor.registrada'"));

        // El mismo identificador con otro contenido: 409 con el id al nivel del error.
        var distinto = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/com/cotizaciones-proveedor", m.Comprador, Cuerpo(id, m.C.Proveedor, m.C.Producto, 96m, 9, Vigente), "k-ct-3");
        Assert.Equal(HttpStatusCode.Conflict, distinto.Estado);
        Assert.Equal("com.cotizacion_proveedor.ya_registrada", distinto.Codigo);
        Assert.Equal(id.ToString(), distinto.Propiedad("id"));

        // Detalle y lista (filtros por proveedor, concepto y vigentes) con costos.
        var detalle = await e.ObtenerAsync($"/api/v1/com/cotizaciones-proveedor/{id}", m.Comprador);
        Assert.Equal(HttpStatusCode.OK, detalle.Estado);
        Assert.Equal(9, detalle.Cuerpo.GetProperty("plazoEntregaDias").GetInt32());
        _ = await RegistrarAsync(m, m.P2, 80m, 2, Vencida);
        Assert.Equal(2, (await e.ObtenerAsync("/api/v1/com/cotizaciones-proveedor", m.Comprador)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/com/cotizaciones-proveedor?vigentes=true", m.Comprador)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, (await e.ObtenerAsync($"/api/v1/com/cotizaciones-proveedor?proveedorId={m.P2}", m.Comprador)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(2, (await e.ObtenerAsync($"/api/v1/com/cotizaciones-proveedor?conceptoId={m.C.Producto}", m.Comprador)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, (await e.ObtenerAsync($"/api/v1/com/cotizaciones-proveedor?conceptoId={Guid.NewGuid()}", m.Comprador)).Cuerpo.GetProperty("total").GetInt32());
    }

    [Fact(Timeout = 240_000)]
    public async Task FR_COM_007_validaciones_permisos_costos_y_aislamiento_por_sucursal()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var alta = (object cuerpo, string token) => e.ConClaveAsync(HttpMethod.Post, "/api/v1/com/cotizaciones-proveedor", token, cuerpo, Guid.NewGuid().ToString());
        var producto = m.C.Producto;

        Assert.Equal("core.datos_invalidos", (await alta(Cuerpo(Guid.CreateVersion7(), m.C.Proveedor, producto, -1m, 1, Vigente), m.Comprador)).Codigo);
        Assert.Equal("core.datos_invalidos", (await alta(Cuerpo(Guid.CreateVersion7(), m.C.Proveedor, producto, 1.00001m, 1, Vigente), m.Comprador)).Codigo);
        Assert.Equal("core.datos_invalidos", (await alta(Cuerpo(Guid.CreateVersion7(), m.C.Proveedor, producto, 1m, -1, Vigente), m.Comprador)).Codigo);
        Assert.Equal("core.datos_invalidos", (await alta(Cuerpo(Guid.CreateVersion7(), m.C.Proveedor, producto, 1m, 1, Vigente, cantidad: 0m), m.Comprador)).Codigo);
        Assert.Equal("core.datos_invalidos", (await alta(Cuerpo(Guid.CreateVersion7(), m.C.Proveedor, Guid.NewGuid().ToString(), 1m, 1, Vigente), m.Comprador)).Codigo);
        Assert.Equal("core.datos_invalidos", (await alta(new { cotizacionId = Guid.CreateVersion7(), proveedorId = m.C.Proveedor, lineas = Array.Empty<object>(), fecha = "2026-12-01" }, m.Comprador)).Codigo);
        Assert.Equal("core.datos_invalidos", (await alta(new { cotizacionId = Guid.CreateVersion7(), proveedorId = m.C.Proveedor, lineas = new[] { new { lineaId = Guid.CreateVersion7(), conceptoId = producto, cantidad = 1m, costoUnitario = 1m } } }, m.Comprador)).Codigo);
        Assert.Equal("core.datos_invalidos", (await alta(Cuerpo(Guid.CreateVersion7(), m.C.Proveedor, producto, 1m, 1, Vigente, requisicion: Guid.NewGuid().ToString()), m.Comprador)).Codigo);
        Assert.Equal(0, await e.ContarAsync("com_cotizacion_proveedor"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'com_cotizacion_proveedor'"));

        // Proveedor: sin rol de proveedor, inexistente y bloqueado para compras.
        var cliente = await e.TerceroOkAsync(m.C.Admin, "Cliente Ficticio", "ABC010101XX4", ["cliente"]);
        Assert.Equal("com.proveedor.no_valido", (await alta(Cuerpo(Guid.CreateVersion7(), cliente, producto, 1m, 1, Vigente), m.Comprador)).Codigo);
        Assert.Equal("com.proveedor.no_valido", (await alta(Cuerpo(Guid.CreateVersion7(), Guid.NewGuid().ToString(), producto, 1m, 1, Vigente), m.Comprador)).Codigo);
        var bloqueo = await e.PublicarAsync($"/api/v1/ter/terceros/{m.P3}/bloquear", m.C.Admin, new { bloqueadoVentas = false, bloqueadoCompras = true, motivo = "x", version = 1 });
        Assert.True(bloqueo.Estado == HttpStatusCode.OK, bloqueo.Texto);
        Assert.Equal("com.proveedor.bloqueado", (await alta(Cuerpo(Guid.CreateVersion7(), m.P3, producto, 1m, 1, Vigente), m.Comprador)).Codigo);

        // Una línea de requisición debe ser de la requisición indicada y del mismo concepto.
        var (requisicion, linea) = await RequisicionAsync(m);
        var otroConcepto = await e.ProductoAsync(m.C.Admin, await e.UnidadAsync(m.C.Admin, "OTR"), "COM-2");
        Assert.Equal("core.datos_invalidos", (await alta(Cuerpo(Guid.CreateVersion7(), m.C.Proveedor, otroConcepto, 1m, 1, Vigente, requisicion, Guid.Parse(linea)), m.Comprador)).Codigo);
        Assert.Equal("core.datos_invalidos", (await alta(Cuerpo(Guid.CreateVersion7(), m.C.Proveedor, producto, 1m, 1, Vigente, null, Guid.Parse(linea)), m.Comprador)).Codigo);
        Assert.Equal("core.datos_invalidos", (await alta(Cuerpo(Guid.CreateVersion7(), m.C.Proveedor, producto, 1m, 1, Vigente, requisicion, Guid.NewGuid()), m.Comprador)).Codigo);
        var buena = await alta(Cuerpo(Guid.CreateVersion7(), m.C.Proveedor, producto, 1m, 1, Vigente, requisicion, Guid.Parse(linea)), m.Comprador);
        Assert.Equal(HttpStatusCode.Created, buena.Estado);
        Assert.Equal(linea, buena.Cuerpo.GetProperty("lineas")[0].GetProperty("requisicionLineaId").GetString());

        // Permisos: quien no tiene com.compra.registrar, 403; sin cat.costo.consultar no escribe ni lee costos, pero sí descarta sin ver costos.
        var id = buena.Propiedad("id")!;
        Assert.Equal(HttpStatusCode.Forbidden, (await alta(Cuerpo(Guid.CreateVersion7(), m.C.Proveedor, producto, 1m, 1, Vigente), m.Solicita)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await alta(Cuerpo(Guid.CreateVersion7(), m.C.Proveedor, producto, 1m, 1, Vigente), m.SinCosto)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"/api/v1/com/cotizaciones-proveedor/{id}", m.SinCosto)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/com/cotizaciones-proveedor", m.SinCosto)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/com/cotizaciones-proveedor", m.Solicita)).Estado);
        var sinCosto = await e.ConClaveAsync(HttpMethod.Post, $"/api/v1/com/cotizaciones-proveedor/{id}/descartar", m.SinCosto, new { version = 1 }, Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.OK, sinCosto.Estado);
        Assert.DoesNotContain("costoUnitario", sinCosto.Texto, StringComparison.Ordinal);

        // Otra sucursal: no existe para esta (404 en detalle, fuera de la lista y de la comparación, y no se descarta).
        var ajena = (await RegistrarAsync(m, m.C.Proveedor, 5m, 1, Vigente));
        await e.EjecutarAsync($"UPDATE com_cotizacion_proveedor_linea SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE cotizacion_id = UUID_TO_BIN('{ajena}')");
        await e.EjecutarAsync($"UPDATE com_cotizacion_proveedor SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE id = UUID_TO_BIN('{ajena}')");
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/com/cotizaciones-proveedor/{ajena}", m.Comprador)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ConClaveAsync(HttpMethod.Post, $"/api/v1/com/cotizaciones-proveedor/{ajena}/descartar", m.Comprador, new { version = 1 }, Guid.NewGuid().ToString())).Estado);
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/com/cotizaciones-proveedor", m.Comprador)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, (await e.ObtenerAsync($"/api/v1/com/cotizaciones-proveedor/comparacion?conceptoId={producto}", m.Comprador)).Cuerpo.GetProperty("renglones").GetArrayLength());
    }

    [Fact(Timeout = 240_000)]
    public async Task FR_COM_007_descartar_con_version_bitacora_y_evento_y_no_se_descarta_dos_veces()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var id = await RegistrarAsync(m, m.C.Proveedor, 100m, 5, Vigente);
        var ruta = $"/api/v1/com/cotizaciones-proveedor/{id}/descartar";

        Assert.Equal("core.datos_invalidos", (await e.ConClaveAsync(HttpMethod.Post, ruta, m.Comprador, new { }, Guid.NewGuid().ToString())).Codigo);
        Assert.Equal(HttpStatusCode.Conflict, (await e.ConClaveAsync(HttpMethod.Post, ruta, m.Comprador, new { version = 7 }, Guid.NewGuid().ToString())).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ConClaveAsync(HttpMethod.Post, ruta, m.Solicita, new { version = 1 }, Guid.NewGuid().ToString())).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ConClaveAsync(HttpMethod.Post, $"/api/v1/com/cotizaciones-proveedor/{Guid.NewGuid()}/descartar", m.Comprador, new { version = 1 }, Guid.NewGuid().ToString())).Estado);
        Assert.Equal(0, await e.ContarAsync("com_cotizacion_proveedor", "descartada = 1"));

        var d = await e.ConClaveAsync(HttpMethod.Post, ruta, m.Comprador, new { version = 1 }, "k-d-1");
        Assert.Equal(HttpStatusCode.OK, d.Estado);
        Assert.True(d.Cuerpo.GetProperty("descartada").GetBoolean());
        Assert.Equal(2, d.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'com_cotizacion_proveedor' AND accion = 'descartar'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.cotizacion_proveedor.descartada'"));

        // Repetir la misma clave devuelve lo guardado; otra clave sobre la ya descartada es 422 con el estado.
        Assert.Equal(d.Texto, (await e.ConClaveAsync(HttpMethod.Post, ruta, m.Comprador, new { version = 1 }, "k-d-1")).Texto);
        var otra = await e.ConClaveAsync(HttpMethod.Post, ruta, m.Comprador, new { version = 2 }, Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, otra.Estado);
        Assert.Equal("com.cotizacion_proveedor.estado_no_valido", otra.Codigo);
        Assert.Equal("descartada", otra.Propiedad("estado"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.cotizacion_proveedor.descartada'"));

        // Una descartada no es vigente ni entra a la comparación; la lista general la sigue mostrando.
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/com/cotizaciones-proveedor?vigentes=true", m.Comprador)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/com/cotizaciones-proveedor", m.Comprador)).Cuerpo.GetProperty("total").GetInt32());
    }
}

/// <summary>Reglas puras de la comparación (SPEC-COM-002 §5.2, DN-05): marcas, empates y el día límite de la vigencia.</summary>
public sealed class ReglasDeCotizacionPruebas
{
    [Fact]
    public void FR_COM_007_el_menor_costo_y_el_menor_plazo_se_marcan_por_separado_y_los_empates_se_marcan_todos()
    {
        var marcas = ReglasDeCotizacion.Marcar([(100m, 5), (95m, 9), (95m, 9), (96m, null)]);
        Assert.Equal([(false, true), (true, false), (true, false), (false, false)], marcas);
        Assert.Equal([(true, true), (true, true)], ReglasDeCotizacion.Marcar([(10m, 3), (10m, 3)]));
    }

    [Fact]
    public void FR_COM_007_sin_ningun_plazo_nadie_es_menor_plazo_y_un_plazo_cero_si_cuenta()
    {
        Assert.Equal([(true, false), (false, false)], ReglasDeCotizacion.Marcar([(1m, null), (2m, null)]));
        Assert.Equal([(false, true), (true, false)], ReglasDeCotizacion.Marcar([(5m, 0), (4m, 1)]));
        Assert.Empty(ReglasDeCotizacion.Marcar([]));
    }

    [Fact]
    public void FR_COM_007_vence_solo_si_la_vigencia_es_anterior_a_hoy_y_sin_vigencia_nunca_vence()
    {
        var hoy = new DateOnly(2026, 12, 6);
        Assert.False(ReglasDeCotizacion.EstaVencida(hoy, hoy));
        Assert.True(ReglasDeCotizacion.EstaVencida(hoy.AddDays(-1), hoy));
        Assert.False(ReglasDeCotizacion.EstaVencida(hoy.AddDays(1), hoy));
        Assert.False(ReglasDeCotizacion.EstaVencida(null, hoy));
        Assert.False(ReglasDeCotizacion.EsComparable(true, null, hoy));
        Assert.False(ReglasDeCotizacion.EsComparable(false, hoy.AddDays(-1), hoy));
        Assert.True(ReglasDeCotizacion.EsComparable(false, hoy, hoy));
    }
}
