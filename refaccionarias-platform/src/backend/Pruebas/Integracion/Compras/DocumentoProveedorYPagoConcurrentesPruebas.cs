using System.Globalization;
using System.Net;
using MySqlConnector;
using Plataforma.Compras.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Transversales;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Compras;

/// <summary>
/// IT-787, SPEC-FIN-002 §5.1, §5.2 y §8 «Concurrencia» (COM bloquea sus compras y luego FIN el candado del proveedor; el pago toma solo el candado), RP-FIN-01, RP-FIN-05, SPEC-COM-002 RP-COM-06 y DN-14.
/// La carrera entre COM y FIN sobre lo mismo: cancelar el documento del proveedor (o su nota de crédito) mientras se paga o se aplica. Cada caso se repite 5 veces y las dos peticiones salen a la vez
/// por una compuerta. Rutas, códigos e importes son literales propios (L4); importes con centavos distintivos (L42). Datos ficticios.
/// </summary>
public sealed class DocumentoProveedorYPagoConcurrentesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const int Repeticiones = 5;
    private const string RutaPagos = "/api/v1/fin/pagos-proveedor";
    private const string RutaSaldos = "/api/v1/fin/saldos-favor-proveedor";

    private sealed record Marco(MarcoDeCompras C, string Administrativo, string Pagador, string MotivoCancelar, string Forma)
    {
        public EscenarioDeSesion E => C.E;
    }

    private async Task<Marco> MarcoAsync()
    {
        var c = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = c.E;
        _ = await e.CrearUsuarioConRolAsync("administrativo", [PermisosDeCompras.DocumentoProveedorRegistrar]);
        var pagador = await e.UsuarioCxpAsync("pagador", PorPagarEscenario.Todos);
        await e.SerieAsync(c.Admin, "fin.pago_proveedor");
        var motivo = await e.PublicarAsync("/api/v1/core/catalogos/motivos", c.Admin, new { clave = "CDP", descripcion = "Motivo de cancelación", tipo = "cancelacionDocumentoProveedor" });
        Assert.True(motivo.Estado == HttpStatusCode.Created, motivo.Texto);
        var forma = await e.PublicarAsync("/api/v1/core/catalogos/motivos", c.Admin, new { clave = "TRF", descripcion = "Transferencia ficticia", tipo = "formaPagoProveedor" });
        Assert.True(forma.Estado == HttpStatusCode.Created, forma.Texto);
        return new Marco(c, await e.TokenDeAsync("administrativo"), pagador, motivo.Propiedad("id")!, forma.Propiedad("id")!);
    }

    private static string Dec(decimal v) => v.ToString(CultureInfo.InvariantCulture);

    private static object Factura(Guid id, string proveedor, string folio, decimal subtotal, decimal impuestos, string recepcion) =>
        new
        {
            documentoId = id,
            tipo = "factura",
            proveedorId = proveedor,
            folioProveedor = folio,
            fechaDocumento = "2026-01-10",
            vence = "2026-02-09",
            subtotal,
            impuestos,
            origenes = new[] { new { tipo = "com.recepcion", id = recepcion } },
        };

    private static Task<RespuestaHttp> RegistrarAsync(Marco m, object cuerpo) =>
        m.E.ConClaveAsync(HttpMethod.Post, "/api/v1/com/documentos-proveedor", m.Administrativo, cuerpo, Guid.NewGuid().ToString());

    private static Task<RespuestaHttp> CancelarAsync(Marco m, string id, int version) =>
        m.E.ConClaveAsync(HttpMethod.Post, $"/api/v1/com/documentos-proveedor/{id}/cancelar", m.Administrativo, new { motivoId = m.MotivoCancelar, version }, Guid.NewGuid().ToString());

    private static Task<RespuestaHttp> PagarAsync(Marco m, string documentoPorPagar, decimal importe) =>
        m.E.PublicarAsync(
            RutaPagos, m.Pagador,
            new
            {
                pagoId = Guid.CreateVersion7(),
                proveedorId = m.C.Proveedor,
                formaPagoId = m.Forma,
                referencia = "REF-ficticia-787",
                importe,
                aplicaciones = new[] { new { documentoPorPagarId = Guid.Parse(documentoPorPagar), importe } },
            });

    private static Task<RespuestaHttp> AplicarAsync(Marco m, string favor, string documento, decimal importe) =>
        m.E.PublicarAsync($"{RutaSaldos}/aplicar", m.Pagador, new { operacionId = Guid.CreateVersion7(), saldoFavorId = favor, documentoPorPagarId = documento, importe });

    /// <summary>Lanza las dos operaciones a la vez por una compuerta y espera a las dos, con tope de 30 s (sin interbloqueo).</summary>
    private static async Task<RespuestaHttp[]> ALaVezAsync(params Func<Task<RespuestaHttp>>[] operaciones)
    {
        var compuerta = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tareas = operaciones.Select(o => Task.Run(async () =>
        {
            await compuerta.Task;
            return await o();
        })).ToArray();
        compuerta.SetResult();
        return await Task.WhenAll(tareas).WaitAsync(TimeSpan.FromSeconds(30));
    }

    private static bool EsExito(RespuestaHttp r) => (int)r.Estado is >= 200 and < 300;

    private static async Task<(string Id, string PorPagar)> FacturaAsync(Marco m, string folio, decimal subtotal, decimal impuestos, decimal cantidad = 1m)
    {
        var r = await m.C.RecibidaAsync(cantidad, subtotal / cantidad, "REM-" + folio);
        var id = Guid.CreateVersion7();
        var ok = await RegistrarAsync(m, Factura(id, m.C.Proveedor, folio, subtotal, impuestos, r.Recepcion));
        Assert.True(ok.Estado == HttpStatusCode.Created, ok.Texto);
        return (id.ToString(), ok.Cuerpo.GetProperty("porPagarId").GetString()!);
    }

    private static string Gu(string id) => $"UUID_TO_BIN('{id}')";

    [Fact(Timeout = 180_000)]
    public async Task RP_COM_06_cancelar_la_factura_en_COM_y_pagarla_en_FIN_a_la_vez_gana_una_sola()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        for (var i = 0; i < Repeticiones; i++)
        {
            var (id, porPagar) = await FacturaAsync(m, $"F-RC{i}", 1000.37m, 160.06m);
            var r = await ALaVezAsync(() => CancelarAsync(m, id, 1), () => PagarAsync(m, porPagar, 1160.43m));
            var cancelacion = r[0];
            var pago = r[1];
            Assert.False(EsExito(cancelacion) && EsExito(pago), $"Las dos salieron 2xx en la vuelta {i}: {cancelacion.Texto} | {pago.Texto}");
            Assert.True(EsExito(cancelacion) || EsExito(pago), $"Ninguna ganó en la vuelta {i}: {cancelacion.Texto} | {pago.Texto}");
            var aplicacionesDePago = await e.ContarAsync("fin_pago_proveedor_aplicacion", $"documento_pagar_id = {Gu(porPagar)} AND tipo = 'pago'");
            var estadoFin = await e.ConsultarEscalarAsync<string>($"SELECT estado FROM fin_documento_pagar WHERE id = {Gu(porPagar)}");
            if (EsExito(cancelacion))
            {
                Assert.Equal(HttpStatusCode.OK, cancelacion.Estado);
                Assert.Equal(HttpStatusCode.UnprocessableEntity, pago.Estado);
                Assert.StartsWith("fin.pago_proveedor.", pago.Codigo);
                Assert.Contains(pago.Codigo, new[] { "fin.pago_proveedor.sin_adeudo", "fin.pago_proveedor.excede_saldo" });
                Assert.Equal("cancelado", estadoFin);
                Assert.Equal(0, aplicacionesDePago);
                Assert.Equal("cancelado", (await e.ObtenerAsync($"/api/v1/com/documentos-proveedor/{id}", m.Administrativo)).Propiedad("estado"));
            }
            else
            {
                Assert.Equal(HttpStatusCode.Created, pago.Estado);
                Assert.Equal(HttpStatusCode.UnprocessableEntity, cancelacion.Estado);
                Assert.Equal("com.documento_proveedor.con_pagos", cancelacion.Codigo);
                Assert.NotEqual("cancelado", estadoFin);
                Assert.Equal(1, aplicacionesDePago);
                Assert.Equal("vigente", (await e.ObtenerAsync($"/api/v1/com/documentos-proveedor/{id}", m.Administrativo)).Propiedad("estado"));
            }
        }

        // RP-FIN-05: nunca un documento cancelado con una aplicación de pago vigente.
        Assert.Equal(0L, await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM fin_documento_pagar d WHERE d.estado = 'cancelado' AND EXISTS (SELECT 1 FROM fin_pago_proveedor_aplicacion a WHERE a.documento_pagar_id = d.id AND a.tipo = 'pago')"));
        await e.AssertSaldosIgualesAlLibroAsync();
    }

    [Fact(Timeout = 180_000)]
    public async Task DN_14_cancelar_la_nota_de_credito_y_aplicar_su_saldo_a_favor_a_la_vez_gana_una_sola()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        for (var i = 0; i < Repeticiones; i++)
        {
            var r = await m.C.RecibidaAsync(1m, 116.27m, $"REM-NC{i}");
            var devolucion = (await m.C.DevolverOkAsync(r.Recepcion, r.RecepcionLinea, 1m)).Propiedad("id")!;
            var nota = Guid.CreateVersion7();
            var registro = await RegistrarAsync(
                m,
                new { documentoId = nota, tipo = "notaCredito", proveedorId = m.C.Proveedor, folioProveedor = $"NC-{i}", fechaDocumento = "2026-01-10", subtotal = 116.27m, impuestos = 0m, origenes = new[] { new { tipo = "com.devolucion", id = devolucion } } });
            Assert.True(registro.Estado == HttpStatusCode.Created, registro.Texto);
            var favor = await e.ConsultarEscalarAsync<string>($"SELECT LOWER(BIN_TO_UUID(id)) FROM fin_saldo_favor_proveedor WHERE origen_id = {Gu(nota.ToString())}");
            var documento = (await e.DocumentoAsync(m.Pagador, m.C.Proveedor, 500.11m, $"D-{i}", PorPagarEscenario.Base.AddDays(5))).ToString();

            var resp = await ALaVezAsync(() => CancelarAsync(m, nota.ToString(), 1), () => AplicarAsync(m, favor, documento, 116.27m));
            Assert.False(EsExito(resp[0]) && EsExito(resp[1]), $"Las dos salieron 2xx en la vuelta {i}: {resp[0].Texto} | {resp[1].Texto}");
            Assert.True(EsExito(resp[0]) || EsExito(resp[1]), $"Ninguna ganó en la vuelta {i}: {resp[0].Texto} | {resp[1].Texto}");
            var aplicado = await e.ConsultarEscalarAsync<decimal>($"SELECT COALESCE(SUM(CASE WHEN compensa_a_id IS NOT NULL THEN -importe ELSE importe END), 0) FROM fin_saldo_favor_proveedor_aplicacion WHERE saldo_favor_id = {Gu(favor)}");
            var estado = await e.ConsultarEscalarAsync<string>($"SELECT estado FROM fin_saldo_favor_proveedor WHERE id = {Gu(favor)}");
            Assert.True(aplicado <= 116.27m, $"Se aplicó de más: {Dec(aplicado)}");
            if (EsExito(resp[0]))
            {
                Assert.Equal("cancelado", estado);
                Assert.Equal(0m, aplicado);
                Assert.True((int)resp[1].Estado is >= 400 and < 500, resp[1].Texto);
            }
            else
            {
                Assert.Equal("com.documento_proveedor.con_pagos", resp[0].Codigo);
                Assert.NotEqual("cancelado", estado);
                Assert.Equal(116.27m, aplicado);
            }
        }

        Assert.Equal(0L, await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM fin_saldo_favor_proveedor f WHERE f.estado = 'cancelado' AND EXISTS (SELECT 1 FROM fin_saldo_favor_proveedor_aplicacion a WHERE a.saldo_favor_id = f.id)"));
        Assert.Equal(0, await e.ContarAsync("fin_saldo_favor_proveedor", "saldo < 0"));
        await e.AssertSaldosIgualesAlLibroAsync();
    }

    [Fact(Timeout = 180_000)]
    public async Task SPEC_FIN_002_8_registrar_una_factura_en_COM_y_pagar_otra_del_mismo_proveedor_a_la_vez_no_se_interbloquean()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        const int Pares = 10;
        var porRegistrar = new List<(Guid Id, string Recepcion, string Folio)>();
        var porPagar = new List<(string PorPagar, decimal Importe)>();
        var porCancelar = new List<string>();
        for (var i = 0; i < Pares; i++)
        {
            // Un tercer camino del mismo proveedor: cancelar en COM una factura ya registrada (compras, luego candado, luego documento).
            porCancelar.Add((await FacturaAsync(m, $"F-CX{i}", 150.07m + i, 0m)).Id);
            var r = await m.C.RecibidaAsync(1m, 200.13m + i, $"REM-DL{i}");
            porRegistrar.Add((Guid.CreateVersion7(), r.Recepcion, $"F-DL{i}"));
            var importe = 300.17m + i;
            porPagar.Add(((await e.DocumentoAsync(m.Pagador, m.C.Proveedor, importe, $"P-DL{i}", PorPagarEscenario.Base.AddDays(5))).ToString(), importe));
        }

        var compuerta = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tareas = new List<Task<RespuestaHttp>>();
        for (var i = 0; i < Pares; i++)
        {
            var (id, recepcion, folio) = porRegistrar[i];
            var (pp, importe) = porPagar[i];
            var subtotal = 200.13m + i;
            tareas.Add(Task.Run(async () =>
            {
                await compuerta.Task;
                return await RegistrarAsync(m, Factura(id, m.C.Proveedor, folio, subtotal, 0m, recepcion));
            }));
            tareas.Add(Task.Run(async () =>
            {
                await compuerta.Task;
                return await PagarAsync(m, pp, importe);
            }));
            var porCancelarId = porCancelar[i];
            tareas.Add(Task.Run(async () =>
            {
                await compuerta.Task;
                return await CancelarAsync(m, porCancelarId, 1);
            }));
        }

        compuerta.SetResult();
        var respuestas = await Task.WhenAll(tareas).WaitAsync(TimeSpan.FromSeconds(60));
        Assert.All(respuestas, r => Assert.True(EsExito(r), $"Interbloqueo o fallo: {(int)r.Estado} {r.Texto}"));
        Assert.Equal(Pares, await e.ContarAsync("com_documento_proveedor", "estado = 'cancelado'"));
        Assert.Equal(Pares, await e.ContarAsync("com_documento_proveedor", "estado = 'vigente' AND folio_proveedor LIKE 'F-DL%'"));
        Assert.Equal(Pares, await e.ContarAsync("fin_pago_proveedor", "estado = 'vigente'"));

        // El saldo del proveedor = Σ documentos − Σ aplicaciones vigentes (SQL de solo lectura).
        var documentos = await e.ConsultarEscalarAsync<decimal>("SELECT SUM(importe) FROM fin_documento_pagar WHERE estado <> 'cancelado'");
        var aplicado = await e.ConsultarEscalarAsync<decimal>("SELECT COALESCE(SUM(CASE WHEN tipo = 'reversa' THEN -importe ELSE importe END), 0) FROM fin_pago_proveedor_aplicacion WHERE tipo IN ('pago', 'reversa')");
        var saldo = await e.ConsultarEscalarAsync<decimal>("SELECT SUM(saldo) FROM fin_documento_pagar WHERE estado <> 'cancelado'");
        Assert.Equal(documentos - aplicado, saldo);
        Assert.Equal(porPagar.Sum(p => p.Importe), aplicado);
        await e.AssertSaldosIgualesAlLibroAsync();
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_V1B_14_cancelar_dos_veces_a_la_vez_el_mismo_documento_del_proveedor_deja_una_sola_cancelacion()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        for (var i = 0; i < Repeticiones; i++)
        {
            var folio = $"F-DC{i}";
            var r = await m.C.RecibidaAsync(1m, 400.29m, $"REM-DC{i}");
            var id = Guid.CreateVersion7();
            Assert.Equal(HttpStatusCode.Created, (await RegistrarAsync(m, Factura(id, m.C.Proveedor, folio, 400.29m, 64.05m, r.Recepcion))).Estado);
            var porPagar = await e.ConsultarEscalarAsync<string>($"SELECT LOWER(BIN_TO_UUID(id)) FROM fin_documento_pagar WHERE origen_id = {Gu(id.ToString())}");

            var resp = await ALaVezAsync(() => CancelarAsync(m, id.ToString(), 1), () => CancelarAsync(m, id.ToString(), 1));
            Assert.Equal(1, resp.Count(EsExito));
            var otra = resp.Single(x => !EsExito(x));
            Assert.True(otra.Estado == HttpStatusCode.Conflict || otra.Codigo == "com.documento_proveedor.estado_no_valido", $"{(int)otra.Estado} {otra.Texto}");
            Assert.Equal(1, await e.ContarAsync("fin_pago_proveedor_aplicacion", $"documento_pagar_id = {Gu(porPagar)} AND tipo = 'cancelacion'"));
            Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", $"tipo = 'com.documento_proveedor.cancelado' AND CAST(cuerpo AS CHAR) LIKE '%{id}%'"));
            Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'com_documento_proveedor' AND accion = 'cancelar' AND entidad_id = {Gu(id.ToString())}"));
            Assert.Equal(0, await e.ContarAsync("com_documento_proveedor_origen", $"documento_id = {Gu(id.ToString())} AND vigente = 1"));

            // El folio y el origen quedaron libres, una sola vez: se puede capturar otra vez y la repetida choca.
            var nuevo = await RegistrarAsync(m, Factura(Guid.CreateVersion7(), m.C.Proveedor, folio, 400.29m, 64.05m, r.Recepcion));
            Assert.Equal(HttpStatusCode.Created, nuevo.Estado);
        }

        await e.AssertSaldosIgualesAlLibroAsync();
    }

    [Fact(Timeout = 180_000)]
    public async Task SPEC_FIN_002_8_con_el_candado_del_proveedor_retenido_la_cancelacion_en_COM_entra_antes_que_el_pago_y_no_se_interbloquean()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        for (var i = 0; i < Repeticiones; i++)
        {
            var (id, porPagar) = await FacturaAsync(m, $"F-RT{i}", 500.19m, 80.03m);
            Task<RespuestaHttp> cancelacion, pago;
            await using (var retenido = await RetencionAsync(e, m.C.Proveedor))
            {
                // La cancelación llega primero al candado y el pago después: con el orden de §8 (candado antes que documentos) el pago solo espera el candado.
                cancelacion = Task.Run(() => CancelarAsync(m, id, 1));
                await CandadoDelClientePruebas.EsperarBloqueadasAsync(e, 1);
                pago = Task.Run(() => PagarAsync(m, porPagar, 580.22m));
                await CandadoDelClientePruebas.EsperarBloqueadasAsync(e, 2);
                await retenido.SoltarAsync();
            }

            var r = await Task.WhenAll(cancelacion, pago).WaitAsync(TimeSpan.FromSeconds(30));
            Assert.True(r[0].Estado == HttpStatusCode.OK, $"Vuelta {i}: {(int)r[0].Estado} {r[0].Texto} | pago {(int)r[1].Estado} {r[1].Texto}");
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r[1].Estado);
            Assert.StartsWith("fin.pago_proveedor.", r[1].Codigo);
            Assert.Equal(0, await e.ContarAsync("fin_pago_proveedor_aplicacion", $"documento_pagar_id = {Gu(porPagar)} AND tipo = 'pago'"));
        }

        await e.AssertSaldosIgualesAlLibroAsync();
    }

    /// <summary>Retiene el candado del proveedor en otra conexión hasta soltarlo (como lo toma FIN al registrar, pagar o cancelar).</summary>
    private sealed class Retencion(MySqlConnection conexion, MySqlTransaction transaccion) : IAsyncDisposable
    {
        private MySqlTransaction? _transaccion = transaccion;

        public async Task SoltarAsync()
        {
            if (_transaccion is not null)
            {
                await _transaccion.CommitAsync();
                await _transaccion.DisposeAsync();
                _transaccion = null;
            }
        }

        public async ValueTask DisposeAsync()
        {
            await SoltarAsync();
            await conexion.DisposeAsync();
        }
    }

    private static async Task<Retencion> RetencionAsync(EscenarioDeSesion e, string proveedor)
    {
        var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        var transaccion = await conexion.BeginTransactionAsync();
        await using var orden = new MySqlCommand(
            $"INSERT INTO fin_proveedor_candado (empresa_id, tercero_id, creado_en) SELECT id, {Gu(proveedor)}, {e.AhoraSql()} FROM core_empresa LIMIT 1 "
            + "ON DUPLICATE KEY UPDATE fin_proveedor_candado.creado_en = fin_proveedor_candado.creado_en", conexion, transaccion);
        _ = await orden.ExecuteNonQueryAsync();
        return new Retencion(conexion, transaccion);
    }
}
