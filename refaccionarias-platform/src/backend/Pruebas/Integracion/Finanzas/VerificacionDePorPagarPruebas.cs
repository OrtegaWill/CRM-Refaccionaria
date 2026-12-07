using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Aplicacion;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>
/// SPEC-FIN-002 §8 y §10 (IT-407, US-FIN-011c): la verificacion diaria de por pagar compara cada saldo guardado con su libro, detecta y reporta, y nunca corrige (BR-FIN-004). Literales propios (L4). Datos ficticios.
/// </summary>
public sealed class VerificacionDePorPagarPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static string Gu(object id) => $"UUID_TO_BIN('{id}')";

    private static Task<IReadOnlyList<ResultadoDeVerificacionDeCobranza>> VerificarAsync(EscenarioDeSesion e) =>
        e.EnOperacionAsync(s => s.GetRequiredService<TareasDeFinanzas>().VerificarSaldosAsync(CancellationToken.None));

    private static async Task<ComprobacionDeDatos> SaldosDeLaVerificacionDeDatosAsync(EscenarioDeSesion e) =>
        (await e.EnOperacionAsync(s => s.GetServices<IVerificacionDeDatos>().Single(v => v.Modulo == "fin").ComprobarAsync(CancellationToken.None))).Single(c => c.Codigo == "fin.saldos");

    [Fact(Timeout = 240_000)]
    public async Task BR_FIN_004_la_verificacion_diaria_de_por_pagar_detecta_cada_saldo_que_no_suma_su_libro_y_no_corrige_nada()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioCxpAsync("admin");
        var proveedor = await e.ProveedorAsync(admin, "Proveedor Ficticio Verificado");
        var documento = await e.DocumentoAsync(admin, proveedor, 1160m, "F-1", PorPagarEscenario.Base.AddDays(5));
        var otro = await e.DocumentoAsync(admin, proveedor, 200m, "F-2", PorPagarEscenario.Base.AddDays(6));
        var favor = (await e.ComoAsync(admin, s => s.GetRequiredService<IPorPagar>().RegistrarSaldoFavorAsync(
            Guid.Parse(proveedor), new OrigenDeOperacion("com.nota_credito_proveedor", Guid.CreateVersion7()), 116m, CancellationToken.None))).Valor.SaldoFavorId;
        var origenCancelado = new OrigenDeOperacion("com.nota_credito_proveedor", Guid.CreateVersion7());
        var cancelado = (await e.ComoAsync(admin, s => s.GetRequiredService<IPorPagar>().RegistrarSaldoFavorAsync(Guid.Parse(proveedor), origenCancelado, 30m, CancellationToken.None))).Valor.SaldoFavorId;
        Assert.True((await e.CancelarAsync(admin, origenCancelado)).EsCorrecto);
        var aplicada = await e.PublicarAsync(
            "/api/v1/fin/saldos-favor-proveedor/aplicar", admin, new { operacionId = Guid.CreateVersion7(), saldoFavorId = favor, documentoPorPagarId = documento, importe = 116m });
        Assert.Equal(System.Net.HttpStatusCode.Created, aplicada.Estado);

        // Todo correcto, con un saldo a favor cancelado en cero: 3 documentos o saldos con libro y ninguna diferencia.
        var limpia = await VerificarAsync(e);
        Assert.Equal(0, limpia.Sum(v => v.Diferencias));
        Assert.Equal(4, limpia.Sum(v => v.SaldosRevisados));
        Assert.Equal(0, (await SaldosDeLaVerificacionDeDatosAsync(e)).Fallas);

        // Un documento con el saldo alterado y un saldo a favor con el saldo alterado.
        await e.EjecutarAsync($"UPDATE fin_documento_pagar SET saldo = 40 WHERE id = {Gu(otro)}");
        await e.EjecutarAsync($"UPDATE fin_saldo_favor_proveedor SET saldo = 5 WHERE id = {Gu(favor)}");
        var sucia = await VerificarAsync(e);
        Assert.Equal(2, sucia.Sum(v => v.Diferencias));
        Assert.Equal(2, await e.ContarAsync("fin_verificacion"));
        Assert.Equal(1, await e.ContarAsync("fin_verificacion", "diferencias = 2 AND detalle IS NOT NULL AND detalle LIKE '%documento_pagar%' AND detalle LIKE '%saldo_favor_proveedor%'"));
        Assert.Equal(2, (await SaldosDeLaVerificacionDeDatosAsync(e)).Fallas);
        Assert.Equal(40m, await e.ConsultarEscalarAsync<decimal>($"SELECT saldo FROM fin_documento_pagar WHERE id = {Gu(otro)}"));
        Assert.Equal(5m, await e.ConsultarEscalarAsync<decimal>($"SELECT saldo FROM fin_saldo_favor_proveedor WHERE id = {Gu(favor)}"));
        Assert.Equal(1, await e.ContarAsync("fin_pago_proveedor_aplicacion", "tipo = 'saldoFavor'"));

        // Un estado que el libro no respalda, una aplicacion sin su fila en el libro del documento y una fila del libro sin aplicacion.
        await e.EjecutarAsync($"UPDATE fin_documento_pagar SET saldo = 200 WHERE id = {Gu(otro)}");
        await e.EjecutarAsync($"UPDATE fin_saldo_favor_proveedor SET saldo = 0 WHERE id = {Gu(favor)}");
        await e.EjecutarAsync($"UPDATE fin_documento_pagar SET estado = 'saldado' WHERE id = {Gu(otro)}");
        await e.EjecutarAsync(
            "INSERT INTO fin_saldo_favor_proveedor_aplicacion (id, empresa_id, saldo_favor_id, documento_pagar_id, importe, compensa_a_id, operacion_id, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), empresa_id, id, {Gu(otro)}, 1, NULL, UUID_TO_BIN(UUID()), UTC_TIMESTAMP(3) FROM fin_saldo_favor_proveedor WHERE id = {Gu(cancelado)}");
        await e.EjecutarAsync(
            "INSERT INTO fin_pago_proveedor_aplicacion (id, empresa_id, sucursal_id, documento_pagar_id, tipo, origen_tipo, origen_id, importe, saldo_despues, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), empresa_id, sucursal_id, id, 'saldoFavor', 'fin.saldo_favor_proveedor_aplicacion', UUID_TO_BIN(UUID()), 0.01, saldo, UTC_TIMESTAMP(3) FROM fin_documento_pagar WHERE id = {Gu(documento)}");
        var detalle = await e.EnOperacionAsync(s => s.GetRequiredService<TareasDeFinanzas>().VerificarSaldosAsync(CancellationToken.None));
        Assert.True(detalle.Sum(v => v.Diferencias) >= 4);
        var texto = await e.ConsultarEscalarAsync<string>("SELECT detalle FROM fin_verificacion ORDER BY diferencias DESC LIMIT 1");
        Assert.Contains("documento_pagar_estado", texto);
        Assert.Contains("saldo_favor_proveedor_aplicacion", texto);
        Assert.Contains("libro_saldo_favor_sin_aplicacion", texto);
    }
}
