using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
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
public sealed class ConcurrenciaAlAzarPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string YaResuelta = "core.autorizacion.transicion_invalida";

    [Fact(Timeout = 400_000)]
    public async Task AC_FIN_05_el_saldo_es_la_suma_de_los_movimientos_despues_de_una_corrida_al_azar_concurrente()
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

        var azar = new Random(20261202);
        var numero = 0;
        var inesperadas = new List<string>();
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
            for (var i = 0; i < 8; i++)
            {
                var cliente = clientes[azar.Next(clientes.Count)];
                var tipo = azar.Next(8);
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
                        lock (inesperadas)
                        {
                            inesperadas.Add(ex.GetType().Name + ": " + ex.Message);
                        }
                    }
                }));
            }

            await Task.WhenAll(tareas);
        }

        Assert.True(inesperadas.Count == 0, string.Join(Environment.NewLine, inesperadas));
        Assert.Equal(aprobadas.Count, aprobadas.Distinct().Count());
        Assert.All(yaResueltas, id => Assert.Contains(id, aprobadas));
        Assert.Equal(revertidos.Count, revertidos.Distinct().Count());
        await e.AssertSaldosIgualesALosMovimientosAsync();
        Assert.Equal(0, await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM fin_documento_cobrar WHERE saldo < 0 OR saldo > importe"));
        Assert.Equal(0, await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM fin_saldo_favor WHERE saldo < 0 OR saldo > importe"));
        Assert.True(await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM fin_abono_aplicacion") > 20, "La corrida debe haber movido dinero de verdad.");
        Assert.Equal(0, await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM fin_documento_cobrar WHERE estado = 'saldado' AND saldo <> 0"));
    }

    /// <summary>
    /// IT-1238: el cruce que a veces salía en la corrida al azar, aquí siempre. Dos reversas del mismo abono piden antes de que nadie apruebe: comparten la solicitud, la segunda
    /// aprobación recibe 409 y, reenviadas a la vez, solo una revierte.
    /// </summary>
    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_004_dos_reversas_del_mismo_abono_comparten_la_solicitud_y_solo_una_revierte()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioFinAsync("admin");
        await e.SerieDeAbonosAsync(admin);
        var supervisor = await e.UsuarioFinAsync("supervisor", PermisosDeFinanzas.AbonoAutorizarReversa);
        var motivo = await e.MotivoDeReversaAsync(admin);
        var cliente = await e.LineaOkAsync(admin, await e.ClienteAsync(admin, "Cliente de dos reversas"), 10_000m, 30);
        var documento = (await e.VentaConFolioAsync(admin, cliente, 500m, 1)).DocumentoPorCobrarId;
        var abono = Guid.CreateVersion7();
        Assert.True((await e.AbonarAsync(admin, cliente, 200m, abonoId: abono)).EsCorrecto);
        Assert.Equal(300m, await e.SaldoAsync(documento));

        Guid[] reversas = [Guid.CreateVersion7(), Guid.CreateVersion7()];
        var pedidas = await Task.WhenAll(reversas.Select(r => PedirReversaAsync(e, admin, abono, motivo, r)));
        var solicitud = pedidas[0].Solicitud!.SolicitudId;
        Assert.Equal(solicitud, pedidas[1].Solicitud!.SolicitudId);

        Assert.Equal(HttpStatusCode.OK, (await AprobarAsync(e, supervisor, solicitud)).Estado);
        var segunda = await AprobarAsync(e, supervisor, solicitud);
        Assert.Equal((HttpStatusCode.Conflict, YaResuelta), (segunda.Estado, segunda.Codigo));

        var resultados = await Task.WhenAll(reversas.Select(r => e.RevertirAsync(admin, abono, motivo, solicitud, r)));
        _ = Assert.Single(resultados, r => r.EsCorrecto);
        Assert.Equal("fin.abono.ya_revertido", Assert.Single(resultados, r => !r.EsCorrecto).Error!.Codigo);
        Assert.Equal(500m, await e.SaldoAsync(documento));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    /// <summary>
    /// IT-1238, la causa del 1213: repetir la reversa sin identificador buscaba la aprobada bloqueando el índice y después la llave primaria, al revés que quien la consume. Una conexión
    /// aparte la consume en los mismos dos pasos que el producto: con el orden único la reversa espera, la ve usada y pide otra; antes una de las dos moría.
    /// </summary>
    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_004_repetir_sin_identificador_no_se_bloquea_con_quien_consume_la_misma_autorizacion()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (admin, _, motivo, abono, solicitud) = await ReversaAprobadaAsync(e);

        await using var otra = new MySqlConnection(e.Cadena);
        await otra.OpenAsync();
        await using var transaccion = await otra.BeginTransactionAsync();
        await EjecutarAsync(otra, transaccion, $"SELECT id FROM core_autorizacion WHERE id = UUID_TO_BIN('{solicitud}') FOR UPDATE");
        var repetida = Task.Run(() => PedirReversaAsync(e, admin, abono, motivo, Guid.CreateVersion7()));
        await CandadoDelClientePruebas.EsperarBloqueadasAsync(e, 1);
        // El orden, sin depender del índice que elija el optimizador: quien espera la llave primaria no retiene ya ningún índice secundario de la tabla.
        Assert.Equal(0, await e.ConsultarEscalarAsync<long>(
            "SELECT COUNT(*) FROM performance_schema.data_locks WHERE OBJECT_SCHEMA = DATABASE() AND OBJECT_NAME = 'core_autorizacion' AND LOCK_TYPE = 'RECORD' AND INDEX_NAME <> 'PRIMARY'"));
        await EjecutarAsync(otra, transaccion, $"UPDATE core_autorizacion SET estado = 'usada', usada_en = {e.AhoraSql()} WHERE id = UUID_TO_BIN('{solicitud}')");
        await transaccion.CommitAsync();

        var (resultado, nueva) = await repetida.WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Null(resultado);
        Assert.NotEqual(solicitud, nueva!.SolicitudId);
        Assert.Equal("vigente", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM fin_abono WHERE id = UUID_TO_BIN('{abono}')"));
    }

    /// <summary>IT-1238: buscar sin bloqueo no abre un doble consumo. Las dos ven la misma aprobada y esperan por ella; solo una la usa y la otra pide una nueva.</summary>
    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_004_dos_operaciones_sin_identificador_no_consumen_la_misma_autorizacion()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (admin, _, _, abono, solicitud) = await ReversaAprobadaAsync(e);

        await using var otra = new MySqlConnection(e.Cadena);
        await otra.OpenAsync();
        await using var transaccion = await otra.BeginTransactionAsync();
        await EjecutarAsync(otra, transaccion, $"SELECT id FROM core_autorizacion WHERE id = UUID_TO_BIN('{solicitud}') FOR UPDATE");
        var tareas = Enumerable.Range(0, 2).Select(_ => Task.Run(() => e.ConAutorizacionAsync(admin, s => s.GetRequiredService<IAutorizaciones>().ExigirAsync(
            new PeticionDeAutorizacion(PermisosDeFinanzas.AbonoAutorizarReversa, "fin.abono", abono, 200m, UnidadDeValor.Importe, 0m, true), CancellationToken.None)))).ToArray();
        await CandadoDelClientePruebas.EsperarBloqueadasAsync(e, 2);
        await transaccion.RollbackAsync();

        var resultados = await Task.WhenAll(tareas).WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Equal(solicitud, Assert.Single(resultados, r => r.Resultado is not null).Resultado!.Valor);
        Assert.NotEqual(solicitud, Assert.Single(resultados, r => r.Solicitud is not null).Solicitud!.SolicitudId);
        Assert.Equal(1, await e.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'autorizacion' AND accion = 'usar' AND entidad_id = UUID_TO_BIN('{solicitud}')"));
    }

    /// <summary>
    /// IT-1238, la red: si aprobar pierde un bloqueo mutuo se repite solo y deja un solo efecto; con credenciales malas, el fallo cuenta una vez. La conexión aparte retiene a la persona que
    /// autoriza y después pide la solicitud; lleva más escrituras para que la base elija revertir la aprobación.
    /// </summary>
    [Theory(Timeout = 120_000)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BR_CORE_004_aprobar_se_repite_tras_un_bloqueo_mutuo_sin_duplicar_su_efecto(bool credencialesMalas)
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (admin, supervisor, motivo, abono) = await AbonoVigenteAsync(e);
        var solicitud = (await PedirReversaAsync(e, admin, abono, motivo, Guid.CreateVersion7())).Solicitud!.SolicitudId;

        await using var otra = new MySqlConnection(e.Cadena);
        await otra.OpenAsync();
        await using var transaccion = await otra.BeginTransactionAsync();
        for (var i = 0; i < 40; i++)
        {
            await EjecutarAsync(otra, transaccion, "UPDATE core_usuario SET version = version + 1 WHERE nombre_acceso = 'supervisor'");
        }

        object cuerpo = credencialesMalas ? new { motivo = "prueba", credenciales = new { nombreAcceso = "supervisor", contrasena = "mala" } } : new { motivo = "prueba" };
        var aprobacion = Task.Run(() => e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", credencialesMalas ? admin : supervisor, cuerpo));
        await CandadoDelClientePruebas.EsperarBloqueadasAsync(e, 1);
        await EjecutarAsync(otra, transaccion, $"SELECT id FROM core_autorizacion WHERE id = UUID_TO_BIN('{solicitud}') FOR UPDATE");
        await transaccion.RollbackAsync();

        var r = await aprobacion.WaitAsync(TimeSpan.FromSeconds(60));
        Assert.True(r.Estado == (credencialesMalas ? HttpStatusCode.Unauthorized : HttpStatusCode.OK), r.Texto);
        Assert.Equal(credencialesMalas ? 1 : 0, await e.ConsultarEscalarAsync<long>("SELECT intentos_fallidos FROM core_usuario WHERE nombre_acceso = 'supervisor'"));
        Assert.Equal(
            credencialesMalas ? 0 : 1,
            await e.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'autorizacion' AND accion = 'aprobar' AND entidad_id = UUID_TO_BIN('{solicitud}')"));
    }

    private static async Task<(string Admin, string Supervisor, string Motivo, Guid Abono)> AbonoVigenteAsync(EscenarioDeSesion e)
    {
        var admin = await e.UsuarioFinAsync("admin");
        await e.SerieDeAbonosAsync(admin);
        var supervisor = await e.UsuarioFinAsync("supervisor", PermisosDeFinanzas.AbonoAutorizarReversa);
        var motivo = await e.MotivoDeReversaAsync(admin);
        var cliente = await e.LineaOkAsync(admin, await e.ClienteAsync(admin, "Cliente del bloqueo mutuo"), 10_000m, 30);
        _ = await e.VentaConFolioAsync(admin, cliente, 500m, 1);
        var abono = Guid.CreateVersion7();
        Assert.True((await e.AbonarAsync(admin, cliente, 200m, abonoId: abono)).EsCorrecto);
        return (admin, supervisor, motivo, abono);
    }

    private static async Task<(string Admin, string Supervisor, string Motivo, Guid Abono, Guid Solicitud)> ReversaAprobadaAsync(EscenarioDeSesion e)
    {
        var (admin, supervisor, motivo, abono) = await AbonoVigenteAsync(e);
        var solicitud = (await PedirReversaAsync(e, admin, abono, motivo, Guid.CreateVersion7())).Solicitud!.SolicitudId;
        await e.AprobarAsync(supervisor, solicitud);
        return (admin, supervisor, motivo, abono, solicitud);
    }

    private static async Task EjecutarAsync(MySqlConnection conexion, MySqlTransaction transaccion, string orden)
    {
        await using var comando = new MySqlCommand(orden, conexion, transaccion);
        _ = await comando.ExecuteNonQueryAsync();
    }

    private static Task<(Resultado<AbonoRevertido>? Resultado, SolicitudDeAutorizacion? Solicitud)> PedirReversaAsync(EscenarioDeSesion e, string token, Guid abono, string motivo, Guid reversa) =>
        e.ConAutorizacionAsync(token, s => s.GetRequiredService<IAbonos>().RevertirAsync(
            abono, Guid.Parse(motivo), null, new OrigenDeOperacion("fin.abono", reversa), e.Reloj.Ahora, CancellationToken.None));

    private static Task<RespuestaHttp> AprobarAsync(EscenarioDeSesion e, string supervisor, Guid solicitud) =>
        e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", supervisor, new { motivo = "prueba" });
}
