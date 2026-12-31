using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Ventas.Aplicacion.Sincronizacion;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>Ayudas de IT-603 para dar de alta política y precio de sucursal por HTTP, con los nombres del contrato escritos aquí (L4). Datos ficticios.</summary>
internal static class PrecioDeSucursal
{
    public static async Task<string> GerenteAsync(EscenarioDeSesion e) =>
        await EscenarioCatalogo.UsuarioAsync(e, "gerente603", "cat.precio_sucursal.administrar", "cat.precio.consultar");

    public static async Task<RespuestaHttp> PoliticaAsync(EscenarioDeSesion e, string admin, string lista, decimal min, decimal max, string? categoriaId = null, int? version = null, DateTimeOffset? vigenteDesde = null)
    {
        var r = await e.ReemplazarAsync("/api/v1/cat/politicas-precio-sucursal", admin, new { listaPrecioId = lista, categoriaId, variacionMinPct = min, variacionMaxPct = max, version, vigenteDesde });
        return r;
    }

    public static async Task PrecioAsync(EscenarioDeSesion e, string gerente, string concepto, string lista, decimal importe)
    {
        var r = await e.PublicarAsync("/api/v1/cat/precios-sucursal", gerente, new { conceptoId = concepto, listaPrecioId = lista, importe, motivo = "Competencia local ficticia" });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
    }
}

/// <summary>
/// SPEC-CAT-002 §5, §6 y §8 (IT-603): la venta toma el precio de la sucursal de la sesión dentro de la política, y la copia de lo vendido guarda su origen (BR-VEN-007) al calcular,
/// cotizar, convertir, confirmar, por origen y en la sincronización. AC-V2-03 a 05 y la primera mitad de AC-V2-06. Los porcentajes (-10 % y +5 %) y los importes son de ejemplo,
/// no datos del negocio (DP-26).
/// </summary>
public sealed class PrecioDeSucursalEnLaVentaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Marco(EscenarioDeSesion E, Tienda T, string Gerente, string Producto);

    /// <summary>Producto con precio de empresa 100.00 y existencia, política -10 % .. +5 % y, si se pide, precio de sucursal 95.00 en S1.</summary>
    private async Task<Marco> MarcoAsync(bool conPrecioDeSucursal = true)
    {
        var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var gerente = await PrecioDeSucursal.GerenteAsync(e);
        var producto = await e.ProductoAsync(t, "PS-603", 100.00m, existencia: 20m);
        var politica = await PrecioDeSucursal.PoliticaAsync(e, t.Admin, t.Lista, -10m, 5m);
        Assert.True(politica.Estado == HttpStatusCode.OK, politica.Texto);
        if (conPrecioDeSucursal)
        {
            await PrecioDeSucursal.PrecioAsync(e, gerente, producto, t.Lista, 95.00m);
        }

        return new Marco(e, t, gerente, producto);
    }

    private static object Calculo(string producto, decimal cantidad = 1m) => new { lineas = new[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = producto, cantidad } } };

    private static Task<string> OrigenGuardadoAsync(EscenarioDeSesion e, string tabla, string lineaId) =>
        e.ConsultarEscalarAsync<string>($"SELECT COALESCE(precio_origen, 'NULO') FROM {tabla} WHERE id = UUID_TO_BIN('{lineaId}')");

    [Fact(Timeout = 300_000)]
    public async Task AC_V2_03_S1_obtiene_95_con_origen_sucursal_y_S2_100_con_origen_empresa_y_la_venta_lo_guarda()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var deS2 = await e.UsuarioEnLaSegundaSucursalAsync("vendedor603", [.. EscenarioVentas.PermisosDeVender]);

        var s1 = await e.PublicarAsync("/api/v1/ven/precios/calcular", m.T.Admin, Calculo(m.Producto));
        var s2 = await e.DesdeLaSegundaAsync(HttpMethod.Post, "/api/v1/ven/precios/calcular", deS2, Calculo(m.Producto));

        Assert.True(s1.Estado == HttpStatusCode.OK, s1.Texto);
        Assert.True(s2.Estado == HttpStatusCode.OK, s2.Texto);
        var l1 = s1.Cuerpo.GetProperty("lineas")[0];
        var l2 = s2.Cuerpo.GetProperty("lineas")[0];
        Assert.Equal((95.00m, "sucursal"), (l1.GetProperty("precioLista").GetDecimal(), l1.GetProperty("origenPrecio").GetString()));
        Assert.Equal((100.00m, "empresa"), (l2.GetProperty("precioLista").GetDecimal(), l2.GetProperty("origenPrecio").GetString()));

        // La venta confirmada en S1 guarda la copia con su origen, la devuelve en el detalle y la publica en el evento.
        var linea = new LineaDePrueba(m.Producto, 1m);
        var documento = EscenarioVentas.NuevoId();
        var venta = await e.CalcularYVenderAsync(m.T.Admin, documento, [linea]);
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
        Assert.Equal(95.00m, venta.Importe("total"));
        Assert.Equal("sucursal", await OrigenGuardadoAsync(e, "ven_documento_linea", linea.Id));
        var detalle = await e.ObtenerAsync($"/api/v1/ven/documentos/{documento}", m.T.Admin);
        Assert.Equal("sucursal", detalle.Cuerpo.GetProperty("lineas")[0].GetProperty("origenPrecio").GetString());
        var evento = JsonNode.Parse(await e.ConsultarEscalarAsync<string>(
            $"SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = 'ven.documento.confirmado' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.documentoId')) = '{documento}'"))!;
        Assert.Equal("sucursal", (string?)evento["lineas"]![0]!["origenPrecio"]);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_V2_04_la_cotizacion_vigente_conserva_100_con_su_origen_al_convertir_y_la_venta_nueva_usa_95()
    {
        var m = await MarcoAsync(conPrecioDeSucursal: false);
        using var e = m.E;
        var serie = await e.PublicarAsync("/api/v1/core/series", m.T.Admin, new { tipoDocumento = "ven.cotizacion", prefijo = "PS3-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        await e.ParametroAsync(m.T.Admin, "ven.cotizacion_vigencia_dias", "sucursal", "30");
        var vendedor = await e.UsuarioConLimitesAsync("cotiza603", [.. EscenarioVentas.PermisosDeVender, "ven.cotizacion.crear"]);
        var cliente = await e.ClienteAsync(m.T, "Cliente Ficticio de Sucursal 603");
        var cotizacion = EscenarioVentas.NuevoId();
        var cotizada = await e.ConClaveAsync(
            HttpMethod.Post, "/api/v1/ven/cotizaciones", vendedor,
            new { cotizacionId = cotizacion, clienteId = cliente, lineas = new[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = m.Producto, cantidad = 2m } }, totalEsperado = 200.00m },
            null);
        Assert.True(cotizada.Estado == HttpStatusCode.Created, cotizada.Texto);
        var lineaCotizada = cotizada.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        Assert.Equal("empresa", await OrigenGuardadoAsync(e, "ven_cotizacion_linea", lineaCotizada));

        e.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        await PrecioDeSucursal.PrecioAsync(e, m.Gerente, m.Producto, m.T.Lista, 95.00m);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        vendedor = await e.TokenDeAsync("cotiza603");

        // La cotización conserva 100.00 y su origen; al calcular con ella, también.
        var vigente = await e.ObtenerAsync($"/api/v1/ven/cotizaciones/{cotizacion}", vendedor);
        var lv = vigente.Cuerpo.GetProperty("lineas")[0];
        Assert.Equal((100.00m, "empresa"), (lv.GetProperty("precioLista").GetDecimal(), lv.GetProperty("origenPrecio").GetString()));
        var conCotizacion = await e.PublicarAsync(
            "/api/v1/ven/precios/calcular", vendedor,
            new { clienteId = cliente, cotizacionId = cotizacion, lineas = new[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = m.Producto, cantidad = 1m, cotizacionLineaId = lineaCotizada } } });
        Assert.True(conCotizacion.Estado == HttpStatusCode.OK, conCotizacion.Texto);
        var lc = conCotizacion.Cuerpo.GetProperty("lineas")[0];
        Assert.Equal((100.00m, "empresa"), (lc.GetProperty("precioLista").GetDecimal(), lc.GetProperty("origenPrecio").GetString()));

        // Convertir guarda lo cotizado (precio y origen), no lo de hoy (mutación 4).
        var convertida = EscenarioVentas.NuevoId();
        var deConversion = EscenarioVentas.NuevoId();
        var venta = await e.ConClaveAsync(
            HttpMethod.Post, "/api/v1/ven/documentos", vendedor,
            new { documentoId = convertida, cotizacionId = cotizacion, lineas = new[] { new { lineaId = deConversion, conceptoId = m.Producto, cantidad = 1m, cotizacionLineaId = lineaCotizada } }, totalEsperado = 100.00m, aCredito = false },
            null);
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea", $"id = UUID_TO_BIN('{deConversion}') AND precio_lista = 100.00 AND precio_origen = 'empresa'"));

        // Una venta nueva usa 95.00 de la sucursal.
        var nueva = new LineaDePrueba(m.Producto, 1m);
        var r = await e.CalcularYVenderAsync(vendedor, EscenarioVentas.NuevoId(), [nueva], cliente);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(95.00m, r.Importe("total"));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea", $"id = UUID_TO_BIN('{nueva.Id}') AND precio_lista = 95.00 AND precio_origen = 'sucursal'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_V2_05_con_descuentos_de_5_y_8_se_aplica_solo_8_sobre_95_y_la_linea_guarda_origen_sucursal()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var cliente = await e.ClienteAsync(m.T, "Cliente Ficticio con 5 por ciento", new { descuentoPorcentaje = 5m, version = 0 });
        var desde = e.Reloj.Ahora.AddDays(-1).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        var regla = await e.PublicarAsync("/api/v1/ven/reglas-descuento", m.T.Admin, new { tipo = "promocion", nombre = "Promoción ficticia 603", conceptoId = m.Producto, porcentaje = 8m, vigenteDesde = desde });
        Assert.True(regla.Estado == HttpStatusCode.Created, regla.Texto);

        var linea = new LineaDePrueba(m.Producto, 1m);
        var calculo = await e.CalcularAsync(m.T.Admin, [linea], cliente);

        Assert.True(calculo.Estado == HttpStatusCode.OK, calculo.Texto);
        var l = calculo.Cuerpo.GetProperty("lineas")[0];
        Assert.Equal((95.00m, "sucursal", "promocion", 8m, 87.40m), (
            l.GetProperty("precioLista").GetDecimal(), l.GetProperty("origenPrecio").GetString(), l.GetProperty("descuento").GetProperty("tipo").GetString(),
            l.GetProperty("descuento").GetProperty("porcentaje").GetDecimal(), l.GetProperty("precioAplicado").GetDecimal()));
        var venta = await e.VenderAsync(m.T.Admin, EscenarioVentas.NuevoId(), [linea], calculo.Cuerpo.GetProperty("totales").GetProperty("total").GetDecimal(), cliente);
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea", $"id = UUID_TO_BIN('{linea.Id}') AND precio_lista = 95.00 AND precio_aplicado = 87.40 AND precio_origen = 'sucursal'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_V2_06_si_la_politica_cambia_y_deja_fuera_el_precio_de_sucursal_se_usa_el_de_la_empresa()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var version = await e.ConsultarEscalarAsync<int>("SELECT version FROM cat_politica_precio_sucursal");

        // IT-603 D3: una política que ya rige no se programa a futuro (la quitaría hasta esa fecha).
        var aFuturo = await PrecioDeSucursal.PoliticaAsync(e, m.T.Admin, m.T.Lista, -3m, 5m, version: version, vigenteDesde: e.Reloj.Ahora.AddDays(3));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, aFuturo.Estado);
        Assert.Equal(1, await e.ContarAsync("cat_politica_precio_sucursal", $"variacion_min_pct = -10 AND version = {version}"));

        var cambio = await PrecioDeSucursal.PoliticaAsync(e, m.T.Admin, m.T.Lista, -3m, 5m, version: version);
        Assert.True(cambio.Estado == HttpStatusCode.OK, cambio.Texto);
        e.Reloj.Avanzar(TimeSpan.FromSeconds(1));

        var calculo = await e.PublicarAsync("/api/v1/ven/precios/calcular", m.T.Admin, Calculo(m.Producto));
        Assert.True(calculo.Estado == HttpStatusCode.OK, calculo.Texto);
        var l = calculo.Cuerpo.GetProperty("lineas")[0];
        Assert.Equal((100.00m, "empresa"), (l.GetProperty("precioLista").GetDecimal(), l.GetProperty("origenPrecio").GetString()));
        // El precio de sucursal no se borra ni se edita: deja de aplicarse.
        Assert.Equal(1, await e.ContarAsync("cat_precio_sucursal", "importe = 95.00 AND estado = 'activo' AND vigente_hasta IS NULL"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_603_D1_la_linea_firme_de_otro_modulo_se_guarda_sin_origen_aunque_haya_precio_de_sucursal()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        var gerente = await PrecioDeSucursal.GerenteAsync(e);
        var refaccion = await e.ProductoAsync(m.T, "TAL-603", 116m, existencia: 5m, costo: 47.31m);
        Assert.True((await PrecioDeSucursal.PoliticaAsync(e, m.T.Admin, m.T.Lista, -10m, 5m)).Estado == HttpStatusCode.OK);
        await PrecioDeSucursal.PrecioAsync(e, gerente, refaccion, m.T.Lista, 110.00m);
        var cliente = await e.ClienteAsync(m.T, "Cliente Ficticio de Taller 603");
        var origen = Guid.CreateVersion7();
        var linea = Guid.CreateVersion7();
        var firme = new CopiaFirme(Guid.Parse(m.T.Lista), 116m, null, "ninguno", 0m, true, [new ImpuestoFirme("IVA16", "IVA 16 %", 16m)]);
        var comando = new CrearDocumentoPorOrigenComando(
            Guid.CreateVersion7(), Guid.Parse(cliente), new OrigenDeDocumento("otro.modulo", origen), ClaseDeDocumento.Principal,
            [new LineaPorOrigen(linea, Guid.Parse(refaccion), null, 1m, 116m, null, true, Guid.CreateVersion7(), firme, 47.31m)],
            null, 116.00m, $"otro.modulo:{origen}");

        var r = await e.EnProcesoAsync(m.Cajero, s => s.GetRequiredService<IDocumentosPorOrigen>().CrearAsync(comando, CancellationToken.None));

        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
        Assert.Equal("NULO", await OrigenGuardadoAsync(e, "ven_documento_linea", linea.ToString()));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea", $"id = UUID_TO_BIN('{linea}') AND precio_lista = 116"));
    }

    // ---------- sincronización (mutación 6) ----------

    private static async Task<SobreDeEvento> SobreAsync(EscenarioDeSesion e, string tipo)
    {
        await using var conexion = new MySqlConnection(e.Cadena + ";GuidFormat=Binary16");
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(
            $"SELECT id, tipo, version_tipo, empresa_id, sucursal_id, dispositivo_id, creado_por, secuencia, ocurrio_en, CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = '{tipo}' ORDER BY secuencia DESC LIMIT 1",
            conexion).ExecuteReaderAsync();
        Assert.True(await lector.ReadAsync(), tipo);
        return new SobreDeEvento(
            lector.GetGuid(0), lector.GetString(1), lector.GetInt32(2), Guid.Empty, lector.GetGuid(3), lector.GetGuid(4),
            await lector.IsDBNullAsync(5) ? null : lector.GetGuid(5), await lector.IsDBNullAsync(6) ? null : lector.GetGuid(6), Guid.NewGuid(), 1, lector.GetInt64(7),
            new DateTimeOffset(DateTime.SpecifyKind(lector.GetDateTime(8), DateTimeKind.Utc)), lector.GetString(9));
    }

    /// <summary>Como SYN: el evento corre en una transacción que solo se confirma si quedó aplicado.</summary>
    private static async Task AplicadoAsync(EscenarioDeSesion e, SobreDeEvento sobre)
    {
        ResultadoDeAplicacion? resultado = null;
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                resultado = await s.GetServices<IAplicadorDeEvento>().Single(a => a.Tipos.Contains(sobre.Tipo)).AplicarAsync(sobre, ct);
                return resultado.Tipo == TipoDeAplicacion.Aplicado ? Resultado.Correcto() : Resultado.Fallo(new ErrorRegla("prueba.no_aplicado", "No aplicado"));
            },
            CancellationToken.None));
        Assert.True(resultado!.Tipo == TipoDeAplicacion.Aplicado, $"{sobre.Tipo}: {resultado.Tipo} {resultado.Detalle} {resultado.Referencia}");
    }

    private static SobreDeEvento SinOrigen(SobreDeEvento sobre)
    {
        var cuerpo = JsonNode.Parse(sobre.Datos)!;
        foreach (var l in cuerpo["lineas"]!.AsArray())
        {
            Assert.True(l!.AsObject().Remove("origenPrecio"));
        }

        // IT-835 (DEC-265): un evento anterior no trae las filas, que ya no coincidirían con el cuerpo.
        _ = cuerpo.AsObject().Remove("filas");
        return sobre with { Datos = cuerpo.ToJsonString() };
    }

    private static Task VaciarAsync(EscenarioDeSesion e, params string[] tablas) =>
        e.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0; " + string.Concat(tablas.Select(t => $"DELETE FROM {t}; ")) + "SET FOREIGN_KEY_CHECKS = 1;");

    [Fact(Timeout = 300_000)]
    public async Task SYN_002_9_2_el_central_y_la_linea_base_conservan_el_origen_y_un_evento_sin_el_campo_se_aplica_con_nulo()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var serie = await e.PublicarAsync("/api/v1/core/series", m.T.Admin, new { tipoDocumento = "ven.cotizacion", prefijo = "PS6-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        await e.ParametroAsync(m.T.Admin, "ven.cotizacion_vigencia_dias", "sucursal", "30");
        var cliente = await e.ClienteAsync(m.T, "Cliente Ficticio Sincronizado 603");
        var vendedor = await e.UsuarioConLimitesAsync("sincroniza603", [.. EscenarioVentas.PermisosDeVender, "ven.cotizacion.crear"]);
        var cotizada = await e.ConClaveAsync(
            HttpMethod.Post, "/api/v1/ven/cotizaciones", vendedor,
            new { cotizacionId = EscenarioVentas.NuevoId(), clienteId = cliente, lineas = new[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = m.Producto, cantidad = 1m } }, totalEsperado = 95.00m },
            null);
        Assert.True(cotizada.Estado == HttpStatusCode.Created, cotizada.Texto);
        var lineaCotizada = cotizada.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var linea = new LineaDePrueba(m.Producto, 1m);
        Assert.Equal(HttpStatusCode.Created, (await e.CalcularYVenderAsync(m.T.Admin, EscenarioVentas.NuevoId(), [linea], cliente)).Estado);
        var confirmado = await SobreAsync(e, "ven.documento.confirmado");
        var creada = await SobreAsync(e, "ven.cotizacion.creada");
        Assert.Equal("sucursal", (string?)JsonNode.Parse(creada.Datos)!["lineas"]![0]!["origenPrecio"]);

        // Línea base: el bloque de líneas trae el origen, se carga con él y un bloque anterior sin la columna se carga con nulo.
        var bloques = await e.EnOperacionAsync(async s =>
        {
            var lista = new List<BloqueDeLineaBase>();
            await foreach (var b in s.GetServices<IExportadorDeLineaBase>().OfType<ExportadorDeLineaBaseDeVentas>().Single().ExportarAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, CancellationToken.None))
            {
                lista.Add(b);
            }

            return lista;
        });
        var deLineas = bloques.Single(b => JsonElement.Parse(b.Contenido).GetProperty("tabla").GetString() == "ven_documento_linea");
        Assert.Equal("sucursal", JsonElement.Parse(deLineas.Contenido).GetProperty("filas")[0].GetProperty("precio_origen").GetString());
        var sinColumna = JsonNode.Parse(deLineas.Contenido)!;
        Assert.True(sinColumna["filas"]![0]!.AsObject().Remove("precio_origen"));
        var contexto = new ContextoDeCarga(EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId);
        foreach (var (bloque, esperado) in new[] { (deLineas, "sucursal"), (deLineas with { Contenido = sinColumna.ToJsonString() }, "NULO") })
        {
            await VaciarAsync(e, "ven_documento_linea_autorizacion", "ven_documento_linea_impuesto", "ven_documento_linea");
            _ = await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
                async ct =>
                {
                    await s.GetServices<IExportadorDeLineaBase>().OfType<ExportadorDeLineaBaseDeVentas>().Single().CargarAsync(bloque, contexto, ct);
                    return Resultado.Correcto();
                },
                CancellationToken.None));
            Assert.Equal(esperado, await OrigenGuardadoAsync(e, "ven_documento_linea", linea.Id));
        }

        // El central copia el origen del evento; un evento anterior a IT-603, sin el campo, se aplica y queda nulo.
        var documentos = new[] { "ven_documento_linea_autorizacion", "ven_documento_linea_impuesto", "ven_documento_linea", "ven_documento_pago_aplicado", "ven_documento" };
        var cotizaciones = new[] { "ven_cotizacion_linea_autorizacion", "ven_cotizacion_linea_impuesto", "ven_cotizacion_linea", "ven_cotizacion" };
        foreach (var (documento, cotizacion, esperado) in new[] { (confirmado, creada, "sucursal"), (SinOrigen(confirmado), SinOrigen(creada), "NULO") })
        {
            await VaciarAsync(e, [.. documentos, .. cotizaciones]);
            await AplicadoAsync(e, documento);
            await AplicadoAsync(e, cotizacion);
            Assert.Equal(esperado, await OrigenGuardadoAsync(e, "ven_documento_linea", linea.Id));
            Assert.Equal(esperado, await OrigenGuardadoAsync(e, "ven_cotizacion_linea", lineaCotizada));
        }
    }
}
