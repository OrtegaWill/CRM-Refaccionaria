using System.Text.Json;
using System.Text.Json.Serialization;
using Plataforma.Caja.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;

namespace Plataforma.Caja.Aplicacion;

/// <summary>Un importe del abono dirigido a un documento por cobrar. Sin aplicaciones, FIN aplica por antigüedad.</summary>
public sealed record AplicacionDeAbonoPeticion(Guid? DocumentoPorCobrarId, decimal? Importe);

/// <summary>El descuento por liquidación (SPEC-FIN-001 §15.3): <c>tipo</c>, <c>porcentaje</c> o <c>monto</c>; <c>valor</c>, de dos decimales como máximo. Su autorización va en <c>autorizacionId</c> del cobro.</summary>
public sealed record DescuentoDeAbonoPeticion(string? Tipo, decimal? Valor);

/// <summary>El bloque <c>abono</c> del cuerpo de <c>POST /pos/cobros</c> con <c>documentoTipo: "fin.abono"</c> (SPEC-FIN-001 §5.1). <c>excedente</c>: <c>saldoFavor</c> o <c>cambio</c>.</summary>
public sealed record AbonoPeticion(Guid? TerceroId, IReadOnlyList<AplicacionDeAbonoPeticion>? Aplicaciones, string? Excedente, string? Observaciones, DescuentoDeAbonoPeticion? Descuento = null);

/// <summary><c>importe</c> es el dinero y <c>descuento</c>, la parte del descuento por liquidación de ese documento (cero si no hubo).</summary>
public sealed record AplicacionDeAbonoDto(Guid DocumentoPorCobrarId, string Folio, decimal Importe, decimal SaldoDespues, decimal Descuento = 0m);

/// <summary>El descuento por liquidación otorgado (SPEC-FIN-001 §15.6). No es un pago ni entra al corte.</summary>
public sealed record DescuentoDeAbonoDto(string Tipo, decimal Valor, decimal Importe, decimal SaldoTotal, Guid AutorizacionId)
{
    public static DescuentoDeAbonoDto? De(DescuentoAplicado? d) => d is null ? null : new(d.Tipo, d.Valor + 0.00m, d.Importe + 0.00m, d.SaldoTotal + 0.00m, d.AutorizacionId);
}

/// <summary>Una aplicación en la copia del abono. Si hubo descuento, la primera lleva también lo otorgado (<c>otorgado</c>): así la copia no necesita más columnas y las anteriores se leen igual.</summary>
internal sealed record AplicacionEnCopia(
    Guid DocumentoPorCobrarId, string Folio, decimal Importe, decimal SaldoDespues, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] decimal Descuento = 0m,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DescuentoDeAbonoDto? Otorgado = null);

public sealed record SaldoFavorDeAbonoDto(Guid Id, decimal Importe);

public sealed record AbonoCobradoDetalleDto(
    Guid Id, string Folio, Guid TerceroId, string TerceroNombre, string Moneda, decimal Importe, IReadOnlyList<AplicacionDeAbonoDto> Aplicaciones,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SaldoFavorDeAbonoDto? SaldoFavor, decimal SaldoRestanteDelCliente,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DescuentoDeAbonoDto? Descuento = null);

/// <summary>La respuesta 201 de un abono por caja: la de un cobro con <c>documentoTipo: "fin.abono"</c> y el bloque <c>abono</c> (SPEC-FIN-001 §5.1).</summary>
public sealed record AbonoCobradoDto(
    string DocumentoTipo, Guid DocumentoId, string Folio, decimal Aplicado, decimal Cambio, IReadOnlyList<PagoRegistradoDto> Pagos, Guid TurnoId, AbonoCobradoDetalleDto Abono);

/// <summary>El abono tal como se guardó al cobrarlo, para su comprobante.</summary>
public sealed record AbonoDeComprobanteDto(
    Guid Id, string Folio, DateTimeOffset CreadoEn, Guid TerceroId, string TerceroNombre, string Moneda, decimal Importe, decimal Cambio, IReadOnlyList<AplicacionDeAbonoDto> Aplicaciones, decimal SaldoRestanteDelCliente,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DescuentoDeAbonoDto? Descuento = null);

/// <summary>Copia del abono cobrado (<c>pos_abono_cobrado</c>): POS no lee las tablas de FIN.</summary>
public sealed class AbonosCobrados(ComandosSql sql)
{
    public Task<int> GuardarAsync(
        SesionActual sesion, Guid turnoId, Guid abonoId, AbonoRegistrado abono, string moneda, DateTimeOffset ahora, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(abono);
        var aplicaciones = JsonSerializer.Serialize(
            abono.Aplicaciones.Select((a, i) => new AplicacionEnCopia(a.DocumentoPorCobrarId, a.Folio, a.Importe, a.SaldoDespues, a.Descuento, i == 0 ? DescuentoDeAbonoDto.De(abono.Descuento) : null)), RespuestasApi.OpcionesJson);
        return sql.EjecutarAsync(
            "INSERT INTO pos_abono_cobrado (id, empresa_id, sucursal_id, turno_id, folio, tercero_id, tercero_nombre, moneda, importe, cambio, saldo_restante, aplicaciones, " + Utiles.ColumnasDeCreacion
            + ") VALUES (@id, @e, @s, @t, @fo, @te, @tn, @mon, @imp, @cam, @sal, @ap, " + Utiles.ValoresDeCreacion + ")",
            ct,
            Utiles.Origen(Actor.De(sesion), ahora).Con(
                ("@id", abonoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@t", turnoId), ("@fo", abono.Folio), ("@te", abono.TerceroId), ("@tn", abono.TerceroNombre), ("@mon", moneda), ("@imp", abono.Importe),
                ("@cam", abono.Cambio), ("@sal", abono.SaldoRestanteDelCliente), ("@ap", aplicaciones)));
    }

    public async Task<AbonoDeComprobanteDto?> ObtenerAsync(SesionActual sesion, Guid abonoId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var filas = await sql.ListarAsync(
            "SELECT id, folio, creado_en, tercero_id, tercero_nombre, importe, cambio, saldo_restante, aplicaciones, moneda FROM pos_abono_cobrado WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
            l =>
            {
                var aplicaciones = JsonSerializer.Deserialize<List<AplicacionEnCopia>>(l.GetString(8), RespuestasApi.OpcionesJson) ?? [];
                return new AbonoDeComprobanteDto(
                    l.GetGuid(0), l.GetString(1), ComandosSql.Fecha(l, 2), l.GetGuid(3), l.GetString(4), l.GetString(9), l.GetDecimal(5), l.GetDecimal(6),
                    [.. aplicaciones.Select(a => new AplicacionDeAbonoDto(a.DocumentoPorCobrarId, a.Folio, a.Importe, a.SaldoDespues, a.Descuento))], l.GetDecimal(7),
                    aplicaciones.Select(a => a.Otorgado).FirstOrDefault(d => d is not null));
            },
            ct, ("@id", abonoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return filas.Count == 0 ? null : filas[0];
    }
}

/// <summary>
/// <c>POST /pos/cobros</c> con <c>documentoTipo: "fin.abono"</c> (SPEC-POS-001 §5.1, SPEC-FIN-001 §5.1). El abono es un pago en un turno: POS abre la transacción, valida y guarda los pagos y
/// llama a FIN por <see cref="IAbonos"/> (nunca a sus tablas), que bloquea los documentos y aplica. El turno se toma <c>FOR SHARE</c> antes que FIN, el mismo orden que el cobro de una
/// venta. Todo o nada: si FIN o un pago fallan, no queda abono, ni pago, ni copia. El importe del abono es lo entregado menos el cambio que FIN devuelva.
/// </summary>
public sealed class CobrarAbonos(IConexionOperacion operacion, IIntegracionOpcional<IAbonos> fin, RegistroDePagos pagos, AbonosCobrados copias, IConfiguracionDeEmpresa empresa, RegistroDeCambios registro, IReloj reloj)
{
    public const string DocumentoDeAbono = "fin.abono";
    public const string PermisoDeAbonar = "fin.abono.registrar";

    public Task<Resultado<AbonoCobradoDto>> CobrarAsync(SesionActual sesion, CobroPeticion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var abonos = await fin.ObtenerAsync(ct);
                if (abonos is null)
                {
                    return Resultado.Fallo<AbonoCobradoDto>(ErroresCaja.CobroDeAbonoNoDisponible());
                }

                var errores = new List<DetalleError>();
                if (datos.DocumentoId is not { } abonoId || abonoId == Guid.Empty)
                {
                    errores.Add(new DetalleError("documentoId", "Es obligatorio: es el abonoId que genera la terminal."));
                }

                var cuerpo = datos.Abono;
                if (cuerpo?.TerceroId is not { } terceroId || terceroId == Guid.Empty)
                {
                    errores.Add(new DetalleError("abono.terceroId", "Es obligatorio."));
                }

                ExcedenteDeAbono? excedente = null;
                if (cuerpo?.Excedente is { } texto)
                {
                    switch (texto)
                    {
                        case "saldoFavor":
                            excedente = ExcedenteDeAbono.SaldoFavor;
                            break;
                        case "cambio":
                            excedente = ExcedenteDeAbono.Cambio;
                            break;
                        default:
                            errores.Add(new DetalleError("abono.excedente", "Debe ser saldoFavor o cambio."));
                            break;
                    }
                }

                if (cuerpo?.Observaciones is { Length: > 500 })
                {
                    errores.Add(new DetalleError("abono.observaciones", "No puede pasar de 500 caracteres."));
                }

                DescuentoSolicitado? descuento = null;
                if (cuerpo?.Descuento is { } pedido)
                {
                    // Aquí solo la forma: que el descuento liquide el adeudo y deje algo por cobrar lo decide FIN con los saldos bloqueados (SPEC-FIN-001 §15.2).
                    if (pedido.Tipo is not (TiposDeDescuento.Porcentaje or TiposDeDescuento.Monto))
                    {
                        errores.Add(new DetalleError("abono.descuento.tipo", "Debe ser porcentaje o monto."));
                    }

                    if (pedido.Valor is not { } valor || valor <= 0m || decimal.Round(valor, 2) != valor || (pedido.Tipo == TiposDeDescuento.Porcentaje && valor >= 100m))
                    {
                        errores.Add(new DetalleError("abono.descuento.valor", "Debe ser mayor que cero y de dos decimales como máximo; un porcentaje, menor que 100."));
                    }
                    else
                    {
                        descuento = new DescuentoSolicitado(pedido.Tipo ?? string.Empty, valor);
                    }

                    if (excedente == ExcedenteDeAbono.SaldoFavor)
                    {
                        errores.Add(new DetalleError("abono.excedente", "Con descuento por liquidación el excedente solo puede ser cambio."));
                    }
                }

                var aplicaciones = new List<AplicacionDeAbonoSolicitada>();
                for (var i = 0; i < (cuerpo?.Aplicaciones?.Count ?? 0); i++)
                {
                    var a = cuerpo!.Aplicaciones![i];
                    if (a.DocumentoPorCobrarId is not { } doc || doc == Guid.Empty || a.Importe is not { } importe || importe <= 0m)
                    {
                        errores.Add(new DetalleError($"abono.aplicaciones[{i}]", "Debe indicar el documento por cobrar y un importe mayor que cero."));
                    }
                    else
                    {
                        aplicaciones.Add(new AplicacionDeAbonoSolicitada(doc, importe));
                    }
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<AbonoCobradoDto>(ErroresCaja.DatosInvalidos(errores));
                }

                var turno = await pagos.TurnoParaCobrarAsync(sesion, ct);
                if (!turno.EsCorrecto)
                {
                    return Resultado.Fallo<AbonoCobradoDto>(turno.Error!);
                }

                var validados = await pagos.ValidarAsync(sesion, datos.Pagos, false, ct);
                if (!validados.EsCorrecto)
                {
                    return Resultado.Fallo<AbonoCobradoDto>(validados.Error!);
                }

                var porCobrar = validados.Valor;
                var existentes = await pagos.ExistentesAsync(sesion, [.. porCobrar.Select(p => p.PagoId)], ct);
                if (existentes.Count > 0)
                {
                    var otro = existentes[0];
                    return Resultado.Fallo<AbonoCobradoDto>(ErroresCaja.PagoYaRegistrado(otro.Id, otro.DocumentoId, null));
                }

                var ahora = reloj.Ahora;
                var comando = new RegistrarAbonoComando(
                    datos.DocumentoId!.Value, cuerpo!.TerceroId!.Value, aplicaciones.Count == 0 ? null : aplicaciones, excedente, cuerpo.Observaciones,
                    porCobrar.Sum(p => p.Importe), porCobrar.Where(p => p.EsEfectivo).Sum(p => p.Importe), [.. porCobrar.Select(p => p.PagoId)], turno.Valor.Id, ahora,
                    descuento, datos.AutorizacionId);
                var registrado = await abonos.RegistrarAsync(comando, ct);
                if (!registrado.EsCorrecto)
                {
                    return Resultado.Fallo<AbonoCobradoDto>(registrado.Error!);
                }

                var abono = registrado.Valor;
                var reparto = RepartoDePagos.Repartir(porCobrar, abono.Cambio);
                if (reparto is null)
                {
                    return Resultado.Fallo<AbonoCobradoDto>(ErroresCaja.CambioMayorAlEfectivo());
                }

                var error = await pagos.GuardarAsync(sesion, turno.Valor, DocumentoDeAbono, abono.Id, abono.Folio, reparto, ct);
                if (error is not null)
                {
                    return Resultado.Fallo<AbonoCobradoDto>(error);
                }

                // La misma fuente que el documento de venta (VEN): la moneda de la empresa; se copia al cobrar.
                var moneda = await empresa.MonedaAsync(sesion.EmpresaId, ct) ?? string.Empty;
                _ = await copias.GuardarAsync(sesion, turno.Valor.Id, abono.Id, abono, moneda, Utiles.Truncar(ahora), ct);
                await registro.BitacoraAsync(
                    "pos_abono_cobrado", abono.Id, "registrar", null,
                    new Dictionary<string, object?> { ["folio"] = abono.Folio, ["turnoId"] = turno.Valor.Id, ["terceroId"] = abono.TerceroId, ["importe"] = abono.Importe, ["cambio"] = abono.Cambio }, ct);

                return Resultado.Correcto(
                    new AbonoCobradoDto(
                        DocumentoDeAbono, abono.Id, abono.Folio, abono.Importe + 0.00m, abono.Cambio + 0.00m, RegistroDePagos.Dtos(reparto), turno.Valor.Id,
                        new AbonoCobradoDetalleDto(
                            abono.Id, abono.Folio, abono.TerceroId, abono.TerceroNombre, moneda, abono.Importe + 0.00m,
                            [.. abono.Aplicaciones.Select(a => new AplicacionDeAbonoDto(a.DocumentoPorCobrarId, a.Folio, a.Importe + 0.00m, a.SaldoDespues + 0.00m, a.Descuento + 0.00m))],
                            abono.SaldoFavor is { } f ? new SaldoFavorDeAbonoDto(f.Id, f.Importe + 0.00m) : null, abono.SaldoRestanteDelCliente + 0.00m, DescuentoDeAbonoDto.De(abono.Descuento))));
            },
            cancelacion);
    }
}
