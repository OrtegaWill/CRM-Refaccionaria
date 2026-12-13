using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Ventas.Contratos;
using Xunit;
using Actividades = Plataforma.Pruebas.Integracion.Taller.ActividadesYTerminarTrabajoPruebas;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-553, ciclo 1 del revisor (SPEC-TAL-004 §6.1 puntos 7, 8 y 13.6; AC-TAL-14; BR-TAL-013, BR-CORE-004): alcance de la autorización de entrega con saldo, entregar sin documento o con cobro
/// parcial y crédito del resto, y pasar a crédito contra cancelar. Literales del contrato escritos aquí (L4); datos ficticios.
/// </summary>
public sealed partial class CierreTecnicoPruebas
{
    /// <summary>Un cobro de caja sobre el documento, por el contrato de VEN.</summary>
    private static async Task CobrarAsync(EscenarioDeSesion e, string token, string documento, decimal importe)
    {
        var r = await e.EnProcesoAsync(
            token, s => s.GetRequiredService<IPagosDeDocumento>().AplicarAsync(Guid.Parse(documento), Guid.CreateVersion7(), importe, CancellationToken.None));
        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
    }

    /// <summary>Otra orden de la misma tienda, rechazada con cargo por diagnóstico de <paramref name="cargo"/> y cerrada: queda lista para entregar con ese saldo.</summary>
    private static async Task<Cierre> OtraOrdenConSaldoAsync(Cierre c, decimal cargo)
    {
        var x = c.X;
        var e = x.E;
        var (_, unidad) = await x.M.OtraUnidadAsync("ECO-2");
        var orden = (await x.M.AbiertaAsync(EscenarioTaller.Apertura(x.M.Cliente, unidad))).Propiedad("id")!;
        var otra = c with { X = x with { Orden = orden } };
        var diagnostico = await e.ProductoAsync(x.T, "TAL-CIE-DIAG2", cargo, tipo: "concepto");
        await e.ParametroAsync(x.T.Admin, "tal.diagnostico_cobrar_al_rechazar", "empresa", true);
        await e.ParametroAsync(x.T.Admin, "tal.concepto_diagnostico", "empresa", diagnostico);
        await Actividades.AceptarAsync(otra.X, orden);
        var s = await e.ProductoAsync(x.T, "TAL-CIE-S2", 500m, tipo: "servicio");
        var crear = await e.ConClaveAsync(
            HttpMethod.Post, $"{Orden(otra.X)}/presupuestos", x.Jefe,
            new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = false, version = await Actividades.VersionAsync(otra.X) }, EscenarioTaller.NuevoId());
        var numero = crear.Cuerpo.GetProperty("version").GetInt32();
        Assert.True((await e.ConClaveAsync(
            HttpMethod.Post, $"{Orden(otra.X)}/lineas", x.Jefe,
            new { lineaId = EscenarioTaller.NuevoId(), tipo = "manoObra", conceptoId = s, cantidad = 1m, version = await Actividades.VersionAsync(otra.X) },
            EscenarioTaller.NuevoId())).Estado == HttpStatusCode.Created);
        var total = (await e.ObtenerAsync($"{Orden(otra.X)}/presupuestos/{numero}", x.Jefe)).Cuerpo.GetProperty("total").GetDecimal();
        var enviado = await e.ConClaveAsync(
            HttpMethod.Post, $"{Orden(otra.X)}/presupuestos/{numero}/enviar", x.Jefe, new { totalEsperado = total, version = await Actividades.VersionAsync(otra.X) }, EscenarioTaller.NuevoId());
        Assert.True(enviado.Estado == HttpStatusCode.OK, enviado.Texto);
        string[] ids = [.. enviado.Cuerpo.GetProperty("lineas").EnumerateArray().Select(l => l.GetProperty("id").GetString()!)];
        var rechazo = await Actividades.DecidirAsync(otra.X, null, numero, enviado.Propiedad("huella")!, "rechazo", [], ids);
        Assert.True(rechazo.Estado == HttpStatusCode.Created, rechazo.Texto);
        var cerrada = await CerrarAsync(otra, cargo);
        Assert.True(cerrada.Estado == HttpStatusCode.OK, cerrada.Texto);
        return otra;
    }

    private static async Task<string> SolicitudAprobadaAsync(Cierre c, Entregadores quien)
    {
        var pide = await EntregarAsync(c, quien.Asesor);
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.True((await c.X.E.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", quien.Gerente, new { motivo = "Cliente de confianza" })).Estado == HttpStatusCode.OK);
        return solicitud;
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_TAL_14_BR_CORE_004_la_autorizacion_de_entregar_con_saldo_no_sirve_para_otra_orden_ni_para_otro_saldo()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        var quien = await EntregadoresAsync(e);
        var documento = await CerradaAsync(c);
        var otra = await OtraOrdenConSaldoAsync(c, 750m);
        var solicitud = await SolicitudAprobadaAsync(c, quien);

        // Otra orden con el mismo saldo: con la autorización de la primera se rechaza; sin identificarla, pide la suya.
        var ajena = await EntregarAsync(otra, quien.Asesor, autorizacion: solicitud);
        Assert.True(ajena.Codigo == "core.autorizacion.no_valida", ajena.Texto);
        var propia = await EntregarAsync(otra, quien.Asesor);
        Assert.True(propia.Estado == HttpStatusCode.PreconditionRequired, propia.Texto);
        Assert.NotEqual(solicitud, propia.Propiedad("solicitudId"));

        // Un cobro parcial cambia el saldo: la aprobada por 750 ya no sirve, ni identificada ni sin identificar.
        await CobrarAsync(e, c.X.Jefe, documento, 250m);
        var vieja = await EntregarAsync(c, quien.Asesor, autorizacion: solicitud);
        Assert.True(vieja.Codigo == "core.autorizacion.no_valida", vieja.Texto);
        var nueva = await EntregarAsync(c, quien.Asesor);
        Assert.True(nueva.Estado == HttpStatusCode.PreconditionRequired, nueva.Texto);
        Assert.NotEqual(solicitud, nueva.Propiedad("solicitudId"));
        Assert.Equal(0, await e.ContarAsync("tal_entrega"));
    }

    [Fact(Timeout = 300_000)]
    public async Task PI_TAL_13_6_sin_documento_no_hay_credito_y_se_entrega_sin_cobro()
    {
        var (e, _, x, jefe) = await RechazadaAsync();
        using var escenario = e;
        var quien = await EntregadoresAsync(e);
        var c = new Cierre(x, string.Empty, string.Empty, new FallaDeTaller(), string.Empty, string.Empty, string.Empty);
        var cerrada = await CerrarAsync(c, 0m, token: jefe);
        Assert.True(cerrada.Estado == HttpStatusCode.OK, cerrada.Texto);

        var credito = await PasarACreditoAsync(c, quien.Asesor);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "tal.credito.sin_documento"), (credito.Estado, credito.Codigo));
        var entregada = await EntregarAsync(c, quien.Asesor);
        Assert.True(entregada.Estado == HttpStatusCode.OK, entregada.Texto);
        Assert.Equal(("sinCobro", 0m), (entregada.Propiedad("condicionPago"), entregada.Cuerpo.GetProperty("saldoAlEntregar").GetDecimal()));
        Assert.Equal(1, await e.ContarAsync("tal_entrega", "condicion_pago = 'sin_cobro' AND saldo_al_entregar = 0 AND autorizacion_saldo_id IS NULL"));
        Assert.Equal(1, await e.ContarAsync("tal_orden", $"id = UUID_TO_BIN('{x.Orden}') AND estado = 'entregada' AND pagada_en IS NULL"));
        Assert.Equal(0, await e.ContarAsync("ven_documento"));
    }

    [Fact(Timeout = 300_000)]
    public async Task PI_TAL_13_6_cobro_parcial_mas_credito_del_resto()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        var x = c.X;
        var quien = await EntregadoresAsync(e);
        _ = await e.LineaOkAsync(await e.UsuarioConLimitesAsync("adminfin", ["fin.credito.administrar"]), x.M.Cliente, 5000m, 30);
        var documento = await CerradaAsync(c);
        await CobrarAsync(e, x.Jefe, documento, 250m);

        var credito = await PasarACreditoAsync(c, quien.Asesor);
        Assert.True(credito.Estado == HttpStatusCode.OK, credito.Texto);
        Assert.Equal((500m, 0m), (credito.Cuerpo.GetProperty("importeACredito").GetDecimal(), credito.Cuerpo.GetProperty("saldoPorPagar").GetDecimal()));
        Assert.Equal(1, await e.ContarAsync("fin_documento_cobrar", $"documento_venta_id = UUID_TO_BIN('{documento}') AND saldo = 500"));
        var entregada = await EntregarAsync(c, quien.Asesor);
        Assert.True(entregada.Estado == HttpStatusCode.OK, entregada.Texto);
        Assert.Equal(("credito", 0m), (entregada.Propiedad("condicionPago"), entregada.Cuerpo.GetProperty("saldoAlEntregar").GetDecimal()));
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_004_8_cancelar_mientras_se_pasa_a_credito_espera_el_documento_sin_interbloqueo()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        var x = c.X;
        var quien = await EntregadoresAsync(e);
        _ = await e.LineaOkAsync(await e.UsuarioConLimitesAsync("adminfin", ["fin.credito.administrar"]), x.M.Cliente, 5000m, 30);
        var documento = await CerradaAsync(c);
        var k = await CanceladorAsync(e);
        var cancelar = await CancelacionAutorizadaAsync(e, k, documento);

        // El crédito se detiene 3 s con documento y orden bloqueados (en ese orden, como la cancelación): la cancelación espera el documento y no llega a la restricción de TAL. Si el crédito
        // bloqueara la orden sin el documento, la cancelación tomaría el documento y esperaría la orden mientras VEN espera el documento (interbloqueo).
        var version = await Actividades.VersionAsync(x);
        c.Falla.PausaAntesDePasarACreditoMs = 3000;
        var credito = PasarACreditoAsync(c, quien.Asesor, version);
        await Task.Delay(500);
        var cancelacion = await cancelar();
        var pasado = await credito;
        Assert.False(c.Falla.CancelacionPasoDurantePausa);
        Assert.True(pasado.Estado == HttpStatusCode.OK, pasado.Texto);
        Assert.Equal(1, c.Falla.PasosACredito);
        Assert.True(cancelacion.Estado is HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity, cancelacion.Texto);
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{documento}') AND estado = 'confirmado' AND a_credito = 1"));
    }
}
