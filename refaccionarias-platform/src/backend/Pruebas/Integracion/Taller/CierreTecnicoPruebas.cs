using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Ventas.Contratos;
using Xunit;
using Actividades = Plataforma.Pruebas.Integracion.Taller.ActividadesYTerminarTrabajoPruebas;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-538 (OC-18; SPEC-TAL-004 §6.1 puntos 2, 3, 5, 6 y 13; AC-TAL-11, AC-TAL-12; BR-TAL-010, BR-TAL-011, BR-TAL-012, BR-TAL-021): condiciones de cierre y cierre técnico principal, por HTTP,
/// con el documento comprobado en VEN y los movimientos en INV. Literales del contrato escritos aquí (L4); datos ficticios.
/// </summary>
public sealed partial class CierreTecnicoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Cierre(Actividades.Marco X, string Revisor, string Gerente, FallaDeTaller Falla, string ManoObra, string Refaccion, string ConceptoR);

    private static string Orden(Actividades.Marco x) => Actividades.Orden(x);

    /// <summary>
    /// Orden con 1 × servicio (500.00) y <paramref name="cantidadR"/> × refacción R (250.00, existencia 5, costo 100.00): se entregan <paramref name="entregar"/>, se devuelve
    /// <paramref name="devolver"/> sin reponer, se trabaja la mano de obra y se termina el trabajo; con <paramref name="calidad"/>, otra persona da «pasa». Sin <paramref name="trabajar"/> se detiene antes de iniciar el trabajo (para cancelar).
    /// </summary>
    private async Task<Cierre> EnCalidadAsync(decimal cantidadR = 2m, decimal entregar = 2m, decimal devolver = 1m, bool calidad = true, Func<Cierre, Task>? antesDeTrabajar = null, bool trabajar = true)
    {
        var falla = new FallaDeTaller();
        var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, falla);
        var t = await e.TiendaAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe", [.. Actividades.PermisosDelJefe, "tal.refaccion.devolver", "tal.orden.cerrar", "tal.orden.cancelar"]);
        var revisor = await e.UsuarioConLimitesAsync("revisor", ["tal.orden.consultar", "tal.orden.consultar_todas", "tal.calidad.liberar"]);
        var gerente = await e.UsuarioConLimitesAsync("gerente", ["tal.consumo_no_cobrado.autorizar"]);
        var (mecanico, _) = await e.CrearUsuarioConRolAsync("mecanico", Actividades.PermisosDelMecanico);
        var (otro, _) = await e.CrearUsuarioConRolAsync("mecanico2", Actividades.PermisosDelMecanico);
        var tecnico = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = mecanico.Id, especialidades = "Motor" });
        var tecnico2 = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = otro.Id, especialidades = "Frenos" });
        var bahia = await e.PublicarAsync("/api/v1/tal/bahias", m.Asesor, new { codigo = "B9", nombre = "Bahía B9" });
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var x = new Actividades.Marco(e, t, m, jefe, orden, tecnico.Propiedad("id")!, await e.TokenDeAsync("mecanico"), tecnico2.Propiedad("id")!, await e.TokenDeAsync("mecanico2"), bahia.Propiedad("id")!);
        await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        await Actividades.AceptarAsync(x, orden);
        var s = await e.ProductoAsync(t, "TAL-CIE-S", 500m, tipo: "servicio");
        var r = await e.ProductoAsync(t, "TAL-CIE-R", 250m, existencia: 5m, costo: 100m);
        var a = await Actividades.AutorizadaAsync(x, null, ("manoObra", s, 1m), ("refaccion", r, cantidadR));
        var c = new Cierre(x, revisor, gerente, falla, a.Lineas[0], a.Lineas[1], r);
        var entrega = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/lineas/{c.Refaccion}/entregas", x.Jefe, new { entregaId = EscenarioTaller.NuevoId(), cantidad = entregar, tecnicoId = x.TecnicoId }, EscenarioTaller.NuevoId());
        Assert.True(entrega.Estado == HttpStatusCode.Created, entrega.Texto);
        if (antesDeTrabajar is not null)
        {
            await antesDeTrabajar(c);
        }

        if (devolver > 0m)
        {
            var devuelta = await x.E.ConClaveAsync(
                HttpMethod.Post, $"{Orden(x)}/lineas/{c.Refaccion}/devoluciones", x.Jefe,
                new { devolucionId = EscenarioTaller.NuevoId(), entregaOriginalId = entrega.Propiedad("entregaId"), cantidad = devolver, motivo = "sobrante", condicion = "vendible", reponer = false, tecnicoId = x.TecnicoId },
                EscenarioTaller.NuevoId());
            Assert.True(devuelta.Estado == HttpStatusCode.Created, devuelta.Texto);
        }

        if (!trabajar)
        {
            return c;
        }

        var actividad = Actividades.Id(await Actividades.CrearActividadAsync(x, x.TecnicoId, c.ManoObra));
        Assert.True((await Actividades.AccionAsync(x, actividad, "iniciar")).Estado == HttpStatusCode.OK);
        Assert.True((await Actividades.AccionAsync(x, actividad, "terminar", new { lineaRealizada = true })).Estado == HttpStatusCode.OK);
        var listo = await x.E.ConClaveAsync(HttpMethod.Post, $"{Orden(x)}/terminar-trabajo", x.Jefe, new { version = await Actividades.VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(listo.Estado == HttpStatusCode.OK, listo.Texto);
        if (calidad)
        {
            var pasa = await x.E.ConClaveAsync(
                HttpMethod.Post, $"{Orden(x)}/calidad", revisor,
                new { controlId = EscenarioTaller.NuevoId(), resultado = "pasa", observaciones = "Se probó en el patio", version = await Actividades.VersionAsync(x) }, EscenarioTaller.NuevoId());
            Assert.True(pasa.Estado == HttpStatusCode.Created, pasa.Texto);
        }

        return c;
    }

    private static Task<RespuestaHttp> CondicionesAsync(Cierre c, string? token = null) => c.X.E.ObtenerAsync($"{Orden(c.X)}/condiciones-cierre", token ?? c.X.Jefe);

    private static async Task<RespuestaHttp> CerrarAsync(
        Cierre c, decimal total, object[]? noCobrados = null, string? cierreId = null, string? autorizacion = null, int? version = null, string? clave = null, string? token = null) =>
        await c.X.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(c.X)}/cerrar", token ?? c.X.Jefe,
            new { cierreId = cierreId ?? EscenarioTaller.NuevoId(), consumosNoCobrados = noCobrados, totalEsperado = total, autorizacionId = autorizacion, version = version ?? await Actividades.VersionAsync(c.X) },
            clave ?? EscenarioTaller.NuevoId());

    private static string[] Fallan(RespuestaHttp r, string propiedad) =>
        [.. r.Cuerpo.GetProperty(propiedad).EnumerateArray().Where(c => !c.GetProperty("cumple").GetBoolean()).Select(c => c.GetProperty("condicion").GetString()!)];

    [Fact(Timeout = 300_000)]
    public async Task PI_TAL_01_pasos_13_y_14_AC_TAL_12_BR_TAL_010_cierra_con_un_documento_surtido_por_origen_sin_mover_inventario()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        var x = c.X;
        Assert.Contains("cerrar", (await e.ObtenerAsync(Orden(x), x.Jefe)).Cuerpo.GetProperty("acciones").EnumerateArray().Select(a => a.GetString()));

        // Condiciones: todas cumplen; R cobra lo consumido (1), no lo autorizado (2). El mecánico no ve importes.
        var condiciones = await CondicionesAsync(c);
        Assert.True(condiciones.Estado == HttpStatusCode.OK, condiciones.Texto);
        Assert.True(condiciones.Cuerpo.GetProperty("cumple").GetBoolean(), condiciones.Texto);
        Assert.Equal(7, condiciones.Cuerpo.GetProperty("condiciones").GetArrayLength());
        var lineaR = condiciones.Cuerpo.GetProperty("lineas").EnumerateArray().Single(l => l.GetProperty("lineaId").GetString() == c.Refaccion);
        Assert.Equal((2m, 1m, 1m, 0m, 250m), (lineaR.GetProperty("autorizada").GetDecimal(), lineaR.GetProperty("consumida").GetDecimal(), lineaR.GetProperty("aCobrar").GetDecimal(),
            lineaR.GetProperty("noCobrada").GetDecimal(), lineaR.GetProperty("importe").GetDecimal()));
        var total = condiciones.Cuerpo.GetProperty("documento").GetProperty("total").GetDecimal();
        Assert.Equal(750m, total);
        Assert.Equal(750m, condiciones.Cuerpo.GetProperty("porPagar").GetDecimal());
        var sinImportes = await CondicionesAsync(c, x.Mecanico);
        Assert.True(sinImportes.Estado == HttpStatusCode.OK, sinImportes.Texto);
        Assert.False(sinImportes.Cuerpo.TryGetProperty("documento", out _));
        Assert.DoesNotContain("importe", sinImportes.Texto, StringComparison.Ordinal);

        // Sin permiso, 403; el total que cambió, 422 sin efecto (nunca se ajusta solo); versión vieja, 409.
        Assert.Equal(HttpStatusCode.Forbidden, (await CerrarAsync(c, total, token: x.Mecanico)).Estado);
        var otroTotal = await CerrarAsync(c, total - 1m);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.calculo.desactualizado"), (otroTotal.Estado, otroTotal.Codigo));
        Assert.Equal("core.version_obsoleta", (await CerrarAsync(c, total, version: 1)).Codigo);
        Assert.Equal(0, await e.ContarAsync("ven_documento"));

        // Un cierreId que ya existe en otra sucursal: 409 sin decir de quién es (el identificador es único en la base).
        var ajeno = EscenarioTaller.NuevoId();
        await e.EjecutarAsync(
            "INSERT INTO tal_cierre (id, empresa_id, sucursal_id, orden_id, numero, clase, estado, total, cerro_id, momento, creado_en) "
            + $"SELECT UUID_TO_BIN('{ajeno}'), o.empresa_id, UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}'), o.id, 99, 'principal', 'reemplazado', 0, (SELECT id FROM core_usuario LIMIT 1), "
            + $"UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM tal_orden o WHERE o.id = UUID_TO_BIN('{x.Orden}')");
        var deOtraSucursal = await CerrarAsync(c, total, cierreId: ajeno);
        Assert.Equal((HttpStatusCode.Conflict, "tal.cierre.ya_registrado"), (deOtraSucursal.Estado, deOtraSucursal.Codigo));
        Assert.False(deOtraSucursal.Texto.Contains(EscenarioDeSesion.OtraSucursalId.ToString(), StringComparison.OrdinalIgnoreCase));
        await e.EjecutarAsync($"DELETE FROM tal_cierre WHERE id = UUID_TO_BIN('{ajeno}')");

        // Cerrar: filas 14 y 16 en una transacción; un documento principal con R surtida por origen al costo de sus entregas netas; ningún movimiento nuevo.
        var movimientos = await e.ContarAsync("inv_movimiento");
        var cierreId = EscenarioTaller.NuevoId();
        var clave = EscenarioTaller.NuevoId();
        var version = await Actividades.VersionAsync(x);
        var cerrada = await CerrarAsync(c, total, cierreId: cierreId, version: version, clave: clave);
        Assert.True(cerrada.Estado == HttpStatusCode.OK, cerrada.Texto);
        Assert.Equal(("listaEntrega", cierreId, 750m, 750m), (cerrada.Propiedad("estado"), cerrada.Propiedad("cierreId"), cerrada.Cuerpo.GetProperty("documento").GetProperty("total").GetDecimal(),
            cerrada.Cuerpo.GetProperty("documento").GetProperty("saldoPorPagar").GetDecimal()));
        var documento = cerrada.Cuerpo.GetProperty("documento").GetProperty("id").GetString()!;
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{documento}') AND origen_tipo = 'tal.orden' AND origen_id = UUID_TO_BIN('{x.Orden}') AND clase = 'principal'"));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea", $"documento_id = UUID_TO_BIN('{documento}') AND origen_linea_id = UUID_TO_BIN('{c.Refaccion}') AND surtida_por_origen = 1 AND cantidad = 1 AND costo_unitario = 100"));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea", $"documento_id = UUID_TO_BIN('{documento}') AND origen_linea_id = UUID_TO_BIN('{c.ManoObra}') AND surtida_por_origen = 0"));
        Assert.Equal(movimientos, await e.ContarAsync("inv_movimiento"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", $"id = UUID_TO_BIN('{c.Refaccion}') AND cantidad_cobrada = 1"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", $"id = UUID_TO_BIN('{c.ManoObra}') AND cantidad_cobrada = 1"));
        Assert.Equal(1, await e.ContarAsync("tal_orden", $"estado = 'lista_entrega' AND documento_venta_id = UUID_TO_BIN('{documento}') AND terminada_en IS NOT NULL AND lista_entrega_en IS NOT NULL"));
        Assert.Equal(1, await e.ContarAsync("tal_cierre", $"id = UUID_TO_BIN('{cierreId}') AND numero = 1 AND estado = 'vigente' AND total = 750"));
        Assert.Equal(2, await e.ContarAsync("tal_cierre_linea"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'cerrar' AND estado_anterior = 'en_control_calidad' AND estado_nuevo = 'terminada'"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'lista_entrega' AND estado_anterior = 'terminada' AND estado_nuevo = 'lista_entrega'"));
        Assert.Equal(0, await e.ContarAsync("tal_asignacion", "hasta IS NULL"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.orden.terminada'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'tal_orden' AND accion = 'cerrar'"));

        // Repetir con la misma clave, con otra clave y el mismo cierreId, y con otro cierreId: el mismo documento, sin otro folio ni otro evento (AC-TAL-12).
        Assert.Equal(cierreId, (await CerrarAsync(c, total, cierreId: cierreId, version: version, clave: clave)).Propiedad("cierreId"));
        var otraClave = await CerrarAsync(c, total, cierreId: cierreId, version: version);
        Assert.Equal((HttpStatusCode.OK, documento), (otraClave.Estado, otraClave.Cuerpo.GetProperty("documento").GetProperty("id").GetString()));
        var otroCierre = await CerrarAsync(c, 1m, version: 1);
        Assert.Equal((HttpStatusCode.OK, cierreId), (otroCierre.Estado, otroCierre.Propiedad("cierreId")));
        Assert.Equal(1, await e.ContarAsync("ven_documento"));
        Assert.Equal(1, await e.ContarAsync("tal_cierre"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.orden.terminada'"));

        // Otra sucursal: la orden no existe.
        await e.EjecutarAsync($"UPDATE tal_orden SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE id = UUID_TO_BIN('{x.Orden}')");
        Assert.Equal(HttpStatusCode.NotFound, (await CondicionesAsync(c)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await CerrarAsync(c, total, version: 1)).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task PI_TAL_07_BR_TAL_021_lo_clasificado_antes_cuenta_sin_otra_autorizacion_y_la_cortesia_nueva_pide_428_a_otro()
    {
        string? clasificada = null;
        var c = await EnCalidadAsync(cantidadR: 3m, entregar: 3m, devolver: 0m, antesDeTrabajar: async c =>
        {
            // Antes de iniciar trabajo, 1 × R se clasifica como garantía (cierre_id nulo), con su autorización.
            var cuerpo = new { consumos = new[] { new { lineaId = c.Refaccion, cantidad = 1m, clasificacion = "garantia", motivo = "Pieza abierta" } }, version = await Actividades.VersionAsync(c.X) };
            var pide = await c.X.E.ConClaveAsync(HttpMethod.Post, $"{Orden(c.X)}/clasificar-consumo", c.X.Jefe, cuerpo, EscenarioTaller.NuevoId());
            Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
            clasificada = pide.Propiedad("solicitudId");
            Assert.True((await c.X.E.PublicarAsync($"/api/v1/core/autorizaciones/{clasificada}/aprobar", c.Gerente, new { motivo = "Revisado" })).Estado == HttpStatusCode.OK);
            var hecha = await c.X.E.ConClaveAsync(
                HttpMethod.Post, $"{Orden(c.X)}/clasificar-consumo", c.X.Jefe,
                new { consumos = cuerpo.consumos, autorizacionId = clasificada, version = await Actividades.VersionAsync(c.X) }, EscenarioTaller.NuevoId());
            Assert.True(hecha.Estado == HttpStatusCode.OK, hecha.Texto);
        });
        using var e = c.X.E;
        var x = c.X;

        // La consulta ya cuenta lo clasificado: consumida 3, no cobrada 1, a cobrar 2 (500 + 2 × 250).
        var condiciones = await CondicionesAsync(c);
        var lineaR = condiciones.Cuerpo.GetProperty("lineas").EnumerateArray().Single(l => l.GetProperty("lineaId").GetString() == c.Refaccion);
        Assert.Equal((3m, 1m, 2m), (lineaR.GetProperty("consumida").GetDecimal(), lineaR.GetProperty("noCobrada").GetDecimal(), lineaR.GetProperty("aCobrar").GetDecimal()));
        Assert.Equal(1000m, condiciones.Cuerpo.GetProperty("documento").GetProperty("total").GetDecimal());

        // No cobrado: solo refacciones de la orden y sin pasar de lo consumido menos lo clasificado.
        object NoCobrado(string linea, decimal cantidad, string clasificacion = "cortesia") => new { lineaId = linea, cantidad, clasificacion, motivo = "Cliente frecuente" };
        Assert.Equal("core.datos_invalidos", (await CerrarAsync(c, 750m, [NoCobrado(c.ManoObra, 1m)])).Codigo);
        var demas = await CerrarAsync(c, 500m, [NoCobrado(c.Refaccion, 3m)]);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-TAL-021"), (demas.Estado, demas.Codigo));

        // Cortesía de 1 × R: un solo 428 por el valor de lo nuevo (250), no de lo ya clasificado; quien pide no se autoriza.
        var cierreId = EscenarioTaller.NuevoId();
        var pide = await CerrarAsync(c, 750m, [NoCobrado(c.Refaccion, 1m)], cierreId);
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        Assert.Equal(("tal.consumo_no_cobrado.autorizar", 250m), (pide.Propiedad("accion"), pide.Cuerpo.GetProperty("valorSolicitado").GetDecimal()));
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.NotEqual(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", x.Jefe, new { motivo = "Yo mismo" })).Estado);
        Assert.Equal(0, await e.ContarAsync("tal_cierre"));
        Assert.True((await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", c.Gerente, new { motivo = "Cliente frecuente" })).Estado == HttpStatusCode.OK);
        var cerrada = await CerrarAsync(c, 750m, [NoCobrado(c.Refaccion, 1m)], cierreId, solicitud);
        Assert.True(cerrada.Estado == HttpStatusCode.OK, cerrada.Texto);

        // Cobrada + no cobrada = consumida (1 + 1 + 1 = 3); la fila nueva lleva el cierre, la previa sigue sin él.
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", $"id = UUID_TO_BIN('{c.Refaccion}') AND cantidad_consumida = 3 AND cantidad_cobrada = 1"));
        Assert.Equal(1, await e.ContarAsync("tal_consumo_no_cobrado", $"cierre_id = UUID_TO_BIN('{cierreId}') AND clasificacion = 'cortesia' AND cantidad = 1 AND autorizacion_id = UUID_TO_BIN('{solicitud}')"));
        Assert.Equal(1, await e.ContarAsync("tal_consumo_no_cobrado", $"cierre_id IS NULL AND autorizacion_id = UUID_TO_BIN('{clasificada}')"));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea", $"origen_linea_id = UUID_TO_BIN('{c.Refaccion}') AND cantidad = 1"));
        Assert.Equal(1, await e.ContarAsync("tal_cierre", $"autorizacion_id = UUID_TO_BIN('{solicitud}') AND total = 750"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_TAL_11_BR_TAL_011_las_condiciones_pendientes_salen_todas_juntas_y_el_cierre_no_cambia_nada()
    {
        var c = await EnCalidadAsync(calidad: false);
        using var e = c.X.E;
        await e.EjecutarAsync($"UPDATE tal_orden SET complementario_pendiente = 1 WHERE id = UUID_TO_BIN('{c.X.Orden}')");

        var condiciones = await CondicionesAsync(c);
        Assert.False(condiciones.Cuerpo.GetProperty("cumple").GetBoolean());
        Assert.Equal(["calidad-sin-aprobar", "complementario-pendiente"], Fallan(condiciones, "condiciones"));

        var cerrar = await CerrarAsync(c, 750m);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-TAL-011"), (cerrar.Estado, cerrar.Codigo));
        Assert.Equal(["calidad-sin-aprobar", "complementario-pendiente"], Fallan(cerrar, "detalle"));
        Assert.Equal(0, await e.ContarAsync("ven_documento") + await e.ContarAsync("tal_cierre"));
        Assert.Equal("en_control_calidad", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM tal_orden WHERE id = UUID_TO_BIN('{c.X.Orden}')"));

        // Fuera de su estado: 409.
        await e.EjecutarAsync($"UPDATE tal_orden SET estado = 'en_proceso', complementario_pendiente = 0 WHERE id = UUID_TO_BIN('{c.X.Orden}')");
        var enProceso = await CerrarAsync(c, 750m);
        Assert.Equal((HttpStatusCode.Conflict, "tal.orden.estado_no_admitido"), (enProceso.Estado, enProceso.Codigo));
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_004_6_1_punto_13_falla_inyectada_despues_de_VEN_revierte_el_documento_y_el_folio()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        c.Falla.EnBitacoraDeOrden = true;
        var fallida = await CerrarAsync(c, 750m);
        Assert.Equal(HttpStatusCode.InternalServerError, fallida.Estado);
        c.Falla.EnBitacoraDeOrden = false;
        Assert.Equal(0, await e.ContarAsync("ven_documento") + await e.ContarAsync("tal_cierre") + await e.ContarAsync("syn_bandeja_salida", "tipo LIKE 'ven.documento%'"));
        Assert.Equal("en_control_calidad", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM tal_orden WHERE id = UUID_TO_BIN('{c.X.Orden}')"));

        var cerrada = await CerrarAsync(c, 750m);
        Assert.True(cerrada.Estado == HttpStatusCode.OK, cerrada.Texto);
        Assert.Equal("S1V-000001", cerrada.Cuerpo.GetProperty("documento").GetProperty("folio").GetString());
    }

    /// <summary>Orden rechazada (fila 6) con 1 × servicio; con <paramref name="cargo"/>, el cobro del diagnóstico encendido (concepto de 350.00), que deja su línea autorizada.</summary>
    private async Task<(EscenarioDeSesion E, Tienda T, Actividades.Marco X, string Jefe)> RechazadaAsync(bool cargo = false)
    {
        var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, new FallaDeTaller());
        var t = await e.TiendaAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe", [.. Actividades.PermisosDelJefe, "tal.orden.cerrar"]);
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var x = new Actividades.Marco(e, t, m, jefe, orden, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
        await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        if (cargo)
        {
            var diagnostico = await e.ProductoAsync(t, "TAL-CIE-DIAG", 350m, tipo: "concepto");
            await e.ParametroAsync(t.Admin, "tal.diagnostico_cobrar_al_rechazar", "empresa", true);
            await e.ParametroAsync(t.Admin, "tal.concepto_diagnostico", "empresa", diagnostico);
        }

        await Actividades.AceptarAsync(x, orden);
        var s = await e.ProductoAsync(t, "TAL-CIE-RS", 500m, tipo: "servicio");
        var crear = await e.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/presupuestos", jefe, new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = false, version = await Actividades.VersionAsync(x) }, EscenarioTaller.NuevoId());
        var numero = crear.Cuerpo.GetProperty("version").GetInt32();
        Assert.True((await e.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/lineas", jefe, new { lineaId = EscenarioTaller.NuevoId(), tipo = "manoObra", conceptoId = s, cantidad = 1m, version = await Actividades.VersionAsync(x) },
            EscenarioTaller.NuevoId())).Estado == HttpStatusCode.Created);
        var total = (await e.ObtenerAsync($"{Orden(x)}/presupuestos/{numero}", jefe)).Cuerpo.GetProperty("total").GetDecimal();
        var enviado = await e.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/presupuestos/{numero}/enviar", jefe, new { totalEsperado = total, version = await Actividades.VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(enviado.Estado == HttpStatusCode.OK, enviado.Texto);
        string[] ids = [.. enviado.Cuerpo.GetProperty("lineas").EnumerateArray().Select(l => l.GetProperty("id").GetString()!)];
        var rechazo = await Actividades.DecidirAsync(x, null, numero, enviado.Propiedad("huella")!, "rechazo", [], ids);
        Assert.True(rechazo.Estado == HttpStatusCode.Created, rechazo.Texto);
        Assert.Equal("rechazada", await Actividades.EstadoAsync(x));
        return (e, t, x, jefe);
    }

    /// <summary>La serie de anticipos y quien los recibe en caja.</summary>
    private static async Task<string> CajaAsync(EscenarioDeSesion e, Tienda t)
    {
        await e.SerieAsync(t.Admin, "ven.anticipo");
        return await e.UsuarioConLimitesAsync("caja", ["ven.anticipo.recibir"]);
    }

    /// <summary>Un anticipo del cliente de la orden con origen <c>tal.orden</c> (lo recibe la caja, por el contrato de VEN).</summary>
    private static async Task<string> AnticipoAsync(EscenarioDeSesion e, string caja, string cliente, string orden, decimal importe)
    {
        var r = await e.EnProcesoAsync(
            caja, s => s.GetRequiredService<IAnticipos>().RecibirAsync(
                new RecibirAnticipoComando(Guid.CreateVersion7(), Guid.Parse(cliente), new OrigenDeDocumento("tal.orden", Guid.Parse(orden)), null, "Anticipo ficticio", importe, null), CancellationToken.None));
        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
        return r.Valor.Id.ToString();
    }

    /// <summary>El saldo de cada anticipo de la orden, por identificador.</summary>
    private static async Task<Dictionary<string, decimal>> SaldosAsync(EscenarioDeSesion e, string caja, string cliente, string orden)
    {
        var r = await e.EnProcesoAsync(
            caja, async s => Resultado.Correcto(await s.GetRequiredService<IAnticipos>().ConsultarAsync(Guid.Parse(cliente), new OrigenDeDocumento("tal.orden", Guid.Parse(orden)), CancellationToken.None)));
        return r.Valor.ToDictionary(a => a.Id.ToString(), a => a.Saldo);
    }

    private static (string Id, decimal Importe)[] Aplicados(RespuestaHttp r) =>
        [.. r.Cuerpo.GetProperty("anticiposAplicados").EnumerateArray().Select(a => (a.GetProperty("anticipoId").GetString()!, a.GetProperty("importe").GetDecimal()))];

    private static string[] Advertencias(RespuestaHttp r) => [.. r.Cuerpo.GetProperty("advertencias").EnumerateArray().Select(a => a.GetString()!)];

    [Fact(Timeout = 300_000)]
    public async Task PI_TAL_08_anticipo_menor_que_el_total_se_aplica_y_el_de_otra_orden_del_cliente_no()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        var x = c.X;
        var caja = await CajaAsync(e, x.T);
        var propio = await AnticipoAsync(e, caja, x.M.Cliente, x.Orden, 200m);
        var (_, unidad2) = await x.M.OtraUnidadAsync("ECO-2");
        var orden2 = (await x.M.AbiertaAsync(EscenarioTaller.Apertura(x.M.Cliente, unidad2))).Propiedad("id")!;
        var ajeno = await AnticipoAsync(e, caja, x.M.Cliente, orden2, 300m);

        var condiciones = await CondicionesAsync(c);
        var anticipos = condiciones.Cuerpo.GetProperty("anticipos");
        Assert.Equal((1, propio, 200m), (anticipos.GetArrayLength(), anticipos[0].GetProperty("anticipoId").GetString(), anticipos[0].GetProperty("aAplicar").GetDecimal()));
        Assert.Equal(550m, condiciones.Cuerpo.GetProperty("porPagar").GetDecimal());

        var cerrada = await CerrarAsync(c, 750m);
        Assert.True(cerrada.Estado == HttpStatusCode.OK, cerrada.Texto);
        Assert.Equal([(propio, 200m)], Aplicados(cerrada));
        Assert.Empty(Advertencias(cerrada));
        Assert.Equal(550m, cerrada.Cuerpo.GetProperty("documento").GetProperty("saldoPorPagar").GetDecimal());
        Assert.Equal(1, await e.ContarAsync("ven_anticipo_aplicacion", $"anticipo_id = UUID_TO_BIN('{propio}')"));
        Assert.Equal(0, await e.ContarAsync("ven_anticipo_aplicacion", $"anticipo_id = UUID_TO_BIN('{ajeno}')"));
        Assert.Equal(300m, (await SaldosAsync(e, caja, x.M.Cliente, orden2))[ajeno]);

        // La repetición con otro cierreId lee lo aplicado de VEN: lo mismo, sin aplicar otra vez.
        var repetida = await CerrarAsync(c, 750m, version: 1);
        Assert.Equal([(propio, 200m)], Aplicados(repetida));
        Assert.Equal(1, await e.ContarAsync("ven_anticipo_aplicacion"));
    }

    [Fact(Timeout = 300_000)]
    public async Task PI_TAL_08_anticipo_igual_al_total_falla_inyectada_lo_revierte_y_veinte_cierres_a_la_vez_lo_aplican_una_vez()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        var x = c.X;
        var caja = await CajaAsync(e, x.T);
        var anticipo = await AnticipoAsync(e, caja, x.M.Cliente, x.Orden, 750m);

        // Falla después de VEN: ni documento ni aplicación sobreviven; el anticipo conserva su saldo.
        c.Falla.EnBitacoraDeOrden = true;
        Assert.Equal(HttpStatusCode.InternalServerError, (await CerrarAsync(c, 750m)).Estado);
        c.Falla.EnBitacoraDeOrden = false;
        Assert.Equal(0, await e.ContarAsync("ven_anticipo_aplicacion") + await e.ContarAsync("ven_documento") + await e.ContarAsync("tal_cierre"));
        Assert.Equal(750m, (await SaldosAsync(e, caja, x.M.Cliente, x.Orden))[anticipo]);

        // Veinte cierres a la vez con documento: uno gana, todos responden el mismo documento y el anticipo se aplica una sola vez.
        var version = await Actividades.VersionAsync(x);
        var respuestas = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => CerrarAsync(c, 750m, version: version)));
        Assert.All(respuestas, r => Assert.True(r.Estado == HttpStatusCode.OK, r.Texto));
        Assert.Single(respuestas.Select(r => r.Cuerpo.GetProperty("documento").GetProperty("id").GetString()).Distinct());
        Assert.All(respuestas, r => Assert.Equal([(anticipo, 750m)], Aplicados(r)));
        Assert.Equal(1, await e.ContarAsync("ven_documento", "saldo_por_pagar = 0"));
        Assert.Equal(1, await e.ContarAsync("ven_anticipo_aplicacion"));
        Assert.Equal(1, await e.ContarAsync("tal_cierre"));
        Assert.Equal(0m, (await SaldosAsync(e, caja, x.M.Cliente, x.Orden))[anticipo]);
    }

    [Fact(Timeout = 300_000)]
    public async Task PI_TAL_08_anticipo_mayor_que_el_total_cubre_el_documento_y_avisa_que_se_devuelve_lo_que_sobra()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        var x = c.X;
        var caja = await CajaAsync(e, x.T);
        var anticipo = await AnticipoAsync(e, caja, x.M.Cliente, x.Orden, 1000m);

        var cerrada = await CerrarAsync(c, 750m);
        Assert.True(cerrada.Estado == HttpStatusCode.OK, cerrada.Texto);
        Assert.Equal([(anticipo, 750m)], Aplicados(cerrada));
        Assert.Equal(["tal.cierre.anticipo_por_devolver"], Advertencias(cerrada));
        Assert.Equal(0m, cerrada.Cuerpo.GetProperty("documento").GetProperty("saldoPorPagar").GetDecimal());
        Assert.Equal(250m, (await SaldosAsync(e, caja, x.M.Cliente, x.Orden))[anticipo]);
        Assert.Equal(["tal.cierre.anticipo_por_devolver"], Advertencias(await CerrarAsync(c, 750m, version: 1)));
    }

    [Fact(Timeout = 300_000)]
    public async Task PI_TAL_08_varios_anticipos_se_aplican_del_mas_antiguo_al_mas_reciente_hasta_cubrir_el_total()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        var x = c.X;
        var caja = await CajaAsync(e, x.T);
        var antiguo = await AnticipoAsync(e, caja, x.M.Cliente, x.Orden, 500m);
        var reciente = await AnticipoAsync(e, caja, x.M.Cliente, x.Orden, 400m);

        // El más antiguo completo (500), el siguiente solo lo que falta (250); sobran 150 del reciente y se avisa.
        var condiciones = await CondicionesAsync(c);
        Assert.Equal(
            [(antiguo, 500m), (reciente, 250m)],
            condiciones.Cuerpo.GetProperty("anticipos").EnumerateArray().Select(a => (a.GetProperty("anticipoId").GetString()!, a.GetProperty("aAplicar").GetDecimal())));
        Assert.Equal(0m, condiciones.Cuerpo.GetProperty("porPagar").GetDecimal());
        var cerrada = await CerrarAsync(c, 750m);
        Assert.True(cerrada.Estado == HttpStatusCode.OK, cerrada.Texto);
        Assert.Equal([(antiguo, 500m), (reciente, 250m)], Aplicados(cerrada));
        Assert.Equal(["tal.cierre.anticipo_por_devolver"], Advertencias(cerrada));
        Assert.Equal(0m, cerrada.Cuerpo.GetProperty("documento").GetProperty("saldoPorPagar").GetDecimal());
        var saldos = await SaldosAsync(e, caja, x.M.Cliente, x.Orden);
        Assert.Equal((0m, 150m), (saldos[antiguo], saldos[reciente]));
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_004_6_1_punto_5_cargo_por_diagnostico_de_una_orden_rechazada_se_cobra_y_queda_realizado()
    {
        var (e, _, x, jefe) = await RechazadaAsync(cargo: true);
        using var escenario = e;
        var cargo = await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM tal_orden_linea WHERE orden_id = UUID_TO_BIN('{x.Orden}') AND tipo = 'concepto' AND estado = 'autorizada'");
        var condiciones = await e.ObtenerAsync($"{Orden(x)}/condiciones-cierre", jefe);
        Assert.True(condiciones.Cuerpo.GetProperty("cumple").GetBoolean(), condiciones.Texto);
        Assert.Equal(350m, condiciones.Cuerpo.GetProperty("documento").GetProperty("total").GetDecimal());

        var cerrada = await e.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/cerrar", jefe, new { cierreId = EscenarioTaller.NuevoId(), totalEsperado = 350m, version = await Actividades.VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(cerrada.Estado == HttpStatusCode.OK, cerrada.Texto);
        Assert.Equal(350m, cerrada.Cuerpo.GetProperty("documento").GetProperty("total").GetDecimal());
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea", $"origen_linea_id = UUID_TO_BIN('{cargo}') AND cantidad = 1 AND surtida_por_origen = 0"));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", $"id = UUID_TO_BIN('{cargo}') AND estado = 'realizada' AND cantidad_consumida = 1 AND cantidad_cobrada = 1"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'cerrar' AND estado_anterior = 'rechazada' AND estado_nuevo = 'terminada'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_TAL_012_fila_15_cincuenta_cierres_a_la_vez_de_una_orden_rechazada_dejan_un_solo_cierre_sin_documento()
    {
        var (e, t, x, jefe) = await RechazadaAsync();
        using var escenario = e;
        var caja = await CajaAsync(e, t);
        _ = await AnticipoAsync(e, caja, x.M.Cliente, x.Orden, 100m);

        var condiciones = await e.ObtenerAsync($"{Orden(x)}/condiciones-cierre", jefe);
        Assert.True(condiciones.Cuerpo.GetProperty("cumple").GetBoolean(), condiciones.Texto);
        Assert.Equal(0m, condiciones.Cuerpo.GetProperty("documento").GetProperty("total").GetDecimal());

        var version = await Actividades.VersionAsync(x);
        var respuestas = await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => e.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/cerrar", jefe, new { cierreId = EscenarioTaller.NuevoId(), totalEsperado = 0m, version }, EscenarioTaller.NuevoId())));
        Assert.All(respuestas, r => Assert.True(r.Estado == HttpStatusCode.OK, r.Texto));
        Assert.Single(respuestas.Select(r => r.Propiedad("cierreId")).Distinct());
        Assert.All(respuestas, r => Assert.Equal(System.Text.Json.JsonValueKind.Null, r.Cuerpo.GetProperty("documento").ValueKind));

        // Sin nada que cobrar, el anticipo no se aplica: el cierre procede y avisa que se devuelve por caja (también al repetir).
        Assert.All(respuestas, r => Assert.Equal(["tal.cierre.anticipo_por_devolver"], Advertencias(r)));
        Assert.All(respuestas, r => Assert.Empty(Aplicados(r)));
        Assert.Equal(0, await e.ContarAsync("ven_anticipo_aplicacion"));
        Assert.Equal(1, await e.ContarAsync("tal_cierre", "documento_id IS NULL AND total = 0"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'cerrar' AND estado_anterior = 'rechazada' AND estado_nuevo = 'terminada'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.orden.terminada'"));
        Assert.Equal(0, await e.ContarAsync("ven_documento"));
        Assert.Equal("listaEntrega", await Actividades.EstadoAsync(x));
    }
}
