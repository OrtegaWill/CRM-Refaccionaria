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
/// IT-467, SPEC-REP-002 §5.1 y §6.2, CP-REP-57, BR-REP-001, BR-CORE-001 y BR-CORE-002: <see cref="IConsultasPorPagar"/> da por pagar por proveedor y antigüedad por pagar y por cobrar, con las cifras de los documentos
/// que las originan, solo de la empresa y las sucursales del alcance. Datos ficticios; los literales son propios (L4).
/// </summary>
public sealed class ConsultasPorPagarParaReportesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly DateOnly Corte = new(2026, 3, 20);
    private static readonly RangoDeAntiguedad[] Rangos = [new(1, 10), new(11, 30)];
    private static readonly AlcanceDeReporte UnaSucursal = new(EscenarioDeSesion.EmpresaId, [EscenarioDeSesion.SucursalId], null, false);
    private static readonly AlcanceDeReporte DosSucursales = new(EscenarioDeSesion.EmpresaId, [EscenarioDeSesion.SucursalId, EscenarioDeSesion.OtraSucursalId], null, false);
    private static readonly DateOnly Emision = new(2025, 12, 1);

    [Fact(Timeout = 60_000)]
    public async Task CP_REP_57_el_contrato_tiene_estas_firmas_y_estos_literales()
    {
        await Task.CompletedTask;
        Assert.Equal(["AntiguedadAsync", "PorPagarAsync"], typeof(IConsultasPorPagar).GetMethods().Select(m => m.Name).Order(StringComparer.Ordinal));
        Assert.Equal(["alcance", "corte", "rangos", "tipo", "cancelacion"], typeof(IConsultasPorPagar).GetMethod("AntiguedadAsync")!.GetParameters().Select(p => p.Name));
        Assert.Equal(["alcance", "hoy", "filtro", "cancelacion"], typeof(IConsultasPorPagar).GetMethod("PorPagarAsync")!.GetParameters().Select(p => p.Name));
        Assert.Equal("pagar", TiposDeAntiguedad.Pagar);
        Assert.Equal("cobrar", TiposDeAntiguedad.Cobrar);
        Assert.Equal(["TerceroId", "Tercero", "Saldo", "PorVencer", "PorRango", "FueraDeRango"], typeof(FilaDeAntiguedad).GetProperties().Select(p => p.Name));
        Assert.Equal(["ProveedorId", "Proveedor", "Documentos", "Saldo", "PorVencer", "Vencido", "DiasMaximo", "SaldoAFavor"], typeof(FilaDePorPagar).GetProperties().Select(p => p.Name));
    }

    private sealed record Datos(EscenarioDeSesion E, string Token, string Proveedor, string Cliente) : IDisposable
    {
        public void Dispose() => E.Dispose();
    }

    private static async Task<Guid> DocAsync(EscenarioDeSesion e, string token, string proveedor, decimal importe, string folio, DateOnly vence, DateOnly? fecha = null)
    {
        var r = await e.RegistrarAsync(token, proveedor, importe, folio: folio, fecha: fecha ?? Emision, vence: vence);
        Assert.True(r.EsCorrecto, r.Error?.Codigo);
        return r.Valor.DocumentoPorPagarId;
    }

    private static async Task<Datos> SembrarAsync(MySqlDesechable mysql, string ruta)
    {
        var e = await EscenarioFinanzas.CrearAsync(mysql, ruta);
        var admin = await e.UsuarioCxpAsync("admin");
        var proveedor = await e.ProveedorAsync(admin, "Proveedor Ficticio Antiguedad");
        // Por vencer (vence en el corte y un día después); 1, 10, 11 y 78 días de vencido: las fronteras de los rangos 1-10 y 11-30.
        _ = await DocAsync(e, admin, proveedor, 100.10m, "A1", new DateOnly(2026, 3, 21));
        _ = await DocAsync(e, admin, proveedor, 200.20m, "A2", new DateOnly(2026, 3, 20));
        _ = await DocAsync(e, admin, proveedor, 300.30m, "A3", new DateOnly(2026, 3, 19));
        var parcial = await DocAsync(e, admin, proveedor, 400.40m, "A4", new DateOnly(2026, 3, 10));
        await e.AplicarComoPagoAsync(parcial, 50.05m);
        _ = await DocAsync(e, admin, proveedor, 500.50m, "A5", new DateOnly(2026, 3, 9));
        _ = await DocAsync(e, admin, proveedor, 600.60m, "A6", new DateOnly(2026, 1, 1));
        // Saldado y cancelado no cuentan; el de otra sucursal solo con ella en el alcance; el emitido después del corte no entra a la antigüedad.
        var saldado = await DocAsync(e, admin, proveedor, 77.77m, "A7", new DateOnly(2026, 3, 1));
        await e.AplicarComoPagoAsync(saldado, 77.77m);
        await e.EjecutarAsync($"UPDATE fin_documento_pagar SET estado = 'saldado' WHERE id = UUID_TO_BIN('{saldado}')");
        var ajena = await DocAsync(e, admin, proveedor, 811.11m, "A8", new DateOnly(2026, 3, 15));
        await e.EjecutarAsync($"UPDATE fin_documento_pagar SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE id = UUID_TO_BIN('{ajena}')");
        _ = await DocAsync(e, admin, proveedor, 900.90m, "A9", new DateOnly(2026, 4, 1), new DateOnly(2026, 3, 25));
        _ = await e.ComoAsync(admin, s => s.GetRequiredService<IPorPagar>().RegistrarSaldoFavorAsync(
            Guid.Parse(proveedor), new OrigenDeOperacion("com.nota_credito_proveedor", Guid.CreateVersion7()), 33.33m, CancellationToken.None));

        var cliente = await e.ClienteAsync(admin, "Cliente Ficticio Antiguedad");
        _ = await e.LineaOkAsync(admin, cliente, 100_000m, 30);
        var d1 = await e.VentaConFolioAsync(admin, cliente, 100.01m, 1);
        var d2 = await e.VentaConFolioAsync(admin, cliente, 200.02m, 2);
        await e.EjecutarAsync($"UPDATE fin_documento_cobrar SET vence = '2026-03-19', fecha_documento = '2026-03-01' WHERE id = UUID_TO_BIN('{d1.DocumentoPorCobrarId}')");
        await e.EjecutarAsync($"UPDATE fin_documento_cobrar SET vence = '2026-02-01', fecha_documento = '2026-01-15' WHERE id = UUID_TO_BIN('{d2.DocumentoPorCobrarId}')");
        return new Datos(e, admin, proveedor, cliente);
    }

    private static async Task<T> ConsultarAsync<T>(Datos d, Func<IConsultasPorPagar, Task<T>> trabajo) =>
        (await d.E.ComoAsync(d.Token, async s => Resultado.Correcto(await trabajo(s.GetRequiredService<IConsultasPorPagar>())))).Valor;

    [Fact(Timeout = 240_000)]
    public async Task CP_REP_57_antiguedad_por_pagar_cae_en_cada_rango_segun_la_frontera_y_cuadra_con_los_documentos()
    {
        using var d = await SembrarAsync(MySql, RutaDeMigracionesDelProducto);
        var filas = await ConsultarAsync(d, c => c.AntiguedadAsync(UnaSucursal, Corte, Rangos, "pagar", CancellationToken.None));
        var f = Assert.Single(filas);
        Assert.Equal(Guid.Parse(d.Proveedor), f.TerceroId);
        Assert.Equal("Proveedor Ficticio Antiguedad", f.Tercero);
        Assert.Equal(300.30m, f.PorVencer);            // 100.10 (vence después) + 200.20 (vence en el corte)
        Assert.Equal([650.65m, 500.50m], f.PorRango);  // 1 y 10 días: 300.30 + (400.40 - 50.05); 11 días: 500.50
        Assert.Equal(600.60m, f.FueraDeRango);         // 78 días
        Assert.Equal(2052.05m, f.Saldo);
        // Saldo = por vencer + rangos + fuera de rango, y el saldo viene de los documentos.
        Assert.Equal(f.Saldo, f.PorVencer + f.PorRango.Sum() + f.FueraDeRango);
        Assert.Equal(2052.05m, await d.E.ConsultarEscalarAsync<decimal>($"SELECT SUM(saldo) FROM fin_documento_pagar WHERE sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}') AND estado = 'abierto' AND fecha_documento <= '2026-03-20'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_REP_57_antiguedad_por_cobrar_usa_los_documentos_por_cobrar()
    {
        using var d = await SembrarAsync(MySql, RutaDeMigracionesDelProducto);
        var filas = await ConsultarAsync(d, c => c.AntiguedadAsync(UnaSucursal, Corte, Rangos, "cobrar", CancellationToken.None));
        var f = Assert.Single(filas);
        Assert.Equal(Guid.Parse(d.Cliente), f.TerceroId);
        Assert.Equal(0m, f.PorVencer);
        Assert.Equal([100.01m, 0m], f.PorRango);
        Assert.Equal(200.02m, f.FueraDeRango);
        Assert.Equal(300.03m, f.Saldo);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_REP_001_sin_rangos_todo_lo_vencido_queda_fuera_de_rango_y_nada_se_inventa()
    {
        using var d = await SembrarAsync(MySql, RutaDeMigracionesDelProducto);
        var f = Assert.Single(await ConsultarAsync(d, c => c.AntiguedadAsync(UnaSucursal, Corte, [], "pagar", CancellationToken.None)));
        Assert.Empty(f.PorRango);
        Assert.Equal(300.30m, f.PorVencer);
        Assert.Equal(1751.75m, f.FueraDeRango);
        Assert.Equal(2052.05m, f.Saldo);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_REP_001_tipo_o_rangos_invalidos_se_rechazan()
    {
        using var d = await SembrarAsync(MySql, RutaDeMigracionesDelProducto);
        _ = await Assert.ThrowsAsync<ArgumentException>(() => ConsultarAsync(d, c => c.AntiguedadAsync(UnaSucursal, Corte, Rangos, "otro", CancellationToken.None)));
        _ = await Assert.ThrowsAsync<ArgumentException>(() => ConsultarAsync(d, c => c.AntiguedadAsync(UnaSucursal, Corte, [new(1, 10), new(10, 20)], "pagar", CancellationToken.None)));
        _ = await Assert.ThrowsAsync<ArgumentException>(() => ConsultarAsync(d, c => c.AntiguedadAsync(UnaSucursal, Corte, [new(0, 10)], "pagar", CancellationToken.None)));
        _ = await Assert.ThrowsAsync<ArgumentException>(() => ConsultarAsync(d, c => c.AntiguedadAsync(UnaSucursal, Corte, [new(5, 4)], "pagar", CancellationToken.None)));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_REP_57_un_rango_abierto_recoge_lo_mas_viejo()
    {
        using var d = await SembrarAsync(MySql, RutaDeMigracionesDelProducto);
        var f = Assert.Single(await ConsultarAsync(d, c => c.AntiguedadAsync(UnaSucursal, Corte, [new(1, 10), new(11, null)], "pagar", CancellationToken.None)));
        Assert.Equal([650.65m, 1101.10m], f.PorRango);
        Assert.Equal(0m, f.FueraDeRango);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_REP_por_pagar_cuadra_con_los_documentos_y_separa_el_saldo_a_favor()
    {
        using var d = await SembrarAsync(MySql, RutaDeMigracionesDelProducto);
        // Por pagar incluye lo emitido después de la antigüedad: no depende del corte de fecha del documento.
        var f = Assert.Single(await ConsultarAsync(d, c => c.PorPagarAsync(UnaSucursal, Corte, new(null, false), CancellationToken.None)));
        Assert.Equal(Guid.Parse(d.Proveedor), f.ProveedorId);
        Assert.Equal("Proveedor Ficticio Antiguedad", f.Proveedor);
        Assert.Equal(7, f.Documentos);          // A1..A6 y A9; no el saldado ni el de otra sucursal
        Assert.Equal(2952.95m, f.Saldo);        // 2052.05 + 900.90
        Assert.Equal(1201.20m, f.PorVencer);    // 100.10 + 200.20 + 900.90
        Assert.Equal(1751.75m, f.Vencido);
        Assert.Equal(78, f.DiasMaximo);
        Assert.Equal(33.33m, f.SaldoAFavor);
        Assert.Equal(f.Saldo, f.PorVencer + f.Vencido);

        var vencidos = await ConsultarAsync(d, c => c.PorPagarAsync(UnaSucursal, new DateOnly(2025, 12, 1), new(null, true), CancellationToken.None));
        Assert.Empty(vencidos);
        var ajeno = await ConsultarAsync(d, c => c.PorPagarAsync(UnaSucursal, Corte, new(Guid.CreateVersion7(), false), CancellationToken.None));
        Assert.Empty(ajeno);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_002_el_alcance_de_sucursales_y_de_empresa_acota_cada_consulta()
    {
        using var d = await SembrarAsync(MySql, RutaDeMigracionesDelProducto);
        var dos = Assert.Single(await ConsultarAsync(d, c => c.PorPagarAsync(DosSucursales, Corte, new(null, false), CancellationToken.None)));
        Assert.Equal(8, dos.Documentos);
        Assert.Equal(3764.06m, dos.Saldo);      // 2952.95 + 811.11 de la otra sucursal
        var anti = Assert.Single(await ConsultarAsync(d, c => c.AntiguedadAsync(DosSucursales, Corte, Rangos, "pagar", CancellationToken.None)));
        Assert.Equal(2863.16m, anti.Saldo);

        var otraEmpresa = new AlcanceDeReporte(EscenarioDeSesion.OtraEmpresaId, [EscenarioDeSesion.SucursalDeOtraEmpresaId], null, false);
        Assert.Empty(await ConsultarAsync(d, c => c.PorPagarAsync(otraEmpresa, Corte, new(null, false), CancellationToken.None)));
        Assert.Empty(await ConsultarAsync(d, c => c.AntiguedadAsync(otraEmpresa, Corte, Rangos, "pagar", CancellationToken.None)));
        Assert.Empty(await ConsultarAsync(d, c => c.AntiguedadAsync(otraEmpresa, Corte, Rangos, "cobrar", CancellationToken.None)));
        var sinSucursales = new AlcanceDeReporte(EscenarioDeSesion.EmpresaId, [], null, false);
        Assert.Empty(await ConsultarAsync(d, c => c.PorPagarAsync(sinSucursales, Corte, new(null, false), CancellationToken.None)));
    }
}
