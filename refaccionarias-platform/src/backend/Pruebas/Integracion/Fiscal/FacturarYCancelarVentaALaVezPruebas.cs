using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// CP-FIS-68 (SPEC-FIS-001 §6.1 punto 7): facturar y cancelar la venta a la vez, 50 veces; nunca una venta cancelada con factura viva. La venta es de contado y cobrada, así que se
/// cancela como lo hace POS: por <see cref="ICancelacionDeVentas"/> dentro de su transacción, con el importe reembolsado. Factura por HTTP. Códigos escritos aquí (L4).
/// </summary>
public sealed class FacturarYCancelarVentaALaVezPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const int Rondas = 50;

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_68_facturar_y_cancelar_la_venta_a_la_vez_50_veces_nunca_deja_una_venta_cancelada_con_factura_viva()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var cajero = await EscenarioCatalogo.UsuarioAsync(e, "cajero-68", [.. EscenarioVentas.Todos, "ven.venta.cancelar"]);
        var gerente = await EscenarioCatalogo.UsuarioAsync(e, "gerente-68", ["ven.cancelacion.autorizar"]);
        var motivo = EscenarioVentas.NuevoId();
        await e.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{motivo}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'CANC68', 'Motivo CANC68', 'cancelacionVenta', 1, UTC_TIMESTAMP(3))");
        var gananFacturas = 0;
        var gananCancelaciones = 0;

        for (var ronda = 0; ronda < Rondas; ronda++)
        {
            var documento = await m.VentaCobradaAsync();
            var version = await m.VersionAsync(documento);
            var total = await e.ConsultarEscalarAsync<decimal>($"SELECT total FROM ven_documento WHERE id = UUID_TO_BIN('{documento}')");
            var comando = new CancelarVentaComando(Guid.Parse(documento), Guid.CreateVersion7(), Guid.Parse(motivo), "CP-FIS-68", null, version, total, null);
            Task<Resultado<VentaCancelada>> Cancelar(CancelarVentaComando c, IServiceProvider s) => s.GetRequiredService<ICancelacionDeVentas>().CancelarAsync(c, CancellationToken.None);

            // La autorización se pide y se aprueba antes, para que la carrera sea contra la cancelación completa.
            var (_, solicitud) = await e.ConAutorizacionAsync(cajero, s => Cancelar(comando, s));
            Assert.NotNull(solicitud);
            var aprobada = await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud.SolicitudId}/aprobar", gerente, new { motivo = "Autorizado en CP-FIS-68" });
            Assert.True(aprobada.Estado == HttpStatusCode.OK, aprobada.Texto);
            var autorizado = comando with { AutorizacionId = solicitud.SolicitudId };

            // Desfases alternados (0 a 96 ms) para que las dos partes lleguen primero en alguna ronda.
            var desfase = TimeSpan.FromMilliseconds(ronda / 2 * 4);
            var comprobante = Guid.CreateVersion7();
            var factura = Task.Run(async () =>
            {
                await Task.Delay(ronda % 2 == 0 ? TimeSpan.Zero : desfase);
                return await m.FacturarAsync(documento, comprobante, version: version);
            });
            var cancelacion = Task.Run(async () =>
            {
                await Task.Delay(ronda % 2 == 0 ? desfase : TimeSpan.Zero);

                // Como el dueño de la transacción: ante un interbloqueo repite la operación completa.
                for (var intento = 1; ; intento++)
                {
                    try
                    {
                        return await e.ComoAsync(cajero, s => Cancelar(autorizado, s));
                    }
                    catch (MySqlException ex) when (intento < 5 && ex.ErrorCode is MySqlErrorCode.LockDeadlock or MySqlErrorCode.LockWaitTimeout)
                    {
                    }
                }
            });
            await Task.WhenAll(factura, cancelacion);
            var (f, c) = (await factura, await cancelacion);

            var detalle = $"ronda {ronda}: factura {f.Estado} {f.Texto} | cancelación {c.Error?.Codigo}";
            var facturada = f.Estado == HttpStatusCode.Created;
            Assert.True(facturada ^ c.EsCorrecto, detalle);
            var estado = await e.ConsultarEscalarAsync<string>($"SELECT estado FROM ven_documento WHERE id = UUID_TO_BIN('{documento}')");
            var vivas = await e.ContarAsync("fis_comprobante_documento", $"documento_venta_id = UUID_TO_BIN('{documento}') AND activo = 1");
            Assert.False(estado == "cancelado" && vivas > 0, "Venta cancelada con factura viva. " + detalle);
            if (facturada)
            {
                gananFacturas++;
                Assert.True(c.Error!.Codigo == "ven.documento.cancelacion_bloqueada", detalle);
                Assert.NotEqual("cancelado", estado);
                Assert.Equal(1, vivas);
            }
            else
            {
                gananCancelaciones++;
                Assert.True(f.Estado is HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity, detalle);
                Assert.True(f.Codigo is "fis.documento.cancelado" or "core.version_obsoleta", detalle);
                Assert.Equal("cancelado", estado);
                Assert.Equal(0, await e.ContarAsync("fis_comprobante_documento", $"documento_venta_id = UUID_TO_BIN('{documento}')"));
            }
        }

        Console.WriteLine($"CP-FIS-68: ganó la factura {gananFacturas}, ganó la cancelación {gananCancelaciones}");
        Assert.True(gananFacturas > 0 && gananCancelaciones > 0, $"La carrera no se ejercitó en los dos sentidos: {gananFacturas}/{gananCancelaciones}.");

        // La factura que pierde no deja comprobante ni cola a medias.
        Assert.Equal(gananFacturas, await e.ContarAsync("fis_comprobante"));
        Assert.Equal(gananFacturas, await e.ContarAsync("fis_cola"));
    }
}
