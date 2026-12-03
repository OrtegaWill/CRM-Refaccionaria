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

/// <summary>SPEC-FIN-001 §5.1 (IT-043, ciclo 1 del revisor): autorización de la reversa, saldo a favor reaplicado, documento devuelto y cancelado, y aislamiento por empresa.</summary>
public sealed class CorreccionesDeCicloUnoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private async Task<(EscenarioDeSesion E, string Admin, string Supervisor, string Cliente, string Motivo)> BaseAsync()
    {
        var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioFinAsync("admin");
        var supervisor = await e.UsuarioFinAsync("supervisor", PermisosDeFinanzas.AbonoAutorizarReversa);
        await e.SerieDeAbonosAsync(admin);
        var cliente = await e.LineaOkAsync(admin, await e.ClienteAsync(admin, "Cliente de correcciones"), 100_000m, 30);
        return (e, admin, supervisor, cliente, await e.MotivoDeReversaAsync(admin));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_004_la_reversa_rechaza_toda_autorizacion_que_no_sea_de_este_abono_este_importe_y_un_solo_uso()
    {
        var (e, admin, supervisor, cliente, motivo) = await BaseAsync();
        using var escenario = e;
        _ = await e.VentaConFolioAsync(admin, cliente, 900m, 1);
        var abono = (await e.AbonarAsync(admin, cliente, 400m)).Valor;
        var otroAbono = (await e.AbonarAsync(admin, cliente, 100m)).Valor;

        var alAzar = Guid.CreateVersion7();
        var deOtroAbono = await e.AutorizacionDeReversaAsync(admin, supervisor, otroAbono.Id);
        var deOtroImporte = await e.AutorizacionDeReversaAsync(admin, supervisor, abono.Id, valor: 399m);
        var yaUsada = await e.AutorizacionDeReversaAsync(admin, supervisor, abono.Id);
        var consumida = await e.ComoAsync(admin, s => s.GetRequiredService<IAutorizaciones>().ExigirAsync(
            new PeticionDeAutorizacion(PermisosDeFinanzas.AbonoAutorizarReversa, "fin.abono", abono.Id, 400m, UnidadDeValor.Importe, 0m, true, yaUsada), CancellationToken.None));
        Assert.True(consumida.EsCorrecto, consumida.Error?.Mensaje);

        foreach (var (nombre, autorizacion) in new[] { ("al azar", alAzar), ("de otro abono", deOtroAbono), ("de otro importe", deOtroImporte), ("ya usada", yaUsada) })
        {
            var r = await e.RevertirAsync(admin, abono.Id, motivo, autorizacion);
            Assert.True(r.Error?.Codigo == "core.autorizacion.no_valida", $"{nombre}: {r.Error?.Codigo ?? "se aceptó"}");
        }

        Assert.Equal("vigente", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM fin_abono WHERE id = UUID_TO_BIN('{abono.Id}')"));
        Assert.Equal(0, await e.ContarAsync("fin_abono_aplicacion", "tipo = 'reversa'"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.abono.revertido'"));
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{deOtroAbono}') AND estado = 'aprobada'"));

        // La buena se consume en la transacción de FIN, queda en el abono y en la bitácora de la reversa, y no sirve otra vez.
        var buena = await e.AutorizacionDeReversaAsync(admin, supervisor, abono.Id);
        var revertido = await e.RevertirAsync(admin, abono.Id, motivo, buena);
        Assert.True(revertido.EsCorrecto, revertido.Error?.Mensaje);
        Assert.Equal("usada", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM core_autorizacion WHERE id = UUID_TO_BIN('{buena}')"));
        Assert.Equal(1, await e.ContarAsync("fin_abono", $"id = UUID_TO_BIN('{abono.Id}') AND reversa_autorizacion_id = UUID_TO_BIN('{buena}')"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'fin_abono' AND accion = 'revertir' AND autorizacion_id = UUID_TO_BIN('{buena}')"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_FIN_004_aplicar_revertir_y_aplicar_de_nuevo_al_mismo_destino_consume_otra_vez_y_la_repeticion_viva_es_idempotente()
    {
        var (e, admin, _, cliente, _) = await BaseAsync();
        using var escenario = e;
        _ = await e.ComoAsync(admin, s => s.GetRequiredService<ISaldosFavor>().RegistrarAsync(Guid.Parse(cliente), new OrigenDeOperacion("ven.devolucion", Guid.CreateVersion7()), 50m, null, CancellationToken.None));
        var destino = new OrigenDeOperacion("ven.documento", Guid.CreateVersion7());
        Task<Resultado<SaldoFavorAplicado>> Aplicar(decimal importe) => e.ComoAsync(admin, s => s.GetRequiredService<ISaldosFavor>().AplicarAsync(Guid.Parse(cliente), destino, importe, CancellationToken.None));

        Assert.Equal(30m, (await Aplicar(20m)).Valor.SaldoRestante);
        Assert.Equal(30m, (await Aplicar(20m)).Valor.SaldoRestante); // repetición viva: no consume de nuevo
        Assert.Equal(1, await e.ContarAsync("fin_saldo_favor_aplicacion"));

        var revertida = await e.ComoAsync(admin, s => s.GetRequiredService<ISaldosFavor>().RevertirAplicacionAsync(destino, CancellationToken.None));
        Assert.Equal(20m, revertida.Valor.Revertido);
        Assert.Equal(50m, await e.ConsultarEscalarAsync<decimal>("SELECT saldo FROM fin_saldo_favor"));

        var otra = await Aplicar(20m);
        Assert.True(otra.EsCorrecto, otra.Error?.Mensaje);
        Assert.Equal(20m, otra.Valor.Aplicado);
        Assert.Equal(30m, otra.Valor.SaldoRestante);
        Assert.Equal(30m, await e.ConsultarEscalarAsync<decimal>("SELECT saldo FROM fin_saldo_favor"));
        Assert.Equal(3, await e.ContarAsync("fin_saldo_favor_aplicacion"));
        Assert.Equal(30m, (await Aplicar(20m)).Valor.SaldoRestante); // y esa nueva aplicación viva también es idempotente
        Assert.Equal(3, await e.ContarAsync("fin_saldo_favor_aplicacion"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_FIN_003_cancelar_un_documento_ya_devuelto_por_completo_lo_deja_cancelado_y_repetir_no_publica_otra_vez()
    {
        var (e, admin, _, cliente, _) = await BaseAsync();
        using var escenario = e;
        var venta = Guid.CreateVersion7();
        var doc = await e.VentaConFolioAsync(admin, cliente, 500m, 1, documento: venta);
        var devuelto = await e.ComoAsync(admin, s => s.GetRequiredService<ICredito>().ReducirSaldoDeDocumentoAsync(venta, 500m, new OrigenDeOperacion("ven.devolucion", Guid.CreateVersion7()), CancellationToken.None));
        Assert.Equal(500m, devuelto.Valor.Reducido);
        Assert.Equal("saldado", await e.ConsultarEscalarAsync<string>("SELECT estado FROM fin_documento_cobrar"));
        var origen = new OrigenDeOperacion("ven.cancelacion", Guid.CreateVersion7());

        var uno = await e.ComoAsync(admin, s => s.GetRequiredService<ICredito>().CancelarDocumentoPorCobrarAsync(venta, origen, CancellationToken.None));
        var eventos = await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.aplicacion.registrada'");
        var bitacora = await e.ContarAsync("core_bitacora", "entidad = 'fin_documento_cobrar' AND accion = 'cancelar'");
        var repetido = await e.ComoAsync(admin, s => s.GetRequiredService<ICredito>().CancelarDocumentoPorCobrarAsync(venta, origen, CancellationToken.None));

        Assert.True(uno.EsCorrecto, uno.Error?.Mensaje);
        Assert.Equal("cancelado", await e.ConsultarEscalarAsync<string>("SELECT estado FROM fin_documento_cobrar"));
        Assert.Equal(0m, uno.Valor.SaldoCancelado);
        Assert.Equal(0m, uno.Valor.ASaldoFavor);
        Assert.Equal(uno.Valor, repetido.Valor);
        Assert.Equal(2, eventos);
        Assert.Equal(1, bitacora);
        Assert.Equal(eventos, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.aplicacion.registrada'"));
        Assert.Equal(bitacora, await e.ContarAsync("core_bitacora", "entidad = 'fin_documento_cobrar' AND accion = 'cancelar'"));
        Assert.Equal(0m, await e.SaldoAsync(doc.DocumentoPorCobrarId));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_CORE_001_los_documentos_abonos_y_saldos_de_otra_empresa_no_se_ven_ni_se_tocan_por_ruta_ni_por_contrato()
    {
        var (e, admin, _, cliente, motivo) = await BaseAsync();
        using var escenario = e;
        var ajeno = Guid.CreateVersion7();
        var venta = Guid.CreateVersion7();
        var docAjeno = Guid.CreateVersion7();
        var abonoAjeno = Guid.CreateVersion7();
        var favorAjeno = Guid.CreateVersion7();
        var usoAjeno = Guid.CreateVersion7();
        var otraEmpresa = EscenarioDeSesion.OtraEmpresaId;
        var otraSucursal = EscenarioDeSesion.SucursalDeOtraEmpresaId;
        var destinoAjeno = Guid.CreateVersion7();
        await e.EjecutarAsync(
            "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, estado, nombre_busqueda, creado_en) "
            + $"VALUES (UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{otraEmpresa}'), 'moral', 'Ajeno', 'activo', 'ajeno', UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO fin_linea_credito (id, empresa_id, tercero_id, limite, dias_plazo, estado, creado_en) "
            + $"VALUES (UUID_TO_BIN('{Guid.CreateVersion7()}'), UUID_TO_BIN('{otraEmpresa}'), UUID_TO_BIN('{ajeno}'), 9000, 30, 'activa', UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO fin_documento_cobrar (id, empresa_id, sucursal_id, tercero_id, documento_venta_id, folio, fecha_documento, importe, saldo, vence, estado, creado_en) "
            + $"VALUES (UUID_TO_BIN('{docAjeno}'), UUID_TO_BIN('{otraEmpresa}'), UUID_TO_BIN('{otraSucursal}'), UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{venta}'), 'AJ-0001', CURDATE(), 500, 500, CURDATE(), 'abierto', UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO fin_saldo_favor (id, empresa_id, tercero_id, origen_tipo, origen_id, importe, saldo, creado_en) "
            + $"VALUES (UUID_TO_BIN('{favorAjeno}'), UUID_TO_BIN('{otraEmpresa}'), UUID_TO_BIN('{ajeno}'), 'ven.devolucion', UUID_TO_BIN('{Guid.CreateVersion7()}'), 60, 40, UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO fin_saldo_favor_aplicacion (id, empresa_id, saldo_favor_id, destino_tipo, destino_id, importe, creado_en) "
            + $"VALUES (UUID_TO_BIN('{usoAjeno}'), UUID_TO_BIN('{otraEmpresa}'), UUID_TO_BIN('{favorAjeno}'), 'ven.documento', UUID_TO_BIN('{destinoAjeno}'), 20, UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO fin_abono (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, tercero_id, importe, estado, creado_en) "
            + $"VALUES (UUID_TO_BIN('{abonoAjeno}'), UUID_TO_BIN('{otraEmpresa}'), UUID_TO_BIN('{otraSucursal}'), 'AJ-', 1, 'AJ-0001', UUID_TO_BIN('{ajeno}'), 100, 'vigente', UTC_TIMESTAMP(3))");
        var antes = (await e.VolcarAsync("fin_documento_cobrar")) + await e.VolcarAsync("fin_saldo_favor") + await e.VolcarAsync("fin_abono") + await e.VolcarAsync("fin_saldo_favor_aplicacion");

        // Por contrato, con la sesión de la empresa uno.
        var cancelar = await e.ComoAsync(admin, s => s.GetRequiredService<ICredito>().CancelarDocumentoPorCobrarAsync(venta, new OrigenDeOperacion("ven.cancelacion", venta), CancellationToken.None));
        Assert.Equal("fin.documento_cobrar.no_existe", cancelar.Error!.Codigo);
        var reducir = await e.ComoAsync(admin, s => s.GetRequiredService<ICredito>().ReducirSaldoDeDocumentoAsync(venta, 10m, new OrigenDeOperacion("ven.devolucion", Guid.CreateVersion7()), CancellationToken.None));
        Assert.Equal("fin.documento_cobrar.no_existe", reducir.Error!.Codigo);
        var revertir = await e.ReversaAutorizadaAsync(admin, admin, abonoAjeno, motivo);
        Assert.Equal("core.no_existe", revertir.Error!.Codigo);
        var aplicarAjeno = await e.AbonarAsync(admin, cliente, 10m, aplicaciones: [new AplicacionDeAbonoSolicitada(docAjeno, 10m)]);
        Assert.Equal("core.no_existe", aplicarAjeno.Error!.Codigo);
        var deClienteAjeno = await e.AbonarAsync(admin, ajeno.ToString(), 10m);
        Assert.Equal("fin.abono.cliente_no_valido", deClienteAjeno.Error!.Codigo);
        var favor = await e.ComoAsync(admin, s => s.GetRequiredService<ISaldosFavor>().AplicarAsync(ajeno, new OrigenDeOperacion("ven.documento", Guid.CreateVersion7()), 10m, CancellationToken.None));
        Assert.Equal("fin.saldo_favor.insuficiente", favor.Error!.Codigo);
        Assert.Equal(0m, Convert.ToDecimal(favor.Error.Datos!["disponible"]));
        var consulta = await e.ComoAsync(admin, async s => Resultado.Correcto(await s.GetRequiredService<ISaldosFavor>().ConsultarAsync(ajeno, CancellationToken.None)));
        Assert.Equal(0m, consulta.Valor.SaldoTotal);
        Assert.Empty(consulta.Valor.Saldos);
        var reversa = await e.ComoAsync(admin, s => s.GetRequiredService<ISaldosFavor>().RevertirAplicacionAsync(new OrigenDeOperacion("ven.documento", destinoAjeno), CancellationToken.None));
        Assert.Equal(0m, reversa.Valor.Revertido);

        // Por ruta.
        foreach (var ruta in new[] { $"/api/v1/fin/por-cobrar/{docAjeno}", $"/api/v1/fin/abonos/{abonoAjeno}", $"/api/v1/fin/por-cobrar/estado-cuenta/{ajeno}", $"/api/v1/fin/creditos/{ajeno}" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync(ruta, admin)).Estado);
        }

        foreach (var lista in new[] { "/api/v1/fin/por-cobrar", "/api/v1/fin/abonos", $"/api/v1/fin/saldos-favor?terceroId={cliente}" })
        {
            var r = await e.ObtenerAsync(lista, admin);
            Assert.Equal(HttpStatusCode.OK, r.Estado);
            Assert.DoesNotContain(docAjeno.ToString(), r.Texto, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(abonoAjeno.ToString(), r.Texto, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(favorAjeno.ToString(), r.Texto, StringComparison.OrdinalIgnoreCase);
        }

        var deAjeno = await e.ObtenerAsync($"/api/v1/fin/saldos-favor?terceroId={ajeno}", admin);
        Assert.DoesNotContain(favorAjeno.ToString(), deAjeno.Texto, StringComparison.OrdinalIgnoreCase);

        Assert.Equal(antes, (await e.VolcarAsync("fin_documento_cobrar")) + await e.VolcarAsync("fin_saldo_favor") + await e.VolcarAsync("fin_abono") + await e.VolcarAsync("fin_saldo_favor_aplicacion"));
    }
}
