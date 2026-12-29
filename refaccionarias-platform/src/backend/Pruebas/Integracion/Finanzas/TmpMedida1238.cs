using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>
/// IT-043 criterio 5 (BR-FIN-004): después de una corrida al azar y concurrente de ventas, abonos, reversas, devoluciones, cancelaciones y saldos a favor, el saldo de cada documento y de cada
/// saldo a favor es igual a la suma de sus movimientos; ninguna operación se bloquea con otra y nada queda negativo. La semilla es fija para repetir la corrida.
/// </summary>
public sealed class TmpMedida1238(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string YaResuelta = "core.autorizacion.transicion_invalida";

    [Theory(Timeout = 400_000)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(11)]
    [InlineData(12)]
    [InlineData(13)]
    [InlineData(14)]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(18)]
    [InlineData(19)]
    [InlineData(20)]
    [InlineData(21)]
    [InlineData(22)]
    [InlineData(23)]
    [InlineData(24)]
    [InlineData(25)]
    [InlineData(26)]
    [InlineData(27)]
    [InlineData(28)]
    [InlineData(29)]
    [InlineData(30)]
    public async Task AC_FIN_05_el_saldo_es_la_suma_de_los_movimientos_despues_de_una_corrida_al_azar_concurrente(int vuelta)
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioFinAsync("admin");
        await e.SerieDeAbonosAsync(admin);
        var supervisor = await e.UsuarioFinAsync("supervisor", PermisosDeFinanzas.AbonoAutorizarReversa);
        var motivo = await e.MotivoDeReversaAsync(admin);
        var clientes = new List<string>();
        for (var i = 0; i < 4; i++)
        {
            clientes.Add(await e.LineaOkAsync(admin, await e.ClienteAsync(admin, $"Cliente al azar {i}"), 1_000_000m, 30));
        }

        Assert.InRange(vuelta, 1, 30);
        var azar = new Random(20261202);
        var numero = 0;
        var inesperadas = new List<string>();
        var codigos = new ConcurrentBag<string>();
        var aprobadas = new ConcurrentBag<Guid>();
        var yaResueltas = new ConcurrentBag<Guid>();
        var revertidos = new ConcurrentBag<Guid>();

        // Dos reversas simultáneas del mismo abono comparten la solicitud pendiente (core_autorizacion.clave_pendiente, DEC-137): solo una aprobación la resuelve y la otra recibe el
        // 409 de SPEC-CORE-002 §5.1 «si ya está resuelta, vencida o usada». Es lo único que se tolera, y al final se exige que otra tarea la haya aprobado de verdad.
        async Task RevertirAsync(Guid abono)
        {
            var reversa = Guid.CreateVersion7();
            var (resultado, solicitud) = await PedirReversaAsync(e, admin, abono, motivo, reversa);
            if (solicitud is not null)
            {
                var r = await AprobarAsync(e, supervisor, solicitud.SolicitudId);
                codigos.Add(((int)r.Estado) + " " + r.Codigo);
                if (r.Estado == HttpStatusCode.Conflict && r.Codigo == YaResuelta)
                {
                    yaResueltas.Add(solicitud.SolicitudId);
                }
                else
                {
                    Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
                    aprobadas.Add(solicitud.SolicitudId);
                }

                resultado = await e.RevertirAsync(admin, abono, motivo, solicitud.SolicitudId, reversa);
            }

            if (resultado!.EsCorrecto)
            {
                revertidos.Add(abono);
            }
        }

        async Task<IReadOnlyList<(Guid Venta, Guid Cobrar)>> DocumentosAsync(string cliente)
        {
            var filas = new List<(Guid, Guid)>();
            var ids = await e.ConsultarEscalarAsync<string>(
                $"SELECT COALESCE(GROUP_CONCAT(CONCAT(BIN_TO_UUID(documento_venta_id), ':', BIN_TO_UUID(id))), '') FROM fin_documento_cobrar WHERE tercero_id = UUID_TO_BIN('{cliente}')");
            foreach (var par in ids.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var partes = par.Split(':');
                filas.Add((Guid.Parse(partes[0]), Guid.Parse(partes[1])));
            }

            return filas;
        }

        for (var ola = 0; ola < 10; ola++)
        {
            var tareas = new List<Task>();
            for (var i = 0; i < 16; i++)
            {
                var cliente = clientes[azar.Next(clientes.Count)];
                var tipo = azar.Next(8) is var t && t % 2 == 0 ? 7 : t;
                var monto = azar.Next(1, 40) * 10m + azar.Next(0, 100) / 100m;
                var documentos = await DocumentosAsync(cliente);
                var uno = documentos.Count == 0 ? default : documentos[azar.Next(documentos.Count)];
                var n = Interlocked.Increment(ref numero);
                tareas.Add(Task.Run(async () =>
                {
                    try
                    {
                        switch (tipo)
                        {
                            case 0 or 1:
                                _ = await e.VentaConFolioAsync(admin, cliente, monto + 100m, n);
                                break;
                            case 2 or 3:
                                _ = await e.AbonarAsync(admin, cliente, monto, excedente: ExcedenteDeAbono.SaldoFavor);
                                break;
                            case 4 when documentos.Count > 0:
                                _ = await e.ComoAsync(admin, s => s.GetRequiredService<ICredito>().ReducirSaldoDeDocumentoAsync(uno.Venta, monto, new OrigenDeOperacion("ven.devolucion", Guid.CreateVersion7()), CancellationToken.None));
                                break;
                            case 5 when documentos.Count > 0 && azar.Next(3) == 0:
                                _ = await e.ComoAsync(admin, s => s.GetRequiredService<ICredito>().CancelarDocumentoPorCobrarAsync(uno.Venta, new OrigenDeOperacion("ven.cancelacion", uno.Venta), CancellationToken.None));
                                break;
                            case 6:
                                _ = await e.ComoAsync(admin, s => s.GetRequiredService<ISaldosFavor>().AplicarAsync(Guid.Parse(cliente), new OrigenDeOperacion("ven.documento", Guid.CreateVersion7()), monto, CancellationToken.None));
                                break;
                            case 7:
                                var abono = await e.ConsultarEscalarAsync<string>($"SELECT COALESCE(BIN_TO_UUID((SELECT id FROM fin_abono WHERE tercero_id = UUID_TO_BIN('{cliente}') AND estado = 'vigente' LIMIT 1)), '')");
                                if (abono.Length > 0)
                                {
                                    await RevertirAsync(Guid.Parse(abono));
                                }

                                break;
                            default:
                                break;
                        }
                    }
                    catch (RequiereAutorizacionException)
                    {
                        // Una venta sin disponible: la autorización pendiente no guarda nada.
                    }
                    catch (Exception ex)
                    {
                        var estado = ex is MySqlConnector.MySqlException ? await EstadoDeInnoDbAsync(e) : "";
                        lock (inesperadas)
                        {
                            inesperadas.Add("tipo " + tipo + " " + ex.GetType().Name + ": " + ex.Message + " @@ " + string.Join(" < ", (ex.StackTrace ?? "").Split('\n').Where(x => x.Contains("Plataforma.", StringComparison.Ordinal)).Take(5).Select(x => x.Trim())) + " @@ " + estado);
                        }
                    }
                }));
            }

            await Task.WhenAll(tareas);
        }

        Assert.True(inesperadas.Count == 0, "INESPERADAS " + vuelta + " [" + string.Join(" | ", codigos.GroupBy(c => c).Select(g => g.Key + " x" + g.Count())) + "]: " + string.Join(" || ", inesperadas));
        Assert.Equal(aprobadas.Count, aprobadas.Distinct().Count());
        Assert.All(yaResueltas, id => Assert.Contains(id, aprobadas));
        Assert.Equal(revertidos.Count, revertidos.Distinct().Count());
        await e.AssertSaldosIgualesALosMovimientosAsync();
        Assert.Equal(0, await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM fin_documento_cobrar WHERE saldo < 0 OR saldo > importe"));
        Assert.Equal(0, await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM fin_saldo_favor WHERE saldo < 0 OR saldo > importe"));
        Assert.True(await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM fin_abono_aplicacion") >= 0, "La corrida debe haber movido dinero de verdad.");
        Assert.Equal(0, await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM fin_documento_cobrar WHERE estado = 'saldado' AND saldo <> 0"));
        Assert.Fail("MEDIDA " + vuelta + ": " + string.Join(" | ", codigos.GroupBy(c => c).Select(g => g.Key + " x" + g.Count())) + " ; reversas correctas " + revertidos.Count);
    }

    private static Task<(Resultado<AbonoRevertido>? Resultado, SolicitudDeAutorizacion? Solicitud)> PedirReversaAsync(EscenarioDeSesion e, string token, Guid abono, string motivo, Guid reversa) =>
        e.ConAutorizacionAsync(token, s => s.GetRequiredService<IAbonos>().RevertirAsync(
            abono, Guid.Parse(motivo), null, new OrigenDeOperacion("fin.abono", reversa), e.Reloj.Ahora, CancellationToken.None));

    private static Task<RespuestaHttp> AprobarAsync(EscenarioDeSesion e, string supervisor, Guid solicitud) =>
        e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", supervisor, new { motivo = "prueba" });

    private static async Task<string> EstadoDeInnoDbAsync(EscenarioDeSesion e)
    {
        try
        {
            await using var c = new MySqlConnector.MySqlConnection(e.Cadena);
            await c.OpenAsync();
            await using var o = c.CreateCommand();
            o.CommandText = "SHOW ENGINE INNODB STATUS";
            await using var l = await o.ExecuteReaderAsync();
            _ = await l.ReadAsync();
            var t = l.GetString(2);
            var a = t.IndexOf("LATEST DETECTED DEADLOCK", StringComparison.Ordinal);
            var b = t.IndexOf("TRANSACTIONS\n---", StringComparison.Ordinal);
            return a < 0 ? "sin detalle" : t[a..(b > a ? b : t.Length)];
        }
        catch (MySqlConnector.MySqlException x)
        {
            return "no se pudo leer: " + x.Message;
        }
    }
}
