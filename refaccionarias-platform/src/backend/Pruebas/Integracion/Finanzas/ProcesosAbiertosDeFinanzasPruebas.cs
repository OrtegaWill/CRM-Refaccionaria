using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>IT-224, CM-1 (BR-CORE-008; arquitectura-modular §6): FIN no se deshabilita con documentos por cobrar o saldos a favor con saldo. Literales propios (L4). Datos ficticios.</summary>
public sealed class ProcesosAbiertosDeFinanzasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static Task<IReadOnlyList<string>> AbiertosAsync(EscenarioDeSesion e, Guid? empresa = null) =>
        e.EnOperacionAsync(s => s.GetServices<IProcesosAbiertos>().Single(p => p.Modulo == "fin").DescribirAsync(empresa ?? EscenarioDeSesion.EmpresaId, CancellationToken.None));

    [Fact(Timeout = 240_000)]
    public async Task CM_1_BR_CORE_008_FIN_declara_documentos_y_saldos_a_favor_con_saldo_y_no_se_deshabilita_hasta_dejarlos_en_cero()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioFinAsync("admin");
        var modulos = await e.UsuarioConLimiteAsync("modulos", [PermisosDeCore.ModuloHabilitar], null);
        var cliente = await e.ClienteAsync(admin, "Cliente con adeudo");
        _ = await e.LineaOkAsync(admin, cliente, 5000m, 30);
        Assert.Empty(await AbiertosAsync(e));

        _ = await e.VentaConFolioAsync(admin, cliente, 300m, 1);
        Assert.Equal(["1 documento(s) por cobrar con saldo."], await AbiertosAsync(e));
        var rechazo = await e.PublicarAsync("/api/v1/core/modulos/fin/deshabilitar", modulos);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rechazo.Estado);
        Assert.Equal("core.modulo.procesos_abiertos", rechazo.Codigo);
        var favor = await e.ComoAsync(admin, s => s.GetRequiredService<ISaldosFavor>().RegistrarAsync(
            Guid.Parse(cliente), new OrigenDeOperacion("ven.devolucion", Guid.CreateVersion7()), 41.37m, null, CancellationToken.None));
        Assert.True(favor.EsCorrecto, favor.Error?.Codigo);

        // Aislamiento (BR-CORE-001): con documento y saldo a favor abiertos a la vez, otra empresa no ve ninguno.
        Assert.Equal(["1 documento(s) por cobrar con saldo.", "1 saldo(s) a favor de clientes sin usar."], await AbiertosAsync(e));
        Assert.Empty(await AbiertosAsync(e, EscenarioDeSesion.OtraEmpresaId));
        await e.EjecutarAsync("UPDATE fin_documento_cobrar SET saldo = 0, estado = 'saldado'");
        Assert.Equal(["1 saldo(s) a favor de clientes sin usar."], await AbiertosAsync(e));
        rechazo = await e.PublicarAsync("/api/v1/core/modulos/fin/deshabilitar", modulos);
        Assert.Equal("core.modulo.procesos_abiertos", rechazo.Codigo);
        Assert.Equal(0, await e.ContarAsync("core_modulo_habilitado", "modulo = 'fin' AND habilitado = 0"));

        await e.EjecutarAsync("UPDATE fin_saldo_favor SET saldo = 0");
        var apagado = await e.PublicarAsync("/api/v1/core/modulos/fin/deshabilitar", modulos);
        Assert.True(apagado.Estado == HttpStatusCode.OK, apagado.Texto);
    }

    [Fact(Timeout = 240_000)]
    public async Task T7_SPEC_FIN_002_BR_CORE_008_FIN_declara_documentos_por_pagar_y_saldos_a_favor_de_proveedor_con_saldo_y_no_se_deshabilita_hasta_dejarlos_en_cero()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioCxpAsync("admin");
        var modulos = await e.UsuarioConLimiteAsync("modulos", [PermisosDeCore.ModuloHabilitar], null);
        var proveedor = await e.ProveedorAsync(admin, "Proveedor Ficticio con adeudo");
        Assert.Empty(await AbiertosAsync(e));

        var origen = new OrigenDeOperacion("com.documento_proveedor", Guid.CreateVersion7());
        _ = await e.RegistrarAsync(admin, proveedor, 450m, origen, "F-7", PorPagarEscenario.Base, PorPagarEscenario.Base.AddDays(5));
        Assert.Equal(["1 documento(s) por pagar con saldo."], await AbiertosAsync(e));
        var rechazo = await e.PublicarAsync("/api/v1/core/modulos/fin/deshabilitar", modulos);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rechazo.Estado);
        Assert.Equal("core.modulo.procesos_abiertos", rechazo.Codigo);
        var favor = await e.ComoAsync(admin, s => s.GetRequiredService<IPorPagar>().RegistrarSaldoFavorAsync(
            Guid.Parse(proveedor), new OrigenDeOperacion("com.nota_credito_proveedor", Guid.CreateVersion7()), 41.37m, CancellationToken.None));
        Assert.True(favor.EsCorrecto, favor.Error?.Codigo);

        // Aislamiento (BR-CORE-001): otra empresa no ve ninguno.
        Assert.Equal(["1 documento(s) por pagar con saldo.", "1 saldo(s) a favor de proveedores sin usar."], await AbiertosAsync(e));
        Assert.Empty(await AbiertosAsync(e, EscenarioDeSesion.OtraEmpresaId));

        // Cancelado y saldado no cuentan; el saldo a favor sin saldo tampoco.
        Assert.True((await e.CancelarAsync(admin, origen)).EsCorrecto);
        Assert.Equal(["1 saldo(s) a favor de proveedores sin usar."], await AbiertosAsync(e));
        Assert.Equal("core.modulo.procesos_abiertos", (await e.PublicarAsync("/api/v1/core/modulos/fin/deshabilitar", modulos)).Codigo);
        await e.EjecutarAsync("UPDATE fin_saldo_favor_proveedor SET saldo = 0");
        var apagado = await e.PublicarAsync("/api/v1/core/modulos/fin/deshabilitar", modulos);
        Assert.True(apagado.Estado == HttpStatusCode.OK, apagado.Texto);
    }
}
