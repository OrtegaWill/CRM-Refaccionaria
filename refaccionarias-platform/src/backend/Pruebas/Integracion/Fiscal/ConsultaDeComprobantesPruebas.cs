using System.Net;
using System.Text.Json;
using Plataforma.Fiscal.Simulador;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// SPEC-FIS-001 §6.1 punto 6 (US-FIS-002 y 003): <c>GET /comprobantes</c>, <c>/{id}</c>, <c>/{id}/xml</c> y <c>/cola</c>. Permiso <c>fis.comprobante.consultar</c>, empresa y sucursal de la sesión
/// (BR-CORE-001) y paginación. Rutas, nombres y códigos escritos aquí (L4).
/// </summary>
public sealed class ConsultaDeComprobantesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Base = "/api/v1/fis/comprobantes";

    private static Task<string> ConsultorAsync(MundoDeTimbrado m) => EscenarioFiscal.UsuarioAsync(m.E, "consulta", "fis.comprobante.consultar");

    private static List<Guid> Ids(RespuestaHttp r, string campo = "id") =>
        [.. r.Cuerpo.GetProperty("datos").EnumerateArray().Select(x => x.GetProperty(campo).GetGuid())];

    [Fact(Timeout = 300_000)]
    public async Task Punto6_lista_pagina_filtra_y_el_detalle_trae_la_forma_del_contrato()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var primero = await m.ComprobanteAsync();
        Assert.Equal(Plataforma.Fiscal.Aplicacion.Cola.VueltaDeCola.Siguiente, await m.VueltaAsync());
        m.E.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        var segundo = await m.ComprobanteAsync();
        var quien = await ConsultorAsync(m);

        var todos = await m.E.ObtenerAsync(Base, quien);
        Assert.True(todos.Estado == HttpStatusCode.OK, todos.Texto);
        Assert.Equal([segundo, primero], Ids(todos));
        Assert.Equal(2, todos.Cuerpo.GetProperty("total").GetInt32());
        Assert.Contains("no-store", todos.Original.Headers.CacheControl!.ToString(), StringComparison.Ordinal);

        var pagina = await m.E.ObtenerAsync($"{Base}?pagina=2&tamano=1", quien);
        Assert.Equal([primero], Ids(pagina));
        Assert.Equal(2, pagina.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(200, (await m.E.ObtenerAsync($"{Base}?tamano=5000", quien)).Cuerpo.GetProperty("tamano").GetInt32());

        var detalle = await m.E.ObtenerAsync($"{Base}/{primero}", quien);
        Assert.True(detalle.Estado == HttpStatusCode.OK, detalle.Texto);
        var c = detalle.Cuerpo;
        Assert.Equal("timbrado", c.GetProperty("estado").GetString());
        Assert.Equal("BBB010101BBA", c.GetProperty("receptor").GetProperty("rfc").GetString());
        Assert.Equal("EMPRESA INVENTADA", c.GetProperty("emisor").GetProperty("nombre").GetString());
        Assert.Empty(c.GetProperty("relacionados").EnumerateArray());
        Assert.Empty(c.GetProperty("acciones").EnumerateArray());
        var documento = Assert.Single(c.GetProperty("documentos").EnumerateArray().ToList());
        var documentoId = documento.GetProperty("documentoId").GetGuid();
        var folioDeVenta = documento.GetProperty("folio").GetString()!;
        Assert.Equal(await m.E.ConsultarEscalarAsync<string>($"SELECT CONVERT(folio USING utf8mb4) FROM ven_documento WHERE id = UUID_TO_BIN('{documentoId}')"), folioDeVenta);

        var uuid = c.GetProperty("uuid").GetString()!;
        var tercero = c.GetProperty("receptor").GetProperty("terceroId").GetGuid();
        var folio = c.GetProperty("serie").GetString() + c.GetProperty("folio").GetString();
        foreach (var (filtro, esperados) in new (string, Guid[])[]
        {
            ($"q={Uri.EscapeDataString(folioDeVenta)}", [primero]),
            ($"q={uuid.ToUpperInvariant()}", [primero]),
            ($"q={Uri.EscapeDataString(folio)}", [primero]),
            ("q=bbb010101", [segundo, primero]),
            ("q=receptor%20inventado", [segundo, primero]),
            ("q=%25", []),
            ("estado=pendiente", [segundo]),
            ("estado=timbrado&tipo=ingreso", [primero]),
            ("tipo=global", []),
            ("requiereAtencion=true", []),
            ($"documentoId={documentoId}", [primero]),
            ($"terceroId={tercero}", [segundo, primero]),
            ($"terceroId={Guid.NewGuid()}", []),
        })
        {
            var r = await m.E.ObtenerAsync($"{Base}?{filtro}", quien);
            Assert.True(r.Estado == HttpStatusCode.OK, filtro + r.Texto);
            Assert.True(esperados.SequenceEqual(Ids(r)), filtro + " " + r.Texto);
            Assert.Equal(esperados.Length, r.Cuerpo.GetProperty("total").GetInt32());
        }

        var corte = Uri.EscapeDataString(m.E.Reloj.Ahora.AddMinutes(-2).ToString("O"));
        Assert.Equal([segundo], Ids(await m.E.ObtenerAsync($"{Base}?desde={corte}", quien)));
        Assert.Equal([primero], Ids(await m.E.ObtenerAsync($"{Base}?hasta={corte}", quien)));

        // T14: un día es el de la zona de la sucursal; las 03:00 UTC del 5 todavía son el 4 en México.
        await m.E.EjecutarAsync($"UPDATE fis_comprobante SET creado_en = '2026-12-05 03:00:00' WHERE id = UUID_TO_BIN('{segundo}')");
        await m.E.EjecutarAsync($"UPDATE fis_comprobante SET creado_en = '2026-12-03 12:00:00' WHERE id = UUID_TO_BIN('{primero}')");
        Assert.Equal([segundo], Ids(await m.E.ObtenerAsync($"{Base}?desde=2026-12-04&hasta=2026-12-04", quien)));
        Assert.Empty(Ids(await m.E.ObtenerAsync($"{Base}?desde=2026-12-05", quien)));
        Assert.Equal([primero], Ids(await m.E.ObtenerAsync($"{Base}?hasta=2026-12-03", quien)));

        foreach (var mala in new[] { "estado=otro", "tipo=otro", "requiereAtencion=quizas", "desde=ayer", "documentoId=1", "pagina=0" })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await m.E.ObtenerAsync($"{Base}?{mala}", quien)).Estado);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task Punto16_el_xml_son_los_bytes_guardados_como_adjunto_y_sin_timbre_no_hay_descarga()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var id = await m.ComprobanteAsync();
        var quien = await ConsultorAsync(m);

        var antes = await m.E.ObtenerAsync($"{Base}/{id}/xml", quien);
        Assert.True(antes.Estado == HttpStatusCode.Conflict, antes.Texto);
        Assert.Equal("fis.comprobante.sin_timbrar", antes.Codigo);

        Assert.Equal(Plataforma.Fiscal.Aplicacion.Cola.VueltaDeCola.Siguiente, await m.VueltaAsync());
        var uuid = await m.UuidAsync(id);
        var guardado = await m.E.ConsultarEscalarAsync<byte[]>($"SELECT contenido FROM fis_comprobante_xml WHERE comprobante_id = UUID_TO_BIN('{id}') AND tipo = 'timbrado'");

        var r = await m.E.ObtenerAsync($"{Base}/{id}/xml", quien);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal(guardado, await r.Original.Content.ReadAsByteArrayAsync());
        Assert.Equal("application/xml", r.Original.Content.Headers.ContentType!.MediaType);
        Assert.Equal("attachment", r.Original.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal($"{uuid}.xml", r.Original.Content.Headers.ContentDisposition.FileName!.Trim('"'));
        Assert.Equal("nosniff", Assert.Single(r.Original.Headers.GetValues("X-Content-Type-Options").Distinct()));
        Assert.Contains("no-store", r.Original.Headers.CacheControl!.ToString(), StringComparison.Ordinal);

        // Un byte distinto del que se timbró no se entrega.
        await m.E.EjecutarAsync($"UPDATE fis_comprobante_xml SET contenido = CONCAT(contenido, ' ') WHERE comprobante_id = UUID_TO_BIN('{id}') AND tipo = 'timbrado'");
        var alterado = await m.E.ObtenerAsync($"{Base}/{id}/xml", quien);
        Assert.Equal(HttpStatusCode.InternalServerError, alterado.Estado);
        Assert.DoesNotContain("cfdi:Comprobante", alterado.Texto, StringComparison.Ordinal);
    }

    [Fact(Timeout = 300_000)]
    public async Task Punto6_la_cola_lista_en_orden_lo_que_no_ha_terminado_y_dice_si_esta_detenida()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var primero = await m.ComprobanteAsync();
        var segundo = await m.ComprobanteAsync();
        var tercero = await m.ComprobanteAsync();
        Assert.Equal(Plataforma.Fiscal.Aplicacion.Cola.VueltaDeCola.Siguiente, await m.VueltaAsync());
        var quien = await ConsultorAsync(m);

        var r = await m.E.ObtenerAsync("/api/v1/fis/cola", quien);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal([segundo, tercero], Ids(r, "comprobanteId"));
        Assert.Equal(2, r.Cuerpo.GetProperty("total").GetInt32());
        Assert.False(r.Cuerpo.GetProperty("detenida").GetBoolean());
        var entrada = r.Cuerpo.GetProperty("datos")[0];
        Assert.Equal("timbrar", entrada.GetProperty("operacion").GetString());
        Assert.Equal("pendiente", entrada.GetProperty("estado").GetString());
        Assert.DoesNotContain(primero.ToString(), r.Texto, StringComparison.Ordinal);

        await m.E.EjecutarAsync("UPDATE fis_emisor SET cola_detenida = 1, cola_motivo = 'Cuenta sin timbres (prueba).'");
        var segunda = await m.E.ObtenerAsync("/api/v1/fis/cola?pagina=2&tamano=1", quien);
        Assert.Equal([tercero], Ids(segunda, "comprobanteId"));
        Assert.True(segunda.Cuerpo.GetProperty("detenida").GetBoolean());
        Assert.Equal("Cuenta sin timbres (prueba).", segunda.Cuerpo.GetProperty("motivo").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await m.E.ObtenerAsync("/api/v1/fis/cola?tamano=x", quien)).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_sin_permiso_es_403_y_lo_de_otra_sucursal_no_existe()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var id = await m.ComprobanteAsync();
        m.Simulador.Programar(MundoDeTimbrado.Referencia(id), GuionDeTimbrado.Rechaza);
        Assert.Equal(Plataforma.Fiscal.Aplicacion.Cola.VueltaDeCola.Siguiente, await m.VueltaAsync());
        var documento = await m.VentaCobradaAsync();
        var otro = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.Created, (await m.FacturarAsync(documento, otro)).Estado);
        var quien = await ConsultorAsync(m);
        var sinPermiso = await EscenarioFiscal.UsuarioAsync(m.E, "solo-emite", "fis.factura.emitir");
        var porDocumento = $"/api/v1/fis/documentos/{documento}";
        string[] rutas = [Base, $"{Base}/{otro}", $"{Base}/{otro}/xml", "/api/v1/fis/cola", porDocumento];
        foreach (var ruta in rutas)
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await m.E.ObtenerAsync(ruta, sinPermiso)).Estado);
        }

        // GET /documentos/{documentoId} (punto 7): la forma del contrato; un documento sin comprobante vivo no está amparado.
        var amparado = await m.E.ObtenerAsync(porDocumento, quien);
        Assert.True(amparado.Estado == HttpStatusCode.OK, amparado.Texto);
        Assert.Equal(Guid.Parse(documento), amparado.Cuerpo.GetProperty("documentoId").GetGuid());
        Assert.True(amparado.Cuerpo.GetProperty("amparado").GetBoolean());
        Assert.Equal(otro, amparado.Cuerpo.GetProperty("comprobanteId").GetGuid());
        Assert.Equal("ingreso", amparado.Cuerpo.GetProperty("tipo").GetString());
        Assert.Equal("pendiente", amparado.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(JsonValueKind.Null, amparado.Cuerpo.GetProperty("uuid").ValueKind);
        var libre = (await m.E.ObtenerAsync($"/api/v1/fis/documentos/{Guid.CreateVersion7()}", quien)).Cuerpo;
        Assert.False(libre.GetProperty("amparado").GetBoolean());
        Assert.Equal(JsonValueKind.Null, libre.GetProperty("comprobanteId").ValueKind);

        var rechazado = (await m.E.ObtenerAsync($"{Base}/{id}", quien)).Cuerpo.GetProperty("rechazo");
        Assert.Equal("SIM-301", rechazado.GetProperty("codigo").GetString());
        Assert.False(string.IsNullOrWhiteSpace(rechazado.GetProperty("queHacer").GetString()));

        var ajena = EscenarioDeSesion.OtraSucursalId;
        foreach (var tabla in new[] { "fis_comprobante", "fis_comprobante_documento", "fis_comprobante_xml", "fis_cola" })
        {
            await m.E.EjecutarAsync($"UPDATE {tabla} SET sucursal_id = UUID_TO_BIN('{ajena}')");
        }

        foreach (var ruta in new[] { $"{Base}/{otro}", $"{Base}/{otro}/xml" })
        {
            var r = await m.E.ObtenerAsync(ruta, quien);
            Assert.Equal(HttpStatusCode.NotFound, r.Estado);
            Assert.Equal("core.no_existe", r.Codigo);
        }

        Assert.False((await m.E.ObtenerAsync(porDocumento, quien)).Cuerpo.GetProperty("amparado").GetBoolean());

        foreach (var ruta in new[] { Base, "/api/v1/fis/cola", $"{Base}?q=receptor" })
        {
            var r = await m.E.ObtenerAsync(ruta, quien);
            Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
            Assert.Equal(0, r.Cuerpo.GetProperty("total").GetInt32());
            Assert.Equal(JsonValueKind.Array, r.Cuerpo.GetProperty("datos").ValueKind);
            Assert.Empty(r.Cuerpo.GetProperty("datos").EnumerateArray());
        }
    }
}
