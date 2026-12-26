using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Ventas.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-047 parte 1, SPEC-VEN-002 §5.1, criterios 1 a 9 por HTTP: cotizar con el cálculo de la venta, convertir sin efecto, precio firme, autorización heredada, carreras con una conexión que
/// retiene el bloqueo, visibilidad y aislamiento. Los nombres del contrato van escritos aquí (L4). Datos ficticios.
/// </summary>
public sealed class CotizacionesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/ven/cotizaciones";

    private sealed record Mundo(EscenarioDeSesion E, Tienda T, string Vendedor, string Cliente, string Producto);

    private async Task<Mundo> PrepararAsync(bool vigencia = true, IReadOnlyDictionary<string, decimal>? limites = null)
    {
        var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var serie = await e.PublicarAsync("/api/v1/core/series", t.Admin, new { tipoDocumento = "ven.cotizacion", prefijo = "S1C-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        if (vigencia)
        {
            await e.ParametroAsync(t.Admin, "ven.cotizacion_vigencia_dias", "sucursal", "30");
        }

        var vendedor = await e.UsuarioConLimitesAsync("vendedor", [.. EscenarioVentas.PermisosDeVender, "ven.cotizacion.crear"], limites);
        var cliente = await e.ClienteAsync(t, "Cliente de cotizaciones");
        var producto = await e.ProductoAsync(t, "COT-1", 100m, existencia: 100m, costo: 47.31m);
        return new Mundo(e, t, vendedor, cliente, producto);
    }

    private static object Cuerpo(string id, string? cliente, IEnumerable<LineaDePrueba> lineas, decimal total, string? observaciones = null, IEnumerable<string>? autorizaciones = null) => new
    {
        cotizacionId = id,
        clienteId = cliente,
        lineas = lineas.Select(l => new { lineaId = l.Id, conceptoId = l.Concepto, cantidad = l.Cantidad, precioManual = l.PrecioManual, descuentoManual = l.DescuentoManual, autorizacionIds = autorizaciones }).ToList(),
        totalEsperado = total,
        observaciones,
    };

    private static Task<RespuestaHttp> CotizarAsync(Mundo m, string token, string id, IEnumerable<LineaDePrueba> lineas, decimal total, string? cliente = null, string? clave = null, IEnumerable<string>? autorizaciones = null) =>
        m.E.ConClaveAsync(HttpMethod.Post, Ruta, token, Cuerpo(id, cliente ?? m.Cliente, lineas, total, null, autorizaciones), clave);

    private static async Task<(string Id, RespuestaHttp Respuesta)> CotizadaAsync(Mundo m, decimal cantidad = 10m, string? cliente = null)
    {
        var id = EscenarioVentas.NuevoId();
        var r = await CotizarAsync(m, m.Vendedor, id, [new LineaDePrueba(m.Producto, cantidad)], cantidad * 100m, cliente);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return (id, r);
    }

    /// <summary>Un precio nuevo vigente desde ahora: avanza el reloj del escenario para que el anterior ya haya empezado (el escenario fija la hora).</summary>
    private static Task<RespuestaHttp> SubirPrecioAsync(Mundo m, decimal precio)
    {
        m.E.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        return m.E.PrecioAsync(m.T.Admin, m.Producto, m.T.Lista, precio);
    }

    private static string LineaId(RespuestaHttp r, int i = 0) => r.Cuerpo.GetProperty("lineas")[i].GetProperty("id").GetString()!;

    private static Task<RespuestaHttp> VenderDeAsync(Mundo m, string token, string cotizacionId, string lineaCotizacion, decimal cantidad, decimal total, string? cliente = null, string? documentoId = null, IEnumerable<object>? extras = null) =>
        m.E.ConClaveAsync(
            HttpMethod.Post, "/api/v1/ven/documentos", token,
            new
            {
                documentoId = documentoId ?? EscenarioVentas.NuevoId(),
                clienteId = cliente,
                cotizacionId,
                lineas = new object[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = m.Producto, cantidad, cotizacionLineaId = lineaCotizacion } }.Concat(extras ?? []).ToList(),
                totalEsperado = total,
                aCredito = false,
            },
            null);

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN_06_crear_calcula_como_la_venta_guarda_la_copia_asigna_folio_y_la_respuesta_no_trae_costo_ni_margen_con_el_contrato_de_pantalla()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var calculo = await e.CalcularAsync(m.Vendedor, [new LineaDePrueba(m.Producto, 3m)], m.Cliente);
        Assert.Equal(300m, calculo.Cuerpo.GetProperty("totales").GetProperty("total").GetDecimal());
        var (id, r) = await CotizadaAsync(m, 3m);

        Assert.Equal($"{Ruta}/{id}", r.Original.Headers.Location?.OriginalString, ignoreCase: true);
        string[] esperadas = ["id", "folio", "estado", "cliente", "unidadId", "contextoDeBusqueda", "vigenteHasta", "moneda", "preciosConImpuesto", "subtotal", "descuentoTotal", "impuestos", "total", "lineas", "conversiones", "perdida", "observaciones", "creadaPor", "creadaEn", "version", "unidad"]; // unidad: IT-608
        Assert.Equal(esperadas.Order(StringComparer.Ordinal), r.Cuerpo.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(("S1C-000001", "abierta", 300m, 1), (r.Propiedad("folio"), r.Propiedad("estado"), r.Importe("total"), r.Cuerpo.GetProperty("version").GetInt32()));
        var linea = r.Cuerpo.GetProperty("lineas")[0];
        Assert.Equal((3m, 0m, 3m, 100m), (linea.GetProperty("cantidad").GetDecimal(), linea.GetProperty("cantidadConvertida").GetDecimal(), linea.GetProperty("pendiente").GetDecimal(), linea.GetProperty("precioLista").GetDecimal()));
        foreach (var propiedad in new[] { "unidad", "descuento", "precioAplicado", "base", "impuestos", "importe", "autorizaciones", "listaPrecioId", "codigo", "descripcion" })
        {
            Assert.True(linea.TryGetProperty(propiedad, out _), propiedad);
        }

        var vigente = DateTime.Parse(r.Propiedad("vigenteHasta")!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange((vigente.Date - e.Reloj.Ahora.UtcDateTime.Date).TotalDays, 29, 31);
        Assert.DoesNotContain("47.31", r.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("costo", r.Texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("margen", r.Texto, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ven.cotizacion.creada'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'ven_cotizacion' AND accion = 'crear'"));
        Assert.Equal(0, await e.ContarAsync("inv_reserva")); // no reserva (SPEC-VEN-002 §6.4)

        // Cambia el precio de lista: la cotización guarda la copia (BR-CAT-002).
        Assert.Equal(HttpStatusCode.Created, (await SubirPrecioAsync(m, 150m)).Estado);
        var otra = await e.ObtenerAsync($"{Ruta}/{id}", m.Vendedor);
        Assert.Equal((100m, 300m), (otra.Cuerpo.GetProperty("lineas")[0].GetProperty("precioLista").GetDecimal(), otra.Importe("total")));
        var lista = await e.ObtenerAsync(Ruta + "?estado=abierta", m.Vendedor);
        Assert.Equal(1, lista.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(["id", "folio", "estado", "cliente", "total", "vigenteHasta", "creadaPor", "creadaEn"], lista.Cuerpo.GetProperty("datos")[0].EnumerateObject().Select(p => p.Name));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN_06_sin_vigencia_o_con_total_viejo_o_publico_general_responde_el_error_del_contrato_y_no_deja_nada_ni_consume_folio()
    {
        var m = await PrepararAsync(vigencia: false);
        using var e = m.E;
        var sinVigencia = await CotizarAsync(m, m.Vendedor, EscenarioVentas.NuevoId(), [new LineaDePrueba(m.Producto, 1m)], 100m);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.cotizacion.vigencia_no_configurada"), (sinVigencia.Estado, sinVigencia.Codigo));
        await e.ParametroAsync(m.T.Admin, "ven.cotizacion_vigencia_dias", "sucursal", "5");

        var viejo = await CotizarAsync(m, m.Vendedor, EscenarioVentas.NuevoId(), [new LineaDePrueba(m.Producto, 1m)], 99m);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.calculo.desactualizado"), (viejo.Estado, viejo.Codigo));
        Assert.Equal(100m, viejo.Cuerpo.GetProperty("calculo").GetProperty("totales").GetProperty("total").GetDecimal());

        var publico = await e.PublicarAsync(Ruta, m.Vendedor, new { cotizacionId = EscenarioVentas.NuevoId(), lineas = new[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = m.Producto, cantidad = 1m } }, totalEsperado = 100m });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, publico.Estado);
        var sinLineas = await e.PublicarAsync(Ruta, m.Vendedor, new { cotizacionId = EscenarioVentas.NuevoId(), clienteId = m.Cliente, lineas = Array.Empty<object>(), totalEsperado = 0m });
        Assert.Equal("ven.documento.sin_lineas", sinLineas.Codigo);
        var inexistente = await CotizarAsync(m, m.Vendedor, EscenarioVentas.NuevoId(), [new LineaDePrueba(m.Producto, 1m)], 100m, cliente: EscenarioVentas.NuevoId());
        Assert.Equal("ven.cliente.no_valido", inexistente.Codigo);

        Assert.Equal(0, await e.ContarAsync("ven_cotizacion"));
        Assert.Equal(1, await e.ConsultarEscalarAsync<long>("SELECT siguiente FROM core_serie_folio WHERE tipo_documento = 'ven.cotizacion'"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo LIKE 'ven.cotizacion.%'"));

        // Un prospecto sí se cotiza (SPEC-VEN-002 §5.1), y un cliente bloqueado para ventas también.
        var prospecto = await e.TerceroOkAsync(m.T.Admin, "Prospecto de prueba", roles: ["prospecto"]);
        var aProspecto = await CotizarAsync(m, m.Vendedor, EscenarioVentas.NuevoId(), [new LineaDePrueba(m.Producto, 2m)], 200m, cliente: prospecto);
        Assert.True(aProspecto.Estado == HttpStatusCode.Created, aProspecto.Texto);
        var sinPermiso = await CotizarAsync(m, await e.UsuarioConLimitesAsync("sinpermiso", ["ven.venta.crear"]), EscenarioVentas.NuevoId(), [new LineaDePrueba(m.Producto, 1m)], 100m);
        Assert.Equal(HttpStatusCode.Forbidden, sinPermiso.Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_008_repetir_el_cotizacionId_con_el_mismo_contenido_devuelve_lo_mismo_tambien_dos_a_la_vez_y_con_otro_contenido_da_409()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        LineaDePrueba[] lineas = [new(m.Producto, 2m)];
        var id = EscenarioVentas.NuevoId();
        var primera = await CotizarAsync(m, m.Vendedor, id, lineas, 200m);
        var igual = await CotizarAsync(m, m.Vendedor, id, lineas, 200m);
        var otro = await CotizarAsync(m, m.Vendedor, id, [new LineaDePrueba(m.Producto, 3m, LineaId: lineas[0].Id)], 300m);
        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.Created, primera.Propiedad("folio")), (primera.Estado, igual.Estado, igual.Propiedad("folio")));
        Assert.Equal((HttpStatusCode.Conflict, "ven.cotizacion.ya_creada", primera.Propiedad("folio")), (otro.Estado, otro.Codigo, otro.Propiedad("folio")));

        // Diez cotizaciones, cada una enviada dos veces a la vez: una fila, un folio, un evento y una bitácora por cotización.
        var ids = Enumerable.Range(0, 10).Select(_ => EscenarioVentas.NuevoId()).ToList();
        var respuestas = await Task.WhenAll(ids.SelectMany(i => new[] { i, i }).Select(i => CotizarAsync(m, m.Vendedor, i, [new LineaDePrueba(m.Producto, 1m, LineaId: i)], 100m)));
        Assert.All(respuestas, r => Assert.True(r.Estado == HttpStatusCode.Created, r.Texto));
        for (var i = 0; i < ids.Count; i++)
        {
            Assert.Equal(respuestas[2 * i].Propiedad("folio"), respuestas[(2 * i) + 1].Propiedad("folio"));
        }

        Assert.Equal(11, await e.ContarAsync("ven_cotizacion"));
        Assert.Equal(12, await e.ConsultarEscalarAsync<long>("SELECT siguiente FROM core_serie_folio WHERE tipo_documento = 'ven.cotizacion'"));
        Assert.Equal(11, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ven.cotizacion.creada'"));
        Assert.Equal(11, await e.ContarAsync("core_bitacora", "entidad = 'ven_cotizacion' AND accion = 'crear'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN_06_una_cotizacion_ajena_sin_consultar_todas_es_404_por_id_y_no_sale_en_la_lista_y_otra_empresa_o_sucursal_nunca_se_ve()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, creada) = await CotizadaAsync(m);
        var otroVendedor = await e.UsuarioConLimitesAsync("otro", [.. EscenarioVentas.PermisosDeVender, "ven.cotizacion.crear"]);
        var supervisor = await e.UsuarioConLimitesAsync("jefe", [.. EscenarioVentas.PermisosDeVender, "ven.cotizacion.crear", "ven.cotizacion.consultar_todas"]);

        // Datos reales de otra sucursal y de otra empresa, con el mismo cliente y folio inventado.
        var otraSucursal = Guid.CreateVersion7();
        var otraEmpresa = Guid.CreateVersion7();
        string Fila(Guid cotizacion, Guid empresa, Guid sucursal, int numero) =>
            $"INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, estado, nombre_busqueda, creado_en) VALUES (UUID_TO_BIN('{cotizacion}'), UUID_TO_BIN('{empresa}'), 'fisica', 'Cliente ajeno', 'activo', 'cliente ajeno', UTC_TIMESTAMP(3)); INSERT INTO ven_cotizacion (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, estado, vigente_hasta, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, total, huella, creado_en, version) "
            + $"VALUES (UUID_TO_BIN('{cotizacion}'), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), 'X-', {numero}, 'X-{numero}', UUID_TO_BIN('{cotizacion}'), 'Ajeno', 'abierta', '2099-01-01', 'MXN', 1, 1, 0, 0, 1, REPEAT('a', 64), UTC_TIMESTAMP(3), 1)";
        await e.EjecutarAsync(Fila(otraSucursal, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId, 1));
        await e.EjecutarAsync(Fila(otraEmpresa, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId, 1));

        foreach (var ajena in new[] { otraSucursal.ToString(), otraEmpresa.ToString() })
        {
            foreach (var token in new[] { m.Vendedor, supervisor })
            {
                Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"{Ruta}/{ajena}", token)).Estado);
                Assert.Equal(HttpStatusCode.NotFound, (await e.ReemplazarAsync($"{Ruta}/{ajena}", token, new { lineas = Array.Empty<object>(), totalEsperado = 0m, version = 1 })).Estado);
                Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync($"{Ruta}/{ajena}/perder", token, new { motivoId = Guid.CreateVersion7(), version = 1 })).Estado);
                Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync($"{Ruta}/{ajena}/convertir", token, new { })).Estado);
            }
        }

        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"{Ruta}/{id}", otroVendedor)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync($"{Ruta}/{id}/convertir", otroVendedor, new { })).Estado);
        Assert.Equal(0, (await e.ObtenerAsync(Ruta, otroVendedor)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"{Ruta}/{id}", supervisor)).Estado);
        var todas = await e.ObtenerAsync(Ruta, supervisor);
        Assert.Equal(1, todas.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(id, todas.Cuerpo.GetProperty("datos")[0].GetProperty("id").GetString());
        Assert.Equal(creada.Propiedad("folio"), todas.Cuerpo.GetProperty("datos")[0].GetProperty("folio").GetString());
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await e.EnviarAsync(HttpMethod.Delete, $"{Ruta}/{id}", m.Vendedor)).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN_06_convertir_no_cambia_nada_y_la_cotizacion_cambia_solo_cuando_la_venta_se_confirma_con_el_precio_firme_aunque_cambie_la_lista()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, creada) = await CotizadaAsync(m, 10m);
        var linea = LineaId(creada);
        async Task<string> InstantaneaAsync() => await e.VolcarAsync("ven_cotizacion") + await e.VolcarAsync("ven_cotizacion_linea") + await e.ContarAsync("ven_documento") + "/" + await e.ContarAsync("syn_bandeja_salida", "tipo LIKE 'ven.cotizacion.%'");
        var antes = await InstantaneaAsync();

        // Sube la lista: la cotización vigente conserva su precio.
        Assert.Equal(HttpStatusCode.Created, (await SubirPrecioAsync(m, 150m)).Estado);
        var preparada = await e.PublicarAsync($"{Ruta}/{id}/convertir", m.Vendedor, new { lineas = new[] { new { cotizacionLineaId = linea, cantidad = 3m } } });
        Assert.True(preparada.Estado == HttpStatusCode.OK, preparada.Texto);
        Assert.Equal(("S1C-000001", id, m.Cliente, linea), (preparada.Propiedad("folio"), preparada.Propiedad("cotizacionId"), preparada.Cuerpo.GetProperty("venta").GetProperty("clienteId").GetString(), preparada.Cuerpo.GetProperty("venta").GetProperty("lineas")[0].GetProperty("cotizacionLineaId").GetString()));
        Assert.Equal(300m, preparada.Cuerpo.GetProperty("calculo").GetProperty("totales").GetProperty("total").GetDecimal());
        Assert.Equal(antes, await InstantaneaAsync()); // preparar no cambia nada (SPEC-VEN-002 §5.1, T1)

        // Sin lineas: convierte todo lo pendiente.
        var todo = await e.PublicarAsync($"{Ruta}/{id}/convertir", m.Vendedor, new { });
        Assert.Equal(1000m, todo.Cuerpo.GetProperty("calculo").GetProperty("totales").GetProperty("total").GetDecimal());

        // La venta de 3 de 10 vale lo de una cotización de 3: 300, y no 450 con la lista nueva; una línea nueva sin cotizacionLineaId sí lleva el precio de hoy.
        var parcial = await VenderDeAsync(m, m.Vendedor, id, linea, 3m, 300m, documentoId: null);
        Assert.True(parcial.Estado == HttpStatusCode.Created, parcial.Texto);
        Assert.Equal(300m, parcial.Importe("total"));
        var estado = await e.ObtenerAsync($"{Ruta}/{id}", m.Vendedor);
        Assert.Equal(("abierta", 3m, 7m, 2), (estado.Propiedad("estado"), estado.Cuerpo.GetProperty("lineas")[0].GetProperty("cantidadConvertida").GetDecimal(), estado.Cuerpo.GetProperty("lineas")[0].GetProperty("pendiente").GetDecimal(), estado.Cuerpo.GetProperty("version").GetInt32()));
        Assert.Equal(1, estado.Cuerpo.GetProperty("conversiones").GetArrayLength());
        Assert.Equal(parcial.Propiedad("folio"), estado.Cuerpo.GetProperty("conversiones")[0].GetProperty("folio").GetString());
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"origen_tipo = 'ven.cotizacion' AND origen_id = UUID_TO_BIN('{id}')"));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea", $"origen_linea_id = UUID_TO_BIN('{linea}')"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ven.cotizacion.convertida'"));
        var evento = JsonElement.Parse(await e.ConsultarEscalarAsync<string>("SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = 'ven.cotizacion.convertida'"));
        Assert.Equal((false, "abierta", 3m), (evento.GetProperty("completa").GetBoolean(), evento.GetProperty("estado").GetString(), evento.GetProperty("lineas")[0].GetProperty("cantidadConvertida").GetDecimal()));
        Assert.True(await e.ConsultarEscalarAsync<long>("SELECT secuencia FROM syn_bandeja_salida WHERE tipo = 'ven.cotizacion.convertida'") > await e.ConsultarEscalarAsync<long>("SELECT secuencia FROM syn_bandeja_salida WHERE tipo = 'ven.documento.confirmado'"));

        // Más de lo pendiente: 422 con lo pendiente; la línea nueva lleva el precio de hoy (150) y la de la cotización, el firme (100).
        var excede = await VenderDeAsync(m, m.Vendedor, id, linea, 8m, 800m);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.cotizacion.cantidad_excede", 7m), (excede.Estado, excede.Codigo, excede.Cuerpo.GetProperty("lineas")[0].GetProperty("pendiente").GetDecimal()));
        var mezcla = await VenderDeAsync(
            m, m.Vendedor, id, linea, 7m, 700m + 150m, extras: [new { lineaId = EscenarioVentas.NuevoId(), conceptoId = m.Producto, cantidad = 1m }]);
        Assert.True(mezcla.Estado == HttpStatusCode.Created, mezcla.Texto);
        var cerrada = await e.ObtenerAsync($"{Ruta}/{id}", m.Vendedor);
        Assert.Equal(("convertida", 10m, 0m), (cerrada.Propiedad("estado"), cerrada.Cuerpo.GetProperty("lineas")[0].GetProperty("cantidadConvertida").GetDecimal(), cerrada.Cuerpo.GetProperty("lineas")[0].GetProperty("pendiente").GetDecimal()));

        // Ya convertida: 409 por la venta y por convertir; editar y perder también.
        Assert.Equal("ven.cotizacion.transicion_invalida", (await VenderDeAsync(m, m.Vendedor, id, linea, 1m, 100m)).Codigo);
        Assert.Equal(HttpStatusCode.Conflict, (await e.PublicarAsync($"{Ruta}/{id}/convertir", m.Vendedor, new { })).Estado);
        Assert.Equal("ven.cotizacion.transicion_invalida", (await e.PublicarAsync($"{Ruta}/{id}/perder", m.Vendedor, new { motivoId = Guid.CreateVersion7(), version = cerrada.Cuerpo.GetProperty("version").GetInt32() })).Codigo);
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_VEN_51_AC_VEN_06_vencida_no_conserva_precios_ni_se_convierte_aunque_la_tarea_no_haya_corrido_y_la_tarea_vence_una_vez_y_se_pierde_con_motivo()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, creada) = await CotizadaAsync(m, 4m);
        var linea = LineaId(creada);
        await e.EjecutarAsync($"UPDATE ven_cotizacion SET vigente_hasta = '2026-01-01' WHERE id = UUID_TO_BIN('{id}')");

        // La tarea no ha corrido: sigue «abierta» pero vencida por fecha; ni convertir ni vender conservan el precio cotizado.
        Assert.Equal(("ven.cotizacion.vencida", HttpStatusCode.UnprocessableEntity), ((await e.PublicarAsync($"{Ruta}/{id}/convertir", m.Vendedor, new { })).Codigo, (await e.PublicarAsync($"{Ruta}/{id}/convertir", m.Vendedor, new { })).Estado));
        Assert.Equal(("ven.cotizacion.vencida", 0), ((await VenderDeAsync(m, m.Vendedor, id, linea, 4m, 400m)).Codigo, await e.ContarAsync("ven_documento")));

        await using (var alcance = e.Servicios.CreateAsyncScope())
        {
            var vencer = alcance.ServiceProvider.GetRequiredService<VencerCotizaciones>();
            Assert.Equal(1, await vencer.EjecutarAsync(CancellationToken.None));
            Assert.Equal(0, await vencer.EjecutarAsync(CancellationToken.None)); // repetir no cambia nada
        }

        var vencida = await e.ObtenerAsync($"{Ruta}/{id}", m.Vendedor);
        Assert.Equal(("vencida", 2), (vencida.Propiedad("estado"), vencida.Cuerpo.GetProperty("version").GetInt32()));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ven.cotizacion.vencida'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'ven_cotizacion' AND accion = 'vencer'"));
        Assert.Equal(HttpStatusCode.Conflict, (await e.ReemplazarAsync($"{Ruta}/{id}", m.Vendedor, new { lineas = Array.Empty<object>(), totalEsperado = 0m, version = 2 })).Estado);

        // Perder: motivo obligatorio y del catálogo; de vencida pasa a perdida; después, 409.
        var motivo = Guid.CreateVersion7();
        await e.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{motivo}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'PRECIO', 'Precio muy alto', 'perdidaCotizacion', 1, UTC_TIMESTAMP(3))");
        Assert.Equal("ven.cotizacion.motivo_requerido", (await e.PublicarAsync($"{Ruta}/{id}/perder", m.Vendedor, new { version = 2 })).Codigo);
        Assert.Equal("ven.cotizacion.motivo_requerido", (await e.PublicarAsync($"{Ruta}/{id}/perder", m.Vendedor, new { motivoId = Guid.CreateVersion7(), version = 2 })).Codigo);
        Assert.Equal("core.version_obsoleta", (await e.PublicarAsync($"{Ruta}/{id}/perder", m.Vendedor, new { motivoId = motivo, version = 1 })).Codigo);
        var perdida = await e.PublicarAsync($"{Ruta}/{id}/perder", m.Vendedor, new { motivoId = motivo, comentario = "Compró en otra parte", version = 2 });
        Assert.True(perdida.Estado == HttpStatusCode.OK, perdida.Texto);
        Assert.Equal(("perdida", "Precio muy alto", "Compró en otra parte"), (perdida.Propiedad("estado"), perdida.Cuerpo.GetProperty("perdida").GetProperty("motivo").GetProperty("descripcion").GetString(), perdida.Cuerpo.GetProperty("perdida").GetProperty("comentario").GetString()));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ven.cotizacion.perdida'"));
        Assert.Equal("ven.cotizacion.transicion_invalida", (await e.PublicarAsync($"{Ruta}/{id}/perder", m.Vendedor, new { motivoId = motivo, version = 3 })).Codigo);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN_06_perder_solo_acepta_un_motivo_activo_del_tipo_perdidaCotizacion()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, _) = await CotizadaAsync(m);
        var otroTipo = Guid.CreateVersion7();
        var buenoInactivo = Guid.CreateVersion7();
        var bueno = Guid.CreateVersion7();
        string Motivo(Guid motivo, string clave, string tipo, int activo) =>
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{motivo}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), '{clave}', 'Motivo {clave}', '{tipo}', {activo}, UTC_TIMESTAMP(3))";
        await e.EjecutarAsync(Motivo(otroTipo, "AJUSTE", "ajusteInventario", 1));
        await e.EjecutarAsync(Motivo(buenoInactivo, "VIEJO", "perdidaCotizacion", 0));
        await e.EjecutarAsync(Motivo(bueno, "PRECIO", "perdidaCotizacion", 1));

        // Un motivo existente y activo, pero de otro tipo, se rechaza igual que uno inexistente.
        Assert.Equal("ven.cotizacion.motivo_requerido", (await e.PublicarAsync($"{Ruta}/{id}/perder", m.Vendedor, new { motivoId = otroTipo, version = 1 })).Codigo);
        Assert.Equal("ven.cotizacion.motivo_requerido", (await e.PublicarAsync($"{Ruta}/{id}/perder", m.Vendedor, new { motivoId = buenoInactivo, version = 1 })).Codigo);
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ven.cotizacion.perdida'"));
        var r = await e.PublicarAsync($"{Ruta}/{id}/perder", m.Vendedor, new { motivoId = bueno, version = 1 });
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_VEN_51_AC_VEN_06_la_tarea_vence_cada_cotizacion_en_el_dia_local_de_su_sucursal_con_zonas_distintas()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        // Dos zonas que siempre difieren al menos un día de calendario (UTC-11 y UTC+14). Una cotización vigente hasta el día local de la primera:
        // en su zona todavía rige; en la otra ya pasó.
        const string Atras = "Pacific/Pago_Pago";
        const string Adelante = "Pacific/Kiritimati";
        await e.EjecutarAsync($"UPDATE core_empresa SET zona_horaria = '{Atras}' WHERE id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')");
        await e.EjecutarAsync($"UPDATE core_empresa SET zona_horaria = '{Adelante}' WHERE id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}')");
        var ahora = e.Reloj.Ahora;
        var diaAtras = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(ahora, TimeZoneInfo.FindSystemTimeZoneById(Atras)).DateTime);
        var diaAdelante = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(ahora, TimeZoneInfo.FindSystemTimeZoneById(Adelante)).DateTime);
        Assert.True(diaAdelante > diaAtras);

        var enAtras = Guid.CreateVersion7();
        var enAdelante = Guid.CreateVersion7();
        string Fila(Guid cotizacion, Guid empresa, Guid sucursal, int numero) =>
            $"INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, estado, nombre_busqueda, creado_en) VALUES (UUID_TO_BIN('{cotizacion}'), UUID_TO_BIN('{empresa}'), 'fisica', 'Cliente ajeno', 'activo', 'cliente ajeno', UTC_TIMESTAMP(3)); INSERT INTO ven_cotizacion (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, estado, vigente_hasta, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, total, huella, creado_en, version) "
            + $"VALUES (UUID_TO_BIN('{cotizacion}'), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), 'Z-', {numero}, 'Z-{numero}', UUID_TO_BIN('{cotizacion}'), 'Zona', 'abierta', '{diaAtras:yyyy-MM-dd}', 'MXN', 1, 1, 0, 0, 1, REPEAT('b', 64), UTC_TIMESTAMP(3), 1)";
        await e.EjecutarAsync(Fila(enAtras, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId, 1));
        await e.EjecutarAsync(Fila(enAdelante, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId, 1));

        await using (var alcance = e.Servicios.CreateAsyncScope())
        {
            var vencer = alcance.ServiceProvider.GetRequiredService<VencerCotizaciones>();
            Assert.Equal(1, await vencer.EjecutarAsync(CancellationToken.None));
        }

        Assert.Equal(1, await e.ContarAsync("ven_cotizacion", $"id = UUID_TO_BIN('{enAdelante}') AND estado = 'vencida'"));
        Assert.Equal(1, await e.ContarAsync("ven_cotizacion", $"id = UUID_TO_BIN('{enAtras}') AND estado = 'abierta'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN_06_editar_recalcula_a_precios_de_hoy_renueva_la_vigencia_y_deja_valor_anterior_y_evento_y_con_conversiones_da_409()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, creada) = await CotizadaAsync(m, 2m);
        Assert.Equal(HttpStatusCode.Created, (await SubirPrecioAsync(m, 150m)).Estado);
        var lineaNueva = new LineaDePrueba(m.Producto, 2m);
        var editada = await e.ReemplazarAsync($"{Ruta}/{id}", m.Vendedor, new { lineas = new[] { new { lineaId = lineaNueva.Id, conceptoId = m.Producto, cantidad = 2m } }, totalEsperado = 300m, observaciones = "Corregida", version = 1 });
        Assert.True(editada.Estado == HttpStatusCode.OK, editada.Texto);
        Assert.Equal(("S1C-000001", 300m, 2, "Corregida"), (editada.Propiedad("folio"), editada.Importe("total"), editada.Cuerpo.GetProperty("version").GetInt32(), editada.Propiedad("observaciones")));
        Assert.Equal(150m, editada.Cuerpo.GetProperty("lineas")[0].GetProperty("precioLista").GetDecimal());
        Assert.Equal(1, await e.ContarAsync("ven_cotizacion_linea"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ven.cotizacion.actualizada'"));
        Assert.Contains("200", await e.ConsultarEscalarAsync<string>("SELECT CAST(valores_anteriores AS CHAR) FROM core_bitacora WHERE entidad = 'ven_cotizacion' AND accion = 'editar'"), StringComparison.Ordinal);
        Assert.Equal("core.version_obsoleta", (await e.ReemplazarAsync($"{Ruta}/{id}", m.Vendedor, new { lineas = Array.Empty<object>(), totalEsperado = 0m, version = 1 })).Codigo);

        // Con una venta ya hecha ya no se corrige.
        var vendida = await VenderDeAsync(m, m.Vendedor, id, LineaId(editada), 1m, 150m);
        Assert.True(vendida.Estado == HttpStatusCode.Created, vendida.Texto);
        var sinCambio = await e.ReemplazarAsync($"{Ruta}/{id}", m.Vendedor, new { lineas = new[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = m.Producto, cantidad = 1m } }, totalEsperado = 150m, version = 3 });
        Assert.Equal((HttpStatusCode.Conflict, "ven.cotizacion.con_conversiones"), (sinCambio.Estado, sinCambio.Codigo));
    }

    [Fact(Timeout = 300_000)]
    public async Task DEC_147_la_autorizacion_de_cotizar_se_hereda_a_la_venta_sin_consumir_otra_y_no_cubre_otro_cliente_ni_lineas_nuevas()
    {
        var m = await PrepararAsync(limites: new Dictionary<string, decimal> { ["ven.descuento.manual"] = 5m });
        using var e = m.E;
        var otroCliente = await e.ClienteAsync(m.T, "Otro cliente");
        LineaDePrueba[] lineas = [new(m.Producto, 10m, DescuentoManual: 15m)];
        var id = EscenarioVentas.NuevoId();
        var pide = await CotizarAsync(m, m.Vendedor, id, lineas, 850m);
        Assert.Equal((HttpStatusCode.PreconditionRequired, "ven.descuento.autorizar"), (pide.Estado, pide.Propiedad("accion")));
        Assert.Equal(0, await e.ContarAsync("ven_cotizacion"));
        await e.AprobarAsync(m.T, pide.Propiedad("solicitudId")!);

        // La autorización del cotizar liga el cliente (DEC-147): con otro cliente no sirve.
        var conOtro = await CotizarAsync(m, m.Vendedor, id, lineas, 850m, cliente: otroCliente, autorizaciones: [pide.Propiedad("solicitudId")!]);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.autorizacion.no_valida"), (conOtro.Estado, conOtro.Codigo));
        var creada = await CotizarAsync(m, m.Vendedor, id, lineas, 850m, autorizaciones: [pide.Propiedad("solicitudId")!]);
        Assert.True(creada.Estado == HttpStatusCode.Created, creada.Texto);
        Assert.Equal("ven.descuento.autorizar", creada.Cuerpo.GetProperty("lineas")[0].GetProperty("autorizaciones")[0].GetProperty("accion").GetString());
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", "estado = 'usada'"));

        // Convertir sin cambios no vuelve a pedirla: hereda la referencia (heredada = 1) y no consume otra.
        var linea = LineaId(creada);
        var vendida = await VenderDeAsync(m, m.Vendedor, id, linea, 4m, 340m);
        Assert.True(vendida.Estado == HttpStatusCode.Created, vendida.Texto);
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", "estado = 'usada'"));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea_autorizacion", "heredada = 1"));
        Assert.Equal(0, await e.ContarAsync("ven_documento_linea_autorizacion", "heredada = 0"));

        // Con otro cliente: 422 y nada cambia. Con una línea nueva con descuento sobre el límite: pide autorización nueva (428).
        var distinto = await VenderDeAsync(m, m.Vendedor, id, linea, 1m, 85m, cliente: otroCliente);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.cotizacion.cliente_distinto"), (distinto.Estado, distinto.Codigo));
        var conManual = await e.ConClaveAsync(
            HttpMethod.Post, "/api/v1/ven/documentos", m.Vendedor,
            new { documentoId = EscenarioVentas.NuevoId(), cotizacionId = id, lineas = new object[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = m.Producto, cantidad = 1m, cotizacionLineaId = linea, descuentoManual = 15m } }, totalEsperado = 85m }, null);
        Assert.Equal("ven.cotizacion.linea_con_precio_propio", conManual.Codigo);
        var nueva = await e.ConClaveAsync(
            HttpMethod.Post, "/api/v1/ven/documentos", m.Vendedor,
            new { documentoId = EscenarioVentas.NuevoId(), cotizacionId = id, lineas = new object[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = m.Producto, cantidad = 1m, descuentoManual = 15m } }, totalEsperado = 85m }, null);
        Assert.Equal(HttpStatusCode.PreconditionRequired, nueva.Estado);
        Assert.Equal(1, await e.ContarAsync("ven_documento"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN_06_dos_ventas_a_la_vez_de_la_misma_cotizacion_no_convierten_mas_de_lo_pendiente_y_perder_o_vender_con_el_bloqueo_retenido_deja_un_ganador()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, creada) = await CotizadaAsync(m, 10m);
        var linea = LineaId(creada);

        // Cuatro ventas de 4 a la vez de lo mismo (10 pendientes): como máximo dos pasan; las demás, 422 con lo pendiente; nunca más de lo cotizado.
        var ventas = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => VenderDeAsync(m, m.Vendedor, id, linea, 4m, 400m)));
        Assert.Equal(2, ventas.Count(v => v.Estado == HttpStatusCode.Created));
        Assert.All(ventas.Where(v => v.Estado != HttpStatusCode.Created), v => Assert.Equal("ven.cotizacion.cantidad_excede", v.Codigo));
        Assert.Equal(8m, await e.ConsultarEscalarAsync<decimal>($"SELECT cantidad_convertida FROM ven_cotizacion_linea WHERE id = UUID_TO_BIN('{linea}')"));
        Assert.Equal(2, await e.ContarAsync("ven_documento"));
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ven.cotizacion.convertida'"));

        // Traslape real: una conexión retiene el bloqueo de la cotización; la venta espera; mientras tanto se pierde la cotización; al soltar, la venta decide con lo nuevo (409) y no deja nada.
        await using var retiene = new MySqlConnection(e.Cadena);
        await retiene.OpenAsync();
        await using var transaccion = await retiene.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        await using (var bloquea = new MySqlCommand($"SELECT version FROM ven_cotizacion WHERE id = UUID_TO_BIN('{id}') FOR UPDATE", retiene, transaccion))
        {
            _ = await bloquea.ExecuteScalarAsync();
        }

        var documentos = await e.ContarAsync("ven_documento");
        var esperando = VenderDeAsync(m, m.Vendedor, id, linea, 1m, 100m);
        var perdiendo = e.PublicarAsync($"{Ruta}/{id}/perder", m.Vendedor, new { motivoId = Guid.CreateVersion7(), version = 3 });
        await Task.Delay(1500);
        Assert.False(esperando.IsCompleted, "La venta debía esperar el bloqueo de la cotización.");
        Assert.False(perdiendo.IsCompleted, "Perder debía esperar el bloqueo de la cotización.");
        await using (var cambia = new MySqlCommand($"UPDATE ven_cotizacion SET estado = 'vencida', version = version + 1 WHERE id = UUID_TO_BIN('{id}')", retiene, transaccion))
        {
            _ = await cambia.ExecuteNonQueryAsync();
        }

        await transaccion.CommitAsync();
        var venta = await esperando.WaitAsync(TimeSpan.FromSeconds(60));
        var perder = await perdiendo.WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.cotizacion.vencida"), (venta.Estado, venta.Codigo));
        Assert.Equal("core.version_obsoleta", perder.Codigo); // decidió después de bloquear: vio la versión nueva, no la que tenía al llegar
        Assert.Equal(documentos, await e.ContarAsync("ven_documento"));
        Assert.Equal(8m, await e.ConsultarEscalarAsync<decimal>($"SELECT cantidad_convertida FROM ven_cotizacion_linea WHERE id = UUID_TO_BIN('{linea}')"));
    }
}
