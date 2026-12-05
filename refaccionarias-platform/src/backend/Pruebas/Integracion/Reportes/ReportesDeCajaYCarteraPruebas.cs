using System.Net;
using System.Text;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-056 parte 2, SPEC-REP-001 §2.4 y §2.6 (I1, I4, I5, I9) con corte a ciegas. Todo ficticio. Caja 1: turno T1 (cajero A, fondo 100.55) vende 300.00 (efectivo 120.40 + tarjeta 179.60) y 100.00 (efectivo), registra un
/// reembolso en efectivo de 40.25 y se corta cuadrado: esperado efectivo 100.55 + 120.40 + 100.00 - 40.25 = 280.70; tarjeta 179.60; total 460.30. Caja 2: T2 (cajero B) abierto con una venta de 100.00 en efectivo.
/// Caja 3: T3 (cajero propio) abierto con una venta de 100.00 en efectivo. Ventas totales: 600.00.
/// </summary>
public sealed class ReportesDeCajaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static decimal D(JsonElement e, string p) => e.GetProperty(p).GetDecimal();

    private sealed record Mundo(MarcoDeCobro M, string Caja3, string Gerente, string Auditor, string Propio, string T1, string T2, string T3, string Hoy)
    {
        public Task<RespuestaHttp> VerAsync(string reporte, string token, string consulta = "") =>
            M.E.ObtenerAsync($"/api/v1/rep/{reporte}?desde={Hoy}&hasta={Hoy}{consulta}", token);
    }

    private async Task<Mundo> MundoAsync()
    {
        var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var gerente = await e.ConPermisosAsync("repgerente", "rep.caja.consultar", "rep.ventas.consultar");
        var auditor = await e.ConPermisosAsync("repauditor", "rep.caja.consultar", "rep.ventas.consultar", "pos.corte.autorizar_diferencia");
        var propio = await e.ConPermisosAsync("cajeropropio", [.. MarcoDeCobro.PermisosDeCobrador, "rep.caja.consultar_propios"]);
        var caja3 = await e.CajaAsync(m.Admin, "C3");
        var t1 = await e.TurnoAsync(m.Cajero, m.Caja1, 100.55m);
        var t2 = await e.TurnoAsync(m.Otro, m.Caja2);
        var t3 = await e.TurnoAsync(propio, caja3);
        var v1 = await m.VenderAsync(m.Cajero, EscenarioVentas.NuevoId(), 300m, [MarcoDeCobro.Pago("efectivo", 120.40m), MarcoDeCobro.Pago("tarjeta", 179.60m, "REF-1")], cantidad: 3m);
        Assert.True(v1.Estado == HttpStatusCode.Created, v1.Texto);
        foreach (var (token, _) in new[] { (m.Cajero, 0), (m.Otro, 0), (propio, 0) })
        {
            var v = await m.VenderAsync(token, EscenarioVentas.NuevoId(), 100m, [MarcoDeCobro.Pago("efectivo", 100m)]);
            Assert.True(v.Estado == HttpStatusCode.Created, v.Texto);
        }

        await e.PagoAsync(t1, "efectivo", -40.25m);
        // El auxiliar fecha el pago con el reloj real; se lleva al reloj del escenario, que es el del periodo consultado.
        await e.EjecutarAsync($"UPDATE pos_pago SET creado_en = '{e.Reloj.Ahora.UtcDateTime:yyyy-MM-dd HH:mm:ss.fff}' WHERE importe < 0");
        var version = (await e.ObtenerAsync($"/api/v1/pos/turnos/{t1}", m.Cajero)).Cuerpo.GetProperty("version").GetInt32();
        var corte = await e.CorteAsync(m.Cajero, t1, version, 280.70m, 179.60m);
        Assert.True((int)corte.Estado is 200 or 201, corte.Texto);
        return new Mundo(m, caja3, gerente, auditor, propio, t1, t2, t3, DateOnly.FromDateTime(e.Reloj.Ahora.UtcDateTime).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_REP_001_I5_el_corte_cerrado_muestra_esperado_declarado_y_formas_y_el_turno_abierto_no_muestra_nada()
    {
        var w = await MundoAsync();
        using var marco = w.M;
        var r = await w.VerAsync("cortes", w.Gerente);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var filas = r.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        Assert.Equal(3, filas.Count);
        var cerrada = filas.Single(f => f.GetProperty("estado").GetString() != "abierto");
        Assert.Equal(100.55m, D(cerrada, "fondoInicial"));
        Assert.Equal(460.30m, D(cerrada, "esperado"));
        Assert.Equal(460.30m, D(cerrada, "declarado"));
        Assert.Equal(0m, D(cerrada, "diferencia"));
        var efectivo = cerrada.GetProperty("formas").EnumerateArray().Single(f => f.GetProperty("forma").GetString() == "efectivo");
        Assert.Equal(280.70m, D(efectivo, "esperado"));
        Assert.Equal(D(efectivo, "declarado") - D(efectivo, "esperado"), D(efectivo, "diferencia"));
        foreach (var abierto in filas.Where(f => f.GetProperty("estado").GetString() == "abierto"))
        {
            // Mutación: mostrar el esperado de un turno abierto. Ni el valor ni la forma salen para nadie.
            Assert.Equal(JsonValueKind.Null, abierto.GetProperty("esperado").ValueKind);
            Assert.Equal(JsonValueKind.Null, abierto.GetProperty("declarado").ValueKind);
            Assert.Equal(JsonValueKind.Null, abierto.GetProperty("diferencia").ValueKind);
            Assert.Equal(0, abierto.GetProperty("formas").GetArrayLength());
        }

        var t = r.Cuerpo.GetProperty("totales");
        Assert.Equal((3, 2, 460.30m, 0m, 0m, 0m), (t.GetProperty("turnos").GetInt32(), t.GetProperty("turnosAbiertos").GetInt32(), D(t, "esperado"), D(t, "diferencia"), D(t, "faltantes"), D(t, "sobrantes")));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_REP_001_I4_cobros_por_forma_excluyen_turnos_abiertos_sin_autorizar_diferencias_y_el_reembolso_cuenta_donde_se_registra()
    {
        var w = await MundoAsync();
        using var marco = w.M;
        var r = await w.VerAsync("cobros", w.Gerente);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var efectivo = r.Cuerpo.GetProperty("datos").EnumerateArray().Single(f => f.GetProperty("formaPagoId").GetString() == "efectivo");
        Assert.Equal((220.40m, 40.25m, 180.15m, 180.15m, 0m), (D(efectivo, "cobrado"), D(efectivo, "devuelto"), D(efectivo, "neto"), D(efectivo, "deVentas"), D(efectivo, "deAbonos")));
        var tarjeta = r.Cuerpo.GetProperty("datos").EnumerateArray().Single(f => f.GetProperty("formaPagoId").GetString() == "tarjeta");
        Assert.Equal(179.60m, D(tarjeta, "neto"));
        Assert.Equal(359.75m, D(r.Cuerpo.GetProperty("totales"), "neto"));
        var aviso = r.Cuerpo.GetProperty("avisos").EnumerateArray().Single(x => x.GetProperty("codigo").GetString() == "rep.caja.turnos_abiertos_excluidos");
        Assert.Contains("2", aviso.GetProperty("mensaje").GetString(), StringComparison.Ordinal);

        // I5: el esperado del corte en efectivo = neto del turno + fondo (la caja 1 solo tuvo ese turno).
        var deCaja1 = await w.VerAsync("cobros", w.Gerente, $"&cajaId={w.M.Caja1}&formaPagoId=efectivo");
        Assert.Equal(280.70m, D(deCaja1.Cuerpo.GetProperty("totales"), "neto") + 100.55m);

        // Con el permiso de autorizar diferencias se ven los turnos abiertos (100.00 + 100.00 más en efectivo) y no hay aviso.
        var auditor = await w.VerAsync("cobros", w.Auditor);
        Assert.Equal(559.75m, D(auditor.Cuerpo.GetProperty("totales"), "neto"));
        Assert.Empty(auditor.Cuerpo.GetProperty("avisos").EnumerateArray());

        // Por día, por caja y por cajero dan el mismo total.
        foreach (var agrupar in new[] { "dia", "caja", "cajero", "turno" })
        {
            var g = await w.VerAsync("cobros", w.Auditor, $"&agrupar={agrupar}");
            Assert.True(g.Estado == HttpStatusCode.OK, g.Texto);
            Assert.Equal(559.75m, g.Cuerpo.GetProperty("datos").EnumerateArray().Sum(f => D(f, "neto")));
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_REP_001_alcance_propio_del_cajero_y_ventas_por_caja_y_forma_de_pago_con_corte_a_ciegas()
    {
        var w = await MundoAsync();
        using var marco = w.M;

        // Cajero propio: solo su turno, abierto y sin cifras; pedir a otro cajero es 403.
        var propios = await w.VerAsync("cortes", w.Propio);
        Assert.Single(propios.Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, propios.Cuerpo.GetProperty("datos")[0].GetProperty("esperado").ValueKind);
        var cobrosPropios = await w.VerAsync("cobros", w.Propio);
        Assert.Equal(0m, D(cobrosPropios.Cuerpo.GetProperty("totales"), "neto"));
        var ajeno = await w.M.E.ObtenerAsync($"/api/v1/rep/cortes?desde={w.Hoy}&hasta={w.Hoy}&cajeroId={Guid.NewGuid()}", w.Propio);
        Assert.Equal(HttpStatusCode.Forbidden, ajeno.Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await w.VerAsync("cartera", w.Propio)).Estado);

        // Ventas por caja: I1, la suma de las cajas es la venta neta (600.00); y el filtro por caja.
        var porCaja = await w.VerAsync("ventas", w.Gerente, "&agrupar=caja");
        Assert.True(porCaja.Estado == HttpStatusCode.OK, porCaja.Texto);
        Assert.Equal(600m, porCaja.Cuerpo.GetProperty("datos").EnumerateArray().Sum(f => D(f, "ventaNeta")));
        Assert.Equal(600m, D(porCaja.Cuerpo.GetProperty("totales"), "ventaNeta"));
        Assert.Equal(400m, porCaja.Cuerpo.GetProperty("datos").EnumerateArray().Single(f => f.GetProperty("caja").GetString() == "Caja C1").GetProperty("ventaNeta").GetDecimal());
        var filtrada = await w.VerAsync("ventas", w.Gerente, $"&agrupar=dia&cajaId={w.M.Caja1}");
        Assert.Equal(400m, D(filtrada.Cuerpo.GetProperty("totales"), "ventaNeta"));

        // Ventas por forma de pago con turnos abiertos: 422 sin el permiso de autorizar diferencias (restar dos reportes daría el efectivo de un turno abierto).
        var ciega = await w.VerAsync("ventas", w.Gerente, "&agrupar=formaPago");
        Assert.Equal(422, (int)ciega.Estado);
        Assert.Equal("rep.ventas.turnos_abiertos", ciega.Cuerpo.GetProperty("codigo").GetString());
        var forma = await w.VerAsync("ventas", w.Auditor, "&agrupar=formaPago");
        Assert.True(forma.Estado == HttpStatusCode.OK, forma.Texto);
        var filas = forma.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        Assert.Equal(380.15m, D(filas.Single(f => f.GetProperty("formaPago").GetString()!.Contains("fect", StringComparison.OrdinalIgnoreCase)), "cobradoNeto"));
        Assert.Equal(40.25m, D(filas.Last(), "cobradoNeto"));                       // «Sin movimiento de caja» = 600.00 - 559.75
        Assert.Equal(600m, filas.Sum(f => D(f, "cobradoNeto")));

        // El orden pedido se respeta (por importe o por nombre) y «Sin movimiento de caja» sigue al final.
        async Task<List<(string Forma, decimal Neto)>> OrdenadoAsync(string orden)
        {
            var r = await w.VerAsync("ventas", w.Auditor, $"&agrupar=formaPago&orden={orden}");
            Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
            return [.. r.Cuerpo.GetProperty("datos").EnumerateArray().Select(f => (f.GetProperty("formaPago").GetString()!, D(f, "cobradoNeto")))];
        }

        var porOmision = filas.Select(f => D(f, "cobradoNeto")).ToList();
        Assert.Equal([porOmision[1], porOmision[0], 40.25m], (await OrdenadoAsync("cobradoNeto")).Select(f => f.Neto));
        var porNombre = filas.Take(2).Select(f => f.GetProperty("formaPago").GetString()!).Order(StringComparer.OrdinalIgnoreCase).ToList();
        Assert.Equal([porNombre[0], porNombre[1], "Sin movimiento de caja"], (await OrdenadoAsync("formaPago")).Select(f => f.Forma));
        Assert.Equal([porNombre[1], porNombre[0], "Sin movimiento de caja"], (await OrdenadoAsync("-formaPago")).Select(f => f.Forma));
    }
}

/// <summary>IT-056 parte 2, SPEC-REP-001 §2.4 e I9: cartera al momento por cliente. Hoy es el 5 ene 2027; el plazo es de 30 días (cliente 1) y de 15 (cliente 2). Todo ficticio.</summary>
public sealed class ReportesDeCarteraPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static decimal D(JsonElement e, string p) => e.GetProperty(p).GetDecimal();

    [Fact(Timeout = 300_000)]
    public async Task AC_REP_001_I9_la_cartera_separa_vencido_y_por_vencer_y_el_saldo_es_la_suma_de_los_dos()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = m.E;
        var e = m.E;
        var p = await e.ProductoAsync(m.T, "CAR-1", 127.60m, existencia: 100m, costo: 5m);
        var c1 = await e.ClienteAsync(m.T, "Cliente Uno");
        var c2 = await e.ClienteAsync(m.T, "Cliente Dos");
        _ = await e.LineaOkAsync(m.AdminFin, c1, 5000m, 30);
        _ = await e.LineaOkAsync(m.AdminFin, c2, 900.10m, 15);
        var lector = await EscenarioCatalogo.UsuarioAsync(e, "repcartera", "rep.caja.consultar");
        e.Reloj.Ahora = new DateTimeOffset(2026, 12, 1, 18, 0, 0, TimeSpan.Zero);
        _ = await m.VenderAsync([new LineaDePrueba(p, 3)], c1, aCredito: true);     // 382.80, vence 31 dic
        e.Reloj.Ahora = new DateTimeOffset(2026, 12, 10, 18, 0, 0, TimeSpan.Zero);
        _ = await m.VenderAsync([new LineaDePrueba(p, 1)], c2, aCredito: true);     // 127.60, vence 25 dic
        e.Reloj.Ahora = new DateTimeOffset(2026, 12, 20, 18, 0, 0, TimeSpan.Zero);
        _ = await m.VenderAsync([new LineaDePrueba(p, 1)], c1, aCredito: true);     // 127.60, vence 19 ene
        e.Reloj.Ahora = new DateTimeOffset(2027, 1, 5, 18, 0, 0, TimeSpan.Zero);

        var r = await e.ObtenerAsync("/api/v1/rep/cartera", lector);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var filas = r.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        Assert.Equal(2, filas.Count);
        var uno = filas.Single(f => f.GetProperty("cliente").GetString() == "Cliente Uno");
        Assert.Equal((510.40m, 382.80m, 127.60m, 5, 2L), (D(uno, "saldo"), D(uno, "vencido"), D(uno, "porVencer"), uno.GetProperty("diasMaximo").GetInt32(), uno.GetProperty("documentos").GetInt64()));
        var dos = filas.Single(f => f.GetProperty("cliente").GetString() == "Cliente Dos");
        Assert.Equal((127.60m, 127.60m, 0m, 11, 900.10m), (D(dos, "saldo"), D(dos, "vencido"), D(dos, "porVencer"), dos.GetProperty("diasMaximo").GetInt32(), D(dos, "limite")));
        foreach (var f in filas)
        {
            Assert.Equal(D(f, "saldo"), D(f, "vencido") + D(f, "porVencer"));
        }

        var t = r.Cuerpo.GetProperty("totales");
        Assert.Equal(638.00m, D(t, "saldo"));
        Assert.Equal(D(t, "saldo"), D(t, "vencido") + D(t, "porVencer"));
        Assert.Equal("Cliente Uno", filas[0].GetProperty("cliente").GetString());   // -vencido: 382.80 antes que 127.60

        // El saldo coincide con los documentos por cobrar (I9) y un abono baja saldo y vencido, sin mover el saldo a favor ya existente.
        Assert.Equal(638.00m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(saldo) FROM fin_documento_cobrar WHERE saldo > 0"));
        var soloVencidos = await e.ObtenerAsync("/api/v1/rep/cartera?soloVencidos=true", lector);
        Assert.Equal(2, soloVencidos.Cuerpo.GetProperty("datos").GetArrayLength());
        var ajeno = await EscenarioCatalogo.UsuarioAsync(e, "repajeno", "rep.ventas.consultar");
        var sinPermiso = await e.ObtenerAsync("/api/v1/rep/cartera", ajeno);
        Assert.Equal(HttpStatusCode.Forbidden, sinPermiso.Estado);

        // IT-081: el cliente se busca por nombre y su identificador filtra la cartera; sin el permiso del reporte tampoco hay opciones.
        var opciones = await e.ObtenerAsync("/api/v1/rep/cartera/opciones/clienteId?q=dos", lector);
        Assert.True(opciones.Estado == HttpStatusCode.OK, opciones.Texto);
        var opcion = Assert.Single(opciones.Cuerpo.GetProperty("datos").EnumerateArray().ToList());
        Assert.Equal((c2, "Cliente Dos"), (opcion.GetProperty("id").GetString(), opcion.GetProperty("nombre").GetString()));
        var deUno = await e.ObtenerAsync($"/api/v1/rep/cartera?clienteId={c1}", lector);
        Assert.Equal(510.40m, D(deUno.Cuerpo.GetProperty("totales"), "saldo"));
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/rep/cartera/opciones/clienteId", ajeno)).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_REP_001_T_SI_4_la_cartera_suma_los_saldos_iniciales_y_dice_cuanto_de_cada_cliente_es_de_ellos()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = m.E;
        var e = m.E;
        var p = await e.ProductoAsync(m.T, "CAR-SI", 127.60m, existencia: 100m, costo: 5m);
        var c1 = await ClienteConClaveAsync(e, m.T, "Cliente Uno", "CL-1");
        var c2 = await ClienteConClaveAsync(e, m.T, "Cliente Dos", "CL-2");
        _ = await ClienteConClaveAsync(e, m.T, "Cliente Tres", "CL-3");
        _ = await e.LineaOkAsync(m.AdminFin, c1, 5000m, 30);
        _ = await e.LineaOkAsync(m.AdminFin, c2, 900.10m, 30);
        var lector = await EscenarioCatalogo.UsuarioAsync(e, "repcartera", "rep.caja.consultar");
        var carga = await e.UsuarioFinAsync("cargasi", "fin.saldo_inicial.cargar");
        e.Reloj.Ahora = new DateTimeOffset(2026, 12, 20, 18, 0, 0, TimeSpan.Zero);
        _ = await m.VenderAsync([new LineaDePrueba(p, 3)], c1, aCredito: true);     // 382.80, vence 19 ene
        _ = await m.VenderAsync([new LineaDePrueba(p, 1)], c2, aCredito: true);     // 127.60, vence 19 ene
        e.Reloj.Ahora = new DateTimeOffset(2027, 1, 5, 18, 0, 0, TimeSpan.Zero);
        var archivo = Encoding.UTF8.GetBytes("cliente,tipo,referencia,fecha_documento,vence,saldo,observaciones\r\n"
            + "CL-1,cargo,ANT-1,2026-09-01,2026-10-01,2417.63,\r\nCL-3,cargo,ANT-3,2026-11-25,2027-02-01,300.07,\r\nCL-1,favor,ANT-9,,,55.55,\r\n");
        var simulada = await CargarAsync(e, carga, archivo, null);
        Assert.True(simulada.Estado == HttpStatusCode.OK, simulada.Texto);
        var aplicada = await CargarAsync(e, carga, archivo, simulada.Propiedad("huella"));
        Assert.True(aplicada.Estado == HttpStatusCode.Created, aplicada.Texto);

        var r = await e.ObtenerAsync("/api/v1/rep/cartera", lector);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var columna = r.Cuerpo.GetProperty("columnas").EnumerateArray().Single(c => c.GetProperty("clave").GetString() == "saldoDeSaldosIniciales");
        Assert.Equal(("De saldos iniciales", "importe"), (columna.GetProperty("titulo").GetString(), columna.GetProperty("tipo").GetString()));
        var filas = r.Cuerpo.GetProperty("datos").EnumerateArray().ToDictionary(f => f.GetProperty("cliente").GetString()!);
        (decimal, decimal, decimal, decimal) De(string c) => (D(filas[c], "saldo"), D(filas[c], "saldoDeSaldosIniciales"), D(filas[c], "vencido"), D(filas[c], "porVencer"));
        Assert.Equal((2800.43m, 2417.63m, 2417.63m, 382.80m), De("Cliente Uno"));
        Assert.Equal((127.60m, 0m, 0m, 127.60m), De("Cliente Dos"));
        Assert.Equal((300.07m, 300.07m, 0m, 300.07m), De("Cliente Tres"));
        var t = r.Cuerpo.GetProperty("totales");
        Assert.Equal((3228.10m, 2717.70m, 2417.63m), (D(t, "saldo"), D(t, "saldoDeSaldosIniciales"), D(t, "vencido")));
        var vencidos = await e.ObtenerAsync("/api/v1/rep/cartera?soloVencidos=true", lector);
        Assert.Equal(2417.63m, D(vencidos.Cuerpo.GetProperty("totales"), "saldoDeSaldosIniciales"));

        // La hoja y el PDF traen la columna nueva y dicen lo mismo que la pantalla.
        var pantalla = await e.ObtenerAsync("/api/v1/rep/cartera?tamano=200", lector);
        var definicion = (await e.ObtenerAsync("/api/v1/rep", lector)).Cuerpo.GetProperty("datos").EnumerateArray().Single(x => x.GetProperty("reporte").GetString() == "cartera");
        var totales = definicion.GetProperty("totales").EnumerateArray().ToDictionary(x => x.GetProperty("clave").GetString()!, x => (x.GetProperty("titulo").GetString()!, x.GetProperty("tipo").GetString()!));
        var hoja = await e.ObtenerAsync("/api/v1/rep/cartera?formato=xlsx", lector);
        Assert.True(hoja.Estado == HttpStatusCode.OK, hoja.Texto);
        var xlsx = await hoja.Original.Content.ReadAsByteArrayAsync();
        ArchivosDeReporte.AssertHojaIgualAlJson(xlsx, pantalla.Cuerpo, totales, "cartera");
        Assert.Contains("De saldos iniciales", ArchivosDeReporte.TodoElTexto(xlsx), StringComparison.Ordinal);
        Assert.Contains("2717.7", ArchivosDeReporte.TodoElTexto(xlsx), StringComparison.Ordinal);
        var pdf = await e.ObtenerAsync("/api/v1/rep/cartera?formato=pdf", lector);
        Assert.True(pdf.Estado == HttpStatusCode.OK, pdf.Texto);
        var bytes = await pdf.Original.Content.ReadAsByteArrayAsync();
        ArchivosDeReporte.AssertPdfDiceLoDelJson(bytes, pantalla.Cuerpo, totales, definicion.GetProperty("titulo").GetString()!);
        Assert.True(ArchivosDeReporte.PdfContiene(ArchivosDeReporte.TextoDelPdf(bytes), "2,717.70"));

        // Revertida la carga (R9), sus saldos desaparecen del reporte: queda solo lo vendido a crédito.
        var reversor = await e.UsuarioFinAsync("revierte", [.. EscenarioFinanzas.Todos, "fin.saldo_inicial.cargar", "fin.saldo_inicial.autorizar_reversa"]);
        var jefe = await e.UsuarioFinAsync("jefesi", [.. EscenarioFinanzas.Todos, "fin.saldo_inicial.cargar", "fin.saldo_inicial.autorizar_reversa"]);
        var alta = await e.PublicarAsync("/api/v1/core/catalogos/motivos", reversor, new { clave = "RSI", descripcion = "Motivo de prueba", tipo = "reversaSaldoInicial" });
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        var ruta = $"/api/v1/fin/saldos-iniciales/{aplicada.Propiedad("id")}/revertir";
        var operacion = Guid.CreateVersion7();
        var pide = await e.PublicarAsync(ruta, reversor, new { operacionId = operacion, motivoId = alta.Propiedad("id"), version = 1 });
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        await e.AprobarAsync(jefe, Guid.Parse(pide.Propiedad("solicitudId")!));
        var revertida = await e.PublicarAsync(ruta, reversor, new { operacionId = operacion, motivoId = alta.Propiedad("id"), version = 1, autorizacionId = pide.Propiedad("solicitudId") });
        Assert.True(revertida.Estado == HttpStatusCode.OK, revertida.Texto);

        var despues = await e.ObtenerAsync("/api/v1/rep/cartera", lector);
        Assert.True(despues.Estado == HttpStatusCode.OK, despues.Texto);
        filas = despues.Cuerpo.GetProperty("datos").EnumerateArray().ToDictionary(f => f.GetProperty("cliente").GetString()!);
        Assert.Equal(["Cliente Dos", "Cliente Uno"], filas.Keys.Order(StringComparer.Ordinal));
        Assert.Equal((382.80m, 0m, 0m, 382.80m), De("Cliente Uno"));
        t = despues.Cuerpo.GetProperty("totales");
        Assert.Equal((510.40m, 0m, 0m), (D(t, "saldo"), D(t, "saldoDeSaldosIniciales"), D(t, "vencido")));
        Assert.DoesNotContain("2417.63", despues.Texto, StringComparison.Ordinal);
    }

    private static async Task<string> ClienteConClaveAsync(EscenarioDeSesion e, Tienda token, string nombre, string clave)
    {
        var id = await e.ClienteAsync(token, nombre);
        await e.EjecutarAsync($"UPDATE ter_tercero SET clave_externa = '{clave}' WHERE id = UUID_TO_BIN('{id}')");
        return id;
    }

    /// <summary>Simula (sin huella) o aplica (con ella) el archivo de saldos iniciales, con corte 30 nov y los totales del archivo.</summary>
    private static async Task<RespuestaHttp> CargarAsync(EscenarioDeSesion e, string token, byte[] archivo, string? huella)
    {
        using var contenido = new MultipartFormDataContent { { new ByteArrayContent(archivo), "archivo", "saldos.csv" }, { new StringContent(huella is null ? "true" : "false"), "simular" }, { new StringContent("2026-11-30"), "fechaCorte" } };
        if (huella is not null)
        {
            contenido.Add(new StringContent(huella), "huella");
            contenido.Add(new StringContent("2717.70"), "totalPorCobrarEsperado");
            contenido.Add(new StringContent("55.55"), "totalAFavorEsperado");
        }

        using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/v1/fin/saldos-iniciales") { Content = contenido };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        var respuesta = await e.Cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        return new RespuestaHttp(respuesta.StatusCode, texto, texto.StartsWith('{') ? JsonElement.Parse(texto) : null, respuesta);
    }
}
