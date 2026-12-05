using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>
/// Anticipos por caja (SPEC-VEN-003 §5.1, «Recibir» y «Devolver»; BR-VEN-012; IT-084): <c>POST /pos/cobros</c> con <c>ven.anticipo</c> y <c>POST /pos/reembolsos</c> con tipo <c>anticipo</c>.
/// Datos ficticios; rutas y códigos con literales propios (L4).
/// </summary>
public sealed class AnticipoPorCajaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Mundo(MarcoDeCobro M, string Atiende, string Gerente, string Motivo, string Turno, string Cliente);

    private async Task<Mundo> PrepararAsync()
    {
        var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var atiende = await m.E.ConPermisosAsync("atiende", [.. EscenarioVentas.Todos.Concat(MarcoDeCobro.PermisosDeCobrador).Concat(["ven.anticipo.recibir"]).Distinct()]);
        var gerente = await m.E.ConPermisosAsync("gerente", "ven.anticipo.autorizar");
        await m.E.SerieAsync(m.T.Admin, "ven.anticipo");
        var motivo = EscenarioVentas.NuevoId();
        await m.E.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{motivo}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'DESISTE', 'Desiste', 'devolucionAnticipo', 1, UTC_TIMESTAMP(3))");
        var turno = await m.TurnoAbiertoAsync(atiende, m.Caja2, 100m);
        var cliente = await m.E.ClienteAsync(m.T, "Cliente con anticipo en caja");
        return new Mundo(m, atiende, gerente, motivo, turno, cliente);
    }

    private static Task<RespuestaHttp> RecibirAsync(Mundo w, string anticipo, object[] pagos, decimal? importe, string? token = null, string? clave = null) =>
        w.M.E.ConClaveAsync(
            HttpMethod.Post, "/api/v1/pos/cobros", token ?? w.Atiende,
            new { documentoTipo = "ven.anticipo", documentoId = anticipo, pagos, anticipo = new { importe, clienteId = w.Cliente, observaciones = "Prueba" } }, clave);

    private static object R(string forma, decimal importe, string compensa, string? referencia = null) =>
        new { pagoId = Guid.CreateVersion7(), compensaAPagoId = compensa, formaPagoId = forma, importe, referencia };

    private static object Reembolso(Mundo w, string anticipo, string operacion, int version, object[] reembolsos, string[]? autorizaciones = null) =>
        new { tipo = "anticipo", operacionId = operacion, anticipoId = anticipo, motivoId = w.Motivo, observaciones = "Desiste", version, reembolsos, autorizacionIds = autorizaciones };

    private static Task<RespuestaHttp> PostAsync(Mundo w, object cuerpo) => w.M.E.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/reembolsos", w.Atiende, cuerpo, null);

    private static async Task<string> AutorizarAsync(Mundo w, object cuerpoSinAutorizacion)
    {
        var pedida = await PostAsync(w, cuerpoSinAutorizacion);
        Assert.True(pedida.Estado == HttpStatusCode.PreconditionRequired, pedida.Texto);
        var solicitud = pedida.Propiedad("solicitudId")!;
        var aprobada = await w.M.E.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", w.Gerente, new { motivo = "Autorizado en la prueba" });
        Assert.True(aprobada.Estado == HttpStatusCode.OK, aprobada.Texto);
        return solicitud;
    }

    private static async Task<RespuestaHttp> AnticipoAsync(Mundo w, string anticipo) => await w.M.E.ObtenerAsync($"/api/v1/ven/anticipos/{anticipo}", w.Atiende);

    private static async Task<decimal> EfectivoEsperadoAsync(Mundo w) =>
        (await w.M.E.ObtenerAsync($"/api/v1/pos/turnos/{w.Turno}", w.M.Supervisor)).Cuerpo.GetProperty("resumen").GetProperty("esperado").Importe("efectivo");

    private static string PagoDe(RespuestaHttp cobro, string forma) =>
        cobro.Cuerpo.GetProperty("pagos").EnumerateArray().Single(p => p.GetProperty("formaPagoId").GetString() == forma).GetProperty("pagoId").GetString()!;

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_012_el_anticipo_se_cobra_en_caja_sin_cambio_y_sin_su_permiso_no_se_recibe()
    {
        var w = await PrepararAsync();
        using var marco = w.M;
        var sinPermiso = await w.M.TurnoAbiertoAsync(w.M.Cajero, w.M.Caja1);
        Assert.NotNull(sinPermiso);
        var negado = await RecibirAsync(w, EscenarioVentas.NuevoId(), [MarcoDeCobro.Pago("efectivo", 10m)], 10m, w.M.Cajero);
        Assert.Equal(HttpStatusCode.Forbidden, negado.Estado);
        Assert.Equal(0, await w.M.E.ContarAsync("pos_pago"));

        var anticipo = EscenarioVentas.NuevoId();
        var cobrado = await RecibirAsync(w, anticipo, [MarcoDeCobro.Pago("efectivo", 60.37m), MarcoDeCobro.Pago("tarjeta", 39.63m, "APR-1")], 100m);
        Assert.True(cobrado.Estado == HttpStatusCode.Created, cobrado.Texto);
        Assert.Equal((100m, 0m, 100m), (
            cobrado.Cuerpo.GetProperty("aplicado").GetDecimal(), cobrado.Cuerpo.GetProperty("cambio").GetDecimal(), cobrado.Cuerpo.GetProperty("anticipo").GetProperty("saldo").GetDecimal()));
        Assert.Equal(2, await w.M.E.ContarAsync("pos_pago", $"pagado_tipo = 'ven.anticipo' AND pagado_id = UUID_TO_BIN('{anticipo}') AND importe > 0"));
        Assert.Equal(160.37m, await EfectivoEsperadoAsync(w));

        // El mismo anticipoId otra vez, con otros pagos: 409 y no queda dinero de más.
        var repetido = await RecibirAsync(w, anticipo, [MarcoDeCobro.Pago("efectivo", 60.37m)], 60.37m);
        Assert.Equal(HttpStatusCode.Conflict, repetido.Estado);
        Assert.Equal(2, await w.M.E.ContarAsync("pos_pago"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_012_el_anticipo_se_reembolsa_en_caja_con_tope_por_pago_en_su_forma_y_con_autorizacion()
    {
        var w = await PrepararAsync();
        using var marco = w.M;
        var anticipo = EscenarioVentas.NuevoId();
        var cobrado = await RecibirAsync(w, anticipo, [MarcoDeCobro.Pago("efectivo", 60.37m), MarcoDeCobro.Pago("tarjeta", 39.63m, "APR-2")], 100m);
        Assert.True(cobrado.Estado == HttpStatusCode.Created, cobrado.Texto);
        var pEf = PagoDe(cobrado, "efectivo");
        var pTar = PagoDe(cobrado, "tarjeta");
        var version = (await AnticipoAsync(w, anticipo)).Cuerpo.GetProperty("version").GetInt32();

        // Tope por pago: 70 contra los 60.37 en efectivo, aunque el total (80) cabe en el saldo del anticipo.
        var operacion = EscenarioVentas.NuevoId();
        object[] deMas = [R("efectivo", 70m, pEf), R("tarjeta", 10m, pTar, "R-1")];
        var autorizacionDeMas = await AutorizarAsync(w, Reembolso(w, anticipo, operacion, version, deMas));
        var mas = await PostAsync(w, Reembolso(w, anticipo, operacion, version, deMas, [autorizacionDeMas]));
        Assert.True(mas.Estado == HttpStatusCode.UnprocessableEntity, mas.Texto);
        Assert.Equal(("pos.reembolso.excede_pagado", 60.37m, pEf), (mas.Codigo, mas.Cuerpo.GetProperty("reembolsable").GetDecimal(), mas.Propiedad("pagoId")));
        Assert.Equal(0, await w.M.E.ContarAsync("pos_pago", "importe < 0"));
        Assert.Equal(100m, (await AnticipoAsync(w, anticipo)).Cuerpo.GetProperty("saldo").GetDecimal());

        // Dentro del tope: sale de caja, baja el saldo del anticipo y no genera saldo a favor.
        var buena = EscenarioVentas.NuevoId();
        object[] bien = [R("efectivo", 60.37m, pEf), R("tarjeta", 19.63m, pTar, "R-1")];
        // El intento rechazado no gastó la autorización (mismo anticipo e importe): sirve para el reparto correcto (DEC-125).
        var hecho = await PostAsync(w, Reembolso(w, anticipo, buena, version, bien, [autorizacionDeMas]));
        Assert.True(hecho.Estado == HttpStatusCode.Created, hecho.Texto);
        Assert.Equal(20m, (await AnticipoAsync(w, anticipo)).Cuerpo.GetProperty("saldo").GetDecimal());
        Assert.Equal(2, await w.M.E.ContarAsync("pos_pago", $"pagado_tipo = 'ven.anticipo' AND importe < 0 AND turno_id = UUID_TO_BIN('{w.Turno}')"));
        Assert.Equal(100m, await EfectivoEsperadoAsync(w));
        Assert.Equal(1, await w.M.E.ContarAsync("syn_bandeja_salida", "tipo = 'ven.anticipo.devuelto'"));

        // Lo ya reembolsado se descuenta del tope: al efectivo no le queda nada, aunque al anticipo le queden 20.
        var otra = EscenarioVentas.NuevoId();
        var nueva = (await AnticipoAsync(w, anticipo)).Cuerpo.GetProperty("version").GetInt32();
        object[] agotado = [R("efectivo", 0.01m, pEf)];
        var autorizacionAgotado = await AutorizarAsync(w, Reembolso(w, anticipo, otra, nueva, agotado));
        var sinResto = await PostAsync(w, Reembolso(w, anticipo, otra, nueva, agotado, [autorizacionAgotado]));
        Assert.True(sinResto.Estado == HttpStatusCode.UnprocessableEntity, sinResto.Texto);
        Assert.Equal("pos.reembolso.excede_pagado", sinResto.Codigo);
        Assert.Equal(2, await w.M.E.ContarAsync("pos_pago", "importe < 0"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_012_los_pagos_reembolsables_de_un_anticipo_solo_se_ven_en_su_sucursal_y_con_su_tipo()
    {
        var w = await PrepararAsync();
        using var marco = w.M;
        var anticipo = EscenarioVentas.NuevoId();
        var cobrado = await RecibirAsync(w, anticipo, [MarcoDeCobro.Pago("efectivo", 60.37m), MarcoDeCobro.Pago("tarjeta", 39.63m, "APR-3")], 100m);
        Assert.True(cobrado.Estado == HttpStatusCode.Created, cobrado.Texto);
        var pEf = PagoDe(cobrado, "efectivo");
        string Url(string tipo, string id) => $"/api/v1/pos/reembolsos/pagos-reembolsables?documentoTipo={tipo}&documentoId={id}";

        var version = (await AnticipoAsync(w, anticipo)).Cuerpo.GetProperty("version").GetInt32();
        var operacion = EscenarioVentas.NuevoId();
        object[] parte = [R("efectivo", 10.37m, pEf)];
        var autorizacion = await AutorizarAsync(w, Reembolso(w, anticipo, operacion, version, parte));
        var hecho = await PostAsync(w, Reembolso(w, anticipo, operacion, version, parte, [autorizacion]));
        Assert.True(hecho.Estado == HttpStatusCode.Created, hecho.Texto);

        var visto = await w.M.E.ObtenerAsync(Url("ven.anticipo", anticipo), w.Atiende);
        Assert.True(visto.Estado == HttpStatusCode.OK, visto.Texto);
        var pagos = visto.Cuerpo.GetProperty("pagos").EnumerateArray().ToDictionary(p => p.GetProperty("pagoId").GetString()!);
        Assert.Equal(2, pagos.Count);
        Assert.Equal((60.37m, 10.37m, 50m), (pagos[pEf].GetProperty("importe").GetDecimal(), pagos[pEf].GetProperty("reembolsado").GetDecimal(), pagos[pEf].GetProperty("reembolsable").GetDecimal()));
        Assert.True(visto.Cuerpo.GetProperty("turnoActual").GetProperty("abierto").GetBoolean());
        Assert.DoesNotContain("esperado", visto.Texto, StringComparison.OrdinalIgnoreCase);

        Assert.Equal(HttpStatusCode.Forbidden, (await w.M.E.ObtenerAsync(Url("ven.anticipo", anticipo), w.Gerente)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await w.M.E.ObtenerAsync(Url("ven.documento", anticipo), w.Atiende)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await w.M.E.ObtenerAsync(Url("ven.anticipo", EscenarioVentas.NuevoId()), w.Atiende)).Estado);

        // El mismo anticipo, de otra sucursal: no se consulta ni se devuelve desde esta.
        var devueltos = await w.M.E.ContarAsync("pos_pago", "importe < 0");
        foreach (var tabla in new[] { "ven_anticipo", "pos_pago" })
        {
            await w.M.E.EjecutarAsync($"UPDATE {tabla} SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}')");
        }

        Assert.Equal(HttpStatusCode.NotFound, (await w.M.E.ObtenerAsync(Url("ven.anticipo", anticipo), w.Atiende)).Estado);
        var ajeno = await PostAsync(w, Reembolso(w, anticipo, EscenarioVentas.NuevoId(), version + 1, [R("efectivo", 1m, pEf)]));
        Assert.True(ajeno.Estado == HttpStatusCode.NotFound, ajeno.Texto);
        Assert.Equal(devueltos, await w.M.E.ContarAsync("pos_pago", "importe < 0"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_012_el_anticipo_con_cambio_vale_su_importe_y_el_turno_espera_solo_lo_que_quedo_en_caja()
    {
        var w = await PrepararAsync();
        using var marco = w.M;
        var anticipo = EscenarioVentas.NuevoId();
        object[] pagos = [MarcoDeCobro.Pago("tarjeta", 40m, "APR-4"), MarcoDeCobro.Pago("efectivo", 100m)];
        var clave = EscenarioVentas.NuevoId();
        var cobrado = await RecibirAsync(w, anticipo, pagos, 90.25m, clave: clave);
        Assert.True(cobrado.Estado == HttpStatusCode.Created, cobrado.Texto);
        Assert.Equal((90.25m, 49.75m, 90.25m, 90.25m), (
            cobrado.Cuerpo.GetProperty("aplicado").GetDecimal(), cobrado.Cuerpo.GetProperty("cambio").GetDecimal(),
            cobrado.Cuerpo.GetProperty("anticipo").GetProperty("importe").GetDecimal(), cobrado.Cuerpo.GetProperty("anticipo").GetProperty("saldo").GetDecimal()));
        Assert.Equal(1, await w.M.E.ContarAsync("pos_pago", "forma_pago_id = 'efectivo' AND importe = 100 AND cambio = 49.75"));
        Assert.Equal(1, await w.M.E.ContarAsync("pos_pago", "forma_pago_id = 'tarjeta' AND importe = 40 AND cambio = 0"));
        Assert.Equal(150.25m, await EfectivoEsperadoAsync(w));

        var pEf = PagoDe(cobrado, "efectivo");
        var visto = await w.M.E.ObtenerAsync($"/api/v1/pos/reembolsos/pagos-reembolsables?documentoTipo=ven.anticipo&documentoId={anticipo}", w.Atiende);
        Assert.Equal(50.25m, visto.Cuerpo.GetProperty("pagos").EnumerateArray().Single(p => p.GetProperty("pagoId").GetString() == pEf).GetProperty("reembolsable").GetDecimal());

        // El importe es parte de la huella: la misma clave con otro importe no se acepta ni mueve dinero.
        var otroImporte = await RecibirAsync(w, anticipo, pagos, 80m, clave: clave);
        Assert.Equal("core.idempotencia.cuerpo_distinto", otroImporte.Codigo);
        Assert.Equal(2, await w.M.E.ContarAsync("pos_pago"));
        Assert.Equal(150.25m, await EfectivoEsperadoAsync(w));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_012_el_anticipo_cobrado_con_cambio_se_reembolsa_en_efectivo_solo_por_lo_que_quedo_en_caja()
    {
        var w = await PrepararAsync();
        using var marco = w.M;
        var anticipo = EscenarioVentas.NuevoId();
        var cobrado = await RecibirAsync(w, anticipo, [MarcoDeCobro.Pago("tarjeta", 40m, "APR-6"), MarcoDeCobro.Pago("efectivo", 100m)], 90.25m);
        Assert.True(cobrado.Estado == HttpStatusCode.Created, cobrado.Texto);
        var pEf = PagoDe(cobrado, "efectivo");
        var version = (await AnticipoAsync(w, anticipo)).Cuerpo.GetProperty("version").GetInt32();

        // Se entregaron 100 y se devolvieron 49.75 de cambio: un centavo más de 50.25 no sale.
        var operacion = EscenarioVentas.NuevoId();
        object[] deMas = [R("efectivo", 50.26m, pEf)];
        var autorizacionDeMas = await AutorizarAsync(w, Reembolso(w, anticipo, operacion, version, deMas));
        var mas = await PostAsync(w, Reembolso(w, anticipo, operacion, version, deMas, [autorizacionDeMas]));
        Assert.True(mas.Estado == HttpStatusCode.UnprocessableEntity, mas.Texto);
        Assert.Equal(("pos.reembolso.excede_pagado", 50.25m), (mas.Codigo, mas.Cuerpo.GetProperty("reembolsable").GetDecimal()));
        Assert.Equal(0, await w.M.E.ContarAsync("pos_pago", "importe < 0"));
        Assert.Equal(150.25m, await EfectivoEsperadoAsync(w));

        var otra = EscenarioVentas.NuevoId();
        object[] justo = [R("efectivo", 50.25m, pEf)];
        var autorizacion = await AutorizarAsync(w, Reembolso(w, anticipo, otra, version, justo));
        var hecho = await PostAsync(w, Reembolso(w, anticipo, otra, version, justo, [autorizacion]));
        Assert.True(hecho.Estado == HttpStatusCode.Created, hecho.Texto);
        Assert.Equal(40m, (await AnticipoAsync(w, anticipo)).Cuerpo.GetProperty("saldo").GetDecimal());
        Assert.Equal(1, await w.M.E.ContarAsync("pos_pago", "forma_pago_id = 'efectivo' AND importe = -50.25"));
        Assert.Equal(100m, await EfectivoEsperadoAsync(w));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_012_sin_importe_valido_o_sin_efectivo_para_el_cambio_no_se_recibe_nada()
    {
        var w = await PrepararAsync();
        using var marco = w.M;
        object[] pagos = [MarcoDeCobro.Pago("tarjeta", 100m, "APR-5"), MarcoDeCobro.Pago("efectivo", 10m)];
        foreach (var importe in new decimal?[] { null, 0m, -1m, 1.001m, 110.01m })
        {
            var r = await RecibirAsync(w, EscenarioVentas.NuevoId(), pagos, importe);
            Assert.True((r.Estado, r.Codigo) == (HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), $"{importe}: {r.Texto}");
            Assert.Contains("anticipo.importe", r.Texto, StringComparison.Ordinal);
        }

        // Cambio de 20 con 10 en efectivo: la tarjeta no da cambio.
        var sinEfectivo = await RecibirAsync(w, EscenarioVentas.NuevoId(), pagos, 90m);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.documento.cambio_mayor_al_efectivo"), (sinEfectivo.Estado, sinEfectivo.Codigo));
        Assert.Equal(0, await w.M.E.ContarAsync("pos_pago"));
        Assert.Equal(0, await w.M.E.ContarAsync("ven_anticipo"));
        Assert.Equal(100m, await EfectivoEsperadoAsync(w));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_012_el_comprobante_del_anticipo_sale_de_la_copia_del_cobro_y_la_reimpresion_queda_en_bitacora()
    {
        var w = await PrepararAsync();
        using var marco = w.M;
        var e = w.M.E;
        var anticipo = EscenarioVentas.NuevoId();
        var cobrado = await RecibirAsync(w, anticipo, [MarcoDeCobro.Pago("tarjeta", 40m, "APR-5"), MarcoDeCobro.Pago("efectivo", 100m)], 90.25m);
        Assert.True(cobrado.Estado == HttpStatusCode.Created, cobrado.Texto);
        var moneda = await e.ConsultarEscalarAsync<string>("SELECT moneda FROM ven_anticipo");

        // Lo que cambie después en VEN no llega al comprobante: sale de la copia de POS.
        await e.EjecutarAsync("UPDATE ven_anticipo SET cliente_nombre = 'Nombre posterior', moneda = 'XXX', folio = 'OTRO-1'");

        var url = $"/api/v1/pos/comprobantes/{anticipo}";
        var visto = await e.ObtenerAsync(url, w.Atiende);
        Assert.True(visto.Estado == HttpStatusCode.OK, visto.Texto);
        var a = visto.Cuerpo.GetProperty("anticipo");
        Assert.Equal(
            (anticipo, cobrado.Propiedad("folio"), "Cliente con anticipo en caja", w.Cliente, moneda, 90.25m, 49.75m),
            (a.GetProperty("id").GetString(), a.GetProperty("folio").GetString(), a.GetProperty("clienteNombre").GetString(), a.GetProperty("clienteId").GetString(),
                a.GetProperty("moneda").GetString(), a.GetProperty("importe").GetDecimal(), a.GetProperty("cambio").GetDecimal()));
        Assert.True(a.TryGetProperty("creadoEn", out _));
        Assert.False(a.TryGetProperty("origen", out _));
        Assert.Equal(
            [("efectivo", 100m, 49.75m), ("tarjeta", 40m, 0m)],
            visto.Cuerpo.GetProperty("pagos").EnumerateArray().Select(p => (p.GetProperty("formaPagoId").GetString()!, p.GetProperty("importe").GetDecimal(), p.GetProperty("cambio").GetDecimal())).Order());
        Assert.False(string.IsNullOrEmpty(visto.Cuerpo.GetProperty("caja").GetProperty("clave").GetString()));
        Assert.False(string.IsNullOrEmpty(visto.Cuerpo.GetProperty("cajero").GetProperty("nombre").GetString()));
        Assert.Equal((false, 0m), (visto.Cuerpo.GetProperty("esCopia").GetBoolean(), visto.Cuerpo.GetProperty("saldoPorPagar").GetDecimal()));
        Assert.False(visto.Cuerpo.TryGetProperty("documento", out _));
        Assert.False(visto.Cuerpo.TryGetProperty("abono", out _));
        Assert.False(visto.Cuerpo.TryGetProperty("reembolsos", out _));
        // CP-POS-58 (H-06 provisional, DEC-224).
        Assert.Equal(["DOCUMENTO DE PRUEBA"], visto.Cuerpo.GetProperty("leyendas").EnumerateArray().Select(x => x.GetString()));
        Assert.DoesNotContain("costo", visto.Texto, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'pos_comprobante'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'pos_anticipo_cobrado'"));

        var copia = await e.ObtenerAsync(url + "?copia=true&formato=58", w.Atiende);
        Assert.True(copia.Estado == HttpStatusCode.OK && copia.Cuerpo.GetProperty("esCopia").GetBoolean(), copia.Texto);
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'pos_comprobante' AND entidad_id = UUID_TO_BIN('{anticipo}')"));

        // Con documento de origen: viaja opaco, y lo devuelto aparece como reembolsos.
        var conOrigen = EscenarioVentas.NuevoId();
        var origen = EscenarioVentas.NuevoId();
        var segundo = await e.ConClaveAsync(
            HttpMethod.Post, "/api/v1/pos/cobros", w.Atiende,
            new { documentoTipo = "ven.anticipo", documentoId = conOrigen, pagos = new[] { MarcoDeCobro.Pago("efectivo", 30m) }, anticipo = new { importe = 30m, clienteId = w.Cliente, origenTipo = "prueba.origen", origenId = origen } }, null);
        Assert.True(segundo.Estado == HttpStatusCode.Created, segundo.Texto);
        object[] parte = [R("efectivo", 12.50m, PagoDe(segundo, "efectivo"))];
        var version = (await AnticipoAsync(w, conOrigen)).Cuerpo.GetProperty("version").GetInt32();
        var operacion = EscenarioVentas.NuevoId();
        var autorizacion = await AutorizarAsync(w, Reembolso(w, conOrigen, operacion, version, parte));
        Assert.Equal(HttpStatusCode.Created, (await PostAsync(w, Reembolso(w, conOrigen, operacion, version, parte, [autorizacion]))).Estado);

        var otro = await e.ObtenerAsync($"/api/v1/pos/comprobantes/{conOrigen}", w.Atiende);
        var o = otro.Cuerpo.GetProperty("anticipo").GetProperty("origen");
        Assert.Equal(("prueba.origen", origen, 30m), (o.GetProperty("tipo").GetString(), o.GetProperty("id").GetString(), otro.Cuerpo.GetProperty("anticipo").GetProperty("importe").GetDecimal()));
        Assert.Equal(-12.50m, Assert.Single(otro.Cuerpo.GetProperty("reembolsos").EnumerateArray()).GetProperty("importe").GetDecimal());
        Assert.Single(otro.Cuerpo.GetProperty("pagos").EnumerateArray());
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_POS_57_el_comprobante_del_anticipo_marca_los_reembolsos_de_la_devolucion_pedida()
    {
        var w = await PrepararAsync();
        using var marco = w.M;
        var e = w.M.E;
        var anticipo = EscenarioVentas.NuevoId();
        var cobrado = await RecibirAsync(w, anticipo, [MarcoDeCobro.Pago("efectivo", 80m)], 80m);
        Assert.True(cobrado.Estado == HttpStatusCode.Created, cobrado.Texto);
        var pEf = PagoDe(cobrado, "efectivo");
        var ids = new List<string>();
        foreach (var importe in new[] { 12.50m, 7.25m })
        {
            e.Reloj.Avanzar(TimeSpan.FromSeconds(5));
            var version = (await AnticipoAsync(w, anticipo)).Cuerpo.GetProperty("version").GetInt32();
            var operacion = EscenarioVentas.NuevoId();
            object[] parte = [R("efectivo", importe, pEf)];
            var autorizacion = await AutorizarAsync(w, Reembolso(w, anticipo, operacion, version, parte));
            var hecho = await PostAsync(w, Reembolso(w, anticipo, operacion, version, parte, [autorizacion]));
            Assert.True(hecho.Estado == HttpStatusCode.Created, hecho.Texto);
            ids.Add(hecho.Cuerpo.GetProperty("reembolsos")[0].GetProperty("pagoId").GetString()!);
        }

        var url = $"/api/v1/pos/comprobantes/{anticipo}";
        foreach (var (pedido, marcas) in new[] { (ids[1], new[] { false, true }), (ids[0], new[] { true, false }) })
        {
            var visto = await e.ObtenerAsync($"{url}?reembolso={pedido}", w.Atiende);
            Assert.True(visto.Estado == HttpStatusCode.OK, visto.Texto);
            Assert.Equal(marcas, visto.Cuerpo.GetProperty("reembolsos").EnumerateArray().Select(x => x.GetProperty("deEstaOperacion").GetBoolean()));
        }

        var mezcla = await e.ObtenerAsync($"{url}?copia=true&reembolso={ids[0]}&reembolso={ids[1]}", w.Atiende);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (mezcla.Estado, mezcla.Codigo));
        Assert.DoesNotContain("deEstaOperacion", (await e.ObtenerAsync(url, w.Atiende)).Texto, StringComparison.Ordinal);
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'pos_comprobante'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_002_el_comprobante_de_un_anticipo_de_otra_sucursal_o_empresa_es_404()
    {
        var w = await PrepararAsync();
        using var marco = w.M;
        var e = w.M.E;
        var anticipo = EscenarioVentas.NuevoId();
        Assert.Equal(HttpStatusCode.Created, (await RecibirAsync(w, anticipo, [MarcoDeCobro.Pago("efectivo", 10m)], 10m)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"/api/v1/pos/comprobantes/{anticipo}", w.Gerente)).Estado);
        foreach (var (empresa, sucursal) in new[] { (EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId), (EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId) })
        {
            var ajeno = EscenarioVentas.NuevoId();
            await e.EjecutarAsync(
                "INSERT INTO pos_anticipo_cobrado (id, empresa_id, sucursal_id, turno_id, folio, cliente_id, cliente_nombre, moneda, importe, cambio, creado_en) "
                + $"SELECT UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), turno_id, 'XX-1', cliente_id, 'Ajeno', 'MXN', 10, 0, UTC_TIMESTAMP(3) FROM pos_anticipo_cobrado WHERE id = UUID_TO_BIN('{anticipo}')");
            var negado = await e.ObtenerAsync($"/api/v1/pos/comprobantes/{ajeno}?copia=true", w.Atiende);
            Assert.True(negado.Estado == HttpStatusCode.NotFound, negado.Texto);
        }

        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'pos_comprobante'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_012_si_falla_la_copia_no_queda_anticipo_pago_ni_folio()
    {
        var w = await PrepararAsync();
        using var marco = w.M;
        var e = w.M.E;
        const string Folio = "SELECT siguiente FROM core_serie_folio WHERE tipo_documento = 'ven.anticipo'";
        var folio = await e.ConsultarEscalarAsync<long>(Folio);
        await e.EjecutarAsync("CREATE TRIGGER prueba_falla BEFORE INSERT ON pos_anticipo_cobrado FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'falla inyectada'");
        var falla = await RecibirAsync(w, EscenarioVentas.NuevoId(), [MarcoDeCobro.Pago("efectivo", 10m)], 10m);
        await e.EjecutarAsync("DROP TRIGGER prueba_falla");
        Assert.True(falla.Estado == HttpStatusCode.InternalServerError, falla.Texto);
        Assert.Equal((0, 0, folio), (await e.ContarAsync("ven_anticipo"), await e.ContarAsync("pos_pago"), await e.ConsultarEscalarAsync<long>(Folio)));
    }
}
