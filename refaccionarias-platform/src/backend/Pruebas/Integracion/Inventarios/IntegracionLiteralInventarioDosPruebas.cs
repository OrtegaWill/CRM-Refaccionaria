using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Compras;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// Filas PI-INV-04, PI-INV-05 y PI-INV-06 del plan de integración, una prueba por fila (IT-779; SPEC-INV-001, SPEC-INV-002, SPEC-COM-001). Datos ficticios.
/// PI-INV-04: traspaso con recepción parcial. PI-INV-05: 1 000 operaciones al azar y concurrentes con semilla fija. PI-INV-06: devolución a proveedor.
/// </summary>
public sealed class IntegracionLiteralInventarioDosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const int SemillaPi05 = 20261222;
    private const int OperacionesPi05 = 1000;
    private const int ObrerosPi05 = 8;

    [Fact(Timeout = 240_000)]
    public async Task PI_INV_04_traspaso_de_10_con_recepcion_de_7_deja_3_en_transito_y_cierra_con_la_diferencia_registrada_con_su_motivo()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var solicita = await e.UsuarioConLimiteAsync("solicita", [PermisosDeInventarios.TraspasoSolicitar], null);
        var autoriza = await e.UsuarioConLimiteAsync("autoriza", [PermisosDeInventarios.TraspasoAutorizar], null);
        var recibe = await e.UsuarioConLimiteAsync("recibe", [PermisosDeInventarios.TraspasoRecibir, PermisosDeInventarios.ExistenciaConsultar], null);
        await e.SerieAsync(admin, "inv.traspaso");
        await e.SerieAsync(admin, "inv.ajuste");
        var origen = await e.AlmacenAsync(admin, "BODEGA");
        var destino = await e.AlmacenAsync(admin, "MOSTRADOR");
        var producto = await e.ProductoAsync(admin, await e.UnidadAsync(admin), "PI4-P");
        Assert.True((await e.EntradaAsync(admin, producto, origen, 10m, 8m)).EsCorrecto);

        var alta = await e.PublicarAsync("/api/v1/inv/traspasos", solicita, new { almacenOrigenId = origen, almacenDestinoId = destino, motivo = "Reponer mostrador", lineas = new[] { new { conceptoId = producto, cantidad = 10 } } });
        Assert.Equal(HttpStatusCode.Created, alta.Estado);
        var id = alta.Propiedad("id")!;
        Assert.Equal("autorizado", (await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/autorizar", autoriza, new { version = 1 })).Propiedad("estado"));
        var envia = await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/enviar", solicita, new { version = 2 });
        Assert.Equal("enviado", envia.Propiedad("estado"));

        // Tras enviar: 10 en tránsito, ni en el origen ni en el destino (BR-INV-007).
        Assert.Equal(0m, await e.ExistenciaAsync(producto, origen));
        Assert.Equal(0m, await e.ExistenciaAsync(producto, destino));
        Assert.Equal(10m, await TransitoAsync(e, recibe, destino, producto));

        // Recepción parcial de 7: entran 7, quedan 3 en tránsito.
        var lineaId = envia.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString();
        var parcial = await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/recibir", recibe, new { lineas = new[] { new { lineaId, cantidadRecibida = 7, cantidadDanada = 0 } }, version = 3 });
        Assert.Equal("recibidoParcial", parcial.Propiedad("estado"));
        Assert.Equal(7m, await e.ExistenciaAsync(producto, destino));
        Assert.Equal(3m, await TransitoAsync(e, recibe, destino, producto));

        // Cerrar con diferencia exige motivo; con él, la diferencia de 3 queda registrada y el tránsito se libera.
        Assert.Equal("inv.traspaso.motivo_requerido", (await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/cerrar", recibe, new { version = 4 })).Codigo);
        var cierre = await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/cerrar", recibe, new { motivo = "Tres piezas no llegaron", version = 4 });
        Assert.Equal("cerrado", cierre.Propiedad("estado"));
        Assert.Equal(3m, cierre.Cuerpo.GetProperty("lineas")[0].GetProperty("diferencia").GetDecimal());
        Assert.Equal(0m, await TransitoAsync(e, recibe, destino, producto));
        var ajuste = await e.ObtenerAsync($"/api/v1/inv/ajustes/{cierre.Propiedad("ajusteId")}", admin);
        Assert.Equal("merma", ajuste.Propiedad("clase"));
        Assert.Equal(id, ajuste.Propiedad("traspasoId"));
        Assert.Contains("Tres piezas no llegaron", ajuste.Propiedad("observaciones"), StringComparison.Ordinal);
        Assert.Equal(3m, ajuste.Cuerpo.GetProperty("lineas")[0].GetProperty("cantidad").GetDecimal());

        // El libro: la entrada inicial de 10 y la salida de 10 del origen, y una entrada de 7 al destino; cada saldo es la suma de sus movimientos (BR-INV-002).
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'salida_traspaso' AND cantidad = 10"));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'entrada_traspaso' AND cantidad = 7"));
        Assert.Equal(0m, await SumaDeMovimientosAsync(e, producto, origen));
        Assert.Equal(7m, await SumaDeMovimientosAsync(e, producto, destino));
        Assert.Equal(0m, await e.ExistenciaAsync(producto, origen));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 300_000)]
    public async Task PI_INV_05_mil_operaciones_al_azar_concurrentes_dejan_saldo_igual_a_movimientos_reservado_igual_a_reservas_y_disponible_no_negativo()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        await e.SerieAsync(admin, "inv.traspaso");
        await e.SerieAsync(admin, "inv.ajuste");
        var motivo = await e.MotivoAsync(admin);
        var jefe = await e.UsuarioConLimiteAsync("jefe", [PermisosDeInventarios.AjusteAutorizar], null);
        var unidad = await e.UnidadAsync(admin);
        var almacenes = new[] { await e.AlmacenAsync(admin, "A1"), await e.AlmacenAsync(admin, "A2") };
        var productos = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            productos.Add(await e.ProductoAsync(admin, unidad, "PI5-" + i));
        }

        foreach (var p in productos)
        {
            foreach (var a in almacenes)
            {
                Assert.True((await e.EntradaAsync(admin, p, a, 15m, 10m)).EsCorrecto);
            }
        }

        var reservas = new ConcurrentBag<OrigenDocumento>();
        var aceptadas = new ConcurrentDictionary<string, int>();
        var rechazadas = new ConcurrentDictionary<string, int>();
        var fallas = new ConcurrentBag<string>();

        void Anotar(string operacion, bool bien) => (bien ? aceptadas : rechazadas).AddOrUpdate(operacion, 1, (_, n) => n + 1);

        void Http(string operacion, RespuestaHttp r)
        {
            if ((int)r.Estado >= 500)
            {
                fallas.Add($"{operacion}: {(int)r.Estado} {r.Texto}");
            }

            Anotar(operacion, (int)r.Estado is >= 200 and < 300);
        }

        async Task UnaOperacionAsync(Random azar)
        {
            var producto = productos[azar.Next(productos.Count)];
            var almacen = almacenes[azar.Next(almacenes.Length)];
            var cantidad = azar.Next(1, 6);
            var tirada = azar.Next(100);
            if (tirada < 25)
            {
                var venta = await e.SalidaAsync(admin, producto, almacen, cantidad);
                Anotar("venta", venta.EsCorrecto);
            }
            else if (tirada < 45)
            {
                var recepcion = await e.EntradaAsync(admin, producto, almacen, cantidad, azar.Next(1, 40));
                Anotar("recepcion", recepcion.EsCorrecto);
            }
            else if (tirada < 55)
            {
                var sentido = azar.Next(2) == 0 ? 1 : -1;
                var alta = await e.PublicarAsync("/api/v1/inv/ajustes", admin, new { clase = "ajuste", almacenId = almacen, motivoId = motivo, observaciones = "PI-INV-05", lineas = new[] { new { conceptoId = producto, sentido, cantidad, costoUnitario = sentido > 0 ? 10m : (decimal?)null } } });
                Http("ajuste.solicitar", alta);
                if (alta.Estado == HttpStatusCode.Created)
                {
                    Http("ajuste.autorizar", await e.PublicarAsync($"/api/v1/inv/ajustes/{alta.Propiedad("id")}/autorizar", jefe, new { motivo = "PI-INV-05", version = 1 }));
                }
            }
            else if (tirada < 75)
            {
                var origen = new OrigenDocumento("ven.cotizacion_linea", Guid.NewGuid(), Guid.NewGuid());
                var r = await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().ReservarAsync(origen, Guid.Parse(producto), Guid.Parse(almacen), cantidad, null, true, CancellationToken.None));
                Anotar("reserva", r.EsCorrecto);
                if (r.EsCorrecto && r.Valor.CantidadReservada > 0)
                {
                    reservas.Add(origen);
                }
            }
            else if (tirada < 90)
            {
                if (reservas.TryTake(out var propia))
                {
                    var r = await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().LiberarReservaAsync(propia.Tipo, propia.DocumentoId, propia.LineaId, "PI-INV-05", CancellationToken.None));
                    Anotar("liberacion", r.EsCorrecto);
                }
            }
            else
            {
                var origen = almacen;
                var destino = almacenes.First(a => a != origen);
                var alta = await e.PublicarAsync("/api/v1/inv/traspasos", admin, new { almacenOrigenId = origen, almacenDestinoId = destino, motivo = "PI-INV-05", lineas = new[] { new { conceptoId = producto, cantidad } } });
                Http("traspaso.solicitar", alta);
                if (alta.Estado != HttpStatusCode.Created)
                {
                    return;
                }

                var id = alta.Propiedad("id");
                var autorizado = await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/autorizar", admin, new { version = 1 });
                Http("traspaso.autorizar", autorizado);
                if (autorizado.Estado != HttpStatusCode.OK)
                {
                    return;
                }

                var enviado = await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/enviar", admin, new { version = 2 });
                Http("traspaso.enviar", enviado);
                if (enviado.Estado != HttpStatusCode.OK)
                {
                    return;
                }

                var lineaId = enviado.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString();
                Http("traspaso.recibir", await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/recibir", admin, new { lineas = new[] { new { lineaId, cantidadRecibida = cantidad, cantidadDanada = 0 } }, version = 3 }));
            }
        }

        async Task Obrero(int numero)
        {
            var azar = new Random(SemillaPi05 + numero);
            for (var i = 0; i < OperacionesPi05 / ObrerosPi05; i++)
            {
                try
                {
                    await UnaOperacionAsync(azar);
                }
                catch (Exception ex)
                {
                    fallas.Add($"obrero {numero} operación {i}: {ex.GetType().Name} {ex.Message}");
                }
            }
        }

        await Task.WhenAll(Enumerable.Range(0, ObrerosPi05).Select(Obrero));

        var resumen = $"semilla {SemillaPi05}; aceptadas: {string.Join(", ", aceptadas.OrderBy(x => x.Key).Select(x => $"{x.Key}={x.Value}"))}; rechazadas: {string.Join(", ", rechazadas.OrderBy(x => x.Key).Select(x => $"{x.Key}={x.Value}"))}";

        // Ningún 500 ni excepción (un rechazo de regla o un 409 reintentable es legítimo).
        Assert.True(fallas.IsEmpty, $"{resumen}{Environment.NewLine}{string.Join(Environment.NewLine, fallas.Take(10))}");
        Assert.True(aceptadas.GetValueOrDefault("venta") > 0 && aceptadas.GetValueOrDefault("recepcion") > 0 && aceptadas.GetValueOrDefault("reserva") > 0 && aceptadas.GetValueOrDefault("traspaso.recibir") > 0 && aceptadas.GetValueOrDefault("ajuste.autorizar") > 0, resumen);

        // Saldo = suma de movimientos y reservado = suma de reservas vigentes, por concepto y almacén (BR-INV-002, BR-INV-004).
        await e.AssertSaldosIgualesALosMovimientosAsync();

        // Disponible >= 0 en almacenes sin negativos permitidos (BR-INV-006).
        Assert.Equal(0, await e.ContarAsync("inv_saldo", "existencia - reservado < 0"));
        Assert.Equal(0, await e.ContarAsync("inv_saldo", "existencia < 0"));
    }

    [Fact(Timeout = 240_000)]
    public async Task PI_INV_06_devolucion_a_proveedor_sale_referida_a_la_recepcion_y_se_limita_por_lo_recibido_menos_lo_devuelto()
    {
        var m = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        var r = await m.RecibidaAsync(5m, 100m, "FAC-PI6");
        Assert.Equal(5m, await e.ExistenciaAsync(m.Producto, m.Almacen));

        // Devolución de 2: salida referida a la recepción.
        var primera = await m.DevolverAsync(m.Admin, MarcoDeCompras.CuerpoDeDevolucion(Guid.CreateVersion7(), r.Recepcion, r.RecepcionLinea, 2m, m.Motivo));
        Assert.Equal(HttpStatusCode.Created, primera.Estado);
        var linea = primera.Cuerpo.GetProperty("lineas")[0];
        Assert.Equal(r.RecepcionLinea, linea.GetProperty("recepcionLineaId").GetString());
        var movimiento = linea.GetProperty("movimientoId").GetString();
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", $"id = UUID_TO_BIN('{movimiento}') AND sentido = -1 AND cantidad = 2 AND origen_tipo = 'com.devolucion_linea'"));
        Assert.Equal(1, await e.ContarAsync("com_devolucion_linea", $"recepcion_linea_id = UUID_TO_BIN('{r.RecepcionLinea}') AND cantidad = 2"));
        Assert.Equal(3m, await e.ExistenciaAsync(m.Producto, m.Almacen));

        // Una segunda devolución de 4 pasa el tope: 5 recibidas, 2 devueltas, 3 devolvibles.
        var segunda = await m.DevolverAsync(m.Admin, MarcoDeCompras.CuerpoDeDevolucion(Guid.CreateVersion7(), r.Recepcion, r.RecepcionLinea, 4m, m.Motivo));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, segunda.Estado);
        Assert.Equal("BR-COM-003", segunda.Codigo);
        var tope = segunda.Cuerpo.GetProperty("lineas")[0];
        Assert.Equal((5m, 2m, 3m), (tope.GetProperty("recibida").GetDecimal(), tope.GetProperty("devuelta").GetDecimal(), tope.GetProperty("devolvible").GetDecimal()));

        // Nada se movió con el rechazo: existencia final 3 y una sola salida de devolución.
        Assert.Equal(3m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "origen_tipo = 'com.devolucion_linea'"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    private static async Task<decimal> TransitoAsync(EscenarioDeSesion e, string token, string almacen, string concepto) =>
        (await e.ObtenerAsync($"/api/v1/inv/saldos?almacenId={almacen}&conceptoId={concepto}", token)).Cuerpo.GetProperty("datos")[0].GetProperty("enTransito").GetDecimal();

    private static Task<decimal> SumaDeMovimientosAsync(EscenarioDeSesion e, string concepto, string almacen) =>
        e.ConsultarEscalarAsync<decimal>($"SELECT COALESCE(SUM(sentido * cantidad), 0) FROM inv_movimiento WHERE concepto_id = UUID_TO_BIN('{concepto}') AND almacen_id = UUID_TO_BIN('{almacen}')");
}
