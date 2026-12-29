using System.Net;
using MySqlConnector;
using Plataforma.Caja.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Transversales;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>
/// IT-786: dos salidas de efectivo por caminos distintos (reversa de abono por caja, retiro, reembolso) que compiten por el mismo efectivo del turno nunca lo dejan negativo,
/// una reversa por caja no devuelve el dinero dos veces y el esperado del corte cuadra al centavo (SPEC-POS-001 §5.1, BR-POS-001, BR-POS-003; SPEC-FIN-001 §5.1 «Reversa de un abono», BR-FIN-003).
/// Cada caso repite la carrera cinco veces. Datos ficticios; literales propios (L4).
/// </summary>
public sealed class ReversaDeAbonoYEfectivoConcurrentesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const int Repeticiones = 5;
    private const int RepeticionesDelCorte = 6;
    private static readonly TimeSpan Tope = TimeSpan.FromSeconds(60);
    private const int Limite = 180_000;

    private static readonly string[] PermisosDeAbonador = [.. EscenarioCaja.PermisosDeSupervisor, PermisosDeCaja.CobroRegistrar, PermisosDeFinanzas.AbonoRegistrar];

    private sealed record Contexto(MarcoDeCobro M, string Fin, string Supervisor, string Abonador, string Cliente, string Motivo, string Turno, string Abonador2, string Turno2);

    /// <summary>Cliente con línea de 1,000 y una venta a crédito de 500; un abonador con turno (fondo 100) y un supervisor que autoriza la reversa.</summary>
    private static async Task<Contexto> PrepararAsync(MySqlDesechable mysql, string migraciones)
    {
        var m = await MarcoDeCobro.CrearAsync(mysql, migraciones);
        var e = m.E;
        var fin = await e.UsuarioFinAsync("finanzas");
        var supervisor = await e.UsuarioFinAsync("autoriza", PermisosDeFinanzas.AbonoAutorizarReversa);
        await e.SerieDeAbonosAsync(fin);
        var abonador = await e.ConPermisosAsync("abonador", PermisosDeAbonador);
        var cliente = await e.ClienteAsync(fin, "Transportes Ficticios del Valle");
        await e.LineaOkAsync(fin, cliente, 1000m, 30);
        var turno = await m.TurnoAbiertoAsync(abonador, m.Caja1, 100m);
        var abonador2 = await e.ConPermisosAsync("abonador2", PermisosDeAbonador);
        var turno2 = await m.TurnoAbiertoAsync(abonador2, m.Caja2, 1000m);
        var motivo = await e.MotivoDeReversaAsync(fin);
        var venta = await e.ConClaveAsync(
            HttpMethod.Post, "/api/v1/pos/ventas", abonador,
            new { documentoId = EscenarioVentas.NuevoId(), clienteId = cliente, lineas = new[] { new { lineaId = Guid.CreateVersion7(), conceptoId = m.Producto, cantidad = 5m } }, totalEsperado = 500m, aCredito = true },
            "cred-" + Guid.NewGuid());
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
        return new Contexto(m, fin, supervisor, abonador, cliente, motivo, turno, abonador2, turno2);
    }

    /// <summary>Un abono por caja: efectivo y, si se pide, tarjeta.</summary>
    private static async Task<Guid> AbonarAsync(Contexto c, decimal efectivo, decimal? tarjeta = null)
    {
        var abonoId = Guid.CreateVersion7();
        var pagos = new List<object> { MarcoDeCobro.Pago("efectivo", efectivo) };
        if (tarjeta is not null)
        {
            pagos.Add(MarcoDeCobro.Pago("tarjeta", tarjeta.Value, "APR-786"));
        }

        var r = await c.M.E.ConClaveAsync(
            HttpMethod.Post, "/api/v1/pos/cobros", c.Abonador,
            new { documentoTipo = "fin.abono", documentoId = abonoId, pagos, abono = new { terceroId = c.Cliente } },
            "ab-" + Guid.NewGuid());
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return abonoId;
    }

    /// <summary>El abono de 210.37 (150 en efectivo y 60.37 con tarjeta) y sus pagos y versión tal como los ve la pantalla.</summary>
    private sealed record Abono(Guid Id, string PagoEfectivo, string PagoTarjeta, int Version);

    private static async Task<Abono> AbonoGrandeAsync(Contexto c)
    {
        var id = await AbonarAsync(c, 150m, 60.37m);
        var pagos = await c.M.E.ObtenerAsync($"/api/v1/pos/reembolsos/pagos-reembolsables?documentoTipo=fin.abono&documentoId={id}", c.Abonador);
        Assert.True(pagos.Estado == HttpStatusCode.OK, pagos.Texto);
        var lista = pagos.Cuerpo.GetProperty("pagos").EnumerateArray().ToList();
        var ef = lista.Single(p => p.GetProperty("formaPagoId").GetString() == "efectivo").GetProperty("pagoId").GetString()!;
        var tar = lista.Single(p => p.GetProperty("formaPagoId").GetString() == "tarjeta").GetProperty("pagoId").GetString()!;
        var version = (await c.M.E.ObtenerAsync($"/api/v1/fin/abonos/{id}", c.Abonador)).Cuerpo.GetProperty("version").GetInt32();
        return new Abono(id, ef, tar, version);
    }

    private static object R(string pagoId, string forma, decimal importe, string? referencia = null) =>
        new { pagoId = Guid.CreateVersion7(), compensaAPagoId = pagoId, formaPagoId = forma, importe, referencia };

    private static object Reversa(Contexto c, Abono a, Guid operacion, string? autorizacion = null) =>
        new
        {
            tipo = "abono",
            abonoId = a.Id,
            operacionId = operacion,
            motivoId = c.Motivo,
            observaciones = "Capturado por error",
            reembolsos = new[] { R(a.PagoEfectivo, "efectivo", 150m), R(a.PagoTarjeta, "tarjeta", 60.37m, "D-786") },
            autorizacionIds = autorizacion is null ? null : new[] { autorizacion },
            version = a.Version,
        };

    private static Task<RespuestaHttp> RevertirAsync(Contexto c, object cuerpo, string? clave = null, string? token = null) =>
        c.M.E.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/reembolsos", token ?? c.Abonador, cuerpo, clave ?? "rev-" + Guid.NewGuid());

    /// <summary>Pide la autorización de la reversa (428) sin aprobarla. Una aprobada se aplica sola a la siguiente petición igual, así que se piden todas antes de aprobar ninguna.</summary>
    private static async Task<string> PedirAsync(Contexto c, Abono a, Guid operacion, string? token = null)
    {
        var pide = await RevertirAsync(c, Reversa(c, a, operacion), token: token);
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        return pide.Propiedad("solicitudId")!;
    }

    private static async Task AprobarAsync(Contexto c, params string[] solicitudes)
    {
        foreach (var solicitud in solicitudes.Distinct())
        {
            await c.M.E.AprobarAsync(c.Supervisor, Guid.Parse(solicitud));
        }
    }

    /// <summary>Pide la autorización de la reversa (428), la aprueba el supervisor de FIN y devuelve su identificador.</summary>
    private static async Task<string> AutorizarAsync(Contexto c, Abono a, Guid operacion)
    {
        var solicitud = await PedirAsync(c, a, operacion);
        await AprobarAsync(c, solicitud);
        return solicitud;
    }

    private static async Task<decimal> SaldoDelClienteAsync(Contexto c) =>
        (await c.M.E.ObtenerAsync($"/api/v1/fin/creditos/{c.Cliente}", c.Fin)).Cuerpo.GetProperty("saldo").GetDecimal();

    /// <summary>Lo que el corte de tipo «corte» dejó guardado como esperado de la forma de pago (pos_corte_forma).</summary>
    private static Task<decimal> EsperadoGuardadoAsync(EscenarioDeSesion e, string forma) =>
        e.ConsultarEscalarAsync<decimal>($"SELECT f.esperado FROM pos_corte_forma f JOIN pos_corte c ON c.id = f.corte_id WHERE c.tipo = 'corte' AND f.forma_pago_id = '{forma}'");

    private static async Task<decimal> EsperadoEnEfectivoAsync(Contexto c) =>
        (await c.M.E.ObtenerAsync($"/api/v1/pos/turnos/{c.Turno}", c.M.Supervisor)).Cuerpo.GetProperty("resumen").GetProperty("esperado").Importe("efectivo");

    /// <summary>
    /// Barrera real: las N operaciones se inician, cada una avisa que está lista y espera la compuerta; cuando todas están listas se liberan juntas.
    /// Con tope de tiempo: un interbloqueo falla en vez de colgar. (Modelo: AnticiposConcurrentesPruebas, IT-785.)
    /// </summary>
    private static async Task<T[]> JuntasAsync<T>(params Func<Task<T>>[] operaciones)
    {
        var compuerta = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var todasListas = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var listas = 0;
        var tareas = operaciones.Select(o => Task.Run(async () =>
        {
            if (Interlocked.Increment(ref listas) == operaciones.Length)
            {
                todasListas.TrySetResult();
            }

            await compuerta.Task;
            return await o();
        })).ToArray();
        try
        {
            await todasListas.Task.WaitAsync(Tope);
        }
        finally
        {
            // Aunque se agote la espera, la compuerta se libera: ninguna tarea queda colgada y la prueba falla por tiempo.
            compuerta.TrySetResult();
        }

        return await Task.WhenAll(tareas).WaitAsync(Tope);
    }

    private static void SinErroresDelServidor(IEnumerable<RespuestaHttp> respuestas) =>
        Assert.DoesNotContain(respuestas, r => (int)r.Estado >= 500);

    /// <summary>La que no ganó: 409 o 422 por el abono ya revertido (o por la autorización o la versión que la ganadora dejó vencidas), nunca un 5xx ni un segundo 201.</summary>
    private static void AssertPerdedoraDeLaReversa(RespuestaHttp r)
    {
        Assert.True(r.Estado is HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity, r.Texto);
        Assert.Contains(r.Codigo, new[] { "fin.abono.ya_revertido", "core.version_obsoleta", "core.autorizacion.no_valida", "core.operacion.reintentable" });
    }

    [Fact(Timeout = Limite)]
    public async Task BR_FIN_003_dos_reversas_por_caja_a_la_vez_del_mismo_abono_devuelven_el_efectivo_una_sola_vez()
    {
        var c = await PrepararAsync(MySql, RutaDeMigracionesDelProducto);
        using var m = c.M;
        var e = m.E;
        for (var i = 0; i < Repeticiones; i++)
        {
            var abono = await AbonoGrandeAsync(c);
            var op1 = Guid.CreateVersion7();
            var op2 = Guid.CreateVersion7();
            // En las vueltas pares reversan dos peticiones del mismo cajero (las serializa su turno); en las impares, dos cajeros con turnos distintos llegan a FIN a la vez:
            // se sostiene el candado del cliente hasta que las dos esperan, así las dos leyeron el abono vigente y la segunda debe releerlo bajo bloqueo.
            var dosTurnos = i % 2 == 1;
            var quien2 = dosTurnos ? c.Abonador2 : c.Abonador;
            var a1 = await PedirAsync(c, abono, op1);
            var a2 = await PedirAsync(c, abono, op2, quien2);
            await AprobarAsync(c, a1, a2);
            // Antes de la carrera: el efectivo de los dos turnos suma 100 + 1000 de fondos y el cobro del abono (150). Cuál turno devuelve lo decide quién gana, así que se suma.
            var antes1 = await EsperadoEnEfectivoAsync(c);
            var antes2 = (await e.ObtenerAsync($"/api/v1/pos/turnos/{c.Turno2}", c.M.Supervisor)).Cuerpo.GetProperty("resumen").GetProperty("esperado").Importe("efectivo");
            Assert.Equal(1250m, antes1 + antes2);

            RespuestaHttp[] resultados;
            if (dosTurnos)
            {
                resultados = await ConElCandadoDelClienteAsync(c, () => RevertirAsync(c, Reversa(c, abono, op1, a1)), () => RevertirAsync(c, Reversa(c, abono, op2, a2), token: quien2));
            }
            else
            {
                resultados = await JuntasAsync(() => RevertirAsync(c, Reversa(c, abono, op1, a1)), () => RevertirAsync(c, Reversa(c, abono, op2, a2), token: quien2));
            }

            SinErroresDelServidor(resultados);
            Assert.True(resultados.Count(r => r.Estado == HttpStatusCode.Created) == 1, string.Join(" | ", resultados.Select(r => r.Texto)));
            AssertPerdedoraDeLaReversa(resultados.Single(r => r.Estado != HttpStatusCode.Created));

            // Un solo par de pagos negativos por abono, el saldo del cliente vuelve una vez y el efectivo del turno baja exactamente 150.
            Assert.Equal(2, await e.ContarAsync("pos_pago", $"pagado_tipo = 'fin.abono' AND pagado_id = UUID_TO_BIN('{abono.Id}') AND importe < 0 AND compensa_a_id IS NOT NULL"));
            Assert.Equal(-210.37m, await e.ConsultarEscalarAsync<decimal>($"SELECT SUM(importe) FROM pos_pago WHERE pagado_tipo = 'fin.abono' AND pagado_id = UUID_TO_BIN('{abono.Id}') AND importe < 0"));
            Assert.Equal(2L * (i + 1), await e.ContarAsync("pos_pago", "importe < 0"));
            Assert.Equal(i + 1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.abono.revertido'"));
            // Bitácora (BR-CORE-003): dos pagos negativos devueltos por vuelta y una sola reversa del abono, sin huella de la perdedora.
            Assert.Equal(2L * (i + 1), await e.ContarAsync("core_bitacora", "entidad = 'pos_pago' AND accion = 'devolver'"));
            Assert.Equal(1L, await e.ContarAsync("core_bitacora", $"entidad = 'fin_abono' AND accion = 'revertir' AND entidad_id = UUID_TO_BIN('{abono.Id}')"));
            Assert.Equal(i + 1, await e.ContarAsync("core_bitacora", "entidad = 'fin_abono' AND accion = 'revertir'"));
            Assert.Equal(500m, await SaldoDelClienteAsync(c));
            var esperado1 = await EsperadoEnEfectivoAsync(c);
            var esperado2 = (await e.ObtenerAsync($"/api/v1/pos/turnos/{c.Turno2}", c.M.Supervisor)).Cuerpo.GetProperty("resumen").GetProperty("esperado").Importe("efectivo");
            Assert.True(esperado1 >= 0m && esperado2 >= 0m, $"{esperado1} {esperado2}");
            Assert.Equal(1100m, esperado1 + esperado2);
            // Devuelve los 150 el turno de quien ganó (BR-FIN-003); el otro no se mueve. En vueltas pares los dos son del mismo cajero (turno 1).
            var indiceGanador = Array.FindIndex(resultados, r => r.Estado == HttpStatusCode.Created);
            var turnoGanadorEsElUno = !dosTurnos || indiceGanador == 0;
            Assert.Equal(turnoGanadorEsElUno ? (antes1 - 150m, antes2) : (antes1, antes2 - 150m), (esperado1, esperado2));

            await EscenarioFinanzas.AssertSaldosIgualesALosMovimientosAsync(e);
        }
    }

    /// <summary>Sostiene el candado del cliente en FIN, lanza las peticiones, espera a que todas estén bloqueadas en él y lo suelta.</summary>
    private static async Task<RespuestaHttp[]> ConElCandadoDelClienteAsync(Contexto c, params Func<Task<RespuestaHttp>>[] peticiones)
    {
        var e = c.M.E;
        Task<RespuestaHttp[]> todas;
        await using (var conexion = new MySqlConnection(e.Cadena))
        {
            await conexion.OpenAsync();
            await using var transaccion = await conexion.BeginTransactionAsync();
            await using (var orden = new MySqlCommand("SELECT 1 FROM fin_cliente_candado FOR UPDATE", conexion, transaccion))
            {
                _ = await orden.ExecuteScalarAsync();
            }

            todas = JuntasAsync(peticiones);
            var baseDeDatos = await e.ConsultarEscalarAsync<string>("SELECT DATABASE()");
            var esperando = 0L;
            for (var vuelta = 0; vuelta < 300 && esperando < peticiones.Length; vuelta++)
            {
                esperando = await e.ConsultarEscalarAsync<long>(
                    "SELECT COUNT(*) FROM information_schema.innodb_trx t JOIN information_schema.processlist p ON p.id = t.trx_mysql_thread_id "
                    + $"WHERE t.trx_state = 'LOCK WAIT' AND p.db = '{baseDeDatos}'");
                if (esperando < peticiones.Length)
                {
                    await Task.Delay(100);
                }
            }

            Assert.True(esperando >= peticiones.Length, $"Solo {esperando} peticiones esperaban el candado del cliente.");
            await transaccion.CommitAsync();
        }

        return await todas.WaitAsync(TimeSpan.FromSeconds(90));
    }

    [Fact(Timeout = 420_000)]
    public async Task BR_POS_003_la_reversa_por_caja_y_el_corte_del_mismo_turno_a_la_vez_cuadran_el_esperado()
    {
        var ganoLaReversa = 0;
        var ganoElCorte = 0;
        for (var i = 0; i < RepeticionesDelCorte; i++)
        {
            var reloj = System.Diagnostics.Stopwatch.StartNew();
            var c = await PrepararAsync(MySql, RutaDeMigracionesDelProducto);
            using var m = c.M;
            var e = m.E;
            var abono = await AbonoGrandeAsync(c);
            var operacion = Guid.CreateVersion7();
            var versionDelTurno = (await e.ObtenerAsync($"/api/v1/pos/turnos/{c.Turno}", c.Abonador)).Cuerpo.GetProperty("version").GetInt32();

            // El corte declara lo que hay antes de la reversa (100 de fondo + 150 de efectivo y 60.37 de tarjeta): cuadra solo si el corte gana.
            var autorizada = await AutorizarAsync(c, abono, operacion);
            var esperadoAntes = await EsperadoEnEfectivoAsync(c);
            Assert.Equal(250m, esperadoAntes);
            var resultados = await JuntasAsync(
                () => RevertirAsync(c, Reversa(c, abono, operacion, autorizada)),
                () => e.CorteAsync(c.Abonador, c.Turno, versionDelTurno, 250m, 60.37m));

            SinErroresDelServidor(resultados);
            var negativos = await e.ContarAsync("pos_pago", "importe < 0");
            var cerrados = await e.ContarAsync("pos_corte", "tipo = 'corte'");
            // El abonador es supervisor y puede cerrar con diferencia: el corte siempre cierra y su esperado dice quién ganó.
            var detalle = $"reversa: {(int)resultados[0].Estado} {resultados[0].Texto} | corte: {(int)resultados[1].Estado} {resultados[1].Texto} | iteracion={i}";
            Assert.True(resultados[1].Estado == HttpStatusCode.Created, detalle);
            Assert.Equal(1L, cerrados);
            var esperadoDelCorte = resultados[1].Cuerpo.GetProperty("corte").GetProperty("esperado").Importe("efectivo");
            if (resultados[0].Estado != HttpStatusCode.Created)
            {
                Assert.Equal(esperadoAntes, esperadoDelCorte);
                // Ganó el corte: cerró con lo que había y la reversa no entró (turno cerrado, BR-POS-001); no dejó pagos negativos ni tocó al cliente.
                ganoElCorte++;
                Assert.True(negativos == 0L, detalle);
                Assert.NotEqual(HttpStatusCode.Created, resultados[0].Estado);
                // Perdió por el turno cerrado, o la base la revirtió por un bloqueo (409 reintentable): en ambos casos no dejó rastro.
                Assert.Contains(resultados[0].Codigo, new[] { "BR-POS-001", "core.operacion.reintentable" });
                Assert.Equal(0L, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.abono.revertido'"));
                Assert.Equal(0L, await e.ContarAsync("core_bitacora", "entidad = 'fin_abono' AND accion = 'revertir'"));
                Assert.Equal(0L, await e.ContarAsync("core_bitacora", "entidad = 'pos_pago' AND accion = 'devolver'"));
                Assert.Equal(289.63m, await SaldoDelClienteAsync(c));
                Assert.Equal("vigente", await e.ConsultarEscalarAsync<string>("SELECT estado FROM fin_abono"));
                Assert.Equal(0m, resultados[1].Cuerpo.GetProperty("corte").GetProperty("diferencia").Importe("efectivo"));
            }
            else
            {
                // Ganó la reversa: el esperado del corte ya la descuenta (150 menos, 60.37 de tarjeta menos), al centavo, y la reversa quedó completa.
                ganoLaReversa++;
                Assert.Equal(150m, esperadoAntes - esperadoDelCorte);
                Assert.True(resultados[0].Estado == HttpStatusCode.Created, detalle);
                Assert.Equal(0m, resultados[1].Cuerpo.GetProperty("corte").GetProperty("esperado").Importe("tarjeta"));
                Assert.True(negativos == 2L, detalle);
                Assert.Equal(500m, await SaldoDelClienteAsync(c));
                Assert.Equal("revertido", await e.ConsultarEscalarAsync<string>("SELECT estado FROM fin_abono"));
                Assert.Equal(1L, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.abono.revertido'"));
                Assert.Equal(1L, await e.ContarAsync("core_bitacora", $"entidad = 'fin_abono' AND accion = 'revertir' AND entidad_id = UUID_TO_BIN('{abono.Id}')"));
                Assert.Equal(2L, await e.ContarAsync("core_bitacora", "entidad = 'pos_pago' AND accion = 'devolver'"));
            }

            // El esperado guardado por forma de pago es el que devolvió el corte (y, si ganó el corte, el que mostraba el turno antes de cerrar): no se recalcula al responder.
            var corteResp = resultados[1].Cuerpo.GetProperty("corte").GetProperty("esperado");
            Assert.Equal(corteResp.Importe("efectivo"), await EsperadoGuardadoAsync(e, "efectivo"));
            Assert.Equal(corteResp.Importe("tarjeta"), await EsperadoGuardadoAsync(e, "tarjeta"));
            Assert.Equal(1L, await e.ContarAsync("pos_corte_forma", "forma_pago_id = 'efectivo'"));
            if (resultados[0].Estado != HttpStatusCode.Created)
            {
                Assert.Equal(60.37m, await EsperadoGuardadoAsync(e, "tarjeta"));
            }

            Assert.True(reloj.Elapsed < TimeSpan.FromSeconds(60), $"La vuelta {i} tardó {reloj.Elapsed.TotalSeconds:0} s: el equipo está saturado o algo quedó esperando.");
        }

        // Cuál de los dos gana no es determinista: el invariante se verifica en cada vuelta, sin exigir que aparezcan ambos resultados.
        Assert.Equal(RepeticionesDelCorte, ganoLaReversa + ganoElCorte);
    }

    [Fact(Timeout = Limite)]
    public async Task BR_POS_003_el_corte_posterior_a_la_reversa_la_descuenta_del_esperado()
    {
        // Determinista: la reversa va primero y el esperado del corte baja exactamente lo devuelto (150 de efectivo y 60.37 de tarjeta).
        var c = await PrepararAsync(MySql, RutaDeMigracionesDelProducto);
        using var m = c.M;
        var e = m.E;
        var abono = await AbonoGrandeAsync(c);
        var operacion = Guid.CreateVersion7();
        var autorizada = await AutorizarAsync(c, abono, operacion);
        Assert.Equal(250m, await EsperadoEnEfectivoAsync(c));
        var reversa = await RevertirAsync(c, Reversa(c, abono, operacion, autorizada));
        Assert.True(reversa.Estado == HttpStatusCode.Created, reversa.Texto);
        Assert.Equal(100m, await EsperadoEnEfectivoAsync(c));
        var version = (await e.ObtenerAsync($"/api/v1/pos/turnos/{c.Turno}", c.Abonador)).Cuerpo.GetProperty("version").GetInt32();
        var corte = await e.CorteAsync(c.Abonador, c.Turno, version, 100m, 0m);
        Assert.True(corte.Estado == HttpStatusCode.Created, corte.Texto);
        var esperado = corte.Cuerpo.GetProperty("corte").GetProperty("esperado");
        Assert.Equal(100m, esperado.Importe("efectivo"));
        Assert.Equal(0m, esperado.Importe("tarjeta"));
        Assert.Equal(0m, corte.Cuerpo.GetProperty("corte").GetProperty("diferencia").Importe("efectivo"));
        Assert.Equal(esperado.Importe("efectivo"), await EsperadoGuardadoAsync(e, "efectivo"));
        Assert.Equal(esperado.Importe("tarjeta"), await EsperadoGuardadoAsync(e, "tarjeta"));
    }

    /// <summary>Espera, sin Task.Delay, a que haya al menos <paramref name="cuantas"/> transacciones esperando un candado en la base de la prueba.</summary>
    private static async Task EsperarCandadosAsync(EscenarioDeSesion e, int cuantas)
    {
        var baseDeDatos = await e.ConsultarEscalarAsync<string>("SELECT DATABASE()");
        using var reloj = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
        using var tope = new CancellationTokenSource(Tope);
        var esperando = 0L;
        while (esperando < cuantas)
        {
            esperando = await e.ConsultarEscalarAsync<long>(
                "SELECT COUNT(*) FROM information_schema.innodb_trx t JOIN information_schema.processlist p ON p.id = t.trx_mysql_thread_id "
                + $"WHERE t.trx_state = 'LOCK WAIT' AND p.db = '{baseDeDatos}'");
            if (esperando < cuantas)
            {
                _ = await reloj.WaitForNextTickAsync(tope.Token);
            }
        }
    }

    [Fact(Timeout = Limite)]
    public async Task BR_POS_003_el_corte_que_llega_detras_de_la_reversa_en_el_turno_bloqueado_guarda_el_esperado_ya_descontado()
    {
        // Determinista: con el turno bloqueado, la reversa espera primero y el corte llega después (leyó el esperado antes de que la reversa confirme); al soltar, la reversa
        // entra y el corte debe calcular y guardar el esperado bajo su propio bloqueo, no el que vio al llegar.
        var c = await PrepararAsync(MySql, RutaDeMigracionesDelProducto);
        using var m = c.M;
        var e = m.E;
        var abono = await AbonoGrandeAsync(c);
        var operacion = Guid.CreateVersion7();
        var autorizada = await AutorizarAsync(c, abono, operacion);
        var version = (await e.ObtenerAsync($"/api/v1/pos/turnos/{c.Turno}", c.Abonador)).Cuerpo.GetProperty("version").GetInt32();
        Assert.Equal(250m, await EsperadoEnEfectivoAsync(c));

        Task<RespuestaHttp> reversa;
        Task<RespuestaHttp> corte;
        await using (var conexion = new MySqlConnection(e.Cadena))
        {
            await conexion.OpenAsync();
            await using var transaccion = await conexion.BeginTransactionAsync();
            await using (var orden = new MySqlCommand($"SELECT 1 FROM pos_turno WHERE id = UUID_TO_BIN('{c.Turno}') FOR UPDATE", conexion, transaccion))
            {
                _ = await orden.ExecuteScalarAsync();
            }

            reversa = Task.Run(() => RevertirAsync(c, Reversa(c, abono, operacion, autorizada)));
            await EsperarCandadosAsync(e, 1);
            corte = Task.Run(() => e.CorteAsync(c.Abonador, c.Turno, version, 100m, 0m));
            await EsperarCandadosAsync(e, 2);
            await transaccion.CommitAsync();
        }

        var resultados = await Task.WhenAll(reversa, corte).WaitAsync(Tope);
        SinErroresDelServidor(resultados);
        Assert.True(resultados[0].Estado == HttpStatusCode.Created, resultados[0].Texto);
        Assert.True(resultados[1].Estado == HttpStatusCode.Created, resultados[1].Texto);
        var esperado = resultados[1].Cuerpo.GetProperty("corte").GetProperty("esperado");
        Assert.Equal(100m, esperado.Importe("efectivo"));
        Assert.Equal(0m, esperado.Importe("tarjeta"));
        Assert.Equal(100m, await EsperadoGuardadoAsync(e, "efectivo"));
        Assert.Equal(0m, await EsperadoGuardadoAsync(e, "tarjeta"));
        Assert.Equal(0m, resultados[1].Cuerpo.GetProperty("corte").GetProperty("diferencia").Importe("efectivo"));
    }

    private sealed record MundoDeEfectivo(MarcoDeCobro M, string Atiende, string Gerente, string MotivoMovimiento, string MotivoCancelar, string Turno);

    /// <summary>Quien atiende abre turno con 300.45 de fondo; otro cajero cobra en efectivo 200 de una venta que luego se cancela con reembolso en el turno de quien atiende.</summary>
    private async Task<MundoDeEfectivo> PrepararEfectivoAsync()
    {
        var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var atiende = await m.E.ConPermisosAsync("atiende", [.. EscenarioVentas.Todos.Concat(MarcoDeCobro.PermisosDeCobrador).Concat(["ven.venta.cancelar", "ven.devolucion.registrar"]).Distinct()]);
        var gerente = await m.E.ConPermisosAsync("gerente", "ven.cancelacion.autorizar", "ven.devolucion.autorizar", "ven.devolucion.autorizar_fuera_de_plazo");
        await m.E.SerieAsync(m.T.Admin, "ven.devolucion");
        await m.E.EjecutarAsync(
            "INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES "
            + $"(UUID_TO_BIN('{EscenarioVentas.NuevoId()}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'R2', 'Motivo R2', 'cancelacionVenta', 1, UTC_TIMESTAMP(3))");
        var cancelar = await m.E.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_motivo WHERE clave = 'R2'");
        var movimiento = await m.E.MotivoAsync(m.Admin);
        _ = await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        var turno = await m.TurnoAbiertoAsync(atiende, m.Caja2, 300.45m);
        return new MundoDeEfectivo(m, atiende, gerente, movimiento, cancelar, turno);
    }

    [Fact(Timeout = Limite)]
    public async Task BR_POS_001_un_retiro_y_un_reembolso_en_efectivo_a_la_vez_no_dejan_el_efectivo_negativo()
    {
        for (var i = 0; i < Repeticiones; i++)
        {
            var w = await PrepararEfectivoAsync();
            using var m = w.M;
            var e = m.E;
            var doc = EscenarioVentas.NuevoId();
            var venta = await m.VenderAsync(m.Cajero, doc, 200m, [MarcoDeCobro.Pago("efectivo", 200m)], cantidad: 2m);
            Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
            var pEf = venta.Cuerpo.GetProperty("pagos").EnumerateArray().Single(p => p.GetProperty("formaPagoId").GetString() == "efectivo").GetProperty("pagoId").GetString()!;
            var version = venta.Cuerpo.GetProperty("version").GetInt32();
            var operacion = EscenarioVentas.NuevoId();
            object Cancelacion(string[]? autorizaciones) => new
            {
                tipo = "cancelacion",
                operacionId = operacion,
                documentoId = doc,
                motivoId = w.MotivoCancelar,
                observaciones = "Prueba",
                version,
                reembolsos = new[] { new { pagoId = Guid.CreateVersion7(), compensaAPagoId = pEf, formaPagoId = "efectivo", importe = 200m, referencia = (string?)null } },
                autorizacionIds = autorizaciones,
            };

            var pide = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/reembolsos", w.Atiende, Cancelacion(null), "pide-" + Guid.NewGuid());
            Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
            var solicitud = pide.Propiedad("solicitudId")!;
            var aprobada = await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", w.Gerente, new { motivo = "Autorizado en la prueba" });
            Assert.True(aprobada.Estado == HttpStatusCode.OK, aprobada.Texto);

            var salidas = await JuntasAsync(
                () => e.MovimientoAsync(w.Atiende, w.Turno, "retiro", 200m, w.MotivoMovimiento),
                () => e.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/reembolsos", w.Atiende, Cancelacion([solicitud]), "reem-" + Guid.NewGuid()));
            var rRetiro = salidas[0];
            var rReembolso = salidas[1];

            SinErroresDelServidor([rRetiro, rReembolso]);
            Assert.True((rRetiro.Estado == HttpStatusCode.Created) ^ (rReembolso.Estado == HttpStatusCode.Created), rRetiro.Texto + " | " + rReembolso.Texto);
            var perdedora = rRetiro.Estado == HttpStatusCode.Created ? rReembolso : rRetiro;
            Assert.Equal(HttpStatusCode.UnprocessableEntity, perdedora.Estado);
            Assert.Equal(rRetiro.Estado == HttpStatusCode.Created ? "pos.reembolso.excede_efectivo" : "pos.movimiento.excede_efectivo", perdedora.Codigo);
            Assert.DoesNotContain("300.45", perdedora.Texto, StringComparison.Ordinal);
            Assert.DoesNotContain("100.45", perdedora.Texto, StringComparison.Ordinal);

            // Salió una sola vez: el efectivo quedó en 100.45 (no negativo) y es lo que dice §5.1: fondo + entradas − salidas − reembolsos.
            var esperado = (await e.ObtenerAsync($"/api/v1/pos/turnos/{w.Turno}", m.Supervisor)).Cuerpo.GetProperty("resumen").GetProperty("esperado").Importe("efectivo");
            Assert.Equal(100.45m, esperado);
            Assert.True(esperado >= 0m);
            Assert.Equal(rRetiro.Estado == HttpStatusCode.Created ? 1L : 0L, await e.ContarAsync("pos_movimiento_caja", "tipo = 'retiro'"));
            Assert.Equal(rReembolso.Estado == HttpStatusCode.Created ? 1L : 0L, await e.ContarAsync("pos_pago", $"importe = -200 AND turno_id = UUID_TO_BIN('{w.Turno}') AND forma_pago_id = 'efectivo'"));
        }
    }

    /// <summary>
    /// IT-821 (IT-900): la bitácora, los pagos negativos y el evento de la reversa viajan en la misma transacción. Si el evento falla (un disparador de prueba lo rechaza) DESPUÉS de escribir
    /// los pagos y su bitácora, no queda nada: ni pagos negativos, ni bitácora <c>pos_pago/devolver</c> ni <c>fin_abono/revertir</c>, y el saldo del cliente no cambia. Quitado el fallo, la misma reversa pasa.
    /// </summary>
    [Fact(Timeout = Limite)]
    public async Task BR_FIN_003_si_el_evento_de_la_reversa_falla_no_queda_ni_pagos_ni_bitacora_de_la_reversa()
    {
        var c = await PrepararAsync(MySql, RutaDeMigracionesDelProducto);
        using var m = c.M;
        var e = m.E;
        var abono = await AbonoGrandeAsync(c);
        var operacion = Guid.CreateVersion7();
        var autorizacion = await AutorizarAsync(c, abono, operacion);
        var cuerpo = Reversa(c, abono, operacion, autorizacion);
        var saldoAntes = await SaldoDelClienteAsync(c);
        await e.EjecutarAsync(
            "CREATE TRIGGER prueba_falla_evento_devuelto BEFORE INSERT ON syn_bandeja_salida FOR EACH ROW BEGIN "
            + "IF NEW.tipo = 'pos.pago.devuelto' THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'falla de prueba'; END IF; END");

        var fallida = await RevertirAsync(c, cuerpo, "falla-" + Guid.NewGuid().ToString("N"));

        Assert.NotEqual(HttpStatusCode.Created, fallida.Estado);
        Assert.Equal(0L, await e.ContarAsync("pos_pago", "importe < 0"));
        Assert.Equal(0L, await e.ContarAsync("core_bitacora", "entidad = 'pos_pago' AND accion = 'devolver'"));
        Assert.Equal(0L, await e.ContarAsync("core_bitacora", "entidad = 'fin_abono' AND accion = 'revertir'"));
        Assert.Equal(0L, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.abono.revertido'"));
        Assert.Equal(saldoAntes, await SaldoDelClienteAsync(c));

        await e.EjecutarAsync("DROP TRIGGER prueba_falla_evento_devuelto");
        var buena = await RevertirAsync(c, cuerpo, "bien-" + Guid.NewGuid().ToString("N"));
        Assert.True(buena.Estado == HttpStatusCode.Created, buena.Texto);
        Assert.Equal(2L, await e.ContarAsync("pos_pago", "importe < 0"));
        Assert.Equal(2L, await e.ContarAsync("core_bitacora", "entidad = 'pos_pago' AND accion = 'devolver'"));
    }

    [Fact(Timeout = Limite)]
    public async Task NFR_INT_02_la_reversa_repetida_con_la_misma_clave_a_la_vez_es_una_sola_y_con_otro_cuerpo_es_422()
    {
        var c = await PrepararAsync(MySql, RutaDeMigracionesDelProducto);
        using var m = c.M;
        var e = m.E;
        for (var i = 0; i < Repeticiones; i++)
        {
            var abono = await AbonoGrandeAsync(c);
            var operacion = Guid.CreateVersion7();
            var autorizacion = await AutorizarAsync(c, abono, operacion);
            var clave = "idem-" + Guid.NewGuid().ToString("N");
            var cuerpo = Reversa(c, abono, operacion, autorizacion);

            var primeras = await JuntasAsync(Enumerable.Range(0, 3).Select(_ => (Func<Task<RespuestaHttp>>)(() => RevertirAsync(c, cuerpo, clave))).ToArray());

            // Contrato (IdempotenciaMiddleware): la petición que pierde la clave espera a la ganadora y recibe su misma respuesta guardada (201 con el mismo cuerpo); si agota sus tres
            // intentos sin verla, 409 core.idempotencia.en_proceso, y si la base la revirtió por un bloqueo, 409 core.operacion.reintentable. Ninguna de las dos 409 se guarda:
            // la perdedora reintenta con la misma clave y debe recibir el mismo resultado final.
            SinErroresDelServidor(primeras);
            Assert.All(primeras, r => Assert.True(
                r.Estado == HttpStatusCode.Created || (r.Estado == HttpStatusCode.Conflict && r.Codigo is "core.idempotencia.en_proceso" or "core.operacion.reintentable"), r.Texto));
            var iguales = primeras.ToList();
            for (var k = 0; k < iguales.Count; k++)
            {
                for (var intento = 0; intento < 5 && iguales[k].Estado != HttpStatusCode.Created; intento++)
                {
                    iguales[k] = await RevertirAsync(c, cuerpo, clave);
                }
            }

            Assert.All(iguales, r => Assert.True(r.Estado == HttpStatusCode.Created, r.Texto));
            Assert.Single(iguales.Select(r => r.Texto).Distinct());
            Assert.Equal(2L * (i + 1), await e.ContarAsync("pos_pago", "importe < 0"));
            Assert.Equal(i + 1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.abono.revertido'"));
            Assert.Equal(2L * (i + 1), await e.ContarAsync("core_bitacora", "entidad = 'pos_pago' AND accion = 'devolver'"));

            // La misma clave con otro cuerpo (otra operación): 422 y nada cambia; con el mismo cuerpo otra vez, la misma respuesta.
            var otro = await RevertirAsync(c, Reversa(c, abono, Guid.CreateVersion7(), autorizacion), clave);
            Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.idempotencia.cuerpo_distinto"), (otro.Estado, otro.Codigo));
            var repetida = await RevertirAsync(c, cuerpo, clave);
            Assert.Equal((HttpStatusCode.Created, iguales[0].Texto), (repetida.Estado, repetida.Texto));
            Assert.Equal(2L * (i + 1), await e.ContarAsync("pos_pago", "importe < 0"));
            Assert.Equal(i + 1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.abono.revertido'"));
            Assert.Equal(500m, await SaldoDelClienteAsync(c));
        }
    }

    [Fact(Timeout = Limite)]
    public async Task BR_FIN_003_revertir_un_abono_y_registrar_otro_abono_del_mismo_cliente_a_la_vez_cuadran_el_saldo()
    {
        var c = await PrepararAsync(MySql, RutaDeMigracionesDelProducto);
        using var m = c.M;
        var e = m.E;
        for (var i = 0; i < Repeticiones; i++)
        {
            var abono = await AbonoGrandeAsync(c);
            var operacion = Guid.CreateVersion7();
            var autorizacion = await AutorizarAsync(c, abono, operacion);

            var juntas = await JuntasAsync<object>(
                async () => await RevertirAsync(c, Reversa(c, abono, operacion, autorizacion)),
                async () => await AbonarAsync(c, 50.11m));
            var rReversa = (RespuestaHttp)juntas[0];

            Assert.True(rReversa.Estado == HttpStatusCode.Created, rReversa.Texto);
            var abonosVigentes = i + 1;
            var saldo = await SaldoDelClienteAsync(c);
            Assert.Equal(500m - (50.11m * abonosVigentes), saldo);

            // Saldo del cliente = Σ documentos − Σ aplicaciones vigentes (una reversa resta la aplicación que deshace); consulta de solo lectura.
            var segunLosMovimientos = await e.ConsultarEscalarAsync<decimal>(
                "SELECT COALESCE(SUM(d.importe), 0) - COALESCE((SELECT SUM(CASE WHEN a.tipo = 'reversa' THEN -a.importe ELSE a.importe END) FROM fin_abono_aplicacion a), 0) FROM fin_documento_cobrar d");
            Assert.Equal(segunLosMovimientos, saldo);
            await EscenarioFinanzas.AssertSaldosIgualesALosMovimientosAsync(e);

            // El esperado del turno = fondo + efectivo neto (cobros menos devoluciones en efectivo).
            var neto = await e.ConsultarEscalarAsync<decimal>($"SELECT COALESCE(SUM(importe - cambio), 0) FROM pos_pago WHERE turno_id = UUID_TO_BIN('{c.Turno}') AND forma_pago_id = 'efectivo'");
            var esperado = await EsperadoEnEfectivoAsync(c);
            Assert.Equal(100m + neto, esperado);
            Assert.Equal(100m + (50.11m * abonosVigentes), esperado);
        }

        Assert.Equal((long)Repeticiones, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.abono.revertido'"));
    }
}
