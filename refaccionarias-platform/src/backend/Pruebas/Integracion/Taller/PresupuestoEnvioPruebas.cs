using System.Globalization;
using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-508 (OC-10; SPEC-TAL-002 §6.1 puntos 4 y 8, §6.3): enviar con excepciones, versiones, descartar, consultar e imprimir, por HTTP. Literales del contrato escritos aquí (L4); datos ficticios
/// e importes con decimales distintivos (L42).
/// </summary>
public sealed class PresupuestoEnvioPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Marco(EscenarioDeSesion E, Tienda T, MundoDeTaller M, string Jefe, string Gerente, string Orden);

    private static readonly string[] PermisosDelJefe =
    [
        .. EscenarioTaller.PermisosDelAsesor, "tal.presupuesto.elaborar", "tal.importe.consultar", "tal.diagnostico.registrar", "ven.descuento.manual",
    ];

    private static string Presupuestos(string orden) => $"{EscenarioTaller.Ruta}/{orden}/presupuestos";

    private async Task<Marco> MarcoAsync(bool vigencia = true, bool aceptacion = true)
    {
        var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe", PermisosDelJefe, new Dictionary<string, decimal> { ["ven.descuento.manual"] = 0m });
        var gerente = await e.UsuarioConLimitesAsync("gerente", ["tal.mano_obra.precio_bajo_minimo.autorizar", "ven.descuento.autorizar"]);
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var x = new Marco(e, t, m, jefe, gerente, orden);
        if (vigencia)
        {
            await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        }

        if (aceptacion)
        {
            var motivo = await e.PublicarAsync($"{EscenarioTaller.Ruta}/{orden}/recepcion/aceptacion", m.Asesor, new { sinAceptacionMotivo = "Lo dejó el chofer", version = await VersionAsync(x) });
            Assert.True(motivo.Estado == HttpStatusCode.OK, motivo.Texto);
        }

        return x;
    }

    private static async Task<int> VersionAsync(Marco x)
    {
        var r = await x.E.ObtenerAsync($"{EscenarioTaller.Ruta}/{x.Orden}", x.M.Asesor);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return r.Cuerpo.GetProperty("version").GetInt32();
    }

    private static async Task<RespuestaHttp> CrearAsync(Marco x) =>
        await x.E.ConClaveAsync(HttpMethod.Post, Presupuestos(x.Orden), x.Jefe, new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = false, version = await VersionAsync(x) }, EscenarioTaller.NuevoId());

    private static async Task<RespuestaHttp> LineaAsync(Marco x, string tipo, string concepto, decimal cantidad, decimal? convenido = null, decimal? descuento = null, string? hallazgo = null) =>
        await x.E.ConClaveAsync(
            HttpMethod.Post, $"{EscenarioTaller.Ruta}/{x.Orden}/lineas", x.Jefe,
            new { lineaId = EscenarioTaller.NuevoId(), tipo, conceptoId = concepto, cantidad, precioConvenido = convenido, descuentoManual = descuento, hallazgoId = hallazgo, version = await VersionAsync(x) },
            EscenarioTaller.NuevoId());

    private static async Task<RespuestaHttp> EditarAsync(Marco x, string lineaId, string concepto, decimal convenido) =>
        await x.E.ConClaveAsync(
            HttpMethod.Put, $"{EscenarioTaller.Ruta}/{x.Orden}/lineas/{lineaId}", x.Jefe,
            new { tipo = "manoObra", conceptoId = concepto, cantidad = 1m, precioConvenido = convenido, version = await VersionAsync(x) }, EscenarioTaller.NuevoId());

    private static async Task<RespuestaHttp> EnviarAsync(Marco x, int version, decimal total, string? token = null, string? autorizacion = null, string? clave = null, int? ordenVersion = null) =>
        await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Presupuestos(x.Orden)}/{version}/enviar", token ?? x.Jefe,
            new { totalEsperado = total, observaciones = "Incluye revisión", autorizacionId = autorizacion, version = ordenVersion ?? await VersionAsync(x) }, clave ?? EscenarioTaller.NuevoId());

    private static async Task<decimal> TotalAsync(Marco x, int version)
    {
        var r = await x.E.ObtenerAsync($"{Presupuestos(x.Orden)}/{version}", x.Jefe);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return r.Cuerpo.GetProperty("total").GetDecimal();
    }

    private static async Task<string> AprobarAsync(Marco x, RespuestaHttp pide, string accion, decimal valor)
    {
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        Assert.Equal(accion, pide.Propiedad("accion"));
        Assert.Equal(valor, pide.Cuerpo.GetProperty("valorSolicitado").GetDecimal());
        var solicitud = pide.Propiedad("solicitudId")!;
        var aprobada = await x.E.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", x.Gerente, new { motivo = "Cliente frecuente" });
        Assert.True(aprobada.Estado == HttpStatusCode.OK, aprobada.Texto);
        return solicitud;
    }

    private static async Task<string> ServicioConMinimoAsync(Marco x, string codigo, decimal precio, decimal minimo)
    {
        var alta = await x.E.PublicarAsync(
            "/api/v1/cat/conceptos", x.T.Admin,
            new { tipo = "servicio", codigo, nombre = "Servicio " + codigo, unidadMedidaId = x.T.Unidad, impuestoIds = new[] { x.T.Iva }, servicio = new { precioMinimo = minimo, duracionEstimada = 60 } });
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        var id = alta.Propiedad("id")!;
        var p = await x.E.PrecioAsync(x.T.Admin, id, x.T.Lista, precio);
        Assert.True(p.Estado == HttpStatusCode.Created, p.Texto);
        return id;
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_TAL_15_CP_TAL_56_mano_de_obra_bajo_el_minimo_pide_autorizacion_ligada_a_la_huella_y_la_version_nueva_reemplaza_a_la_enviada()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var servicio = await ServicioConMinimoAsync(x, "TAL-MO-MIN", 500m, 400m);
        Assert.Equal(HttpStatusCode.Created, (await CrearAsync(x)).Estado);
        var linea = await LineaAsync(x, "manoObra", servicio, 1m, convenido: 450m);
        Assert.True(linea.Estado == HttpStatusCode.Created, linea.Texto);
        var lineaId = linea.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;

        // A 450 (sobre el mínimo) se envía sin autorización; la orden pasa de recibida a presupuestada (fila 4) y la vigencia cuenta hoy como primer día.
        var v1 = await EnviarAsync(x, 1, await TotalAsync(x, 1));
        Assert.True(v1.Estado == HttpStatusCode.OK, v1.Texto);
        Assert.Equal("enviado", v1.Propiedad("estado"));
        Assert.Equal("2026-12-14", v1.Propiedad("vigenteHasta"));
        Assert.Equal(64, v1.Propiedad("huella")!.Length);
        Assert.Equal(0, v1.Cuerpo.GetProperty("lineas")[0].GetProperty("autorizacionesInternas").GetArrayLength());
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'presupuesto_enviado' AND estado_anterior = 'recibida' AND estado_nuevo = 'presupuestada'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.orden.presupuestada'"));
        Assert.Equal(1, await e.ContarAsync("tal_presupuesto_linea"));
        Assert.Equal(1, await e.ContarAsync("tal_presupuesto_linea_impuesto"));

        // Versión 2 desde «presupuestada»: copia la línea y la 1 pasa a «reemplazado» en ese momento (CP-TAL-56).
        var v2 = await CrearAsync(x);
        Assert.True(v2.Estado == HttpStatusCode.Created, v2.Texto);
        Assert.Equal(2, v2.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(lineaId, v2.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString());
        Assert.Equal(1, await e.ContarAsync("tal_presupuesto", "version_numero = 1 AND estado = 'reemplazado'"));
        var reemplazada = await e.ObtenerAsync($"{Presupuestos(x.Orden)}/1", x.Jefe);
        Assert.Equal("reemplazado", reemplazada.Propiedad("estado"));
        Assert.Equal(450m, reemplazada.Cuerpo.GetProperty("lineas")[0].GetProperty("precioAplicado").GetDecimal());

        // A 350 pide la autorización con el 12.5 % por debajo; aprobada, se envía y la copia la guarda.
        Assert.Equal(HttpStatusCode.OK, (await EditarAsync(x, lineaId, servicio, 350m)).Estado);
        var pide = await EnviarAsync(x, 2, await TotalAsync(x, 2));
        var solicitud = await AprobarAsync(x, pide, "tal.mano_obra.precio_bajo_minimo.autorizar", 12.5m);
        Assert.Equal(0, await e.ContarAsync("tal_presupuesto", "estado = 'enviado'")); // el 428 no deja nada
        var enviado2 = await EnviarAsync(x, 2, await TotalAsync(x, 2), autorizacion: solicitud);
        Assert.True(enviado2.Estado == HttpStatusCode.OK, enviado2.Texto);
        var interna = enviado2.Cuerpo.GetProperty("lineas")[0].GetProperty("autorizacionesInternas")[0];
        Assert.Equal("tal.mano_obra.precio_bajo_minimo.autorizar", interna.GetProperty("accion").GetString());
        Assert.Equal(solicitud, interna.GetProperty("autorizacionId").GetString());
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'presupuesto_enviado' AND estado_nuevo IS NULL")); // reenviar en presupuestada no cambia el estado

        // Versión 3 a 340: la autorización de la 2 no la ampara (otra huella) y pide otra; a 400 (igual al mínimo) no pide nada.
        Assert.Equal(HttpStatusCode.Created, (await CrearAsync(x)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await EditarAsync(x, lineaId, servicio, 340m)).Estado);
        var otraVez = await EnviarAsync(x, 3, await TotalAsync(x, 3));
        Assert.Equal(HttpStatusCode.PreconditionRequired, otraVez.Estado);
        Assert.Equal(15m, otraVez.Cuerpo.GetProperty("valorSolicitado").GetDecimal());
        var reusada = await EnviarAsync(x, 3, await TotalAsync(x, 3), autorizacion: solicitud);
        Assert.Equal((HttpStatusCode)422, reusada.Estado);
        Assert.Equal("core.autorizacion.no_valida", reusada.Codigo);
        Assert.Equal(HttpStatusCode.OK, (await EditarAsync(x, lineaId, servicio, 400m)).Estado);
        var enMinimo = await EnviarAsync(x, 3, await TotalAsync(x, 3));
        Assert.True(enMinimo.Estado == HttpStatusCode.OK, enMinimo.Texto);
        Assert.Equal(3, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.orden.presupuestada'"));
        Assert.Equal(1, await e.ContarAsync("tal_presupuesto_linea_autorizacion"));

        var lista = await e.ObtenerAsync(Presupuestos(x.Orden), x.Jefe);
        Assert.True(lista.Estado == HttpStatusCode.OK, lista.Texto);
        Assert.Equal(["enviado", "reemplazado", "reemplazado"], lista.Cuerpo.GetProperty("elementos").EnumerateArray().Select(p => p.GetProperty("estado").GetString()));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_TAL_15_la_mano_de_obra_bajo_el_minimo_no_se_aprueba_sin_motivo_y_el_motivo_queda_guardado()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var servicio = await ServicioConMinimoAsync(x, "TAL-MO-MOT", 500m, 400m);
        Assert.Equal(HttpStatusCode.Created, (await CrearAsync(x)).Estado);
        Assert.Equal(HttpStatusCode.Created, (await LineaAsync(x, "manoObra", servicio, 1m, convenido: 350m)).Estado);
        var total = await TotalAsync(x, 1);

        var pide = await EnviarAsync(x, 1, total);
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        Assert.True(pide.Cuerpo.GetProperty("motivoRequerido").GetBoolean(), pide.Texto);
        Assert.Equal(12.5m, pide.Cuerpo.GetProperty("valorSolicitado").GetDecimal());
        var solicitud = pide.Propiedad("solicitudId")!;

        // Sin motivo o en blanco: 422, la solicitud sigue pendiente y el presupuesto no se envía.
        foreach (var cuerpo in new object[] { new { }, new { motivo = string.Empty }, new { motivo = "   " } })
        {
            var sinMotivo = await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", x.Gerente, cuerpo);
            Assert.Equal(((HttpStatusCode)422, "core.autorizacion.motivo_requerido"), (sinMotivo.Estado, sinMotivo.Codigo));
        }

        Assert.Equal(1, await e.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{solicitud}') AND estado = 'pendiente' AND motivo IS NULL"));
        Assert.Equal(1, await e.ContarAsync("tal_presupuesto", "estado = 'borrador'"));
        Assert.Equal(0, await e.ContarAsync("tal_presupuesto", "estado = 'enviado'"));

        var aprobada = await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", x.Gerente, new { motivo = "Precio pactado con el cliente" });
        Assert.True(aprobada.Estado == HttpStatusCode.OK, aprobada.Texto);
        var enviado = await EnviarAsync(x, 1, total, autorizacion: solicitud);
        Assert.True(enviado.Estado == HttpStatusCode.OK, enviado.Texto);
        Assert.Equal("enviado", enviado.Propiedad("estado"));
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{solicitud}') AND motivo = 'Precio pactado con el cliente'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_002_enviar_valida_aceptacion_lineas_vigencia_total_y_excepcion_de_VEN_y_no_deja_nada_al_fallar()
    {
        var x = await MarcoAsync(vigencia: false, aceptacion: false);
        using var e = x.E;
        var producto = await e.ProductoAsync(x.T, "TAL-REF-ENV", 2417.63m, existencia: 3m);
        Assert.Equal(HttpStatusCode.Created, (await CrearAsync(x)).Estado);
        var sinLineas = await EnviarAsync(x, 1, 0m);
        Assert.Equal("tal.recepcion.sin_aceptacion", sinLineas.Codigo); // primero, la aceptación de la recepción (filas 2 y 3)
        var motivo = await e.PublicarAsync($"{EscenarioTaller.Ruta}/{x.Orden}/recepcion/aceptacion", x.M.Asesor, new { sinAceptacionMotivo = "Lo dejó el chofer", version = await VersionAsync(x) });
        Assert.True(motivo.Estado == HttpStatusCode.OK, motivo.Texto);
        var vacio = await EnviarAsync(x, 1, 0m);
        Assert.Equal(((HttpStatusCode)422, "tal.presupuesto.sin_lineas"), (vacio.Estado, vacio.Codigo));

        Assert.Equal(HttpStatusCode.Created, (await LineaAsync(x, "refaccion", producto, 1m, descuento: 10m)).Estado);
        var total = await TotalAsync(x, 1);
        Assert.Equal("tal.presupuesto.vigencia_no_configurada", (await EnviarAsync(x, 1, total)).Codigo);
        await e.ParametroAsync(x.T.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");

        // Total que no se vio: 422 con el cálculo nuevo; nada cambia.
        var desactualizado = await EnviarAsync(x, 1, total + 0.01m);
        Assert.Equal(((HttpStatusCode)422, "tal.presupuesto.desactualizado"), (desactualizado.Estado, desactualizado.Codigo));
        Assert.Equal(total, desactualizado.Cuerpo.GetProperty("calculo").GetProperty("total").GetDecimal());
        Assert.Equal(0, await e.ContarAsync("tal_presupuesto_linea"));
        Assert.Equal(1, await e.ContarAsync("tal_orden", "estado = 'recibida'"));

        // Descuento a mano sobre el límite del jefe (0): la excepción de VEN pide ven.descuento.autorizar con documento tal.presupuesto (DEC-137).
        var pide = await EnviarAsync(x, 1, total);
        var solicitud = await AprobarAsync(x, pide, "ven.descuento.autorizar", 10m);
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", "documento_tipo = 'tal.presupuesto'"));

        // Dos envíos a la vez con la misma versión de la orden: uno gana, el otro 409; la misma clave repite la misma respuesta.
        var version = await VersionAsync(x);
        var clave = EscenarioTaller.NuevoId();
        var dos = await Task.WhenAll(EnviarAsync(x, 1, total, autorizacion: solicitud, clave: clave, ordenVersion: version), EnviarAsync(x, 1, total, autorizacion: solicitud, ordenVersion: version));
        var ganador = Assert.Single(dos, r => r.Estado == HttpStatusCode.OK);
        Assert.Single(dos, r => r.Estado == HttpStatusCode.Conflict);
        var repetida = await EnviarAsync(x, 1, total, autorizacion: solicitud, clave: clave, ordenVersion: version);
        if (dos[0].Estado == HttpStatusCode.OK)
        {
            Assert.Equal(ganador.Texto, repetida.Texto); // la misma clave repite la misma respuesta
        }
        else
        {
            Assert.Equal(dos[0].Codigo, repetida.Codigo); // ganó la otra clave: la repetida no envía otra vez
        }
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.orden.presupuestada'"));
        Assert.Equal(1, await e.ContarAsync("tal_presupuesto_linea_autorizacion", "accion = 'ven.descuento.autorizar'"));

        // Enviar no reserva ni mueve inventario (la reserva es al autorizar, OC-11).
        Assert.Equal(0, await e.ContarAsync("inv_reserva"));
        var otra = await EnviarAsync(x, 1, total);
        Assert.Equal((HttpStatusCode.Conflict, "tal.presupuesto.estado_no_valido"), (otra.Estado, otra.Codigo));
        var nadie = await e.ConClaveAsync(HttpMethod.Post, $"{Presupuestos(EscenarioTaller.NuevoId())}/1/enviar", x.Jefe, new { totalEsperado = total, version = 1 }, EscenarioTaller.NuevoId());
        Assert.Equal(HttpStatusCode.NotFound, nadie.Estado);
        var lector = await e.ConClaveAsync(HttpMethod.Post, $"{Presupuestos(x.Orden)}/1/enviar", x.M.Lector, new { totalEsperado = total, version = 1 }, EscenarioTaller.NuevoId());
        Assert.Equal(HttpStatusCode.Forbidden, lector.Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_002_6_1_IT_540_la_linea_devuelve_el_descuento_manual_aunque_gane_el_del_cliente_en_borrador_copia_y_descartado()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var producto = await e.ProductoAsync(x.T, "TAL-REF-540", 2417.63m, existencia: 3m);
        var servicio = await e.ProductoAsync(x.T, "TAL-MO-540", 813.29m, tipo: "servicio");
        var condiciones = await e.ReemplazarAsync($"/api/v1/ter/terceros/{x.M.Cliente}/condiciones", x.T.Admin, new { cliente = new { descuentoPorcentaje = 5m, version = 0 }, motivo = "Acuerdo de prueba" });
        Assert.True(condiciones.Estado == HttpStatusCode.OK, condiciones.Texto);
        Assert.Equal(HttpStatusCode.Created, (await CrearAsync(x)).Estado);

        // Borrador: se aplica el 5 % del cliente y el 3 % capturado sigue en la línea; sin descuento a mano, la propiedad no viaja.
        Assert.Equal(HttpStatusCode.Created, (await LineaAsync(x, "refaccion", producto, 1m, descuento: 3m)).Estado);
        var agregada = await LineaAsync(x, "manoObra", servicio, 1m);
        Assert.True(agregada.Estado == HttpStatusCode.Created, agregada.Texto);

        void ConDescuentoManual(RespuestaHttp r, string estado)
        {
            Assert.True(r.Estado == HttpStatusCode.OK || r.Estado == HttpStatusCode.Created, r.Texto);
            Assert.Equal(estado, r.Propiedad("estado"));
            var lineas = r.Cuerpo.GetProperty("lineas");
            Assert.Equal(5m, lineas[0].GetProperty("descuento").GetProperty("porcentaje").GetDecimal());
            Assert.NotEqual("manual", lineas[0].GetProperty("descuento").GetProperty("tipo").GetString());
            Assert.Equal(3m, lineas[0].GetProperty("descuentoManual").GetDecimal());
            Assert.False(lineas[1].TryGetProperty("descuentoManual", out _), r.Texto);
        }

        ConDescuentoManual(agregada, "borrador");
        ConDescuentoManual(await e.ObtenerAsync($"{Presupuestos(x.Orden)}/1", x.Jefe), "borrador");

        // Sin tal.importe.consultar tampoco viaja el descuento manual.
        var sinImportes = await e.UsuarioConLimitesAsync("asesor-sin-importes", [.. EscenarioTaller.PermisosDelAsesor, "tal.presupuesto.elaborar", "ven.descuento.manual"]);
        var oculta = await e.ConClaveAsync(
            HttpMethod.Post, $"{EscenarioTaller.Ruta}/{x.Orden}/lineas", sinImportes,
            new { lineaId = EscenarioTaller.NuevoId(), tipo = "refaccion", conceptoId = producto, cantidad = 1m, descuentoManual = 2m, version = await VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(oculta.Estado == HttpStatusCode.Created, oculta.Texto);
        Assert.Equal(3, oculta.Cuerpo.GetProperty("lineas").GetArrayLength());
        Assert.DoesNotContain("\"descuentoManual\"", oculta.Texto, StringComparison.Ordinal);

        // Versión enviada: sale de la copia.
        var enviado = await EnviarAsync(x, 1, await TotalAsync(x, 1));
        ConDescuentoManual(enviado, "enviado");
        ConDescuentoManual(await e.ObtenerAsync($"{Presupuestos(x.Orden)}/1", x.Jefe), "enviado");

        // Borrador descartado: no tiene copia y sale de lo guardado en las líneas.
        var segunda = await CrearAsync(x);
        ConDescuentoManual(segunda, "borrador");
        var descartado = await e.ConClaveAsync(
            HttpMethod.Post, $"{Presupuestos(x.Orden)}/2/descartar", x.Jefe, new { motivo = "Se capturó mal", version = await VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(descartado.Estado == HttpStatusCode.OK, descartado.Texto);
        ConDescuentoManual(await e.ObtenerAsync($"{Presupuestos(x.Orden)}/2", x.Jefe), "descartado");
    }

    [Fact(Timeout = 300_000)]
    public async Task L42_sin_tal_importe_consultar_no_viaja_ningun_importe_al_enviar_al_descartar_ni_en_el_desactualizado()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var producto = await e.ProductoAsync(x.T, "TAL-REF-L42", 2417.63m, existencia: 2m);
        var servicio = await e.ProductoAsync(x.T, "TAL-MO-L42", 813.29m, tipo: "servicio");
        var sinImportes = await e.UsuarioConLimitesAsync("asesor-sin-importes", [.. EscenarioTaller.PermisosDelAsesor, "tal.presupuesto.elaborar"]);
        Assert.Equal(HttpStatusCode.Created, (await CrearAsync(x)).Estado);
        Assert.Equal(HttpStatusCode.Created, (await LineaAsync(x, "refaccion", producto, 1m)).Estado);
        Assert.Equal(HttpStatusCode.Created, (await LineaAsync(x, "manoObra", servicio, 1m, convenido: 357.89m)).Estado);
        var completo = await e.ObtenerAsync($"{Presupuestos(x.Orden)}/1", x.Jefe);
        var total = completo.Cuerpo.GetProperty("total").GetDecimal();
        var valores = new List<string> { "2417.63", "357.89", total.ToString(CultureInfo.InvariantCulture) };
        foreach (var campo in new[] { "subtotal", "impuestos", "descuentoTotal" })
        {
            valores.Add(completo.Cuerpo.GetProperty(campo).GetDecimal().ToString(CultureInfo.InvariantCulture));
        }

        foreach (var l in completo.Cuerpo.GetProperty("lineas").EnumerateArray())
        {
            valores.Add(l.GetProperty("importe").GetDecimal().ToString(CultureInfo.InvariantCulture));
            valores.AddRange(l.GetProperty("impuestos").EnumerateArray().Select(i => i.GetProperty("monto").GetDecimal().ToString(CultureInfo.InvariantCulture)));
        }

        void SinImportes(RespuestaHttp r)
        {
            foreach (var campo in new[] { "precioLista", "precioConvenido", "precioAplicado", "descuento", "descuentoTotal", "impuestos", "importe", "subtotal", "total", "monto", "tasa" })
            {
                Assert.DoesNotContain($"\"{campo}\"", r.Texto, StringComparison.Ordinal);
            }

            foreach (var valor in valores.Where(v => v.Contains('.', StringComparison.Ordinal) && decimal.Parse(v, CultureInfo.InvariantCulture) != 0m))
            {
                Assert.DoesNotContain(valor, r.Texto, StringComparison.Ordinal);
            }
        }

        var desactualizado = await EnviarAsync(x, 1, total + 1.37m, token: sinImportes);
        Assert.Equal("tal.presupuesto.desactualizado", desactualizado.Codigo);
        SinImportes(desactualizado);
        var enviado = await EnviarAsync(x, 1, total, token: sinImportes);
        Assert.True(enviado.Estado == HttpStatusCode.OK, enviado.Texto);
        SinImportes(enviado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"{Presupuestos(x.Orden)}/1", sinImportes)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"{Presupuestos(x.Orden)}/1/pdf", sinImportes)).Estado);

        var creado = await e.ConClaveAsync(HttpMethod.Post, Presupuestos(x.Orden), sinImportes, new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = false, version = await VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(creado.Estado == HttpStatusCode.Created, creado.Texto);
        SinImportes(creado);
        var descartado = await e.ConClaveAsync(HttpMethod.Post, $"{Presupuestos(x.Orden)}/2/descartar", sinImportes, new { motivo = "El cliente lo pensará", version = await VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(descartado.Estado == HttpStatusCode.OK, descartado.Texto);
        SinImportes(descartado);

        // El 428 tampoco: mano de obra a 350 con mínimo 400. La solicitud va reservada, sin valor, límite ni detalles.
        var conMinimo = await ServicioConMinimoAsync(x, "TAL-MO-L428", 500m, 400m);
        Assert.Equal(HttpStatusCode.Created, (await CrearAsync(x)).Estado);
        Assert.Equal(HttpStatusCode.Created, (await LineaAsync(x, "manoObra", conMinimo, 1m, convenido: 350m)).Estado);
        var pide = await EnviarAsync(x, 3, await TotalAsync(x, 3), token: sinImportes);
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        Assert.Equal("tal.mano_obra.precio_bajo_minimo.autorizar", pide.Propiedad("accion"));
        Assert.True(pide.Cuerpo.GetProperty("reservada").GetBoolean(), pide.Texto);
        SinImportes(pide);
        foreach (var texto in new[] { "\"valorSolicitado\"", "\"limiteUsuario\"", "\"detalles\"", "350.00", "400.00", "12.5" })
        {
            Assert.DoesNotContain(texto, pide.Texto, StringComparison.Ordinal);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_002_descartar_consultar_imprimir_la_copia_y_volver_a_presupuestar_una_orden_rechazada()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var producto = await e.ProductoAsync(x.T, "TAL-REF-COPIA", 1234.57m, existencia: 2m);
        Assert.Equal(HttpStatusCode.Created, (await CrearAsync(x)).Estado);
        Assert.Equal(HttpStatusCode.Created, (await LineaAsync(x, "refaccion", producto, 2m)).Estado);
        var enviado = await EnviarAsync(x, 1, await TotalAsync(x, 1));
        Assert.True(enviado.Estado == HttpStatusCode.OK, enviado.Texto);

        // El principal enviado no se descarta; sin motivo, 422.
        var principal = await e.ConClaveAsync(HttpMethod.Post, $"{Presupuestos(x.Orden)}/1/descartar", x.Jefe, new { motivo = "No", version = await VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.Equal((HttpStatusCode.Conflict, "tal.presupuesto.estado_no_valido"), (principal.Estado, principal.Codigo));

        // La consulta y el PDF salen de la copia enviada, con su huella.
        var copia = await e.ObtenerAsync($"{Presupuestos(x.Orden)}/1", x.Jefe);
        Assert.Equal(1234.57m, copia.Cuerpo.GetProperty("lineas")[0].GetProperty("precioLista").GetDecimal());
        Assert.Equal(enviado.Propiedad("huella"), copia.Propiedad("huella"));
        var pdf = await e.ObtenerAsync($"{Presupuestos(x.Orden)}/1/pdf", x.Jefe);
        Assert.True(pdf.Estado == HttpStatusCode.OK, pdf.Texto);
        Assert.StartsWith("%PDF", pdf.Texto, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"{Presupuestos(x.Orden)}/9", x.Jefe)).Estado);

        // Un hallazgo citado por una línea enviada ya no se edita (409 tal.hallazgo.ya_presupuestado).
        var hallazgo = EscenarioTaller.NuevoId();
        var alta = await e.ConClaveAsync(HttpMethod.Post, $"{EscenarioTaller.Ruta}/{x.Orden}/hallazgos", x.Jefe, new { hallazgoId = hallazgo, descripcion = "Fuga ficticia", gravedad = "media", clase = "necesario" }, EscenarioTaller.NuevoId());
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        Assert.Equal(HttpStatusCode.Created, (await CrearAsync(x)).Estado);
        var servicio = await e.ProductoAsync(x.T, "TAL-MO-COPIA", 251.37m, tipo: "servicio");
        Assert.Equal(HttpStatusCode.Created, (await LineaAsync(x, "manoObra", servicio, 1m, hallazgo: hallazgo)).Estado);

        // El borrador 2 se descarta: sus líneas (también la copiada) quedan canceladas y publica tal.presupuesto.descartado; descartarlo otra vez, 409.
        var descartado = await e.ConClaveAsync(HttpMethod.Post, $"{Presupuestos(x.Orden)}/2/descartar", x.Jefe, new { motivo = "El cliente lo pensará", version = await VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(descartado.Estado == HttpStatusCode.OK, descartado.Texto);
        Assert.Equal("descartado", descartado.Propiedad("estado"));
        Assert.Equal(2, await e.ContarAsync("tal_orden_linea", "estado = 'cancelada' AND motivo_cancelacion = 'Presupuesto descartado'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.presupuesto.descartado'"));
        var otraVez = await e.ConClaveAsync(HttpMethod.Post, $"{Presupuestos(x.Orden)}/2/descartar", x.Jefe, new { motivo = "Otra vez", version = await VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.Equal((HttpStatusCode.Conflict, "tal.presupuesto.estado_no_valido"), (otraVez.Estado, otraVez.Codigo));

        // Versión 3 con la línea del hallazgo, enviada: el hallazgo ya no se edita.
        Assert.Equal(HttpStatusCode.Created, (await CrearAsync(x)).Estado);
        Assert.Equal(HttpStatusCode.Created, (await LineaAsync(x, "manoObra", servicio, 1m, hallazgo: hallazgo)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(x, 3, await TotalAsync(x, 3))).Estado);
        var editar = await e.ConClaveAsync(
            HttpMethod.Put, $"{EscenarioTaller.Ruta}/{x.Orden}/hallazgos/{hallazgo}", x.Jefe, new { hallazgoId = hallazgo, descripcion = "Otra", gravedad = "alta", clase = "necesario", version = await VersionAsync(x) },
            EscenarioTaller.NuevoId());
        Assert.Equal((HttpStatusCode.Conflict, "tal.hallazgo.ya_presupuestado"), (editar.Estado, editar.Codigo));

        // C2 (fila 7): con la orden rechazada (lo escribe OC-11; aquí se simula), la versión nueva trae las líneas rechazadas como propuestas y al enviarse vuelve a «presupuestada».
        await e.EjecutarAsync(
            "UPDATE tal_presupuesto SET estado = 'rechazado' WHERE version_numero = 3; UPDATE tal_orden_linea SET estado = 'rechazada' WHERE estado = 'propuesta'; "
            + "UPDATE tal_orden SET estado = 'rechazada';");
        var v4 = await CrearAsync(x);
        Assert.True(v4.Estado == HttpStatusCode.Created, v4.Texto);
        Assert.Equal(1, v4.Cuerpo.GetProperty("lineas").GetArrayLength());
        Assert.Equal("propuesta", v4.Cuerpo.GetProperty("lineas")[0].GetProperty("estado").GetString());
        var v4Enviado = await EnviarAsync(x, 4, await TotalAsync(x, 4));
        Assert.True(v4Enviado.Estado == HttpStatusCode.OK, v4Enviado.Texto);
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'presupuesto_enviado' AND estado_anterior = 'rechazada' AND estado_nuevo = 'presupuestada'"));
    }
}
