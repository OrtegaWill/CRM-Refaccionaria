using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Aplicacion.NotasDeCredito;
using Plataforma.Fiscal.Simulador;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// SPEC-FIS-001, enmienda de DEC-195 (BR-FIS-003): reintento de una nota de crédito rechazada, descartada o cancelada, contra el simulador. «caso N» es el de la tabla de la enmienda.
/// Rutas, campos, códigos, motivos y estados se escriben aquí con literales propios (L4). La venta es de tres piezas cobradas; cada devolución, de una.
/// </summary>
public sealed class ReintentoDeNotaDeCreditoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Mundo(MundoDeTimbrado M, MundoDeCorrecciones C, string Cancela) : IDisposable
    {
        public EscenarioDeSesion E => M.E;

        public string Emite => M.F.Admin;

        public void Dispose() => M.Dispose();
    }

    /// <summary>Una venta facturada y timbrada, una pieza devuelta y su egreso recién nacido, en la cola.</summary>
    private sealed record Caso(string Documento, Guid Factura, string Devolucion, Guid Egreso);

    private async Task<Mundo> MundoAsync(Action<IServiceCollection>? mas = null)
    {
        var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto, mas);
        var e = m.E;
        var cajero = await EscenarioCatalogo.UsuarioAsync(e, "cajero", [.. EscenarioVentas.Todos, "ven.devolucion.registrar"]);
        var gerente = await EscenarioCatalogo.UsuarioAsync(e, "gerente", ["ven.devolucion.autorizar", "ven.devolucion.autorizar_fuera_de_plazo"]);
        var adminFin = await e.UsuarioFinAsync("adminfin");
        await e.SerieAsync(m.T.Admin, "ven.devolucion");
        var serie = await e.PublicarAsync("/api/v1/core/series", m.T.Admin, new { tipoDocumento = "fis.egreso", prefijo = "S1H-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        var devolver = EscenarioVentas.NuevoId();
        await e.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{devolver}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'DEVOL', 'Motivo DEVOL', 'devolucionVenta', 1, UTC_TIMESTAMP(3))");
        await e.ParametroAsync(m.T.Admin, "fis.egreso_tipo_relacion", "empresa", "01");
        await e.ParametroAsync(m.T.Admin, "fis.egreso_uso_cfdi", "empresa", "G03");
        await e.ParametroAsync(m.T.Admin, "fis.egreso_forma_pago", "empresa", "factura");
        var cancela = await EscenarioFiscal.UsuarioAsync(e, "cancela", "fis.factura.cancelar", "fis.comprobante.consultar");
        return new Mundo(m, new MundoDeCorrecciones(e, m.T, cajero, gerente, adminFin, EscenarioVentas.NuevoId(), devolver), cancela);
    }

    private static async Task<string> VentaDeTresAsync(Mundo w)
    {
        var id = EscenarioVentas.NuevoId();
        var r = await w.E.CalcularYVenderAsync(w.M.T.Admin, id, [new(w.M.Producto, 3m)], w.M.Cliente);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        await w.C.CobrarAsync(id, await w.E.ConsultarEscalarAsync<decimal>($"SELECT total FROM ven_documento WHERE id = UUID_TO_BIN('{id}')"));
        return id;
    }

    private static async Task<string> DevolverUnaAsync(Mundo w, string documento)
    {
        var linea = await w.E.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM ven_documento_linea WHERE documento_id = UUID_TO_BIN('{documento}')");
        var id = EscenarioVentas.NuevoId();
        var r = await w.C.DevolverAutorizadaAsync(documento, [EscenarioCorrecciones.Linea(linea, 1m)], devolucionId: id);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return id;
    }

    private static async Task<Caso> CasoAsync(Mundo w)
    {
        var documento = await VentaDeTresAsync(w);
        var factura = Guid.CreateVersion7();
        var r = await w.M.FacturarAsync(documento, factura);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        var devolucion = await DevolverUnaAsync(w, documento);
        Assert.Equal(1, (await EmitirAsync(w)).Emitidas);
        var egreso = Guid.Parse(await w.E.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(comprobante_id) FROM fis_comprobante_documento WHERE devolucion_id = UUID_TO_BIN('{devolucion}')"));
        return new Caso(documento, factura, devolucion, egreso);
    }

    private static async Task RechazarAsync(Mundo w, Guid egreso)
    {
        w.M.Simulador.Programar(MundoDeTimbrado.Referencia(egreso), GuionDeTimbrado.Rechaza);
        _ = await w.M.ProcesarAsync();
        Assert.Equal("rechazado", await w.M.EstadoAsync(egreso));
    }

    private static async Task<Caso> RechazadoAsync(Mundo w)
    {
        var c = await CasoAsync(w);
        await RechazarAsync(w, c.Egreso);
        return c;
    }

    private static Task<VueltaDeNotasDeCredito> EmitirAsync(Mundo w, bool completa = false) =>
        w.E.EnOperacionAsync(s => s.GetRequiredService<EmisionDeNotasDeCredito>().EmitirPendientesAsync(completa, CancellationToken.None));

    private static Task<string> RevisionAsync(Mundo w) =>
        w.E.EnOperacionAsync(s => s.GetRequiredService<EmisionDeNotasDeCredito>().RevisarDiferenciasAsync(CancellationToken.None));

    private static Task<int> VersionAsync(Mundo w, Guid comprobante) =>
        w.E.ConsultarEscalarAsync<int>($"SELECT version FROM fis_comprobante WHERE id = UUID_TO_BIN('{comprobante}')");

    private static async Task<RespuestaHttp> ReintentarAsync(
        Mundo w, Guid egreso, Guid? nuevo = null, string? token = null, int? version = null, string? clave = null, string? motivo = "Se corrigió la clave") =>
        await w.E.ConClaveAsync(
            HttpMethod.Post, $"/api/v1/fis/comprobantes/{egreso}/reintentar", token ?? w.Emite,
            new { comprobanteId = nuevo ?? Guid.CreateVersion7(), motivo, version = version ?? await VersionAsync(w, egreso) },
            clave ?? Guid.NewGuid().ToString());

    /// <summary>El uso del egreso de F13 [CONT], cambiado directo en la base: la ruta de parámetros ya se probó en CORE.</summary>
    private static Task UsoDelEgresoAsync(Mundo w, string valor) =>
        w.E.EjecutarAsync($"UPDATE core_parametro_valor v JOIN core_parametro_definicion d ON d.id = v.parametro_id SET v.valor = '{valor}' WHERE d.codigo = 'fis.egreso_uso_cfdi'");

    private static Task<long> EgresosAsync(Mundo w) => w.E.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM fis_comprobante WHERE tipo = 'egreso'");

    private static Task<long> FolioAsync(Mundo w) => w.E.ConsultarEscalarAsync<long>("SELECT siguiente FROM core_serie_folio WHERE tipo_documento = 'fis.egreso'");

    /// <summary>Nada escrito: ni comprobante, ni cola, ni bitácora, ni evento, ni folio consumido.</summary>
    private static async Task<string> HuellaAsync(Mundo w) =>
        string.Join(
            '|', await w.E.ContarAsync("fis_comprobante"), await w.E.ContarAsync("fis_cola"), await w.E.ContarAsync("fis_bitacora"), await w.E.ContarAsync("core_bitacora", "entidad = 'fis_comprobante'"),
            await w.E.ContarAsync("syn_bandeja_salida", "tipo = 'fis.comprobante.registrado'"), await FolioAsync(w));

    private static async Task<JsonElement> EsperaAsync(Mundo w, Guid egreso, string motivo)
    {
        var antes = await HuellaAsync(w);
        var r = await ReintentarAsync(w, egreso);
        Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity, r.Texto);
        Assert.Equal("fis.nota_credito.en_espera", r.Codigo);
        Assert.Equal(motivo, r.Cuerpo.GetProperty("motivo").GetString());
        Assert.Equal(antes, await HuellaAsync(w));
        return r.Cuerpo;
    }

    private static async Task FallaAsync(Mundo w, Guid egreso, HttpStatusCode estado, string codigo)
    {
        var antes = await HuellaAsync(w);
        var r = await ReintentarAsync(w, egreso);
        Assert.True(r.Estado == estado, r.Texto);
        Assert.Equal(codigo, r.Codigo);
        Assert.Equal(antes, await HuellaAsync(w));
    }

    private static async Task ProcedeYTimbraAsync(Mundo w, Caso c)
    {
        var antes = await w.E.ConsultarEscalarAsync<string>($"SELECT CONCAT(estado, '|', version, '|', folio) FROM fis_comprobante WHERE id = UUID_TO_BIN('{c.Egreso}')");
        var folio = await w.E.ConsultarEscalarAsync<string>($"SELECT folio FROM ven_documento WHERE id = UUID_TO_BIN('{c.Documento}')");
        Assert.Equal("devoluciones con diferencia: 1, reintentables: 1; " + folio + " devuelto 116.00 egresos 0.00", await RevisionAsync(w));
        var nuevo = Guid.CreateVersion7();

        var r = await ReintentarAsync(w, c.Egreso, nuevo);

        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(nuevo, r.Cuerpo.GetProperty("id").GetGuid());
        Assert.Equal("pendiente", r.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal("egreso", r.Cuerpo.GetProperty("tipo").GetString());
        Assert.Equal(116.00m, r.Cuerpo.GetProperty("total").GetDecimal());
        Assert.Equal(c.Egreso, r.Cuerpo.GetProperty("reintentoDe").GetProperty("id").GetGuid());
        Assert.Equal(
            $"{c.Egreso}|{c.Devolucion}|1|corrige|{c.Factura}|pendiente",
            await w.E.ConsultarEscalarAsync<string>(
                "SELECT CONCAT(BIN_TO_UUID(n.reintento_de_id), '|', BIN_TO_UUID(d.devolucion_id), '|', d.activo, '|', d.papel, '|', BIN_TO_UUID(x.relacionado_id), '|', q.estado) FROM fis_comprobante n " +
                "JOIN fis_comprobante_documento d ON d.comprobante_id = n.id JOIN fis_comprobante_relacion x ON x.comprobante_id = n.id JOIN fis_cola q ON q.comprobante_id = n.id AND q.operacion = 'timbrar' " +
                $"WHERE n.id = UUID_TO_BIN('{nuevo}')"));
        Assert.Equal(1, await w.E.ContarAsync("fis_comprobante_xml", $"comprobante_id = UUID_TO_BIN('{nuevo}') AND tipo = 'sellado'"));
        Assert.Equal(antes, await w.E.ConsultarEscalarAsync<string>($"SELECT CONCAT(estado, '|', version, '|', folio) FROM fis_comprobante WHERE id = UUID_TO_BIN('{c.Egreso}')"));

        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("timbrado", await w.M.EstadoAsync(nuevo));
        Assert.Equal("sin diferencias", await RevisionAsync(w));
    }

    [Fact(Timeout = 300_000)]
    public async Task DEC_195_caso_01_BR_FIS_003_un_egreso_rechazado_se_reintenta_nace_uno_nuevo_se_timbra_y_la_revision_cuadra()
    {
        using var w = await MundoAsync();
        var c = await RechazadoAsync(w);
        await ProcedeYTimbraAsync(w, c);
    }

    [Fact(Timeout = 300_000)]
    public async Task DEC_195_caso_02_un_egreso_descartado_se_reintenta_igual()
    {
        using var w = await MundoAsync();
        var c = await CasoAsync(w);
        var quien = await EscenarioFiscal.UsuarioAsync(w.E, "descarta", "fis.factura.emitir", "fis.comprobante.consultar");
        var d = await w.E.ConClaveAsync(
            HttpMethod.Post, $"/api/v1/fis/comprobantes/{c.Egreso}/descartar", quien, new { motivo = "Descartada en la prueba", version = await VersionAsync(w, c.Egreso) }, Guid.NewGuid().ToString());
        Assert.True(d.Estado == HttpStatusCode.OK, d.Texto);
        await ProcedeYTimbraAsync(w, c);
    }

    [Fact(Timeout = 300_000)]
    public async Task DEC_195_P3_un_egreso_cancelado_tambien_se_reintenta()
    {
        using var w = await MundoAsync();
        var c = await CasoAsync(w);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        var x = await w.E.ConClaveAsync(
            HttpMethod.Post, $"/api/v1/fis/comprobantes/{c.Egreso}/cancelar", w.Cancela,
            new { cancelacionId = Guid.CreateVersion7(), motivo = "02", observaciones = "Emitida por error en la prueba", version = await VersionAsync(w, c.Egreso) }, Guid.NewGuid().ToString());
        Assert.True(x.Estado == HttpStatusCode.OK, x.Texto);
        await FallaAsync(w, c.Egreso, HttpStatusCode.Conflict, "fis.comprobante.transicion_no_valida");
        _ = await w.M.ProcesarAsync();
        Assert.Equal("cancelado", await w.M.EstadoAsync(c.Egreso));
        await ProcedeYTimbraAsync(w, c);
    }

    [Fact(Timeout = 300_000)]
    public async Task DEC_195_caso_03_la_tarea_no_vuelve_a_emitir_sola_la_nota_rechazada()
    {
        using var w = await MundoAsync();
        var c = await RechazadoAsync(w);

        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(0, (await EmitirAsync(w)).Revisadas);
            Assert.Equal(0, (await EmitirAsync(w, completa: true)).Revisadas);
        }

        Assert.Equal(1, await EgresosAsync(w));
        Assert.Equal(1, await w.E.ContarAsync("fis_comprobante_documento", $"devolucion_id = UUID_TO_BIN('{c.Devolucion}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task DEC_195_caso_04_seis_reintentos_simultaneos_del_mismo_fallido_dejan_un_solo_egreso_vivo_y_un_folio()
    {
        using var w = await MundoAsync();
        var c = await RechazadoAsync(w);
        var version = await VersionAsync(w, c.Egreso);
        var folio = await FolioAsync(w);

        var respuestas = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => ReintentarAsync(w, c.Egreso, version: version)));

        _ = Assert.Single(respuestas, r => r.Estado == HttpStatusCode.Created);
        Assert.All(
            respuestas.Where(r => r.Estado != HttpStatusCode.Created),
            r => Assert.True(r.Estado == HttpStatusCode.Conflict && r.Codigo is "fis.nota_credito.ya_reintentada" or "fis.nota_credito.ya_viva", r.Texto));
        Assert.Equal(2, await EgresosAsync(w));
        Assert.Equal(1, await w.E.ContarAsync("fis_comprobante_documento", $"devolucion_id = UUID_TO_BIN('{c.Devolucion}') AND activo = 1"));
        Assert.Equal(folio + 1, await FolioAsync(w));
    }

    [Fact(Timeout = 300_000)]
    public async Task DEC_195_caso_05_se_reintenta_el_ultimo_intento_y_el_anterior_responde_ya_reintentada()
    {
        using var w = await MundoAsync();
        var c = await RechazadoAsync(w);
        var segundo = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.Created, (await ReintentarAsync(w, c.Egreso, segundo)).Estado);
        await RechazarAsync(w, segundo);

        var viejo = await ReintentarAsync(w, c.Egreso);

        Assert.True(viejo.Estado == HttpStatusCode.Conflict, viejo.Texto);
        Assert.Equal("fis.nota_credito.ya_reintentada", viejo.Codigo);
        Assert.Equal(segundo, viejo.Cuerpo.GetProperty("reintento").GetProperty("id").GetGuid());
        Assert.Equal("rechazado", viejo.Cuerpo.GetProperty("reintento").GetProperty("estado").GetString());
        Assert.StartsWith("S1H-", viejo.Cuerpo.GetProperty("reintento").GetProperty("folio").GetString(), StringComparison.Ordinal);
        var tercero = Guid.CreateVersion7();
        var r = await ReintentarAsync(w, segundo, tercero);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(3, await EgresosAsync(w));
        var detalle = await w.E.ObtenerAsync($"/api/v1/fis/comprobantes/{segundo}", w.Emite);
        Assert.Equal(c.Egreso, detalle.Cuerpo.GetProperty("reintentoDe").GetProperty("id").GetGuid());
        Assert.Equal(tercero, detalle.Cuerpo.GetProperty("reintentadoPor").GetProperty("id").GetGuid());
    }

    [Fact(Timeout = 300_000)]
    public async Task DEC_195_caso_06_el_mismo_comprobanteId_con_la_misma_clave_u_otra_responde_el_que_ya_existe()
    {
        using var w = await MundoAsync();
        var c = await RechazadoAsync(w);
        var nuevo = Guid.CreateVersion7();
        var version = await VersionAsync(w, c.Egreso);
        var clave = Guid.NewGuid().ToString();
        var primera = await ReintentarAsync(w, c.Egreso, nuevo, version: version, clave: clave);
        Assert.True(primera.Estado == HttpStatusCode.Created, primera.Texto);
        Assert.Equal($"/api/v1/fis/comprobantes/{nuevo}", primera.Original.Headers.Location?.ToString());

        var misma = await ReintentarAsync(w, c.Egreso, nuevo, version: version, clave: clave);
        var otra = await ReintentarAsync(w, c.Egreso, nuevo, version: version);

        Assert.True(misma.Estado is HttpStatusCode.Created or HttpStatusCode.OK, misma.Texto);
        Assert.True(otra.Estado == HttpStatusCode.OK, otra.Texto);
        Assert.True(otra.Cuerpo.GetProperty("yaExistia").GetBoolean());
        Assert.Equal(nuevo, otra.Cuerpo.GetProperty("comprobante").GetProperty("id").GetGuid());
        Assert.Equal(2, await EgresosAsync(w));

        // El mismo identificador con otros datos: la factura no es un reintento de este egreso.
        var ajeno = await ReintentarAsync(w, c.Egreso, c.Factura, version: version);
        Assert.True(ajeno.Estado == HttpStatusCode.Conflict, ajeno.Texto);
        Assert.Equal("fis.comprobante.ya_registrado", ajeno.Codigo);
    }

    [Fact(Timeout = 300_000)]
    public async Task DEC_195_caso_07_con_la_base_en_cancelacion_o_con_sustituto_vivo_espera_sin_escribir_ni_consumir_folio()
    {
        using var w = await MundoAsync();
        var c = await RechazadoAsync(w);
        var sustituto = Guid.CreateVersion7();
        var s = await w.E.ConClaveAsync(
            HttpMethod.Post, $"/api/v1/fis/comprobantes/{c.Factura}/sustituir", w.Cancela,
            new { comprobanteId = sustituto, usoCfdi = "G03", formaPago = "01", observaciones = "Sustituida en la prueba", version = await VersionAsync(w, c.Factura) }, Guid.NewGuid().ToString());
        Assert.True(s.Estado == HttpStatusCode.Created, s.Texto);
        _ = await EsperaAsync(w, c.Egreso, "sustitucionEnCurso");

        // La factura sustituta se descarta y la original se cancela: en proceso.
        var quien = await EscenarioFiscal.UsuarioAsync(w.E, "descarta", "fis.factura.emitir", "fis.comprobante.consultar");
        var d = await w.E.ConClaveAsync(
            HttpMethod.Post, $"/api/v1/fis/comprobantes/{sustituto}/descartar", quien, new { motivo = "Descartada en la prueba", version = await VersionAsync(w, sustituto) }, Guid.NewGuid().ToString());
        Assert.True(d.Estado == HttpStatusCode.OK, d.Texto);
        var x = await w.E.ConClaveAsync(
            HttpMethod.Post, $"/api/v1/fis/comprobantes/{c.Factura}/cancelar", w.Cancela,
            new { cancelacionId = Guid.CreateVersion7(), motivo = "02", observaciones = "Cancelada en la prueba", version = await VersionAsync(w, c.Factura) }, Guid.NewGuid().ToString());
        Assert.True(x.Estado == HttpStatusCode.OK, x.Texto);
        _ = await EsperaAsync(w, c.Egreso, "cancelacionEnCurso");
    }

    [Fact(Timeout = 300_000)]
    public async Task DEC_195_caso_08_cada_condicion_que_falta_responde_su_motivo_y_no_guarda_nada()
    {
        using var w = await MundoAsync();
        var c = await RechazadoAsync(w);
        var factura = $"id = UUID_TO_BIN('{c.Factura}')";

        // F13 sin uno de sus valores.
        await UsoDelEgresoAsync(w, "");
        _ = await EsperaAsync(w, c.Egreso, "configuracionIncompleta");
        await UsoDelEgresoAsync(w, "G03");

        var forma = await w.E.ConsultarEscalarAsync<string>($"SELECT forma_pago FROM fis_comprobante WHERE {factura}");
        await w.E.EjecutarAsync($"UPDATE fis_comprobante SET forma_pago = '99' WHERE {factura}");
        _ = await EsperaAsync(w, c.Egreso, "formaNoDefinida");
        await w.E.EjecutarAsync($"UPDATE fis_comprobante SET forma_pago = '{forma}' WHERE {factura}");

        await w.E.EjecutarAsync($"UPDATE fis_comprobante_documento SET total = 115.99 WHERE ampara_activo = UUID_TO_BIN('{c.Documento}')");
        _ = await EsperaAsync(w, c.Egreso, "topeExcedido");
        await w.E.EjecutarAsync($"UPDATE fis_comprobante_documento SET total = 348.00 WHERE ampara_activo = UUID_TO_BIN('{c.Documento}')");

        var linea = await w.E.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(documento_linea_id) FROM fis_comprobante_concepto WHERE comprobante_id = UUID_TO_BIN('{c.Factura}')");
        await w.E.EjecutarAsync($"UPDATE fis_comprobante_concepto SET documento_linea_id = NULL WHERE comprobante_id = UUID_TO_BIN('{c.Factura}')");
        _ = await EsperaAsync(w, c.Egreso, "clavesIncompletas");
        await w.E.EjecutarAsync($"UPDATE fis_comprobante_concepto SET documento_linea_id = UUID_TO_BIN('{linea}') WHERE comprobante_id = UUID_TO_BIN('{c.Factura}')");

        // «importeCero» (DEC-179) no se puede preparar: ven_devolucion no admite un importe de cero.
        await w.E.EjecutarAsync($"UPDATE fis_comprobante SET estado = 'porConfirmar' WHERE {factura}");
        _ = await EsperaAsync(w, c.Egreso, "facturaNoTimbrada");
        await w.E.EjecutarAsync($"UPDATE fis_comprobante SET estado = 'timbrado' WHERE {factura}");

        var cp = await w.E.ConsultarEscalarAsync<string>("SELECT zona_horaria FROM fis_sucursal");
        await w.E.EjecutarAsync("UPDATE fis_sucursal SET zona_horaria = 'Zona/Inexistente'");
        var sin = await EsperaAsync(w, c.Egreso, "preparacion");
        Assert.Equal("sucursal", sin.GetProperty("faltantes")[0].GetProperty("codigo").GetString());
        await w.E.EjecutarAsync($"UPDATE fis_sucursal SET zona_horaria = '{cp}'");

        await w.E.EjecutarAsync("UPDATE fis_emisor SET proveedor = NULL");
        await FallaAsync(w, c.Egreso, HttpStatusCode.UnprocessableEntity, "fis.proveedor.no_configurado");
        await w.E.EjecutarAsync("UPDATE fis_emisor SET proveedor = 'simulado'");

        var r = await ReintentarAsync(w, c.Egreso);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);

        // Sin certificado activo, con otra nota rechazada.
        var otro = await RechazadoAsync(w);
        var certificado = await w.E.ConsultarEscalarAsync<string>("SELECT CONCAT(BIN_TO_UUID(id), '|', version) FROM fis_certificado WHERE estado = 'activo'");
        var retiro = await w.E.PublicarAsync($"/api/v1/fis/emisor/certificados/{certificado.Split('|')[0]}/retirar", w.Emite, new { version = int.Parse(certificado.Split('|')[1], System.Globalization.CultureInfo.InvariantCulture) });
        Assert.True(retiro.Estado == HttpStatusCode.OK, retiro.Texto);
        await FallaAsync(w, otro.Egreso, HttpStatusCode.UnprocessableEntity, "fis.certificado.no_disponible");
    }

    [Fact(Timeout = 300_000)]
    public async Task DEC_195_caso_09_solo_un_egreso_rechazado_descartado_o_cancelado_admite_reintento()
    {
        using var w = await MundoAsync();
        var c = await CasoAsync(w);

        await FallaAsync(w, c.Egreso, HttpStatusCode.Conflict, "fis.comprobante.transicion_no_valida"); // pendiente
        await FallaAsync(w, c.Factura, HttpStatusCode.Conflict, "fis.comprobante.transicion_no_valida"); // un ingreso timbrado
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        await FallaAsync(w, c.Egreso, HttpStatusCode.Conflict, "fis.comprobante.transicion_no_valida"); // timbrado
        await w.E.EjecutarAsync($"UPDATE fis_comprobante SET estado = 'porConfirmar' WHERE id = UUID_TO_BIN('{c.Egreso}')");
        await FallaAsync(w, c.Egreso, HttpStatusCode.Conflict, "fis.comprobante.transicion_no_valida");
        await FallaAsync(w, Guid.CreateVersion7(), HttpStatusCode.NotFound, "core.no_existe", 1);
    }

    private static async Task FallaAsync(Mundo w, Guid comprobante, HttpStatusCode estado, string codigo, int version)
    {
        var r = await ReintentarAsync(w, comprobante, version: version);
        Assert.True(r.Estado == estado, r.Texto);
        Assert.Equal(codigo, r.Codigo);
    }

    [Fact(Timeout = 300_000)]
    public async Task DEC_195_caso_10_sin_permiso_es_403_otra_sucursal_404_version_vieja_409_y_sin_motivo_422()
    {
        using var w = await MundoAsync();
        var c = await RechazadoAsync(w);
        var sinPermiso = await EscenarioFiscal.UsuarioAsync(w.E, "mira", "fis.comprobante.consultar", "fis.factura.cancelar");

        var antes = await HuellaAsync(w);
        var r = await ReintentarAsync(w, c.Egreso, token: sinPermiso);
        Assert.True(r.Estado == HttpStatusCode.Forbidden, r.Texto);
        await FallaAsync(w, c.Egreso, HttpStatusCode.Conflict, "core.version_obsoleta", await VersionAsync(w, c.Egreso) - 1);
        foreach (var motivo in new[] { null, "   ", new string('m', 301) })
        {
            var m = await ReintentarAsync(w, c.Egreso, motivo: motivo);
            Assert.True(m.Estado == HttpStatusCode.UnprocessableEntity, m.Texto);
            Assert.Equal("core.datos_invalidos", m.Codigo);
        }

        Assert.Equal(antes, await HuellaAsync(w));

        // El egreso pasa a otra sucursal de la misma empresa: para esta sesión no existe.
        await w.E.EjecutarAsync($"UPDATE fis_comprobante SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE id = UUID_TO_BIN('{c.Egreso}')");
        await FallaAsync(w, c.Egreso, HttpStatusCode.NotFound, "core.no_existe");
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_195_caso_11_si_la_factura_base_entra_en_cancelacion_mientras_se_reintenta_la_relectura_con_bloqueo_lo_ve_y_no_nace_el_egreso()
    {
        using var w = await MundoAsync();
        var c = await RechazadoAsync(w);
        var antes = await HuellaAsync(w);

        // Otra transacción tiene la factura bloqueada y la está pasando a cancelación: el reintento todavía la lee timbrada y se detiene al escribir su relación.
        await using var conexion = new MySqlConnection(w.E.Cadena);
        await conexion.OpenAsync();
        await using var retenida = await conexion.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        await using (var orden = new MySqlCommand($"UPDATE fis_comprobante SET estado = 'cancelacionEnProceso' WHERE id = UUID_TO_BIN('{c.Factura}')", conexion, retenida))
        {
            Assert.Equal(1, await orden.ExecuteNonQueryAsync());
        }

        var reintento = Task.Run(() => ReintentarAsync(w, c.Egreso));
        await EsperarBloqueadaAsync(w.E);
        await retenida.CommitAsync();
        var r = await reintento;

        Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity, r.Texto);
        Assert.Equal("fis.nota_credito.en_espera", r.Codigo);
        Assert.Equal("cancelacionEnCurso", r.Cuerpo.GetProperty("motivo").GetString());
        Assert.Equal(antes, await HuellaAsync(w));
    }

    [Fact(Timeout = 300_000)]
    public async Task DEC_195_caso_11_reintentar_y_cancelar_la_factura_base_a_la_vez_nunca_deja_un_egreso_vivo_de_una_factura_en_cancelacion()
    {
        using var w = await MundoAsync();
        for (var i = 0; i < 5; i++)
        {
            var c = await RechazadoAsync(w);
            var version = await VersionAsync(w, c.Factura);

            var reintento = ReintentarAsync(w, c.Egreso);
            var cancelacion = w.E.ConClaveAsync(
                HttpMethod.Post, $"/api/v1/fis/comprobantes/{c.Factura}/cancelar", w.Cancela,
                new { cancelacionId = Guid.CreateVersion7(), motivo = "02", observaciones = "A la vez que el reintento", version }, Guid.NewGuid().ToString());
            var r = await reintento;
            var x = await cancelacion;

            Assert.True(r.Estado == HttpStatusCode.Created ? x.Codigo == "fis.comprobante.con_relacionados" : r.Codigo == "fis.nota_credito.en_espera" && x.Estado == HttpStatusCode.OK, r.Texto + " | " + x.Texto);
            _ = await w.M.ProcesarAsync();
        }
    }

    /// <summary>Espera, con tope, a que una transacción de esta base quede esperando un bloqueo.</summary>
    private static async Task EsperarBloqueadaAsync(EscenarioDeSesion e)
    {
        var baseDeDatos = await e.ConsultarEscalarAsync<string>("SELECT DATABASE()");
        for (var i = 0; i < 200; i++)
        {
            if (await e.ConsultarEscalarAsync<long>(
                    "SELECT COUNT(*) FROM information_schema.innodb_trx t JOIN information_schema.processlist p ON p.id = t.trx_mysql_thread_id "
                    + $"WHERE t.trx_state = 'LOCK WAIT' AND p.db = '{baseDeDatos}' AND p.id <> CONNECTION_ID()") >= 1)
            {
                return;
            }

            await Task.Delay(100);
        }

        Assert.Fail("El reintento no llegó a esperar el bloqueo.");
    }

    [Fact(Timeout = 300_000)]
    public async Task DEC_195_caso_12_la_devolucion_de_una_venta_en_la_global_se_reintenta_al_publico_en_general_relacionada_con_la_global()
    {
        using var w = await MundoAsync(s => s.AddSingleton<Plataforma.Ventas.Contratos.IPagosRecibidosDeDocumento, PagosEnEfectivo>());
        var serie = await w.E.PublicarAsync("/api/v1/core/series", w.M.T.Admin, new { tipoDocumento = "fis.global", prefijo = "S1G-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        await w.E.ParametroAsync(w.M.T.Admin, "fis.global_periodicidad", "empresa", "diaria");
        var quien = await EscenarioFiscal.UsuarioAsync(w.E, "global", "fis.global.emitir", "fis.comprobante.consultar");
        var documento = await VentaDeTresAsync(w);
        var total = await w.E.ConsultarEscalarAsync<decimal>($"SELECT total FROM ven_documento WHERE id = UUID_TO_BIN('{documento}')");
        w.E.Reloj.Avanzar(TimeSpan.FromDays(1));
        var global = Guid.CreateVersion7();
        var g = await w.E.ConClaveAsync(
            HttpMethod.Post, "/api/v1/fis/globales", quien, new { globalId = global, desde = "2026-11-30", hasta = "2026-11-30", totalEsperado = total, documentosEsperados = 1 }, Guid.NewGuid().ToString());
        Assert.True(g.Estado == HttpStatusCode.Created, g.Texto);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        var devolucion = await DevolverUnaAsync(w, documento);
        Assert.Equal(1, (await EmitirAsync(w)).Emitidas);
        var egreso = Guid.Parse(await w.E.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(comprobante_id) FROM fis_comprobante_documento WHERE devolucion_id = UUID_TO_BIN('{devolucion}')"));
        await RechazarAsync(w, egreso);
        var nuevo = Guid.CreateVersion7();

        var r = await ReintentarAsync(w, egreso, nuevo);

        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(
            "XAXX010101000|PUBLICO EN GENERAL|616|S01",
            await w.E.ConsultarEscalarAsync<string>($"SELECT CONCAT(receptor_rfc, '|', receptor_nombre, '|', receptor_regimen, '|', uso_cfdi) FROM fis_comprobante WHERE id = UUID_TO_BIN('{nuevo}')"));
        Assert.Equal(1, await w.E.ContarAsync("fis_comprobante_relacion", $"comprobante_id = UUID_TO_BIN('{nuevo}') AND relacionado_id = UUID_TO_BIN('{global}')"));
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("timbrado", await w.M.EstadoAsync(nuevo));
    }

    [Fact(Timeout = 300_000)]
    public async Task DEC_195_caso_13_BR_CORE_003_el_evento_con_reintentoDeId_y_las_dos_bitacoras_llevan_el_motivo()
    {
        using var w = await MundoAsync();
        var c = await RechazadoAsync(w);
        var nuevo = Guid.CreateVersion7();

        Assert.Equal(HttpStatusCode.Created, (await ReintentarAsync(w, c.Egreso, nuevo, motivo: "  Clave corregida 7391  ")).Estado);

        Assert.Equal(1, await w.E.ContarAsync(
            "syn_bandeja_salida",
            $"tipo = 'fis.comprobante.registrado' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.comprobanteId')) = '{nuevo}' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.reintentoDeId')) = '{c.Egreso}'"));
        Assert.Equal(1, await w.E.ContarAsync("syn_bandeja_salida", "tipo = 'fis.comprobante.registrado' AND JSON_EXTRACT(cuerpo, '$.reintentoDeId') IS NOT NULL"));
        Assert.Equal(
            "reintentar|Clave corregida 7391|1",
            await w.E.ConsultarEscalarAsync<string>($"SELECT CONCAT(operacion, '|', mensaje, '|', creado_por IS NOT NULL) FROM fis_bitacora WHERE comprobante_id = UUID_TO_BIN('{nuevo}') AND operacion <> 'timbrar'"));
        Assert.Equal(1, await w.E.ContarAsync("core_bitacora", $"entidad = 'fis_comprobante' AND entidad_id = UUID_TO_BIN('{nuevo}') AND accion = 'reintentar'"));
        Assert.Contains("Clave corregida 7391", await w.E.VolcarAsync("core_bitacora"), StringComparison.Ordinal);
    }

    [Fact(Timeout = 300_000)]
    public async Task DEC_195_caso_14_la_accion_reintentar_y_el_filtro_reintentable_salen_solo_en_los_egresos_por_rehacer()
    {
        using var w = await MundoAsync();
        var c = await RechazadoAsync(w);
        var soloMira = await EscenarioFiscal.UsuarioAsync(w.E, "mira", "fis.comprobante.consultar");

        Assert.Contains("reintentar", await AccionesAsync(w, c.Egreso, w.Emite));
        Assert.DoesNotContain("reintentar", await AccionesAsync(w, c.Egreso, soloMira));
        Assert.DoesNotContain("reintentar", await AccionesAsync(w, c.Factura, w.Emite));
        Assert.Equal([c.Egreso], await ReintentablesAsync(w, w.Emite));
        Assert.Empty(await ReintentablesAsync(w, soloMira));

        var nuevo = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.Created, (await ReintentarAsync(w, c.Egreso, nuevo)).Estado);
        Assert.DoesNotContain("reintentar", await AccionesAsync(w, c.Egreso, w.Emite));
        Assert.DoesNotContain("reintentar", await AccionesAsync(w, nuevo, w.Emite));
        Assert.Empty(await ReintentablesAsync(w, w.Emite));

        // Datos preparados: sin el enlace, el fallido tiene otro egreso vivo de su devolución. Se responde por eso, antes que cualquier condición de emisión.
        await w.E.EjecutarAsync($"UPDATE fis_comprobante SET reintento_de_id = NULL WHERE id = UUID_TO_BIN('{nuevo}')");
        Assert.DoesNotContain("reintentar", await AccionesAsync(w, c.Egreso, w.Emite));
        Assert.Empty(await ReintentablesAsync(w, w.Emite));
        await UsoDelEgresoAsync(w, "");
        var r = await ReintentarAsync(w, c.Egreso);
        Assert.True(r.Estado == HttpStatusCode.Conflict, r.Texto);
        Assert.Equal("fis.nota_credito.ya_viva", r.Codigo);
        Assert.Equal(nuevo, r.Cuerpo.GetProperty("comprobante").GetProperty("id").GetGuid());
    }

    private static async Task<List<string>> AccionesAsync(Mundo w, Guid comprobante, string token)
    {
        var r = await w.E.ObtenerAsync($"/api/v1/fis/comprobantes/{comprobante}", token);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return [.. r.Cuerpo.GetProperty("acciones").EnumerateArray().Select(a => a.GetString()!)];
    }

    private static async Task<List<Guid>> ReintentablesAsync(Mundo w, string token)
    {
        var r = await w.E.ObtenerAsync("/api/v1/fis/comprobantes?reintentable=true", token);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return [.. r.Cuerpo.GetProperty("datos").EnumerateArray().Select(x => x.GetProperty("id").GetGuid())];
    }
}
