using System.Globalization;
using System.Net;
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
/// IT-507 (SPEC-SYN-002 §6, §7.2): el aplicador de eventos y la línea base de INV. Hace de central la misma base, vaciadas sus tablas <c>inv_</c>: los usuarios, productos y
/// sucursales ya están, como en el central cuando llega una sucursal. Los nombres de eventos y campos son literales propios. Datos ficticios.
/// </summary>
public sealed class SincronizacionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string[] TablasDeInv =
    [
        "inv_almacen", "inv_ubicacion", "inv_producto_almacen", "inv_costo", "inv_saldo", "inv_movimiento", "inv_reserva", "inv_negativo_pendiente", "inv_conteo", "inv_conteo_linea",
        "inv_ajuste", "inv_ajuste_linea", "inv_traspaso", "inv_traspaso_linea", "inv_solicitud_red", "inv_solicitud_red_linea", "inv_solicitud_red_recibida", "inv_solicitud_red_recibida_linea",
        "inv_traspaso_entrante", "inv_traspaso_entrante_linea", "inv_recepcion_red", "inv_recepcion_red_linea", "inv_existencia_red", "inv_existencia_publicada",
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

    private static async Task EjecutarAsync(EscenarioDeSesion e, string consulta)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        _ = await new MySqlCommand(consulta, conexion).ExecuteNonQueryAsync();
    }

    private static Task VaciarAsync(EscenarioDeSesion e) =>
        EjecutarAsync(e, "SET FOREIGN_KEY_CHECKS = 0; " + string.Concat(TablasDeInv.Select(t => $"DELETE FROM {t}; ")) + "SET FOREIGN_KEY_CHECKS = 1;");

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

    /// <summary>Como SYN: el evento corre en una transacción que solo se confirma si quedó aplicado.</summary>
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

    /// <summary>Lo que los eventos deben reconstruir. Sin identificadores propios de saldo y costo, ni filas en cero (la sucursal las crea sin publicar nada).</summary>
    private static async Task<Dictionary<string, List<string>>> FotoAsync(EscenarioDeSesion e)
    {
        var consultas = new Dictionary<string, string>
        {
            ["almacenes"] = "SELECT id, empresa_id, sucursal_id, clave, nombre, tipo, activo, version, creado_por FROM inv_almacen ORDER BY id",
            ["ubicaciones"] = "SELECT id, almacen_id, padre_id, nivel, clave, nombre, activo, version FROM inv_ubicacion ORDER BY id",
            ["minimos"] = "SELECT id, concepto_id, almacen_id, minimo, maximo, punto_reorden, ubicacion_id, version FROM inv_producto_almacen ORDER BY id",
            ["movimientos"] = "SELECT id, sucursal_id, concepto_id, almacen_id, tipo, sentido, cantidad, costo_unitario, origen_tipo, origen_id, origen_linea_id, compensa_a_id, reserva_id, existencia_resultante, "
                + "costo_promedio_resultante, autorizacion_id, motivo_id, observaciones, creado_en, creado_por FROM inv_movimiento ORDER BY sucursal_id, secuencia",
            ["saldos"] = "SELECT sucursal_id, concepto_id, almacen_id, existencia, reservado, en_transito, ultimo_movimiento_id FROM inv_saldo WHERE existencia <> 0 OR reservado <> 0 OR en_transito <> 0 ORDER BY 1, 2, 3",
            ["costos"] = "SELECT sucursal_id, concepto_id, costo_promedio FROM inv_costo WHERE costo_promedio IS NOT NULL ORDER BY 1, 2",
            ["reservas"] = "SELECT id, concepto_id, almacen_id, cantidad, cantidad_consumida, vigente_hasta, estado, origen_tipo, origen_id, origen_linea_id, liberada_motivo FROM inv_reserva ORDER BY id",

            // IT-522 (SPEC-SYN-002 §7.3): negativos pendientes y recepciones de red. La línea del entrante no se compara: en el central tiene otro identificador.
            ["negativos"] = "SELECT id, sucursal_id, concepto_id, almacen_id, cantidad, cantidad_regularizada, movimiento_id, autorizacion_id, estado, creado_en, creado_por, regularizado_en, version "
                + "FROM inv_negativo_pendiente ORDER BY id",
            ["recepciones"] = "SELECT id, sucursal_id, traspaso_entrante_id, almacen_id, recibido_por, recibido_en, creado_en, creado_por, version FROM inv_recepcion_red ORDER BY id",
            ["recepcionLineas"] = "SELECT id, recepcion_id, concepto_id, cantidad_recibida, cantidad_danada, movimiento_id, creado_en FROM inv_recepcion_red_linea ORDER BY id",
            ["traspasos"] = "SELECT id, sucursal_id, folio, almacen_origen_id, almacen_destino_id, sucursal_destino_id, solicitud_id, estado, ajuste_id FROM inv_traspaso ORDER BY id",
            ["traspasoLineas"] = "SELECT id, traspaso_id, concepto_id, cantidad_solicitada, cantidad_enviada, cantidad_recibida, cantidad_danada, cantidad_liberada, costo_envio FROM inv_traspaso_linea ORDER BY id",
            ["ajustes"] = "SELECT id, folio, clase, almacen_id, motivo_id, observaciones, estado, conteo_id, traspaso_id, solicitado_por, autorizado_por, version FROM inv_ajuste ORDER BY id",
            ["ajusteLineas"] = "SELECT id, ajuste_id, concepto_id, sentido, cantidad, costo_unitario, movimiento_id FROM inv_ajuste_linea ORDER BY id",
            ["conteos"] = "SELECT id, folio, almacen_id, tipo, estado, ajuste_id, abierto_por, cerrado_por, autorizado_por, version FROM inv_conteo ORDER BY id",
            ["conteoLineas"] = "SELECT id, conteo_id, concepto_id, cantidad_contada, no_contado, existencia_foto, movimientos_durante, diferencia, resolucion FROM inv_conteo_linea ORDER BY id",
            ["solicitudes"] = "SELECT id, sucursal_id, folio, sucursal_origen_id, almacen_destino_id, estado FROM inv_solicitud_red ORDER BY id",
            ["solicitudesRecibidas"] = "SELECT id, sucursal_id, sucursal_destino_id, folio_destino, estado, traspaso_id FROM inv_solicitud_red_recibida ORDER BY id",
            ["entrantes"] = "SELECT id, sucursal_id, sucursal_origen_id, folio_origen, solicitud_id, almacen_destino_id, estado FROM inv_traspaso_entrante ORDER BY id",
            ["entranteLineas"] = "SELECT traspaso_entrante_id, concepto_id, cantidad_enviada, costo_envio, cantidad_recibida, cantidad_danada FROM inv_traspaso_entrante_linea ORDER BY 1, 2",
        };
        var foto = new Dictionary<string, List<string>>();
        foreach (var (nombre, consulta) in consultas)
        {
            foto[nombre] = await LeerAsync(e, consulta);
        }

        return foto;
    }

    /// <summary>Todas las filas y columnas que viajan en la línea base (todo menos la secuencia, que asigna quien carga).</summary>
    private static async Task<Dictionary<string, List<string>>> FotoCompletaAsync(EscenarioDeSesion e)
    {
        var foto = new Dictionary<string, List<string>>();
        foreach (var tabla in TablasDeInv.Where(t => t is not ("inv_existencia_red" or "inv_existencia_publicada")))
        {
            var columnas = await LeerAsync(e, $"SELECT COLUMN_NAME FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = '{tabla}' AND COLUMN_NAME <> 'secuencia' ORDER BY ORDINAL_POSITION");
            foto[tabla] = await LeerAsync(e, $"SELECT {string.Join(", ", columnas)} FROM {tabla} ORDER BY {(tabla == "inv_movimiento" ? "secuencia" : "id")}");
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

    private static async Task<RespuestaHttp> OkAsync(Task<RespuestaHttp> peticion)
    {
        var r = await peticion;
        Assert.True(r.Estado is HttpStatusCode.OK or HttpStatusCode.Created, r.Texto);
        return r;
    }

    /// <summary>Una sucursal con maestros, entradas y salidas, reserva, ajuste, traspaso entre almacenes con daño y cierre, y conteo.</summary>
    private async Task<EscenarioDeSesion> OperarAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var autoriza = await e.UsuarioConLimiteAsync("autoriza", [PermisosDeInventarios.TraspasoAutorizar, PermisosDeInventarios.AjusteAutorizar], null);
        var recibe = await e.UsuarioConLimiteAsync("recibe", [PermisosDeInventarios.TraspasoRecibir, PermisosDeInventarios.ExistenciaConsultar], null);
        var bodega = await e.AlmacenAsync(admin, "BODEGA");
        var mostrador = await e.AlmacenAsync(admin, "MOSTRADOR");
        var danados = await e.AlmacenAsync(admin, "DANADOS", "noVendible");
        _ = await OkAsync(e.ReemplazarAsync($"/api/v1/inv/almacenes/{danados}", admin, new { nombre = "Dañados", version = 1 }));
        var zona = await OkAsync(e.PublicarAsync("/api/v1/inv/ubicaciones", admin, new { almacenId = bodega, nivel = "zona", clave = "Z1", nombre = "Zona uno" }));
        _ = await OkAsync(e.PublicarAsync("/api/v1/inv/ubicaciones", admin, new { almacenId = bodega, padreId = zona.Propiedad("id"), nivel = "pasillo", clave = "P1", nombre = "Pasillo uno" }));
        var unidad = await e.UnidadAsync(admin);
        var motivo = await e.MotivoAsync(admin);
        var a = await e.ProductoAsync(admin, unidad, "SIN-A");
        var b = await e.ProductoAsync(admin, unidad, "SIN-B");
        _ = await OkAsync(e.ReemplazarAsync("/api/v1/inv/productos-almacen", admin, new { conceptoId = a, almacenId = bodega, minimo = 2, maximo = 20, puntoReorden = 5, ubicacionId = zona.Propiedad("id") }));

        Assert.True((await e.EntradaAsync(admin, a, bodega, 10m, 8m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, a, mostrador, 7m, 14.3333m)).EsCorrecto);
        Assert.True((await e.SalidaAsync(admin, a, mostrador, 3m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, b, bodega, 9m, 4.1m)).EsCorrecto);

        // Una reserva que sigue activa.
        var lineaReservada = EscenarioInventarios.Linea("ven.documento_linea");
        Assert.True((await e.ComoAsync(admin, s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            ct => s.GetRequiredService<IReservas>().ReservarAsync(lineaReservada, Guid.Parse(a), Guid.Parse(mostrador), 2m, null, false, ct), CancellationToken.None))).EsCorrecto);

        // IT-525: la cantidad de una reserva activa cambia dos veces (sube y baja) sin pasar de estado; cada cambio publica `inv.reserva.creada` con la cantidad nueva.
        foreach (var objetivo in new[] { 3.2500m, 2.6250m })
        {
            Assert.True((await e.ComoAsync(admin, s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
                ct => s.GetRequiredService<IReservas>().ReservarAsync(lineaReservada, Guid.Parse(a), Guid.Parse(mostrador), objetivo, null, false, ct), CancellationToken.None))).EsCorrecto);
        }

        // IT-522: una reserva con vigencia y en parte consumida (el movimiento lleva la reserva).
        var orden = EscenarioInventarios.Linea("tal.orden_linea");
        Assert.True((await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().ReservarAsync(orden, Guid.Parse(b), Guid.Parse(bodega), 3m, e.Reloj.Ahora.AddDays(3), false, CancellationToken.None))).EsCorrecto);
        var consumo = await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().ConsumirReservaAsync(
            orden, EscenarioInventarios.Linea("tal.entrega_refaccion"), "salida_consumo_orden", 1m, CancellationToken.None));
        Assert.True(consumo.EsCorrecto, consumo.Error?.Mensaje);

        // IT-522: una salida autorizada sin existencia deja un negativo pendiente; una entrada lo regulariza en parte y otra lo completa (BR-INV-006).
        var c = await e.ProductoAsync(admin, unidad, "SIN-C");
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
            lineas = new object[] { new { conceptoId = b, sentido = 1, cantidad = 2, costoUnitario = 5.5 }, new { conceptoId = a, sentido = -1, cantidad = 1 } },
        }));
        if (ajuste.Propiedad("estado") == "solicitado")
        {
            _ = await OkAsync(e.PublicarAsync($"/api/v1/inv/ajustes/{ajuste.Propiedad("id")}/autorizar", autoriza, new { version = 1 }));
        }

        // Traspaso con una pieza dañada (recibido y cerrado) y otro que queda enviado, con mercancía en tránsito.
        var traspaso = await OkAsync(e.PublicarAsync("/api/v1/inv/traspasos", admin, new { almacenOrigenId = bodega, almacenDestinoId = mostrador, lineas = new[] { new { conceptoId = a, cantidad = 4 } } }));
        var id = traspaso.Propiedad("id")!;
        _ = await OkAsync(e.PublicarAsync($"/api/v1/inv/traspasos/{id}/autorizar", autoriza, new { version = 1 }));
        var enviado = await OkAsync(e.PublicarAsync($"/api/v1/inv/traspasos/{id}/enviar", admin, new { version = 2 }));
        var linea = enviado.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString();
        var recibido = await OkAsync(e.PublicarAsync($"/api/v1/inv/traspasos/{id}/recibir", recibe, new { lineas = new[] { new { lineaId = linea, cantidadRecibida = 3, cantidadDanada = 0 } }, version = 3 }));
        _ = await OkAsync(e.PublicarAsync($"/api/v1/inv/traspasos/{id}/cerrar", recibe, new { motivo = "Faltó una pieza", version = recibido.Cuerpo.GetProperty("version").GetInt32() }));
        var otro = await OkAsync(e.PublicarAsync("/api/v1/inv/traspasos", admin, new { almacenOrigenId = bodega, almacenDestinoId = mostrador, lineas = new[] { new { conceptoId = b, cantidad = 2 } } }));
        _ = await OkAsync(e.PublicarAsync($"/api/v1/inv/traspasos/{otro.Propiedad("id")}/autorizar", autoriza, new { version = 1 }));
        _ = await OkAsync(e.PublicarAsync($"/api/v1/inv/traspasos/{otro.Propiedad("id")}/enviar", admin, new { version = 2 }));

        var conteo = await OkAsync(e.PublicarAsync("/api/v1/inv/conteos", admin, new { almacenId = mostrador, tipo = "completo" }));
        var conteoId = conteo.Propiedad("id")!;
        var capturado = await OkAsync(e.PublicarAsync($"/api/v1/inv/conteos/{conteoId}/capturar", admin, new { lineas = new[] { new { conceptoId = a, cantidad = 5 } }, version = 1 }));
        var cerrado = await OkAsync(e.PublicarAsync($"/api/v1/inv/conteos/{conteoId}/cerrar", admin, new { version = capturado.Cuerpo.GetProperty("version").GetInt32() }));
        _ = await OkAsync(e.PublicarAsync($"/api/v1/inv/conteos/{conteoId}/autorizar", autoriza, new { version = cerrado.Cuerpo.GetProperty("version").GetInt32() }));
        return e;
    }

    [Fact(Timeout = 270_000)]
    public async Task BR_INV_001_y_009_los_eventos_reconstruyen_el_inventario_en_el_central_y_aplicarlos_dos_veces_no_cambia_nada()
    {
        using var e = await OperarAsync();
        var esperada = await FotoAsync(e);
        Assert.NotEmpty(esperada["movimientos"]);
        Assert.NotEmpty(esperada["reservas"]);
        Assert.NotEmpty(esperada["conteoLineas"]);
        Assert.Contains(esperada["movimientos"], m => m.Split('|')[12] != "NULL");
        Assert.Single(esperada["negativos"]);
        Assert.Contains("|regularizado|", esperada["negativos"][0], StringComparison.Ordinal);
        Assert.Contains(esperada["reservas"], r => r.Split('|')[5] != "NULL");
        var sobres = await BandejaAsync(e);
        await VaciarAsync(e);

        await AplicarTodoAsync(e, sobres);
        AssertIguales(esperada, await FotoAsync(e));
        await e.AssertSaldosIgualesALosMovimientosAsync();

        // El central asigna su propia secuencia, en el orden en que aplica: el kardex conserva el orden (comparado arriba).
        var completa = await FotoCompletaAsync(e);

        // Cada evento otra vez, en orden: ni el libro, ni los saldos, ni los documentos cambian.
        await AplicarTodoAsync(e, sobres);
        AssertIguales(esperada, await FotoAsync(e));
        Assert.Equal(completa["inv_movimiento"], (await FotoCompletaAsync(e))["inv_movimiento"]);

        // Y los movimientos solos, desordenados, tampoco suman de nuevo (BR-INV-009).
        foreach (var movimiento in sobres.Where(s => s.Tipo == "inv.movimiento.registrado").Reverse())
        {
            Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, movimiento)).Tipo);
        }

        AssertIguales(esperada, await FotoAsync(e));
    }

    [Fact(Timeout = 270_000)]
    public async Task SYN_002_7_3_cambiar_la_cantidad_de_una_reserva_activa_publica_creada_con_version_y_el_central_no_regresa_a_la_cantidad_vieja()
    {
        using var e = await OperarAsync();
        var sobres = await BandejaAsync(e);
        var creadas = sobres.Where(s => s.Tipo == "inv.reserva.creada").Select(s => (Sobre: s, Cuerpo: System.Text.Json.JsonElement.Parse(s.Datos))).ToList();
        var cambiadas = creadas.GroupBy(c => c.Cuerpo.GetProperty("reservaId").GetString()).Single(g => g.Count() == 3).OrderBy(c => c.Cuerpo.GetProperty("version").GetInt32()).ToList();
        Assert.Equal([2m, 3.2500m, 2.6250m], cambiadas.Select(c => c.Cuerpo.GetProperty("cantidad").GetDecimal()).ToArray());
        Assert.Equal(3, cambiadas.Select(c => c.Cuerpo.GetProperty("version").GetInt32()).Distinct().Count());
        Assert.All(cambiadas, c => Assert.Equal("activa", c.Cuerpo.GetProperty("estado").GetString()));
        var esperada = await FotoAsync(e);
        await VaciarAsync(e);
        var propios = cambiadas.Select(c => c.Sobre.Id).ToHashSet();
        await AplicarTodoAsync(e, sobres.Where(s => !propios.Contains(s.Id)).ToList());

        // Primero el cambio más nuevo y después los viejos: la cantidad vieja no regresa.
        foreach (var c in Enumerable.Reverse(cambiadas))
        {
            Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, c.Sobre)).Tipo);
        }

        AssertIguales(esperada, await FotoAsync(e));
        Assert.Contains((await FotoAsync(e))["reservas"], r => r.Split('|')[3] == "2.6250");
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 270_000)]
    public async Task SYN_002_7_2_ejemplo_literal_de_movimiento_referencias_que_faltan_y_de_otra_sucursal_no_escriben_nada()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin, "BODEGA");
        var producto = await e.ProductoAsync(admin, await e.UnidadAsync(admin), "SIN-L");

        SobreDeEvento Sobre(string datos, Guid sucursal, int version = 1) => new(
            Guid.NewGuid(), "inv.movimiento.registrado", version, Guid.Empty, EscenarioDeSesion.EmpresaId, sucursal, null, null, Guid.NewGuid(), 1, 1,
            new DateTimeOffset(2026, 12, 15, 16, 0, 0, TimeSpan.Zero), datos);

        string Cuerpo(string movimiento, string almacenId, string concepto, string cantidad = "6.0000") => $$"""
            {"movimientoId":"{{movimiento}}","conceptoId":"{{concepto}}","almacenId":"{{almacenId}}","tipo":"entradaCompra","sentido":1,"cantidad":{{cantidad}},"costoUnitario":12.5000,
             "existenciaResultante":{{cantidad}},"costoPromedioResultante":12.5000,"origen":{"tipo":"com.recepcion_linea","documentoId":"0193a000-0000-7000-8000-000000000001","lineaId":"0193a000-0000-7000-8000-000000000002"},
             "compensaAId":null,"autorizacionId":null,"motivoId":null,"observaciones":null,"creadoEn":"2026-12-15T16:00:00.123+00:00"}
            """;

        const string Id = "0193a000-0000-7000-8000-000000000010";
        var literal = Sobre(Cuerpo(Id, almacen, producto), S1);

        // Falta el almacén o el producto: el evento espera. Otra sucursal que nombra este almacén: otra empresa o sucursal. Nada se escribe.
        var sinAlmacen = await AplicarAsync(e, Sobre(Cuerpo(Id, "0193a000-0000-7000-8000-0000000000aa", producto), S1));
        Assert.Equal((TipoDeAplicacion.Falta, "inv.almacen"), (sinAlmacen.Tipo, sinAlmacen.Referencia!.Tipo));
        var sinProducto = await AplicarAsync(e, Sobre(Cuerpo(Id, almacen, "0193a000-0000-7000-8000-0000000000bb"), S1));
        Assert.Equal((TipoDeAplicacion.Falta, "cat.concepto"), (sinProducto.Tipo, sinProducto.Referencia!.Tipo));
        Assert.Equal(TipoDeAplicacion.OtraEmpresa, (await AplicarAsync(e, Sobre(Cuerpo(Id, almacen, producto), S2))).Tipo);
        Assert.Equal(TipoDeAplicacion.Error, (await AplicarAsync(e, Sobre("{\"movimientoId\":1}", S1))).Tipo);
        Assert.Equal(TipoDeAplicacion.Error, (await AplicarAsync(e, Sobre(Cuerpo(Id, almacen, producto), S1, version: 2))).Tipo);
        Assert.Equal(0L, await e.ContarAsync("inv_movimiento"));

        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, literal)).Tipo);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, literal)).Tipo);
        Assert.Equal(1L, await e.ContarAsync("inv_movimiento"));
        Assert.Equal(6m, await e.ExistenciaAsync(producto, almacen));
        Assert.Equal(12.5m, await e.CostoAsync(producto));

        // El mismo movimiento con otra cantidad no lo edita (BR-INV-001), y otra sucursal con su identificador tampoco lo toca.
        Assert.Equal(TipoDeAplicacion.Error, (await AplicarAsync(e, Sobre(Cuerpo(Id, almacen, producto, "9.0000"), S1))).Tipo);
        Assert.Equal(6m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(cantidad) FROM inv_movimiento"));
        Assert.Equal(6m, await e.ExistenciaAsync(producto, almacen));

        var claves = await e.EnOperacionAsync(s => Task.FromResult(s.GetServices<IAplicadorDeEvento>().Single(a => a.Tipos.Contains(literal.Tipo)).Claves(literal)));
        Assert.Contains(new ReferenciaDeEvento("inv.concepto", Guid.Parse(producto)), claves);
        Assert.DoesNotContain(claves, c => c.Tipo == "inv.almacen");
    }

    [Fact(Timeout = 270_000)]
    public async Task SYN_002_7_3_una_entrada_que_regulariza_un_negativo_que_el_central_no_tiene_espera_sin_escribir_movimiento_ni_saldo()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin, "BODEGA");
        var producto = await e.ProductoAsync(admin, await e.UnidadAsync(admin), "SIN-N");
        const string Negativo = "0193a000-0000-7000-8000-000000000020";
        var datos = $$"""
            {"movimientoId":"0193a000-0000-7000-8000-000000000021","conceptoId":"{{producto}}","almacenId":"{{almacen}}","tipo":"entradaCompra","sentido":1,"cantidad":1.0000,"costoUnitario":6.0000,
             "existenciaResultante":-2.0000,"costoPromedioResultante":6.0000,"origen":{"tipo":"com.recepcion_linea","documentoId":"0193a000-0000-7000-8000-000000000022","lineaId":"0193a000-0000-7000-8000-000000000023"},
             "compensaAId":null,"reservaId":null,"reservaTrasConsumo":null,"autorizacionId":null,"motivoId":null,"observaciones":null,"creadoEn":"2026-12-15T16:00:00.000+00:00",
             "negativoPendiente":null,"negativosRegularizados":[{"negativoId":"{{Negativo}}","cantidadRegularizada":1.0000,"estado":"pendiente","regularizadoEn":null,"version":2}]}
            """;
        var sobre = new SobreDeEvento(
            Guid.NewGuid(), "inv.movimiento.registrado", 1, Guid.Empty, EscenarioDeSesion.EmpresaId, S1, null, null, Guid.NewGuid(), 1, 1, new DateTimeOffset(2026, 12, 15, 16, 0, 0, TimeSpan.Zero), datos);

        var resultado = await AplicarAsync(e, sobre);

        Assert.Equal((TipoDeAplicacion.Falta, "inv.negativo_pendiente", Guid.Parse(Negativo)), (resultado.Tipo, resultado.Referencia!.Tipo, resultado.Referencia.Id));
        Assert.Equal(0L, await e.ContarAsync("inv_movimiento"));
        Assert.Equal(0L, await e.ContarAsync("inv_saldo"));
    }

    [Fact(Timeout = 270_000)]
    public async Task SYN_002_5_2_el_ciclo_entre_sucursales_se_reconstruye_en_el_central_con_las_dos_copias()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin1 = await e.AdminAsync();
        var admin2 = await e.UsuarioDeS2Async("admin2", true, [.. EscenarioInventarios.Todos]);
        await e.SerieAsync(admin1, "inv.traspaso");
        await e.SerieAsync(admin1, "inv.ajuste");
        var almacen1 = await e.AlmacenAsync(admin1, "BODEGA");
        var almacen2 = (await OkAsync(e.DesdeLaSegundaAsync(HttpMethod.Post, "/api/v1/inv/almacenes", admin2, new { clave = "MOSTRADOR", nombre = "Mostrador de S2", tipo = "vendible" }))).Propiedad("id")!;
        var producto = await e.ProductoAsync(admin1, await e.UnidadAsync(admin1), "SIN-R");
        Assert.True((await e.EntradaAsync(admin1, producto, almacen1, 10m, 12.5m)).EsCorrecto);

        // La sucursal receptora recibe cada hecho con el mismo aplicador (aquí, las dos sucursales comparten la base).
        async Task EntregarAsync(string tipo)
        {
            var sobre = (await BandejaAsync(e)).Where(s => s.Tipo == tipo).OrderBy(s => s.Secuencia).Last();
            Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, sobre)).Tipo);
        }

        var solicitud = await OkAsync(e.DesdeLaSegundaAsync(
            HttpMethod.Post, "/api/v1/inv/solicitudes-red", admin2, new { sucursalOrigenId = S1, almacenDestinoId = almacen2, motivo = "El cliente espera", lineas = new[] { new { conceptoId = producto, cantidad = 5m } } }));
        await EntregarAsync("inv.solicitud_red.registrada");
        var id = (await OkAsync(e.PublicarAsync("/api/v1/inv/traspasos", admin1, new { almacenOrigenId = almacen1, solicitudId = solicitud.Propiedad("id") }))).Propiedad("id")!;
        _ = await OkAsync(e.PublicarAsync($"/api/v1/inv/traspasos/{id}/autorizar", admin1, new { version = 1 }));
        _ = await OkAsync(e.PublicarAsync($"/api/v1/inv/traspasos/{id}/enviar", admin1, new { version = 2 }));
        await EntregarAsync("inv.traspaso.enviado");
        var entrante = await OkAsync(e.DesdeLaSegundaAsync(HttpMethod.Get, $"/api/v1/inv/traspasos-entrantes/{id}", admin2));
        var linea = entrante.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString();
        _ = await OkAsync(e.DesdeLaSegundaAsync(HttpMethod.Post, $"/api/v1/inv/traspasos-entrantes/{id}/recibir", admin2, new { lineas = new[] { new { lineaId = linea, cantidadRecibida = 3m, cantidadDanada = 1m } }, version = 1 }));
        await EntregarAsync("inv.traspaso.recibido");
        var version = (await OkAsync(e.ObtenerAsync($"/api/v1/inv/traspasos/{id}", admin1))).Cuerpo.GetProperty("version").GetInt32();
        _ = await OkAsync(e.PublicarAsync($"/api/v1/inv/traspasos/{id}/cerrar", admin1, new { motivo = "Faltó y llegó dañado", version }));
        await EntregarAsync("inv.traspaso.cerrado");

        var esperada = await FotoAsync(e);
        Assert.Single(esperada["entrantes"]);
        Assert.Single(esperada["solicitudesRecibidas"]);
        Assert.Single(esperada["recepciones"]);
        Assert.Single(esperada["recepcionLineas"]);
        var sobres = await BandejaAsync(e);
        await VaciarAsync(e);

        await AplicarTodoAsync(e, sobres);
        AssertIguales(esperada, await FotoAsync(e));
        await AplicarTodoAsync(e, sobres);
        AssertIguales(esperada, await FotoAsync(e));
    }

    private static async Task<(List<BloqueDeLineaBase> Bloques, TotalesDeModulo Totales)> ExportarAsync(EscenarioDeSesion e) =>
        await e.EnOperacionAsync(async s =>
        {
            var exportador = s.GetRequiredService<ExportadorDeLineaBaseDeInventarios>();
            var bloques = new List<BloqueDeLineaBase>();
            await foreach (var bloque in exportador.ExportarAsync(EscenarioDeSesion.EmpresaId, S1, CancellationToken.None))
            {
                bloques.Add(bloque);
            }

            return (bloques, await exportador.TotalesAsync(S1, DateOnly.MinValue, DateOnly.MaxValue, CancellationToken.None));
        });

    private static Task<Resultado> CargarAsync(EscenarioDeSesion e, IReadOnlyList<BloqueDeLineaBase> bloques, ContextoDeCarga contexto) =>
        e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                var exportador = s.GetRequiredService<ExportadorDeLineaBaseDeInventarios>();
                foreach (var bloque in bloques)
                {
                    await exportador.CargarAsync(bloque, contexto, ct);
                }

                return Resultado.Correcto();
            },
            CancellationToken.None));

    [Fact(Timeout = 270_000)]
    public async Task SYN_002_8_6_la_linea_base_se_carga_igual_con_los_mismos_totales_se_puede_repetir_y_rechaza_lo_de_otra_sucursal()
    {
        using var e = await OperarAsync();
        var original = await FotoCompletaAsync(e);
        var (bloques, totales) = await ExportarAsync(e);
        Assert.Equal(Enumerable.Range(1, bloques.Count), bloques.Select(b => b.Numero));
        Assert.Equal((decimal)original["inv_movimiento"].Count, totales.Totales["movimientos"]);
        await VaciarAsync(e);

        var contexto = new ContextoDeCarga(Guid.Empty, EscenarioDeSesion.EmpresaId, S1);

        // BR-CORE-001 y 002: autenticada otra sucursal u otra empresa, no entra nada.
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => CargarAsync(e, bloques, contexto with { SucursalId = S2 }));
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => CargarAsync(e, bloques, contexto with { EmpresaId = Guid.NewGuid() }));
        Assert.Equal(0L, await e.ContarAsync("inv_almacen"));

        Assert.True((await CargarAsync(e, bloques, contexto)).EsCorrecto);
        AssertIguales(original, await FotoCompletaAsync(e));
        Assert.Equal(totales.Totales, (await ExportarAsync(e)).Totales.Totales);

        // Repetir la carga no duplica ni cambia (BR-INV-001).
        Assert.True((await CargarAsync(e, bloques, contexto)).EsCorrecto);
        AssertIguales(original, await FotoCompletaAsync(e));

        // Conciliación de un día: sale del libro y un movimiento de menos se nota.
        var hoy = DateOnly.FromDateTime((await e.ConsultarEscalarAsync<DateTime>("SELECT MAX(creado_en) FROM inv_movimiento")));
        Task<TotalesDeModulo> DelDiaAsync() => e.EnOperacionAsync(s => s.GetRequiredService<ExportadorDeLineaBaseDeInventarios>()
            .TotalesAsync(S1, hoy.AddDays(-1), hoy.AddDays(1), CancellationToken.None));
        var antes = await DelDiaAsync();
        Assert.Equal(totales.Totales["movimientos"], antes.Totales["movimientos"]);
        // IT-836: el saldo del periodo (inv_saldo sin lo posterior) coincide con el libro y los movimientos por tipo suman el total.
        Assert.Equal(antes.Totales["existenciaAlCierre"], antes.Totales["saldoExistencia"]);
        Assert.Equal(antes.Totales["movimientos"], antes.Totales.Where(t => t.Key.StartsWith("movimientos.", StringComparison.Ordinal)).Sum(t => t.Value));
        Assert.Equal(
            antes.Totales["cantidadEntradas"] + antes.Totales["cantidadSalidas"],
            antes.Totales.Where(t => t.Key.StartsWith("cantidad.", StringComparison.Ordinal)).Sum(t => t.Value));
        Assert.DoesNotContain(totales.Totales.Keys, k => k.StartsWith("movimientos.", StringComparison.Ordinal));
        await EjecutarAsync(e, "SET FOREIGN_KEY_CHECKS = 0; DELETE FROM inv_movimiento ORDER BY secuencia DESC LIMIT 1; SET FOREIGN_KEY_CHECKS = 1;");
        Assert.Equal(antes.Totales["movimientos"] - 1, (await DelDiaAsync()).Totales["movimientos"]);
    }
}
