using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using static Plataforma.Pruebas.Integracion.Sincronizacion.Central.ArnesDeAplicacion;
using M = Plataforma.Pruebas.Integracion.Sincronizacion.Central.ModuloDeAplicacionDePrueba;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-419 (SYN-03): aplicación en el central (SPEC-SYN-002 §8.3) con el módulo de prueba. Criterios 1 a 8 y 10 de la ficha; CP-SYN-63, 64 y 65.
/// Carreras con barreras (TaskCompletionSource), nunca con esperas a ciegas. Datos ficticios.
/// </summary>
public sealed class AplicacionEnElCentralPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly TimeSpan Barrera = TimeSpan.FromSeconds(60);

    /// <summary>Tope para que una vuelta vuelva con el candado de su sucursal ocupado: el candado espera 10 s; el comando de MySQL corta a los 30 s.</summary>
    private static readonly TimeSpan EsperaDeOcupada = TimeSpan.FromSeconds(20);

    [Fact(Timeout = 180_000)]
    public async Task IT419_1_CP_SYN_63_una_venta_con_tres_lineas_y_pago_se_ve_completa_o_no_se_ve()
    {
        var (c, e, token, servidor) = await CentralAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _c = c;
        using var _s = servidor;
        var doc = G(1);
        var op = G(1, 0xa01);
        await EnviarAsync(c, token, S1, 1,
        [
            new(M.Documento, Documento(doc, "7253.89"), op), new(M.Linea, Importe(doc, "2417.63"), op), new(M.Linea, Importe(doc, "2417.63"), op),
            new(M.Linea, Importe(doc, "2418.63"), op), new(M.Pago, Importe(doc, "7253.89"), op),
        ]);

        // El central «se apaga» después de aplicar el tercer evento de la operación.
        using var corte = new CancellationTokenSource();
        var vistos = 0;
        e.Antes = (_, _) =>
        {
            if (++vistos == 4)
            {
                corte.Cancel();
                throw new OperationCanceledException(corte.Token);
            }

            return Task.CompletedTask;
        };
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => c.AplicarAsync(S1, corte.Token));

        Assert.Equal(3, e.Orden.Count);
        Assert.Equal(0, await NumeroAsync(c, "SELECT (SELECT COUNT(*) FROM prueba_documento) + (SELECT COUNT(*) FROM prueba_linea) + (SELECT COUNT(*) FROM prueba_pago)"));
        Assert.Equal(5, await NumeroAsync(c, "SELECT COUNT(*) FROM syn_bandeja_entrada WHERE estado = 'recibido'"));
        Assert.Equal(0, await NumeroAsync(c, "SELECT COUNT(*) FROM syn_revision"));
        Assert.Equal(0, await AplicadoHastaAsync(c, S1));

        e.Antes = null;
        var vuelta = await c.AplicarAsync(S1);

        Assert.Equal(1, vuelta.Aplicadas);
        Assert.Equal(1, await NumeroAsync(c, "SELECT COUNT(*) FROM prueba_documento"));
        Assert.Equal(3, await NumeroAsync(c, "SELECT COUNT(*) FROM prueba_linea"));
        Assert.Equal(1, await NumeroAsync(c, "SELECT COUNT(*) FROM prueba_pago"));
        Assert.Equal("7253.89", await TextoAsync(c, "SELECT SUM(importe) FROM prueba_linea"));
        Assert.Equal(5, await NumeroAsync(c, "SELECT COUNT(*) FROM syn_bandeja_entrada WHERE estado = 'aplicado' AND aplicado_en IS NOT NULL"));
        Assert.Equal(5, await AplicadoHastaAsync(c, S1));

        // Un aplicador que falla a media operación tampoco deja nada: el primer evento se revierte con ella.
        var falla = G(3);
        e.DocumentosQueFallan[falla] = true;
        await EnviarAsync(c, token, S1, 6, [new(M.Linea, Importe(G(2), "1.11"), G(2, 0xa01)), new(M.Linea, Importe(falla, "2.22"), G(2, 0xa01))]);
        Assert.Equal(1, (await c.AplicarAsync(S1)).Detenidas);
        Assert.Equal(0, await NumeroAsync(c, $"SELECT COUNT(*) FROM prueba_linea WHERE documento_id = UUID_TO_BIN('{G(2)}')"));
        Assert.Equal("enRevision/error", await RevisionAsync(c, 2));
        Assert.Equal(5, await AplicadoHastaAsync(c, S1));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT419_2_lo_aplicado_no_se_vuelve_a_aplicar_y_reprocesarlo_deja_las_mismas_filas()
    {
        var (c, e, token, servidor) = await CentralAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _c = c;
        using var _s = servidor;
        var doc = G(2);
        var op = G(2, 0xa01);
        await EnviarAsync(c, token, S1, 1, [new(M.Documento, Documento(doc, "4835.26"), op), new(M.Linea, Importe(doc, "2417.63"), op), new(M.Linea, Importe(doc, "2417.63"), op)]);

        Assert.Equal(1, (await c.AplicarAsync(S1)).Aplicadas);
        Assert.Equal(0, (await c.AplicarAsync(S1)).Aplicadas);
        Assert.Equal(1, await NumeroAsync(c, "SELECT MAX(veces) FROM prueba_aplicacion"));
        Assert.Equal(3, e.Llamados.Count);

        // Reproceso forzado: las llaves son los identificadores globales y nada cambia.
        _ = await c.EjecutarSqlAsync("UPDATE syn_bandeja_entrada SET estado = 'recibido', aplicado_en = NULL");
        Assert.Equal(1, (await c.AplicarAsync(S1)).Aplicadas);

        Assert.Equal(1, await NumeroAsync(c, "SELECT COUNT(*) FROM prueba_documento"));
        Assert.Equal(2, await NumeroAsync(c, "SELECT COUNT(*) FROM prueba_linea"));
        Assert.Equal("4835.26", await TextoAsync(c, "SELECT SUM(importe) FROM prueba_linea"));
        Assert.Equal(3, await AplicadoHastaAsync(c, S1));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT419_3_CP_SYN_64_una_operacion_en_revision_solo_detiene_a_las_que_tocan_su_documento()
    {
        var (c, e, token, servidor) = await CentralAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _c = c;
        using var _s = servidor;
        var d1 = G(101);
        e.DocumentosQueFallan[d1] = true;
        var eventos = new List<EventoDePrueba> { Linea(1, G(100)), Linea(2, d1) };
        eventos.AddRange(Enumerable.Range(3, 8).Select(k => Linea(k, G(100 + k - 1))));
        eventos.Add(Linea(11, d1, "11.11"));
        await EnviarAsync(c, token, S1, 1, eventos);

        var vuelta = await c.AplicarAsync(S1);

        Assert.Equal(9, vuelta.Aplicadas);
        Assert.Equal(2, vuelta.Detenidas);
        Assert.Equal([1L, 3, 4, 5, 6, 7, 8, 9, 10], e.Orden);
        Assert.Equal("enRevision/error", await RevisionAsync(c, 2));
        Assert.Equal("enEspera/detras", await RevisionAsync(c, 11));
        Assert.Equal(1, await NumeroAsync(c, $"SELECT COUNT(*) FROM syn_revision r JOIN syn_revision d ON d.id = r.detras_de WHERE r.operacion_id = UUID_TO_BIN('{G(11, 0xa01)}') AND d.operacion_id = UUID_TO_BIN('{G(2, 0xa01)}')"));
        Assert.Equal("enEspera", await EstadoDeEventoAsync(c, S1, 11));
        Assert.Equal(1, await AplicadoHastaAsync(c, S1));

        // Otra vuelta no cambia nada: la 11 sigue detrás de la 2.
        Assert.Equal(0, (await c.AplicarAsync(S1)).Aplicadas);
        Assert.Equal("enEspera/detras", await RevisionAsync(c, 11));

        // La persona reintenta la 2 después de «actualizar el central»: se aplica, y la 11 detrás de ella.
        _ = e.DocumentosQueFallan.TryRemove(d1, out _);
        var resuelta = await c.ResolverAsync(await IdDeRevisionAsync(c, 2), "reintentar", Nota);

        Assert.True(resuelta.EsCorrecto, resuelta.Error?.Codigo);
        Assert.Equal(("cerrada", "aplicada", Nota, EscenarioCentral.AdministradorId), (resuelta.Valor.Estado, resuelta.Valor.Resolucion, resuelta.Valor.Nota, resuelta.Valor.ResueltoPor));
        Assert.Equal([1L, 3, 4, 5, 6, 7, 8, 9, 10, 2, 11], e.Orden);
        Assert.Equal("cerrada/detras", await RevisionAsync(c, 11));
        Assert.Equal(11, await AplicadoHastaAsync(c, S1));
        Assert.Equal(0, await NumeroAsync(c, "SELECT COUNT(*) FROM syn_revision_clave"));
        Assert.Equal(1, await NumeroAsync(c,
            $"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'revision' AND accion = 'reintentar' AND usuario_id = UUID_TO_BIN('{EscenarioCentral.AdministradorId}') "
            + $"AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.nota')) = '{Nota}' AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.resultado')) = 'aplicada'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT419_4_CP_SYN_65_un_producto_de_otra_empresa_va_a_revision_alerta_y_no_escribe_nada()
    {
        var (c, e, token, servidor) = await CentralAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _c = c;
        using var _s = servidor;
        var ajeno = G(1, 0xc01);
        _ = await c.EjecutarSqlAsync($"INSERT INTO prueba_producto (id, empresa_id) VALUES (UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'))");
        await EnviarAsync(c, token, S1, 1,
            [new(M.ProductoCitado, Cita(G(201), "productoId", ajeno), G(1, 0xa01)), Linea(2, G(202)), Linea(3, G(203))]);

        // El sobre mismo de la 3 queda con otra empresa (la recepción ya lo habría rechazado; aquí se prueba la segunda barrera).
        _ = await c.EjecutarSqlAsync($"UPDATE syn_bandeja_entrada SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}') WHERE id = UUID_TO_BIN('{IdDeEvento(S1, 3)}')");
        var vuelta = await c.AplicarAsync(S1);

        Assert.Equal((1, 2), (vuelta.Aplicadas, vuelta.Detenidas));
        Assert.Equal("enRevision/otraEmpresa", await RevisionAsync(c, 1));
        Assert.Equal($"pruebac.producto/{ajeno}", await TextoAsync(c, $"SELECT CONCAT(referencia_tipo, '/', BIN_TO_UUID(referencia_id)) FROM syn_revision WHERE operacion_id = UUID_TO_BIN('{G(1, 0xa01)}')"));
        Assert.Equal(0, await NumeroAsync(c, "SELECT COUNT(*) FROM prueba_cita"));
        Assert.Equal("enRevision/otraEmpresa", await RevisionAsync(c, 3));
        Assert.Equal("syn.evento", await TextoAsync(c, $"SELECT referencia_tipo FROM syn_revision WHERE operacion_id = UUID_TO_BIN('{G(3, 0xa01)}')"));
        Assert.DoesNotContain(IdDeEvento(S1, 3), e.Llamados);
        Assert.Equal(0, await NumeroAsync(c, $"SELECT COUNT(*) FROM prueba_linea WHERE documento_id = UUID_TO_BIN('{G(203)}')"));
        Assert.Equal(2, await NumeroAsync(c, "SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'revision' AND accion = 'alerta_identidad_ajena'"));
        Assert.Equal("alerta_identidad_ajena", await TextoAsync(c, $"SELECT alerta FROM syn_estado_sucursal WHERE sucursal_id = UUID_TO_BIN('{S1}')"));
        Assert.Equal(0, await AplicadoHastaAsync(c, S1));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT419_5_una_referencia_que_llega_despues_espera_y_pasadas_las_horas_va_a_revision()
    {
        var (c, e, token, servidor) = await CentralAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _c = c;
        using var _s = servidor;
        var registro = G(1, 0xb01);
        await EnviarAsync(c, token, S1, 1,
        [
            new(M.CitaDeRegistro, Cita(G(301), "registroId", registro), G(1, 0xa01)), Linea(2, G(302)),
            new(M.RegistroCreado, "{\"registroId\":\"" + registro + "\"}", G(3, 0xa01)),
        ]);

        var primera = await c.AplicarAsync(S1);

        Assert.Equal((2, 1), (primera.Aplicadas, primera.Detenidas));
        Assert.Equal("enEspera/falta", await RevisionAsync(c, 1));
        Assert.Equal([2L, 3], e.Orden);
        Assert.Equal(0, await AplicadoHastaAsync(c, S1));

        Assert.Equal(1, (await c.AplicarAsync(S1)).Aplicadas);
        Assert.Equal([2L, 3, 1], e.Orden);
        Assert.Equal("cerrada/falta", await RevisionAsync(c, 1));
        Assert.Equal(3, await AplicadoHastaAsync(c, S1));

        // La 4 cita un registro que nunca llega: a las 23 h sigue en espera; a las 25 h, a revisión.
        await EnviarAsync(c, token, S1, 4, [new(M.CitaDeRegistro, Cita(G(304), "registroId", G(2, 0xb01)), G(4, 0xa01))]);
        _ = await c.AplicarAsync(S1);
        c.Reloj.Avanzar(TimeSpan.FromHours(23));
        _ = await c.AplicarAsync(S1);
        Assert.Equal("enEspera/falta", await RevisionAsync(c, 4));
        Assert.Equal("enEspera", await EstadoDeEventoAsync(c, S1, 4));
        c.Reloj.Avanzar(TimeSpan.FromHours(2));
        _ = await c.AplicarAsync(S1);
        Assert.Equal("enRevision/esperaVencida", await RevisionAsync(c, 4));
        Assert.Equal("enRevision", await EstadoDeEventoAsync(c, S1, 4));
        Assert.Equal(3, await NumeroAsync(c, $"SELECT intentos FROM syn_revision WHERE operacion_id = UUID_TO_BIN('{G(4, 0xa01)}')"));
        Assert.Equal(3, await AplicadoHastaAsync(c, S1));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT419_5_la_que_esperaba_detras_de_otra_cuenta_su_falta_desde_que_empieza_a_faltar()
    {
        var (c, e, token, servidor) = await CentralAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _c = c;
        using var _s = servidor;
        var doc = G(351);
        e.DocumentosQueFallan[doc] = true;
        await EnviarAsync(c, token, S1, 1, [Linea(1, doc, "381.27"), new(M.CitaDeRegistro, Cita(doc, "registroId", G(9, 0xb01)), G(2, 0xa01))]);
        _ = await c.AplicarAsync(S1);
        Assert.Equal("enRevision/error", await RevisionAsync(c, 1));
        Assert.Equal("enEspera/detras", await RevisionAsync(c, 2));

        // 25 h detrás de la 1; al resolverla, la 2 corre por primera vez y le falta su registro: empieza a esperar, no vence.
        c.Reloj.Avanzar(TimeSpan.FromHours(25));
        e.DocumentosQueFallan.Clear();
        Assert.True((await c.ResolverAsync(await IdDeRevisionAsync(c, 1), "reintentar", Nota)).EsCorrecto);
        Assert.Equal("cerrada/error", await RevisionAsync(c, 1));
        Assert.Equal("enEspera/falta", await RevisionAsync(c, 2));
        c.Reloj.Avanzar(TimeSpan.FromHours(23));
        _ = await c.AplicarAsync(S1);
        Assert.Equal("enEspera/falta", await RevisionAsync(c, 2));
        c.Reloj.Avanzar(TimeSpan.FromHours(2));
        _ = await c.AplicarAsync(S1);
        Assert.Equal("enRevision/esperaVencida", await RevisionAsync(c, 2));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT419_5_una_cola_larga_en_espera_no_deja_fuera_a_las_nuevas()
    {
        var (c, e, token, servidor) = await CentralAsync(
            MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Sincronizacion:Aplicacion:OperacionesPorVuelta"] = "4" });
        await using var _c = c;
        using var _s = servidor;
        await EnviarAsync(c, token, S1, 1, [.. Enumerable.Range(1, 5).Select(k => new EventoDePrueba(M.CitaDeRegistro, Cita(G(360 + k), "registroId", G(20 + k, 0xb01)), G(k, 0xa01)))]);
        var primera = await c.AplicarAsync(S1);
        var segunda = await c.AplicarAsync(S1);
        Assert.Equal((0, 4, 0, 4), (primera.Aplicadas, primera.Detenidas, segunda.Aplicadas, segunda.Detenidas));
        Assert.Equal(5, await NumeroAsync(c, "SELECT COUNT(*) FROM syn_bandeja_entrada WHERE estado = 'enEspera'"));

        // Cinco en espera y tope de cuatro: tres de las que esperan (las más antiguas) y una nueva, que se aplica en esta misma vuelta.
        await EnviarAsync(c, token, S1, 6, [Linea(6, G(366), "52.18")]);
        e.Orden.Clear();
        var vuelta = await c.AplicarAsync(S1);

        Assert.Equal((1, 3), (vuelta.Aplicadas, vuelta.Detenidas));
        Assert.Equal([6L], e.Orden);
        Assert.Equal(3, await NumeroAsync(c, "SELECT COUNT(*) FROM syn_revision WHERE estado = 'enEspera' AND intentos = 3"));
        Assert.Equal("aplicado", await EstadoDeEventoAsync(c, S1, 6));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT419_6_los_conversores_llevan_el_cuerpo_a_la_version_del_aplicador_y_lo_que_no_se_puede_va_a_revision()
    {
        var (c, e, token, servidor) = await CentralAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _c = c;
        using var _s = servidor;
        await EnviarAsync(c, token, S1, 1,
        [
            new(M.Convertido, "{\"v\":1}", G(1, 0xa01)), new(M.Convertido, "{\"v\":5}", G(2, 0xa01), 5),
            new("pruebac.desconocido.registrado", "{\"v\":1}", G(3, 0xa01)),
        ]);

        var vuelta = await c.AplicarAsync(S1);

        Assert.Equal((1, 2), (vuelta.Aplicadas, vuelta.Detenidas));
        Assert.Equal(["3:{\"v\":3,\"paso1\":true,\"paso2\":true}"], e.CuerposConvertidos);
        Assert.Equal("enRevision/version", await RevisionAsync(c, 2));
        Assert.Equal("enRevision/sinAplicador", await RevisionAsync(c, 3));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT419_7_sucursales_en_paralelo_y_un_solo_aplicador_por_sucursal()
    {
        var (c, e, token, servidor) = await CentralAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _c = c;
        using var _s = servidor;
        var (_, token2, servidor2) = await c.EnlaceConTokenAsync(S2);
        using var _s2 = servidor2;
        await EnviarAsync(c, token, S1, 1, [Linea(1, G(701))]);
        await EnviarAsync(c, token2, S2, 1, [Linea(2, G(702))]);

        // Cada sucursal espera, dentro de su aplicación, a que la otra llegue: solo termina si las dos corren a la vez.
        var llegoS1 = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var llegoS2 = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        e.Antes = async (sobre, ct) =>
        {
            (sobre.SucursalId == S1 ? llegoS1 : llegoS2).TrySetResult();
            await (sobre.SucursalId == S1 ? llegoS2 : llegoS1).Task.WaitAsync(Barrera, ct);
        };
        var ambas = await Task.WhenAll(c.AplicarAsync(S1), c.AplicarAsync(S2));
        Assert.Equal([1, 1], ambas.Select(v => v.Aplicadas));

        // Misma sucursal: mientras una aplicación está dentro, la segunda no trabaja.
        await EnviarAsync(c, token, S1, 2, [Linea(3, G(703)), Linea(4, G(704)), Linea(5, G(705))]);
        var dentro = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var soltar = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        e.Antes = async (_, ct) =>
        {
            dentro.TrySetResult();
            await soltar.Task.WaitAsync(Barrera, ct);
        };
        var primera = c.AplicarAsync(S1);
        await dentro.Task.WaitAsync(Barrera);

        // La primera vuelta retiene el candado (y la fila de la sucursal) hasta que se suelte. La segunda espera el candado sus 10 s y vuelve
        // «ocupada» sin tocar la base, con la primera todavía dentro. Sin candado (M13) se queda bloqueada en la fila de la sucursal detrás de la
        // primera: la espera acotada la hace fallar por aserción y no por el tiempo de comando de MySQL (30 s).
        var intento = c.AplicarAsync(S1);
        bool volvioOcupada;
        try
        {
            var volvio = await Task.WhenAny(intento, Task.Delay(EsperaDeOcupada)) == intento;
            volvioOcupada = volvio && intento.IsCompletedSuccessfully && (await intento).Ocupada;
        }
        finally
        {
            soltar.TrySetResult();
        }

        Assert.True(volvioOcupada, "M13: la segunda vuelta de la misma sucursal no volvió ocupada mientras la primera seguía dentro (falta el candado por sucursal)");
        var segunda = await intento;
        var resultado = await primera;

        Assert.True(segunda.Ocupada);
        Assert.Equal(0, segunda.Aplicadas);
        Assert.Equal(3, resultado.Aplicadas);

        // Un lote que llega mientras se aplica: sin interbloqueo ni pérdida.
        await EnviarAsync(c, token, S1, 5, [Linea(6, G(706))]);
        dentro = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        soltar = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var aplicando = c.AplicarAsync(S1);
        await dentro.Task.WaitAsync(Barrera);
        var recibiendo = c.ConTokenAsync("eventos", token, Lote(S1, 6, [Linea(7, G(707))]));
        soltar.SetResult();
        Assert.Equal(1, (await aplicando).Aplicadas);
        Assert.Equal(HttpStatusCode.OK, (await recibiendo).Estado);
        e.Antes = null;
        Assert.Equal(1, (await c.AplicarAsync(S1)).Aplicadas);

        Assert.Equal(1, await NumeroAsync(c, "SELECT MAX(veces) FROM prueba_aplicacion"));
        Assert.Equal(7, await NumeroAsync(c, "SELECT COUNT(*) FROM prueba_aplicacion"));
        Assert.Equal(6, await AplicadoHastaAsync(c, S1));
        Assert.Equal(1, await AplicadoHastaAsync(c, S2));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT419_7_la_tarea_del_central_aplica_sola_al_recibir_un_lote()
    {
        var (c, e, token, servidor) = await CentralAsync(
            MySql, RutaDeMigracionesDelProducto,
            new Dictionary<string, string?> { ["Plataforma:Sincronizacion:Aplicacion:AplicacionAutomatica"] = "true", ["Plataforma:Sincronizacion:Aplicacion:IntervaloSegundos"] = "3600" });
        await using var _c = c;
        using var _s = servidor;
        var aplicado = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        e.Antes = (_, _) =>
        {
            aplicado.TrySetResult();
            return Task.CompletedTask;
        };

        // El intervalo es de una hora: solo el aviso de la recepción puede despertar a la tarea.
        await EnviarAsync(c, token, S1, 1, [Linea(1, G(711))]);
        await aplicado.Task.WaitAsync(Barrera);
    }

    [Fact(Timeout = 240_000)]
    public async Task IT419_8_sin_eco_lo_aplicado_en_el_central_no_escribe_en_la_bandeja_de_salida()
    {
        var (c, _, token, servidor) = await CentralAsync(
            MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Sincronizacion:Aplicacion:OperacionesPorVuelta"] = "1000" });
        await using var _c = c;
        using var _s = servidor;
        for (var desde = 1; desde <= 1000; desde += 500)
        {
            await EnviarAsync(c, token, S1, desde, [.. Enumerable.Range(desde, 500).Select(k => new EventoDePrueba(M.Eco, Importe(G(10_000 + k), "0.01"), G(k, 0xa01)))]);
        }

        Assert.Equal(1000, (await c.AplicarAsync(S1)).Aplicadas);

        Assert.Equal(1000, await NumeroAsync(c, "SELECT COUNT(*) FROM prueba_linea"));
        Assert.Equal(0, await NumeroAsync(c, "SELECT COUNT(*) FROM syn_bandeja_salida"));
        Assert.Equal(1000, await AplicadoHastaAsync(c, S1));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT419_10_aplicado_hasta_del_latido_y_de_los_eventos_no_pasa_un_hueco()
    {
        var (c, _, token, servidor) = await CentralAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _c = c;
        using var _s = servidor;
        var registro = G(3, 0xb01);
        var lote = Lote(S1, 1, [new(M.CitaDeRegistro, Cita(G(1001), "registroId", registro), G(1, 0xa01)), Linea(2, G(1002))]);
        Assert.Equal(HttpStatusCode.OK, (await c.ConTokenAsync("eventos", token, lote)).Estado);
        _ = await c.AplicarAsync(S1);

        Assert.Equal(0, (await LatidoAsync(c, token)).GetProperty("aplicadoHasta").GetInt64());
        Assert.Equal(0, (await c.ConTokenAsync("eventos", token, lote)).Cuerpo.GetProperty("aplicadoHasta").GetInt64());

        await EnviarAsync(c, token, S1, 3, [new(M.RegistroCreado, "{\"registroId\":\"" + registro + "\"}", G(3, 0xa01))]);
        _ = await c.AplicarAsync(S1);
        _ = await c.AplicarAsync(S1);

        Assert.Equal(3, (await LatidoAsync(c, token)).GetProperty("aplicadoHasta").GetInt64());
    }

    private static async Task<System.Text.Json.JsonElement> LatidoAsync(EscenarioCentral c, string token)
    {
        var r = await c.ConTokenAsync(
            "latido", token, "{\"epoca\":1,\"version\":\"1.0.0\",\"secuenciaActual\":0,\"pendientes\":0,\"versiones\":[],\"reloj\":\"2026-11-30T12:00:00Z\",\"disco\":null,\"respaldo\":null}");
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return r.Cuerpo;
    }
}
