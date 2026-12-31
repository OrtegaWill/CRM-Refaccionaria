using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>Lo que POS diría de cómo se cobró cada venta: cada prueba anota las formas de la suya. <see cref="AlReves"/> invierte el orden de lectura.</summary>
internal sealed class PagosPorDocumento : IPagosRecibidosDeDocumento
{
    public Dictionary<Guid, (string Forma, decimal Importe)[]> Pagos { get; } = [];

    public bool AlReves { get; set; }

    public Task<IReadOnlyList<PagoRecibidoDeDocumento>> PorDocumentosAsync(Guid empresaId, Guid sucursalId, IReadOnlyCollection<Guid> documentoIds, CancellationToken cancelacion)
    {
        var pagos = documentoIds.Where(Pagos.ContainsKey).SelectMany(d => Pagos[d].Select(p => new PagoRecibidoDeDocumento(d, p.Forma, p.Importe))).ToList();
        if (AlReves)
        {
            pagos.Reverse();
        }

        return Task.FromResult<IReadOnlyList<PagoRecibidoDeDocumento>>(pagos);
    }
}

/// <summary>
/// DEC-354 (IT-1358; SPEC-FIS-001 §6.1 puntos 11 y 12): forma de pago de la global por el comprobante mayor, sin desempate silencioso. CP-FIS-440 a 452. Cada pieza vale 116.00; el reloj
/// arranca el 2026-11-30 12:00 UTC. Claves, códigos y rutas escritos aquí (L4): <c>efectivo</c> 01, <c>transferencia</c> 03, <c>credito</c> 04, <c>debito</c> 28.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class FormaDePagoDeLaGlobalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Globales = "/api/v1/fis/globales";
    private const string Dia = "2026-11-30";
    private const string Propuesta = $"{Globales}/propuesta?desde={Dia}&hasta={Dia}";

    private sealed record Mundo(MundoDeTimbrado M, string Quien, PagosPorDocumento Pagos) : IDisposable
    {
        public EscenarioDeSesion E => M.E;

        public void Dispose() => M.Dispose();
    }

    private async Task<Mundo> MundoAsync()
    {
        var pagos = new PagosPorDocumento();
        var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto, s => s.AddSingleton<IPagosRecibidosDeDocumento>(pagos));
        var serie = await m.E.PublicarAsync("/api/v1/core/series", m.T.Admin, new { tipoDocumento = "fis.global", prefijo = "S1G-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        await m.E.ParametroAsync(m.T.Admin, "fis.global_periodicidad", "empresa", "diaria");

        // El catálogo de las pruebas solo trae la 01: se agregan las otras tres de DEC-354 a la versión cargada.
        foreach (var clave in new[] { "03", "04", "28" })
        {
            await m.E.EjecutarAsync(
                "INSERT INTO fis_catalogo_valor (id, version_id, catalogo, clave, descripcion, creado_en) "
                + $"SELECT UUID_TO_BIN(UUID()), version_id, catalogo, '{clave}', 'Forma de la prueba', UTC_TIMESTAMP(3) FROM fis_catalogo_valor WHERE catalogo = 'c_FormaPago' AND clave = '01'");
        }

        foreach (var (forma, sat) in new[] { ("efectivo", "01"), ("transferencia", "03"), ("credito", "04"), ("debito", "28") })
        {
            await CorresponderAsync(m, forma, sat);
        }

        var quien = await EscenarioFiscal.UsuarioAsync(m.E, "elector", "fis.global.emitir", "fis.global.elegir_forma_pago", "fis.comprobante.consultar");
        return new Mundo(m, quien, pagos);
    }

    private static Task CorresponderAsync(MundoDeTimbrado m, string forma, string sat) =>
        m.E.EjecutarAsync(
            "INSERT INTO fis_forma_pago (id, empresa_id, origen, forma_clave, clave_sat, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'forma', '{forma}', '{sat}', UTC_TIMESTAMP(3))");

    /// <summary>Vende <paramref name="piezas"/> de 116.00 sin cobrar.</summary>
    private static async Task<string> VentaSinCobrarAsync(Mundo w, int piezas, string? vendedor = null)
    {
        var id = EscenarioVentas.NuevoId();
        var r = await w.E.CalcularYVenderAsync(vendedor ?? w.M.T.Admin, id, [new(w.M.Producto, piezas)], w.M.Cliente);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return id;
    }

    private static async Task CobrarAsync(Mundo w, string venta, int piezas, string? vendedor = null)
    {
        var pago = await w.E.EnProcesoAsync(
            vendedor ?? w.M.T.Admin, s => s.GetRequiredService<IPagosDeDocumento>().AplicarAsync(Guid.Parse(venta), Guid.CreateVersion7(), 116m * piezas, CancellationToken.None));
        Assert.True(pago.EsCorrecto, pago.Error?.Codigo);
    }

    /// <summary>Vende y cobra con las formas dadas; devuelve el documento.</summary>
    private static async Task<string> VentaAsync(Mundo w, int piezas, params (string Forma, decimal Importe)[] formas)
    {
        var id = await VentaSinCobrarAsync(w, piezas);
        await CobrarAsync(w, id, piezas);
        w.Pagos.Pagos[Guid.Parse(id)] = formas;
        return id;
    }

    private static void Cerrar(Mundo w) => w.E.Reloj.Avanzar(TimeSpan.FromDays(1));

    private static async Task<JsonElement> PropuestaAsync(Mundo w, string? quien = null)
    {
        var p = await w.E.ObtenerAsync(Propuesta, quien ?? w.Quien);
        Assert.True(p.Estado == HttpStatusCode.OK, p.Texto);
        return p.Cuerpo;
    }

    private static Task<RespuestaHttp> EmitirAsync(
        Mundo w, decimal total, int documentos, (int Parte, string Forma)[]? elegidas = null, string? quien = null, string? clave = null, Guid? id = null, string dia = Dia) =>
        w.E.ConClaveAsync(
            HttpMethod.Post, Globales, quien ?? w.Quien,
            new
            {
                globalId = id ?? Guid.CreateVersion7(),
                desde = dia,
                hasta = dia,
                totalEsperado = total,
                documentosEsperados = documentos,
                formasElegidas = elegidas?.Select(e => new { parte = e.Parte, formaPago = e.Forma }).ToArray(),
            },
            clave ?? Guid.NewGuid().ToString());

    private static string? Texto(JsonElement e, string nombre) => e.GetProperty(nombre).GetString();

    private static string[] Claves(JsonElement opciones) => [.. opciones.EnumerateArray().Select(o => o.GetProperty("clave").GetString()!)];

    private static string[] Cadenas(JsonElement arreglo) => [.. arreglo.EnumerateArray().Select(o => o.GetString()!)];

    private static void Rechazo(RespuestaHttp r, string codigo, params string[] opciones)
    {
        Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity, r.Texto);
        Assert.Equal(codigo, r.Codigo);
        if (opciones.Length > 0)
        {
            Assert.Equal(opciones, Cadenas(r.Cuerpo.GetProperty("opciones")));
        }
    }

    private static Task<long> FolioGlobalAsync(Mundo w) =>
        w.E.ConsultarEscalarAsync<long>("SELECT siguiente FROM core_serie_folio WHERE tipo_documento = 'fis.global'");

    private static Task<string> FormaDeAsync(Mundo w, int parte) =>
        w.E.ConsultarEscalarAsync<string>($"SELECT forma_pago FROM fis_comprobante WHERE tipo = 'global' AND parte = {parte}");

    private static async Task NadaEmitidoAsync(Mundo w)
    {
        Assert.Equal(0, await w.E.ContarAsync("fis_comprobante"));
        Assert.Equal(0, await w.E.ContarAsync("fis_cola"));
        Assert.Equal(1, await FolioGlobalAsync(w));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_440_la_forma_es_la_del_comprobante_mayor_no_la_suma_del_periodo_y_sin_empate_no_se_elige()
    {
        using var w = await MundoAsync();
        await VentaAsync(w, 2, ("debito", 232m));
        for (var i = 0; i < 3; i++)
        {
            await VentaAsync(w, 1, ("efectivo", 116m));
        }

        await VentaAsync(w, 1, ("transferencia", 116m));
        Cerrar(w);

        var p = await PropuestaAsync(w);
        Assert.Equal("28", Texto(p, "formaPago"));
        var parte = Assert.Single(p.GetProperty("formasPorParte").EnumerateArray());
        Assert.False(parte.GetProperty("formaPagoPendiente").GetBoolean());
        Assert.Empty(parte.GetProperty("opcionesFormaPago").EnumerateArray());

        // CP-FIS-446: sin empate no hay nada que elegir.
        Rechazo(await EmitirAsync(w, 696m, 5, [(1, "01")]), "fis.forma_pago.seleccion_no_valida");
        await NadaEmitidoAsync(w);

        var r = await EmitirAsync(w, 696m, 5);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal("28", await FormaDeAsync(w, 1));
        Assert.Equal(1, await w.E.ContarAsync("fis_comprobante", "forma_pago_origen = 'regla' AND forma_pago_elegida_por IS NULL AND forma_pago_elegida_en IS NULL AND global_partes_retenidas IS NULL"));
        Assert.Equal(0, await w.E.ContarAsync("core_bitacora", "accion = 'fis.global.forma_elegida'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_441_451_dos_comprobantes_mayores_con_formas_distintas_se_eligen_sin_depender_del_orden()
    {
        using var w = await MundoAsync();
        var conTransferencia = await VentaAsync(w, 5, ("transferencia", 580m));
        var conEfectivo = await VentaAsync(w, 5, ("efectivo", 580m));
        Cerrar(w);

        var p = await PropuestaAsync(w);
        Assert.Null(Texto(p, "formaPago"));
        var parte = Assert.Single(p.GetProperty("formasPorParte").EnumerateArray());
        Assert.True(parte.GetProperty("formaPagoPendiente").GetBoolean());
        var opciones = parte.GetProperty("opcionesFormaPago");
        Assert.Equal(["01", "03"], Claves(opciones));
        Assert.Equal(conEfectivo, Texto(opciones[0].GetProperty("comprobantes")[0], "documentoId"), ignoreCase: true);
        Assert.Equal(conTransferencia, Texto(opciones[1].GetProperty("comprobantes")[0], "documentoId"), ignoreCase: true);
        Assert.Equal(580m, opciones[0].GetProperty("comprobantes")[0].GetProperty("importe").GetDecimal());
        w.Pagos.AlReves = true;
        Assert.Equal(p.GetRawText(), (await PropuestaAsync(w)).GetRawText());

        Rechazo(await EmitirAsync(w, 1160m, 2), "fis.forma_pago.empate_sin_seleccion", "01", "03");
        Rechazo(await EmitirAsync(w, 1160m, 2, [(1, "04")]), "fis.forma_pago.seleccion_no_valida", "01", "03");
        Rechazo(await EmitirAsync(w, 1160m, 2, [(2, "03")]), "fis.forma_pago.seleccion_no_valida");
        await NadaEmitidoAsync(w);

        var r = await EmitirAsync(w, 1160m, 2, [(1, "03")]);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal("03", await FormaDeAsync(w, 1));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_442_el_mayor_con_formas_empatadas_ofrece_solo_las_que_uso()
    {
        using var w = await MundoAsync();
        await VentaAsync(w, 10, ("credito", 580m), ("efectivo", 580m));
        await VentaAsync(w, 1, ("debito", 116m));
        Cerrar(w);

        var p = await PropuestaAsync(w);
        Assert.Equal(["01", "04"], Claves(p.GetProperty("formasPorParte")[0].GetProperty("opcionesFormaPago")));
        Rechazo(await EmitirAsync(w, 1276m, 2), "fis.forma_pago.empate_sin_seleccion", "01", "04");
        Rechazo(await EmitirAsync(w, 1276m, 2, [(1, "99")]), "fis.forma_pago.seleccion_no_valida");
        Rechazo(await EmitirAsync(w, 1276m, 2, [(1, "28")]), "fis.forma_pago.seleccion_no_valida");
        await NadaEmitidoAsync(w);
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_441_442_dos_mayores_que_resuelven_a_la_misma_forma_no_preguntan()
    {
        using var w = await MundoAsync();
        await VentaAsync(w, 9, ("efectivo", 644m), ("debito", 400m));
        await VentaAsync(w, 9, ("efectivo", 1044m));
        Cerrar(w);

        Assert.Equal("01", Texto(await PropuestaAsync(w), "formaPago"));
        var r = await EmitirAsync(w, 2088m, 2);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal("01", await FormaDeAsync(w, 1));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_444_sin_ningun_cobro_es_sin_cobros_y_con_cobros_excluidos_sin_documentos()
    {
        using var w = await MundoAsync();
        var sinCobrar = await VentaSinCobrarAsync(w, 1);
        var aCredito = await VentaSinCobrarAsync(w, 2);
        await w.E.EjecutarAsync($"UPDATE ven_documento SET a_credito = 1, importe_a_credito = total WHERE id = UUID_TO_BIN('{aCredito}')");
        Cerrar(w);

        Rechazo(await EmitirAsync(w, 0m, 0, dia: "2026-11-29"), "fis.global.sin_cobros");
        Rechazo(await EmitirAsync(w, 0m, 0), "fis.global.sin_cobros");
        await NadaEmitidoAsync(w);

        await CobrarAsync(w, sinCobrar, 1);
        await w.E.EjecutarAsync("DELETE FROM fis_impuesto");
        Rechazo(await EmitirAsync(w, 0m, 0), "fis.global.sin_documentos");
        await NadaEmitidoAsync(w);
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_445a_lo_pendiente_de_cobro_y_lo_de_credito_se_lista_y_no_pone_la_forma()
    {
        using var w = await MundoAsync();
        await VentaAsync(w, 1, ("efectivo", 116m));
        var sinCobrar = await VentaSinCobrarAsync(w, 5);
        w.Pagos.Pagos[Guid.Parse(sinCobrar)] = [("transferencia", 100m)];
        var aCredito = await VentaSinCobrarAsync(w, 10);
        await w.E.EjecutarAsync($"UPDATE ven_documento SET a_credito = 1, importe_a_credito = total WHERE id = UUID_TO_BIN('{aCredito}')");
        Cerrar(w);

        var p = await PropuestaAsync(w);

        Assert.Equal(1, p.GetProperty("documentos").GetInt32());
        Assert.Equal("01", Texto(p, "formaPago"));
        var excluidas = p.GetProperty("excluidos").EnumerateArray().ToDictionary(x => Texto(x, "documentoId")!, x => Texto(x, "motivo")!, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(2, excluidas.Count);
        Assert.Equal("fis.documento.pendiente_de_cobro", excluidas[sinCobrar]);
        Assert.Equal("fis.global.a_credito", excluidas[aCredito]);
        var r = await EmitirAsync(w, 116m, 1);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal("01", await FormaDeAsync(w, 1));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_446_452_elegir_exige_su_permiso_queda_a_nombre_de_la_sesion_y_en_bitacora_una_sola_vez()
    {
        using var w = await MundoAsync();
        await VentaAsync(w, 5, ("efectivo", 580m));
        await VentaAsync(w, 5, ("transferencia", 580m));
        var sinElegir = await EscenarioFiscal.UsuarioAsync(w.E, "solo-emite", "fis.global.emitir", "fis.comprobante.consultar");
        Cerrar(w);

        var negado = await EmitirAsync(w, 1160m, 2, [(1, "03")], sinElegir);
        Assert.True(negado.Estado == HttpStatusCode.Forbidden, negado.Texto);
        Assert.Equal("core.permiso.denegado", negado.Codigo);
        Rechazo(await EmitirAsync(w, 1160m, 2, quien: sinElegir), "fis.forma_pago.empate_sin_seleccion");
        Rechazo(await EmitirAsync(w, 1160m, 2, [(1, "04")]), "fis.forma_pago.seleccion_no_valida");
        await NadaEmitidoAsync(w);
        Assert.Equal(0, await w.E.ContarAsync("core_bitacora", "accion = 'fis.global.forma_elegida'"));
        Assert.Equal(0, await w.E.ContarAsync("fis_bitacora"));

        // El cuerpo intenta poner otro usuario: no cuenta.
        var cuerpo = new
        {
            globalId = Guid.CreateVersion7(),
            desde = Dia,
            hasta = Dia,
            totalEsperado = 1160m,
            documentosEsperados = 2,
            usuarioId = Guid.CreateVersion7(),
            formasElegidas = new[] { new { parte = 1, formaPago = "03", usuarioId = Guid.CreateVersion7() } },
        };
        var clave = Guid.NewGuid().ToString();
        var r = await w.E.ConClaveAsync(HttpMethod.Post, Globales, w.Quien, cuerpo, clave);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        var repetida = await w.E.ConClaveAsync(HttpMethod.Post, Globales, w.Quien, cuerpo, clave);
        Assert.True(repetida.Estado == HttpStatusCode.Created, repetida.Texto);

        const string Elector = "(SELECT id FROM core_usuario WHERE nombre_acceso = 'elector')";
        Assert.Equal(1, await w.E.ContarAsync("fis_comprobante", $"forma_pago = '03' AND forma_pago_origen = 'elegida' AND forma_pago_elegida_por = {Elector} AND forma_pago_elegida_en IS NOT NULL"));
        Assert.Equal(1, await w.E.ContarAsync("fis_bitacora", $"operacion = 'elegirForma' AND creado_por = {Elector} AND mensaje = 'fis.global.forma_elegida: 03 de 01, 03'"));
        Assert.Equal(1, await w.E.ContarAsync("core_bitacora", $"accion = 'fis.global.forma_elegida' AND usuario_id = {Elector}"));
        var bitacora = JsonElement.Parse(await w.E.ConsultarEscalarAsync<string>("SELECT CAST(valores_nuevos AS CHAR) FROM core_bitacora WHERE accion = 'fis.global.forma_elegida'"));
        Assert.Equal(["01", "03"], Cadenas(bitacora.GetProperty("opciones")));
        Assert.Equal("03", Texto(bitacora, "elegida"));
        Assert.Equal(2, bitacora.GetProperty("comprobantes").GetArrayLength());
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_447_la_tarjeta_historica_usa_su_clave_configurada_y_sin_ella_se_elige_entre_credito_y_debito()
    {
        using var w = await MundoAsync();
        await VentaAsync(w, 5, ("tarjeta", 580m));
        await VentaAsync(w, 1, ("efectivo", 116m));
        Cerrar(w);
        await CorresponderAsync(w.M, "tarjeta", "04");
        Assert.Equal("04", Texto(await PropuestaAsync(w), "formaPago"));

        await w.E.EjecutarAsync("DELETE FROM fis_forma_pago WHERE forma_clave = 'tarjeta'");
        var antes = await w.E.VolcarAsync("fis_forma_pago");
        var p = await PropuestaAsync(w);
        Assert.Equal(["04", "28"], Claves(p.GetProperty("formasPorParte")[0].GetProperty("opcionesFormaPago")));
        Rechazo(await EmitirAsync(w, 696m, 2), "fis.forma_pago.empate_sin_seleccion", "04", "28");
        Rechazo(await EmitirAsync(w, 696m, 2, [(1, "01")]), "fis.forma_pago.seleccion_no_valida", "04", "28");

        var r = await EmitirAsync(w, 696m, 2, [(1, "28")]);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal("28", await FormaDeAsync(w, 1));
        Assert.Equal(1, await w.E.ContarAsync("core_bitacora", "accion = 'fis.global.forma_elegida'"));

        // Nada se convierte: la correspondencia sigue como estaba.
        Assert.Equal(antes, await w.E.VolcarAsync("fis_forma_pago"));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_448_el_empate_dentro_de_una_venta_se_elige_en_su_factura_y_en_la_global()
    {
        using var w = await MundoAsync();
        var individual = await VentaAsync(w, 10, ("debito", 580m), ("transferencia", 580m));
        await VentaAsync(w, 10, ("debito", 580m), ("transferencia", 580m));
        var version = await w.M.VersionAsync(individual);
        Task<RespuestaHttp> FacturarAsync(string? formaPago) => w.E.ConClaveAsync(
            HttpMethod.Post, "/api/v1/fis/comprobantes", w.M.F.Admin,
            new { comprobanteId = Guid.CreateVersion7(), documentoId = individual, usoCfdi = "G03", formaPago, versionDocumento = version, versionReceptor = 1 },
            Guid.NewGuid().ToString());

        Rechazo(await FacturarAsync(null), "fis.forma_pago.empate_sin_seleccion", "03", "28");
        Rechazo(await FacturarAsync("01"), "fis.forma_pago.seleccion_no_valida", "03", "28");
        Rechazo(await FacturarAsync("99"), "fis.forma_pago.seleccion_no_valida", "03", "28");
        Assert.Equal(0, await w.E.ContarAsync("fis_comprobante"));
        var factura = await FacturarAsync("03");
        Assert.True(factura.Estado == HttpStatusCode.Created, factura.Texto);
        Assert.Equal("03", await w.E.ConsultarEscalarAsync<string>("SELECT forma_pago FROM fis_comprobante"));

        Cerrar(w);
        var p = await PropuestaAsync(w);
        Assert.Equal(["03", "28"], Claves(p.GetProperty("formasPorParte")[0].GetProperty("opcionesFormaPago")));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_450_la_parte_empatada_se_detiene_sola_y_sale_con_una_eleccion_valida()
    {
        using var w = await MundoAsync();
        await w.E.ParametroAsync(w.M.T.Admin, "fis.global_maximo_documentos", "empresa", 2);
        await VentaAsync(w, 5, ("efectivo", 580m));
        await VentaAsync(w, 5, ("transferencia", 580m));
        await VentaAsync(w, 1, ("debito", 116m));
        Cerrar(w);

        // Sin elección: sale solo la parte sin empate; la otra no crea comprobante, ni folio, ni cola.
        var primera = await EmitirAsync(w, 1276m, 3);
        Assert.True(primera.Estado == HttpStatusCode.Created, primera.Texto);
        Assert.Equal(1, primera.Cuerpo.GetProperty("partes").GetArrayLength());
        Assert.Equal(1, await w.E.ContarAsync("fis_comprobante", "parte = 2 AND forma_pago = '28' AND global_partes_retenidas IS NOT NULL"));
        Assert.Equal(1, await w.E.ContarAsync("fis_comprobante"));
        Assert.Equal(1, await w.E.ContarAsync("fis_cola"));
        Assert.Equal(2, await FolioGlobalAsync(w));

        // El plazo de 24 horas sigue avisando por lo retenido.
        w.E.Reloj.Ahora = new DateTimeOffset(2026, 12, 1, 18, 0, 0, TimeSpan.Zero);
        var vendedor = await EscenarioCatalogo.UsuarioAsync(w.E, "admin-tarde", EscenarioVentas.Todos);
        var quien = await EscenarioFiscal.UsuarioAsync(w.E, "elector-tarde", "fis.global.emitir", "fis.global.elegir_forma_pago", "fis.comprobante.consultar");
        var preparacion = await w.E.ObtenerAsync("/api/v1/fis/preparacion", quien);
        Assert.True(preparacion.Estado == HttpStatusCode.OK, preparacion.Texto);
        var aviso = Assert.Single(preparacion.Cuerpo.GetProperty("avisos").EnumerateArray(), a => a.GetProperty("codigo").GetString()!.StartsWith("fis.global.", StringComparison.Ordinal));
        Assert.Equal((2, 1160m), (aviso.GetProperty("documentos").GetInt32(), aviso.GetProperty("total").GetDecimal()));

        // Una venta que llega tarde al periodo no se cuela en la parte retenida.
        var tardia = await VentaSinCobrarAsync(w, 20, vendedor);
        await CobrarAsync(w, tardia, 20, vendedor);
        w.Pagos.Pagos[Guid.Parse(tardia)] = [("efectivo", 2320m)];
        await w.E.EjecutarAsync($"UPDATE ven_documento SET fecha_local = '{Dia}' WHERE id = UUID_TO_BIN('{tardia}')");

        var p = await PropuestaAsync(w, quien);
        Assert.Equal((2, 1160m), (p.GetProperty("documentos").GetInt32(), p.GetProperty("total").GetDecimal()));
        var retenida = Assert.Single(p.GetProperty("formasPorParte").EnumerateArray());
        Assert.Equal(1, retenida.GetProperty("parte").GetInt32());
        Assert.True(retenida.GetProperty("formaPagoPendiente").GetBoolean());
        Assert.Contains(p.GetProperty("excluidos").EnumerateArray(), x =>
            string.Equals(Texto(x, "documentoId"), tardia, StringComparison.OrdinalIgnoreCase) && Texto(x, "motivo") == "fis.global.periodo_ya_emitido");

        Rechazo(await EmitirAsync(w, 1160m, 2, quien: quien), "fis.forma_pago.empate_sin_seleccion", "01", "03");
        Rechazo(await EmitirAsync(w, 1160m, 2, [(1, "28")], quien), "fis.forma_pago.seleccion_no_valida");
        Assert.Equal(1, await w.E.ContarAsync("fis_comprobante"));
        Assert.Equal(2, await FolioGlobalAsync(w));

        var id = Guid.CreateVersion7();
        var clave = Guid.NewGuid().ToString();
        var segunda = await EmitirAsync(w, 1160m, 2, [(1, "03")], quien, clave, id);
        Assert.True(segunda.Estado == HttpStatusCode.Created, segunda.Texto);
        var reintento = await EmitirAsync(w, 1160m, 2, [(1, "03")], quien, clave, id);
        Assert.True(reintento.Estado == HttpStatusCode.Created, reintento.Texto);
        Assert.Equal(2, await w.E.ContarAsync("fis_comprobante"));
        Assert.Equal(2, await w.E.ContarAsync("fis_cola"));
        Assert.Equal("03", await FormaDeAsync(w, 1));
        Assert.Equal(0, await w.E.ContarAsync("fis_comprobante_documento", $"documento_venta_id = UUID_TO_BIN('{tardia}')"));

        var tercera = await EmitirAsync(w, 2320m, 1, quien: quien);
        Rechazo(tercera, "fis.global.periodo_ya_emitido");
    }
}
