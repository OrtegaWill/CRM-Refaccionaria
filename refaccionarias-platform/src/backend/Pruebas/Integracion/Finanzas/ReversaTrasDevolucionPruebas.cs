using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Caja.Contratos;
using Plataforma.Compartido;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Transversales;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>
/// IT-355 (H-45 A, DEC-219; BR-FIN-003 y BR-FIN-004): un abono que una devolución ya convirtió en saldo a favor no se revierte; si no, el cliente queda debiendo
/// mercancía que regresó y además conserva el saldo a favor. Venta, abono y devolución reales. Datos ficticios.
/// </summary>
public sealed class ReversaTrasDevolucionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Caso(MundoDeCorrecciones M, string Cliente, string Documento, Guid Abono, string Supervisor, string Motivo);

    /// <summary>Venta a crédito de 500 (5 piezas de 100) con uno o dos abonos, y después la devolución de <paramref name="piezas"/> (si no es cero) con saldo a favor.</summary>
    private async Task<Caso> PrepararAsync(decimal abono, decimal piezas, decimal segundoAbono = 0m)
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var producto = await m.E.ProductoAsync(m.T, "REV-1", 100m, existencia: 50m, costo: 40m);
        var cliente = await m.E.ClienteAsync(m.T, "Cliente ficticio de la reversa");
        _ = await m.E.LineaOkAsync(m.AdminFin, cliente, 5000m, 30);
        await m.E.SerieDeAbonosAsync(m.T.Admin);
        var supervisor = await m.E.UsuarioFinAsync("autorizareversa", PermisosDeFinanzas.AbonoAutorizarReversa);
        var motivo = await m.E.MotivoDeReversaAsync(m.AdminFin);
        var documento = await m.VenderAsync([new(producto, 5m)], cliente, aCredito: true);
        var abonoId = Guid.CreateVersion7();
        var abonado = await m.E.AbonarAsync(m.AdminFin, cliente, abono, aplicaciones: [new AplicacionDeAbonoSolicitada(await m.PorCobrarAsync(documento), abono)], abonoId: abonoId);
        Assert.True(abonado.EsCorrecto, abonado.Error?.Codigo);
        if (segundoAbono > 0m)
        {
            var otro = await m.E.AbonarAsync(m.AdminFin, cliente, segundoAbono, aplicaciones: [new AplicacionDeAbonoSolicitada(await m.PorCobrarAsync(documento), segundoAbono)]);
            Assert.True(otro.EsCorrecto, otro.Error?.Codigo);
        }

        if (piezas > 0m)
        {
            var devuelta = await m.DevolverAutorizadaAsync(documento, [EscenarioCorrecciones.Linea(await LineaDeAsync(m, documento), piezas)], "saldoFavor");
            Assert.True(devuelta.Estado == HttpStatusCode.Created, devuelta.Texto);
        }

        return new Caso(m, cliente, documento, abonoId, supervisor, motivo);
    }

    private static async Task<string> LineaDeAsync(MundoDeCorrecciones m, string documento) =>
        (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{documento}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;

    private static async Task AssertReversaRechazadaSinCambiosAsync(Caso c, decimal deuda, decimal favor, decimal convertido)
    {
        var r = await c.M.E.ReversaAutorizadaAsync(c.M.AdminFin, c.Supervisor, c.Abono, c.Motivo);
        Assert.False(r.EsCorrecto, $"La reversa pasó: deuda {await c.M.SaldoFinAsync(c.Documento)} y saldo a favor {await c.M.SaldoFavorAsync(c.Cliente)}.");
        Assert.Equal("fin.abono.devuelto_a_saldo_favor", r.Error!.Codigo);
        Assert.Equal(convertido, Assert.IsType<decimal>(r.Error.Datos!["importe"]));
        Assert.Equal(deuda, await c.M.SaldoFinAsync(c.Documento));
        Assert.Equal(favor, await c.M.SaldoFavorAsync(c.Cliente));
        Assert.Equal("vigente", await c.M.E.ConsultarEscalarAsync<string>($"SELECT estado FROM fin_abono WHERE id = UUID_TO_BIN('{c.Abono}')"));
    }

    [Theory(Timeout = 240_000)]
    [InlineData(500, 500)]
    [InlineData(300, 300)]
    public async Task BR_FIN_003_no_se_revierte_un_abono_que_una_devolucion_convirtio_entero_o_en_parte_en_saldo_a_favor(int abono, int favor)
    {
        var c = await PrepararAsync(abono, 5m);
        using var e = c.M.E;
        await AssertReversaRechazadaSinCambiosAsync(c, 0m, favor, favor);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_FIN_003_tampoco_se_revierte_si_ese_saldo_a_favor_ya_se_gasto()
    {
        var c = await PrepararAsync(500m, 5m);
        using var e = c.M.E;
        var gastado = await c.M.E.ComoAsync(c.M.AdminFin, s => s.GetRequiredService<ISaldosFavor>().AplicarAsync(Guid.Parse(c.Cliente), new OrigenDeOperacion("ven.documento", Guid.CreateVersion7()), 500m, CancellationToken.None));
        Assert.True(gastado.EsCorrecto, gastado.Error?.Codigo);
        await AssertReversaRechazadaSinCambiosAsync(c, 0m, 0m, 500m);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_FIN_003_si_la_devolucion_solo_bajo_el_adeudo_el_abono_si_se_revierte()
    {
        // Abono de 100 y devolución de 300: cabe en los 400 que se debían; nada pasa a saldo a favor.
        var c = await PrepararAsync(100m, 3m);
        using var e = c.M.E;
        var r = await c.M.E.ReversaAutorizadaAsync(c.M.AdminFin, c.Supervisor, c.Abono, c.Motivo);
        Assert.True(r.EsCorrecto, r.Error?.Codigo);
        Assert.Equal(200m, await c.M.SaldoFinAsync(c.Documento));
        Assert.Equal(0m, await c.M.SaldoFavorAsync(c.Cliente));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_FIN_003_con_dos_abonos_en_el_documento_se_bloquean_los_dos_aunque_lo_convertido_sea_menor_que_cada_uno()
    {
        // Abonos de 300 y 200; se devuelve una pieza de 100 de la venta ya pagada: 100 pasan a favor y no se distingue de qué abono (DEC-228).
        var c = await PrepararAsync(300m, 1m, segundoAbono: 200m);
        using var e = c.M.E;
        await AssertReversaRechazadaSinCambiosAsync(c, 0m, 100m, 100m);
        var segundo = Guid.Parse(await c.M.E.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM fin_abono WHERE importe = 200"));
        await AssertReversaRechazadaSinCambiosAsync(c with { Abono = segundo }, 0m, 100m, 100m);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_FIN_004_la_declaracion_toma_el_candado_del_cliente_y_repetirla_no_la_duplica()
    {
        var c = await PrepararAsync(500m, 0m);
        using var e = c.M.E;
        var origen = new OrigenDeOperacion("ven.devolucion", Guid.CreateVersion7());
        Task<Resultado<AbonosDeclarados>> Declarar() =>
            c.M.E.ComoAsync(c.M.AdminFin, s => s.GetRequiredService<ICredito>().DeclararAbonosASaldoFavorAsync(Guid.Parse(c.Documento), 120m, origen, CancellationToken.None));

        await using (var retenido = await CandadoDelClientePruebas.Retencion.TomarAsync(c.M.E, c.Cliente))
        {
            var tarea = Task.Run(Declarar);
            await CandadoDelClientePruebas.EsperarBloqueadasAsync(c.M.E, 1);
            Assert.False(tarea.IsCompleted, "La declaración terminó sin esperar el candado del cliente.");
            await retenido.SoltarAsync();
            var primera = await tarea.WaitAsync(TimeSpan.FromSeconds(60));
            Assert.True(primera.EsCorrecto, primera.Error?.Codigo);
        }

        var repetida = await Declarar();
        Assert.True(repetida.EsCorrecto, repetida.Error?.Codigo);
        Assert.Equal(1, await c.M.E.ContarAsync("fin_devolucion_de_abono"));
        await AssertReversaRechazadaSinCambiosAsync(c, 0m, 0m, 120m);
    }

    [Theory(Timeout = 240_000)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BR_FIN_003_una_devolucion_y_una_reversa_a_la_vez_nunca_dejan_deuda_junto_con_saldo_a_favor(bool primeroLaReversa)
    {
        var c = await PrepararAsync(500m, 0m);
        using var e = c.M.E;
        object[] lineas = [EscenarioCorrecciones.Linea(await LineaDeAsync(c.M, c.Documento), 5m)];
        var version = await c.M.VersionAsync(c.Documento);
        var devolucion = EscenarioVentas.NuevoId();
        var permisoDeDevolver = await c.M.AprobarSolicitudAsync(await c.M.DevolverAsync(c.Documento, version, lineas, "saldoFavor", devolucion));
        var reversa = Guid.CreateVersion7();
        var (_, solicitud) = await c.M.E.ConAutorizacionAsync(c.M.AdminFin, s => s.GetRequiredService<IAbonos>().RevertirAsync(
            c.Abono, Guid.Parse(c.Motivo), null, new OrigenDeOperacion("fin.abono", reversa), DateTimeOffset.UtcNow, CancellationToken.None));
        await c.M.E.AprobarAsync(c.Supervisor, solicitud!.SolicitudId);

        // Con el candado del cliente retenido las dos quedan esperando en el orden pedido; la devolución ya calculó con el adeudo en cero.
        Task<Resultado<AbonoRevertido>>? revertir = null;
        Task<RespuestaHttp>? devolver = null;
        await using (var retenido = await CandadoDelClientePruebas.Retencion.TomarAsync(c.M.E, c.Cliente))
        {
            void Revertir() => revertir = Task.Run(() => c.M.E.RevertirAsync(c.M.AdminFin, c.Abono, c.Motivo, solicitud.SolicitudId, reversa));
            void Devolver() => devolver = Task.Run(() => c.M.DevolverAsync(c.Documento, version, lineas, "saldoFavor", devolucion, [permisoDeDevolver]));
            Action[] orden = primeroLaReversa ? [Revertir, Devolver] : [Devolver, Revertir];
            orden[0]();
            await CandadoDelClientePruebas.EsperarBloqueadasAsync(c.M.E, 1);
            orden[1]();
            await CandadoDelClientePruebas.EsperarBloqueadasAsync(c.M.E, 2);
            await retenido.SoltarAsync();
        }

        var r = await revertir!.WaitAsync(TimeSpan.FromSeconds(90));
        var d = await devolver!.WaitAsync(TimeSpan.FromSeconds(90));
        Assert.True(d.Estado == HttpStatusCode.Created, d.Texto);
        Assert.Equal(0m, await c.M.SaldoFinAsync(c.Documento));
        Assert.Equal(r.EsCorrecto ? 0m : 500m, await c.M.SaldoFavorAsync(c.Cliente));
        Assert.Equal(r.EsCorrecto ? 0 : 1, await c.M.E.ContarAsync("fin_devolucion_de_abono"));
        if (!r.EsCorrecto)
        {
            Assert.Equal("fin.abono.devuelto_a_saldo_favor", r.Error!.Codigo);
        }
    }

    private sealed record Mostrador(MarcoDeCobro Marco, MundoDeCorrecciones M, string Supervisor, string Abonador, string Cliente, string Documento, Guid Abono, string Motivo);

    /// <summary>Por caja: venta de 500 con 200 en efectivo y 300 a crédito, y un abono de 300; quien devuelve y su gerente.</summary>
    private async Task<Mostrador> VentaMixtaPorCajaAsync()
    {
        var marco = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = marco.E;
        var fin = await e.UsuarioFinAsync("finanzas");
        var supervisor = await e.UsuarioFinAsync("autorizareversa", PermisosDeFinanzas.AbonoAutorizarReversa);
        await e.SerieDeAbonosAsync(fin);
        var abonador = await e.ConPermisosAsync("abonador", [.. EscenarioCaja.PermisosDeSupervisor, PermisosDeCaja.CobroRegistrar, PermisosDeFinanzas.AbonoRegistrar]);
        var cajero = await Catalogo.EscenarioCatalogo.UsuarioAsync(e, "devuelve", [.. EscenarioVentas.Todos, "ven.devolucion.registrar"]);
        var gerente = await Catalogo.EscenarioCatalogo.UsuarioAsync(e, "gerentedev", ["ven.devolucion.autorizar"]);
        await e.SerieAsync(marco.T.Admin, "ven.devolucion");
        var motivoDeDevolucion = EscenarioVentas.NuevoId();
        await e.EjecutarAsync($"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{motivoDeDevolucion}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'DEVOL', 'Motivo ficticio', 'devolucionVenta', 1, UTC_TIMESTAMP(3))");
        var cliente = await e.ClienteAsync(fin, "Cliente ficticio de la venta mixta");
        _ = await e.LineaOkAsync(fin, cliente, 1000m, 30);
        _ = await marco.TurnoAbiertoAsync(abonador, marco.Caja1, 100m);
        var motivo = await e.MotivoDeReversaAsync(fin);
        var documento = EscenarioVentas.NuevoId();
        var venta = await e.ConClaveAsync(
            HttpMethod.Post, "/api/v1/pos/ventas", abonador,
            new { documentoId = documento, clienteId = cliente, lineas = new[] { new { lineaId = Guid.CreateVersion7(), conceptoId = marco.Producto, cantidad = 5m } }, totalEsperado = 500m, aCredito = true, pagos = new[] { MarcoDeCobro.Pago("efectivo", 200m) } },
            "mixta-" + Guid.NewGuid());
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
        var abono = Guid.CreateVersion7();
        var abonado = await e.ConClaveAsync(
            HttpMethod.Post, "/api/v1/pos/cobros", abonador,
            new { documentoTipo = "fin.abono", documentoId = abono, pagos = new[] { MarcoDeCobro.Pago("efectivo", 300m) }, abono = new { terceroId = cliente } }, "ab-" + Guid.NewGuid());
        Assert.True(abonado.Estado == HttpStatusCode.Created, abonado.Texto);
        var mundo = new MundoDeCorrecciones(e, marco.T, cajero, gerente, fin, string.Empty, motivoDeDevolucion);
        return new Mostrador(marco, mundo, supervisor, abonador, cliente, documento, abono, motivo);
    }

    private static async Task DevolverPiezasAsync(Mostrador c, decimal piezas)
    {
        var r = await c.M.DevolverAutorizadaAsync(c.Documento, [EscenarioCorrecciones.Linea(await LineaDeAsync(c.M, c.Documento), piezas)], "saldoFavor");
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
    }

    private static Task<decimal> DeclaradoAsync(Mostrador c) => c.M.E.ConsultarEscalarAsync<decimal>("SELECT COALESCE(SUM(importe), 0) FROM fin_devolucion_de_abono");

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_013_en_una_venta_mixta_con_varias_devoluciones_lo_declarado_como_abonos_no_incluye_el_efectivo_cobrado_al_vender()
    {
        var c = await VentaMixtaPorCajaAsync();
        using var marco = c.Marco;

        // 100: cabe en el efectivo. 300 más: 100 de efectivo y 200 de abonos. 100 más: ya solo abonos. En total, 200 de efectivo y 300 de abonos.
        await DevolverPiezasAsync(c, 1m);
        Assert.Equal(0m, await DeclaradoAsync(c));
        await DevolverPiezasAsync(c, 3m);
        Assert.Equal(200m, await DeclaradoAsync(c));
        await DevolverPiezasAsync(c, 1m);
        Assert.Equal(300m, await DeclaradoAsync(c));
        Assert.Equal(500m, await c.M.SaldoFavorAsync(c.Cliente));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_FIN_003_la_reversa_por_caja_de_un_abono_devuelto_responde_422_con_el_importe_y_no_devuelve_dinero()
    {
        var c = await VentaMixtaPorCajaAsync();
        using var marco = c.Marco;
        await DevolverPiezasAsync(c, 3m);
        var pagos = await c.M.E.ObtenerAsync($"/api/v1/pos/reembolsos/pagos-reembolsables?documentoTipo=fin.abono&documentoId={c.Abono}", c.Abonador);
        var pago = pagos.Cuerpo.GetProperty("pagos")[0].GetProperty("pagoId").GetString()!;

        var r = await c.M.E.ConClaveAsync(
            HttpMethod.Post, "/api/v1/pos/reembolsos", c.Abonador,
            new { tipo = "abono", abonoId = c.Abono, operacionId = Guid.CreateVersion7(), motivoId = c.Motivo, observaciones = "Prueba", reembolsos = new[] { new { pagoId = Guid.CreateVersion7(), compensaAPagoId = pago, formaPagoId = "efectivo", importe = 300m } }, version = 1 },
            "rev-" + Guid.NewGuid());

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "fin.abono.devuelto_a_saldo_favor"), (r.Estado, r.Codigo));
        Assert.Equal(100m, r.Cuerpo.GetProperty("importe").GetDecimal());
        Assert.Equal(0, await c.M.E.ContarAsync("pos_pago", "importe < 0"));
        Assert.Equal(0, await c.M.E.ContarAsync("core_autorizacion", "accion = 'fin.abono.autorizar_reversa'"));
    }
}
