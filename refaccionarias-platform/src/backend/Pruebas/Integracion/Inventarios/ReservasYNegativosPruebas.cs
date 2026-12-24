using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>Reservas (BR-INV-004, BR-INV-010, BR-INV-012) y existencia negativa controlada (BR-INV-006, DEC-044): lo que se reserva no está disponible, una salida sin disponible pide autorización solo si el parámetro está encendido.</summary>
public sealed class ReservasYNegativosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);

    private static async Task<(string Admin, string Almacen, string Producto)> BaseAsync(EscenarioDeSesion e, decimal existencia = 10m)
    {
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin);
        var producto = await e.ProductoAsync(admin, await e.UnidadAsync(admin), "RES-1");
        if (existencia > 0)
        {
            Assert.True((await e.EntradaAsync(admin, producto, almacen, existencia, 10m)).EsCorrecto);
        }

        return (admin, almacen, producto);
    }

    private static Task<Plataforma.Compartido.Resultado<ResultadoReserva>> ReservarAsync(EscenarioDeSesion e, string token, OrigenDocumento origen, string producto, string almacen, decimal cantidad, bool parcial = false, DateTimeOffset? vigencia = null) =>
        e.ComoAsync(token, s => s.GetRequiredService<IReservas>().ReservarAsync(origen, Guid.Parse(producto), Guid.Parse(almacen), cantidad, vigencia, parcial, CancellationToken.None));

    [Fact(Timeout = 120_000)]
    public async Task BR_INV_004_una_reserva_no_es_una_salida_y_lo_reservado_no_cuenta_como_disponible()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, producto) = await BaseAsync(e);
        var origen = new OrigenDocumento("ven.cotizacion_linea", Guid.NewGuid(), Guid.NewGuid());

        var r = await ReservarAsync(e, admin, origen, producto, almacen, 4m);

        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
        Assert.Equal(4m, r.Valor.CantidadReservada);
        Assert.Equal(10m, await e.ExistenciaAsync(producto, almacen));
        Assert.Equal(4m, await e.ReservadoAsync(producto, almacen));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento"));
        var consulta = await e.ComoAsync(admin, s => s.GetRequiredService<IExistencias>().ConsultarAsync(Guid.Parse(producto), Guid.Parse(almacen), CancellationToken.None));
        Assert.Equal(6m, consulta.Valor.Disponible);

        // Una salida de 7 con 10 en existencia y 4 reservados no cabe en el disponible (6).
        var salida = await e.SalidaAsync(admin, producto, almacen, 7m);
        Assert.Equal("BR-INV-006", salida.Error!.Codigo);
        Assert.Equal(6m, Convert.ToDecimal(salida.Error.Datos!["disponible"], System.Globalization.CultureInfo.InvariantCulture));

        // Reservar más que el disponible sin admitir parcial: BR-INV-004 y no reserva nada.
        var otra = new OrigenDocumento("ven.cotizacion_linea", Guid.NewGuid(), Guid.NewGuid());
        var excede = await ReservarAsync(e, admin, otra, producto, almacen, 7m);
        Assert.Equal("BR-INV-004", excede.Error!.Codigo);
        Assert.Equal(4m, await e.ReservadoAsync(producto, almacen));

        // Con parcial reserva lo disponible y dice lo que no alcanzó.
        var parcial = await ReservarAsync(e, admin, otra, producto, almacen, 7m, parcial: true);
        Assert.Equal(6m, parcial.Valor.CantidadReservada);
        Assert.Equal(1m, parcial.Valor.CantidadNoReservada);
        Assert.Equal(10m, await e.ReservadoAsync(producto, almacen));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 120_000)]
    public async Task SYN_002_7_3_cambiar_solo_la_vigencia_de_una_reserva_activa_publica_creada_con_version_nueva_y_repetir_lo_mismo_no_publica()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, producto) = await BaseAsync(e);
        var origen = new OrigenDocumento("ven.cotizacion_linea", Guid.NewGuid(), Guid.NewGuid());
        var dosDias = e.Reloj.Ahora.AddDays(2);
        Task<long> CreadasAsync() => e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.reserva.creada'");
        Task<int> VersionAsync() => e.ConsultarEscalarAsync<int>("SELECT version FROM inv_reserva");

        Assert.True((await ReservarAsync(e, admin, origen, producto, almacen, 3.4375m, vigencia: dosDias)).EsCorrecto);
        Assert.Equal(1, await CreadasAsync());
        var version = await VersionAsync();

        // Misma cantidad y misma vigencia: no cambia nada y no publica.
        Assert.True((await ReservarAsync(e, admin, origen, producto, almacen, 3.4375m, vigencia: dosDias)).EsCorrecto);
        Assert.Equal(1, await CreadasAsync());
        Assert.Equal(version, await VersionAsync());

        // Misma cantidad, otra vigencia: publica con la versión nueva.
        Assert.True((await ReservarAsync(e, admin, origen, producto, almacen, 3.4375m, vigencia: dosDias.AddDays(3))).EsCorrecto);
        Assert.Equal(2, await CreadasAsync());
        Assert.True(await VersionAsync() > version);
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", $"tipo = 'inv.reserva.creada' AND JSON_EXTRACT(cuerpo, '$.version') = {await VersionAsync()}"));
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_INV_004_muchas_reservas_a_la_vez_sobre_la_ultima_pieza_solo_una_pasa_y_una_salida_en_paralelo_no_la_rebasa()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, producto) = await BaseAsync(e, 1m);

        // Reservar solo toma el saldo: si el saldo no se bloquea, todas leen disponible 1 y escriben lo suyo.
        var reservas = await Task.WhenAll(Enumerable.Range(0, 30).Select(_ =>
            ReservarAsync(e, admin, new OrigenDocumento("ven.pedido_linea", Guid.NewGuid(), Guid.NewGuid()), producto, almacen, 1m)));

        Assert.Equal(1, reservas.Count(r => r.EsCorrecto));
        Assert.All(reservas.Where(r => !r.EsCorrecto), r => Assert.Equal("BR-INV-004", r.Error!.Codigo));
        Assert.Equal(1m, await e.ReservadoAsync(producto, almacen));
        Assert.Equal(1, await e.ContarAsync("inv_reserva", "estado = 'activa'"));

        // Reservas y salidas a la vez sobre las mismas piezas: nunca se reserva ni se sale más de lo que hay.
        var otro = await e.ProductoAsync(admin, await e.UnidadAsync(admin, "KG"), "RES-9");
        Assert.True((await e.EntradaAsync(admin, otro, almacen, 5m, 4m)).EsCorrecto);
        var mezcla = await Task.WhenAll(Enumerable.Range(0, 24).Select(i => i % 2 == 0
            ? ReservarAsync(e, admin, new OrigenDocumento("ven.pedido_linea", Guid.NewGuid(), Guid.NewGuid()), otro, almacen, 1m).ContinueWith(t => t.Result.EsCorrecto, TaskScheduler.Default)
            : e.SalidaAsync(admin, otro, almacen, 1m).ContinueWith(t => t.Result.EsCorrecto, TaskScheduler.Default)));
        Assert.Equal(5, mezcla.Count(x => x));
        Assert.True(await e.ReservadoAsync(otro, almacen) + (5m - await e.ExistenciaAsync(otro, almacen)) <= 5m);
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_INV_010_reservar_otra_vez_la_misma_linea_es_idempotente_y_completa_una_reserva_parcial_al_llegar_existencia()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, producto) = await BaseAsync(e, 3m);
        var origen = new OrigenDocumento("ven.pedido_linea", Guid.NewGuid(), Guid.NewGuid());

        var primera = await ReservarAsync(e, admin, origen, producto, almacen, 5m, parcial: true);
        var repetida = await ReservarAsync(e, admin, origen, producto, almacen, 5m, parcial: true);
        Assert.Equal(3m, primera.Valor.CantidadReservada);
        Assert.Equal(primera.Valor.ReservaId, repetida.Valor.ReservaId);
        Assert.Equal(3m, await e.ReservadoAsync(producto, almacen));
        Assert.Equal(1, await e.ContarAsync("inv_reserva"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.reserva.creada'"));

        // Llega mercancía: volver a llamarla con el mismo total la completa.
        Assert.True((await e.EntradaAsync(admin, producto, almacen, 4m, 10m)).EsCorrecto);
        var completa = await ReservarAsync(e, admin, origen, producto, almacen, 5m, parcial: true);
        Assert.Equal(5m, completa.Valor.CantidadReservada);
        Assert.Equal(0m, completa.Valor.CantidadNoReservada);
        Assert.Equal(5m, await e.ReservadoAsync(producto, almacen));

        // La misma línea con otro producto no es la misma reserva.
        var otro = await e.ProductoAsync(admin, await e.UnidadAsync(admin, "KG"), "RES-2");
        var distinta = await ReservarAsync(e, admin, origen, otro, almacen, 1m);
        Assert.Equal("inv.movimiento.origen_con_datos_distintos", distinta.Error!.Codigo);
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_INV_009_consumir_una_reserva_valida_la_existencia_no_excede_lo_pendiente_y_repetirlo_no_vuelve_a_consumir()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, producto) = await BaseAsync(e, 10m);
        var orden = new OrigenDocumento("tal.orden_linea", Guid.NewGuid(), Guid.NewGuid());
        Assert.True((await ReservarAsync(e, admin, orden, producto, almacen, 4m)).EsCorrecto);
        var entrega1 = new OrigenDocumento("tal.entrega_refaccion", Guid.NewGuid(), Guid.NewGuid());

        var consumo = await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().ConsumirReservaAsync(orden, entrega1, "salida_consumo_orden", 3m, CancellationToken.None));
        var repetido = await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().ConsumirReservaAsync(orden, entrega1, "salida_consumo_orden", 3m, CancellationToken.None));

        Assert.True(consumo.EsCorrecto, consumo.Error?.Mensaje);
        Assert.True(repetido.Valor.YaExistia);
        Assert.Equal(consumo.Valor.MovimientoId, repetido.Valor.MovimientoId);
        Assert.Equal(7m, await e.ExistenciaAsync(producto, almacen));
        Assert.Equal(1m, await e.ReservadoAsync(producto, almacen));
        var estado = await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().LiberarReservaAsync("no.existe", Guid.NewGuid(), null, "x", CancellationToken.None));
        Assert.Equal(0, estado.Valor);

        var excede = await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().ConsumirReservaAsync(orden, new OrigenDocumento("tal.entrega_refaccion", Guid.NewGuid(), Guid.NewGuid()), "salida_consumo_orden", 2m, CancellationToken.None));
        Assert.Equal("inv.reserva.excede_pendiente", excede.Error!.Codigo);

        var ultima = await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().ConsumirReservaAsync(orden, new OrigenDocumento("tal.entrega_refaccion", Guid.NewGuid(), Guid.NewGuid()), "salida_consumo_orden", 1m, CancellationToken.None));
        Assert.True(ultima.EsCorrecto);
        Assert.Equal(0m, await e.ReservadoAsync(producto, almacen));
        Assert.Equal("consumida", await e.ConsultarEscalarAsync<string>("SELECT estado FROM inv_reserva"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.reserva.consumida'"));
        var yaConsumida = await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().ConsumirReservaAsync(orden, new OrigenDocumento("tal.entrega_refaccion", Guid.NewGuid(), Guid.NewGuid()), "salida_consumo_orden", 1m, CancellationToken.None));
        Assert.Equal("inv.reserva.transicion_invalida", yaConsumida.Error!.Codigo);
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_INV_009_H37_Consumir_con_otra_reserva_del_mismo_producto_almacen_y_cantidad_no_devuelve_el_movimiento_anterior()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, producto) = await BaseAsync(e, 10m);
        var ordenA = new OrigenDocumento("doc.linea", Guid.NewGuid(), Guid.NewGuid());
        var ordenB = new OrigenDocumento("doc.linea", Guid.NewGuid(), Guid.NewGuid());
        Assert.True((await ReservarAsync(e, admin, ordenA, producto, almacen, 3m)).EsCorrecto);
        Assert.True((await ReservarAsync(e, admin, ordenB, producto, almacen, 3m)).EsCorrecto);
        var entrega = new OrigenDocumento("doc.entrega", Guid.NewGuid(), Guid.NewGuid());
        Task<Plataforma.Compartido.Resultado<ResultadoMovimiento>> Consumir(OrigenDocumento reserva) =>
            e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().ConsumirReservaAsync(reserva, entrega, "salida_consumo_orden", 2m, CancellationToken.None));

        var primera = await Consumir(ordenA);
        var otraReserva = await Consumir(ordenB);
        var repetida = await Consumir(ordenA);

        Assert.True(primera.EsCorrecto);
        Assert.False(otraReserva.EsCorrecto);
        Assert.Equal("inv.movimiento.origen_con_datos_distintos", otraReserva.Error!.Codigo);
        Assert.True(repetida.EsCorrecto);
        Assert.True(repetida.Valor.YaExistia);
        Assert.Equal(primera.Valor.MovimientoId, repetida.Valor.MovimientoId);
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'salida_consumo_orden'"));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'salida_consumo_orden' AND reserva_id = (SELECT id FROM inv_reserva WHERE cantidad_consumida = 2)"));
        Assert.Equal(1, await e.ContarAsync("inv_reserva", "estado = 'activa' AND cantidad_consumida = 0"));
        Assert.Equal(8m, await e.ExistenciaAsync(producto, almacen));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_INV_009_Consumir_reserva_repetida_con_otra_reserva_o_cantidad_es_origen_con_datos_distintos()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, producto) = await BaseAsync(e, 10m);
        var otro = await e.ProductoAsync(admin, await e.UnidadAsync(admin, "CJA"), "RES-2");
        Assert.True((await e.EntradaAsync(admin, otro, almacen, 10m, 10m)).EsCorrecto);
        var ordenA = new OrigenDocumento("doc.linea", Guid.NewGuid(), Guid.NewGuid());
        var ordenB = new OrigenDocumento("doc.linea", Guid.NewGuid(), Guid.NewGuid());
        Assert.True((await ReservarAsync(e, admin, ordenA, producto, almacen, 5m)).EsCorrecto);
        Assert.True((await ReservarAsync(e, admin, ordenB, otro, almacen, 5m)).EsCorrecto);
        var entrega = new OrigenDocumento("doc.entrega", Guid.NewGuid(), Guid.NewGuid());
        Task<Plataforma.Compartido.Resultado<ResultadoMovimiento>> Consumir(OrigenDocumento reserva, decimal cantidad) =>
            e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().ConsumirReservaAsync(reserva, entrega, "salida_consumo_orden", cantidad, CancellationToken.None));
        Assert.True((await Consumir(ordenA, 2m)).EsCorrecto);

        var otraReserva = await Consumir(ordenB, 2m);
        var otraCantidad = await Consumir(ordenA, 3m);

        Assert.False(otraReserva.EsCorrecto);
        Assert.Equal("inv.movimiento.origen_con_datos_distintos", otraReserva.Error!.Codigo);
        Assert.False(otraCantidad.EsCorrecto);
        Assert.Equal("inv.movimiento.origen_con_datos_distintos", otraCantidad.Error!.Codigo);
        Assert.True((await Consumir(ordenA, 2m)).Valor.YaExistia);
        Assert.Equal(8m, await e.ExistenciaAsync(producto, almacen));
        Assert.Equal(10m, await e.ExistenciaAsync(otro, almacen));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'salida_consumo_orden'"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_INV_012_liberar_libera_lo_pendiente_publica_el_evento_y_una_liberada_se_reactiva_con_el_total_objetivo()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, producto) = await BaseAsync(e, 10m);
        var origen = new OrigenDocumento("ven.pedido_linea", Guid.NewGuid(), Guid.NewGuid());
        Assert.True((await ReservarAsync(e, admin, origen, producto, almacen, 6m)).EsCorrecto);

        var sinMotivo = await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().LiberarReservaAsync(origen.Tipo, origen.DocumentoId, null, " ", CancellationToken.None));
        Assert.Equal("inv.reserva.motivo_requerido", sinMotivo.Error!.Codigo);

        var liberada = await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().LiberarReservaAsync(origen.Tipo, origen.DocumentoId, null, "Cotización cancelada", CancellationToken.None));
        var otraVez = await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().LiberarReservaAsync(origen.Tipo, origen.DocumentoId, null, "Cotización cancelada", CancellationToken.None));
        Assert.Equal(1, liberada.Valor);
        Assert.Equal(0, otraVez.Valor);
        Assert.Equal(0m, await e.ReservadoAsync(producto, almacen));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.reserva.liberada'"));

        // Diseño 2026-12: sin estado solo salen las activas; con «todos», también la liberada.
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/inv/reservas", admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/inv/reservas?estado=todos", admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/inv/reservas?estado=liberada", admin)).Cuerpo.GetProperty("total").GetInt32());

        var reactivada = await ReservarAsync(e, admin, origen, producto, almacen, 6m);
        Assert.Equal("activa", reactivada.Valor.Estado);
        Assert.Equal(6m, await e.ReservadoAsync(producto, almacen));
        Assert.Equal(1, await e.ContarAsync("inv_reserva"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_INV_012_liberar_por_http_pide_permiso_motivo_y_version_y_deja_bitacora()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, producto) = await BaseAsync(e, 10m);
        var origen = new OrigenDocumento("ven.pedido_linea", Guid.NewGuid(), Guid.NewGuid());
        var reserva = (await ReservarAsync(e, admin, origen, producto, almacen, 2m)).Valor.ReservaId;
        var lector = await e.UsuarioAsync("lector", PermisosDeInventarios.ExistenciaConsultar);

        Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync($"/api/v1/inv/reservas/{reserva}/liberar", lector, new { motivo = "x", version = 1 })).Estado);
        Assert.Equal("inv.reserva.motivo_requerido", (await e.PublicarAsync($"/api/v1/inv/reservas/{reserva}/liberar", admin, new { motivo = " ", version = 1 })).Codigo);
        Assert.Equal("core.version_obsoleta", (await e.PublicarAsync($"/api/v1/inv/reservas/{reserva}/liberar", admin, new { motivo = "x", version = 7 })).Codigo);

        var ok = await e.PublicarAsync($"/api/v1/inv/reservas/{reserva}/liberar", admin, new { motivo = "Se cayó la venta", version = 1 });
        Assert.Equal(HttpStatusCode.OK, ok.Estado);
        Assert.Equal("liberada", ok.Propiedad("estado"));
        Assert.Equal("Se cayó la venta", ok.Propiedad("liberadaMotivo"));
        Assert.Equal("RES-1", ok.Propiedad("codigo"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'inv_reserva' AND accion = 'liberar'"));
        Assert.Equal("inv.reserva.transicion_invalida", (await e.PublicarAsync($"/api/v1/inv/reservas/{reserva}/liberar", admin, new { motivo = "otra", version = 2 })).Codigo);
        Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync($"/api/v1/inv/reservas/{Guid.NewGuid()}/liberar", admin, new { motivo = "x", version = 1 })).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_INV_006_con_el_parametro_apagado_una_salida_sin_disponible_es_422_y_no_ofrece_autorizacion()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, producto) = await BaseAsync(e, 2m);

        var r = await e.SalidaAsync(admin, producto, almacen, 3m);

        Assert.Equal("BR-INV-006", r.Error!.Codigo);
        Assert.Equal(0, await e.ContarAsync("core_autorizacion"));
        Assert.Equal(2m, await e.ExistenciaAsync(producto, almacen));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT034_1_la_solicitud_de_una_salida_sin_existencia_no_lleva_el_costo_en_los_detalles()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, _) = await BaseAsync(e, 2m);
        var sup = await e.UsuarioAsync("sup", PermisosDeInventarios.NegativoAutorizar);
        await e.NegativoPermitidoAsync(admin, true);
        var caro = await e.ProductoAsync(admin, await e.UnidadAsync(admin, "CARO"), "NEG-CARO");
        Assert.True((await e.EntradaAsync(admin, caro, almacen, 2m, 73.17m)).EsCorrecto);

        var pide = await Assert.ThrowsAsync<RequiereAutorizacionException>(() => e.SalidaAsync(admin, caro, almacen, 5m, EscenarioInventarios.Linea("ven.documento_linea")));
        var detalle = await e.ObtenerAsync($"/api/v1/core/autorizaciones/{pide.Solicitud.SolicitudId}", sup);

        Assert.NotEmpty(pide.Solicitud.Detalles);
        EscenarioInventarios.AssertSinCosto(string.Join(" ", pide.Solicitud.Detalles.Select(d => d.Etiqueta + " " + d.Valor)) + " " + pide.Solicitud.Descripcion, EscenarioInventarios.CostoDistintivo);
        EscenarioInventarios.AssertSinCosto(detalle.Texto, EscenarioInventarios.CostoDistintivo);
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_INV_006_con_el_parametro_encendido_pide_autorizacion_ligada_a_la_cantidad_faltante_y_la_siguiente_entrada_regulariza()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, producto) = await BaseAsync(e, 2m);
        var sup = await e.UsuarioAsync("sup", PermisosDeInventarios.NegativoAutorizar);
        await e.NegativoPermitidoAsync(admin, true);
        var origen = EscenarioInventarios.Linea("ven.documento_linea");

        var pide = await Assert.ThrowsAsync<RequiereAutorizacionException>(() => e.SalidaAsync(admin, producto, almacen, 5m, origen));
        Assert.Equal("inv.negativo.autorizar", pide.Solicitud.Accion);
        Assert.Equal(UnidadDeValor.Cantidad, pide.Solicitud.Unidad);
        Assert.Equal(3m, pide.Solicitud.ValorSolicitado);
        Assert.True(pide.Solicitud.MotivoRequerido);
        Assert.Equal(2m, await e.ExistenciaAsync(producto, almacen));
        Assert.Equal(0, await e.ContarAsync("inv_movimiento", "tipo = 'salida_venta'"));

        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{pide.Solicitud.SolicitudId}/aprobar", sup, new { motivo = "Cliente de confianza" })).Estado);

        // La autorización es de esta salida: con otra cantidad no sirve.
        var otraCantidad = await e.SalidaAsync(admin, producto, almacen, 6m, origen, pide.Solicitud.SolicitudId);
        Assert.Equal("core.autorizacion.no_valida", otraCantidad.Error!.Codigo);
        Assert.Equal(2m, await e.ExistenciaAsync(producto, almacen));

        var ok = await e.SalidaAsync(admin, producto, almacen, 5m, origen, pide.Solicitud.SolicitudId);
        Assert.True(ok.EsCorrecto, ok.Error?.Mensaje);
        Assert.Equal(-3m, ok.Valor[0].ExistenciaResultante);
        Assert.Equal(1, await e.ContarAsync("inv_negativo_pendiente", "estado = 'pendiente' AND cantidad = 3"));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", $"autorizacion_id = UUID_TO_BIN('{pide.Solicitud.SolicitudId}')"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'inv_negativo_pendiente' AND autorizacion_id IS NOT NULL"));

        // Se ve por HTTP.
        var lista = await e.ObtenerAsync("/api/v1/inv/negativos", admin);
        Assert.Equal(1, lista.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(3m, lista.Cuerpo.GetProperty("datos")[0].GetProperty("cantidad").GetDecimal());
        Assert.Equal("RES-1", lista.Cuerpo.GetProperty("datos")[0].GetProperty("codigo").GetString());

        // La siguiente entrada del producto en ese almacén lo regulariza, dentro de su transacción.
        Assert.True((await e.EntradaAsync(admin, producto, almacen, 2m, 12m)).EsCorrecto);
        Assert.Equal(1, await e.ContarAsync("inv_negativo_pendiente", "estado = 'pendiente' AND cantidad_regularizada = 2"));
        Assert.True((await e.EntradaAsync(admin, producto, almacen, 4m, 12m)).EsCorrecto);
        Assert.Equal(1, await e.ContarAsync("inv_negativo_pendiente", "estado = 'regularizado' AND cantidad_regularizada = 3 AND regularizado_en IS NOT NULL"));
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/inv/negativos", admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/inv/negativos?estado=regularizado", admin)).Cuerpo.GetProperty("total").GetInt32());
        // Diseño 2026-12: «todos» quita el filtro de estado.
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/inv/negativos?estado=todos", admin)).Cuerpo.GetProperty("total").GetInt32());
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }
}
