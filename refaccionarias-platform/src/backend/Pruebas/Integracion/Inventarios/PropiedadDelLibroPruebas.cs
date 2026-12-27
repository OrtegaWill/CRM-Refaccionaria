using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// Propiedad del libro (SPEC-INV-001 §11, IT-031 criterio 3): después de una corrida al azar de operaciones concurrentes (entradas, salidas, reservas, consumos, liberaciones y
/// compensaciones, sobre varios productos y dos almacenes), el saldo es la suma de sus movimientos, lo reservado es la suma de las reservas activas pendientes, y el costo promedio
/// de cada movimiento coincide con el cálculo independiente del libro en el orden en que se aplicó. La semilla es fija: la prueba se repite igual.
/// </summary>
public sealed class PropiedadDelLibroPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 300_000)]
    public async Task BR_INV_002_despues_de_operaciones_al_azar_concurrentes_el_saldo_es_la_suma_de_los_movimientos_y_el_costo_cuadra()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var unidad = await e.UnidadAsync(admin);
        var almacenes = new[] { await e.AlmacenAsync(admin, "A1"), await e.AlmacenAsync(admin, "A2") };
        var productos = new List<string>();
        for (var i = 0; i < 4; i++)
        {
            productos.Add(await e.ProductoAsync(admin, unidad, "AZAR-" + i));
        }

        foreach (var p in productos)
        {
            foreach (var a in almacenes)
            {
                Assert.True((await e.EntradaAsync(admin, p, a, 20m, 10m + productos.IndexOf(p))).EsCorrecto);
            }
        }

        var movimientos = new ConcurrentBag<(Guid Id, int Sentido, string Producto, string Almacen, decimal Cantidad, string Compensa)>();
        var reservas = new ConcurrentBag<(OrigenDocumento Origen, string Producto, string Almacen)>();
        var resultados = new ConcurrentBag<string>();

        async Task Obrero(int semilla)
        {
            var azar = new Random(semilla);
            for (var i = 0; i < 25; i++)
            {
                var producto = productos[azar.Next(productos.Count)];
                var almacen = almacenes[azar.Next(almacenes.Length)];
                var cantidad = azar.Next(1, 6);
                switch (azar.Next(7))
                {
                    case 0:
                    case 1:
                        var entrada = await e.EntradaAsync(admin, producto, almacen, cantidad, azar.Next(1, 40) + (azar.Next(0, 10000) / 10000m));
                        if (entrada.EsCorrecto)
                        {
                            movimientos.Add((entrada.Valor[0].MovimientoId, 1, producto, almacen, cantidad, "salida_devolucion_proveedor"));
                        }

                        break;
                    case 2:
                    case 3:
                        var salida = await e.SalidaAsync(admin, producto, almacen, cantidad);
                        resultados.Add(salida.EsCorrecto ? "ok" : salida.Error!.Codigo);
                        if (salida.EsCorrecto)
                        {
                            movimientos.Add((salida.Valor[0].MovimientoId, -1, producto, almacen, cantidad, "entrada_devolucion_cliente"));
                        }

                        break;
                    case 4:
                        var origen = new OrigenDocumento("ven.cotizacion_linea", Guid.NewGuid(), Guid.NewGuid());
                        var reservada = await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().ReservarAsync(origen, Guid.Parse(producto), Guid.Parse(almacen), cantidad, null, true, CancellationToken.None));
                        if (reservada.EsCorrecto && reservada.Valor.CantidadReservada > 0)
                        {
                            reservas.Add((origen, producto, almacen));
                        }

                        break;
                    case 5:
                        if (reservas.TryTake(out var propia))
                        {
                            if (azar.Next(2) == 0)
                            {
                                var consumo = await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().ConsumirReservaAsync(propia.Origen, new OrigenDocumento("tal.entrega_refaccion", Guid.NewGuid(), Guid.NewGuid()), "salida_consumo_orden", 1m, CancellationToken.None));
                                if (consumo.EsCorrecto)
                                {
                                    movimientos.Add((consumo.Valor.MovimientoId, -1, propia.Producto, propia.Almacen, 1m, "entrada_devolucion_taller"));
                                    reservas.Add(propia);
                                }
                            }
                            else
                            {
                                _ = await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().LiberarReservaAsync(propia.Origen.Tipo, propia.Origen.DocumentoId, propia.Origen.LineaId, "Prueba", CancellationToken.None));
                            }
                        }

                        break;
                    default:
                        if (movimientos.TryTake(out var original))
                        {
                            var tipo = original.Compensa;
                            var comp = await e.ComoAsync(admin, s => s.GetRequiredService<IMovimientosPorDocumento>().CompensarAsync(original.Id, EscenarioInventarios.Linea("ven.devolucion_linea"), tipo, null, CancellationToken.None));
                            if (!comp.EsCorrecto)
                            {
                                // R26-1 (BR-INV-004): solo la compensación de una entrada, que es una salida, puede rechazarse por reservas; en la de una salida sigue siendo una falla.
                                var porReservas = original.Sentido > 0 && comp.Error!.Codigo == "inv.compensacion.afecta_reservas";
                                if (!porReservas)
                                {
                                    resultados.Add(comp.Error!.Codigo);
                                }
                            }
                        }

                        break;
                }
            }
        }

        await Task.WhenAll(Enumerable.Range(0, 6).Select(i => Obrero(1000 + i)));

        await e.AssertSaldosIgualesALosMovimientosAsync();

        // Todo lo que no es un error de regla esperado es una falla: un 500 o un bloqueo mutuo no es una regla.
        Assert.All(resultados.Where(r => r != "ok"), r => Assert.Contains(r, new[] { "BR-INV-006", "inv.compensacion.excede_original" }));

        // El costo de cada movimiento contra el cálculo independiente, producto por producto, en el orden de la secuencia.
        foreach (var p in productos)
        {
            var pasos = await LibroDeMovimientosPruebas.LeerLibroAsync(e, p);
            var esperado = CalculoIndependiente.Reproducir(pasos.Select(x => new CalculoIndependiente.Paso(x.Almacen, x.Sentido, x.Cantidad, x.Costo, x.Promedio)));
            Assert.Equal(esperado, pasos.Select(x => x.Promedio).ToList());
            Assert.Equal(esperado[^1], await e.CostoAsync(p));
        }
    }
}
