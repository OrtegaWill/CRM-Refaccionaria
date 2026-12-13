using System.Globalization;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Terceros.Contratos;
using Plataforma.Ventas.Contratos;
using Plataforma.Ventas.Dominio;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>
/// Saldos de documentos para el módulo de origen (SPEC-TAL-004 T4, K11; IT-086). Nunca abre ni cierra una transacción. Orden de bloqueo: lo del módulo de origen (ya tomado) -> documento
/// (<c>FOR UPDATE</c>) -> FIN (su candado de la línea del cliente) -> bitácora y evento. Igual que cancelar y aplicar anticipos: nunca documento -> origen.
/// <para>Pasar a crédito: todo lo que falta por pagar, en una sola vez. Un documento que ya tiene parte a crédito no se pasa otra vez (FIN tiene un solo documento por cobrar por venta).
/// La fecha de la operación para FIN es la de este momento (el plazo corre desde que se otorga el crédito); el folio que se fija en FIN es el del documento, con su fecha.</para>
/// </summary>
public sealed class SaldoDeDocumentos(
    IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, LectorDeDocumento lector, ITerceros terceros, IIntegracionOpcional<ICredito> credito, IReloj reloj,
    RegistroDeVentas registro) : ISaldoDeDocumentos
{
    public async Task<SaldoDeDocumentoDeVenta?> BloquearAsync(Guid documentoId, CancellationToken cancelacion)
    {
        ExigirTransaccion();
        return Saldo(await lector.CargarAsync(documentoId, bloquear: true, cancelacion));
    }

    public async Task<IReadOnlyList<SaldoDeDocumentoDeVenta>> ConsultarVariosAsync(IReadOnlyList<Guid> documentoIds, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(documentoIds);
        var ids = documentoIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        // Una sola consulta para todos. Se responde en el orden pedido y sin los que no son de la empresa y la sucursal de la sesión (BR-CORE-002).
        var sesion = contexto.SesionRequerida;
        var marcas = string.Join(", ", ids.Select((_, i) => "@d" + i.ToString(CultureInfo.InvariantCulture)));
        (string, object?)[] parametros =
            [.. ids.Select((id, i) => ("@d" + i.ToString(CultureInfo.InvariantCulture), (object?)id)), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)];
        var porId = (await sql.ListarAsync(
            $"SELECT id, folio, estado, total, a_credito, saldo_por_pagar, version FROM ven_documento WHERE id IN ({marcas}) AND empresa_id = @e AND sucursal_id = @s",
            l => new SaldoDeDocumentoDeVenta(l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetDecimal(3), l.GetBoolean(4), l.GetDecimal(5), l.GetInt32(6)),
            cancelacion, parametros)).ToDictionary(s => s.DocumentoId);
        return [.. ids.Where(porId.ContainsKey).Select(id => porId[id])];
    }

    public async Task<Resultado<SaldoPasadoACredito>> PasarSaldoACreditoAsync(Guid documentoId, Guid? autorizacionCreditoId, CancellationToken cancelacion)
    {
        ExigirTransaccion();
        var sesion = contexto.SesionRequerida;
        var actor = Actor.De(sesion);
        var documento = await lector.CargarAsync(documentoId, bloquear: true, cancelacion);
        if (documento is null)
        {
            return Resultado.Fallo<SaldoPasadoACredito>(ErroresVentas.NoExiste("El documento"));
        }

        if (documento.Estado != "confirmado")
        {
            return Resultado.Fallo<SaldoPasadoACredito>(ErroresVentas.Cancelado());
        }

        if (documento.Saldo <= 0)
        {
            return Resultado.Fallo<SaldoPasadoACredito>(ErroresVentas.SinSaldo(documento.Saldo));
        }

        if (documento.ACredito)
        {
            return Resultado.Fallo<SaldoPasadoACredito>(ErroresVentas.DatoInvalido("documentoId", "El documento ya tiene una parte a crédito."));
        }

        var finanzas = await credito.ObtenerAsync(cancelacion);
        if (finanzas is null)
        {
            return Resultado.Fallo<SaldoPasadoACredito>(ErroresVentas.CreditoNoDisponible());
        }

        if ((await terceros.PublicoEnGeneralAsync(sesion.EmpresaId, cancelacion)).Id == documento.ClienteId)
        {
            return Resultado.Fallo<SaldoPasadoACredito>(ErroresVentas.CreditoSinCliente());
        }

        // FIN valida la línea (sin disponible lanza el 428 fin.credito.autorizar_excedente, que revierte todo) y crea el documento por cobrar por el saldo.
        var importe = documento.Saldo;
        var ahora = reloj.Ahora;
        var porCobrar = await finanzas.ValidarYCrearDocumentoAsync(documento.ClienteId, documento.Id, importe, ahora, autorizacionCreditoId, cancelacion);
        if (!porCobrar.EsCorrecto)
        {
            return Resultado.Fallo<SaldoPasadoACredito>(porCobrar.Error!);
        }

        var folio = (await sql.ListarAsync(
            "SELECT folio_serie, folio_numero, creado_en FROM ven_documento WHERE id = @d AND empresa_id = @e AND sucursal_id = @s",
            l => (Serie: l.IsDBNull(0) ? string.Empty : l.GetString(0), Numero: l.GetInt64(1), Fecha: new DateTimeOffset(DateTime.SpecifyKind(l.GetDateTime(2), DateTimeKind.Utc))),
            cancelacion, ("@d", documento.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)))[0];
        await finanzas.FijarFolioAsync(documento.Id, folio.Serie, folio.Numero, folio.Fecha, documento.Folio, cancelacion);

        var origen = Utiles.Origen(actor, ahora);
        var aCredito = documento.ImporteACredito + importe;
        _ = await sql.EjecutarAsync(
            $"UPDATE ven_documento SET a_credito = 1, importe_a_credito = @cred, saldo_por_pagar = 0, autorizacion_credito_id = @aut, {Utiles.AsignacionDeCambio} WHERE id = @d AND empresa_id = @e AND sucursal_id = @s",
            cancelacion, origen.Con(("@cred", aCredito), ("@aut", autorizacionCreditoId), ("@d", documento.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
        var version = documento.Version + 1;
        await registro.BitacoraAsync(
            "ven_documento", documento.Id, "pasar_a_credito",
            new Dictionary<string, object?> { ["aCredito"] = false, ["importeACredito"] = documento.ImporteACredito, ["saldoPorPagar"] = documento.Saldo, ["version"] = documento.Version },
            new Dictionary<string, object?> { ["aCredito"] = true, ["importeACredito"] = aCredito, ["saldoPorPagar"] = 0m, ["vence"] = porCobrar.Valor.Vence, ["version"] = version },
            cancelacion, autorizacionCreditoId);

        // Queda sin saldo: «pagado», cubierto con crédito y sin causa, como la venta que nace a crédito (ConfirmarVenta).
        await registro.EventoAsync(
            actor, EventosDeVentas.DocumentoPagado,
            new
            {
                documentoId = documento.Id,
                folio = documento.Folio,
                clienteId = documento.ClienteId,
                total = documento.Total,
                cubiertoConCredito = true,
                estado = documento.Estado,
                causa = (object?)null,
                importeACredito = aCredito,
                importePagado = documento.Pagado,
                importeAnticipos = documento.Anticipos,
                importeSaldoFavor = documento.SaldoFavor,
                importeDevuelto = documento.Devuelto,
                saldoPorPagar = 0m,
                version,
                autorizacionCreditoId, // IT-551 (SPEC-SYN-002 §13.2; DEC-265): la que se guarda; opcional, sin subir la versión.
            },
            cancelacion);
        return Resultado.Correcto(new SaldoPasadoACredito(documento.Id, importe, porCobrar.Valor.Vence, 0m, version));
    }

    private static SaldoDeDocumentoDeVenta? Saldo(DocumentoAbierto? d) =>
        d is null ? null : new SaldoDeDocumentoDeVenta(d.Id, d.Folio, d.Estado, d.Total, d.ACredito, d.Saldo, d.Version);

    private void ExigirTransaccion()
    {
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("Los saldos de documentos se bloquean y cambian dentro de la transacción del módulo de origen (SPEC-TAL-004 T4).");
        }
    }
}
