using Microsoft.Extensions.DependencyInjection;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>SPEC-FIN-002 §5.1 (IT-394, US-FIN-011a): el contrato IPorPagar con una sesion real. Datos ficticios; literales propios.</summary>
public sealed class PorPagarPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 60_000)]
    public async Task CP_FIN_002_el_contrato_congelado_tiene_estas_firmas_permisos_y_eventos()
    {
        await Task.CompletedTask;
        Assert.Equal(
            ["CancelarAsync", "ConsultarAsync", "RegistrarDocumentoAsync", "RegistrarSaldoFavorAsync"],
            typeof(IPorPagar).GetMethods().Select(m => m.Name).Order(StringComparer.Ordinal));
        Assert.Equal(
            ["proveedorId", "origen", "folioProveedor", "fechaDocumento", "vence", "importe", "moneda", "cancelacion"],
            typeof(IPorPagar).GetMethod("RegistrarDocumentoAsync")!.GetParameters().Select(p => p.Name));
        Assert.Equal(typeof(DateOnly), typeof(IPorPagar).GetMethod("RegistrarDocumentoAsync")!.GetParameters()[3].ParameterType);
        Assert.Equal(["proveedorId", "origen", "importe", "cancelacion"], typeof(IPorPagar).GetMethod("RegistrarSaldoFavorAsync")!.GetParameters().Select(p => p.Name));
        Assert.Equal("fin.cxp.administrar", PermisosDeFinanzas.CxpAdministrar);
        Assert.Equal("fin.cxp.autorizar_reversa", PermisosDeFinanzas.CxpAutorizarReversa);
        Assert.Equal("fin.cxp.consultar", PermisosDeFinanzas.CxpConsultar);
        Assert.Equal("fin.documento_pagar.registrado", EventosDeFinanzas.DocumentoPagarRegistrado);
        Assert.Equal("fin.documento_pagar.cancelado", EventosDeFinanzas.DocumentoPagarCancelado);
        Assert.Equal("fin.documento_pagar.programado", EventosDeFinanzas.DocumentoPagarProgramado);
        Assert.Equal("fin.saldo_favor_proveedor.movido", EventosDeFinanzas.SaldoFavorProveedorMovido);
        Assert.Equal("fin.por_pagar.proveedor_no_valido", Plataforma.Finanzas.Dominio.ErroresFinanzas.PorPagarProveedorNoValido);
        Assert.Equal("fin.por_pagar.origen_con_datos_distintos", Plataforma.Finanzas.Dominio.ErroresFinanzas.PorPagarOrigenConDatosDistintos);
        Assert.Equal("fin.por_pagar.con_aplicaciones", Plataforma.Finanzas.Dominio.ErroresFinanzas.PorPagarConAplicaciones);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_V1B_11_el_documento_nace_abierto_idempotente_por_origen_con_bitacora_y_evento()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioCxpAsync("admin");
        var proveedor = await e.ProveedorAsync(admin, "Proveedor Ficticio Uno");
        var origen = new OrigenDeOperacion("com.documento_proveedor", Guid.CreateVersion7());

        var creado = await e.RegistrarAsync(admin, proveedor, 1500.50m, origen, "FAC-77", vence: PorPagarEscenario.Base.AddDays(15));
        Assert.True(creado.EsCorrecto, creado.Error?.Codigo);
        Assert.Equal(1500.50m, creado.Valor.Saldo);
        Assert.Equal("abierto", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM fin_documento_pagar WHERE id = UUID_TO_BIN('{creado.Valor.DocumentoPorPagarId}')"));
        Assert.Equal("2026-01-25", await e.ConsultarEscalarAsync<string>($"SELECT DATE_FORMAT(vence, '%Y-%m-%d') FROM fin_documento_pagar WHERE id = UUID_TO_BIN('{creado.Valor.DocumentoPorPagarId}')"));

        var repetido = await e.RegistrarAsync(admin, proveedor, 1500.50m, origen, "FAC-77", vence: PorPagarEscenario.Base.AddDays(15));
        Assert.Equal(creado.Valor.DocumentoPorPagarId, repetido.Valor.DocumentoPorPagarId);
        Assert.Equal(1, await e.ContarAsync("fin_documento_pagar"));
        foreach (var distinto in new[] { await e.RegistrarAsync(admin, proveedor, 1500.51m, origen, "FAC-77", vence: PorPagarEscenario.Base.AddDays(15)), await e.RegistrarAsync(admin, proveedor, 1500.50m, origen, "FAC-78", vence: PorPagarEscenario.Base.AddDays(15)),
            await e.RegistrarAsync(admin, proveedor, 1500.50m, origen, "FAC-77", vence: PorPagarEscenario.Base.AddDays(16)) })
        {
            Assert.Equal("fin.por_pagar.origen_con_datos_distintos", distinto.Error!.Codigo);
        }

        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'fin_documento_pagar' AND accion = 'crear'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.documento_pagar.registrado'"));
        Assert.Equal(1, await e.ContarAsync("fin_proveedor_candado"));
        var consulta = await e.ComoAsync(admin, async s => Plataforma.Compartido.Resultado.Correcto(await s.GetRequiredService<IPorPagar>().ConsultarAsync(origen, CancellationToken.None)));
        Assert.Equal(new PorPagarConsultado(creado.Valor.DocumentoPorPagarId, 1500.50m, 1500.50m, "abierto"), consulta.Valor);
        await e.AssertSaldosIgualesAlLibroAsync();
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_V1B_11_datos_invalidos_y_proveedor_no_valido_no_guardan_nada()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioCxpAsync("admin");
        var proveedor = await e.ProveedorAsync(admin, "Proveedor Ficticio Dos");
        var cliente = await e.ClienteAsync(admin, "Solo Cliente Ficticio");
        var b = PorPagarEscenario.Base;

        Assert.Equal("core.datos_invalidos", (await e.RegistrarAsync(admin, proveedor, 0m)).Error!.Codigo);
        Assert.Equal("core.datos_invalidos", (await e.RegistrarAsync(admin, proveedor, -5m)).Error!.Codigo);
        Assert.Equal("core.datos_invalidos", (await e.RegistrarAsync(admin, proveedor, 10.001m)).Error!.Codigo);
        Assert.Equal("core.datos_invalidos", (await e.RegistrarAsync(admin, proveedor, 10m, fecha: b, vence: b.AddDays(-1))).Error!.Codigo);
        Assert.Equal("core.datos_invalidos", (await e.RegistrarAsync(admin, proveedor, 10m, moneda: "USD")).Error!.Codigo);
        Assert.Equal("core.datos_invalidos", (await e.RegistrarAsync(admin, proveedor, 10m, folio: " ")).Error!.Codigo);
        Assert.Equal("core.datos_invalidos", (await e.RegistrarAsync(admin, proveedor, 10m, new OrigenDeOperacion("", Guid.CreateVersion7()))).Error!.Codigo);
        Assert.Equal("fin.por_pagar.proveedor_no_valido", (await e.RegistrarAsync(admin, cliente, 10m)).Error!.Codigo);
        Assert.Equal("fin.por_pagar.proveedor_no_valido", (await e.RegistrarAsync(admin, Guid.CreateVersion7().ToString(), 10m)).Error!.Codigo);
        // El mismo dia (vence = fecha) es valido.
        Assert.True((await e.RegistrarAsync(admin, proveedor, 10m, fecha: b, vence: b)).EsCorrecto);
        Assert.Equal(1, await e.ContarAsync("fin_documento_pagar"));
    }

    [Fact(Timeout = 120_000)]
    public async Task RP_FIN_05_cancelar_solo_sin_aplicaciones_vigentes()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioCxpAsync("admin");
        var proveedor = await e.ProveedorAsync(admin, "Proveedor Ficticio Tres");
        var libre = new OrigenDeOperacion("com.documento_proveedor", Guid.CreateVersion7());
        var pagado = new OrigenDeOperacion("com.documento_proveedor", Guid.CreateVersion7());
        var idLibre = (await e.RegistrarAsync(admin, proveedor, 300m, libre)).Valor.DocumentoPorPagarId;
        var idPagado = (await e.RegistrarAsync(admin, proveedor, 300m, pagado)).Valor.DocumentoPorPagarId;
        await e.AplicarComoPagoAsync(idPagado, 100m);

        var rechazada = await e.CancelarAsync(admin, pagado);
        Assert.Equal("fin.por_pagar.con_aplicaciones", rechazada.Error!.Codigo);
        Assert.Equal(200m, await e.ConsultarEscalarAsync<decimal>($"SELECT saldo FROM fin_documento_pagar WHERE id = UUID_TO_BIN('{idPagado}')"));
        Assert.Equal("abierto", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM fin_documento_pagar WHERE id = UUID_TO_BIN('{idPagado}')"));

        // Un pago revertido (fila de reversa compensatoria) deja de ser una aplicacion vigente: el signo de la reversa cuenta (BR-FIN-004).
        var revertido = new OrigenDeOperacion("com.documento_proveedor", Guid.CreateVersion7());
        var idRevertido = (await e.RegistrarAsync(admin, proveedor, 300m, revertido)).Valor.DocumentoPorPagarId;
        await e.AplicarComoPagoAsync(idRevertido, 100m);
        await e.RevertirComoReversaAsync(idRevertido);
        Assert.True((await e.CancelarAsync(admin, revertido)).Valor.Cancelado);
        Assert.Equal(1, await e.ContarAsync("fin_pago_proveedor_aplicacion", $"tipo = 'cancelacion' AND importe = 300 AND documento_pagar_id = UUID_TO_BIN('{idRevertido}')"));

        Assert.True((await e.CancelarAsync(admin, libre)).Valor.Cancelado);
        Assert.Equal("cancelado", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM fin_documento_pagar WHERE id = UUID_TO_BIN('{idLibre}')"));
        Assert.Equal(0m, await e.ConsultarEscalarAsync<decimal>($"SELECT saldo FROM fin_documento_pagar WHERE id = UUID_TO_BIN('{idLibre}')"));
        Assert.Equal(1, await e.ContarAsync("fin_pago_proveedor_aplicacion", $"tipo = 'cancelacion' AND importe = 300 AND documento_pagar_id = UUID_TO_BIN('{idLibre}')"));
        Assert.True((await e.CancelarAsync(admin, libre)).Valor.Cancelado);
        Assert.Equal(1, await e.ContarAsync("fin_pago_proveedor_aplicacion", $"tipo = 'cancelacion' AND documento_pagar_id = UUID_TO_BIN('{idLibre}')"));
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.documento_pagar.cancelado'"));
        Assert.Equal("core.no_existe", (await e.CancelarAsync(admin, new OrigenDeOperacion("com.documento_proveedor", Guid.CreateVersion7()))).Error!.Codigo);
        await e.AssertSaldosIgualesAlLibroAsync();
    }

    [Fact(Timeout = 120_000)]
    public async Task FR_FIN_008_el_saldo_a_favor_es_idempotente_y_se_cancela_solo_sin_aplicaciones()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioCxpAsync("admin");
        var proveedor = await e.ProveedorAsync(admin, "Proveedor Ficticio Cuatro");
        var cliente = await e.ClienteAsync(admin, "Cliente Ficticio Dos");
        var origen = new OrigenDeOperacion("com.nota_credito_proveedor", Guid.CreateVersion7());
        Task<Plataforma.Compartido.Resultado<SaldoFavorProveedorRegistrado>> Registrar(string p, decimal importe) =>
            e.ComoAsync(admin, s => s.GetRequiredService<IPorPagar>().RegistrarSaldoFavorAsync(Guid.Parse(p), origen, importe, CancellationToken.None));

        var primero = await Registrar(proveedor, 80m);
        Assert.True(primero.EsCorrecto);
        Assert.Equal(primero.Valor.SaldoFavorId, (await Registrar(proveedor, 80m)).Valor.SaldoFavorId);
        Assert.Equal("fin.por_pagar.origen_con_datos_distintos", (await Registrar(proveedor, 81m)).Error!.Codigo);
        Assert.Equal("fin.por_pagar.proveedor_no_valido", (await Registrar(cliente, 80m)).Error!.Codigo);
        Assert.Equal("core.datos_invalidos", (await Registrar(proveedor, 0m)).Error!.Codigo);
        Assert.Equal(1, await e.ContarAsync("fin_saldo_favor_proveedor"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.saldo_favor_proveedor.movido'"));
        Assert.Equal(0, await e.ContarAsync("fin_saldo_favor"));

        var documento = await e.DocumentoAsync(admin, proveedor, 500m, "F-9", PorPagarEscenario.Base.AddDays(5));
        await e.EjecutarAsync(
            "INSERT INTO fin_saldo_favor_proveedor_aplicacion (id, empresa_id, saldo_favor_id, documento_pagar_id, importe, operacion_id, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), empresa_id, id, UUID_TO_BIN('{documento}'), 30, UUID_TO_BIN(UUID()), UTC_TIMESTAMP(3) FROM fin_saldo_favor_proveedor");
        Assert.Equal("fin.por_pagar.con_aplicaciones", (await e.CancelarAsync(admin, origen)).Error!.Codigo);
        await e.EjecutarAsync("INSERT INTO fin_saldo_favor_proveedor_aplicacion (id, empresa_id, saldo_favor_id, documento_pagar_id, importe, compensa_a_id, operacion_id, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), empresa_id, saldo_favor_id, documento_pagar_id, importe, id, UUID_TO_BIN(UUID()), UTC_TIMESTAMP(3) FROM fin_saldo_favor_proveedor_aplicacion WHERE compensa_a_id IS NULL");
        Assert.True((await e.CancelarAsync(admin, origen)).Valor.Cancelado);
        Assert.Equal("cancelado", await e.ConsultarEscalarAsync<string>("SELECT estado FROM fin_saldo_favor_proveedor"));
        Assert.Equal(0m, await e.ConsultarEscalarAsync<decimal>("SELECT saldo FROM fin_saldo_favor_proveedor"));
        Assert.Equal(1, await e.ContarAsync("fin_saldo_favor_proveedor"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_V1B_11_dos_registros_simultaneos_del_mismo_origen_dejan_un_solo_documento()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioCxpAsync("admin");
        var proveedor = await e.ProveedorAsync(admin, "Proveedor Ficticio Cinco");
        var origen = new OrigenDeOperacion("com.documento_proveedor", Guid.CreateVersion7());
        var resultados = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => e.RegistrarAsync(admin, proveedor, 99m, origen, "F-C")));
        Assert.All(resultados, r => Assert.True(r.EsCorrecto, r.Error?.Codigo));
        Assert.Single(resultados.Select(r => r.Valor.DocumentoPorPagarId).Distinct());
        Assert.Equal(1, await e.ContarAsync("fin_documento_pagar"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.documento_pagar.registrado'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_V1B_11_el_contrato_exige_la_transaccion_de_quien_lo_llama()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        _ = await e.UsuarioCxpAsync("admin");
        await Assert.ThrowsAsync<InvalidOperationException>(() => e.EnOperacionAsync(s => s.GetRequiredService<IPorPagar>().CancelarAsync(new OrigenDeOperacion("x.y", Guid.CreateVersion7()), CancellationToken.None)));
    }

    [Fact(Timeout = 120_000)]
    public async Task RP_FIN_05_dos_cancelaciones_simultaneas_del_mismo_origen_dejan_una_sola_fila_de_cancelacion()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioCxpAsync("admin");
        var proveedor = await e.ProveedorAsync(admin, "Proveedor Ficticio Seis");
        var origen = new OrigenDeOperacion("com.documento_proveedor", Guid.CreateVersion7());
        var id = (await e.RegistrarAsync(admin, proveedor, 120m, origen)).Valor.DocumentoPorPagarId;
        var resultados = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => e.CancelarAsync(admin, origen)));
        Assert.All(resultados, r => Assert.True(r.EsCorrecto && r.Valor.Cancelado, r.Error?.Codigo));
        Assert.Equal(1, await e.ContarAsync("fin_pago_proveedor_aplicacion", $"tipo = 'cancelacion' AND documento_pagar_id = UUID_TO_BIN('{id}')"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.documento_pagar.cancelado'"));
        await e.AssertSaldosIgualesAlLibroAsync();
    }
}
