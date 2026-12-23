using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Aplicacion;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Xunit;
using static Plataforma.Pruebas.Integracion.Inventarios.EscenarioExistenciaRed;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// IT-456, AC-INV-12 y AC-INV-13 (SPEC-INV-003 §5.1, §5.2, §6.2-6.4, §7 RP-INV-01 a 07, §8, §9; BR-INV-001, 002, 004, 006): traspaso de S1 a S2. S1 crea, autoriza sin apartar y envía con su costo
/// promedio; el arnés entrega el sobre a S2, que escribe su copia con el tránsito derivado. Los literales (folios, costos, cargas) son propios de la prueba. Datos ficticios.
/// </summary>
public sealed class TraspasosRedPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/inv/traspasos";
    private const string RutaEntrantes = "/api/v1/inv/traspasos-entrantes";
    private const string RutaSolicitudes = "/api/v1/inv/solicitudes-red";

    private sealed record Marco(EscenarioDeSesion E, string Admin1, string Admin2, string Almacen1, string Almacen2, string Producto);

    private async Task<Marco> PrepararAsync(decimal existencia = 10m, decimal costo = 12.5m)
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin1 = await e.AdminAsync();
        var admin2 = await e.UsuarioDeS2Async("admin2", true, [.. EscenarioInventarios.Todos, "inv.saldo.recalcular"]);
        await e.SerieAsync(admin1, "inv.traspaso");
        var almacen1 = await e.AlmacenAsync(admin1, "BODEGA");
        var almacen2 = await e.DesdeLaSegundaAsync(HttpMethod.Post, "/api/v1/inv/almacenes", admin2, new { clave = "MOSTRADOR", nombre = "Mostrador de S2", tipo = "vendible" });
        Assert.Equal(HttpStatusCode.Created, almacen2.Estado);
        var producto = await e.ProductoAsync(admin1, await e.UnidadAsync(admin1), "TRR-1");
        Assert.True((await e.EntradaAsync(admin1, producto, almacen1, existencia, costo)).EsCorrecto);
        return new Marco(e, admin1, admin2, almacen1, almacen2.Propiedad("id")!, producto);
    }

    private static object Directo(Marco m, decimal cantidad = 4m, object? sucursal = null, string? almacenDestino = null) => new
    {
        almacenOrigenId = m.Almacen1,
        sucursalDestinoId = sucursal ?? S2,
        almacenDestinoId = almacenDestino,
        motivo = "Reponer mostrador de la otra sucursal",
        lineas = new[] { new { conceptoId = m.Producto, cantidad } },
    };

    private static async Task<(string Id, JsonElement Linea)> AutorizadoAsync(Marco m, decimal cantidad = 4m)
    {
        var alta = await m.E.PublicarAsync(Ruta, m.Admin1, Directo(m, cantidad));
        Assert.Equal(HttpStatusCode.Created, alta.Estado);
        var id = alta.Propiedad("id")!;
        var autorizado = await m.E.PublicarAsync($"{Ruta}/{id}/autorizar", m.Admin1, new { version = 1 });
        Assert.Equal(HttpStatusCode.OK, autorizado.Estado);
        return (id, autorizado.Cuerpo.GetProperty("lineas")[0].Clone());
    }

    private static Task<RespuestaHttp> EnviarAsync(Marco m, string id, int version = 2) => m.E.PublicarAsync($"{Ruta}/{id}/enviar", m.Admin1, new { version });

    private static async Task<List<string>> EventosAsync(EscenarioDeSesion e, string tipo)
    {
        var textos = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand($"SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = '{tipo}' ORDER BY secuencia", conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            textos.Add(lector.GetString(0));
        }

        return textos;
    }

    private static SobreDeEvento SobreDeEnvio(string cuerpo, Guid? empresa = null, Guid? emisor = null) => Sobre(cuerpo, empresa, emisor ?? S1, EventosDeInventarios.TraspasoEnviado);

    private static async Task<ResultadoDeAplicacion> AplicarAsync(EscenarioDeSesion e, SobreDeEvento sobre, Guid receptora) =>
        (await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct => Resultado.Correcto(await s.GetRequiredService<AplicarTraspasoEntrante>().AplicarAsync(EscenarioDeSesion.EmpresaId, receptora, sobre, ct)), CancellationToken.None))).Valor;

    private static async Task<ResultadoDeAplicacion> AplicarSolicitudAsync(EscenarioDeSesion e, string cuerpo, string tipo, Guid emisor, Guid receptora) =>
        (await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct => Resultado.Correcto(await s.GetRequiredService<AplicarSolicitudRed>().AplicarAsync(EscenarioDeSesion.EmpresaId, receptora, Sobre(cuerpo, null, emisor, tipo), ct)), CancellationToken.None))).Valor;

    private static async Task<decimal> EnTransitoDeSaldosAsync(EscenarioDeSesion e) => await e.ConsultarEscalarAsync<decimal>("SELECT COALESCE(SUM(en_transito), 0) FROM inv_saldo");

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_13_y_12_14_autorizar_no_aparta_y_enviar_saca_una_vez_al_costo_promedio_con_el_evento_de_red_y_sin_transito_local()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var alta = await e.PublicarAsync(Ruta, m.Admin1, Directo(m));
        Assert.Equal(HttpStatusCode.Created, alta.Estado);
        Assert.Equal("TR-00001", alta.Propiedad("folio"));
        Assert.Equal("solicitado", alta.Propiedad("estado"));
        Assert.Equal(S2.ToString(), alta.Propiedad("sucursalDestinoId"));
        Assert.Equal(JsonValueKind.Null, alta.Cuerpo.GetProperty("almacenDestinoId").ValueKind);
        var id = alta.Propiedad("id")!;

        var autorizado = await e.PublicarAsync($"{Ruta}/{id}/autorizar", m.Admin1, new { version = 1 });
        Assert.Equal("autorizado", autorizado.Propiedad("estado"));
        Assert.Equal(10m, await e.ExistenciaAsync(m.Producto, m.Almacen1));
        Assert.Equal(0m, await e.ReservadoAsync(m.Producto, m.Almacen1));
        Assert.Equal(0, await e.ContarAsync("inv_reserva"));

        var envia = await EnviarAsync(m, id);
        Assert.Equal(HttpStatusCode.OK, envia.Estado);
        Assert.Equal("enviado", envia.Propiedad("estado"));
        Assert.Equal(6m, await e.ExistenciaAsync(m.Producto, m.Almacen1));
        Assert.Equal(0m, await EnTransitoDeSaldosAsync(e));
        // La única salida real es la del origen, una por línea y al costo promedio.
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'salida_traspaso' AND origen_tipo = 'inv.traspaso_linea' AND cantidad = 4 AND costo_unitario = 12.5"));
        Assert.Equal(0, await e.ContarAsync("inv_movimiento", "tipo = 'entrada_traspaso'"));

        var evento = Assert.Single(await EventosAsync(e, "inv.traspaso.enviado"));
        using var cuerpo = JsonDocument.Parse(evento);
        var c = cuerpo.RootElement;
        Assert.Equal(id, c.GetProperty("traspasoId").GetString());
        Assert.Equal("TR-00001", c.GetProperty("folio").GetString());
        Assert.Equal(S2.ToString(), c.GetProperty("sucursalDestinoId").GetString());
        Assert.Equal(JsonValueKind.Null, c.GetProperty("solicitudId").ValueKind);
        Assert.Equal("enviado", c.GetProperty("estado").GetString());
        Assert.Equal("Reponer mostrador de la otra sucursal", c.GetProperty("motivo").GetString());
        var linea = Assert.Single(c.GetProperty("lineas").EnumerateArray());
        Assert.Equal(m.Producto, linea.GetProperty("conceptoId").GetString());
        Assert.Equal(4m, linea.GetProperty("cantidadSolicitada").GetDecimal());
        Assert.Equal(4m, linea.GetProperty("cantidadEnviada").GetDecimal());
        Assert.Equal(12.5m, linea.GetProperty("costoEnvio").GetDecimal());
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'inv_traspaso' AND accion = 'enviar'"));

        // AC-INV-12.24 (RP-INV-03): un costo promedio nuevo en S1 no cambia lo ya enviado.
        Assert.True((await e.EntradaAsync(m.Admin1, m.Producto, m.Almacen1, 6m, 20m)).EsCorrecto);
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'salida_traspaso' AND costo_unitario = 12.5"));
        Assert.Equal(12.5m, await e.ConsultarEscalarAsync<decimal>("SELECT costo_envio FROM inv_traspaso_linea"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_15_a_12_17_el_destino_aplica_una_sola_vez_con_el_transito_derivado_fuera_del_disponible_y_el_recalculo_no_lo_pierde()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, _) = await AutorizadoAsync(m);
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(m, id)).Estado);
        var sobre = SobreDeEnvio(Assert.Single(await EventosAsync(e, "inv.traspaso.enviado")));

        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, sobre, S2)).Tipo);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, sobre, S2)).Tipo);
        Assert.Equal(1, await e.ContarAsync("inv_traspaso_entrante"));
        Assert.Equal(1, await e.ContarAsync("inv_traspaso_entrante_linea"));

        var lista = await e.DesdeLaSegundaAsync(HttpMethod.Get, RutaEntrantes, m.Admin2);
        Assert.Equal(HttpStatusCode.OK, lista.Estado);
        var entrante = Assert.Single(lista.Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Equal(id, entrante.GetProperty("id").GetString());
        Assert.Equal("TR-00001", entrante.GetProperty("folio").GetString());
        Assert.Equal(S1.ToString(), entrante.GetProperty("sucursalOrigenId").GetString());
        Assert.Equal("enviado", entrante.GetProperty("estado").GetString());
        var linea = Assert.Single(entrante.GetProperty("lineas").EnumerateArray());
        Assert.Equal(4m, linea.GetProperty("cantidadEnviada").GetDecimal());
        Assert.Equal(0m, linea.GetProperty("cantidadRecibida").GetDecimal());
        Assert.Equal(4m, linea.GetProperty("enTransito").GetDecimal());
        Assert.Equal(12.5m, linea.GetProperty("costoEnvio").GetDecimal());
        Assert.Equal(1, (await e.DesdeLaSegundaAsync(HttpMethod.Get, RutaEntrantes + "?estado=enviado", m.Admin2)).Cuerpo.GetProperty("datos").GetArrayLength());
        Assert.Equal(0, (await e.DesdeLaSegundaAsync(HttpMethod.Get, RutaEntrantes + "?estado=recibido", m.Admin2)).Cuerpo.GetProperty("datos").GetArrayLength());

        // RP-INV-06 y D-T06: el tránsito no es disponible y no se suma al saldo (BR-INV-002): ni saldo ni movimiento nuevos en S2.
        Assert.Equal(0m, await EnTransitoDeSaldosAsync(e));
        Assert.Equal(0, await e.ContarAsync("inv_saldo", $"sucursal_id = UUID_TO_BIN('{S2}')"));
        Assert.Equal(0, await e.ContarAsync("inv_movimiento", $"sucursal_id = UUID_TO_BIN('{S2}')"));

        // El recálculo y la verificación de S2 no lo tocan ni dan diferencias.
        var verificacion = await e.DesdeLaSegundaAsync(HttpMethod.Post, "/api/v1/inv/verificaciones", m.Admin2, new { });
        Assert.Equal(HttpStatusCode.Created, verificacion.Estado);
        Assert.Equal(0, verificacion.Cuerpo.GetProperty("verificacion").GetProperty("diferencias").GetInt32());
        // S2 no tiene fila de saldo del par: el recálculo no tiene nada que corregir (404) y el tránsito derivado no depende de él.
        Assert.Equal(HttpStatusCode.NotFound, (await e.DesdeLaSegundaAsync(
            HttpMethod.Post, "/api/v1/inv/verificaciones/recalcular", m.Admin2, new { motivo = "Revisión tras recibir el aviso", lineas = new[] { new { conceptoId = m.Producto, almacenId = m.Almacen2 } } })).Estado);
        Assert.Equal(0m, await EnTransitoDeSaldosAsync(e));
        var detalle = await e.DesdeLaSegundaAsync(HttpMethod.Get, $"{RutaEntrantes}/{id}", m.Admin2);
        Assert.Equal(4m, detalle.Cuerpo.GetProperty("lineas")[0].GetProperty("enTransito").GetDecimal());

        // Sin cat.costo.consultar el costo de envío no sale (RP-INV-07).
        var sinCosto = await e.UsuarioDeS2Async("recibe2", false, PermisosDeInventarios.TraspasoRecibir);
        var vista = await e.DesdeLaSegundaAsync(HttpMethod.Get, $"{RutaEntrantes}/{id}", sinCosto);
        Assert.Equal(HttpStatusCode.OK, vista.Estado);
        Assert.False(vista.Cuerpo.GetProperty("lineas")[0].TryGetProperty("costoEnvio", out var costo) && costo.ValueKind != JsonValueKind.Null);
        Assert.DoesNotContain("12.5", vista.Texto, StringComparison.Ordinal);
        var sinPermiso = await e.UsuarioDeS2Async("sinperm2", false, PermisosDeInventarios.ExistenciaConsultar);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.DesdeLaSegundaAsync(HttpMethod.Get, RutaEntrantes, sinPermiso)).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_18_enviar_mas_que_el_disponible_es_422_aun_con_el_negativo_permitido_y_sin_movimiento_ni_evento()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        await e.NegativoPermitidoAsync(m.Admin1, true);
        var alta = await e.PublicarAsync(Ruta, m.Admin1, Directo(m, 11m));
        var id = alta.Propiedad("id")!;
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"{Ruta}/{id}/autorizar", m.Admin1, new { version = 1 })).Estado);
        var antes = await e.ContarAsync("inv_movimiento");

        var envia = await EnviarAsync(m, id);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, envia.Estado);
        Assert.Equal("inv.traspaso.cantidad_mayor_disponible", envia.Codigo);
        Assert.Equal(antes, await e.ContarAsync("inv_movimiento"));
        Assert.Empty(await EventosAsync(e, "inv.traspaso.enviado"));
        Assert.Equal(10m, await e.ExistenciaAsync(m.Producto, m.Almacen1));
        Assert.Equal("autorizado", (await e.ObtenerAsync($"{Ruta}/{id}", m.Admin1)).Propiedad("estado"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_19_envio_y_venta_en_carrera_sobre_el_mismo_disponible_una_gana_y_la_otra_es_422_sin_existencia_negativa()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, _) = await AutorizadoAsync(m, 6m);

        var envio = Task.Run(() => EnviarAsync(m, id));
        var venta = Task.Run(() => e.SalidaAsync(m.Admin1, m.Producto, m.Almacen1, 6m));
        await Task.WhenAll(envio, venta);

        var ganoElEnvio = (await envio).Estado == HttpStatusCode.OK;
        var ganoLaVenta = (await venta).EsCorrecto;
        Assert.True(ganoElEnvio ^ ganoLaVenta, "Exactamente una de las dos debe ganar.");
        if (ganoElEnvio)
        {
            Assert.Equal("BR-INV-006", (await venta).Error?.Codigo);
        }
        else
        {
            Assert.Equal("inv.traspaso.cantidad_mayor_disponible", (await envio).Codigo);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await envio).Estado);
        }

        Assert.Equal(4m, await e.ExistenciaAsync(m.Producto, m.Almacen1));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 270_000)]
    public async Task AC_INV_12_20_dos_envios_del_mismo_traspaso_en_carrera_uno_gana_y_el_otro_es_409_con_una_sola_salida()
    {
        var m = await PrepararAsync(50m);
        using var e = m.E;

        // Cinco rondas con traspasos nuevos; ambos envíos esperan en una barrera para llegar juntos.
        for (var ronda = 1; ronda <= 5; ronda++)
        {
            var (id, _) = await AutorizadoAsync(m);
            var salto = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var listos = 0;
            async Task<RespuestaHttp> SincronizadoAsync()
            {
                if (Interlocked.Increment(ref listos) == 2)
                {
                    salto.SetResult();
                }

                await salto.Task;
                return await EnviarAsync(m, id);
            }

            var r = await Task.WhenAll(Task.Run(SincronizadoAsync), Task.Run(SincronizadoAsync));
            Assert.Single(r, x => x.Estado == HttpStatusCode.OK);
            var perdedor = Assert.Single(r, x => x.Estado == HttpStatusCode.Conflict);
            Assert.Contains(perdedor.Codigo, new[] { "inv.traspaso.transicion_invalida", "core.version_obsoleta" });
            Assert.Equal(ronda, await e.ContarAsync("inv_movimiento", "tipo = 'salida_traspaso'"));
            Assert.Equal(50m - (4m * ronda), await e.ExistenciaAsync(m.Producto, m.Almacen1));
            Assert.Equal(ronda, (await EventosAsync(e, "inv.traspaso.enviado")).Count);

            // Enviado, un segundo intento con la versión vigente es una transición inválida.
            var otra = await EnviarAsync(m, id, 3);
            Assert.Equal("inv.traspaso.transicion_invalida", otra.Codigo);
            Assert.Equal(ronda, await e.ContarAsync("inv_movimiento", "tipo = 'salida_traspaso'"));
        }

        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_15_colision_de_id_entre_origenes_distintos_es_error_y_no_se_pierde_en_silencio_y_el_repetido_legitimo_es_idempotente()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, _) = await AutorizadoAsync(m);
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(m, id)).Estado);
        var cuerpo = Assert.Single(await EventosAsync(e, "inv.traspaso.enviado"));
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, SobreDeEnvio(cuerpo), S2)).Tipo);

        // Mismo id desde otro origen (literal propio): no es un repetido, es una colisión.
        var otroOrigen = Guid.Parse("0f0f0f0f-0000-4000-8000-00000000abcd");
        var colision = await AplicarAsync(e, SobreDeEnvio(cuerpo, null, otroOrigen), S2);
        Assert.Equal(TipoDeAplicacion.Error, colision.Tipo);
        Assert.Contains("colisión de id", colision.Detalle);
        Assert.Equal(1, await e.ContarAsync("inv_traspaso_entrante"));
        Assert.Equal(S1.ToString(), (await e.DesdeLaSegundaAsync(HttpMethod.Get, $"{RutaEntrantes}/{id}", m.Admin2)).Cuerpo.GetProperty("sucursalOrigenId").GetString());

        // El repetido legítimo (mismo id, origen y folio) sigue siendo Aplicado sin escribir.
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, SobreDeEnvio(cuerpo), S2)).Tipo);
        Assert.Equal(1, await e.ContarAsync("inv_traspaso_entrante"));
    }

    private static async Task<(string Id, string Evento)> SolicitudEnS1Async(Marco m, decimal cantidad = 4m)
    {
        var r = await m.E.DesdeLaSegundaAsync(
            HttpMethod.Post, RutaSolicitudes, m.Admin2, new { sucursalOrigenId = S1, almacenDestinoId = m.Almacen2, motivo = "El cliente espera", lineas = new[] { new { conceptoId = m.Producto, cantidad } } });
        Assert.Equal(HttpStatusCode.Created, r.Estado);
        var evento = (await EventosAsync(m.E, "inv.solicitud_red.registrada")).Last();
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarSolicitudAsync(m.E, evento, EventosDeInventarios.SolicitudRedRegistrada, S2, S1)).Tipo);
        return (r.Propiedad("id")!, evento);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_21_desde_una_solicitud_copia_sus_lineas_la_marca_atendida_una_sola_vez_y_el_destino_la_refleja_al_aplicar_el_envio()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (solicitud, _) = await SolicitudEnS1Async(m);

        var alta = await e.PublicarAsync(Ruta, m.Admin1, new { almacenOrigenId = m.Almacen1, solicitudId = solicitud });
        Assert.Equal(HttpStatusCode.Created, alta.Estado);
        Assert.Equal(solicitud, alta.Propiedad("solicitudId"));
        Assert.Equal(S2.ToString(), alta.Propiedad("sucursalDestinoId"));
        var linea = Assert.Single(alta.Cuerpo.GetProperty("lineas").EnumerateArray());
        Assert.Equal(m.Producto, linea.GetProperty("conceptoId").GetString());
        Assert.Equal(4m, linea.GetProperty("cantidadSolicitada").GetDecimal());
        var id = alta.Propiedad("id")!;
        var copia = Assert.Single((await e.ObtenerAsync(RutaSolicitudes + "?direccion=recibidas", m.Admin1)).Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Equal("atendida", copia.GetProperty("estado").GetString());
        Assert.Equal(id, await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(traspaso_id) FROM inv_solicitud_red_recibida"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'inv_solicitud_red_recibida' AND accion = 'atender'"));

        // La misma solicitud no da dos traspasos, ni con otra sucursal indicada ni con líneas propias.
        var otra = await e.PublicarAsync(Ruta, m.Admin1, new { almacenOrigenId = m.Almacen1, solicitudId = solicitud });
        Assert.Equal(HttpStatusCode.Conflict, otra.Estado);
        Assert.Equal("inv.traspaso.transicion_invalida", otra.Codigo);
        var conLineas = await e.PublicarAsync(Ruta, m.Admin1, new { almacenOrigenId = m.Almacen1, solicitudId = solicitud, lineas = new[] { new { conceptoId = m.Producto, cantidad = 1m } } });
        Assert.Equal("core.datos_invalidos", conLineas.Codigo);
        Assert.Equal(1, await e.ContarAsync("inv_traspaso"));

        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"{Ruta}/{id}/autorizar", m.Admin1, new { version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(m, id)).Estado);
        var evento = Assert.Single(await EventosAsync(e, "inv.traspaso.enviado"));
        Assert.Equal(solicitud, JsonDocument.Parse(evento).RootElement.GetProperty("solicitudId").GetString());
        Assert.Equal("solicitada", (await e.DesdeLaSegundaAsync(HttpMethod.Get, RutaSolicitudes + "?direccion=enviadas", m.Admin2)).Cuerpo.GetProperty("datos")[0].GetProperty("estado").GetString());

        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, SobreDeEnvio(evento), S2)).Tipo);
        var original = (await e.DesdeLaSegundaAsync(HttpMethod.Get, RutaSolicitudes + "?direccion=enviadas", m.Admin2)).Cuerpo.GetProperty("datos")[0];
        Assert.Equal("atendida", original.GetProperty("estado").GetString());
        var entrante = (await e.DesdeLaSegundaAsync(HttpMethod.Get, $"{RutaEntrantes}/{id}", m.Admin2)).Cuerpo;
        Assert.Equal(m.Almacen2, entrante.GetProperty("almacenDestinoId").GetString());
        Assert.Equal(solicitud, entrante.GetProperty("solicitudId").GetString());
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_22_una_solicitud_cancelada_rechazada_o_en_cruce_no_da_traspaso_ni_folio_ni_evento()
    {
        var m = await PrepararAsync();
        using var e = m.E;

        // Cancelada por S2 y el evento ya aplicado en S1.
        var (cancelada, _) = await SolicitudEnS1Async(m);
        Assert.Equal(HttpStatusCode.OK, (await e.DesdeLaSegundaAsync(HttpMethod.Post, $"{RutaSolicitudes}/{cancelada}/cancelar", m.Admin2, new { motivo = "Ya no lo necesita", version = 1 })).Estado);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarSolicitudAsync(e, (await EventosAsync(e, "inv.solicitud_red.cancelada")).Last(), EventosDeInventarios.SolicitudRedCancelada, S2, S1)).Tipo);
        await AssertSinTraspasoAsync(m, cancelada);

        // Rechazada por S1.
        var (rechazada, _) = await SolicitudEnS1Async(m);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"{RutaSolicitudes}/{rechazada}/rechazar", m.Admin1, new { motivo = "Sin existencia para surtir", version = 1 })).Estado);
        await AssertSinTraspasoAsync(m, rechazada);

        // Cruce: S2 cancela y S1 rechaza antes de recibir el evento del otro; la copia de S1 queda rechazada y manda.
        var (cruce, _) = await SolicitudEnS1Async(m);
        Assert.Equal(HttpStatusCode.OK, (await e.DesdeLaSegundaAsync(HttpMethod.Post, $"{RutaSolicitudes}/{cruce}/cancelar", m.Admin2, new { motivo = "Ya no lo necesita", version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"{RutaSolicitudes}/{cruce}/rechazar", m.Admin1, new { motivo = "Sin existencia para surtir", version = 1 })).Estado);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarSolicitudAsync(e, (await EventosAsync(e, "inv.solicitud_red.cancelada")).Last(), EventosDeInventarios.SolicitudRedCancelada, S2, S1)).Tipo);
        await AssertSinTraspasoAsync(m, cruce);

        // El primer traspaso que sí se crea lleva el primer folio: ningún intento anterior lo consumió.
        var (buena, _) = await SolicitudEnS1Async(m);
        Assert.Equal("TR-00001", (await e.PublicarAsync(Ruta, m.Admin1, new { almacenOrigenId = m.Almacen1, solicitudId = buena })).Propiedad("folio"));

        // Dos traspasos a la vez desde la misma solicitud: uno gana.
        var (carrera, _) = await SolicitudEnS1Async(m);
        var r = await Task.WhenAll(
            Task.Run(() => e.PublicarAsync(Ruta, m.Admin1, new { almacenOrigenId = m.Almacen1, solicitudId = carrera })),
            Task.Run(() => e.PublicarAsync(Ruta, m.Admin1, new { almacenOrigenId = m.Almacen1, solicitudId = carrera })));
        Assert.Single(r, x => x.Estado == HttpStatusCode.Created);
        Assert.Equal("inv.traspaso.transicion_invalida", Assert.Single(r, x => x.Estado == HttpStatusCode.Conflict).Codigo);
        Assert.Equal(2, await e.ContarAsync("inv_traspaso"));
    }

    private static async Task AssertSinTraspasoAsync(Marco m, string solicitud)
    {
        var antes = await m.E.ContarAsync("inv_traspaso");
        var eventos = (await EventosAsync(m.E, "inv.traspaso.solicitado")).Count;
        var r = await m.E.PublicarAsync(Ruta, m.Admin1, new { almacenOrigenId = m.Almacen1, solicitudId = solicitud });
        Assert.Equal(HttpStatusCode.Conflict, r.Estado);
        Assert.Equal("inv.traspaso.transicion_invalida", r.Codigo);
        Assert.Equal(antes, await m.E.ContarAsync("inv_traspaso"));
        Assert.Equal(eventos, (await EventosAsync(m.E, "inv.traspaso.solicitado")).Count);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_23_la_sucursal_destino_debe_ser_otra_activa_de_la_empresa_y_no_va_con_almacen_destino()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var suspendida = Guid.Parse("00000000-0000-7000-8000-00000000f0b1");
        await e.EjecutarAsync(
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, estado, creado_en) VALUES (UUID_TO_BIN('{suspendida}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'S4', 'Suspendida', 'suspendida', UTC_TIMESTAMP(3))");

        foreach (var destino in new[] { S1, EscenarioDeSesion.SucursalDeOtraEmpresaId, suspendida, Guid.NewGuid() })
        {
            var r = await e.PublicarAsync(Ruta, m.Admin1, Directo(m, sucursal: destino));
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
            Assert.Equal("inv.traspaso.sucursal_no_valida", r.Codigo);
        }

        var ambos = await e.PublicarAsync(Ruta, m.Admin1, Directo(m, almacenDestino: m.Almacen1));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, ambos.Estado);
        Assert.Equal("core.datos_invalidos", ambos.Codigo);
        Assert.Equal(0, await e.ContarAsync("inv_traspaso"));
        Assert.Empty(await EventosAsync(e, "inv.traspaso.solicitado"));

        // Sin ninguno de los dos destinos, sigue siendo obligatorio el almacén (traspaso entre almacenes).
        var ninguno = await e.PublicarAsync(Ruta, m.Admin1, new { almacenOrigenId = m.Almacen1, lineas = new[] { new { conceptoId = m.Producto, cantidad = 1m } } });
        Assert.Equal("core.datos_invalidos", ninguno.Codigo);
        // Campos de alcance en el cuerpo: se ignoran, manda la sesión.
        var conAlcance = await e.PublicarAsync(Ruta, m.Admin1, new { almacenOrigenId = m.Almacen1, sucursalDestinoId = S2, sucursalId = S2, empresaId = EscenarioDeSesion.OtraEmpresaId, lineas = new[] { new { conceptoId = m.Producto, cantidad = 1m } } });
        Assert.Equal(HttpStatusCode.Created, conAlcance.Estado);
        Assert.Equal(1, await e.ContarAsync("inv_traspaso", $"sucursal_id = UUID_TO_BIN('{S1}') AND empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_25_aislamiento_y_aplicar_valida_el_sobre_sin_escribir_documentos_ajenos()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, _) = await AutorizadoAsync(m);
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(m, id)).Estado);
        var evento = Assert.Single(await EventosAsync(e, "inv.traspaso.enviado"));

        // Otra sucursal no ve ni toca el traspaso de S1; S1 no ve el entrante que sería de S2.
        Assert.Equal(HttpStatusCode.NotFound, (await e.DesdeLaSegundaAsync(HttpMethod.Get, $"{Ruta}/{id}", m.Admin2)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.DesdeLaSegundaAsync(HttpMethod.Post, $"{Ruta}/{id}/enviar", m.Admin2, new { version = 3 })).Estado);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, SobreDeEnvio(evento), S2)).Tipo);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"{RutaEntrantes}/{id}", m.Admin1)).Estado);
        Assert.Empty((await e.ObtenerAsync(RutaEntrantes, m.Admin1)).Cuerpo.GetProperty("datos").EnumerateArray());

        // Sobre de otra empresa, versión distinta, cuerpo roto, destino que no es esta sucursal.
        Assert.Equal(TipoDeAplicacion.OtraEmpresa, (await AplicarAsync(e, SobreDeEnvio(evento, EscenarioDeSesion.OtraEmpresaId), S2)).Tipo);
        Assert.Equal(TipoDeAplicacion.Error, (await AplicarAsync(e, Sobre(evento, null, S1, EventosDeInventarios.TraspasoEnviado, 2), S2)).Tipo);
        Assert.Equal(TipoDeAplicacion.Error, (await AplicarAsync(e, SobreDeEnvio("{ no es json"), S2)).Tipo);
        Assert.Equal(TipoDeAplicacion.Error, (await AplicarAsync(e, SobreDeEnvio(evento), Guid.NewGuid())).Tipo);
        // El mismo sobre en la propia sucursal que lo publicó no escribe nada.
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, SobreDeEnvio(evento), S1)).Tipo);
        Assert.Equal(1, await e.ContarAsync("inv_traspaso_entrante"));
        Assert.Equal(0, await e.ContarAsync("inv_traspaso_entrante", $"sucursal_id = UUID_TO_BIN('{S1}')"));

        // Un concepto que la sucursal no conoce espera (Falta) y no escribe nada.
        var desconocido = evento.Replace(m.Producto, Guid.NewGuid().ToString(), StringComparison.Ordinal).Replace(id, Guid.NewGuid().ToString(), StringComparison.Ordinal);
        Assert.Equal(TipoDeAplicacion.Falta, (await AplicarAsync(e, SobreDeEnvio(desconocido), S2)).Tipo);
        Assert.Equal(1, await e.ContarAsync("inv_traspaso_entrante"));
    }

    [Fact(Timeout = 240_000)]
    public async Task El_envio_entre_almacenes_no_es_de_red_y_el_origen_no_recibe_un_traspaso_a_otra_sucursal()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var otro = await e.AlmacenAsync(m.Admin1, "MOSTRADOR");
        var local = await e.PublicarAsync(Ruta, m.Admin1, new { almacenOrigenId = m.Almacen1, almacenDestinoId = otro, lineas = new[] { new { conceptoId = m.Producto, cantidad = 2m } } });
        Assert.Equal(HttpStatusCode.Created, local.Estado);
        var idLocal = local.Propiedad("id")!;
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"{Ruta}/{idLocal}/autorizar", m.Admin1, new { version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(m, idLocal)).Estado);
        Assert.Equal(2m, await e.ConsultarEscalarAsync<decimal>($"SELECT en_transito FROM inv_saldo WHERE almacen_id = UUID_TO_BIN('{otro}')"));
        var eventoLocal = (await EventosAsync(e, "inv.traspaso.enviado")).Single();
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, SobreDeEnvio(eventoLocal), S2)).Tipo);
        Assert.Equal(0, await e.ContarAsync("inv_traspaso_entrante"));

        var (id, _) = await AutorizadoAsync(m);
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(m, id)).Estado);
        var linea = (await e.ObtenerAsync($"{Ruta}/{id}", m.Admin1)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString();
        var recibe = await e.PublicarAsync($"{Ruta}/{id}/recibir", m.Admin1, new { lineas = new[] { new { lineaId = linea, cantidadRecibida = 1m, cantidadDanada = 0m } }, version = 3 });
        Assert.Equal("inv.traspaso.transicion_invalida", recibe.Codigo);
        // Desde IN5 el origen sí cierra: un enviado sin recibir es una diferencia total y pide motivo (lo demás, en CierreRedPruebas).
        var cierra = await e.PublicarAsync($"{Ruta}/{id}/cerrar", m.Admin1, new { version = 3 });
        Assert.Equal("inv.traspaso.motivo_requerido", cierra.Codigo);
        Assert.Equal(0, await e.ContarAsync("inv_movimiento", "tipo = 'entrada_traspaso'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task La_lista_separa_los_traspasos_entre_almacenes_de_los_que_van_a_otra_sucursal_y_el_total_cuenta_lo_mismo()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var otro = await e.AlmacenAsync(m.Admin1, "MOSTRADOR");
        var local = await e.PublicarAsync(Ruta, m.Admin1, new { almacenOrigenId = m.Almacen1, almacenDestinoId = otro, lineas = new[] { new { conceptoId = m.Producto, cantidad = 1m } } });
        Assert.Equal(HttpStatusCode.Created, local.Estado);
        var (aOtra, _) = await AutorizadoAsync(m);

        var todos = (await e.ObtenerAsync(Ruta, m.Admin1)).Cuerpo;
        Assert.Equal(2, todos.GetProperty("total").GetInt32());

        var deRed = (await e.ObtenerAsync($"{Ruta}?destino=sucursal", m.Admin1)).Cuerpo;
        Assert.Equal(1, deRed.GetProperty("total").GetInt32());
        Assert.Equal(aOtra, deRed.GetProperty("datos")[0].GetProperty("id").GetString());
        Assert.Equal(S2.ToString(), deRed.GetProperty("datos")[0].GetProperty("sucursalDestinoId").GetString());

        var internos = (await e.ObtenerAsync($"{Ruta}?destino=almacen", m.Admin1)).Cuerpo;
        Assert.Equal(1, internos.GetProperty("total").GetInt32());
        Assert.Equal(local.Propiedad("id"), internos.GetProperty("datos")[0].GetProperty("id").GetString());

        // Con el estado también: el autorizado a otra sucursal no aparece entre los internos.
        Assert.Equal(0, (await e.ObtenerAsync($"{Ruta}?destino=almacen&estado=autorizado", m.Admin1)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, (await e.ObtenerAsync($"{Ruta}?destino=sucursal&estado=autorizado", m.Admin1)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal("core.datos_invalidos", (await e.ObtenerAsync($"{Ruta}?destino=otra", m.Admin1)).Codigo);
    }
}
