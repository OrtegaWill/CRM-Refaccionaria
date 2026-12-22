using System.Globalization;
using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Compras;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Taller;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-791, SPEC-REP-001 §5, I10 y SPEC-REP-002 §10: CP-REP-51, 52, 53, 59 y 60 con el texto literal del caso (casos-prueba.md). Datos ficticios con centavos distintivos y literales propios (L4).
/// CP-REP-51: A 10 a 10.00 y una entrada de 10 a 20.00 (promedio 15.00, existencia 20, valor 300.00; con el último costo sería 400.00); B 3 a 7.1234 (21.37); C 2 a 4.10 y una salida autorizada de 5 (existencia -3, valor -12.30).
/// CP-REP-52: turno de 100.00 de fondo que declara 99.40 (diferencia -0.60) y lo autoriza el supervisor; otro turno de 50.00 que declara 50.00.
/// CP-REP-59: traspaso cerrado de 10 enviadas, 7 recibidas y 3 dañadas a 12.34. CP-REP-60: taller con órdenes sembradas y periodos con y sin entregas.
/// </summary>
public sealed class CasosLiteralesDeReportesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static decimal D(JsonElement e, string p) => e.GetProperty(p).GetDecimal();

    private static JsonElement Fila(JsonElement r, string codigo) => r.GetProperty("datos").EnumerateArray().Single(x => x.GetProperty("codigo").GetString() == codigo);

    private static string B(Guid id) => $"UUID_TO_BIN('{id}')";

    private static string F(int mes, int dia) => $"'2026-{mes:D2}-{dia:D2} 12:00:00.000'";

    private static string N(decimal d) => d.ToString(CultureInfo.InvariantCulture);

    [Fact(Timeout = 300_000)]
    public async Task CP_REP_51_la_valuacion_es_la_suma_de_existencia_por_costo_promedio_a_centavos_fila_por_fila()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        var a = await e.ProductoAsync(m.T, "V-A", 50m, existencia: 10m, costo: 10m);
        var b = await e.ProductoAsync(m.T, "V-B", 50m, existencia: 3m, costo: 7.1234m);
        var c = await e.ProductoAsync(m.T, "V-C", 50m, existencia: 2m, costo: 4.10m);
        var compra = await e.EntradaAsync(m.T.Admin, a, m.T.Almacen, 10m, 20m);
        Assert.True(compra.EsCorrecto, compra.Error?.Mensaje);
        var admin = await e.AdminAsync("valadmin");
        var sup = await e.UsuarioAsync("valsup", Plataforma.Inventarios.Contratos.PermisosDeInventarios.NegativoAutorizar);
        await e.NegativoPermitidoAsync(admin, true);
        var origen = EscenarioInventarios.Linea("ven.documento_linea");
        var pide = await Assert.ThrowsAsync<Plataforma.Core.Contratos.RequiereAutorizacionException>(() => e.SalidaAsync(admin, c, m.T.Almacen, 5m, origen));
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{pide.Solicitud.SolicitudId}/aprobar", sup, new { motivo = "Cliente de confianza" })).Estado);
        var salida = await e.SalidaAsync(admin, c, m.T.Almacen, 5m, origen, pide.Solicitud.SolicitudId);
        Assert.True(salida.EsCorrecto, salida.Error?.Mensaje);
        var lector = await EscenarioCatalogo.UsuarioAsync(e, "val-costo", "rep.inventario.consultar", "cat.costo.consultar");

        var r = await e.ObtenerAsync("/api/v1/rep/existencias", lector);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var fa = Fila(r.Cuerpo, "V-A");
        var fb = Fila(r.Cuerpo, "V-B");
        var fc = Fila(r.Cuerpo, "V-C");
        Assert.Equal((20m, 15m, 300.00m), (D(fa, "existencia"), D(fa, "costoPromedio"), D(fa, "valor")));
        Assert.Equal((3m, 7.1234m, 21.37m), (D(fb, "existencia"), D(fb, "costoPromedio"), D(fb, "valor")));
        Assert.Equal((-3m, 4.10m, -12.30m), (D(fc, "existencia"), D(fc, "costoPromedio"), D(fc, "valor")));

        // CP-REP-51: «valuación = Σ existencia × costo promedio», fila por fila a centavos.
        var filas = r.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        Assert.Equal(3, filas.Count);
        Assert.All(filas, f => Assert.Equal(Math.Round(D(f, "existencia") * D(f, "costoPromedio"), 2, MidpointRounding.AwayFromZero), D(f, "valor")));
        var t = r.Cuerpo.GetProperty("totales");
        Assert.Equal(309.07m, D(t, "valor"));
        Assert.Equal(filas.Sum(f => D(f, "valor")), D(t, "valor"));
        Assert.Equal((321.37m, -12.30m), (D(t, "valorPositivo"), D(t, "valorNegativo")));
        Assert.Equal(D(t, "valor"), D(t, "valorPositivo") + D(t, "valorNegativo"));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_REP_52_el_turno_con_diferencia_aparece_en_cortes_con_su_autorizador_y_el_que_cuadra_no_sale_con_el_filtro()
    {
        var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = m;
        var e = m.E;
        var lector = await e.ConPermisosAsync("repcortes", "rep.caja.consultar");
        var t1 = await e.TurnoAsync(m.Cajero, m.Caja1, 100m);
        var t2 = await e.TurnoAsync(m.Otro, m.Caja2, 50m);

        var pide = await e.CorteAsync(m.Cajero, t1, 1, 99.40m);
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", m.Supervisor, new { motivo = "Se recontó el cajón" })).Estado);
        var cierre1 = await e.CorteAsync(m.Cajero, t1, 1, 99.40m, autorizacion: Guid.Parse(solicitud));
        Assert.True(cierre1.Estado == HttpStatusCode.Created, cierre1.Texto);
        var cierre2 = await e.CorteAsync(m.Otro, t2, 1, 50m);
        Assert.True(cierre2.Estado == HttpStatusCode.Created, cierre2.Texto);

        var hoy = DateOnly.FromDateTime(e.Reloj.Ahora.UtcDateTime).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var todos = await e.ObtenerAsync($"/api/v1/rep/cortes?desde={hoy}&hasta={hoy}", lector);
        Assert.True(todos.Estado == HttpStatusCode.OK, todos.Texto);
        var filas = todos.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        Assert.Equal(2, filas.Count);
        var conDiferencia = filas.Single(f => D(f, "diferencia") != 0m);
        Assert.Equal((100m, 99.40m, -0.60m), (D(conDiferencia, "esperado"), D(conDiferencia, "declarado"), D(conDiferencia, "diferencia")));
        Assert.Equal(D(conDiferencia, "declarado") - D(conDiferencia, "esperado"), D(conDiferencia, "diferencia"));
        Assert.Equal(JsonValueKind.Object, conDiferencia.GetProperty("autorizador").ValueKind);
        Assert.Contains("supervisorpos", conDiferencia.GetProperty("autorizador").GetProperty("nombre").GetString(), StringComparison.Ordinal);
        var cuadrado = filas.Single(f => D(f, "diferencia") == 0m);
        Assert.Equal(JsonValueKind.Null, cuadrado.GetProperty("autorizador").ValueKind);

        // CP-REP-52: con «solo con diferencia» el turno que cuadró no sale.
        var soloDiferencia = await e.ObtenerAsync($"/api/v1/rep/cortes?desde={hoy}&hasta={hoy}&soloConDiferencia=true", lector);
        Assert.True(soloDiferencia.Estado == HttpStatusCode.OK, soloDiferencia.Texto);
        var unica = Assert.Single(soloDiferencia.Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Equal(-0.60m, D(unica, "diferencia"));
        Assert.Contains("supervisorpos", unica.GetProperty("autorizador").GetProperty("nombre").GetString(), StringComparison.Ordinal);
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_REP_53_sin_cat_costo_consultar_no_viaja_costo_valor_ni_margen_en_columnas_totales_ni_texto_y_ordenar_por_ellos_es_422()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;
        var conCosto = await EscenarioCatalogo.UsuarioAsync(c.E, "inv-costo", "rep.inventario.consultar", "cat.costo.consultar");
        var sinCosto = await EscenarioCatalogo.UsuarioAsync(c.E, "inv-sin", "rep.inventario.consultar");

        // Con el permiso viajan (la prueba no es vacía).
        var con = await c.E.ObtenerAsync("/api/v1/rep/existencias", conCosto);
        Assert.True(con.Estado == HttpStatusCode.OK, con.Texto);
        Assert.Contains("costoPromedio", con.Texto, StringComparison.Ordinal);
        var conMargen = await c.ConsultarAsync("margenes", c.Margen);
        Assert.Contains("289.53", conMargen.Texto, StringComparison.Ordinal);

        // Existencias sin permiso.
        var sin = await c.E.ObtenerAsync("/api/v1/rep/existencias", sinCosto);
        Assert.True(sin.Estado == HttpStatusCode.OK, sin.Texto);
        foreach (var prohibido in new[] { "costoPromedio", "valor", "sinCosto" })
        {
            Assert.DoesNotContain(prohibido, sin.Texto, StringComparison.Ordinal);
        }

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await c.E.ObtenerAsync("/api/v1/rep/existencias?orden=valor", sinCosto)).Estado);

        // Márgenes y ventas bajo margen: el usuario con rep.margen.consultar pero sin cat.costo.consultar.
        foreach (var reporte in new[] { "margenes", "ventas-bajo-margen" })
        {
            var r = await c.ConsultarAsync(reporte, c.SinCosto);
            Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
            foreach (var clave in new[] { "costo", "margen", "margenPorcentaje", "costoUnitario" })
            {
                Assert.DoesNotContain($"\"clave\":\"{clave}\"", r.Texto, StringComparison.Ordinal);
                Assert.DoesNotContain($"\"{clave}\":", r.Texto, StringComparison.Ordinal);
            }

            Assert.DoesNotContain("210.47", r.Texto, StringComparison.Ordinal);
            Assert.DoesNotContain("289.53", r.Texto, StringComparison.Ordinal);
            foreach (var orden in new[] { "costo", "-margen", "margenPorcentaje", "costoUnitario" })
            {
                Assert.Equal(HttpStatusCode.UnprocessableEntity, (await c.ConsultarAsync(reporte, c.SinCosto, "&orden=" + orden)).Estado);
            }
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_REP_53_compras_sin_cat_costo_consultar_no_viaja_el_importe_ni_en_totales_ni_en_texto_y_ordenar_por_importe_es_422()
    {
        var m = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        e.Reloj.Ahora = new DateTimeOffset(2026, 3, 20, 12, 0, 0, TimeSpan.Zero);
        var conCosto = await EscenarioCatalogo.UsuarioAsync(e, "cmp-costo", "rep.compras.consultar", "cat.costo.consultar");
        var sinCosto = await EscenarioCatalogo.UsuarioAsync(e, "cmp-sin", "rep.compras.consultar");
        var orden = Guid.CreateVersion7();
        await e.EjecutarAsync($"INSERT INTO com_orden (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, proveedor_id, almacen_id, fecha_entrega_esperada, importe_total, estado, huella, creado_en) VALUES ({B(orden)}, {B(EscenarioDeSesion.EmpresaId)}, {B(EscenarioDeSesion.SucursalId)}, 'X', 1, 'X0001', {B(Guid.Parse(m.Proveedor))}, {B(Guid.Parse(m.Almacen))}, NULL, 22.11, 'enviada', REPEAT('d', 64), {F(3, 10)})");
        await e.EjecutarAsync($"INSERT INTO com_orden_linea (id, empresa_id, sucursal_id, orden_id, orden, concepto_id, cantidad, costo_unitario, importe, creado_en) VALUES ({B(Guid.CreateVersion7())}, {B(EscenarioDeSesion.EmpresaId)}, {B(EscenarioDeSesion.SucursalId)}, {B(orden)}, 1, {B(Guid.Parse(m.Producto))}, 3, 7.37, 22.11, {F(3, 10)})");

        var con = await e.ObtenerAsync("/api/v1/rep/ordenes-abiertas", conCosto);
        Assert.True(con.Estado == HttpStatusCode.OK, con.Texto);
        Assert.Contains("22.11", con.Texto, StringComparison.Ordinal);
        var sin = await e.ObtenerAsync("/api/v1/rep/ordenes-abiertas", sinCosto);
        Assert.True(sin.Estado == HttpStatusCode.OK, sin.Texto);
        Assert.Contains("X0001", sin.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("importe", sin.Texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("22.11", sin.Texto, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await e.ObtenerAsync("/api/v1/rep/ordenes-abiertas?orden=importe", sinCosto)).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_REP_59_en_un_traspaso_con_diferencia_lo_danado_aparece_una_sola_vez()
    {
        var m = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        e.Reloj.Ahora = new DateTimeOffset(2026, 3, 20, 12, 0, 0, TimeSpan.Zero);
        var lector = await EscenarioCatalogo.UsuarioAsync(e, "tras-costo", "rep.inventario.consultar", "cat.costo.consultar");
        var usuario = Guid.Parse(await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario LIMIT 1"));
        var traspaso = Guid.CreateVersion7();
        var s1 = EscenarioDeSesion.SucursalId;
        await e.EjecutarAsync($"INSERT INTO inv_traspaso (id, empresa_id, sucursal_id, folio, almacen_origen_id, almacen_destino_id, sucursal_destino_id, estado, solicitado_por, solicitado_en, enviado_en, cerrado_en, creado_en) VALUES ({B(traspaso)}, {B(EscenarioDeSesion.EmpresaId)}, {B(s1)}, 'TR-59', {B(Guid.Parse(m.Almacen))}, NULL, {B(EscenarioDeSesion.OtraSucursalId)}, 'cerrado', {B(usuario)}, {F(3, 5)}, {F(3, 5)}, {F(3, 12)}, {F(3, 5)})");
        await e.EjecutarAsync($"INSERT INTO inv_traspaso_linea (id, empresa_id, sucursal_id, traspaso_id, concepto_id, cantidad_solicitada, cantidad_enviada, cantidad_recibida, cantidad_danada, costo_envio, creado_en) VALUES ({B(Guid.CreateVersion7())}, {B(EscenarioDeSesion.EmpresaId)}, {B(s1)}, {B(traspaso)}, {B(Guid.Parse(m.Producto))}, 10, 10, 7, 3, {N(12.34m)}, {F(3, 5)})");

        var r = await e.ObtenerAsync("/api/v1/rep/diferencias-traspaso?desde=2026-03-01&hasta=2026-03-31", lector);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var fila = Assert.Single(r.Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Equal(("TR-59", 10m, 7m), (fila.GetProperty("folio").GetString(), D(fila, "enviado"), D(fila, "recibido")));
        Assert.Equal((3m, 0m), (D(fila, "danado"), D(fila, "faltante")));
        Assert.Equal((0m, 37.02m), (D(fila, "valorFaltante"), D(fila, "valorDanado")));
        var t = r.Cuerpo.GetProperty("totales");
        Assert.Equal((3m, 0m, 37.02m), (D(t, "danado"), D(t, "faltante"), D(t, "valorDanado")));
        Assert.Equal(D(t, "enviado"), D(t, "recibido") + D(t, "danado") + D(t, "faltante"));

        var lista = await e.ObtenerAsync("/api/v1/rep/traspasos?desde=2026-03-01&hasta=2026-03-31", lector);
        Assert.True(lista.Estado == HttpStatusCode.OK, lista.Texto);
        var tt = lista.Cuerpo.GetProperty("totales");
        Assert.Equal((1, 10m, 7m, 3m), (tt.GetProperty("traspasos").GetInt32(), D(tt, "enviado"), D(tt, "recibido"), D(tt, "danado")));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_REP_60_un_indicador_con_divisor_cero_devuelve_null_no_cero_ni_error_y_con_divisor_el_cociente()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await e.EjecutarAsync("UPDATE core_sucursal SET zona_horaria = 'America/Mexico_City'");
        e.Reloj.Ahora = new DateTimeOffset(2030, 6, 15, 18, 0, 0, TimeSpan.Zero);
        var lector = await EscenarioCatalogo.UsuarioAsync(e, "rep-taller-60", "rep.taller.consultar", "tal.importe.consultar");
        await SembrarAsync(e);

        async Task<JsonElement> CumplimientoAsync(string consulta)
        {
            var r = await e.ObtenerAsync("/api/v1/rep/taller" + consulta, lector);
            Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
            return r.Cuerpo.GetProperty("cumplimiento");
        }

        // Divisor cero (ninguna orden llegó a lista en esos días): null, no 0.
        var sin = await CumplimientoAsync("?desde=2030-06-20&hasta=2030-06-21");
        Assert.Equal(0, sin.GetProperty("denominador").GetInt32());
        Assert.Equal(JsonValueKind.Null, sin.GetProperty("razon").ValueKind);

        // Divisor 1 con numerador 0 (la entrega tarde): el cociente es 0, que no es null.
        var tarde = await CumplimientoAsync("?desde=2030-06-11&hasta=2030-06-11");
        Assert.Equal((0, 1, 0m), (tarde.GetProperty("numerador").GetInt32(), tarde.GetProperty("denominador").GetInt32(), tarde.GetProperty("razon").GetDecimal()));

        // Divisor distinto de cero: el cociente esperado, 2 de 3.
        var todo = await CumplimientoAsync(string.Empty);
        Assert.Equal((2, 3, 0.6667m), (todo.GetProperty("numerador").GetInt32(), todo.GetProperty("denominador").GetInt32(), todo.GetProperty("razon").GetDecimal()));
    }

    private const string UnUsuario = "(SELECT id FROM core_usuario ORDER BY id LIMIT 1)";

    private static async Task<Guid> OrdenDeTallerAsync(EscenarioDeSesion e, int folio, string promesa)
    {
        var id = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO tal_orden (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, estado, estado_desde, cliente_id, cliente_nombre, unidad_id, unidad_tipo_id, unidad_identificador, "
            + "unidad_descripcion, motivo_ingreso, asesor_id, fecha_prometida, entregada_en, cancelada_en, motivo_cancelacion, creado_en) VALUES ("
            + $"{B(id)}, {B(EscenarioDeSesion.EmpresaId)}, {B(EscenarioDeSesion.SucursalId)}, 'S', {folio}, 'S{folio}', 'entregada', UTC_TIMESTAMP(3), {B(Guid.NewGuid())}, 'Cliente {folio}', {B(Guid.NewGuid())}, "
            + $"{B(Guid.NewGuid())}, 'U-{folio}', 'Unidad ficticia', 'Motivo ficticio', {UnUsuario}, '{promesa}', UTC_TIMESTAMP(3), NULL, NULL, UTC_TIMESTAMP(3))");
        return id;
    }

    private static Task LlegadaAsync(EscenarioDeSesion e, Guid orden, int numero, string estado, string momento) =>
        e.EjecutarAsync(
            "INSERT INTO tal_orden_evento (id, empresa_id, sucursal_id, orden_id, numero, accion, estado_nuevo, detalle, momento) VALUES ("
            + $"{B(Guid.NewGuid())}, {B(EscenarioDeSesion.EmpresaId)}, {B(EscenarioDeSesion.SucursalId)}, {B(orden)}, {numero}, 'cambio', '{estado}', NULL, '{momento}')");

    /// <summary>En junio de 2030: dos órdenes llegan a lista el 6 y el 8 con promesa del 20 (a tiempo) y una el 11 con promesa del 9 (tarde).</summary>
    private static async Task SembrarAsync(EscenarioDeSesion e)
    {
        var t1 = await OrdenDeTallerAsync(e, 10, "2030-06-20 18:00:00");
        await LlegadaAsync(e, t1, 1, "terminada", "2030-06-05 18:00:00");
        await LlegadaAsync(e, t1, 2, "lista_entrega", "2030-06-06 18:00:00");
        var t2 = await OrdenDeTallerAsync(e, 11, "2030-06-20 18:00:00");
        await LlegadaAsync(e, t2, 1, "terminada", "2030-06-07 18:00:00");
        await LlegadaAsync(e, t2, 2, "lista_entrega", "2030-06-08 18:00:00");
        var tarde = await OrdenDeTallerAsync(e, 12, "2030-06-09 18:00:00");
        await LlegadaAsync(e, tarde, 1, "lista_entrega", "2030-06-11 18:00:00");
    }
}
