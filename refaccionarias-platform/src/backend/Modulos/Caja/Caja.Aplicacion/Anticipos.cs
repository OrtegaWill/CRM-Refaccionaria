using Plataforma.Caja.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Caja.Aplicacion;

/// <summary>El bloque <c>anticipo</c> de <c>POST /pos/cobros</c> con <c>documentoTipo: "ven.anticipo"</c> (SPEC-VEN-003 §5.1). <c>origenTipo</c> y <c>origenId</c> son opacos y van juntos; <c>importe</c> es lo que vale el anticipo (DEC-188).</summary>
public sealed record AnticipoPeticion(Guid? ClienteId, string? OrigenTipo, Guid? OrigenId, Guid? MotivoId, string? Observaciones, decimal? Importe = null);

public sealed record AnticipoCobradoDetalleDto(Guid Id, string Folio, decimal Importe, decimal Saldo);

/// <summary>La respuesta 201 de recibir un anticipo: la de un cobro y el bloque <c>anticipo</c>.</summary>
public sealed record AnticipoCobradoDto(
    string DocumentoTipo, Guid DocumentoId, string Folio, decimal Aplicado, decimal Cambio, IReadOnlyList<PagoRegistradoDto> Pagos, Guid TurnoId, AnticipoCobradoDetalleDto Anticipo);

/// <summary>
/// <c>POST /pos/cobros</c> con <c>documentoTipo: "ven.anticipo"</c> (SPEC-VEN-003 §5.1, «Recibir»; BR-VEN-012). El anticipo es dinero adelantado, no una venta: POS abre la transacción, toma el
/// turno <c>FOR SHARE</c> (el mismo primer paso que cobrar y abonar), valida los pagos, llama a VEN (<see cref="IAnticipos.RecibirAsync"/>: folio, anticipo, bitácora y evento) y guarda los pagos con
/// <c>pagadoTipo: "ven.anticipo"</c>. Todo o nada. El anticipo vale <c>anticipo.importe</c>; el cambio es <c>Σ pagos − anticipo.importe</c> y solo sale del efectivo, como en un cobro (DEC-188).
/// </summary>
public sealed class CobrarAnticipos(IConexionOperacion operacion, IAnticipos anticipos, RegistroDePagos pagos)
{
    public const string DocumentoDeAnticipo = "ven.anticipo";
    public const string PermisoDeRecibir = PermisosDeVentas.AnticipoRecibir;

    public Task<Resultado<AnticipoCobradoDto>> CobrarAsync(SesionActual sesion, CobroPeticion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                if (datos.DocumentoId is not { } anticipoId || anticipoId == Guid.Empty)
                {
                    errores.Add(new DetalleError("documentoId", "Es obligatorio: es el anticipoId que genera la terminal."));
                }

                var cuerpo = datos.Anticipo;
                if (cuerpo?.ClienteId is not { } clienteId || clienteId == Guid.Empty)
                {
                    errores.Add(new DetalleError("anticipo.clienteId", "Es obligatorio."));
                }

                var importe = Validacion.Importe("anticipo.importe", cuerpo?.Importe, false, errores);
                if ((cuerpo?.OrigenTipo is null) != (cuerpo?.OrigenId is null))
                {
                    errores.Add(new DetalleError("anticipo.origenTipo", "El origen lleva tipo e identificador, o ninguno de los dos."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<AnticipoCobradoDto>(ErroresCaja.DatosInvalidos(errores));
                }

                var turno = await pagos.TurnoParaCobrarAsync(sesion, ct);
                if (!turno.EsCorrecto)
                {
                    return Resultado.Fallo<AnticipoCobradoDto>(turno.Error!);
                }

                var validados = await pagos.ValidarAsync(sesion, datos.Pagos, false, ct);
                if (!validados.EsCorrecto)
                {
                    return Resultado.Fallo<AnticipoCobradoDto>(validados.Error!);
                }

                var porCobrar = validados.Valor;
                var existentes = await pagos.ExistentesAsync(sesion, [.. porCobrar.Select(p => p.PagoId)], ct);
                if (existentes.Count > 0)
                {
                    var otro = existentes[0];
                    return Resultado.Fallo<AnticipoCobradoDto>(ErroresCaja.PagoYaRegistrado(otro.Id, otro.DocumentoId, null));
                }

                var entregado = porCobrar.Sum(p => p.Importe);
                if (importe!.Value > entregado)
                {
                    return Resultado.Fallo<AnticipoCobradoDto>(ErroresCaja.DatoInvalido("anticipo.importe", "No puede ser mayor que la suma de los pagos."));
                }

                var reparto = RepartoDePagos.Repartir(porCobrar, entregado - importe.Value);
                if (reparto is null)
                {
                    return Resultado.Fallo<AnticipoCobradoDto>(ErroresCaja.CambioMayorAlEfectivo());
                }

                var origen = cuerpo!.OrigenTipo is { } tipo && cuerpo.OrigenId is { } id ? new OrigenDeDocumento(tipo, id) : null;
                var recibido = await anticipos.RecibirAsync(
                    new RecibirAnticipoComando(datos.DocumentoId!.Value, cuerpo.ClienteId!.Value, origen, cuerpo.MotivoId, cuerpo.Observaciones, importe.Value, turno.Valor.Id), ct);
                if (!recibido.EsCorrecto)
                {
                    return Resultado.Fallo<AnticipoCobradoDto>(recibido.Error!);
                }

                var anticipo = recibido.Valor;
                var error = await pagos.GuardarAsync(sesion, turno.Valor, DocumentoDeAnticipo, anticipo.Id, anticipo.Folio, reparto, ct);
                if (error is not null)
                {
                    return Resultado.Fallo<AnticipoCobradoDto>(error);
                }

                return Resultado.Correcto(
                    new AnticipoCobradoDto(
                        DocumentoDeAnticipo, anticipo.Id, anticipo.Folio, importe.Value + 0.00m, reparto.Sum(r => r.Cambio) + 0.00m, RegistroDePagos.Dtos(reparto), turno.Valor.Id,
                        new AnticipoCobradoDetalleDto(anticipo.Id, anticipo.Folio, anticipo.Importe + 0.00m, anticipo.Saldo + 0.00m)));
            },
            cancelacion);
    }
}
