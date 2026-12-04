using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Catalogo.Contratos;
using Plataforma.Inventarios.Aplicacion;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// AC-INV-02 (FR-INV-004, BR-INV-002, NFR-INT-03): corrida al azar y concurrente de entradas, salidas, reservas, liberaciones y traspasos (completos, parciales y con
/// diferencia, en ambos sentidos); al final la verificación de saldos no encuentra diferencias. La semilla es fija; el orden entre obreros no. Datos ficticios.
/// </summary>
public sealed class PropiedadDelLibroConTraspasosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 300_000)]
    public async Task AC_INV_02_despues_de_una_corrida_al_azar_con_traspasos_cada_saldo_es_la_suma_de_sus_movimientos()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var solicita = await e.UsuarioConLimiteAsync("solicita", [PermisosDeInventarios.TraspasoSolicitar], null);
        var autoriza = await e.UsuarioConLimiteAsync("autoriza", [PermisosDeInventarios.TraspasoAutorizar], null);
        var recibe = await e.UsuarioConLimiteAsync("recibe", [PermisosDeInventarios.TraspasoRecibir, PermisosDeInventarios.ExistenciaConsultar, PermisosDeCatalogo.CostoConsultar], null);
        await e.SerieAsync(admin, "inv.traspaso");
        await e.SerieAsync(admin, "inv.ajuste");
        var unidad = await e.UnidadAsync(admin);
        var almacenes = new[] { await e.AlmacenAsync(admin, "A1"), await e.AlmacenAsync(admin, "A2") };
        var productos = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            var p = await e.ProductoAsync(admin, unidad, "TRAZAR-" + i);
            productos.Add(p);
            foreach (var a in almacenes)
            {
                Assert.True((await e.EntradaAsync(admin, p, a, 30m, 10m + i)).EsCorrecto);
            }
        }

        var rechazos = new ConcurrentBag<string>();
        var traspasos = new ConcurrentBag<string>();

        async Task Traspaso(Random azar, string producto, int desde, int cantidad)
        {
            var alta = await e.PublicarAsync("/api/v1/inv/traspasos", solicita, new { almacenOrigenId = almacenes[desde], almacenDestinoId = almacenes[1 - desde], motivo = "Al azar", lineas = new[] { new { conceptoId = producto, cantidad } } });
            Assert.True(alta.Estado == HttpStatusCode.Created, "AC-INV-02: " + alta.Texto);
            var ruta = "/api/v1/inv/traspasos/" + alta.Propiedad("id");
            var autorizado = await e.PublicarAsync(ruta + "/autorizar", autoriza, new { version = 1 });
            Assert.True(autorizado.Estado == HttpStatusCode.OK, "AC-INV-02: " + autorizado.Texto);
            var lineaId = autorizado.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString();
            var envio = await e.PublicarAsync(ruta + "/enviar", solicita, new { version = 2 });
            if (envio.Estado != HttpStatusCode.OK)
            {
                rechazos.Add(envio.Codigo!);
                return;
            }

            // Una de cada cuatro se queda en tránsito; las demás reciben todo o una parte, y la parte se cierra con diferencia o queda abierta.
            var suerte = azar.Next(4);
            if (suerte == 0)
            {
                traspasos.Add("en_transito");
                return;
            }

            var llega = suerte == 1 ? cantidad : azar.Next(1, cantidad);
            var recepcion = await e.PublicarAsync(ruta + "/recibir", recibe, new { lineas = new[] { new { lineaId, cantidadRecibida = llega, cantidadDanada = 0 } }, version = 3 });
            Assert.True(recepcion.Estado == HttpStatusCode.OK, "AC-INV-02: " + recepcion.Texto);
            if (suerte == 3)
            {
                var cierre = await e.PublicarAsync(ruta + "/cerrar", recibe, new { motivo = "Faltante de la prueba", version = 4 });
                Assert.True(cierre.Estado == HttpStatusCode.OK, "AC-INV-02: " + cierre.Texto);
            }

            traspasos.Add(suerte == 1 ? "completo" : suerte == 2 ? "parcial" : "con_diferencia");
        }

        async Task Obrero(int semilla)
        {
            var azar = new Random(semilla);
            for (var i = 0; i < 20; i++)
            {
                var producto = productos[azar.Next(productos.Count)];
                var lado = azar.Next(2);
                var cantidad = azar.Next(2, 7);
                switch (i % 4 == 0 ? 3 : azar.Next(4))
                {
                    case 0:
                        var entrada = await e.EntradaAsync(admin, producto, almacenes[lado], cantidad, azar.Next(1, 40));
                        Assert.True(entrada.EsCorrecto, "AC-INV-02: " + entrada.Error?.Codigo);
                        break;
                    case 1:
                        var salida = await e.SalidaAsync(admin, producto, almacenes[lado], cantidad);
                        if (!salida.EsCorrecto)
                        {
                            rechazos.Add(salida.Error!.Codigo);
                        }

                        break;
                    case 2:
                        var origen = new OrigenDocumento("ven.cotizacion_linea", Guid.NewGuid(), Guid.NewGuid());
                        var reserva = await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().ReservarAsync(origen, Guid.Parse(producto), Guid.Parse(almacenes[lado]), cantidad, null, true, CancellationToken.None));
                        if (reserva.EsCorrecto && azar.Next(2) == 0)
                        {
                            _ = await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().LiberarReservaAsync(origen.Tipo, origen.DocumentoId, origen.LineaId, "Prueba", CancellationToken.None));
                        }

                        break;
                    default:
                        await Traspaso(azar, producto, lado, cantidad);
                        break;
                }
            }
        }

        await Task.WhenAll(Enumerable.Range(0, 4).Select(i => Obrero(2000 + i)));

        // La corrida no es vacía: hubo traspasos que sí salieron del origen, de las cuatro clases.
        Assert.All(new[] { "en_transito", "completo", "parcial", "con_diferencia" }, clase => Assert.Contains(clase, traspasos));
        Assert.All(rechazos, r => Assert.Contains(r, new[] { "BR-INV-006", "inv.traspaso.cantidad_mayor_disponible" }));

        var verificacion = await e.EnOperacionAsync(s => s.GetRequiredService<TareasDeInventarios>().VerificarSaldosAsync(CancellationToken.None));
        Assert.True(verificacion.Sum(v => v.SaldosRevisados) >= productos.Count * almacenes.Length, "AC-INV-02: la verificación no revisó todos los saldos");
        Assert.Equal(0, verificacion.Sum(v => v.Diferencias));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }
}
