using System.Net;
using Plataforma.Caja.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>
/// IT-251 (SPEC-CORE-002 §5.1; diseño de H8, opción B1): qué responde hoy el servidor a la «sonda», que es la misma ruta, la misma clave y la misma persona, sin cuerpo.
/// No cambia el producto: fija el comportamiento del que depende el cliente. Datos ficticios; rutas y códigos con literales propios (L4).
/// </summary>
public sealed class SondaDeClaveSinCuerpoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ventas = "/api/v1/pos/ventas";
    private const string Cobros = "/api/v1/pos/cobros";
    private const string Documentos = "/api/v1/ven/documentos";
    private const string Reembolsos = "/api/v1/pos/reembolsos";
    private const string Devoluciones = "/api/v1/ven/devoluciones";

    private static readonly string[] PermisosDeTodo =
    [
        .. EscenarioVentas.Todos.Concat(MarcoDeCobro.PermisosDeCobrador).Concat(EscenarioCaja.PermisosDeSupervisor)
            .Concat(["ven.venta.cancelar", "ven.devolucion.registrar", "ven.anticipo.recibir", PermisosDeFinanzas.AbonoRegistrar]).Distinct(),
    ];

    private static Task<RespuestaHttp> EnviarAsync(MarcoDeCobro m, string token, string ruta, object? cuerpo, string clave) =>
        m.E.EnviarAsync(HttpMethod.Post, ruta, token, cuerpo, EscenarioDeSesion.LaDeDesarrollo, ("Idempotency-Key", clave));

    private static Task<RespuestaHttp> SondarAsync(MarcoDeCobro m, string token, string ruta, string clave) => EnviarAsync(m, token, ruta, null, clave);

    private static void Es(RespuestaHttp r, HttpStatusCode estado, string? codigo = null)
    {
        Assert.True(r.Estado == estado, r.Texto);
        if (codigo is not null)
        {
            Assert.Equal(codigo, r.Codigo);
        }
    }

    /// <summary>La clave ya tenía respuesta: la sonda no ejecuta nada y dice «cuerpo distinto».</summary>
    private static async Task YaTeniaRespuestaAsync(MarcoDeCobro m, string token, string ruta, string clave) =>
        Es(await SondarAsync(m, token, ruta, clave), HttpStatusCode.UnprocessableEntity, "core.idempotencia.cuerpo_distinto");

    private static async Task<string> MotivoAsync(MarcoDeCobro m, string clave, string tipo)
    {
        var id = EscenarioVentas.NuevoId();
        await m.E.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{id}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), '{clave}', 'Motivo {clave}', '{tipo}', 1, UTC_TIMESTAMP(3))");
        return id;
    }

    private static async Task AprobarAsync(MarcoDeCobro m, string gerente, string solicitud) =>
        Es(await m.E.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", gerente, new { motivo = "Autorizado en la prueba" }), HttpStatusCode.OK);

    /// <summary>Como la pantalla: pide (428, que no se guarda), el gerente aprueba y se reenvía con la misma clave.</summary>
    private static async Task<RespuestaHttp> AutorizadaAsync(MarcoDeCobro m, string token, string gerente, string ruta, Func<string?, object> cuerpo, string clave)
    {
        var r = await EnviarAsync(m, token, ruta, cuerpo(null), clave);
        if (r.Estado != HttpStatusCode.PreconditionRequired)
        {
            return r;
        }

        var solicitud = r.Propiedad("solicitudId")!;
        await AprobarAsync(m, gerente, solicitud);
        return await EnviarAsync(m, token, ruta, cuerpo(solicitud), clave);
    }

    private static async Task<int> VersionAsync(MarcoDeCobro m, string token, string url) => (await m.E.ObtenerAsync(url, token)).Cuerpo.GetProperty("version").GetInt32();

    private static string PrimerPago(RespuestaHttp r) => r.Cuerpo.GetProperty("pagos")[0].GetProperty("pagoId").GetString()!;

    [Fact(Timeout = 300_000)]
    public async Task IT_251_sin_respuesta_previa_la_sonda_da_400_guardado_y_el_original_ya_no_puede_confirmar_en_cada_ruta()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var todo = await m.E.ConPermisosAsync("todo", PermisosDeTodo);
        var id = Guid.CreateVersion7();
        string[] rutas =
        [
            Ventas, Cobros, Documentos, $"/api/v1/pos/turnos/{id}/movimientos", Reembolsos, $"{Documentos}/{id}/cancelar", Devoluciones,
            $"/api/v1/ven/anticipos/{id}/aplicar", $"/api/v1/ven/anticipos/{id}/devolver", $"{Documentos}/{id}/aplicar-saldo-favor",
        ];

        for (var i = 0; i < rutas.Length; i++)
        {
            var clave = $"sonda-{i}";
            Es(await SondarAsync(m, todo, rutas[i], clave), HttpStatusCode.BadRequest, "core.peticion_mal_formada");
            Assert.Equal(1, await m.E.ContarAsync("core_idempotencia", $"clave = '{clave}' AND estado_http = 400"));
            Es(await SondarAsync(m, todo, rutas[i], clave), HttpStatusCode.BadRequest, "core.peticion_mal_formada");
            Es(await EnviarAsync(m, todo, rutas[i], new { documentoId = id }, clave), HttpStatusCode.UnprocessableEntity, "core.idempotencia.cuerpo_distinto");
        }

        // Con un original válido: la venta que llega después de la sonda no deja venta ni dinero.
        await m.TurnoAbiertoAsync(todo, m.Caja1);
        var doc = EscenarioVentas.NuevoId();
        Es(await SondarAsync(m, todo, Ventas, "tarde"), HttpStatusCode.BadRequest, "core.peticion_mal_formada");
        Es(await m.VenderAsync(todo, doc, 100m, [MarcoDeCobro.Pago("efectivo", 100m)], "tarde"), HttpStatusCode.UnprocessableEntity, "core.idempotencia.cuerpo_distinto");
        Assert.Equal(0, await m.E.ContarAsync("pos_pago"));
        Assert.Equal(0, await m.E.ContarAsync("ven_documento"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_251_venta_pendiente_cobro_y_movimiento_confirmados_dan_422_y_la_consulta_los_ve_con_el_turno_cerrado()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var todo = await e.ConPermisosAsync("todo", PermisosDeTodo);
        var ajeno = await e.ConPermisosAsync("ajeno", PermisosDeTodo);
        var motivo = await EscenarioCaja.MotivoAsync(e, m.Admin);
        var turno = await m.TurnoAbiertoAsync(todo, m.Caja1);

        var venta = await m.VenderAsync(todo, EscenarioVentas.NuevoId(), 100m, [MarcoDeCobro.Pago("efectivo", 100m)], "venta");
        Es(venta, HttpStatusCode.Created);
        await YaTeniaRespuestaAsync(m, todo, Ventas, "venta");

        var pendiente = EscenarioVentas.NuevoId();
        Es(await EnviarAsync(m, todo, Documentos, m.Venta(pendiente, 100m, null), "pendiente"), HttpStatusCode.Created);
        await YaTeniaRespuestaAsync(m, todo, Documentos, "pendiente");

        var cobro = await m.CobrarAsync(todo, pendiente, [MarcoDeCobro.Pago("efectivo", 100m)], "cobro");
        Es(cobro, HttpStatusCode.Created);
        await YaTeniaRespuestaAsync(m, todo, Cobros, "cobro");

        var movimientos = $"/api/v1/pos/turnos/{turno}/movimientos";
        var movimiento = Guid.CreateVersion7();
        Es(await EnviarAsync(m, todo, movimientos, new { movimientoId = movimiento, tipo = "entrada", importe = 10m, motivoId = motivo }, "movimiento"), HttpStatusCode.Created);
        await YaTeniaRespuestaAsync(m, todo, movimientos, "movimiento");

        // Un rechazo guardado (4xx) también ocupa la clave: la sonda da 422 y la consulta posterior dice 404.
        var rechazado = EscenarioVentas.NuevoId();
        var rechazo = await m.VenderAsync(todo, rechazado, 1m, [MarcoDeCobro.Pago("efectivo", 1m)], "rechazo");
        Es(rechazo, HttpStatusCode.UnprocessableEntity, "ven.calculo.desactualizado");
        await YaTeniaRespuestaAsync(m, todo, Ventas, "rechazo");
        Es(await e.ObtenerAsync($"{Documentos}/{rechazado}", todo), HttpStatusCode.NotFound);

        // La ruta y la persona importan: con otra, la sonda responde 400 aunque la operación sí se confirmó.
        Es(await SondarAsync(m, todo, Cobros, "venta"), HttpStatusCode.BadRequest, "core.peticion_mal_formada");
        Es(await SondarAsync(m, ajeno, Ventas, "venta"), HttpStatusCode.BadRequest, "core.peticion_mal_formada");

        var version = await VersionAsync(m, todo, $"/api/v1/pos/turnos/{turno}");
        Es(await e.CorteAsync(todo, turno, version, 210m), HttpStatusCode.Created);

        foreach (var pago in new[] { PrimerPago(venta), PrimerPago(cobro) })
        {
            Es(await e.ObtenerAsync($"/api/v1/pos/pagos/{pago}", todo), HttpStatusCode.OK);
            Es(await e.ObtenerAsync($"/api/v1/pos/pagos/{pago}", ajeno), HttpStatusCode.NotFound);
        }

        Es(await e.ObtenerAsync($"{Documentos}/{pendiente}", todo), HttpStatusCode.OK);
        var lista = await e.ObtenerAsync(movimientos + "?pagina=1&tamano=200", todo);
        Es(lista, HttpStatusCode.OK);
        Assert.Contains(movimiento.ToString(), lista.Texto, StringComparison.OrdinalIgnoreCase);
        await YaTeniaRespuestaAsync(m, todo, movimientos, "movimiento");

        // La clave vence a las 24 horas: después, la sonda dice 400 de algo que sí se confirmó. Ahí solo la consulta protege.
        e.Reloj.Avanzar(TimeSpan.FromHours(25));
        Es(await SondarAsync(m, todo, Ventas, "venta"), HttpStatusCode.BadRequest, "core.peticion_mal_formada");
        Es(await e.ObtenerAsync($"/api/v1/pos/pagos/{PrimerPago(venta)}", todo), HttpStatusCode.OK);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_251_cancelar_devolver_y_reembolsar_confirmados_dan_422_y_la_sonda_tras_un_428_cierra_el_reenvio()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var todo = await e.ConPermisosAsync("todo", PermisosDeTodo);
        var gerente = await e.ConPermisosAsync("gerente", "ven.cancelacion.autorizar", "ven.devolucion.autorizar", "ven.devolucion.autorizar_fuera_de_plazo");
        await e.SerieAsync(m.T.Admin, "ven.devolucion");
        var devolver = await MotivoAsync(m, "SD", "devolucionVenta");
        var cancelar = await MotivoAsync(m, "SC", "cancelacionVenta");
        await m.TurnoAbiertoAsync(todo, m.Caja1, 500m);

        async Task<string> PendienteAsync()
        {
            var id = EscenarioVentas.NuevoId();
            Es(await EnviarAsync(m, todo, Documentos, m.Venta(id, 200m, null, 2m), "p-" + id), HttpStatusCode.Created);
            return id;
        }

        async Task<(string Doc, string Pago)> PagadaAsync()
        {
            var id = EscenarioVentas.NuevoId();
            var r = await m.VenderAsync(todo, id, 200m, [MarcoDeCobro.Pago("efectivo", 200m)], "v-" + id, 2m);
            Es(r, HttpStatusCode.Created);
            return (id, PrimerPago(r));
        }

        static object Negativo(string compensa, decimal importe) => new { pagoId = Guid.CreateVersion7(), compensaAPagoId = compensa, formaPagoId = "efectivo", importe };

        // Cancelar sin dinero de caja.
        var a = await PendienteAsync();
        var va = await VersionAsync(m, todo, $"{Documentos}/{a}");
        var idCancelacion = EscenarioVentas.NuevoId();
        var rutaCancelar = $"{Documentos}/{a}/cancelar";
        Es(await AutorizadaAsync(m, todo, gerente, rutaCancelar, x => new { cancelacionId = idCancelacion, motivoId = cancelar, observaciones = "Prueba", autorizacionId = x, version = va }, "cancelar"), HttpStatusCode.OK);
        await YaTeniaRespuestaAsync(m, todo, rutaCancelar, "cancelar");
        var cancelado = await e.ObtenerAsync($"{Documentos}/{a}", todo);
        Es(cancelado, HttpStatusCode.OK);
        Assert.Equal(("cancelado", idCancelacion), (cancelado.Propiedad("estado"), cancelado.Cuerpo.GetProperty("cancelacion").GetProperty("id").GetString()));

        // Devolver sin dinero de caja.
        var b = await PendienteAsync();
        var vb = await VersionAsync(m, todo, $"{Documentos}/{b}");
        var idDevolucion = EscenarioVentas.NuevoId();
        Es(
            await AutorizadaAsync(
                m, todo, gerente, Devoluciones,
                x => new { devolucionId = idDevolucion, documentoId = b, lineas = new[] { new { lineaId = b, cantidad = 1m, destino = "vendible" } }, resolucion = "reembolso", motivoId = devolver, observaciones = "Prueba", autorizacionIds = x is null ? null : new[] { x }, version = vb },
                "devolver"),
            HttpStatusCode.Created);
        await YaTeniaRespuestaAsync(m, todo, Devoluciones, "devolver");
        Es(await e.ObtenerAsync($"{Devoluciones}/{idDevolucion}", todo), HttpStatusCode.OK);

        // Reembolso por cancelación.
        var (c, pagoC) = await PagadaAsync();
        var vc = await VersionAsync(m, todo, $"{Documentos}/{c}");
        var idC = EscenarioVentas.NuevoId();
        object[] negativosC = [Negativo(pagoC, 200m)];
        var rc = await AutorizadaAsync(
            m, todo, gerente, Reembolsos,
            x => new { tipo = "cancelacion", operacionId = idC, documentoId = c, motivoId = cancelar, observaciones = "Prueba", version = vc, reembolsos = negativosC, autorizacionIds = x is null ? null : new[] { x } },
            "reembolso-c");
        Es(rc, HttpStatusCode.Created);
        await YaTeniaRespuestaAsync(m, todo, Reembolsos, "reembolso-c");
        Es(await e.ObtenerAsync($"/api/v1/pos/pagos/{rc.Cuerpo.GetProperty("reembolsos")[0].GetProperty("pagoId").GetString()}", todo), HttpStatusCode.OK);

        // Reembolso por devolución.
        var (d, pagoD) = await PagadaAsync();
        var vd = await VersionAsync(m, todo, $"{Documentos}/{d}");
        var idD = EscenarioVentas.NuevoId();
        object[] negativosD = [Negativo(pagoD, 100m)];
        var rd = await AutorizadaAsync(
            m, todo, gerente, Reembolsos,
            x => new { tipo = "devolucion", operacionId = idD, documentoId = d, motivoId = devolver, observaciones = "Prueba", version = vd, lineas = new[] { new { lineaId = d, cantidad = 1m, destino = "vendible" } }, reembolsos = negativosD, autorizacionIds = x is null ? null : new[] { x } },
            "reembolso-d");
        Es(rd, HttpStatusCode.Created);
        await YaTeniaRespuestaAsync(m, todo, Reembolsos, "reembolso-d");
        var negativoD = rd.Cuerpo.GetProperty("reembolsos")[0].GetProperty("pagoId").GetString()!;
        var pagoNegativo = await e.ObtenerAsync($"/api/v1/pos/pagos/{negativoD}", todo);
        Es(pagoNegativo, HttpStatusCode.OK);
        Assert.Equal((negativoD, -100m, d), (pagoNegativo.Propiedad("pagoId"), pagoNegativo.Cuerpo.GetProperty("importe").GetDecimal(), pagoNegativo.Propiedad("documentoId")));

        // Un 428 no se guarda: una sonda mientras se espera la autorización toma la clave y el reenvío autorizado ya no entra.
        var f = await PendienteAsync();
        var vf = await VersionAsync(m, todo, $"{Documentos}/{f}");
        var idF = EscenarioVentas.NuevoId();
        var rutaF = $"{Documentos}/{f}/cancelar";
        object CuerpoF(string? x) => new { cancelacionId = idF, motivoId = cancelar, observaciones = "Prueba", autorizacionId = x, version = vf };
        var pedida = await EnviarAsync(m, todo, rutaF, CuerpoF(null), "espera");
        Es(pedida, HttpStatusCode.PreconditionRequired);
        Es(await SondarAsync(m, todo, rutaF, "espera"), HttpStatusCode.BadRequest, "core.peticion_mal_formada");
        await AprobarAsync(m, gerente, pedida.Propiedad("solicitudId")!);
        Es(await EnviarAsync(m, todo, rutaF, CuerpoF(pedida.Propiedad("solicitudId")), "espera"), HttpStatusCode.UnprocessableEntity, "core.idempotencia.cuerpo_distinto");
        Assert.Equal("confirmado", (await e.ObtenerAsync($"{Documentos}/{f}", todo)).Propiedad("estado"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_251_credito_abono_y_anticipos_confirmados_dan_422_a_la_sonda()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var fin = await e.UsuarioFinAsync("finanzas");
        await e.SerieDeAbonosAsync(fin);
        var todo = await e.ConPermisosAsync("todo", PermisosDeTodo);
        var gerente = await e.ConPermisosAsync("gerente", "ven.anticipo.autorizar");
        await e.SerieAsync(m.T.Admin, "ven.anticipo");
        var motivo = await MotivoAsync(m, "SA", "devolucionAnticipo");
        var cliente = await e.ClienteAsync(fin, "Cliente Sondeado Ficticio");
        await e.LineaOkAsync(fin, cliente, 1000m, 30);
        await m.TurnoAbiertoAsync(todo, m.Caja1, 500m);

        var credito = EscenarioVentas.NuevoId();
        Es(
            await EnviarAsync(m, todo, Documentos, new { documentoId = credito, clienteId = cliente, lineas = new[] { new { lineaId = credito, conceptoId = m.Producto, cantidad = 2m } }, totalEsperado = 200m, aCredito = true }, "credito"),
            HttpStatusCode.Created);
        await YaTeniaRespuestaAsync(m, todo, Documentos, "credito");
        var aCredito = await e.ObtenerAsync($"{Documentos}/{credito}", todo);
        Es(aCredito, HttpStatusCode.OK);
        Assert.Equal(
            ("confirmado", true, 200m, 0m),
            (aCredito.Propiedad("estado"), aCredito.Cuerpo.GetProperty("aCredito").GetBoolean(), aCredito.Cuerpo.GetProperty("importeACredito").GetDecimal(), aCredito.Cuerpo.GetProperty("saldoPorPagar").GetDecimal()));

        var abonoId = Guid.CreateVersion7();
        var abono = await EnviarAsync(m, todo, Cobros, new { documentoTipo = "fin.abono", documentoId = abonoId, pagos = new[] { MarcoDeCobro.Pago("efectivo", 50m) }, abono = new { terceroId = cliente } }, "abono");
        Es(abono, HttpStatusCode.Created);
        await YaTeniaRespuestaAsync(m, todo, Cobros, "abono");
        Es(await e.ObtenerAsync($"/api/v1/pos/pagos/{PrimerPago(abono)}", todo), HttpStatusCode.OK);

        var anticipo = EscenarioVentas.NuevoId();
        var recibido = await EnviarAsync(m, todo, Cobros, new { documentoTipo = "ven.anticipo", documentoId = anticipo, pagos = new[] { MarcoDeCobro.Pago("efectivo", 150m) }, anticipo = new { importe = 150m, clienteId = cliente, observaciones = "Prueba" } }, "anticipo");
        Es(recibido, HttpStatusCode.Created);
        await YaTeniaRespuestaAsync(m, todo, Cobros, "anticipo");
        var rutaAnticipo = $"/api/v1/ven/anticipos/{anticipo}";

        var destino = EscenarioVentas.NuevoId();
        Es(await EnviarAsync(m, todo, Documentos, new { documentoId = destino, clienteId = cliente, lineas = new[] { new { lineaId = destino, conceptoId = m.Producto, cantidad = 1m } }, totalEsperado = 100m }, "destino"), HttpStatusCode.Created);
        var v1 = await VersionAsync(m, todo, rutaAnticipo);
        var aplicacion = EscenarioVentas.NuevoId();
        Es(await EnviarAsync(m, todo, rutaAnticipo + "/aplicar", new { aplicacionId = aplicacion, documentoId = destino, importe = 50m, version = v1 }, "aplicar"), HttpStatusCode.OK);
        await YaTeniaRespuestaAsync(m, todo, rutaAnticipo + "/aplicar", "aplicar");

        var v2 = await VersionAsync(m, todo, rutaAnticipo);
        var devolucion = EscenarioVentas.NuevoId();
        Es(await AutorizadaAsync(m, todo, gerente, rutaAnticipo + "/devolver", x => new { devolucionId = devolucion, importe = 20m, motivoId = motivo, observaciones = "Desiste", autorizacionId = x, version = v2 }, "devolver-a"), HttpStatusCode.OK);
        await YaTeniaRespuestaAsync(m, todo, rutaAnticipo + "/devolver", "devolver-a");

        var v3 = await VersionAsync(m, todo, rutaAnticipo);
        var operacion = EscenarioVentas.NuevoId();
        object[] negativos = [new { pagoId = Guid.CreateVersion7(), compensaAPagoId = PrimerPago(recibido), formaPagoId = "efectivo", importe = 30m }];
        var reembolsado = await AutorizadaAsync(m, todo, gerente, Reembolsos, x => new { tipo = "anticipo", operacionId = operacion, anticipoId = anticipo, motivoId = motivo, observaciones = "Desiste", version = v3, reembolsos = negativos, autorizacionIds = x is null ? null : new[] { x } }, "reembolso-a");
        Es(reembolsado, HttpStatusCode.Created);
        await YaTeniaRespuestaAsync(m, todo, Reembolsos, "reembolso-a");

        // La consulta del anticipo ve las tres operaciones, cada una con su identificador e importe, y el reembolso tiene su pago negativo.
        var visto = await e.ObtenerAsync(rutaAnticipo, todo);
        Es(visto, HttpStatusCode.OK);
        Assert.Equal(
            (50m, 50m, 50m),
            (visto.Cuerpo.GetProperty("aplicado").GetDecimal(), visto.Cuerpo.GetProperty("devuelto").GetDecimal(), visto.Cuerpo.GetProperty("saldo").GetDecimal()));
        var movimientos = visto.Cuerpo.GetProperty("aplicaciones").EnumerateArray()
            .ToDictionary(x => x.GetProperty("aplicacionId").GetString()!, x => (x.GetProperty("importe").GetDecimal(), x.GetProperty("reembolsado").GetDecimal()), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(3, movimientos.Count);
        Assert.Equal((50m, 0m), movimientos[aplicacion]);
        Assert.Equal((20m, 0m), movimientos[devolucion]);
        Assert.Equal((30m, 30m), movimientos[operacion]);
        var negativoA = reembolsado.Cuerpo.GetProperty("reembolsos")[0].GetProperty("pagoId").GetString()!;
        var pagoA = await e.ObtenerAsync($"/api/v1/pos/pagos/{negativoA}", todo);
        Es(pagoA, HttpStatusCode.OK);
        Assert.Equal((negativoA, -30m), (pagoA.Propiedad("pagoId"), pagoA.Cuerpo.GetProperty("importe").GetDecimal()));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_251_en_pos_ventas_sin_permiso_de_vender_la_sonda_deja_un_403_guardado_en_la_clave()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var soloCobra = await m.E.ConPermisosAsync("solocobra", PermisosDeCaja.CobroRegistrar);
        var nada = await m.E.ConPermisosAsync("nada", "ven.venta.crear");

        // El permiso de vender se revisa dentro de la ruta: su 403 se guarda bajo la clave y se repite.
        Es(await SondarAsync(m, soloCobra, Ventas, "sin-vender"), HttpStatusCode.Forbidden);
        Assert.Equal(1, await m.E.ContarAsync("core_idempotencia", "clave = 'sin-vender' AND estado_http = 403"));
        Es(await SondarAsync(m, soloCobra, Ventas, "sin-vender"), HttpStatusCode.Forbidden);
        Es(await m.VenderAsync(soloCobra, EscenarioVentas.NuevoId(), 100m, [], "sin-vender"), HttpStatusCode.UnprocessableEntity, "core.idempotencia.cuerpo_distinto");

        // El permiso declarado en la ruta se revisa antes: su 403 no toca la clave.
        Es(await SondarAsync(m, nada, Ventas, "sin-cobrar"), HttpStatusCode.Forbidden);
        Assert.Equal(0, await m.E.ContarAsync("core_idempotencia", "clave = 'sin-cobrar'"));
    }

    [Theory(Timeout = 300_000)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IT_251_con_el_original_en_curso_la_sonda_espera_y_responde_segun_como_termine(bool seRevierte)
    {
        var fallas = new Fallas();
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto, fallas);
        var todo = await m.E.ConPermisosAsync("todo", PermisosDeTodo);
        await m.TurnoAbiertoAsync(todo, m.Caja1);
        var dentro = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var soltar = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fallas.AntesDeLasSalidas = async () =>
        {
            fallas.AntesDeLasSalidas = null;
            dentro.SetResult();
            await soltar.Task.WaitAsync(TimeSpan.FromSeconds(60));
            if (seRevierte)
            {
                throw new InvalidOperationException("Falla provocada por la prueba");
            }
        };

        var original = m.VenderAsync(todo, EscenarioVentas.NuevoId(), 100m, [MarcoDeCobro.Pago("efectivo", 100m)], "en-curso");
        await dentro.Task.WaitAsync(TimeSpan.FromSeconds(60));
        var sonda = SondarAsync(m, todo, Ventas, "en-curso");
        // La sonda tiene que llegar al candado de la clave y quedarse esperando: se comprueba en MySQL, no con una pausa.
        var esperando = false;
        var limite = DateTime.UtcNow.AddSeconds(30);
        while (!esperando && !sonda.IsCompleted && DateTime.UtcNow < limite)
        {
            await Task.Delay(150);
            esperando = await m.E.ConsultarEscalarAsync<long>(
                "SELECT COUNT(*) FROM information_schema.innodb_trx t JOIN information_schema.processlist p ON p.id = t.trx_mysql_thread_id WHERE t.trx_state = 'LOCK WAIT' AND p.db = DATABASE() AND p.info LIKE '%core_idempotencia%'") > 0;
        }

        soltar.SetResult();
        Assert.True(esperando, "La sonda no quedó esperando el candado de la clave.");
        var r = await original.WaitAsync(TimeSpan.FromSeconds(60));
        var s = await sonda.WaitAsync(TimeSpan.FromSeconds(60));
        if (seRevierte)
        {
            Es(r, HttpStatusCode.InternalServerError);
            Es(s, HttpStatusCode.BadRequest, "core.peticion_mal_formada");
        }
        else
        {
            Es(r, HttpStatusCode.Created);
            Es(s, HttpStatusCode.UnprocessableEntity, "core.idempotencia.cuerpo_distinto");
        }

        Assert.Equal(seRevierte ? 0 : 1, await m.E.ContarAsync("pos_pago"));
    }

    /// <summary>
    /// IT-267: con el original retenido, la sonda no llega a la espera de candado de MySQL (50 s, 1205 → 409 «reintentable»): antes vence el tiempo
    /// del comando (30 s por omisión del conector) y responde 500 sin guardar nada bajo la clave. Cuando el original confirma, la siguiente sonda dice
    /// «cuerpo distinto». Para el cliente, 500 y 409 son «desconocido» (C1): no se borra la entrada y se vuelve a sondear.
    /// </summary>
    [Fact(Timeout = 300_000)]
    public async Task IT_267_con_la_espera_del_candado_agotada_la_sonda_da_500_sin_guardar_y_despues_422()
    {
        var fallas = new Fallas();
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto, fallas);
        var todo = await m.E.ConPermisosAsync("todo", PermisosDeTodo);
        await m.TurnoAbiertoAsync(todo, m.Caja1);
        var dentro = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var soltar = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fallas.AntesDeLasSalidas = async () =>
        {
            fallas.AntesDeLasSalidas = null;
            dentro.SetResult();
            await soltar.Task.WaitAsync(TimeSpan.FromSeconds(240));
        };

        var original = m.VenderAsync(todo, EscenarioVentas.NuevoId(), 100m, [MarcoDeCobro.Pago("efectivo", 100m)], "agotada");
        await dentro.Task.WaitAsync(TimeSpan.FromSeconds(60));
        RespuestaHttp s;
        try
        {
            s = await SondarAsync(m, todo, Ventas, "agotada").WaitAsync(TimeSpan.FromSeconds(220));
        }
        finally
        {
            soltar.TrySetResult();
        }

        Es(s, HttpStatusCode.InternalServerError);
        Es(await original.WaitAsync(TimeSpan.FromSeconds(60)), HttpStatusCode.Created);
        Assert.Equal(0, await m.E.ContarAsync("core_idempotencia", "clave = 'agotada' AND estado_http >= 400"));
        await YaTeniaRespuestaAsync(m, todo, Ventas, "agotada");
        Assert.Equal(1, await m.E.ContarAsync("pos_pago"));
    }

    /// <summary>IT-267: un turno con más de 200 movimientos. La sonda del último dice «cuerpo distinto» y la consulta lo encuentra al leer la página 2.</summary>
    [Fact(Timeout = 300_000)]
    public async Task IT_267_con_mas_de_200_movimientos_la_sonda_da_422_y_la_pagina_2_completa_la_lista()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var todo = await e.ConPermisosAsync("todo", PermisosDeTodo);
        var motivo = await EscenarioCaja.MotivoAsync(e, m.Admin);
        var turno = await m.TurnoAbiertoAsync(todo, m.Caja1);
        var movimientos = $"/api/v1/pos/turnos/{turno}/movimientos";
        var ultimo = Guid.Empty;
        for (var i = 0; i < 201; i++)
        {
            ultimo = Guid.CreateVersion7();
            Es(await EnviarAsync(m, todo, movimientos, new { movimientoId = ultimo, tipo = "entrada", importe = 1.37m, motivoId = motivo }, $"mov-{i}"), HttpStatusCode.Created);
        }

        await YaTeniaRespuestaAsync(m, todo, movimientos, "mov-200");
        var p1 = await e.ObtenerAsync(movimientos + "?pagina=1&tamano=200", todo);
        var p2 = await e.ObtenerAsync(movimientos + "?pagina=2&tamano=200", todo);
        Es(p1, HttpStatusCode.OK);
        Es(p2, HttpStatusCode.OK);
        Assert.Equal(201, p1.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(200, p1.Cuerpo.GetProperty("datos").GetArrayLength());
        Assert.Equal(1, p2.Cuerpo.GetProperty("datos").GetArrayLength());
        var ids = p1.Cuerpo.GetProperty("datos").EnumerateArray().Concat(p2.Cuerpo.GetProperty("datos").EnumerateArray())
            .Select(x => x.GetProperty("id").GetGuid()).ToHashSet();
        Assert.Equal(201, ids.Count);
        Assert.Contains(ultimo, ids);
    }
}
