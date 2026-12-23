using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-797 (SPEC-TAL-003 §6.1 puntos 4 a 7; BR-TAL-006 a BR-TAL-009, BR-INV-006): dos entregas, dos devoluciones o una cancelación de la misma línea que llegan a la vez. Las peticiones salen
/// juntas desde una barrera y cada caso se repite <see cref="Vueltas"/> veces con una línea nueva para que la carrera ocurra. Se afirma el conjunto de resultados (quién gana no importa) y los
/// invariantes por SQL: lo consumido, los movimientos de INV y el saldo. Códigos y rutas con literales propios (L4); datos ficticios.
/// </summary>
public sealed class SurtidoConcurrentePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const int Vueltas = 3;

    /// <summary>IT-813: víctima de un bloqueo mutuo de MySQL tras agotar los reintentos; no deja efecto alguno y el estado final es el mismo que si la otra hubiera ganado sola.</summary>
    private const string Reintentable = "core.operacion.reintentable";

    private static bool Pierde(RespuestaHttp q, HttpStatusCode estado, string codigo) => (q.Estado, q.Codigo) == (estado, codigo) || (q.Estado, q.Codigo) == (HttpStatusCode.Conflict, Reintentable);

    private sealed record Marco(EscenarioDeSesion E, Tienda T, MundoDeTaller M, string Jefe, string Almacenista, string Orden, string TecnicoId);

    private static readonly string[] PermisosDelJefe =
    [
        .. EscenarioTaller.PermisosDelAsesor, "tal.presupuesto.elaborar", "tal.presupuesto.registrar_autorizacion", "tal.importe.consultar", "tal.refaccion.solicitar", "tal.orden.cancelar",
    ];

    private static string Orden(Marco x) => $"{EscenarioTaller.Ruta}/{x.Orden}";

    /// <summary>Orden con recepción sin firma (motivo), un técnico mecánico y un almacenista; el técnico queda como responsable después de autorizar.</summary>
    private async Task<Marco> MarcoAsync()
    {
        var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe", PermisosDelJefe);
        var almacenista = await e.UsuarioConLimitesAsync("almacenista", ["tal.orden.consultar", "tal.orden.consultar_todas", "tal.refaccion.entregar", "tal.refaccion.devolver"]);
        var (mecanico, _) = await e.CrearUsuarioConRolAsync("mecanico", ["tal.orden.consultar"]);
        var tecnico = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = mecanico.Id, especialidades = "Frenos" });
        Assert.True(tecnico.Estado == HttpStatusCode.Created, tecnico.Texto);
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var x = new Marco(e, t, m, jefe, almacenista, orden, tecnico.Propiedad("id")!);
        await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        var motivo = await e.PublicarAsync($"{Orden(x)}/recepcion/aceptacion", m.Asesor, new { sinAceptacionMotivo = "Lo dejó el chofer", version = await VersionAsync(x) });
        Assert.True(motivo.Estado == HttpStatusCode.OK, motivo.Texto);
        return x;
    }

    private static async Task<int> VersionAsync(Marco x)
    {
        var r = await x.E.ObtenerAsync(Orden(x), x.M.Asesor);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return r.Cuerpo.GetProperty("version").GetInt32();
    }

    /// <summary>Presupuesta, envía y autoriza todo; asigna al técnico como responsable. Devuelve los identificadores de las líneas.</summary>
    private static async Task<string[]> AutorizadaAsync(Marco x, params (string Tipo, string Concepto, decimal Cantidad)[] lineas)
    {
        var crear = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/presupuestos", x.Jefe, new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = false, version = await VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(crear.Estado == HttpStatusCode.Created, crear.Texto);
        var version = crear.Cuerpo.GetProperty("version").GetInt32();
        foreach (var (tipo, concepto, cantidad) in lineas)
        {
            var l = await x.E.ConClaveAsync(
                HttpMethod.Post, $"{Orden(x)}/lineas", x.Jefe, new { lineaId = EscenarioTaller.NuevoId(), tipo, conceptoId = concepto, cantidad, version = await VersionAsync(x) }, EscenarioTaller.NuevoId());
            Assert.True(l.Estado == HttpStatusCode.Created, l.Texto);
        }

        var borrador = await x.E.ObtenerAsync($"{Orden(x)}/presupuestos/{version}", x.Jefe);
        var enviado = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/presupuestos/{version}/enviar", x.Jefe, new { totalEsperado = borrador.Cuerpo.GetProperty("total").GetDecimal(), version = await VersionAsync(x) },
            EscenarioTaller.NuevoId());
        Assert.True(enviado.Estado == HttpStatusCode.OK, enviado.Texto);
        string[] ids = [.. enviado.Cuerpo.GetProperty("lineas").EnumerateArray().Select(l => l.GetProperty("id").GetString()!)];
        var autorizada = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/autorizaciones", x.Jefe,
            new
            {
                autorizacionId = EscenarioTaller.NuevoId(),
                presupuestoVersion = version,
                presupuestoHuella = enviado.Propiedad("huella"),
                resultado = "total",
                lineasAutorizadas = ids,
                lineasRechazadas = Array.Empty<string>(),
                autorizo = "Chofer Ficticio",
                medio = "telefono",
                observaciones = "Autoriza por llamada",
                version = await VersionAsync(x),
            }, EscenarioTaller.NuevoId());
        Assert.True(autorizada.Estado == HttpStatusCode.Created, autorizada.Texto);
        var asignada = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/asignaciones", x.M.Asesor,
            new { asignacionId = EscenarioTaller.NuevoId(), papel = "responsable", tecnicoId = x.TecnicoId, version = await VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(asignada.Estado == HttpStatusCode.Created, asignada.Texto);
        return ids;
    }

    private static Task<RespuestaHttp> EntregarAsync(Marco x, string linea, decimal cantidad, string? entregaId = null, string? clave = null) =>
        x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/lineas/{linea}/entregas", x.Almacenista, new { entregaId = entregaId ?? EscenarioTaller.NuevoId(), cantidad, tecnicoId = x.TecnicoId },
            clave ?? EscenarioTaller.NuevoId());

    private static Task<RespuestaHttp> DevolverAsync(Marco x, string linea, string entrega, decimal cantidad, string? devolucionId = null) =>
        x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/lineas/{linea}/devoluciones", x.Almacenista,
            new { devolucionId = devolucionId ?? EscenarioTaller.NuevoId(), entregaOriginalId = entrega, cantidad, motivo = "sobrante", condicion = "vendible", reponer = false, tecnicoId = x.TecnicoId },
            EscenarioTaller.NuevoId());

    private static Task<RespuestaHttp> CancelarAsync(Marco x, int version) =>
        x.E.ConClaveAsync(HttpMethod.Post, $"{Orden(x)}/cancelar", x.Jefe, new { motivo = "El cliente desiste", autorizacionId = (string?)null, version }, EscenarioTaller.NuevoId());

    private static Task<decimal> SaldoAsync(Marco x, string concepto) =>
        x.E.ConsultarEscalarAsync<decimal>(
            $"SELECT COALESCE(SUM(existencia), 0) FROM inv_saldo WHERE concepto_id = UUID_TO_BIN('{concepto}') AND almacen_id = UUID_TO_BIN('{x.T.Almacen}')");

    private static Task<decimal> ConsumidaAsync(Marco x, string linea) =>
        x.E.ConsultarEscalarAsync<decimal>($"SELECT cantidad_consumida FROM tal_orden_linea WHERE id = UUID_TO_BIN('{linea}')");

    private static Task<long> EntregasDeAsync(Marco x, string linea, string sentido) =>
        x.E.ContarAsync("tal_entrega_refaccion", $"orden_linea_id = UUID_TO_BIN('{linea}') AND sentido = '{sentido}'");

    /// <summary>Suelta las operaciones juntas desde una barrera y espera a todas, con tope: un interbloqueo falla en vez de colgar.</summary>
    private static async Task<T[]> JuntasAsync<T>(params Func<Task<T>>[] operaciones)
    {
        var barrera = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tareas = operaciones.Select(o => Task.Run(async () =>
        {
            await barrera.Task;
            return await o();
        })).ToArray();
        barrera.SetResult();
        return await Task.WhenAll(tareas).WaitAsync(TimeSpan.FromSeconds(60));
    }

    /// <summary>Una pieza por vuelta y una línea por pieza, todas en la misma orden autorizada.</summary>
    private static async Task<(string[] Piezas, string[] Lineas)> LineasAsync(Marco x, string prefijo, decimal autorizada, decimal existencia)
    {
        var piezas = new string[Vueltas];
        for (var v = 0; v < Vueltas; v++)
        {
            piezas[v] = await x.E.ProductoAsync(x.T, $"{prefijo}-{v}", 31.07m + v, existencia: existencia, costo: 11.13m);
        }

        var lineas = await AutorizadaAsync(x, [.. piezas.Select(p => ("refaccion", p, autorizada))]);
        return (piezas, lineas);
    }

    [Fact(Timeout = 180_000)]
    public async Task IT797_1_dos_entregas_que_juntas_exceden_lo_pendiente_dejan_una_sola_y_un_BR_TAL_008()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var (piezas, lineas) = await LineasAsync(x, "TAL-CON1", autorizada: 3m, existencia: 20m);
        for (var v = 0; v < Vueltas; v++)
        {
            var r = await JuntasAsync(() => EntregarAsync(x, lineas[v], 2m), () => EntregarAsync(x, lineas[v], 2m));
            Assert.Equal(1, r.Count(q => q.Estado == HttpStatusCode.Created));
            var perdedora = r.Single(q => q.Estado != HttpStatusCode.Created);
            Assert.True(Pierde(perdedora, HttpStatusCode.UnprocessableEntity, "BR-TAL-008"), perdedora.Texto);
            Assert.Equal(2m, await ConsumidaAsync(x, lineas[v]));
            Assert.Equal(1, await EntregasDeAsync(x, lineas[v], "entrega"));
            Assert.Equal(18m, await SaldoAsync(x, piezas[v]));
        }

        Assert.Equal(Vueltas, await e.ContarAsync("inv_movimiento", "tipo = 'salida_consumo_orden'"));
        Assert.Equal(Vueltas, await e.ContarAsync("tal_entrega_refaccion"));
        Assert.Equal(Vueltas, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.refaccion.entregada'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT797_2_la_misma_entregaId_con_dos_claves_a_la_vez_registra_una_sola_entrega()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var (piezas, lineas) = await LineasAsync(x, "TAL-CON2", autorizada: 3m, existencia: 20m);
        for (var v = 0; v < Vueltas; v++)
        {
            var entregaId = EscenarioTaller.NuevoId();
            var r = await JuntasAsync(() => EntregarAsync(x, lineas[v], 1m, entregaId), () => EntregarAsync(x, lineas[v], 1m, entregaId));
            Assert.Equal(1, r.Count(q => q.Estado == HttpStatusCode.Created));
            var perdedora = r.Single(q => q.Estado != HttpStatusCode.Created);
            Assert.True(Pierde(perdedora, HttpStatusCode.Conflict, "tal.entrega_refaccion.ya_registrada"), perdedora.Texto);
            Assert.Equal(1, await e.ContarAsync("tal_entrega_refaccion", $"id = UUID_TO_BIN('{entregaId}')"));
            Assert.Equal(1m, await ConsumidaAsync(x, lineas[v]));
            Assert.Equal(19m, await SaldoAsync(x, piezas[v]));
        }

        Assert.Equal(Vueltas, await e.ContarAsync("inv_movimiento", "tipo = 'salida_consumo_orden'"));
        Assert.Equal(Vueltas, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.refaccion.entregada'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT797_3_la_misma_clave_de_idempotencia_a_la_vez_devuelve_el_mismo_movimiento()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var (piezas, lineas) = await LineasAsync(x, "TAL-CON3", autorizada: 3m, existencia: 20m);
        for (var v = 0; v < Vueltas; v++)
        {
            var (entregaId, clave) = (EscenarioTaller.NuevoId(), EscenarioTaller.NuevoId());
            var r = await JuntasAsync(() => EntregarAsync(x, lineas[v], 1m, entregaId, clave), () => EntregarAsync(x, lineas[v], 1m, entregaId, clave));

            // Cada petición recibe la respuesta guardada (201) o, si la otra va en curso, un 409; nunca una segunda entrega ni un error de servidor.
            Assert.All(r, q => Assert.True(q.Estado is HttpStatusCode.Created or HttpStatusCode.Conflict, q.Texto));
            var ganadoras = r.Where(q => q.Estado == HttpStatusCode.Created).ToArray();
            Assert.NotEmpty(ganadoras);
            Assert.Single(ganadoras.Select(q => q.Propiedad("movimientoId")).Distinct());

            // Repetida después, la misma clave devuelve el mismo movimiento sin tocar nada.
            var repetida = await EntregarAsync(x, lineas[v], 1m, entregaId, clave);
            Assert.Equal(HttpStatusCode.Created, repetida.Estado);
            Assert.Equal(ganadoras[0].Propiedad("movimientoId"), repetida.Propiedad("movimientoId"));
            Assert.Equal(1, await EntregasDeAsync(x, lineas[v], "entrega"));
            Assert.Equal(1m, await ConsumidaAsync(x, lineas[v]));
            Assert.Equal(19m, await SaldoAsync(x, piezas[v]));
        }

        Assert.Equal(Vueltas, await e.ContarAsync("inv_movimiento", "tipo = 'salida_consumo_orden'"));
        Assert.Equal(Vueltas, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.refaccion.entregada'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT797_4_dos_entregas_por_la_ultima_existencia_dejan_saldo_cero_y_un_BR_INV_006()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var (piezas, lineas) = await LineasAsync(x, "TAL-CON4", autorizada: 2m, existencia: 1m);
        for (var v = 0; v < Vueltas; v++)
        {
            var r = await JuntasAsync(() => EntregarAsync(x, lineas[v], 1m), () => EntregarAsync(x, lineas[v], 1m));
            Assert.Equal(1, r.Count(q => q.Estado == HttpStatusCode.Created));
            var perdedora = r.Single(q => q.Estado != HttpStatusCode.Created);
            Assert.True(Pierde(perdedora, HttpStatusCode.UnprocessableEntity, "BR-INV-006"), perdedora.Texto);
            Assert.Equal(0m, await SaldoAsync(x, piezas[v]));
            Assert.Equal(1m, await ConsumidaAsync(x, lineas[v]));
            Assert.Equal(1, await EntregasDeAsync(x, lineas[v], "entrega"));
        }

        Assert.Equal(0, await e.ContarAsync("inv_saldo", "existencia < 0"));
        Assert.Equal(Vueltas, await e.ContarAsync("inv_movimiento", "tipo = 'salida_consumo_orden'"));
        Assert.Equal(Vueltas, await e.ContarAsync("tal_entrega_refaccion"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT797_5_dos_devoluciones_que_juntas_exceden_lo_entregado_dejan_una_y_un_BR_TAL_009()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var (piezas, lineas) = await LineasAsync(x, "TAL-CON5", autorizada: 2m, existencia: 10m);
        for (var v = 0; v < Vueltas; v++)
        {
            var entrega = await EntregarAsync(x, lineas[v], 2m);
            Assert.True(entrega.Estado == HttpStatusCode.Created, entrega.Texto);
            var entregaId = entrega.Propiedad("entregaId")!;
            Assert.Equal(8m, await SaldoAsync(x, piezas[v]));

            var r = await JuntasAsync(() => DevolverAsync(x, lineas[v], entregaId, 2m), () => DevolverAsync(x, lineas[v], entregaId, 2m));
            Assert.Equal(1, r.Count(q => q.Estado == HttpStatusCode.Created));
            var perdedora = r.Single(q => q.Estado != HttpStatusCode.Created);
            Assert.True(Pierde(perdedora, HttpStatusCode.UnprocessableEntity, "BR-TAL-009"), perdedora.Texto);
            Assert.Equal(10m, await SaldoAsync(x, piezas[v])); // repuesto una sola vez
            Assert.Equal(1, await EntregasDeAsync(x, lineas[v], "devolucion"));
            Assert.Equal(0m, await ConsumidaAsync(x, lineas[v]));
        }

        Assert.Equal(Vueltas, await e.ContarAsync("inv_movimiento", "tipo = 'entrada_devolucion_taller'"));
        Assert.Equal(Vueltas, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.refaccion.devuelta'"));
        Assert.Equal(Vueltas, await e.ContarAsync("tal_orden_linea", "cantidad_consumida = 0 AND cantidad_no_requerida = 2"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT797_6_entrega_y_devolucion_a_la_vez_no_dejan_consumido_negativo_ni_saldo_distinto_al_de_los_movimientos()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var (piezas, lineas) = await LineasAsync(x, "TAL-CON6", autorizada: 4m, existencia: 10m);
        long salidas = 0, devoluciones = 0;
        for (var v = 0; v < Vueltas; v++)
        {
            var primera = await EntregarAsync(x, lineas[v], 2m);
            Assert.True(primera.Estado == HttpStatusCode.Created, primera.Texto);

            // En cualquier orden caben las dos: entregar 2 más (pendiente 2) y devolver 2 de la primera entrega (consumido 2).
            var r = await JuntasAsync(() => EntregarAsync(x, lineas[v], 2m), () => DevolverAsync(x, lineas[v], primera.Propiedad("entregaId")!, 2m));

            // IT-813: cada una cabe, salvo que sea la víctima de un bloqueo mutuo (409 reintentable): entonces no deja nada y el estado final es el de la otra sola.
            Assert.All(r, q => Assert.True(q.Estado == HttpStatusCode.Created || (q.Estado, q.Codigo) == (HttpStatusCode.Conflict, Reintentable), q.Texto));
            var (entregoOtra, devolvio) = (r[0].Estado == HttpStatusCode.Created, r[1].Estado == HttpStatusCode.Created);
            salidas += entregoOtra ? 2 : 1;
            devoluciones += devolvio ? 1 : 0;

            var entregado = await e.ConsultarEscalarAsync<decimal>($"SELECT COALESCE(SUM(cantidad), 0) FROM tal_entrega_refaccion WHERE orden_linea_id = UUID_TO_BIN('{lineas[v]}') AND sentido = 'entrega'");
            var devuelto = await e.ConsultarEscalarAsync<decimal>($"SELECT COALESCE(SUM(cantidad), 0) FROM tal_entrega_refaccion WHERE orden_linea_id = UUID_TO_BIN('{lineas[v]}') AND sentido = 'devolucion'");
            var consumida = await ConsumidaAsync(x, lineas[v]);
            Assert.Equal((entregoOtra ? 4m : 2m, devolvio ? 2m : 0m), (entregado, devuelto));
            Assert.Equal(entregado - devuelto, consumida);
            Assert.InRange(consumida, 0m, 4m);
            Assert.Equal(10m - entregado + devuelto, await SaldoAsync(x, piezas[v]));
        }

        Assert.Equal(0, await e.ContarAsync("tal_orden_linea", "cantidad_consumida < 0"));
        Assert.Equal(0, await e.ContarAsync("inv_saldo", "existencia < 0"));
        Assert.Equal(salidas, await e.ContarAsync("inv_movimiento", "tipo = 'salida_consumo_orden'"));
        Assert.Equal(devoluciones, await e.ContarAsync("inv_movimiento", "tipo = 'entrada_devolucion_taller'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT797_7_cancelar_la_orden_y_entregar_a_la_vez_no_dejan_una_entrega_sobre_una_orden_cancelada()
    {
        for (var vuelta = 0; vuelta < Vueltas; vuelta++)
        {
            var x = await MarcoAsync();
            using var e = x.E;
            var pieza = await e.ProductoAsync(x.T, $"TAL-CON7-{vuelta}", 47.31m, existencia: 10m, costo: 21.07m);
            var linea = (await AutorizadaAsync(x, ("refaccion", pieza, 2m)))[0];
            var version = await VersionAsync(x);

            var r = await JuntasAsync(() => CancelarAsync(x, version), () => EntregarAsync(x, linea, 1m));
            var (cancelar, entrega) = (r[0], r[1]);
            var canceladas = await e.ContarAsync("tal_orden", "estado = 'cancelada'");
            if (cancelar.Estado == HttpStatusCode.OK)
            {
                // Ganó la cancelación: la entrega ya no cabe y no queda reserva viva ni pieza sacada.
                Assert.Equal(1, canceladas);
                // IT-813: la entrega pierde por estado o como víctima de un bloqueo mutuo (409 reintentable); el estado final de abajo es el mismo.
                Assert.True(entrega.Codigo is "tal.orden.estado_no_admitido" or Reintentable, entrega.Texto);
                Assert.True(entrega.Estado is HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity, entrega.Texto);
                Assert.Equal(0, await e.ContarAsync("inv_reserva", "estado = 'activa'"));
                Assert.Equal(0, await e.ContarAsync("tal_entrega_refaccion"));
                Assert.Equal(0, await e.ContarAsync("inv_movimiento", "tipo = 'salida_consumo_orden'"));
                Assert.Equal(10m, await SaldoAsync(x, pieza));
            }
            else
            {
                // Ganó la entrega: la cancelación se rechaza (versión vieja o pieza sin resolver) y la orden sigue viva con su pieza sacada.
                Assert.Equal(HttpStatusCode.Created, entrega.Estado);
                Assert.Equal(0, canceladas);
                Assert.Contains(cancelar.Codigo, new[] { "core.version_obsoleta", "BR-TAL-017", Reintentable });
                Assert.Equal(1, await e.ContarAsync("tal_entrega_refaccion"));
                Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'salida_consumo_orden'"));
                Assert.Equal(1m, await ConsumidaAsync(x, linea));
                Assert.Equal(9m, await SaldoAsync(x, pieza));
            }

            // En ambos casos, ninguna salida sin su renglón de entrega.
            Assert.Equal(await e.ContarAsync("tal_entrega_refaccion", "sentido = 'entrega'"), await e.ContarAsync("inv_movimiento", "tipo = 'salida_consumo_orden'"));
        }
    }
}
