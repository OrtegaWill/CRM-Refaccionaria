using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>
/// CP-FIN-01 / AC-FIN-01, caso literal del expediente: límite 10,000.00, saldo 9,500.00 y una venta a crédito de 1,000.00 que se detiene y pide autorización o pago de contado.
/// Va por la ruta de venta de la caja, con el módulo de finanzas real. Los literales de rutas y códigos son propios (L4). Datos ficticios.
/// </summary>
public sealed class CreditoExcedidoPorCajaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Contexto(MarcoDeCobro M, string Cliente, string Turno, string Documento, string Solicitud);

    /// <summary>Deja al cliente con límite 10,000.00 y saldo 9,500.00, intenta la venta a crédito de 1,000.00 y comprueba que se detuvo sin guardar nada.</summary>
    private async Task<Contexto> VentaDetenidaAsync()
    {
        var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var fin = await e.UsuarioFinAsync("finanzas");
        var cliente = await e.LineaOkAsync(fin, await e.ClienteAsync(fin, "Cliente Ficticio al Límite"), 10_000m, 30);
        _ = await e.VentaConFolioAsync(fin, cliente, 9_500m, 900);
        var turno = await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        var documento = EscenarioVentas.NuevoId();

        var detenida = await VenderAsync(m, documento, cliente, aCredito: true);

        Assert.True(detenida.Estado == HttpStatusCode.PreconditionRequired, detenida.Texto);
        Assert.Equal("fin.credito.autorizar_excedente", detenida.Propiedad("accion"));
        Assert.Equal("importe", detenida.Propiedad("unidad"));
        Assert.Equal(1_000m, detenida.Cuerpo.GetProperty("valorSolicitado").GetDecimal());
        Assert.Equal(500m, detenida.Cuerpo.GetProperty("limiteUsuario").GetDecimal());
        Assert.Equal(0, await e.ContarAsync("ven_documento"));
        Assert.Equal(0, await e.ContarAsync("inv_movimiento", "tipo = 'salida_venta'"));
        Assert.Equal(1, await e.ContarAsync("fin_documento_cobrar"));
        Assert.Equal(9_500m, await SaldoDelClienteAsync(e));
        Assert.Equal(50m, await e.ExistenciaAsync(m.Producto, m.T.Almacen));
        return new Contexto(m, cliente, turno, documento, detenida.Propiedad("solicitudId")!);
    }

    /// <summary><c>POST /pos/ventas</c> de diez artículos de 100.00. De contado lleva su pago en efectivo; a crédito no lleva pagos.</summary>
    private static Task<RespuestaHttp> VenderAsync(MarcoDeCobro m, string documento, string cliente, bool aCredito, string? autorizacionCreditoId = null) =>
        m.E.ConClaveAsync(
            HttpMethod.Post, "/api/v1/pos/ventas", m.Cajero,
            new
            {
                documentoId = documento,
                clienteId = cliente,
                lineas = new[] { new { lineaId = Guid.CreateVersion7(), conceptoId = m.Producto, cantidad = 10m } },
                totalEsperado = 1_000m,
                aCredito,
                autorizacionCreditoId,
                pagos = aCredito ? null : new[] { MarcoDeCobro.Pago("efectivo", 1_000m) },
            },
            "cp-fin-01-" + Guid.NewGuid());

    private static Task<decimal> SaldoDelClienteAsync(EscenarioDeSesion e) => e.ConsultarEscalarAsync<decimal>("SELECT SUM(saldo) FROM fin_documento_cobrar");

    [Fact(Timeout = 240_000)]
    public async Task CP_FIN_01_AC_FIN_01_BR_FIN_002_la_venta_a_credito_de_1000_se_detiene_y_se_puede_pagar_de_contado()
    {
        var c = await VentaDetenidaAsync();
        using var marco = c.M;
        var e = c.M.E;

        // La misma venta, ahora de contado y sin autorización de nadie: se confirma, se cobra y no toca el crédito.
        var contado = await VenderAsync(c.M, c.Documento, c.Cliente, aCredito: false);

        Assert.True(contado.Estado == HttpStatusCode.Created, contado.Texto);
        Assert.Equal(1_000m, contado.Cuerpo.GetProperty("importePagado").GetDecimal());
        Assert.Equal(0m, contado.Cuerpo.GetProperty("saldoPorPagar").GetDecimal());
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{c.Documento}') AND a_credito = 0 AND importe_a_credito = 0 AND autorizacion_credito_id IS NULL"));
        Assert.Equal(1, await e.ContarAsync("pos_pago", $"turno_id = UUID_TO_BIN('{c.Turno}') AND pagado_id = UUID_TO_BIN('{c.Documento}')"));
        Assert.Equal(1, await e.ContarAsync("fin_documento_cobrar"));
        Assert.Equal(9_500m, await SaldoDelClienteAsync(e));
        Assert.Equal(40m, await e.ExistenciaAsync(c.M.Producto, c.M.T.Almacen));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_FIN_01_AC_FIN_01_BR_FIN_002_la_venta_a_credito_de_1000_detenida_pasa_con_autorizacion()
    {
        var c = await VentaDetenidaAsync();
        using var marco = c.M;
        var e = c.M.E;

        await e.AprobarAsync(c.M.T, c.Solicitud);
        var autorizada = await VenderAsync(c.M, c.Documento, c.Cliente, aCredito: true, c.Solicitud);

        Assert.True(autorizada.Estado == HttpStatusCode.Created, autorizada.Texto);
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{c.Documento}') AND a_credito = 1 AND importe_a_credito = 1000 AND autorizacion_credito_id = UUID_TO_BIN('{c.Solicitud}')"));
        Assert.Equal(0, await e.ContarAsync("pos_pago"));
        Assert.Equal(2, await e.ContarAsync("fin_documento_cobrar"));
        Assert.Equal(10_500m, await SaldoDelClienteAsync(e));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_004_IT_353_cambiar_el_cliente_despues_de_aprobar_el_excedente_exige_otra_autorizacion()
    {
        var c = await VentaDetenidaAsync();
        using var marco = c.M;
        var e = c.M.E;
        var fin = await e.UsuarioFinAsync("finanzas_otro");
        var otro = await e.LineaOkAsync(fin, await e.ClienteAsync(fin, "Otro Cliente Ficticio"), 500m, 30);
        await e.AprobarAsync(c.M.T, c.Solicitud);

        // Misma venta e importe, otro cliente: ni con el identificador de la aprobación ni sin él.
        var conIdentificador = await VenderAsync(c.M, c.Documento, otro, aCredito: true, c.Solicitud);
        Assert.True(conIdentificador.Estado == HttpStatusCode.UnprocessableEntity, conIdentificador.Texto);
        Assert.Equal("core.autorizacion.no_valida", conIdentificador.Codigo);

        var sinIdentificador = await VenderAsync(c.M, c.Documento, otro, aCredito: true);
        Assert.True(sinIdentificador.Estado == HttpStatusCode.PreconditionRequired, sinIdentificador.Texto);
        Assert.NotEqual(c.Solicitud, sinIdentificador.Propiedad("solicitudId"));
        Assert.Equal(0, await e.ContarAsync("ven_documento"));
        Assert.Equal(0, await e.ContarAsync("inv_movimiento", "tipo = 'salida_venta'"));
        Assert.Equal(1, await e.ContarAsync("fin_documento_cobrar"));
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{c.Solicitud}') AND estado = 'aprobada'"));
    }
}
