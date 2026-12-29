using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Caja.Contratos;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Aplicacion;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>
/// IT-1245: descuento por liquidación del adeudo total (SPEC-FIN-001 §15, DEC-339; AC-FIN-08 a 11). Cobro por caja, autorización, reversa, cancelación y devolución reales, contra MySQL.
/// Datos ficticios y literales propios (L4).
/// </summary>
public sealed class DescuentoPorLiquidacionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Accion = "fin.abono.autorizar_descuento";

    private static readonly string[] PermisosDeAbonador = [.. EscenarioCaja.PermisosDeSupervisor, PermisosDeCaja.CobroRegistrar, PermisosDeFinanzas.AbonoRegistrar];

    private sealed record Contexto(MarcoDeCobro M, string Fin, string Supervisor, string Abonador, string Abonador2, string Cliente, string Turno)
    {
        public EscenarioDeSesion E => M.E;
    }

    /// <summary>Un cliente con línea y dos cajas abiertas (fondo 100). Los documentos los pone cada prueba, del más antiguo al más reciente.</summary>
    private async Task<(Contexto C, Guid[] Documentos)> PrepararAsync(params decimal[] saldos)
    {
        var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var fin = await e.UsuarioFinAsync("finanzas");
        await e.SerieDeAbonosAsync(fin);
        var supervisor = await e.UsuarioFinAsync("autoriza", "fin.abono.autorizar_descuento", "fin.abono.autorizar_reversa");
        var abonador = await e.ConPermisosAsync("abonador", PermisosDeAbonador);
        var abonador2 = await e.ConPermisosAsync("abonador2", [.. PermisosDeAbonador, "fin.abono.autorizar_descuento"]);
        var cliente = await e.LineaOkAsync(fin, await e.ClienteAsync(fin, "Transportes Ficticios del Bajío"), 100_000m, 30);
        var turno = await m.TurnoAbiertoAsync(abonador, m.Caja1, 100m);
        _ = await m.TurnoAbiertoAsync(abonador2, m.Caja2, 100m);
        var c = new Contexto(m, fin, supervisor, abonador, abonador2, cliente, turno);
        return (c, await DocumentosAsync(c, cliente, 1, saldos));
    }

    private static async Task<Guid[]> DocumentosAsync(Contexto c, string cliente, int primerFolio, params decimal[] saldos)
    {
        var ids = new List<Guid>();
        for (var i = 0; i < saldos.Length; i++)
        {
            ids.Add((await c.E.VentaConFolioAsync(c.Fin, cliente, saldos[i], primerFolio + i, fecha: c.E.Reloj.Ahora.AddDays(i - saldos.Length))).DocumentoPorCobrarId);
        }

        return [.. ids];
    }

    private static object Descuento(string? tipo, decimal? valor) => new { tipo, valor };

    private static object[] Completas(params (Guid Documento, decimal Importe)[] partes) => [.. partes.Select(p => new { documentoPorCobrarId = p.Documento, importe = p.Importe })];

    /// <summary>El cuerpo de la pantalla: <c>autorizacionId</c> va al nivel del cobro.</summary>
    private static object Cuerpo(
        Contexto c, Guid abonoId, IEnumerable<object> pagos, object? descuento, object[]? aplicaciones = null, string? excedente = null, string? autorizacion = null, string? tercero = null) =>
        new { documentoTipo = "fin.abono", documentoId = abonoId, pagos = pagos.ToList(), autorizacionId = autorizacion, abono = new { terceroId = tercero ?? c.Cliente, aplicaciones, excedente, descuento } };

    private static Task<RespuestaHttp> CobrarAsync(Contexto c, object cuerpo, string? token = null, string? clave = null) =>
        c.E.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/cobros", token ?? c.Abonador, cuerpo, clave ?? "dl-" + Guid.NewGuid());

    /// <summary>Pide el descuento (428), el supervisor lo aprueba y devuelve la autorización.</summary>
    private static async Task<string> AutorizarAsync(Contexto c, object cuerpoSinAutorizacion, string? token = null, string? clave = null)
    {
        var pide = await CobrarAsync(c, cuerpoSinAutorizacion, token, clave);
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        Assert.Equal(Accion, pide.Propiedad("accion"));
        var id = pide.Propiedad("solicitudId")!;
        await c.E.AprobarAsync(c.Supervisor, Guid.Parse(id));
        return id;
    }

    private static async Task<(RespuestaHttp Respuesta, Guid AbonoId, string Autorizacion)> LiquidarAsync(
        Contexto c, decimal cobro, object descuento, object[]? aplicaciones = null, string? excedente = null)
    {
        var abonoId = Guid.CreateVersion7();
        object[] pagos = [MarcoDeCobro.Pago("efectivo", cobro)];
        var clave = "dl-" + Guid.NewGuid();

        // La pantalla reenvía con la misma clave de idempotencia y la autorización.
        var autorizacion = await AutorizarAsync(c, Cuerpo(c, abonoId, pagos, descuento, aplicaciones, excedente), clave: clave);
        var r = await CobrarAsync(c, Cuerpo(c, abonoId, pagos, descuento, aplicaciones, excedente, autorizacion), clave: clave);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return (r, abonoId, autorizacion);
    }

    private static async Task<decimal> FilaAsync(Contexto c, Guid documento, string tipo) =>
        await c.E.ConsultarEscalarAsync<decimal>($"SELECT COALESCE(SUM(importe), 0) FROM fin_abono_aplicacion WHERE documento_cobrar_id = UUID_TO_BIN('{documento}') AND tipo = '{tipo}'");

    /// <summary>Todo el contenido de lo que un cobro escribe. De la bitácora y la bandeja se excluye lo de la propia solicitud de autorización, que sí nace.</summary>
    private static async Task<string> FotoAsync(EscenarioDeSesion e)
    {
        var tablas = (await e.ConsultarEscalarAsync<string>(
            "SELECT GROUP_CONCAT(table_name ORDER BY table_name) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name LIKE 'fin\\_%'")).Split(',');
        Assert.Contains("fin_abono_aplicacion", tablas);
        var foto = new System.Text.StringBuilder();
        foreach (var tabla in tablas.Concat(["pos_pago", "pos_abono_cobrado", "ven_devolucion"]))
        {
            foto.Append(tabla).AppendLine(":").Append(await e.VolcarAsync(tabla));
        }

        foto.Append(await e.ContarAsync("syn_bandeja_salida", "tipo NOT LIKE 'core.autorizacion%'")).Append('|');
        foto.Append(await e.ContarAsync("core_bitacora", "entidad <> 'autorizacion'"));
        return foto.ToString();
    }

    private static async Task AssertLibroCuadradoAsync(EscenarioDeSesion e)
    {
        await e.AssertSaldosIgualesALosMovimientosAsync();
        var diaria = await e.EnOperacionAsync(s => s.GetRequiredService<TareasDeFinanzas>().VerificarSaldosAsync(CancellationToken.None));
        Assert.True(diaria.Sum(v => v.SaldosRevisados) > 0);
        Assert.Equal(0, diaria.Sum(v => v.Diferencias));
        var comprobaciones = await e.EnOperacionAsync(s => s.GetServices<IVerificacionDeDatos>().Single(v => v.Modulo == "fin").ComprobarAsync(CancellationToken.None));
        Assert.All(comprobaciones, x => Assert.True(x.Pasa, x.ToString()));
    }

    private static decimal D(JsonElement e, string propiedad) => e.GetProperty(propiedad).GetDecimal();

    private static string Campo(RespuestaHttp r) => r.Cuerpo.GetProperty("detalle")[0].GetProperty("campo").GetString()!;

    [Fact(Timeout = 300_000)]
    public async Task AC_FIN_08_y_11_liquidar_con_un_monto_deja_los_documentos_en_cero_y_la_caja_solo_cuenta_el_dinero()
    {
        var (c, docs) = await PrepararAsync(500m, 300m);
        using var m = c.M;
        var e = c.E;

        var (r, abonoId, autorizacion) = await LiquidarAsync(c, 700m, Descuento("monto", 100m));

        // El 201: «aplicado» es solo el dinero; el descuento va aparte.
        Assert.Equal((700m, 0m), (D(r.Cuerpo, "aplicado"), D(r.Cuerpo, "cambio")));
        var abono = r.Cuerpo.GetProperty("abono");
        Assert.Equal((700m, 0m), (D(abono, "importe"), D(abono, "saldoRestanteDelCliente")));
        var descuento = abono.GetProperty("descuento");
        Assert.Equal(("monto", 100m, 100m, 800m, autorizacion), (descuento.GetProperty("tipo").GetString(), D(descuento, "valor"), D(descuento, "importe"), D(descuento, "saldoTotal"), descuento.GetProperty("autorizacionId").GetString()));
        var aplicaciones = abono.GetProperty("aplicaciones").EnumerateArray().ToList();
        Assert.Equal([(docs[0], 437.50m, 62.50m, 0m), (docs[1], 262.50m, 37.50m, 0m)], aplicaciones.Select(a => (a.GetProperty("documentoPorCobrarId").GetGuid(), D(a, "importe"), D(a, "descuento"), D(a, "saldoDespues"))));

        // El libro y el abono.
        Assert.Equal((62.50m, 37.50m), (await FilaAsync(c, docs[0], "descuento"), await FilaAsync(c, docs[1], "descuento")));
        Assert.Equal((437.50m, 262.50m), (await FilaAsync(c, docs[0], "abono"), await FilaAsync(c, docs[1], "abono")));
        Assert.Equal(4, await e.ContarAsync("fin_abono_aplicacion", $"origen_tipo = 'fin.abono' AND origen_id = UUID_TO_BIN('{abonoId}') AND compensa_a_id IS NULL"));
        Assert.Equal(2, await e.ContarAsync("fin_documento_cobrar", "estado = 'saldado' AND saldo = 0"));
        Assert.Equal(1, await e.ContarAsync("fin_abono", $"importe = 700 AND descuento_tipo = 'monto' AND descuento_valor = 100 AND descuento_importe = 100 AND descuento_autorizacion_id = UUID_TO_BIN('{autorizacion}')"));
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{autorizacion}') AND estado = 'usada'"));

        // R-DL-10: una entrada con lo otorgado y su autorización.
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'fin_abono' AND accion = 'descuento'"));
        using (var anotado = JsonDocument.Parse(await e.ConsultarEscalarAsync<string>("SELECT CAST(valores_nuevos AS CHAR) FROM core_bitacora WHERE entidad = 'fin_abono' AND accion = 'descuento'")))
        {
            var v = anotado.RootElement;
            Assert.Equal(("monto", 100m, 100m, 800m, 700m), (v.GetProperty("tipo").GetString(), D(v, "valor"), D(v, "descuento"), D(v, "saldo_total"), D(v, "a_cobrar")));
            Assert.Equal([62.50m, 37.50m], v.GetProperty("documentos").EnumerateArray().Select(x => D(x, "descuento")));
            Assert.Equal(autorizacion, v.GetProperty("autorizacion_id").GetString());
            Assert.NotEqual(Guid.Empty, v.GetProperty("autorizador_id").GetGuid());
        }

        // El evento lleva las cuatro filas, el descuento y la fila completa del abono para el central.
        using (var evento = JsonDocument.Parse(await e.ConsultarEscalarAsync<string>("SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = 'fin.abono.registrado'")))
        {
            var v = evento.RootElement;
            Assert.Equal(2, v.GetProperty("aplicaciones").EnumerateArray().Count(a => a.GetProperty("tipo").GetString() == "descuento"));
            Assert.Equal(2, v.GetProperty("documentos").GetArrayLength());
            Assert.Equal((700m, 100m), (D(v, "importe"), D(v.GetProperty("descuento"), "importe")));
            var fila = v.GetProperty("filas").GetProperty("fin_abono")[0];
            Assert.Equal(("monto", 100m, 100m, autorizacion), (fila.GetProperty("descuento_tipo").GetString(), D(fila, "descuento_valor"), D(fila, "descuento_importe"), fila.GetProperty("descuento_autorizacion_id").GetString()));
        }

        // Consultas: el detalle da una fila por renglón del libro, con su tipo.
        var detalle = await e.ObtenerAsync($"/api/v1/fin/abonos/{abonoId}", c.Abonador);
        Assert.Equal(700m, D(detalle.Cuerpo, "importe"));
        Assert.Equal(100m, D(detalle.Cuerpo.GetProperty("descuento"), "importe"));
        var filas = detalle.Cuerpo.GetProperty("aplicaciones").EnumerateArray().Select(a => (a.GetProperty("tipo").GetString(), D(a, "importe"))).OrderBy(x => x.Item2).ToList();
        Assert.Equal([("descuento", 37.50m), ("descuento", 62.50m), ("abono", 262.50m), ("abono", 437.50m)], filas);
        var cuenta = await e.ObtenerAsync($"/api/v1/fin/por-cobrar/estado-cuenta/{c.Cliente}", c.Fin);
        var movimientos = cuenta.Cuerpo.GetProperty("movimientos").EnumerateArray().Where(x => x.GetProperty("tipo").GetString() == "descuento").ToList();
        Assert.Equal(100m, movimientos.Sum(x => D(x, "abono")));
        Assert.All(movimientos, x => Assert.Equal((r.Propiedad("folio"), 0m), (x.GetProperty("referencia").GetString(), D(x, "cargo"))));
        Assert.Equal(0m, D(cuenta.Cuerpo, "saldoFinal"));

        // El comprobante sale de la copia; una copia anterior a esta iteración se lee igual, sin descuento.
        var comprobante = (await e.ObtenerAsync($"/api/v1/pos/comprobantes/{abonoId}", c.Abonador)).Cuerpo.GetProperty("abono");
        Assert.Equal((700m, 100m, "monto"), (D(comprobante, "importe"), D(comprobante.GetProperty("descuento"), "importe"), comprobante.GetProperty("descuento").GetProperty("tipo").GetString()));
        Assert.Equal([62.50m, 37.50m], comprobante.GetProperty("aplicaciones").EnumerateArray().Select(a => D(a, "descuento")));
        Assert.DoesNotContain("otorgado", comprobante.GetRawText(), StringComparison.Ordinal);
        await e.EjecutarAsync($"UPDATE pos_abono_cobrado SET aplicaciones = '[{{\"documentoPorCobrarId\":\"{docs[0]}\",\"folio\":\"S1V-0001\",\"importe\":500.00,\"saldoDespues\":0.00}}]'");
        var vieja = (await e.ObtenerAsync($"/api/v1/pos/comprobantes/{abonoId}", c.Abonador)).Cuerpo.GetProperty("abono");
        Assert.False(vieja.TryGetProperty("descuento", out _));
        Assert.Equal((500m, 0m), (D(vieja.GetProperty("aplicaciones")[0], "importe"), D(vieja.GetProperty("aplicaciones")[0], "descuento")));

        // La caja: un solo pago por lo cobrado, y el corte espera el fondo más el dinero, no el descuento.
        Assert.Equal(1, await e.ContarAsync("pos_pago"));
        Assert.Equal(700m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(importe - cambio) FROM pos_pago"));
        await AssertLibroCuadradoAsync(e);
        var corte = await e.CorteAsync(c.Abonador, c.Turno, 1, 800m);
        Assert.True(corte.Estado == HttpStatusCode.Created, corte.Texto);
        Assert.Equal(800m, corte.Cuerpo.GetProperty("corte").GetProperty("esperado").Importe("efectivo"));
        foreach (var tabla in new[] { "fis_comprobante", "fis_cola", "fis_bitacora" })
        {
            Assert.Equal(0, await e.ContarAsync(tabla));
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_FIN_08_el_porcentaje_se_calcula_sobre_el_total_y_los_centavos_van_al_mas_antiguo()
    {
        var (c, docs) = await PrepararAsync(500m, 300m);
        using var m = c.M;
        var (diez, _, _) = await LiquidarAsync(c, 720m, Descuento("porcentaje", 10m));
        Assert.Equal((80m, 720m), (D(diez.Cuerpo.GetProperty("abono").GetProperty("descuento"), "importe"), D(diez.Cuerpo, "aplicado")));
        Assert.Equal((50m, 30m), (await FilaAsync(c, docs[0], "descuento"), await FilaAsync(c, docs[1], "descuento")));

        // 0.30 al 15 % son 0.045: 0.05, no 0.06 (por documento) ni 0.04 (a la baja o al par).
        var chicos = await DocumentosAsync(c, c.Cliente, 3, 0.10m, 0.10m, 0.10m);
        var (quince, _, _) = await LiquidarAsync(c, 0.25m, Descuento("porcentaje", 15m));
        Assert.Equal((0.05m, 0.25m), (D(quince.Cuerpo.GetProperty("abono").GetProperty("descuento"), "importe"), D(quince.Cuerpo, "aplicado")));
        Assert.Equal((0.03m, 0.01m, 0.01m), (await FilaAsync(c, chicos[0], "descuento"), await FilaAsync(c, chicos[1], "descuento"), await FilaAsync(c, chicos[2], "descuento")));

        // Con aplicaciones, pedidas del más reciente al más antiguo: el centavo es del más antiguo, no del primero que se pidió.
        var tres = await DocumentosAsync(c, c.Cliente, 6, 100m, 100m, 100m);
        _ = await LiquidarAsync(c, 200m, Descuento("monto", 100m), Completas((tres[2], 100m), (tres[1], 100m), (tres[0], 100m)));
        Assert.Equal((33.34m, 33.33m, 33.33m), (await FilaAsync(c, tres[0], "descuento"), await FilaAsync(c, tres[1], "descuento"), await FilaAsync(c, tres[2], "descuento")));

        Assert.Equal(0, await c.E.ContarAsync("fin_documento_cobrar", "saldo <> 0 OR estado <> 'saldado'"));
        await AssertLibroCuadradoAsync(c.E);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_FIN_09_sin_autorizacion_es_428_por_el_descuento_y_no_se_escribe_nada()
    {
        var (c, _) = await PrepararAsync(500m, 300m);
        using var m = c.M;
        var antes = await FotoAsync(c.E);

        var pide = await CobrarAsync(c, Cuerpo(c, Guid.CreateVersion7(), [MarcoDeCobro.Pago("efectivo", 720m)], Descuento("porcentaje", 10m)));

        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        Assert.Equal(("requiere-autorizacion", Accion, "importe"), (pide.Tipo, pide.Propiedad("accion"), pide.Propiedad("unidad")));
        Assert.Equal((80m, 0m), (D(pide.Cuerpo, "valorSolicitado"), D(pide.Cuerpo, "limiteUsuario")));
        Assert.True(pide.Cuerpo.GetProperty("motivoRequerido").GetBoolean());
        var detalles = pide.Cuerpo.GetProperty("detalles").EnumerateArray().Select(x => x.GetProperty("valor").GetString()).ToList();
        Assert.Equal(["Transportes Ficticios del Bajío", "800.00", "10.00 %", "80.00", "720.00", "2"], detalles);
        Assert.Equal(antes, await FotoAsync(c.E));
        Assert.Equal(1, await c.E.ContarAsync("core_autorizacion", $"accion = '{Accion}' AND estado = 'pendiente' AND documento_tipo = 'fin.abono'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_FIN_09_BR_CORE_004_la_autorizacion_solo_sirve_para_lo_que_se_autorizo()
    {
        var (c, docs) = await PrepararAsync(500m, 500m);
        using var m = c.M;
        var e = c.E;
        var otroCliente = await e.LineaOkAsync(c.Fin, await e.ClienteAsync(c.Fin, "Otra Flotilla Ficticia"), 10_000m, 30);
        _ = await DocumentosAsync(c, otroCliente, 10, 500m);
        var abonoId = Guid.CreateVersion7();
        object[] Pago(decimal importe) => [MarcoDeCobro.Pago("efectivo", importe)];
        var primero = Completas((docs[0], 500m));

        // Autorizado: 10 % (50.00) del primer documento.
        var autorizacion = await AutorizarAsync(c, Cuerpo(c, abonoId, Pago(450m), Descuento("porcentaje", 10m), primero));
        var antes = await FotoAsync(e);
        (string Caso, object Cuerpo)[] ajenos =
        [
            ("otro importe", Cuerpo(c, abonoId, Pago(440m), Descuento("monto", 60m), primero, autorizacion: autorizacion)),
            ("mismo importe pedido de otra forma", Cuerpo(c, abonoId, Pago(450m), Descuento("monto", 50m), primero, autorizacion: autorizacion)),
            ("otro documento con el mismo saldo", Cuerpo(c, abonoId, Pago(450m), Descuento("porcentaje", 10m), Completas((docs[1], 500m)), autorizacion: autorizacion)),
            ("otro cliente", Cuerpo(c, abonoId, Pago(450m), Descuento("porcentaje", 10m), autorizacion: autorizacion, tercero: otroCliente)),
            ("otro abono", Cuerpo(c, Guid.CreateVersion7(), Pago(450m), Descuento("porcentaje", 10m), primero, autorizacion: autorizacion)),
        ];
        foreach (var (caso, cuerpo) in ajenos)
        {
            var r = await CobrarAsync(c, cuerpo);
            Assert.True((r.Estado, r.Codigo) == (HttpStatusCode.UnprocessableEntity, "core.autorizacion.no_valida"), caso + ": " + r.Texto);
        }

        Assert.Equal(antes, await FotoAsync(e));
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{autorizacion}') AND estado = 'aprobada'"));

        // Dos documentos autorizados y, antes del reenvío, la otra caja abona a uno: el saldo ya no es el que se autorizó.
        var dos = Guid.CreateVersion7();
        var deLosDos = await AutorizarAsync(c, Cuerpo(c, dos, Pago(900m), Descuento("monto", 100m)));
        var otraCaja = await CobrarAsync(c, Cuerpo(c, Guid.CreateVersion7(), Pago(100m), null, Completas((docs[0], 100m))), c.Abonador2);
        Assert.True(otraCaja.Estado == HttpStatusCode.Created, otraCaja.Texto);
        antes = await FotoAsync(e);
        var conSaldoViejo = await CobrarAsync(c, Cuerpo(c, dos, Pago(800m), Descuento("monto", 100m), autorizacion: deLosDos));
        Assert.True((conSaldoViejo.Estado, conSaldoViejo.Codigo) == (HttpStatusCode.UnprocessableEntity, "core.autorizacion.no_valida"), conSaldoViejo.Texto);

        // Sin el identificador tampoco se toma la que había: pide otra.
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await CobrarAsync(c, Cuerpo(c, dos, Pago(800m), Descuento("monto", 100m)))).Estado);
        Assert.Equal(antes, await FotoAsync(e));
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{deLosDos}') AND estado = 'aprobada'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_FIN_09_R_DL_1_un_descuento_que_deja_saldo_vivo_o_un_valor_fuera_de_regla_se_rechaza_sin_pedir_autorizacion()
    {
        var (c, docs) = await PrepararAsync(500m, 300m);
        using var m = c.M;
        var e = c.E;
        var chico = await e.LineaOkAsync(c.Fin, await e.ClienteAsync(c.Fin, "Cliente Ficticio Chico"), 10_000m, 30);
        _ = await DocumentosAsync(c, chico, 20, 10m);
        var sinDeuda = await e.LineaOkAsync(c.Fin, await e.ClienteAsync(c.Fin, "Cliente Ficticio sin Deuda"), 10_000m, 30);
        var antes = await FotoAsync(e);
        Task<RespuestaHttp> Probar(decimal cobro, object descuento, object[]? aplicaciones = null, string? excedente = null, string? tercero = null) =>
            CobrarAsync(c, Cuerpo(c, Guid.CreateVersion7(), [MarcoDeCobro.Pago("efectivo", cobro)], descuento, aplicaciones, excedente, tercero: tercero));

        // Caso 5: una aplicación por menos que el saldo, y un cobro menor que lo que hay que cobrar.
        foreach (var r in new[]
        {
            await Probar(700m, Descuento("monto", 100m), Completas((docs[0], 400m), (docs[1], 300m))),
            await Probar(699.99m, Descuento("monto", 100m)),
        })
        {
            Assert.True((r.Estado, r.Codigo) == (HttpStatusCode.UnprocessableEntity, "fin.abono.descuento_no_liquida"), r.Texto);
            Assert.Equal((800m, 100m, 700m), (D(r.Cuerpo, "saldoTotal"), D(r.Cuerpo, "descuento"), D(r.Cuerpo, "aCobrar")));
        }

        // Más de lo que hay que cobrar, sin decir qué hacer con lo que sobra; y sin adeudo no hay nada que descontar.
        var mayor = await Probar(700.01m, Descuento("monto", 100m));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "fin.abono.excede_adeudo"), (mayor.Estado, mayor.Codigo));
        var nada = await Probar(50m, Descuento("monto", 10m), tercero: sinDeuda);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "fin.abono.sin_adeudo"), (nada.Estado, nada.Codigo));

        // Caso 6: cada dato fuera de regla dice su campo.
        const string Valor = "abono.descuento.valor";
        (string Caso, RespuestaHttp R, string Campo)[] invalidos =
        [
            ("100 %", await Probar(1m, Descuento("porcentaje", 100m)), Valor),
            ("0 %", await Probar(800m, Descuento("porcentaje", 0m)), Valor),
            ("100.5 %", await Probar(1m, Descuento("porcentaje", 100.5m)), Valor),
            ("tres decimales", await Probar(700m, Descuento("porcentaje", 10.123m)), Valor),
            ("sin valor", await Probar(700m, Descuento("monto", null)), Valor),
            ("monto igual al saldo", await Probar(1m, Descuento("monto", 800m)), Valor),
            ("monto mayor que el saldo", await Probar(1m, Descuento("monto", 900m)), Valor),
            ("descuento que redondea a cero", await Probar(10m, Descuento("porcentaje", 0.01m), tercero: chico), Valor),
            ("excedente a saldo a favor", await Probar(750m, Descuento("monto", 100m), excedente: "saldoFavor"), "abono.excedente"),
            ("tipo desconocido", await Probar(700m, Descuento("regalo", 100m)), "abono.descuento.tipo"),
        ];
        foreach (var (caso, r, campo) in invalidos)
        {
            Assert.True((r.Estado, r.Codigo) == (HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), caso + ": " + r.Texto);
            Assert.True(campo == Campo(r), caso + ": " + r.Texto);
        }

        Assert.Equal(antes, await FotoAsync(e));
        Assert.Equal(0, await e.ContarAsync("core_autorizacion"));
    }

    [Fact(Timeout = 300_000)]
    public async Task R_DL_5_y_R_DL_9_con_cambio_el_abono_es_lo_cobrado_y_el_turno_solo_guarda_ese_dinero()
    {
        var (c, _) = await PrepararAsync(500m, 300m);
        using var m = c.M;
        var (r, _, _) = await LiquidarAsync(c, 750m, Descuento("monto", 100m), excedente: "cambio");
        Assert.Equal((700m, 50m), (D(r.Cuerpo, "aplicado"), D(r.Cuerpo, "cambio")));
        Assert.Equal(1, await c.E.ContarAsync("pos_pago", "importe = 750 AND cambio = 50"));
        Assert.Equal(1, await c.E.ContarAsync("fin_abono", "importe = 700 AND cambio = 50 AND descuento_importe = 100"));
        var corte = await c.E.CorteAsync(c.Abonador, c.Turno, 1, 800m);
        Assert.Equal(800m, corte.Cuerpo.GetProperty("corte").GetProperty("esperado").Importe("efectivo"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_FIN_10_revertir_el_abono_revierte_su_descuento_y_por_caja_solo_sale_lo_cobrado()
    {
        var (c, docs) = await PrepararAsync(500m, 300m);
        using var m = c.M;
        var e = c.E;
        var (cobrado, abonoId, _) = await LiquidarAsync(c, 700m, Descuento("monto", 100m));
        var motivo = await e.MotivoDeReversaAsync(c.Fin);
        var pago = cobrado.Cuerpo.GetProperty("pagos")[0].GetProperty("pagoId").GetString();
        var version = (await e.ObtenerAsync($"/api/v1/fin/abonos/{abonoId}", c.Abonador)).Cuerpo.GetProperty("version").GetInt32();
        var operacion = Guid.CreateVersion7();
        Task<RespuestaHttp> Revertir(decimal importe, string? autorizacion) =>
            e.ConClaveAsync(
                HttpMethod.Post, "/api/v1/pos/reembolsos", c.Abonador,
                new
                {
                    tipo = "abono",
                    abonoId,
                    operacionId = operacion,
                    motivoId = motivo,
                    version,
                    autorizacionIds = autorizacion is null ? null : new[] { autorizacion },
                    reembolsos = new[] { new { pagoId = Guid.CreateVersion7(), compensaAPagoId = pago, formaPagoId = "efectivo", importe } },
                },
                "rev-" + Guid.NewGuid());

        var pide = await Revertir(700m, null);
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        Assert.Equal(700m, D(pide.Cuerpo, "valorSolicitado"));
        await e.AprobarAsync(c.Supervisor, Guid.Parse(pide.Propiedad("solicitudId")!));

        // Devolver por caja también el descuento no se puede.
        Assert.NotEqual(HttpStatusCode.Created, (await Revertir(800m, pide.Propiedad("solicitudId"))).Estado);
        var hecha = await Revertir(700m, pide.Propiedad("solicitudId"));
        Assert.True(hecha.Estado == HttpStatusCode.Created, hecha.Texto);

        Assert.Equal((500m, 300m), (await e.SaldoAsync(docs[0]), await e.SaldoAsync(docs[1])));
        Assert.Equal(4, await e.ContarAsync("fin_abono_aplicacion", "tipo = 'reversa' AND compensa_a_id IS NOT NULL"));
        Assert.Equal(2, await e.ContarAsync("fin_abono_aplicacion r JOIN fin_abono_aplicacion o ON o.id = r.compensa_a_id AND o.tipo = 'descuento' AND o.importe = r.importe"));
        Assert.Equal(-700m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(importe) FROM pos_pago WHERE importe < 0"));
        using var evento = JsonDocument.Parse(await e.ConsultarEscalarAsync<string>("SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = 'fin.abono.revertido'"));
        Assert.Equal(4, evento.RootElement.GetProperty("aplicaciones").GetArrayLength());
        Assert.Equal(700m, D(evento.RootElement, "importe"));
        await AssertLibroCuadradoAsync(e);
    }

    [Fact(Timeout = 300_000)]
    public async Task NFR_INT_02_repetir_con_la_misma_clave_devuelve_lo_guardado_y_el_mismo_abono_con_otra_clave_es_409()
    {
        var (c, _) = await PrepararAsync(500m, 300m);
        using var m = c.M;
        var e = c.E;
        var abonoId = Guid.CreateVersion7();
        object[] pagos = [MarcoDeCobro.Pago("efectivo", 700m)];
        var autorizacion = await AutorizarAsync(c, Cuerpo(c, abonoId, pagos, Descuento("monto", 100m)));
        var cuerpo = Cuerpo(c, abonoId, pagos, Descuento("monto", 100m), autorizacion: autorizacion);
        var primero = await CobrarAsync(c, cuerpo, clave: "dl-igual");
        Assert.True(primero.Estado == HttpStatusCode.Created, primero.Texto);
        var antes = await FotoAsync(e);

        var repetido = await CobrarAsync(c, cuerpo, clave: "dl-igual");
        Assert.Equal(HttpStatusCode.Created, repetido.Estado);
        Assert.Equal(primero.Texto, repetido.Texto);
        var otroCuerpo = await CobrarAsync(c, Cuerpo(c, abonoId, pagos, Descuento("monto", 90m), autorizacion: autorizacion), clave: "dl-igual");
        Assert.True(otroCuerpo.Estado == HttpStatusCode.UnprocessableEntity, otroCuerpo.Texto);
        Assert.StartsWith("core.idempotencia", otroCuerpo.Codigo, StringComparison.Ordinal);
        var mismoAbono = await CobrarAsync(c, Cuerpo(c, abonoId, [MarcoDeCobro.Pago("efectivo", 700m)], Descuento("monto", 100m), autorizacion: autorizacion));
        Assert.Equal((HttpStatusCode.Conflict, "fin.abono.ya_registrado"), (mismoAbono.Estado, mismoAbono.Codigo));

        // El 409 trae el abono con su descuento y una aplicación por documento.
        var registro = mismoAbono.Cuerpo.GetProperty("abono");
        Assert.Equal(100m, D(registro.GetProperty("descuento"), "importe"));
        Assert.Equal([(437.50m, 62.50m, 0m), (262.50m, 37.50m, 0m)], registro.GetProperty("aplicaciones").EnumerateArray().Select(a => (D(a, "importe"), D(a, "descuento"), D(a, "saldoDespues"))).OrderByDescending(x => x.Item1));
        Assert.Equal(antes, await FotoAsync(e));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_FIN_004_dos_cajas_que_liquidan_con_descuento_a_la_vez_solo_una_pasa()
    {
        var (c, docs) = await PrepararAsync(500m, 300m);
        using var m = c.M;
        var e = c.E;
        var intentos = new List<(string Token, object Cuerpo)>();
        foreach (var token in new[] { c.Abonador, c.Abonador2 })
        {
            var abonoId = Guid.CreateVersion7();
            object[] pagos = [MarcoDeCobro.Pago("efectivo", 700m)];
            var autorizacion = await AutorizarAsync(c, Cuerpo(c, abonoId, pagos, Descuento("monto", 100m)), token);
            intentos.Add((token, Cuerpo(c, abonoId, pagos, Descuento("monto", 100m), autorizacion: autorizacion)));
        }

        // Con el candado del cliente retenido, las dos llegan a esperarlo: ninguna decidió con saldos leídos antes.
        List<Task<RespuestaHttp>> tareas;
        await using (var retenido = await CandadoDelClientePruebas.Retencion.TomarAsync(e, c.Cliente))
        {
            tareas = [.. intentos.Select(i => Task.Run(() => CobrarAsync(c, i.Cuerpo, i.Token)))];
            await CandadoDelClientePruebas.EsperarBloqueadasAsync(e, 2);
            await retenido.SoltarAsync();
        }

        var respuestas = await Task.WhenAll(tareas).WaitAsync(TimeSpan.FromSeconds(90));
        Assert.Equal(1, respuestas.Count(r => r.Estado == HttpStatusCode.Created));
        var perdedora = respuestas.Single(r => r.Estado != HttpStatusCode.Created);
        Assert.True((perdedora.Estado, perdedora.Codigo) == (HttpStatusCode.UnprocessableEntity, "fin.abono.sin_adeudo"), perdedora.Texto);
        Assert.Equal((0m, 0m), (await e.SaldoAsync(docs[0]), await e.SaldoAsync(docs[1])));
        Assert.Equal(100m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(importe) FROM fin_abono_aplicacion WHERE tipo = 'descuento'"));
        Assert.Equal(1, await e.ContarAsync("pos_pago"));
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", "estado = 'usada'"));
        await AssertLibroCuadradoAsync(e);
    }

    [Fact(Timeout = 300_000)]
    public async Task R_DL_12_un_documento_de_otra_empresa_no_existe_y_la_empresa_del_cuerpo_se_ignora()
    {
        var (c, docs) = await PrepararAsync(500m, 300m);
        using var m = c.M;
        var e = c.E;
        var ajeno = Guid.CreateVersion7();
        await e.EjecutarAsync(
            "INSERT INTO fin_documento_cobrar (id, empresa_id, sucursal_id, tercero_id, documento_venta_id, fecha_documento, importe, saldo, vence, estado, creado_en) "
            + $"SELECT UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalDeOtraEmpresaId}'), tercero_id, UUID_TO_BIN('{Guid.CreateVersion7()}'), fecha_documento, importe, saldo, vence, estado, creado_en "
            + $"FROM fin_documento_cobrar WHERE id = UUID_TO_BIN('{docs[0]}')");
        var antes = await FotoAsync(e);
        Task<RespuestaHttp> Probar(Guid documento) =>
            CobrarAsync(c, Cuerpo(c, Guid.CreateVersion7(), [MarcoDeCobro.Pago("efectivo", 450m)], Descuento("monto", 50m), Completas((documento, 500m))));

        var deOtra = await Probar(ajeno);
        var inexistente = await Probar(Guid.CreateVersion7());
        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (deOtra.Estado, deOtra.Codigo));
        Assert.Equal((inexistente.Estado, inexistente.Codigo, inexistente.Propiedad("mensaje")), (deOtra.Estado, deOtra.Codigo, deOtra.Propiedad("mensaje")));
        Assert.Equal(0, await e.ContarAsync("core_autorizacion"));

        // Empresa y sucursal en el cuerpo no cambian nada: la solicitud es de la sesión.
        var conEmpresa = await CobrarAsync(
            c,
            new
            {
                documentoTipo = "fin.abono",
                documentoId = Guid.CreateVersion7(),
                pagos = new[] { MarcoDeCobro.Pago("efectivo", 700m) },
                empresaId = EscenarioDeSesion.OtraEmpresaId,
                sucursalId = EscenarioDeSesion.SucursalDeOtraEmpresaId,
                abono = new { terceroId = c.Cliente, empresaId = EscenarioDeSesion.OtraEmpresaId, descuento = Descuento("monto", 100m) },
            });
        Assert.True(conEmpresa.Estado == HttpStatusCode.PreconditionRequired, conEmpresa.Texto);
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", $"empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}') AND sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')"));
        Assert.Equal(1, await e.ContarAsync("core_autorizacion"));
        Assert.Equal(antes, await FotoAsync(e));
    }

    [Fact(Timeout = 300_000)]
    public async Task R_DL_8_solo_autoriza_quien_tiene_el_permiso_y_nadie_se_autoriza_a_si_mismo()
    {
        var (c, _) = await PrepararAsync(500m, 300m);
        using var m = c.M;
        var e = c.E;
        var abonoId = Guid.CreateVersion7();
        object[] pagos = [MarcoDeCobro.Pago("efectivo", 700m)];

        // Pide la segunda caja, que además tiene el permiso de autorizar: no le sirve para lo suyo (autoautorización apagada). «finanzas» no lo tiene.
        var pide = await CobrarAsync(c, Cuerpo(c, abonoId, pagos, Descuento("monto", 100m)), c.Abonador2);
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        var solicitud = pide.Propiedad("solicitudId");
        foreach (var token in new[] { c.Abonador2, c.Fin })
        {
            var negada = await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", token, new { motivo = "prueba" });
            Assert.False(negada.Original.IsSuccessStatusCode, negada.Texto);
        }

        // Sin aprobar no sirve.
        Assert.Equal("core.autorizacion.no_valida", (await CobrarAsync(c, Cuerpo(c, abonoId, pagos, Descuento("monto", 100m), autorizacion: solicitud), c.Abonador2)).Codigo);
        Assert.Equal(0, await e.ContarAsync("fin_abono"));
        await e.AprobarAsync(c.Supervisor, Guid.Parse(solicitud!));
        var r = await CobrarAsync(c, Cuerpo(c, abonoId, pagos, Descuento("monto", 100m), autorizacion: solicitud), c.Abonador2);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
    }

    /// <summary>Ventas a crédito reales de VEN, liquidadas con descuento por el contrato de FIN.</summary>
    private sealed record CasoDeVenta(MundoDeCorrecciones M, string Cliente, string[] Ventas, Guid Abono, string Supervisor, string Motivo);

    private async Task<CasoDeVenta> VentasLiquidadasAsync(decimal descuento, params decimal[] piezas)
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var producto = await m.E.ProductoAsync(m.T, "LIQ-1", 100m, existencia: 50m, costo: 40m);
        var cliente = await m.E.LineaOkAsync(m.AdminFin, await m.E.ClienteAsync(m.T, "Cliente ficticio que liquida"), 5_000m, 30);
        await m.E.SerieDeAbonosAsync(m.T.Admin);
        var supervisor = await m.E.UsuarioFinAsync("autorizaliq", "fin.abono.autorizar_descuento", "fin.abono.autorizar_reversa");
        var motivo = await m.E.MotivoDeReversaAsync(m.AdminFin);
        var ventas = new List<string>();
        foreach (var p in piezas)
        {
            ventas.Add(await m.VenderAsync([new(producto, p)], cliente, aCredito: true));
        }

        var comando = new RegistrarAbonoComando(
            Guid.CreateVersion7(), Guid.Parse(cliente), null, null, null, (piezas.Sum() * 100m) - descuento, 0m, [Guid.CreateVersion7()], Guid.CreateVersion7(), m.E.Reloj.Ahora, new DescuentoSolicitado("monto", descuento));
        var (_, solicitud) = await m.E.ConAutorizacionAsync(m.AdminFin, s => s.GetRequiredService<IAbonos>().RegistrarAsync(comando, CancellationToken.None));
        await m.E.AprobarAsync(supervisor, solicitud!.SolicitudId);
        var abonado = await m.E.ComoAsync(m.AdminFin, s => s.GetRequiredService<IAbonos>().RegistrarAsync(comando with { AutorizacionId = solicitud.SolicitudId }, CancellationToken.None));
        Assert.True(abonado.EsCorrecto, abonado.Error?.Codigo);
        return new CasoDeVenta(m, cliente, [.. ventas], comando.AbonoId, supervisor, motivo);
    }

    private static async Task<string> LineaDeAsync(MundoDeCorrecciones m, string documento) =>
        (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{documento}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;

    [Fact(Timeout = 300_000)]
    public async Task SPEC_FIN_001_15_7_cancelar_una_venta_liquidada_solo_pasa_a_saldo_a_favor_el_dinero_y_despues_el_abono_se_revierte()
    {
        var c = await VentasLiquidadasAsync(100m, 5m, 3m);
        using var e = c.M.E;
        Assert.Equal((0m, 0m), (await c.M.SaldoFinAsync(c.Ventas[0]), await c.M.SaldoFinAsync(c.Ventas[1])));

        var cancelada = await c.M.CancelarAutorizadaAsync(c.Ventas[0]);
        Assert.True((int)cancelada.Estado is 200 or 201, cancelada.Texto);
        Assert.Equal(0m, await c.M.SaldoFinAsync(c.Ventas[0]));
        Assert.Equal(1, await e.ContarAsync("fin_documento_cobrar", $"documento_venta_id = UUID_TO_BIN('{c.Ventas[0]}') AND estado = 'cancelado' AND saldo = 0"));
        Assert.Equal(437.50m, await c.M.SaldoFavorAsync(c.Cliente));
        await AssertLibroCuadradoAsync(e);

        // Repetir la cancelación contesta lo mismo: tampoco cuenta el descuento como dinero.
        var origen = await e.ConsultarEscalarAsync<string>("SELECT CONCAT(origen_tipo, '|', BIN_TO_UUID(origen_id)) FROM fin_abono_aplicacion WHERE tipo = 'cancelacion'");
        var repetida = await e.ComoAsync(c.M.AdminFin, s => s.GetRequiredService<ICredito>().CancelarDocumentoPorCobrarAsync(
            Guid.Parse(c.Ventas[0]), new OrigenDeOperacion(origen.Split('|')[0], Guid.Parse(origen.Split('|')[1])), CancellationToken.None));
        Assert.Equal(437.50m, repetida.Valor.ASaldoFavor);

        // La reversa salta lo que la cancelación ya compensó y retira el saldo a favor que generó.
        var reversa = await e.ReversaAutorizadaAsync(c.M.AdminFin, c.Supervisor, c.Abono, c.Motivo);
        Assert.True(reversa.EsCorrecto, reversa.Error?.Codigo);
        Assert.Equal(700m, reversa.Valor.ImporteRevertido);
        Assert.Equal((0m, 300m), (await c.M.SaldoFinAsync(c.Ventas[0]), await c.M.SaldoFinAsync(c.Ventas[1])));
        Assert.Equal(0m, await c.M.SaldoFavorAsync(c.Cliente));
        await AssertLibroCuadradoAsync(e);
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_FIN_001_15_7_una_devolucion_solo_convierte_en_saldo_a_favor_lo_abonado_en_dinero()
    {
        // 500.00 liquidados con 62.50 de descuento: 437.50 de dinero.
        var c = await VentasLiquidadasAsync(62.50m, 5m);
        using var e = c.M.E;
        var linea = await LineaDeAsync(c.M, c.Ventas[0]);
        var antes = await FotoAsync(e);

        var total = await c.M.DevolverAutorizadaAsync(c.Ventas[0], [EscenarioCorrecciones.Linea(linea, 5m)]);
        Assert.True((total.Estado, total.Codigo) == (HttpStatusCode.UnprocessableEntity, "fin.abono.descuento_no_convertible"), total.Texto);
        Assert.Equal(437.50m, D(total.Cuerpo, "importe"));
        Assert.Equal(antes, await FotoAsync(e));

        // Lo que cabe en el dinero sí se devuelve, y lo que queda convertible baja en eso.
        var parcial = await c.M.DevolverAutorizadaAsync(c.Ventas[0], [EscenarioCorrecciones.Linea(linea, 4m)]);
        Assert.True(parcial.Estado == HttpStatusCode.Created, parcial.Texto);
        Assert.Equal(400m, await c.M.SaldoFavorAsync(c.Cliente));
        var resto = await c.M.DevolverAutorizadaAsync(c.Ventas[0], [EscenarioCorrecciones.Linea(linea, 1m)]);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "fin.abono.descuento_no_convertible"), (resto.Estado, resto.Codigo));
        Assert.Equal(37.50m, D(resto.Cuerpo, "importe"));
        Assert.Equal(400m, await c.M.SaldoFavorAsync(c.Cliente));

        // Pedir más de lo que explican dinero y descuento juntos no es de este error: es una carrera, y la operación se repite.
        _ = await Assert.ThrowsAsync<OperacionGanadaPorOtraException>(() => e.ComoAsync(c.M.AdminFin, s => s.GetRequiredService<ICredito>().DeclararAbonosASaldoFavorAsync(
            Guid.Parse(c.Ventas[0]), 100.01m, new OrigenDeOperacion("ven.devolucion", Guid.CreateVersion7()), CancellationToken.None)));
    }
}
