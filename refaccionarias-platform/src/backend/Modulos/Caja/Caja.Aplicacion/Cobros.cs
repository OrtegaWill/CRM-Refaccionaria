using Plataforma.Caja.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Caja.Aplicacion;

/// <summary>Una línea de la venta con cobro. <c>faltante</c> viaja como texto: solo <c>autorizarNegativo</c> es válido (DEC-137 punto 2).</summary>
public sealed record LineaDeVentaPeticion(
    Guid LineaId, Guid ConceptoId, decimal Cantidad, Guid? AlmacenId, decimal? PrecioManual, decimal? DescuentoManual, string? Faltante, Guid? CotizacionLineaId);

/// <summary>Cuerpo de <c>POST /pos/ventas</c>: el de VEN-001 §6.1 más <c>pagos</c>. Ni empresa, ni sucursal, ni turno, ni cajero: salen de la sesión.</summary>
public sealed record VentaConCobroPeticion(
    Guid? DocumentoId, Guid? ClienteId, Guid? CotizacionId, IReadOnlyList<LineaDeVentaPeticion>? Lineas, decimal? TotalEsperado, bool? ACredito, Guid? AutorizacionId, Guid? AutorizacionCreditoId,
    string? Observaciones, IReadOnlyList<PagoPeticion>? Pagos, Guid? UnidadId = null);

/// <summary>La respuesta de VEN-001 y, además, los pagos y el turno (SPEC-POS-001 §5.1).</summary>
public sealed record VentaConCobroDto(
    Guid Id, string Folio, string Estado, string Moneda, bool PreciosConImpuesto, decimal Subtotal, decimal DescuentoTotal, decimal Impuestos, decimal Total, bool ACredito,
    decimal ImporteACredito, decimal ImportePagado, decimal Cambio, decimal SaldoPorPagar, IReadOnlyList<LineaConfirmada> Lineas, int Version,
    IReadOnlyList<PagoRegistradoDto> Pagos, Guid TurnoId);

public sealed record CobroPeticion(string? DocumentoTipo, Guid? DocumentoId, IReadOnlyList<PagoPeticion>? Pagos, AbonoPeticion? Abono = null, AnticipoPeticion? Anticipo = null, Guid? AutorizacionId = null);

public sealed record CobroRegistradoDto(
    string DocumentoTipo, Guid DocumentoId, string Folio, decimal Aplicado, decimal Cambio, decimal SaldoPorPagar, bool Pagado, IReadOnlyList<PagoRegistradoDto> Pagos, Guid TurnoId);

public sealed record PagoConsultadoDto(Guid PagoId, string FormaPagoId, decimal Importe, decimal Cambio, string DocumentoTipo, Guid DocumentoId, string Estado);

public sealed record PendienteDeCobroDto(
    string DocumentoTipo, Guid DocumentoId, string Folio, PersonaDto Cliente, PersonaDto Vendedor, decimal Total, decimal SaldoPorPagar, DateTimeOffset CreadoEn, string? OrigenTipo);

/// <summary>
/// <c>POST /pos/ventas</c>: confirmar la venta y cobrarla en una sola transacción (SPEC-POS-001 §5.1, BR-VEN-008). POS abre la transacción; VEN confirma el documento
/// (<see cref="IConfirmacionVentas"/>: idempotencia, inventario, folio, bitácora y eventos) y POS guarda cada pago y lo aplica al documento
/// (<see cref="IPagosDeDocumento"/>). Si cualquier paso falla no queda documento, ni salida de inventario, ni pago, ni folio. <b>Repetir:</b> el mismo <c>documentoId</c>
/// con el mismo contenido y los mismos pagos devuelve la misma venta sin volver a cobrar; con otro contenido u otros pagos, 409.
/// </summary>
public sealed class CobrarVentas(IConexionOperacion operacion, IConfirmacionVentas confirmacion, IPagosDeDocumento aplicacion, IConsultaDeDocumentos documentos, RegistroDePagos pagos)
{
    private const string DecisionAutorizarNegativo = "autorizarNegativo";

    public Task<Resultado<VentaConCobroDto>> CobrarAsync(SesionActual sesion, VentaConCobroPeticion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var turno = await pagos.TurnoParaCobrarAsync(sesion, ct);
                if (!turno.EsCorrecto)
                {
                    return Resultado.Fallo<VentaConCobroDto>(turno.Error!);
                }

                var aCredito = datos.ACredito ?? false;
                var validados = await pagos.ValidarAsync(sesion, datos.Pagos, aCredito, ct);
                if (!validados.EsCorrecto)
                {
                    return Resultado.Fallo<VentaConCobroDto>(validados.Error!);
                }

                if (datos.DocumentoId is not { } documentoId || documentoId == Guid.Empty)
                {
                    return Resultado.Fallo<VentaConCobroDto>(ErroresCaja.DatoInvalido("documentoId", "Es obligatorio: lo genera la terminal."));
                }

                if (datos.TotalEsperado is not { } totalEsperado)
                {
                    return Resultado.Fallo<VentaConCobroDto>(ErroresCaja.DatoInvalido("totalEsperado", "Es obligatorio: el total que se vio."));
                }

                var lineas = datos.Lineas ?? [];
                for (var i = 0; i < lineas.Count; i++)
                {
                    if (lineas[i].Faltante is { } f && f != DecisionAutorizarNegativo)
                    {
                        return Resultado.Fallo<VentaConCobroDto>(ErroresCaja.DatoInvalido($"lineas[{i}].faltante", "Solo admite autorizarNegativo."));
                    }
                }

                var porCobrar = validados.Valor;
                var entregado = porCobrar.Sum(p => p.Importe);
                var enEfectivo = porCobrar.Where(p => p.EsEfectivo).Sum(p => p.Importe);

                // Reintento con otra clave de idempotencia: un pago ya registrado no se cobra otra vez. Mismo documento y mismos pagos es la misma venta; lo demás es 409.
                var previo = await documentos.ObtenerAsync(documentoId, ct);
                var existentes = await pagos.ExistentesAsync(sesion, [.. porCobrar.Select(p => p.PagoId)], ct);
                var esRepeticion = false;
                if (existentes.Count > 0)
                {
                    if (!MismosPagos(existentes, porCobrar, documentoId))
                    {
                        var otro = existentes[0];
                        return Resultado.Fallo<VentaConCobroDto>(ErroresCaja.PagoYaRegistrado(otro.Id, otro.DocumentoId, otro.DocumentoId == documentoId ? previo?.Folio : null));
                    }

                    esRepeticion = true;
                }
                else if (previo is not null)
                {
                    // Una venta a crédito o pendiente no lleva pagos: repetirla con otra clave de idempotencia es la misma venta, y VEN dice si el contenido cambió. Si el documento
                    // ya tiene dinero, una repetición sin pagos no lo oculta: es 409.
                    if (porCobrar.Count > 0 || (await pagos.DeDocumentoAsync(sesion, RegistroDePagos.DocumentoDeVenta, documentoId, ct)).Count > 0)
                    {
                        return Resultado.Fallo<VentaConCobroDto>(ErroresCaja.DocumentoYaConfirmado(documentoId, previo.Folio));
                    }

                    esRepeticion = true;
                }

                var comando = new ConfirmarVentaComando(
                    documentoId, datos.ClienteId, datos.CotizacionId,
                    [.. lineas.Select(l => new LineaDeVenta(
                        l.LineaId, l.ConceptoId, l.Cantidad, l.AlmacenId, l.PrecioManual, l.DescuentoManual, l.Faltante is null ? null : DecisionDeFaltante.AutorizarNegativo, l.CotizacionLineaId))],
                    totalEsperado, aCredito, datos.AutorizacionId, datos.AutorizacionCreditoId, datos.Observaciones, entregado, enEfectivo, turno.Valor.Id, datos.UnidadId);
                var confirmada = await confirmacion.ConfirmarAsync(comando, ct);
                if (!confirmada.EsCorrecto)
                {
                    return Resultado.Fallo<VentaConCobroDto>(confirmada.Error!);
                }

                var venta = confirmada.Valor;
                IReadOnlyList<PagoRegistradoDto> registrados;
                if (esRepeticion)
                {
                    registrados = RegistroDePagos.Dtos(existentes);
                }
                else
                {
                    var reparto = RepartoDePagos.Repartir(porCobrar, venta.Cambio);
                    if (reparto is null)
                    {
                        return Resultado.Fallo<VentaConCobroDto>(ErroresCaja.CambioMayorAlEfectivo());
                    }

                    var error = await pagos.GuardarAsync(sesion, turno.Valor, RegistroDePagos.DocumentoDeVenta, venta.Id, venta.Folio, reparto, ct);
                    if (error is not null)
                    {
                        return Resultado.Fallo<VentaConCobroDto>(error);
                    }

                    foreach (var r in reparto.Where(r => r.Aplicado > 0m))
                    {
                        var aplicado = await aplicacion.AplicarAsync(venta.Id, r.Pago.PagoId, r.Aplicado, ct);
                        if (!aplicado.EsCorrecto)
                        {
                            return Resultado.Fallo<VentaConCobroDto>(aplicado.Error!);
                        }
                    }

                    registrados = RegistroDePagos.Dtos(reparto);
                }

                var actual = await documentos.ObtenerAsync(venta.Id, ct) ?? throw new InvalidOperationException("La venta recién confirmada no se encuentra.");
                var cambio = registrados.Sum(p => p.Cambio);
                return Resultado.Correcto(
                    new VentaConCobroDto(
                        venta.Id, venta.Folio, venta.Estado, venta.Moneda, venta.PreciosConImpuesto, venta.Subtotal, venta.DescuentoTotal, venta.Impuestos, venta.Total, venta.ACredito,
                        venta.ImporteACredito, registrados.Sum(p => p.Importe - p.Cambio), cambio, actual.SaldoPorPagar, venta.Lineas, actual.Version, registrados, turno.Valor.Id));
            },
            cancelacion);
    }

    private static bool MismosPagos(IReadOnlyList<PagoGuardado> guardados, IReadOnlyList<PagoPorCobrar> pedidos, Guid documentoId) =>
        guardados.Count == pedidos.Count
        && pedidos.All(p => guardados.SingleOrDefault(g => g.Id == p.PagoId) is { } g
            && g.DocumentoId == documentoId && g.DocumentoTipo == RegistroDePagos.DocumentoDeVenta && g.FormaPagoId == p.FormaPagoId && g.Importe == p.Importe && g.Referencia == p.Referencia);
}

/// <summary>
/// <c>POST /pos/cobros</c> para <c>ven.documento</c>, <c>GET /pos/pagos/{pagoId}</c> y <c>GET /pos/pendientes-cobro</c> (SPEC-POS-001 §5.1). Un cobro menor al saldo es válido y
/// deja el resto pendiente; el exceso sale como cambio solo del efectivo; <c>IPagosDeDocumento</c> bloquea el documento, de modo que dos cajas no cobran el mismo saldo: la
/// segunda recibe el saldo que quedó y quién cobró. Un cobro no mueve inventario (regla dura 10). El abono de crédito (<c>fin.abono</c>) lo cobra <see cref="CobrarAbonos"/>.
/// </summary>
public sealed class CobrarDocumentos(
    IConexionOperacion operacion, IConsultaDeDocumentos documentos, IPagosDeDocumento aplicacion, RegistroDePagos pagos)
{
    public const string CodigoSinSaldo = "ven.documento.sin_saldo";
    public const string CodigoPagoExcedeSaldo = "ven.documento.pago_excede_saldo";
    public const string CodigoCancelado = "ven.documento.cancelado";

    public Task<Resultado<CobroRegistradoDto>> CobrarAsync(SesionActual sesion, CobroPeticion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (datos.DocumentoTipo != RegistroDePagos.DocumentoDeVenta)
                {
                    return Resultado.Fallo<CobroRegistradoDto>(
                        datos.DocumentoTipo is null or "" ? ErroresCaja.DatoInvalido("documentoTipo", "Es obligatorio.") : new ErrorRegla(ErroresCaja.CobroDocumentoTipoNoValido, "En esta entrega la caja solo cobra documentos de venta (ven.documento)."));
                }

                if (datos.DocumentoId is not { } documentoId || documentoId == Guid.Empty)
                {
                    return Resultado.Fallo<CobroRegistradoDto>(ErroresCaja.DatoInvalido("documentoId", "Es obligatorio."));
                }

                var turno = await pagos.TurnoParaCobrarAsync(sesion, ct);
                if (!turno.EsCorrecto)
                {
                    return Resultado.Fallo<CobroRegistradoDto>(turno.Error!);
                }

                var validados = await pagos.ValidarAsync(sesion, datos.Pagos, false, ct);
                if (!validados.EsCorrecto)
                {
                    return Resultado.Fallo<CobroRegistradoDto>(validados.Error!);
                }

                var porCobrar = validados.Valor;
                var documento = await documentos.ObtenerAsync(documentoId, ct);
                var existentes = await pagos.ExistentesAsync(sesion, [.. porCobrar.Select(p => p.PagoId)], ct);
                if (existentes.Count > 0)
                {
                    var otro = existentes[0];
                    return Resultado.Fallo<CobroRegistradoDto>(
                        ErroresCaja.PagoYaRegistrado(otro.Id, otro.DocumentoId, otro.DocumentoId == documentoId ? documento?.Folio : null));
                }

                if (documento is null)
                {
                    return Resultado.Fallo<CobroRegistradoDto>(ErroresCaja.NoExiste());
                }

                if (documento.Estado != "confirmado")
                {
                    return Resultado.Fallo<CobroRegistradoDto>(new ErrorRegla(CodigoCancelado, "El documento está cancelado."));
                }

                if (documento.SaldoPorPagar <= 0m)
                {
                    return Resultado.Fallo<CobroRegistradoDto>(await ConQuienCobroAsync(sesion, SinSaldo(0m), documentoId, ct));
                }

                // Lo que cabe en el documento; el resto es cambio y solo puede salir del efectivo recibido.
                var entregado = porCobrar.Sum(p => p.Importe);
                var aplicable = Math.Min(entregado, documento.SaldoPorPagar);
                var reparto = RepartoDePagos.Repartir(porCobrar, entregado - aplicable);
                if (reparto is null)
                {
                    return Resultado.Fallo<CobroRegistradoDto>(await ConQuienCobroAsync(sesion, ExcedeSaldo(documento.SaldoPorPagar), documentoId, ct));
                }

                // Orden de bloqueo (IT-145, auditoría H1): turno → documento (VEN lo bloquea al aplicar) → pagos. Es el del reembolso; guardar los pagos antes de bloquear el
                // documento abría un bloqueo mutuo con la cancelación o devolución del mismo documento. Todo va en la misma transacción: un fallo posterior revierte lo aplicado.
                var saldo = documento.SaldoPorPagar;
                var pagado = false;
                foreach (var r in reparto.Where(r => r.Aplicado > 0m))
                {
                    var aplicado = await aplicacion.AplicarAsync(documentoId, r.Pago.PagoId, r.Aplicado, ct);
                    if (!aplicado.EsCorrecto)
                    {
                        // La otra caja se adelantó entre la lectura y el bloqueo: se dice cuánto queda y quién cobró; no se registra nada.
                        var e = aplicado.Error!;
                        var saldoVigente = e.Datos is { } d && d.TryGetValue("saldoPorPagar", out var s) && s is decimal v ? v : 0m;
                        return Resultado.Fallo<CobroRegistradoDto>(
                            e.Codigo switch
                            {
                                CodigoPagoExcedeSaldo => await ConQuienCobroAsync(sesion, ExcedeSaldo(saldoVigente), documentoId, ct),
                                CodigoSinSaldo => await ConQuienCobroAsync(sesion, SinSaldo(saldoVigente), documentoId, ct),
                                _ => e,
                            });
                    }

                    saldo = aplicado.Valor.SaldoPorPagar;
                    pagado = aplicado.Valor.Pagado;
                }

                var error = await pagos.GuardarAsync(sesion, turno.Valor, RegistroDePagos.DocumentoDeVenta, documentoId, documento.Folio, reparto, ct);
                if (error is not null)
                {
                    return Resultado.Fallo<CobroRegistradoDto>(error);
                }

                return Resultado.Correcto(
                    new CobroRegistradoDto(
                        RegistroDePagos.DocumentoDeVenta, documentoId, documento.Folio, reparto.Sum(r => r.Aplicado) + 0.00m, reparto.Sum(r => r.Cambio) + 0.00m, saldo, pagado || saldo <= 0m,
                        RegistroDePagos.Dtos(reparto), turno.Valor.Id));
            },
            cancelacion);
    }

    private static ErrorRegla SinSaldo(decimal saldo) =>
        new(CodigoSinSaldo, "El documento ya no tiene saldo por cobrar.") { Datos = new Dictionary<string, object?> { ["saldoPorPagar"] = saldo } };

    private static ErrorRegla ExcedeSaldo(decimal saldo) =>
        new(ErroresCaja.CodigoCobroExcedeSaldo, "Lo entregado es mayor que el saldo del documento y el exceso no puede salir como cambio.")
        {
            Datos = new Dictionary<string, object?> { ["saldoPorPagar"] = saldo },
        };

    private async Task<ErrorRegla> ConQuienCobroAsync(SesionActual sesion, ErrorRegla error, Guid documentoId, CancellationToken ct)
    {
        var quien = await pagos.UltimoCobroAsync(sesion, RegistroDePagos.DocumentoDeVenta, documentoId, ct);
        var datos = new Dictionary<string, object?>(error.Datos ?? new Dictionary<string, object?>());
        if (quien is not null)
        {
            datos["cobradoPor"] = quien;
        }

        return new ErrorRegla(error.Codigo, error.Mensaje, error.Detalle) { Datos = datos };
    }

    /// <summary><c>GET /pos/pagos/{pagoId}</c>: solo pagos de un turno del propio usuario; 200 es que el dinero ya está registrado.</summary>
    public async Task<Resultado<PagoConsultadoDto>> ObtenerPagoAsync(SesionActual sesion, Guid pagoId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var pago = await pagos.UnoAsync(sesion, pagoId, ct);
        if (pago is null || pago.CreadoPor != sesion.UsuarioId)
        {
            return Resultado.Fallo<PagoConsultadoDto>(ErroresCaja.NoExiste());
        }

        return Resultado.Correcto(new PagoConsultadoDto(pago.Id, pago.FormaPagoId, pago.Importe, pago.Cambio, pago.DocumentoTipo, pago.DocumentoId, pago.Estado));
    }

    /// <summary><c>GET /pos/pendientes-cobro</c>: los documentos sin crédito con saldo, del más antiguo al más reciente (los obtiene VEN).</summary>
    public async Task<Resultado<PaginaDeDatos<PendienteDeCobroDto>>> PendientesAsync(SesionActual sesion, FiltroDePendientes filtro, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var resultado = await documentos.PendientesDeCobroAsync(filtro, pagina.Pagina, pagina.Tamano, ct);
        return Resultado.Correcto(
            new PaginaDeDatos<PendienteDeCobroDto>(
                [.. resultado.Elementos.Select(p => new PendienteDeCobroDto(
                    RegistroDePagos.DocumentoDeVenta, p.DocumentoId, p.Folio, new PersonaDto(p.Cliente.Id, p.Cliente.Nombre), new PersonaDto(p.Vendedor.Id, p.Vendedor.Nombre), p.Total, p.SaldoPorPagar,
                    p.CreadoEn, p.OrigenTipo))],
                pagina.Pagina, pagina.Tamano, resultado.Total));
    }
}
