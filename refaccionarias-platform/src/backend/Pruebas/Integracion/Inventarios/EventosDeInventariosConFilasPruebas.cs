using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Aplicacion.Sincronizacion;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Xunit;
using static Plataforma.Pruebas.Integracion.Inventarios.EscenarioExistenciaRed;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// IT-840 (SPEC-SYN-002 §7.3 «regla del evento completo»; DEC-304; BR-INV-001 y BR-INV-002): los eventos de INV llevan <c>filas</c> de la sucursal que los publica y el central las copia sin
/// recalcular existencias ni costos, con lo que antes se perdía (quién y desde qué terminal, los identificadores de las líneas de una solicitud). Cada lado de un traspaso queda en su
/// sucursal. Un evento anterior, sin <c>filas</c>, se aplica por la ruta de siempre. Hace de central la misma base, vaciadas sus tablas <c>inv_</c>. Literales propios (L4). Datos ficticios.
/// </summary>
public sealed class EventosDeInventariosConFilasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string[] TablasDeInv =
    [
        "inv_almacen", "inv_ubicacion", "inv_producto_almacen", "inv_costo", "inv_saldo", "inv_movimiento", "inv_reserva", "inv_negativo_pendiente", "inv_conteo", "inv_conteo_linea",
        "inv_ajuste", "inv_ajuste_linea", "inv_traspaso", "inv_traspaso_linea", "inv_solicitud_red", "inv_solicitud_red_linea", "inv_solicitud_red_recibida", "inv_solicitud_red_recibida_linea",
        "inv_traspaso_entrante", "inv_traspaso_entrante_linea", "inv_recepcion_red", "inv_recepcion_red_linea", "inv_existencia_red", "inv_existencia_publicada",
    ];

    /// <summary>Las tablas cuyas filas viajan completas en los eventos: se comparan todas sus columnas (menos la secuencia, que asigna quien carga).</summary>
    private static readonly string[] TablasConFilas =
    [
        "inv_movimiento", "inv_reserva", "inv_negativo_pendiente", "inv_traspaso", "inv_traspaso_linea", "inv_ajuste", "inv_ajuste_linea", "inv_conteo", "inv_conteo_linea",
    ];

    private static async Task<List<string>> LeerAsync(EscenarioDeSesion e, string consulta)
    {
        var filas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(consulta, conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            filas.Add(string.Join("|", Enumerable.Range(0, lector.FieldCount).Select(i => lector.IsDBNull(i)
                ? "NULL"
                : lector.GetValue(i) switch
                {
                    byte[] b => Convert.ToHexString(b),
                    Guid g => g.ToString(),
                    DateTime f => f.ToString("O", CultureInfo.InvariantCulture),
                    var v => Convert.ToString(v, CultureInfo.InvariantCulture)!,
                })));
        }

        return filas;
    }

    private static Task VaciarAsync(EscenarioDeSesion e) =>
        e.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0; " + string.Concat(TablasDeInv.Select(t => $"DELETE FROM {t}; ")) + "SET FOREIGN_KEY_CHECKS = 1;");

    /// <summary>Los eventos de INV de la bandeja, sin terminal en el sobre (como los entrega el central a este aplicador): lo que la fila trae de más se nota en la comparación.</summary>
    private static async Task<List<SobreDeEvento>> BandejaAsync(EscenarioDeSesion e)
    {
        var sobres = new List<SobreDeEvento>();
        await using var conexion = new MySqlConnection(e.Cadena + ";GuidFormat=Binary16");
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(
            "SELECT id, tipo, version_tipo, empresa_id, sucursal_id, creado_por, secuencia, ocurrio_en, CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo LIKE 'inv.%' ORDER BY sucursal_id, secuencia",
            conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            sobres.Add(new SobreDeEvento(
                lector.GetGuid(0), lector.GetString(1), lector.GetInt32(2), Guid.Empty, lector.GetGuid(3), lector.GetGuid(4), null,
                await lector.IsDBNullAsync(5) ? null : lector.GetGuid(5), Guid.NewGuid(), 1, lector.GetInt64(6),
                new DateTimeOffset(DateTime.SpecifyKind(lector.GetDateTime(7), DateTimeKind.Utc)), lector.GetString(8)));
        }

        return sobres;
    }

    private static async Task<ResultadoDeAplicacion> AplicarAsync(EscenarioDeSesion e, SobreDeEvento sobre)
    {
        ResultadoDeAplicacion? resultado = null;
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                var aplicador = s.GetServices<IAplicadorDeEvento>().Single(a => a.Tipos.Contains(sobre.Tipo));
                resultado = await aplicador.AplicarAsync(sobre, ct);
                return resultado.Tipo == TipoDeAplicacion.Aplicado ? Resultado.Correcto() : Resultado.Fallo(new ErrorRegla("prueba.no_aplicado", "No aplicado"));
            },
            CancellationToken.None));
        return resultado!;
    }

    /// <summary>Cada sucursal en el orden de su secuencia; la que espera algo de la otra deja pasar a la otra.</summary>
    private static async Task AplicarTodoAsync(EscenarioDeSesion e, IReadOnlyList<SobreDeEvento> sobres)
    {
        var colas = sobres.GroupBy(s => s.SucursalId).Select(g => new Queue<SobreDeEvento>(g.OrderBy(s => s.Secuencia))).ToList();
        while (colas.Any(c => c.Count > 0))
        {
            var avanzo = false;
            ResultadoDeAplicacion? ultimo = null;
            string? tipo = null;
            foreach (var cola in colas)
            {
                while (cola.Count > 0)
                {
                    ultimo = await AplicarAsync(e, cola.Peek());
                    tipo = cola.Peek().Tipo;
                    if (ultimo.Tipo != TipoDeAplicacion.Aplicado)
                    {
                        Assert.True(ultimo.Tipo == TipoDeAplicacion.Falta, $"{tipo}: {ultimo.Tipo} {ultimo.Detalle} {ultimo.Referencia}");
                        break;
                    }

                    _ = cola.Dequeue();
                    avanzo = true;
                }
            }

            Assert.True(avanzo || colas.All(c => c.Count == 0), $"Nada avanza: {tipo} {ultimo?.Referencia}");
        }
    }

    private static async Task<Dictionary<string, List<string>>> FotoDeLasFilasAsync(EscenarioDeSesion e, IEnumerable<string> tablas)
    {
        var foto = new Dictionary<string, List<string>>();
        foreach (var tabla in tablas)
        {
            var columnas = await LeerAsync(e, $"SELECT COLUMN_NAME FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = '{tabla}' AND COLUMN_NAME <> 'secuencia' ORDER BY ORDINAL_POSITION");
            foto[tabla] = await LeerAsync(e, $"SELECT {string.Join(", ", columnas)} FROM {tabla} ORDER BY {(tabla == "inv_movimiento" ? "creado_en, id" : "id")}");
        }

        return foto;
    }

    private static void AssertIguales(Dictionary<string, List<string>> esperada, Dictionary<string, List<string>> real)
    {
        foreach (var (nombre, filas) in esperada)
        {
            Assert.True(filas.SequenceEqual(real[nombre]), $"{nombre}:\nesperado\n{string.Join('\n', filas)}\nreal\n{string.Join('\n', real[nombre])}");
        }
    }

    private static SobreDeEvento Con(SobreDeEvento sobre, Action<JsonNode> cambio)
    {
        var cuerpo = JsonNode.Parse(sobre.Datos)!;
        cambio(cuerpo);
        return sobre with { Datos = cuerpo.ToJsonString() };
    }

    private static SobreDeEvento SinFilas(SobreDeEvento sobre) => Con(sobre, c => c.AsObject().Remove("filas"));

    private static async Task<RespuestaHttp> OkAsync(Task<RespuestaHttp> peticion)
    {
        var r = await peticion;
        Assert.True(r.Estado is HttpStatusCode.OK or HttpStatusCode.Created, r.Texto);
        return r;
    }

    private sealed record Sucursal(EscenarioDeSesion E, string Autoriza);

    /// <summary>
    /// Una sucursal con entradas y salidas, un movimiento manual con observaciones y terminal, una reserva en parte consumida, un negativo autorizado y regularizado, un ajuste, un traspaso
    /// entre almacenes recibido y cerrado con diferencia y un conteo autorizado.
    /// </summary>
    private async Task<Sucursal> OperarAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var autoriza = await e.UsuarioConLimiteAsync("autoriza", [PermisosDeInventarios.TraspasoAutorizar, PermisosDeInventarios.AjusteAutorizar], null);
        var recibe = await e.UsuarioConLimiteAsync("recibe", [PermisosDeInventarios.TraspasoRecibir, PermisosDeInventarios.ExistenciaConsultar], null);
        var bodega = await e.AlmacenAsync(admin, "BODEGA");
        var mostrador = await e.AlmacenAsync(admin, "MOSTRADOR");
        var unidad = await e.UnidadAsync(admin);
        var motivo = await e.MotivoAsync(admin);
        var a = await e.ProductoAsync(admin, unidad, "FIL-A");
        var b = await e.ProductoAsync(admin, unidad, "FIL-B");

        Assert.True((await e.EntradaAsync(admin, a, bodega, 10m, 8m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, a, mostrador, 7m, 14.3333m)).EsCorrecto);
        Assert.True((await e.SalidaAsync(admin, a, mostrador, 3m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, b, bodega, 9m, 4.1m)).EsCorrecto);

        // Un movimiento manual con observaciones.
        var manual = await e.PublicarAsync("/api/v1/inv/movimientos", admin, new { tipo = "entrada_ajuste", conceptoId = b, almacenId = bodega, cantidad = 1, costoUnitario = 4.1, motivoId = motivo, observaciones = "Observación ficticia del movimiento" });
        Assert.True(manual.Estado is HttpStatusCode.Created or HttpStatusCode.OK, manual.Texto);

        // Una reserva en parte consumida.
        var orden = EscenarioInventarios.Linea("tal.orden_linea");
        Assert.True((await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().ReservarAsync(orden, Guid.Parse(b), Guid.Parse(bodega), 3m, e.Reloj.Ahora.AddDays(3), false, CancellationToken.None))).EsCorrecto);
        var consumo = await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().ConsumirReservaAsync(
            orden, EscenarioInventarios.Linea("tal.entrega_refaccion"), "salida_consumo_orden", 1m, CancellationToken.None));
        Assert.True(consumo.EsCorrecto, consumo.Error?.Mensaje);

        // Una salida autorizada sin existencia deja un negativo pendiente; dos entradas lo regularizan.
        var c = await e.ProductoAsync(admin, unidad, "FIL-C");
        var sup = await e.UsuarioAsync("sup", PermisosDeInventarios.NegativoAutorizar);
        await e.NegativoPermitidoAsync(admin, true);
        Assert.True((await e.EntradaAsync(admin, c, bodega, 2m, 6m)).EsCorrecto);
        var venta = EscenarioInventarios.Linea("ven.documento_linea");
        var pide = await Assert.ThrowsAsync<RequiereAutorizacionException>(() => e.SalidaAsync(admin, c, bodega, 5m, venta));
        _ = await OkAsync(e.PublicarAsync($"/api/v1/core/autorizaciones/{pide.Solicitud.SolicitudId}/aprobar", sup, new { motivo = "Cliente de confianza" }));
        Assert.True((await e.SalidaAsync(admin, c, bodega, 5m, venta, pide.Solicitud.SolicitudId)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, c, bodega, 1m, 6m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, c, bodega, 4m, 6m)).EsCorrecto);

        var ajuste = await OkAsync(e.PublicarAsync("/api/v1/inv/ajustes", admin, new
        {
            clase = "ajuste",
            almacenId = bodega,
            motivoId = motivo,
            observaciones = "Ajuste ficticio",
            lineas = new object[] { new { conceptoId = b, sentido = 1, cantidad = 2, costoUnitario = 5.5 }, new { conceptoId = a, sentido = -1, cantidad = 1 } },
        }));
        if (ajuste.Propiedad("estado") == "solicitado")
        {
            _ = await OkAsync(e.PublicarAsync($"/api/v1/inv/ajustes/{ajuste.Propiedad("id")}/autorizar", autoriza, new { version = 1 }));
        }

        var traspaso = await OkAsync(e.PublicarAsync("/api/v1/inv/traspasos", admin, new { almacenOrigenId = bodega, almacenDestinoId = mostrador, lineas = new[] { new { conceptoId = a, cantidad = 4 } } }));
        var id = traspaso.Propiedad("id")!;
        _ = await OkAsync(e.PublicarAsync($"/api/v1/inv/traspasos/{id}/autorizar", autoriza, new { version = 1 }));
        var enviado = await OkAsync(e.PublicarAsync($"/api/v1/inv/traspasos/{id}/enviar", admin, new { version = 2 }));
        var linea = enviado.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString();
        var recibido = await OkAsync(e.PublicarAsync($"/api/v1/inv/traspasos/{id}/recibir", recibe, new { lineas = new[] { new { lineaId = linea, cantidadRecibida = 3, cantidadDanada = 0 } }, version = 3 }));
        _ = await OkAsync(e.PublicarAsync($"/api/v1/inv/traspasos/{id}/cerrar", recibe, new { motivo = "Faltó una pieza", version = recibido.Cuerpo.GetProperty("version").GetInt32() }));

        var conteo = await OkAsync(e.PublicarAsync("/api/v1/inv/conteos", admin, new { almacenId = mostrador, tipo = "completo" }));
        var conteoId = conteo.Propiedad("id")!;
        var capturado = await OkAsync(e.PublicarAsync($"/api/v1/inv/conteos/{conteoId}/capturar", admin, new { lineas = new[] { new { conceptoId = a, cantidad = 5 } }, version = 1 }));
        var cerrado = await OkAsync(e.PublicarAsync($"/api/v1/inv/conteos/{conteoId}/cerrar", admin, new { version = capturado.Cuerpo.GetProperty("version").GetInt32() }));
        _ = await OkAsync(e.PublicarAsync($"/api/v1/inv/conteos/{conteoId}/autorizar", autoriza, new { version = cerrado.Cuerpo.GetProperty("version").GetInt32() }));
        return new Sucursal(e, autoriza);
    }

    [Fact(Timeout = 270_000)]
    public async Task IT_840_BR_INV_001_la_fila_que_aplica_el_central_es_identica_a_la_de_la_sucursal_y_la_existencia_cuadra_con_los_movimientos()
    {
        var s = await OperarAsync();
        using var e = s.E;
        var foto = await FotoDeLasFilasAsync(e, TablasConFilas);
        var sobres = await BandejaAsync(e);

        // Lo que antes se perdía existe en la sucursal y viaja: si no, la igualdad de abajo no probaría nada.
        Assert.True(await e.ContarAsync("inv_movimiento", "dispositivo_id IS NOT NULL") > 0);
        Assert.True(await e.ContarAsync("inv_movimiento", "observaciones IS NOT NULL") > 0);
        Assert.True(await e.ContarAsync("inv_movimiento", "autorizacion_id IS NOT NULL") > 0);
        Assert.True(await e.ContarAsync("inv_negativo_pendiente", "autorizacion_id IS NOT NULL AND creado_por IS NOT NULL") > 0);
        Assert.All(sobres.Where(x => TablasDeInventariosConFilas.TiposConFilas.Contains(x.Tipo)), x => Assert.NotNull(JsonNode.Parse(x.Datos)!["filas"]));
        Assert.Equal(["inv_movimiento", "inv_negativo_pendiente"], JsonNode.Parse(sobres.First(x => x.Tipo == "inv.movimiento.registrado"
            && JsonNode.Parse(x.Datos)!["negativoPendiente"] is not null).Datos)!["filas"]!.AsObject().Select(p => p.Key).Select(k => k == "libro" ? "inv_movimiento" : k).Order(StringComparer.Ordinal));

        // El evento lleva lo que antes se perdía: observaciones y autorización del movimiento, y las observaciones del ajuste (no basta con que el cuerpo las traiga).
        var delLibro = sobres.Where(x => x.Tipo == "inv.movimiento.registrado").Select(x => (Cuerpo: JsonNode.Parse(x.Datos)!, Fila: JsonNode.Parse(x.Datos)!["filas"]!["libro"]![0]!)).ToList();
        Assert.All(delLibro, x =>
        {
            Assert.Equal((string?)x.Cuerpo["observaciones"], (string?)x.Fila["observaciones"]);
            Assert.Equal((string?)x.Cuerpo["autorizacionId"], (string?)x.Fila["autorizacion_id"]);
        });
        Assert.Contains(delLibro, x => (string?)x.Fila["observaciones"] == "Observación ficticia del movimiento");
        Assert.Contains(delLibro, x => x.Fila["autorizacion_id"] is not null);
        Assert.Contains(sobres, x => x.Tipo == "inv.ajuste.solicitado" && (string?)JsonNode.Parse(x.Datos)!["filas"]!["inv_ajuste"]![0]!["observaciones"] == "Ajuste ficticio");

        await VaciarAsync(e);
        await AplicarTodoAsync(e, sobres);
        AssertIguales(foto, await FotoDeLasFilasAsync(e, TablasConFilas));
        await e.AssertSaldosIgualesALosMovimientosAsync();

        // Cada evento otra vez: nada cambia ni se suma de nuevo (BR-INV-001 y BR-INV-009).
        await AplicarTodoAsync(e, sobres);
        AssertIguales(foto, await FotoDeLasFilasAsync(e, TablasConFilas));
        foreach (var movimiento in sobres.Where(x => x.Tipo == "inv.movimiento.registrado").Reverse())
        {
            Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, movimiento)).Tipo);
        }

        AssertIguales(foto, await FotoDeLasFilasAsync(e, TablasConFilas));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 270_000)]
    public async Task IT_840_BR_INV_001_el_movimiento_restaurado_trae_su_terminal_y_su_usuario_justo_tras_aplicar_el_evento_y_se_suma_una_sola_vez()
    {
        var s = await OperarAsync();
        using var e = s.E;
        var sobres = await BandejaAsync(e);
        var primero = sobres.First(x => x.Tipo == "inv.movimiento.registrado");
        var idDelMovimiento = (string)JsonNode.Parse(primero.Datos)!["movimientoId"]!;
        var hasta = sobres.TakeWhile(x => x.Id != primero.Id).Append(primero).ToList();
        var delUsuario = (string)JsonNode.Parse(primero.Datos)!["filas"]!["libro"]![0]!["creado_por"]!;
        await VaciarAsync(e);

        // Se mira el estado justo tras el evento principal: los siguientes no lo reescriben, pero un cambio posterior podría ocultar un error.
        await AplicarTodoAsync(e, hasta);
        Assert.Equal(delUsuario, await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(creado_por) FROM inv_movimiento WHERE id = UUID_TO_BIN('{idDelMovimiento}')"));
        Assert.NotEqual(0L, await e.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM inv_movimiento WHERE id = UUID_TO_BIN('{idDelMovimiento}') AND dispositivo_id IS NOT NULL"));
        var existencia = await e.ConsultarEscalarAsync<decimal>("SELECT COALESCE(SUM(existencia), 0) FROM inv_saldo");
        Assert.Equal(await e.ConsultarEscalarAsync<decimal>("SELECT COALESCE(SUM(sentido * cantidad), 0) FROM inv_movimiento"), existencia);

        // El mismo evento otra vez no suma de nuevo.
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, hasta[^1])).Tipo);
        Assert.Equal(existencia, await e.ConsultarEscalarAsync<decimal>("SELECT COALESCE(SUM(existencia), 0) FROM inv_saldo"));
    }

    [Fact(Timeout = 270_000)]
    public async Task IT_840_SYN_002_7_3_un_evento_anterior_sin_filas_se_sigue_aplicando_por_la_ruta_de_siempre()
    {
        var s = await OperarAsync();
        using var e = s.E;
        var sobres = await BandejaAsync(e);
        var foto = await FotoDeLasFilasAsync(e, TablasConFilas);
        await VaciarAsync(e);
        await AplicarTodoAsync(e, [.. sobres.Select(SinFilas)]);

        // Lo que el cuerpo lleva queda igual; lo que no lleva (la terminal) queda como antes.
        foreach (var tabla in TablasConFilas)
        {
            Assert.Equal(foto[tabla].Count, (await FotoDeLasFilasAsync(e, [tabla]))[tabla].Count);
        }

        Assert.Equal(0, await e.ContarAsync("inv_movimiento", "dispositivo_id IS NOT NULL"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 270_000)]
    public async Task IT_840_BR_INV_002_las_filas_que_no_coinciden_con_el_cuerpo_no_se_usan()
    {
        var s = await OperarAsync();
        using var e = s.E;
        var sobres = await BandejaAsync(e);
        var primero = sobres.First(x => x.Tipo == "inv.movimiento.registrado");
        var otro = await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario WHERE nombre_acceso = 'autoriza'");
        var hasta = sobres.TakeWhile(x => x.Id != primero.Id).Append(Con(primero, c =>
        {
            c["filas"]!["libro"]![0]!["creado_por"] = otro;
            c["filas"]!["libro"]![0]!["cantidad"] = 99m;
        })).ToList();
        await VaciarAsync(e);
        await AplicarTodoAsync(e, hasta);

        // La fila dice 99 y el cuerpo, otra cantidad: se aplica por el cuerpo (ruta de siempre) y nada de la fila entra.
        var idDelMovimiento = (string)JsonNode.Parse(primero.Datos)!["movimientoId"]!;
        Assert.Equal(0, await e.ContarAsync("inv_movimiento", "cantidad = 99"));
        Assert.NotEqual(otro, await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(creado_por) FROM inv_movimiento WHERE id = UUID_TO_BIN('{idDelMovimiento}')"));
    }

    private sealed class Captura(List<string> publicados) : IEventos
    {
        public Task<long> PublicarAsync(EventoNuevo evento, CancellationToken cancelacion)
        {
            publicados.Add(evento.Cuerpo);
            return Task.FromResult(1L);
        }
    }

    [Fact(Timeout = 270_000)]
    public async Task IT_840_SYN_002_7_3_las_filas_se_leen_en_la_misma_transaccion_del_hecho()
    {
        var s = await OperarAsync();
        using var e = s.E;
        var ajuste = (await BandejaAsync(e)).First(x => x.Tipo == "inv.ajuste.solicitado");
        var cuerpo = JsonNode.Parse(ajuste.Datos)!;
        cuerpo.AsObject().Remove("filas");
        var publicado = new List<string>();

        // Un cambio sin confirmar, en la transacción de la operación: la lectura lo ve solo si es la misma transacción. Se revierte al terminar.
        _ = await e.EnOperacionAsync(servicios => servicios.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                var sql = servicios.GetRequiredService<ComandosSql>();
                _ = await sql.EjecutarAsync("UPDATE inv_ajuste SET observaciones = 'Cambio dentro de la transacción' WHERE id = @id", ct, ("@id", Guid.Parse((string)cuerpo["ajusteId"]!)));
                _ = await new EventosConFilasDeInventarios(new Captura(publicado), sql).PublicarAsync(
                    new EventoNuevo(ajuste.EmpresaId, ajuste.SucursalId, ajuste.Tipo, 1, cuerpo.ToJsonString(), DateTimeOffset.UtcNow), ct);
                return Resultado.Fallo(new ErrorRegla("prueba.revertir", "Revertir"));
            },
            CancellationToken.None));

        Assert.Equal("Cambio dentro de la transacción", (string)JsonNode.Parse(Assert.Single(publicado))!["filas"]!["inv_ajuste"]![0]!["observaciones"]!);
    }

    private static async Task<List<string>> PublicarConTopesAsync(EscenarioDeSesion e, SobreDeEvento ajuste, int? bytes, int? filas)
    {
        var cuerpo = JsonNode.Parse(ajuste.Datos)!;
        cuerpo.AsObject().Remove("filas");
        var evento = new EventoNuevo(ajuste.EmpresaId, ajuste.SucursalId, ajuste.Tipo, 1, cuerpo.ToJsonString(), DateTimeOffset.UtcNow);
        var publicado = new List<string>();
        _ = await e.EnOperacionAsync(servicios => servicios.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                var sql = servicios.GetRequiredService<ComandosSql>();
                _ = await new EventosConFilasDeInventarios(
                    new Captura(publicado), sql, bytes ?? TablasDeInventariosConFilas.MaximoDeBytes, filas ?? TablasDeInventariosConFilas.MaximoDeFilas, servicios.GetRequiredService<IBitacora>())
                    .PublicarAsync(evento, ct);
                return Resultado.Correcto();
            },
            CancellationToken.None));
        return publicado;
    }

    [Fact(Timeout = 270_000)]
    public async Task IT_840_DEC_318_el_evento_que_excede_el_tope_de_filas_viaja_sin_filas_con_marca_y_sin_error()
    {
        var s = await OperarAsync();
        using var e = s.E;
        // IT-876: el ajuste y el conteo grandes ya salen en lotes; la omisión de DEC-318 sigue para los demás eventos con líneas (traspasos).
        var ajuste = (await BandejaAsync(e)).First(x => x.Tipo == "inv.traspaso.solicitado");

        var normal = Assert.Single(await PublicarConTopesAsync(e, ajuste, null, null));
        var cuantas = JsonNode.Parse(normal)!["filas"]!.AsObject().Sum(p => p.Value!.AsArray().Count);
        Assert.True(cuantas >= 2);
        Assert.Equal(0L, await e.ContarAsync("core_bitacora", "entidad = 'inv_evento' AND accion = 'filas_omitidas'"));

        // Justo en el tope de filas sigue llevando filas; una más y viaja sin ellas.
        Assert.NotNull(JsonNode.Parse(Assert.Single(await PublicarConTopesAsync(e, ajuste, null, cuantas)))!["filas"]);
        Assert.Equal(0L, await e.ContarAsync("core_bitacora", "entidad = 'inv_evento' AND accion = 'filas_omitidas'"));
        var sin = JsonNode.Parse(Assert.Single(await PublicarConTopesAsync(e, ajuste, null, cuantas - 1)))!;
        Assert.Null(sin["filas"]);
        Assert.Equal(JsonNode.Parse(normal)!["traspasoId"]!.ToString(), sin["traspasoId"]!.ToString());
        Assert.Equal(1L, await e.ContarAsync("core_bitacora", "entidad = 'inv_evento' AND accion = 'filas_omitidas'"));
    }

    [Fact(Timeout = 270_000)]
    public async Task IT_840_DEC_318_el_tope_de_bytes_mide_el_evento_entero_y_no_solo_las_filas()
    {
        var s = await OperarAsync();
        using var e = s.E;
        // IT-876: el ajuste y el conteo grandes ya salen en lotes; la omisión de DEC-318 sigue para los demás eventos con líneas (traspasos).
        var ajuste = (await BandejaAsync(e)).First(x => x.Tipo == "inv.traspaso.solicitado");
        var normal = Assert.Single(await PublicarConTopesAsync(e, ajuste, null, null));
        var entero = System.Text.Encoding.UTF8.GetByteCount(normal);
        var soloFilas = System.Text.Encoding.UTF8.GetByteCount(JsonNode.Parse(normal)!["filas"]!.ToJsonString());
        Assert.True(entero > soloFilas + 50);

        // Con el tope igual al evento entero lleva filas; un byte menos, y aunque las filas solas caben, viaja sin ellas.
        Assert.NotNull(JsonNode.Parse(Assert.Single(await PublicarConTopesAsync(e, ajuste, entero, null)))!["filas"]);
        Assert.Null(JsonNode.Parse(Assert.Single(await PublicarConTopesAsync(e, ajuste, entero - 1, null)))!["filas"]);
        Assert.Null(JsonNode.Parse(Assert.Single(await PublicarConTopesAsync(e, ajuste, soloFilas + 1, null)))!["filas"]);
        Assert.Equal(2L, await e.ContarAsync("core_bitacora", "entidad = 'inv_evento' AND accion = 'filas_omitidas'"));
    }

    [Fact(Timeout = 270_000)]
    public async Task IT_840_BR_INV_002_la_fila_con_otro_usuario_o_terminal_que_el_sobre_no_se_usa()
    {
        var s = await OperarAsync();
        using var e = s.E;
        var sobres = await BandejaAsync(e);
        var primero = sobres.First(x => x.Tipo == "inv.movimiento.registrado");
        var otro = await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario WHERE nombre_acceso = 'autoriza'");
        var idDelMovimiento = (string)JsonNode.Parse(primero.Datos)!["movimientoId"]!;
        var hasta = sobres.TakeWhile(x => x.Id != primero.Id).Append(Con(primero, c => c["filas"]!["libro"]![0]!["creado_por"] = otro)).ToList();
        await VaciarAsync(e);
        await AplicarTodoAsync(e, hasta);
        Assert.NotEqual(otro, await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(creado_por) FROM inv_movimiento WHERE id = UUID_TO_BIN('{idDelMovimiento}')"));
    }

    // ---- las dos sucursales: cada lado de un traspaso en la suya (arnés de IT-461) ----

    private const string Ruta = "/api/v1/inv/traspasos";
    private const string RutaEntrantes = "/api/v1/inv/traspasos-entrantes";
    private const string RutaSolicitudes = "/api/v1/inv/solicitudes-red";

    private sealed record Marco(EscenarioDeSesion E, string Admin1, string Admin2, string Almacen1, string Almacen2, string Producto);

    private async Task<Marco> PrepararAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin1 = await e.AdminAsync();
        var admin2 = await e.UsuarioDeS2Async("admin2", true, [.. EscenarioInventarios.Todos, "inv.saldo.recalcular"]);
        await e.SerieAsync(admin1, "inv.traspaso");
        await e.SerieAsync(admin1, "inv.ajuste");
        var almacen1 = await e.AlmacenAsync(admin1, "BODEGA");
        var almacen2 = await e.DesdeLaSegundaAsync(HttpMethod.Post, "/api/v1/inv/almacenes", admin2, new { clave = "MOSTRADOR", nombre = "Mostrador de S2", tipo = "vendible" });
        Assert.Equal(HttpStatusCode.Created, almacen2.Estado);
        var producto = await e.ProductoAsync(admin1, await e.UnidadAsync(admin1), "FIL-RED");
        Assert.True((await e.EntradaAsync(admin1, producto, almacen1, 10m, 12.5m)).EsCorrecto);
        return new Marco(e, admin1, admin2, almacen1, almacen2.Propiedad("id")!, producto);
    }

    private static async Task<List<string>> EventosAsync(EscenarioDeSesion e, string condicion)
    {
        var textos = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand($"SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE {condicion} ORDER BY secuencia", conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            textos.Add(lector.GetString(0));
        }

        return textos;
    }

    /// <summary>Entrega el último evento de ese tipo a la otra sucursal, con el caso de uso que la sucursal receptora tiene.</summary>
    private static async Task EntregarUltimoAsync(Marco m, string tipo, Guid emisor, Guid receptora)
    {
        var cuerpo = (await EventosAsync(m.E, $"tipo = '{tipo}'")).Last();
        var resultado = (await m.E.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                var sobre = Sobre(cuerpo, null, emisor, tipo);
                var r = tipo switch
                {
                    EventosDeInventarios.SolicitudRedRegistrada => await s.GetRequiredService<Plataforma.Inventarios.Aplicacion.AplicarSolicitudRed>().AplicarAsync(EscenarioDeSesion.EmpresaId, receptora, sobre, ct),
                    EventosDeInventarios.TraspasoEnviado => await s.GetRequiredService<Plataforma.Inventarios.Aplicacion.AplicarTraspasoEntrante>().AplicarAsync(EscenarioDeSesion.EmpresaId, receptora, sobre, ct),
                    EventosDeInventarios.TraspasoRecibido => await s.GetRequiredService<Plataforma.Inventarios.Aplicacion.ReflejarRecepcion>().AplicarAsync(EscenarioDeSesion.EmpresaId, receptora, sobre, ct),
                    EventosDeInventarios.TraspasoCerrado => await s.GetRequiredService<Plataforma.Inventarios.Aplicacion.AplicarTraspasoCerrado>().AplicarAsync(EscenarioDeSesion.EmpresaId, receptora, sobre, ct),
                    _ => throw new InvalidOperationException("Tipo sin aplicador: " + tipo),
                };
                return Resultado.Correcto(r);
            },
            CancellationToken.None))).Valor;
        Assert.Equal(TipoDeAplicacion.Aplicado, resultado.Tipo);
    }

    /// <summary>Solicitud de S2 por 5, traspaso de S1 desde ella, autorizado y enviado, recibido por S2 en dos partes y cerrado por S1 con diferencia.</summary>
    private async Task<Marco> CicloCompletoAsync()
    {
        var m = await PrepararAsync();
        var solicitud = await m.E.DesdeLaSegundaAsync(
            HttpMethod.Post, RutaSolicitudes, m.Admin2, new { sucursalOrigenId = S1, almacenDestinoId = m.Almacen2, motivo = "El cliente espera la pieza", lineas = new[] { new { conceptoId = m.Producto, cantidad = 5m } } });
        Assert.Equal(HttpStatusCode.Created, solicitud.Estado);
        await EntregarUltimoAsync(m, EventosDeInventarios.SolicitudRedRegistrada, S2, S1);
        var alta = await m.E.PublicarAsync(Ruta, m.Admin1, new { almacenOrigenId = m.Almacen1, solicitudId = solicitud.Propiedad("id"), motivo = "Para la solicitud de S2" });
        Assert.Equal(HttpStatusCode.Created, alta.Estado);
        var id = alta.Propiedad("id")!;
        Assert.Equal(HttpStatusCode.OK, (await m.E.PublicarAsync($"{Ruta}/{id}/autorizar", m.Admin1, new { version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await m.E.PublicarAsync($"{Ruta}/{id}/enviar", m.Admin1, new { version = 2 })).Estado);
        await EntregarUltimoAsync(m, EventosDeInventarios.TraspasoEnviado, S1, S2);
        var entrante = await m.E.DesdeLaSegundaAsync(HttpMethod.Get, $"{RutaEntrantes}/{id}", m.Admin2);
        var linea = entrante.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.OK, (await m.E.DesdeLaSegundaAsync(
            HttpMethod.Post, $"{RutaEntrantes}/{id}/recibir", m.Admin2, new { lineas = new[] { new { lineaId = linea, cantidadRecibida = 3m, cantidadDanada = 0m } }, version = 1 })).Estado);
        await EntregarUltimoAsync(m, EventosDeInventarios.TraspasoRecibido, S2, S1);
        var parcial = await m.E.ObtenerAsync($"{Ruta}/{id}", m.Admin1);
        var cierre = await m.E.PublicarAsync($"{Ruta}/{id}/cerrar", m.Admin1, new { motivo = "Una no llegó", version = parcial.Cuerpo.GetProperty("version").GetInt32() });
        Assert.Equal(HttpStatusCode.OK, cierre.Estado);
        await EntregarUltimoAsync(m, EventosDeInventarios.TraspasoCerrado, S1, S2);
        return m;
    }

    private static readonly string[] TablasDeLaRed =
    [
        "inv_traspaso", "inv_traspaso_linea", "inv_solicitud_red", "inv_solicitud_red_linea", "inv_solicitud_red_recibida", "inv_traspaso_entrante", "inv_recepcion_red", "inv_recepcion_red_linea",
    ];

    [Fact(Timeout = 270_000)]
    public async Task IT_840_BR_CORE_002_cada_evento_de_la_red_lleva_solo_las_filas_de_la_sucursal_que_lo_publica()
    {
        var m = await CicloCompletoAsync();
        using var e = m.E;
        var sobres = await BandejaAsync(e);
        static string[] Tablas(SobreDeEvento s) => [.. JsonNode.Parse(s.Datos)!["filas"]!.AsObject().Select(p => p.Key).Order(StringComparer.Ordinal)];

        // Las dos copias del traspaso conviven en esta base (como en el central): la de S1 y la entrante de S2 con el mismo identificador.
        Assert.Equal(1, await e.ContarAsync("inv_traspaso", $"sucursal_id = UUID_TO_BIN('{S1}')"));
        Assert.Equal(1, await e.ContarAsync("inv_traspaso_entrante", $"sucursal_id = UUID_TO_BIN('{S2}')"));
        Assert.Equal(["inv_traspaso", "inv_traspaso_linea"], Tablas(sobres.Single(s => s.Tipo == "inv.traspaso.enviado")));
        Assert.Equal(["inv_traspaso", "inv_traspaso_linea"], Tablas(sobres.Single(s => s.Tipo == "inv.traspaso.cerrado")));
        Assert.Equal(["inv_solicitud_red", "inv_solicitud_red_linea"], Tablas(sobres.Single(s => s.Tipo == "inv.solicitud_red.registrada")));
        var recibido = sobres.Single(s => s.Tipo == "inv.traspaso.recibido");
        Assert.Equal(S2, recibido.SucursalId);
        Assert.Equal(["inv_recepcion_red", "inv_recepcion_red_linea"], Tablas(recibido));
        Assert.DoesNotContain("costo", recibido.Datos, StringComparison.OrdinalIgnoreCase);
    }

    [Fact(Timeout = 270_000)]
    public async Task IT_840_BR_CORE_002_el_central_deja_cada_copia_del_traspaso_y_de_la_solicitud_en_su_sucursal_con_los_ids_de_la_sucursal()
    {
        var m = await CicloCompletoAsync();
        using var e = m.E;
        var sobres = await BandejaAsync(e);
        var foto = await FotoDeLasFilasAsync(e, ["inv_traspaso", "inv_traspaso_linea", "inv_solicitud_red", "inv_solicitud_red_linea"]);
        await VaciarAsync(e);
        await AplicarTodoAsync(e, sobres);

        // Cada copia en su sucursal, y nada en la del otro lado.
        Assert.Equal(1, await e.ContarAsync("inv_traspaso"));
        Assert.Equal(1, await e.ContarAsync("inv_traspaso", $"sucursal_id = UUID_TO_BIN('{S1}')"));
        Assert.Equal(1, await e.ContarAsync("inv_traspaso_entrante"));
        Assert.Equal(1, await e.ContarAsync("inv_traspaso_entrante", $"sucursal_id = UUID_TO_BIN('{S2}')"));
        Assert.Equal(1, await e.ContarAsync("inv_solicitud_red", $"sucursal_id = UUID_TO_BIN('{S2}')"));
        Assert.Equal(1, await e.ContarAsync("inv_solicitud_red"));
        Assert.Equal(1, await e.ContarAsync("inv_solicitud_red_recibida"));
        Assert.Equal(1, await e.ContarAsync("inv_solicitud_red_recibida", $"sucursal_id = UUID_TO_BIN('{S1}')"));
        Assert.Equal(0, await e.ContarAsync("inv_traspaso_linea", $"sucursal_id <> UUID_TO_BIN('{S1}')"));
        Assert.Equal(0, await e.ContarAsync("inv_solicitud_red_linea", $"sucursal_id <> UUID_TO_BIN('{S2}')"));

        // Las filas de la sucursal emisora, idénticas en todas sus columnas, con los identificadores de las líneas de la solicitud (antes se generaban otros).
        AssertIguales(foto, await FotoDeLasFilasAsync(e, ["inv_traspaso", "inv_traspaso_linea", "inv_solicitud_red", "inv_solicitud_red_linea"]));
        Assert.Equal(S1.ToString(), (await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(sucursal_id) FROM inv_traspaso")));
    }

    [Fact(Timeout = 270_000)]
    public async Task IT_840_BR_CORE_002_el_envio_restaurado_trae_las_columnas_de_la_fila_justo_tras_aplicar_el_evento()
    {
        var m = await CicloCompletoAsync();
        using var e = m.E;
        var sobres = await BandejaAsync(e);
        var hasta = sobres.Where(s => s.Tipo.StartsWith("inv.almacen.", StringComparison.Ordinal) || s.Tipo is "inv.solicitud_red.registrada" or "inv.traspaso.solicitado" or "inv.traspaso.autorizado" or "inv.traspaso.enviado")
            .Select(s => s.Tipo == "inv.traspaso.enviado" ? Con(s, c => c["filas"]!["inv_traspaso"]![0]!["creado_en"] = "2020-01-02T03:04:05.000Z") : s).ToList();
        Assert.Contains(hasta, s => s.Tipo == "inv.traspaso.enviado");
        await VaciarAsync(e);

        // Solo hasta el envío: el cierre posterior reescribe la fila con la original y ocultaría una copia equivocada.
        await AplicarTodoAsync(e, hasta);
        Assert.Equal("2020-01-02T03:04:05.0000000", await e.ConsultarEscalarAsync<string>("SELECT DATE_FORMAT(creado_en, '%Y-%m-%dT%H:%i:%s.0000000') FROM inv_traspaso"));
        Assert.Equal(1, await e.ContarAsync("inv_traspaso", "estado = 'enviado'"));
        Assert.Equal(1, await e.ContarAsync("inv_traspaso_entrante", $"sucursal_id = UUID_TO_BIN('{S2}') AND estado = 'enviado'"));
    }

    private static async Task<(List<SobreDeEvento> Antes, SobreDeEvento Cierre)> HastaElCierreAsync(EscenarioDeSesion e)
    {
        var sobres = await BandejaAsync(e);
        var cierre = sobres.Single(x => x.Tipo == "inv.traspaso.cerrado" && JsonNode.Parse(x.Datos)!["almacenOrigenId"] is null);
        return ([.. sobres.Where(x => x.SucursalId != cierre.SucursalId || x.Secuencia < cierre.Secuencia)], cierre);
    }

    [Fact(Timeout = 270_000)]
    public async Task IT_840_BR_INV_001_el_cierre_en_red_que_llega_despues_de_una_recepcion_no_baja_cantidades_ni_version()
    {
        var m = await CicloCompletoAsync();
        using var e = m.E;
        var (antes, cierre) = await HastaElCierreAsync(e);
        await VaciarAsync(e);
        await AplicarTodoAsync(e, antes);

        // El central ya reflejó una recepción posterior a lo que el cierre publicó: más recibido, más dañado y una versión más alta.
        await e.EjecutarAsync("UPDATE inv_traspaso SET version = version + 20");
        await e.EjecutarAsync("UPDATE inv_traspaso_linea SET cantidad_recibida = 4, cantidad_danada = 1");
        var versionAntes = await e.ConsultarEscalarAsync<long>("SELECT version FROM inv_traspaso");
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, cierre)).Tipo);

        Assert.Equal(1, await e.ContarAsync("inv_traspaso", "estado = 'cerrado'"));
        Assert.Equal(4m, await e.ConsultarEscalarAsync<decimal>("SELECT cantidad_recibida FROM inv_traspaso_linea"));
        Assert.Equal(1m, await e.ConsultarEscalarAsync<decimal>("SELECT cantidad_danada FROM inv_traspaso_linea"));
        Assert.Equal(versionAntes, await e.ConsultarEscalarAsync<long>("SELECT version FROM inv_traspaso"));
    }

    [Fact(Timeout = 270_000)]
    public async Task IT_840_BR_CORE_002_la_linea_que_apunta_a_otro_traspaso_o_solicitud_no_se_usa()
    {
        var m = await CicloCompletoAsync();
        using var e = m.E;
        var (antes, cierre) = await HastaElCierreAsync(e);
        var sobres = await BandejaAsync(e);
        var solicitud = sobres.First(x => x.Tipo == "inv.solicitud_red.registrada");
        var ajeno = Guid.NewGuid().ToString();
        var cierreAjeno = Con(cierre, c => c["filas"]!["inv_traspaso_linea"]![0]!["traspaso_id"] = ajeno);
        var solicitudAjena = Con(solicitud, c => c["filas"]!["inv_solicitud_red_linea"]![0]!["solicitud_id"] = ajeno);

        // Aplicados de todos modos, usan la ruta anterior: ninguna línea queda colgando de un documento ajeno.
        await VaciarAsync(e);
        await AplicarTodoAsync(e, [.. antes.Select(x => x.Id == solicitud.Id ? solicitudAjena : x)]);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, cierreAjeno)).Tipo);
        Assert.Equal(0, await e.ContarAsync("inv_traspaso_linea", $"traspaso_id = UUID_TO_BIN('{ajeno}')"));
        Assert.Equal(0, await e.ContarAsync("inv_solicitud_red_linea", $"solicitud_id = UUID_TO_BIN('{ajeno}')"));
        Assert.Equal(1, await e.ContarAsync("inv_traspaso", "estado = 'cerrado'"));
    }

    [Fact(Timeout = 270_000)]
    public async Task IT_840_BR_CORE_002_la_fila_copiada_que_apunta_a_un_almacen_de_otra_sucursal_no_se_aplica()
    {
        var m = await CicloCompletoAsync();
        using var e = m.E;
        var (antes, cierre) = await HastaElCierreAsync(e);
        await VaciarAsync(e);
        await AplicarTodoAsync(e, antes);

        // El almacén de la sucursal 2 no es de la sucursal 1: copiar la fila tal cual la dejaría apuntando afuera.
        var cierreAjeno = Con(cierre, c => c["filas"]!["inv_traspaso"]![0]!["almacen_origen_id"] = m.Almacen2);
        var resultado = await AplicarAsync(e, cierreAjeno);
        Assert.Equal(TipoDeAplicacion.OtraEmpresa, resultado.Tipo);
    }
}
