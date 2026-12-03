using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Terceros.Contratos;
using Plataforma.Ventas.Contratos;
using Plataforma.Ventas.Dominio;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>Cuerpo de <c>POST /ven/documentos/{id}/aplicar-saldo-favor</c>: el identificador lo genera la terminal.</summary>
public sealed record AplicarSaldoFavorPeticion(Guid AplicacionId, decimal? Importe, int? Version);

/// <summary>Lo que quedó del documento y del cliente al aplicar su saldo a favor.</summary>
public sealed record SaldoFavorAplicadoADocumento(Guid DocumentoId, string Folio, decimal Aplicado, decimal SaldoPorPagar, decimal SaldoFavorRestante, bool Pagado, int Version);

/// <summary>
/// Aplicar el saldo a favor del cliente de un documento (SPEC-VEN-003 §5.1, «Saldo a favor y su aplicación»). No es un pago: no pasa por caja ni por turno. <b>Nunca abre transacción</b>: la abre su ruta
/// con <see cref="ReintentoDeOperacion"/>. Orden de bloqueo: documento (<c>FOR UPDATE</c>) -> FIN (filas de saldo, del más antiguo al más reciente) -> inserciones, bitácora y evento.
/// Idempotente por <c>aplicacionId</c> (llave primaria de <c>ven_documento_pago_aplicado</c>).
/// </summary>
public sealed class AplicarSaldoFavor(
    IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, LectorDeDocumento lector, ITerceros terceros, IIntegracionOpcional<ISaldosFavor> saldosFavor, IReloj reloj,
    RegistroDeVentas registro)
{
    public const string OrigenDeAplicacion = "ven.aplicacion_saldo_favor";

    public async Task<Resultado<SaldoFavorAplicadoADocumento>> AplicarAsync(Guid documentoId, AplicarSaldoFavorPeticion peticion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("Aplicar el saldo a favor se hace dentro de una transacción (SPEC-VEN-003 §5.1).");
        }

        var sesion = contexto.SesionRequerida;
        var actor = Actor.De(sesion);
        var errores = new List<DetalleError>();
        if (peticion.AplicacionId == Guid.Empty)
        {
            errores.Add(new DetalleError("aplicacionId", "Es obligatorio: lo genera la terminal."));
        }

        if (peticion.Importe is not { } importe || importe <= 0 || Utiles.PasaDe(importe, 2))
        {
            errores.Add(new DetalleError("importe", "Debe ser mayor que cero, con dos decimales como máximo."));
        }

        if (peticion.Version is null)
        {
            errores.Add(new DetalleError("version", "Es obligatoria: la del documento que se consultó."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<SaldoFavorAplicadoADocumento>(ErroresVentas.DatosInvalidos(errores));
        }

        var aplicar = peticion.Importe!.Value;

        // 1) El documento, bloqueado.
        var documento = await lector.CargarAsync(documentoId, bloquear: true, cancelacion);
        if (documento is null)
        {
            return Resultado.Fallo<SaldoFavorAplicadoADocumento>(ErroresVentas.NoExiste("El documento"));
        }

        var previas = await sql.ListarAsync(
            "SELECT documento_id, tipo, importe, saldo_resultante FROM ven_documento_pago_aplicado WHERE id = @a AND empresa_id = @e AND sucursal_id = @s",
            l => (Documento: l.GetGuid(0), Tipo: l.GetString(1), Importe: l.GetDecimal(2), Saldo: l.GetDecimal(3)), cancelacion,
            ("@a", peticion.AplicacionId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        if (previas.Count > 0)
        {
            var p = previas[0];
            return Resultado.Fallo<SaldoFavorAplicadoADocumento>(
                ErroresVentas.AplicacionRepetida(peticion.AplicacionId, p.Documento == documentoId && p.Tipo == "saldoFavor" ? new { documentoId, aplicado = p.Importe, saldoPorPagar = p.Saldo } : null));
        }

        if (documento.Estado != "confirmado")
        {
            return Resultado.Fallo<SaldoFavorAplicadoADocumento>(ErroresVentas.Cancelado());
        }

        if (peticion.Version != documento.Version)
        {
            return Resultado.Fallo<SaldoFavorAplicadoADocumento>(ErroresVentas.VersionObsoleta("El documento"));
        }

        if (documento.Saldo <= 0)
        {
            return Resultado.Fallo<SaldoFavorAplicadoADocumento>(ErroresVentas.SinSaldo(documento.Saldo));
        }

        if (aplicar > documento.Saldo)
        {
            return Resultado.Fallo<SaldoFavorAplicadoADocumento>(ErroresVentas.PagoExcedeSaldo(documento.Saldo));
        }

        var cliente = await terceros.ObtenerAsync(sesion.EmpresaId, documento.ClienteId, cancelacion);
        if (cliente is null || cliente.EsPublicoGeneral)
        {
            return Resultado.Fallo<SaldoFavorAplicadoADocumento>(ErroresVentas.SaldoFavorSinCliente());
        }

        if (await saldosFavor.ObtenerAsync(cancelacion) is not { } favor)
        {
            return Resultado.Fallo<SaldoFavorAplicadoADocumento>(ErroresVentas.SaldoFavorNoDisponible());
        }

        // 2) FIN: del más antiguo al más reciente; rechaza si no alcanza (el del cliente, no el de otro).
        var aplicado = await favor.AplicarAsync(documento.ClienteId, new OrigenDeOperacion(OrigenDeAplicacion, peticion.AplicacionId), aplicar, cancelacion);
        if (!aplicado.EsCorrecto)
        {
            var e = aplicado.Error!;
            return Resultado.Fallo<SaldoFavorAplicadoADocumento>(
                e.Datos is { } d && d.TryGetValue("disponible", out var disponible) ? ErroresVentas.SaldoFavorInsuficiente(disponible is decimal v ? v : 0m) : e);
        }

        // 3) Registros nuevos y el documento.
        var saldo = documento.Saldo - aplicar;
        var saldoFavor = documento.SaldoFavor + aplicar;
        var origen = Utiles.Origen(actor, reloj.Ahora);
        _ = await sql.EjecutarAsync(
            $"UPDATE ven_documento SET importe_saldo_favor = @sf, saldo_por_pagar = @saldo, {Utiles.AsignacionDeCambio} WHERE id = @d AND empresa_id = @e AND sucursal_id = @s",
            cancelacion, origen.Con(("@sf", saldoFavor), ("@saldo", saldo), ("@d", documento.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO ven_documento_pago_aplicado (id, empresa_id, sucursal_id, documento_id, tipo, importe, saldo_resultante, pagado_resultante, "
                + $"{Utiles.ColumnasDeCreacion}) VALUES (@a, @e, @s, @d, 'saldoFavor', @i, @saldo, @pagado, {Utiles.ValoresDeCreacion})",
                cancelacion, origen.Con(("@a", peticion.AplicacionId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@d", documento.Id), ("@i", aplicar), ("@saldo", saldo), ("@pagado", documento.Pagado)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            return Resultado.Fallo<SaldoFavorAplicadoADocumento>(ErroresVentas.AplicacionRepetida(peticion.AplicacionId, null));
        }

        var version = documento.Version + 1;
        await registro.BitacoraAsync(
            "ven_documento", documento.Id, "aplicar_saldo_favor", new Dictionary<string, object?> { ["importeSaldoFavor"] = documento.SaldoFavor, ["saldoPorPagar"] = documento.Saldo },
            new Dictionary<string, object?> { ["aplicacionId"] = peticion.AplicacionId, ["importe"] = aplicar, ["importeSaldoFavor"] = saldoFavor, ["saldoPorPagar"] = saldo, ["version"] = version }, cancelacion);
        var causa = new { tipo = "saldoFavor", id = peticion.AplicacionId, importe = aplicar };
        if (saldo == 0)
        {
            await registro.EventoAsync(
                actor, EventosDeVentas.DocumentoPagado,
                new
                {
                    documentoId = documento.Id,
                    folio = documento.Folio,
                    clienteId = documento.ClienteId,
                    total = documento.Total,
                    cubiertoConCredito = documento.ImporteACredito > 0,
                    estado = documento.Estado,
                    causa,
                    importeACredito = documento.ImporteACredito,
                    importePagado = documento.Pagado,
                    importeAnticipos = documento.Anticipos,
                    importeSaldoFavor = saldoFavor,
                    importeDevuelto = documento.Devuelto,
                    saldoPorPagar = saldo,
                    version,
                },
                cancelacion);
        }
        else
        {
            await registro.EventoAsync(
                actor, EventosDeVentas.DocumentoSaldoActualizado,
                new
                {
                    documentoId = documento.Id,
                    folio = documento.Folio,
                    estado = documento.Estado,
                    causa,
                    importeACredito = documento.ImporteACredito,
                    importePagado = documento.Pagado,
                    importeAnticipos = documento.Anticipos,
                    importeSaldoFavor = saldoFavor,
                    importeDevuelto = documento.Devuelto,
                    saldoPorPagar = saldo,
                    version,
                },
                cancelacion);
        }

        return Resultado.Correcto(new SaldoFavorAplicadoADocumento(documento.Id, documento.Folio, aplicar, saldo, aplicado.Valor.SaldoRestante, saldo == 0, version));
    }
}
