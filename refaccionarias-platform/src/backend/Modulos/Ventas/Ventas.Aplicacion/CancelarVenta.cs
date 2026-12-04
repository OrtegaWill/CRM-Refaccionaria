using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Ventas.Contratos;
using Plataforma.Ventas.Dominio;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>
/// Cancelación de una venta (SPEC-VEN-003 §5.1, «Cancelar»; BR-VEN-009; IT-050 parte 1: sin dinero de caja). <b>Nunca abre ni cierra una transacción:</b> participa de la de quien la llama
/// (la ruta o el filtro de idempotencia de VEN; en la parte 2, POS). No reintenta bloqueos: un 1205/1213 o <see cref="OperacionGanadaPorOtraException"/> sube a su dueño, que repite toda la operación.
/// <para>Orden de bloqueo: 1) el documento (<c>FOR UPDATE</c>; el turno, si lo hay, ya lo tomó POS); 2) autorización; 3) INV (compensaciones, cada una con su costo y saldo); 4) FIN (documento por cobrar
/// y saldo a favor); 5) inserciones, bitácora y eventos. No hay folio. Es el mismo sentido que confirmar una venta (INV, FIN, folio) y que cobrar (turno, documento).</para>
/// </summary>
public sealed class CancelarVenta(
    IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, LectorDeDocumento lector, IAutorizaciones autorizaciones, IParametros parametros, IMotivos motivos,
    IIntegracionOpcional<IMovimientosPorDocumento> movimientos, IIntegracionOpcional<ICredito> credito, IIntegracionOpcional<ISaldosFavor> saldosFavor,
    IEnumerable<IRestriccionesDeDocumento> restricciones, IZonaDeLaSucursal zona, IReloj reloj, RegistroDeVentas registro, RegresoDeAnticipos anticipos) : ICancelacionDeVentas
{
    public async Task<Resultado<VentaCancelada>> CancelarAsync(CancelarVentaComando comando, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("Cancelar se hace dentro de la transacción de quien la llama (SPEC-VEN-003 §5.1; ADR-005).");
        }

        var sesion = contexto.SesionRequerida;
        var actor = Actor.De(sesion);
        if (comando.CancelacionId == Guid.Empty)
        {
            return Resultado.Fallo<VentaCancelada>(ErroresVentas.DatoInvalido("cancelacionId", "Es obligatorio."));
        }

        if (comando.Observaciones is { Length: > Correcciones.ObservacionesMaximo })
        {
            return Resultado.Fallo<VentaCancelada>(ErroresVentas.DatoInvalido("observaciones", $"Admite hasta {Correcciones.ObservacionesMaximo} caracteres."));
        }

        // 1) El documento, bloqueado: dos cancelaciones o una cancelación y una devolución del mismo documento se serializan aquí.
        var documento = await lector.CargarAsync(comando.DocumentoId, bloquear: true, cancelacion);
        if (documento is null)
        {
            return Resultado.Fallo<VentaCancelada>(ErroresVentas.NoExiste("El documento"));
        }

        var guardada = await CargarAsync(comando.DocumentoId, cancelacion);
        if (documento.Estado == "cancelado")
        {
            // Repetir el mismo cancelacionId devuelve lo guardado; otro sobre un documento cancelado es ven.documento.cancelado.
            return guardada is { } previa && previa.CancelacionId == comando.CancelacionId
                ? Resultado.Correcto(await RespuestaGuardadaAsync(documento, previa, cancelacion))
                : Resultado.Fallo<VentaCancelada>(ErroresVentas.Cancelado());
        }

        if (await ExisteElIdentificadorAsync(comando.CancelacionId, cancelacion))
        {
            return Resultado.Fallo<VentaCancelada>(ErroresVentas.CancelacionRepetida(comando.CancelacionId));
        }

        if (comando.Version != documento.Version)
        {
            return Resultado.Fallo<VentaCancelada>(ErroresVentas.VersionObsoleta("El documento"));
        }

        if (comando.MotivoId == Guid.Empty || !await motivos.ExisteActivoDeTipoAsync(actor.EmpresaId, comando.MotivoId, "cancelacionVenta", cancelacion))
        {
            return Resultado.Fallo<VentaCancelada>(ErroresVentas.SinMotivoDeCancelacion());
        }

        if (documento.Devuelto > 0 || await sql.ContarAsync("SELECT COUNT(*) FROM ven_devolucion WHERE documento_id = @d AND empresa_id = @e", cancelacion, ("@d", documento.Id), ("@e", actor.EmpresaId)) > 0)
        {
            return Resultado.Fallo<VentaCancelada>(ErroresVentas.CancelacionConDevolucionesPrevias());
        }

        // Plazo: días naturales desde la fecha local de la venta; sin parámetro, solo el mismo día (duda N1).
        var plazo = await Correcciones.DiasAsync(parametros, ParametrosDeCorrecciones.CancelacionDias, cancelacion) ?? 0;
        var dias = Correcciones.DiasTranscurridos(documento.FechaLocal, await zona.FechaLocalAsync(reloj.Ahora, cancelacion));
        if (dias > plazo)
        {
            return Resultado.Fallo<VentaCancelada>(ErroresVentas.CancelacionTardia(dias, plazo));
        }

        foreach (var restriccion in restricciones)
        {
            var veredicto = await restriccion.PuedeCancelarAsync(documento.Id, cancelacion);
            if (!veredicto.Permitido)
            {
                return Resultado.Fallo<VentaCancelada>(ErroresVentas.CancelacionBloqueada(veredicto.Motivo ?? string.Empty));
            }
        }

        // Un documento que movió inventario o es a crédito no se corrige a medias: sin su módulo se rechaza, antes de pedir o consumir autorización.
        if (await CorreccionSinModulo.RevisarAsync(documento, await lector.LineasAsync(documento.Id, cancelacion), movimientos, credito, cancelacion) is { } sinModulo)
        {
            return Resultado.Fallo<VentaCancelada>(sinModulo);
        }

        // Lo cobrado en caja se devuelve por POS (POST /pos/reembolsos): la suma de los reembolsos es exactamente lo pagado en caja. Sin dinero de caja no hay reembolso.
        if (documento.Pagado > 0)
        {
            if (comando.ImporteReembolsado == 0m)
            {
                return Resultado.Fallo<VentaCancelada>(ErroresVentas.RequiereCaja(documento.Pagado));
            }

            if (comando.ImporteReembolsado != documento.Pagado)
            {
                return Resultado.Fallo<VentaCancelada>(ErroresVentas.ReembolsoDeCancelacionDistinto(documento.Pagado));
            }
        }
        else if (comando.ImporteReembolsado != 0m)
        {
            return Resultado.Fallo<VentaCancelada>(ErroresVentas.ReembolsoDeCancelacionDistinto(0m));
        }

        // 2) La autorización de una sola vez, ligada a este documento y a su total. Se consume en esta transacción: si algo falla después, sigue sin usarse.
        var huella = Utiles.IdentificadorDe($"ven.cancelacion|{documento.Id:N}|{Utiles.Texto(documento.Total)}");
        var peticion = new PeticionDeAutorizacion(
            Correcciones.AccionCancelar, ConfirmarVenta.DocumentoDeAutorizacion, huella, documento.Total, UnidadDeValor.Importe, 0m, MotivoRequerido: true,
            Descripcion: "Cancelar una venta completa", Detalles: [new DetalleDeAutorizacion("Venta", documento.Folio), new DetalleDeAutorizacion("Importe", Utiles.Texto(documento.Total))]);
        var autorizada = await Correcciones.ExigirAsync(
            autorizaciones, peticion, comando.AutorizacionId is { } id ? [id] : [], new HashSet<Guid>(), esElPrimero: true, cancelacion);
        if (!autorizada.EsCorrecto)
        {
            return Resultado.Fallo<VentaCancelada>(autorizada.Error!);
        }

        // Anticipos aplicados (nivel 3 del orden de bloqueo, antes de INV): cada aplicación se revierte y el saldo vuelve al anticipo; no se hace dinero de caja con él.
        var anticiposRegresados = await anticipos.RegresarAsync(documento.Id, null, Correcciones.OrigenDeCancelacion, comando.CancelacionId, cancelacion);

        // 3) INV: la salida de cada línea con existencias regresa al almacén de la salida y a su costo original.
        var lineas = await lector.LineasAsync(documento.Id, cancelacion);
        var inventario = new List<MovimientoDeCancelacion>();
        if (lineas.Any(CorreccionSinModulo.MovioInventario))
        {
            // Ya revisado arriba, en esta misma transacción.
            var inv = (await movimientos.ObtenerAsync(cancelacion))!;
            foreach (var linea in lineas.Where(CorreccionSinModulo.MovioInventario))
            {
                var salidas = (await inv.PorOrigenAsync(Correcciones.OrigenDeSalida, documento.Id, linea.Id, cancelacion)).Where(m => m.Sentido < 0).ToList();
                // Una sola salida por línea (ConfirmarVenta); con dos, la segunda compensación repetiría el origen y INV la rechazaría.
                if (salidas.Count > 1)
                {
                    return Resultado.Fallo<VentaCancelada>(ErroresVentas.DatoInvalido("lineas", "La línea tiene más de una salida de inventario; esta versión compensa una sola por línea."));
                }

                foreach (var salida in salidas)
                {
                    var compensada = await inv.CompensarAsync(
                        salida.MovimientoId, new OrigenDocumento(Correcciones.OrigenDeCancelacion, comando.CancelacionId, linea.Id), Correcciones.TipoDeEntrada, null, cancelacion);
                    if (!compensada.EsCorrecto)
                    {
                        return Resultado.Fallo<VentaCancelada>(compensada.Error!);
                    }

                    inventario.Add(new MovimientoDeCancelacion(linea.Id, compensada.Valor.MovimientoId));
                }
            }
        }

        // 4) FIN: el documento por cobrar se cancela (lo ya abonado pasa a saldo a favor) y el saldo a favor que se había aplicado a la venta vuelve al cliente.
        var saldoFavorGenerado = 0m;
        var origenFin = new OrigenDeOperacion(Correcciones.OrigenDeCancelacion, comando.CancelacionId);
        if (documento.ACredito)
        {
            var finanzas = (await credito.ObtenerAsync(cancelacion))!;
            var cancelado = await finanzas.CancelarDocumentoPorCobrarAsync(documento.Id, origenFin, cancelacion);
            if (!cancelado.EsCorrecto)
            {
                return Resultado.Fallo<VentaCancelada>(cancelado.Error!);
            }

            saldoFavorGenerado += cancelado.Valor.ASaldoFavor;
        }

        if (documento.SaldoFavor > 0)
        {
            if (await saldosFavor.ObtenerAsync(cancelacion) is not { } favor)
            {
                return Resultado.Fallo<VentaCancelada>(ErroresVentas.SaldoFavorNoDisponible());
            }

            var registrado = await favor.RegistrarAsync(documento.ClienteId, new OrigenDeOperacion("ven.cancelacion_aplicado", comando.CancelacionId), documento.SaldoFavor, "Cancelación de la venta " + documento.Folio, cancelacion);
            if (!registrado.EsCorrecto)
            {
                return Resultado.Fallo<VentaCancelada>(registrado.Error!);
            }

            saldoFavorGenerado += documento.SaldoFavor;
        }

        // 5) Registros nuevos y el cambio de estado del documento; nada se borra (BR-CORE-005).
        var origen = Utiles.Origen(actor, reloj.Ahora);
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO ven_cancelacion (id, empresa_id, sucursal_id, documento_id, motivo_id, autorizacion_id, importe, importe_reembolsado, saldo_favor_generado, "
                + $"{Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @d, @m, @a, @i, @rem, @sf, {Utiles.ValoresDeCreacion})",
                cancelacion,
                origen.Con(("@id", comando.CancelacionId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@d", documento.Id), ("@m", comando.MotivoId), ("@a", autorizada.Valor), ("@i", documento.Total), ("@rem", comando.ImporteReembolsado), ("@sf", saldoFavorGenerado)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            return Resultado.Fallo<VentaCancelada>(ErroresVentas.CancelacionRepetida(comando.CancelacionId));
        }

        _ = await sql.EjecutarAsync(
            $"UPDATE ven_documento SET estado = 'cancelado', saldo_por_pagar = 0, {Utiles.AsignacionDeCambio} WHERE id = @d AND empresa_id = @e AND sucursal_id = @s",
            cancelacion, origen.Con(("@d", documento.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        var version = documento.Version + 1;
        await registro.BitacoraAsync(
            "ven_documento", documento.Id, "cancelar", new Dictionary<string, object?> { ["estado"] = documento.Estado, ["version"] = documento.Version },
            new Dictionary<string, object?>
            {
                ["estado"] = "cancelado",
                ["cancelacionId"] = comando.CancelacionId,
                ["motivoId"] = comando.MotivoId,
                ["observaciones"] = Limpio(comando.Observaciones),
                ["importe"] = documento.Total,
                ["importeReembolsado"] = comando.ImporteReembolsado,
                ["saldoFavorGenerado"] = saldoFavorGenerado,
                ["anticiposRegresados"] = anticiposRegresados,
                ["version"] = version,
            },
            cancelacion, autorizada.Valor);
        await registro.EventoAsync(
            actor, EventosDeVentas.DocumentoCancelado,
            new
            {
                documentoId = documento.Id,
                folio = documento.Folio,
                clienteId = documento.ClienteId,
                total = documento.Total,
                estado = "cancelado",
                motivoId = comando.MotivoId,
                cancelacionId = comando.CancelacionId,
                importeReembolsado = comando.ImporteReembolsado,
                saldoFavorGenerado,
                autorizacionId = autorizada.Valor,
                turnoId = comando.TurnoId,
                importeACredito = documento.ImporteACredito,
                importePagado = documento.Pagado,
                importeAnticipos = documento.Anticipos,
                importeSaldoFavor = documento.SaldoFavor,
                importeDevuelto = documento.Devuelto,
                saldoPorPagar = 0m,
                version,
                creadoEn = Utiles.Truncar(reloj.Ahora),
            },
            cancelacion);
        return Resultado.Correcto(new VentaCancelada(comando.CancelacionId, documento.Id, documento.Folio, "cancelado", documento.Total, inventario, comando.ImporteReembolsado, saldoFavorGenerado, anticiposRegresados, version));
    }

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private sealed record Guardada(Guid CancelacionId, decimal Importe, decimal Reembolsado, decimal SaldoFavor);

    private async Task<Guardada?> CargarAsync(Guid documentoId, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var filas = await sql.ListarAsync(
            "SELECT id, importe, importe_reembolsado, saldo_favor_generado FROM ven_cancelacion WHERE documento_id = @d AND empresa_id = @e AND sucursal_id = @s",
            l => new Guardada(l.GetGuid(0), l.GetDecimal(1), l.GetDecimal(2), l.GetDecimal(3)), cancelacion, ("@d", documentoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return filas.Count == 0 ? null : filas[0];
    }

    private async Task<bool> ExisteElIdentificadorAsync(Guid cancelacionId, CancellationToken cancelacion) =>
        await sql.ContarAsync("SELECT COUNT(*) FROM ven_cancelacion WHERE id = @id", cancelacion, ("@id", cancelacionId)) > 0;

    /// <summary>Lo que la cancelación regresó a los anticipos: sus reversas guardadas.</summary>
    private async Task<decimal> RegresadoAsync(Guid cancelacionId, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var filas = await sql.ListarAsync(
            "SELECT COALESCE(SUM(importe), 0) FROM ven_anticipo_aplicacion WHERE origen_tipo = @t AND origen_id = @o AND empresa_id = @e AND sucursal_id = @s",
            l => l.GetDecimal(0), cancelacion, ("@t", Correcciones.OrigenDeCancelacion), ("@o", cancelacionId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return filas[0];
    }

    /// <summary>La respuesta de una cancelación ya hecha, leída de lo guardado: los movimientos de INV son los de la compensación de cada línea.</summary>
    private async Task<VentaCancelada> RespuestaGuardadaAsync(DocumentoAbierto documento, Guardada previa, CancellationToken cancelacion)
    {
        var inventario = new List<MovimientoDeCancelacion>();
        if (await movimientos.ObtenerAsync(cancelacion) is { } inv)
        {
            foreach (var linea in await lector.LineasAsync(documento.Id, cancelacion))
            {
                inventario.AddRange((await inv.PorOrigenAsync(Correcciones.OrigenDeCancelacion, previa.CancelacionId, linea.Id, cancelacion)).Select(m => new MovimientoDeCancelacion(linea.Id, m.MovimientoId)));
            }
        }

        return new VentaCancelada(previa.CancelacionId, documento.Id, documento.Folio, "cancelado", previa.Importe, inventario, previa.Reembolsado, previa.SaldoFavor, await RegresadoAsync(previa.CancelacionId, cancelacion), documento.Version);
    }
}

/// <summary>
/// Cancelar y devolver no omiten su parte de INV ni de FIN (arquitectura-modular §6; IT-224, CM-1): si la venta movió inventario o es a crédito y el contrato no está disponible, 422.
/// </summary>
internal static class CorreccionSinModulo
{
    public const string InventarioNoDisponible = "ven.inventario.modulo_no_disponible";

    /// <summary>VEN guarda el almacén de la línea solo cuando su salida pasó por INV; lo surtido por origen lo corrige el módulo de origen.</summary>
    public static bool MovioInventario(LineaAbierta linea) => linea.AlmacenId is not null && !linea.SurtidaPorOrigen;

    public static async Task<ErrorRegla?> RevisarAsync(
        DocumentoAbierto documento, IReadOnlyList<LineaAbierta> lineas, IIntegracionOpcional<IMovimientosPorDocumento> movimientos, IIntegracionOpcional<ICredito> credito,
        CancellationToken cancelacion)
    {
        if (lineas.Any(MovioInventario) && await movimientos.ObtenerAsync(cancelacion) is null)
        {
            return new ErrorRegla(InventarioNoDisponible, "La venta movió inventario y el módulo de inventarios no está habilitado: habilítelo para cancelarla o devolverla.");
        }

        return documento.ACredito && await credito.ObtenerAsync(cancelacion) is null
            ? new ErrorRegla(ErroresVentas.CreditoModuloNoDisponible, "La venta es a crédito y el módulo de finanzas no está habilitado: habilítelo para cancelarla o devolverla.")
            : null;
    }
}

/// <summary>Códigos de los parámetros de cancelar y devolver (SPEC-VEN-003 §5.1, T4).</summary>
public static class ParametrosDeCorrecciones
{
    public const string CancelacionDias = "ven.cancelacion_dias";
    public const string DevolucionDias = "ven.devolucion_dias";
    public const string AlmacenNoVendible = "ven.almacen_no_vendible";
}
