using System.Globalization;
using System.Text;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Terceros.Contratos;
using Plataforma.Ventas.Contratos;
using Plataforma.Ventas.Dominio;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>
/// Confirmación del documento de venta (SPEC-VEN-001 §6.1, pasos 4 a 9; BR-VEN-008; regla dura 11). <b>Nunca abre ni cierra una transacción:</b> participa de la de quien recibe la
/// petición (VEN en <c>POST /ven/documentos</c>; POS en <c>POST /pos/ventas</c>), de modo que salida de inventario, documento por cobrar, folio, documento, bitácora y eventos se confirman
/// juntos o no existe nada. No reintenta bloqueos: un 1205/1213 sube a su dueño.
/// <para>Orden: 1) forma y documento ya existente; 2) cálculo (el servidor recalcula siempre) y <c>totalEsperado</c>; 3) pagos contra total y crédito; 4) faltantes; 5) autorizaciones,
/// una por tipo de excepción (DEC-137); 6) efectos, en el orden de bloqueo común: INV, FIN, folio, documento y líneas, bitácora y eventos. El folio se pide casi al final: una venta que no
/// pasa sus validaciones nunca lo toca.</para>
/// </summary>
public sealed class ConfirmarVenta(
    IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, CalcularPrecios calculo, ConsultarDocumentos consulta, IAutorizaciones autorizaciones, IParametros parametros,
    IIntegracionOpcional<IMovimientosPorDocumento> movimientos, IIntegracionOpcional<ICredito> credito, IFolios folios, IZonaDeLaSucursal zona, RegistroDeVentas registro,
    IGeneradorIdentificador identificadores, CotizacionDeOrigen deCotizacion, ExistenciaEnRedDeFaltantes existenciaEnRed, ITerceros terceros, IUnidades unidades)
    : IConfirmacionVentas
{
    public const string TipoDeFolio = "ven.documento";
    public const string OrigenDeLinea = "ven.documento_linea";
    public const string DocumentoDeAutorizacion = "ven.documento";
    public const string TipoDeSalida = "salida_venta";
    public const int ObservacionesMaximo = 2000;

    /// <summary>Tiempo máximo de la consulta de existencia en red para el 422 de faltante (IT-460): al vencer, el 422 sale igual con <c>enRed.consultada = false</c>.</summary>
    public static readonly TimeSpan TopeDeConsultaEnRed = TimeSpan.FromMilliseconds(500);

    public const string DatoEnRed = "enRed";

    public async Task<Resultado<VentaConfirmada>> ConfirmarAsync(ConfirmarVentaComando comando, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("La venta se confirma dentro de la transacción de quien recibe la petición (SPEC-VEN-001 §6.1; ADR-005).");
        }

        var sesion = contexto.SesionRequerida;
        var actor = Actor.De(sesion);
        if (Forma(comando) is { } mal)
        {
            return Resultado.Fallo<VentaConfirmada>(mal);
        }

        // Una cotización de origen se bloquea antes que cualquier otro bloqueo y todo lo demás se decide después (SPEC-VEN-002 §5.1): dos ventas de la misma cotización se serializan aquí.
        CotizacionGuardada? cotizacion = null;
        if (comando.CotizacionId is { } cotizacionId)
        {
            cotizacion = await deCotizacion.CargarAsync(cotizacionId, bloquear: true, cancelacion);
            if (cotizacion is null)
            {
                return Resultado.Fallo<VentaConfirmada>(ErroresVentas.NoExiste("La cotización"));
            }
        }
        else if (comando.Lineas.Any(l => l.CotizacionLineaId is not null))
        {
            return Resultado.Fallo<VentaConfirmada>(ErroresVentas.DatoInvalido("cotizacionId", "Es obligatorio cuando una línea trae cotizacionLineaId."));
        }

        var lineas = comando.Lineas
            .Select(l => new LineaSolicitada(l.LineaId, l.ConceptoId, l.Cantidad, l.AlmacenId, l.PrecioManual, l.DescuentoManual, l.Faltante == DecisionDeFaltante.AutorizarNegativo, l.CotizacionLineaId))
            .ToList();
        var huella = Huella(comando, lineas);

        // Paso 2: el documentoId lo genera la terminal. Repetirlo con el mismo contenido devuelve la misma venta; con otro, 409. Nunca dos folios.
        if (await consulta.ConfirmadaAsync(comando.DocumentoId, cancelacion) is { } existente)
        {
            return existente.Huella == huella
                ? Resultado.Correcto(ConPagos(existente.Venta, comando))
                : Resultado.Fallo<VentaConfirmada>(ErroresVentas.YaConfirmado(comando.DocumentoId, existente.Folio));
        }

        if (lineas.Count == 0)
        {
            return Resultado.Fallo<VentaConfirmada>(ErroresVentas.SinLineas());
        }

        // Con cotización de origen: estado, vigencia, cliente y cantidades, y el precio firme de las líneas que vienen de ella. El cliente de la venta es el de la cotización.
        if (cotizacion is not null)
        {
            var resuelta = await deCotizacion.ResolverAsync(cotizacion, comando.ClienteId, lineas, cancelacion);
            if (!resuelta.EsCorrecto)
            {
                return Resultado.Fallo<VentaConfirmada>(resuelta.Error!);
            }

            lineas = [.. resuelta.Valor.Lineas];
            comando = comando with { ClienteId = resuelta.Valor.ClienteId };
        }

        // Pasos 4 y 5: cliente, conceptos, almacén y cálculo. El servidor nunca confía en el precio de la terminal: compara el total que la persona vio.
        var preparacion = await calculo.PrepararAsync(comando.ClienteId, lineas, paraConfirmar: true, cancelacion);
        if (!preparacion.EsCorrecto)
        {
            return Resultado.Fallo<VentaConfirmada>(preparacion.Error!);
        }

        var venta = preparacion.Valor;

        // SPEC-VEN-004 §7 (BR-VEN-014, BR-TER-004): la unidad del cliente, por contrato de TER. Antes de cualquier efecto: si falla, no se crea nada.
        var unidad = await UnidadDeLaVentaAsync(comando.UnidadId, venta, cancelacion);
        if (!unidad.EsCorrecto)
        {
            return Resultado.Fallo<VentaConfirmada>(unidad.Error!);
        }

        var total = venta.Totales.Total;
        if (comando.TotalEsperado != total)
        {
            return Resultado.Fallo<VentaConfirmada>(ErroresVentas.Desactualizado(venta.ACalculo(incluirExistencia: true)));
        }

        // Paso 6: pagos contra total. Sin pagos y sin crédito el documento queda pendiente de cobro, completo y con saldo.
        var pagado = comando.ImportePagado;
        var importeACredito = 0m;
        ICredito? finanzas = null;
        if (comando.ACredito)
        {
            finanzas = await credito.ObtenerAsync(cancelacion);
            if (finanzas is null)
            {
                return Resultado.Fallo<VentaConfirmada>(ErroresVentas.CreditoNoDisponible());
            }

            if (venta.Cliente.EsPublicoGeneral)
            {
                return Resultado.Fallo<VentaConfirmada>(ErroresVentas.CreditoSinCliente());
            }

            if (pagado >= total)
            {
                return Resultado.Fallo<VentaConfirmada>(ErroresVentas.PagosNoCubren());
            }

            importeACredito = total - pagado;
        }
        else if (pagado > 0)
        {
            if (pagado < total)
            {
                return Resultado.Fallo<VentaConfirmada>(ErroresVentas.PagosNoCubren());
            }

            if (pagado - total > comando.ImporteEnEfectivo)
            {
                return Resultado.Fallo<VentaConfirmada>(ErroresVentas.CambioExcedeEfectivo());
            }
        }

        // Paso 7: faltantes. Sin decisión, BR-VEN-003 con las líneas; con «autorizar negativo» y el parámetro apagado, BR-INV-006 sin ofrecer autorización.
        var conFaltante = venta.Lineas.Where(l => l.MueveInventario && l.Faltante > 0).ToList();
        if (conFaltante.Where(l => !l.Solicitud.AutorizaNegativo).ToList() is { Count: > 0 } sinDecidir)
        {
            var faltante = ErroresVentas.Faltantes(LineasConFaltante(sinDecidir), await NegativoPermitidoAsync(cancelacion));
            return Resultado.Fallo<VentaConfirmada>(await ConExistenciaEnRedAsync(faltante, sinDecidir, cancelacion));
        }

        if (conFaltante.Count > 0 && !await NegativoPermitidoAsync(cancelacion))
        {
            return Resultado.Fallo<VentaConfirmada>(ErroresVentas.NegativoNoPermitido(LineasConFaltante(conFaltante)));
        }

        // Paso 8: autorizaciones de VEN (descuento, precio y margen), una por tipo y ligada a la huella de sus líneas. Se consumen en esta transacción:
        // si la venta falla después, siguen sin usarse.
        // Si otra petición con este mismo documentoId confirma primero, esta aborta la operación entera (OperacionGanadaPorOtraException) y su dueño la repite: nada a medias, ni eventos.
        var (autorizadas, errorDeAutorizacion, raizUsada) = await ExigirAutorizacionesAsync(
            comando.DocumentoId, DocumentoDeAutorizacion, venta, comando.AutorizacionId is { } raizDeVenta ? [raizDeVenta] : [], conFaltante.Count > 0 || comando.ACredito, cancelacion);
        if (errorDeAutorizacion is not null)
        {
            return Resultado.Fallo<VentaConfirmada>(errorDeAutorizacion);
        }

        // Paso 9, efecto 2: INV, todas las salidas en una sola llamada. INV bloquea en su orden (costo y saldo, por identificador) y serializa la última pieza.
        var costos = new Dictionary<Guid, decimal>();
        var conSalida = venta.Lineas.Where(l => l.MueveInventario).ToList();
        if (conSalida.Count > 0 && await movimientos.ObtenerAsync(cancelacion) is { } inventario)
        {
            var salidas = conSalida
                .Select(l => new SalidaDeInventario(new OrigenDocumento(OrigenDeLinea, comando.DocumentoId, l.Solicitud.LineaId), TipoDeSalida, l.Copia.ConceptoId, l.AlmacenId!.Value, l.Solicitud.Cantidad))
                .ToList();
            Resultado<IReadOnlyList<ResultadoMovimiento>> registradas;
            try
            {
                registradas = await inventario.RegistrarSalidasAsync(salidas, cancelacion);
            }
            catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
            {
                await AbortarSiGanoOtraAsync(comando, ex, cancelacion);
                throw;
            }
            catch (RequiereAutorizacionException)
            {
                // BR-VEN-003: el 428 de existencia negativa cubre solo las líneas con autorizarNegativo. Si falta una que nadie decidió vender en negativo
                // (otra terminal tomó la pieza entre el cálculo y la salida), no es una autorización: es un faltante sin decidir.
                await AbortarSiGanoOtraAsync(comando, null, cancelacion);

                if (await FaltantesSinDecidirAlMomentoAsync(comando, lineas, cancelacion) is { } sinDecidirAhora)
                {
                    return Resultado.Fallo<VentaConfirmada>(sinDecidirAhora);
                }

                throw;
            }

            if (!registradas.EsCorrecto)
            {
                await AbortarSiGanoOtraAsync(comando, null, cancelacion);

                return Resultado.Fallo<VentaConfirmada>(registradas.Error!.Codigo == ErroresVentas.SinExistencia ? await FaltantesAlMomentoAsync(comando, lineas, cancelacion) : registradas.Error!);
            }

            for (var i = 0; i < conSalida.Count; i++)
            {
                costos[conSalida[i].Solicitud.LineaId] = registradas.Valor[i].CostoUnitario;
            }
        }

        // Efecto 3: FIN valida el crédito y crea el documento por cobrar. Sin disponible lanza la autorización de crédito (428), que revierte todo.
        Guid? autorizacionDeCredito = comando.AutorizacionCreditoId ?? (comando.ACredito && !raizUsada && conFaltante.Count == 0 ? comando.AutorizacionId : null);
        if (importeACredito > 0)
        {
            Resultado<DocumentoPorCobrarCreado> porCobrar;
            try
            {
                porCobrar = await finanzas!.ValidarYCrearDocumentoAsync(venta.Cliente.Id, comando.DocumentoId, importeACredito, venta.Fecha, autorizacionDeCredito, cancelacion);
            }
            catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
            {
                await AbortarSiGanoOtraAsync(comando, ex, cancelacion);
                throw;
            }

            if (!porCobrar.EsCorrecto)
            {
                if (porCobrar.Error!.Codigo.EndsWith(".ya_registrado", StringComparison.Ordinal))
                {
                    await AbortarSiGanoOtraAsync(comando, null, cancelacion);
                }

                return Resultado.Fallo<VentaConfirmada>(porCobrar.Error!);
            }
        }

        // Efecto 4: el folio, casi al final, para sostener el bloqueo de la serie el menor tiempo posible (BR-CORE-006).
        var folio = await folios.SiguienteAsync(sesion.SucursalId, TipoDeFolio, cancelacion);
        if (!folio.EsCorrecto)
        {
            return Resultado.Fallo<VentaConfirmada>(folio.Error!);
        }

        if (importeACredito > 0)
        {
            await finanzas!.FijarFolioAsync(comando.DocumentoId, folio.Valor.Prefijo, folio.Valor.Numero, venta.Fecha, folio.Valor.Texto, cancelacion);
        }

        // Efecto 5: el documento y sus líneas, con la copia de lo vendido (BR-VEN-007).
        var saldo = total - importeACredito;
        var origen = Utiles.Origen(actor, venta.Fecha);
        var fechaLocal = await zona.FechaLocalAsync(venta.Fecha, cancelacion);

        // Quién resolvió cada autorización: se copia a la línea al vender (BR-VEN-007). CORE lo entrega dentro de esta misma transacción.
        var resoluciones = await autorizaciones.ResolucionesAsync([.. autorizadas.Select(a => a.AutorizacionId).Distinct()], cancelacion);
        if (autorizadas.FirstOrDefault(a => !resoluciones.ContainsKey(a.AutorizacionId)) is not null)
        {
            return Resultado.Fallo<VentaConfirmada>(ErroresVentas.AutorizacionNoValida());
        }

        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO ven_documento (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, estado, clase, origen_tipo, origen_id, vendedor_id, turno_id, moneda, precios_con_impuesto, "
                + "subtotal, descuento_total, impuestos, total, a_credito, importe_a_credito, saldo_por_pagar, fecha_local, autorizacion_credito_id, observaciones, huella, "
                + $"unidad_id, unidad_identificador, unidad_descripcion, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @serie, @numero, @folio, @cli, @nombre, 'confirmado', 'principal', @otipo, @oid, @u, "
                + $"@turno, @moneda, @con, @sub, @desc, @imp, @total, @acred, @cred, @saldo, @local, @autcred, @obs, @huella, @unidad, @uident, @udesc, {Utiles.ValoresDeCreacion})",
                cancelacion,
                origen.Con(
                    ("@id", comando.DocumentoId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@serie", folio.Valor.Prefijo), ("@numero", folio.Valor.Numero), ("@folio", folio.Valor.Texto),
                    ("@cli", venta.Cliente.Id), ("@nombre", venta.Cliente.Nombre), ("@otipo", cotizacion is null ? null : CotizacionDeOrigen.TipoDeOrigen), ("@oid", cotizacion?.Id), ("@turno", comando.TurnoId), ("@moneda", venta.Moneda), ("@con", venta.PreciosConImpuesto),
                    ("@sub", venta.Totales.Subtotal), ("@desc", venta.Totales.DescuentoTotal), ("@imp", venta.Totales.Impuestos), ("@total", total), ("@acred", importeACredito > 0),
                    ("@cred", importeACredito), ("@saldo", saldo), ("@local", fechaLocal.ToDateTime(TimeOnly.MinValue)), ("@autcred", importeACredito > 0 ? autorizacionDeCredito : null), ("@obs", Limpio(comando.Observaciones)), ("@huella", huella),
                    ("@unidad", unidad.Valor?.Id), ("@uident", unidad.Valor?.Identificador), ("@udesc", unidad.Valor?.Descripcion)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            // Otra petición con el mismo documentoId se confirmó mientras esta trabajaba: esta aborta entera y se repite; la segunda vuelta responde la misma venta o 409.
            await AbortarSiGanoOtraAsync(comando, ex, cancelacion);

            // Sin gemelo visible el identificador es de un documento ajeno (otra empresa o sucursal): 409 sin revelarlo ni pisarlo.
            return Resultado.Fallo<VentaConfirmada>(ErroresVentas.YaConfirmado(comando.DocumentoId, null));
        }

        try
        {
            await InsertarLineasAsync(actor, comando.DocumentoId, venta, costos, autorizadas, resoluciones, cancelacion);
            await InsertarHeredadasAsync(actor, venta, cancelacion);
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            return Resultado.Fallo<VentaConfirmada>(ErroresVentas.DatoInvalido("lineas", "Un lineaId ya pertenece a otro documento."));
        }

        // Efecto 6: bitácora (sin costos) y eventos, en la misma transacción.
        await registro.BitacoraAsync(
            "ven_documento", comando.DocumentoId, "confirmar", null,
            new Dictionary<string, object?>
            {
                ["folio"] = folio.Valor.Texto,
                ["clienteId"] = venta.Cliente.Id,
                ["total"] = total,
                ["aCredito"] = importeACredito > 0,
                ["importeACredito"] = importeACredito,
                ["lineas"] = venta.Lineas.Count,
            },
            cancelacion);
        foreach (var a in autorizadas)
        {
            await registro.BitacoraAsync(
                "ven_documento", comando.DocumentoId, "excepcion_autorizada", null,
                new Dictionary<string, object?> { ["accion"] = a.Excepcion.Accion, ["excepcion"] = Nombre(a.Excepcion.Tipo), ["valor"] = a.Excepcion.Valor, ["lineas"] = a.Lineas.Select(l => l.Solicitud.LineaId).ToList() },
                cancelacion, a.AutorizacionId);
        }

        var saldos = new SaldosDelEvento(importeACredito, 0m, 0m, 0m, 0m, saldo);
        var autorizacionDeCreditoGuardada = importeACredito > 0 ? autorizacionDeCredito : null;
        await registro.EventoAsync(actor, EventosDeVentas.DocumentoConfirmado, CuerpoDeConfirmado(actor, comando, venta, folio.Valor, fechaLocal, saldos, costos, autorizadas, resoluciones, autorizacionDeCreditoGuardada, unidad.Valor), cancelacion);
        if (cotizacion is not null)
        {
            // Solo ahora, con la venta guardada y en esta misma transacción, la cotización cambia (convertir fue una preparación sin efecto).
            await deCotizacion.AplicarConversionAsync(actor, cotizacion, comando.DocumentoId, folio.Valor.Texto, venta.Lineas, venta.Fecha, cancelacion);
        }
        if (saldo == 0)
        {
            // Nació sin saldo (todo a crédito): «pagado» va inmediatamente después de «confirmado», con su misma versión y sin causa.
            await registro.EventoAsync(
                actor, EventosDeVentas.DocumentoPagado,
                new
                {
                    documentoId = comando.DocumentoId,
                    folio = folio.Valor.Texto,
                    clienteId = venta.Cliente.Id,
                    total,
                    cubiertoConCredito = importeACredito > 0,
                    estado = "confirmado",
                    causa = (object?)null,
                    saldos.ImporteACredito,
                    saldos.ImportePagado,
                    saldos.ImporteAnticipos,
                    saldos.ImporteSaldoFavor,
                    saldos.ImporteDevuelto,
                    saldos.SaldoPorPagar,
                    version = 1,
                    autorizacionCreditoId = autorizacionDeCreditoGuardada, // IT-551 (SPEC-SYN-002 §13.2; DEC-265): la que se guarda; opcional, sin subir la versión.
                },
                cancelacion);
        }

        // La respuesta sale de lo guardado, igual que al repetir: la misma venta responde siempre lo mismo, con los mismos decimales.
        var confirmada = (await consulta.ConfirmadaAsync(comando.DocumentoId, cancelacion))!.Value.Venta;
        return Resultado.Correcto(ConPagos(confirmada, comando));
    }

    internal sealed record SaldosDelEvento(decimal ImporteACredito, decimal ImportePagado, decimal ImporteAnticipos, decimal ImporteSaldoFavor, decimal ImporteDevuelto, decimal SaldoPorPagar);

    internal sealed record ExcepcionAutorizada(ExcepcionDeDocumento Excepcion, Guid AutorizacionId, IReadOnlyList<LineaPreparada> Lineas);

    /// <summary>Una excepción de toda la venta: su tipo, el mayor valor de sus líneas, el límite de quien vende y el identificador que sale de la huella de esas líneas.</summary>
    internal sealed record ExcepcionDeDocumento(
        TipoDeExcepcion Tipo, string Accion, decimal Valor, UnidadDeValor Unidad, decimal Limite, Guid HuellaId, string Descripcion, IReadOnlyList<DetalleDeAutorizacion> Detalles);

    /// <summary>
    /// Lo que POS entregó, sobre el documento: lo pagado que le toca (sin el cambio) y el cambio cuando no hay crédito. <c>SaldoPorPagar</c> es el del documento guardado; los pagos los
    /// aplica POS después con <c>IPagosDeDocumento</c>.
    /// </summary>
    private static VentaConfirmada ConPagos(VentaConfirmada venta, ConfirmarVentaComando comando) => comando.ImportePagado <= 0
        ? venta
        : venta with
        {
            ImportePagado = Math.Max(venta.ImportePagado, Math.Min(comando.ImportePagado, venta.Total)),
            Cambio = venta.ACredito ? 0m : Math.Max(0m, comando.ImportePagado - venta.Total),
        };

    private static ErrorRegla? Forma(ConfirmarVentaComando c)
    {
        var errores = new List<DetalleError>();
        if (c.DocumentoId == Guid.Empty)
        {
            errores.Add(new DetalleError("documentoId", "Es obligatorio: lo genera la terminal."));
        }

        if (c.Lineas is null)
        {
            errores.Add(new DetalleError("lineas", "Es obligatorio."));
        }

        if (c.TotalEsperado < 0 || Utiles.PasaDe(c.TotalEsperado, 2))
        {
            errores.Add(new DetalleError("totalEsperado", "Es el total que se vio, con dos decimales como máximo."));
        }

        if (c.ImportePagado < 0 || c.ImporteEnEfectivo < 0 || c.ImporteEnEfectivo > c.ImportePagado || Utiles.PasaDe(c.ImportePagado, 2) || Utiles.PasaDe(c.ImporteEnEfectivo, 2))
        {
            errores.Add(new DetalleError("importePagado", "Lo pagado y lo pagado en efectivo no son válidos."));
        }

        if (c.Observaciones is { Length: > ObservacionesMaximo })
        {
            errores.Add(new DetalleError("observaciones", $"Admite hasta {ObservacionesMaximo} caracteres."));
        }

        return errores.Count > 0 ? ErroresVentas.DatosInvalidos(errores) : null;
    }

    /// <summary>La copia de la unidad que se guarda en el documento y viaja en el evento (BR-VEN-007): no se vuelve a leer de TER.</summary>
    internal sealed record UnidadDeLaVenta(Guid Id, string Identificador, string Descripcion);

    /// <summary>
    /// SPEC-VEN-004 §5 y §7: sin unidad, solo si el cliente no la exige; con unidad, debe existir en la empresa, estar activa y ser del cliente a la fecha de la venta (no la de hoy,
    /// BR-TER-004). Con público en general nunca hay unidad del cliente (IT-598 D5). El crédito no cambia: sigue siendo del cliente (DV2-15).
    /// </summary>
    private async Task<Resultado<UnidadDeLaVenta?>> UnidadDeLaVentaAsync(Guid? unidadId, VentaPreparada venta, CancellationToken cancelacion)
    {
        var empresa = contexto.SesionRequerida.EmpresaId;
        if (unidadId is not { } id)
        {
            var exige = !venta.Cliente.EsPublicoGeneral && (await terceros.CondicionesDeClienteAsync(empresa, venta.Cliente.Id, cancelacion))?.ExigeUnidad == true;
            return exige ? Resultado.Fallo<UnidadDeLaVenta?>(ErroresVentas.UnidadDelClienteRequerida()) : Resultado.Correcto<UnidadDeLaVenta?>(null);
        }

        if (venta.Cliente.EsPublicoGeneral
            || await unidades.ObtenerAsync(empresa, id, cancelacion) is not { } resumen
            || await unidades.PropietarioEnAsync(empresa, id, venta.Fecha, cancelacion) != venta.Cliente.Id)
        {
            return Resultado.Fallo<UnidadDeLaVenta?>(ErroresVentas.UnidadDeOtroCliente());
        }

        return resumen.Estado != "activa"
            ? Resultado.Fallo<UnidadDeLaVenta?>(ErroresVentas.UnidadDeLaVentaInactiva())
            : Resultado.Correcto<UnidadDeLaVenta?>(new UnidadDeLaVenta(resumen.Id, resumen.Identificador, resumen.Descripcion));
    }

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    /// <summary>La huella de lo que se pidió confirmar: con ella se sabe si repetir un <c>documentoId</c> es la misma venta u otra. No incluye los pagos (son de POS) ni las autorizaciones.</summary>
    private static string Huella(ConfirmarVentaComando c, IReadOnlyList<LineaSolicitada> lineas)
    {
        var texto = new StringBuilder();
        _ = texto.Append(CultureInfo.InvariantCulture, $"{c.DocumentoId}|{c.ClienteId}|{c.ACredito}|{Utiles.Texto(c.TotalEsperado)}|{Limpio(c.Observaciones)}");
        if (c.CotizacionId is { } origenDeVenta)
        {
            _ = texto.Append(CultureInfo.InvariantCulture, $"|cotizacion:{origenDeVenta}");
        }

        // La unidad entra solo cuando viene (SPEC-VEN-004; IT-598): así no cambian las huellas de los documentos ya guardados.
        if (c.UnidadId is { } unidadDeVenta)
        {
            _ = texto.Append(CultureInfo.InvariantCulture, $"|unidad:{unidadDeVenta}");
        }

        foreach (var l in lineas)
        {
            _ = texto.Append(
                CultureInfo.InvariantCulture,
                $"\n{l.LineaId}|{l.ConceptoId}|{Utiles.Texto(l.Cantidad)}|{l.AlmacenId}|{Utiles.Texto(l.PrecioManual)}|{Utiles.Texto(l.DescuentoManual)}|{l.AutorizaNegativo}{(l.CotizacionLineaId is { } lineaDeOrigen ? $"|cl:{lineaDeOrigen}" : string.Empty)}");
        }

        return Utiles.Sha256(texto.ToString());
    }

    private static string Nombre(TipoDeExcepcion tipo) => tipo switch
    {
        TipoDeExcepcion.Descuento => "descuento",
        TipoDeExcepcion.Precio => "precio",
        _ => "margen",
    };

    /// <summary>
    /// Las excepciones de la venta, una por tipo (DEC-137 punto 1): el valor es el mayor de sus líneas y el documento de la autorización sale de la huella de <b>todas</b> las líneas
    /// con esa excepción (documento, cliente —el público en general como un solo valor: su fila se crea al primer uso y un 428 la revierte—, línea, producto, cantidad, precio y descuento; DEC-147). Cambiar cualquiera da otra huella y la autorización anterior ya no sirve.
    /// </summary>
    internal static IReadOnlyList<(ExcepcionDeDocumento Excepcion, IReadOnlyList<LineaPreparada> Lineas)> ExcepcionesDe(Guid documentoId, Guid clienteId, IReadOnlyList<LineaPreparada> lineas, string tipoDeDocumento = DocumentoDeAutorizacion)
    {
        var resultado = new List<(ExcepcionDeDocumento, IReadOnlyList<LineaPreparada>)>();
        foreach (var tipo in new[] { TipoDeExcepcion.Descuento, TipoDeExcepcion.Precio, TipoDeExcepcion.Margen })
        {
            var afectadas = lineas.Where(l => l.Importes.Excepciones.Any(x => x.Tipo == tipo)).ToList();
            if (afectadas.Count == 0)
            {
                continue;
            }

            var deLinea = afectadas.Select(l => l.Importes.Excepciones.First(x => x.Tipo == tipo)).ToList();
            var texto = new StringBuilder();
            _ = texto.Append(CultureInfo.InvariantCulture, $"{tipoDeDocumento}|{Nombre(tipo)}|{documentoId}|{clienteId}");
            foreach (var l in afectadas.OrderBy(l => l.Solicitud.LineaId))
            {
                _ = texto.Append(
                    CultureInfo.InvariantCulture,
                    $"\n{l.Solicitud.LineaId}|{l.Copia.ConceptoId}|{Utiles.Texto(l.Importes.Cantidad)}|{Utiles.Texto(l.Importes.PrecioLista)}|{Utiles.Texto(l.Importes.PrecioUsado)}|{Utiles.Texto(l.Importes.Descuento.Porcentaje)}");
            }

            resultado.Add((
                new ExcepcionDeDocumento(
                    tipo, deLinea[0].Accion, deLinea.Max(x => x.Valor), deLinea[0].Unidad, deLinea[0].Limite, Utiles.IdentificadorDe(texto.ToString()), Descripcion(tipo, afectadas.Count),
                    Detalles(tipo, afectadas)),
                afectadas));
        }

        return resultado;
    }

    /// <summary>Qué se autoriza, en palabras (DEC-137). Nunca dice el costo ni el margen.</summary>
    private static string Descripcion(TipoDeExcepcion tipo, int lineas)
    {
        var cuantas = lineas == 1 ? "un producto" : $"{lineas} productos";
        return tipo switch
        {
            TipoDeExcepcion.Descuento => $"Descuento a mano sobre el límite de quien vende, en {cuantas} de una venta.",
            TipoDeExcepcion.Precio => $"Precio cambiado a mano, distinto del de lista, en {cuantas} de una venta.",
            _ => $"Precio por debajo del mínimo permitido, en {cuantas} de una venta.",
        };
    }

    /// <summary>Hasta doce pares (el tope de CORE): once líneas y, si hay más, cuántas faltan.</summary>
    private static List<DetalleDeAutorizacion> Detalles(TipoDeExcepcion tipo, List<LineaPreparada> afectadas)
    {
        const int Tope = 12;
        var visibles = afectadas.Count > Tope ? afectadas.Take(Tope - 1) : afectadas;
        var detalles = visibles.Select(l => new DetalleDeAutorizacion($"{l.Copia.Codigo} {l.Copia.Nombre}", Detalle(tipo, l))).ToList();
        if (afectadas.Count > Tope)
        {
            detalles.Add(new DetalleDeAutorizacion("Además", $"{afectadas.Count - (Tope - 1)} productos más"));
        }

        return detalles;
    }

    private static string Detalle(TipoDeExcepcion tipo, LineaPreparada l)
    {
        var i = l.Importes;
        var cantidad = $"Cantidad {Utiles.Texto(i.Cantidad)} {l.Copia.UnidadClave}; precio de lista {i.PrecioLista.ToString("0.00##", CultureInfo.InvariantCulture)}";
        return tipo switch
        {
            TipoDeExcepcion.Descuento => $"{cantidad}; descuento pedido {Utiles.Texto(i.Descuento.Porcentaje)} %",
            TipoDeExcepcion.Precio => $"{cantidad}; precio pedido {i.PrecioUsado.ToString("0.00##", CultureInfo.InvariantCulture)}",
            _ => $"{cantidad}; precio de venta {i.PrecioAplicado.ToString("0.00##", CultureInfo.InvariantCulture)}",
        };
    }

    /// <summary>
    /// Un 428 por vez, en el orden descuento, precio y margen. La autorización de la raíz (<c>autorizacionId</c>) se prueba primero con cada tipo; las demás ya aprobadas del mismo
    /// documento se usan solas (DEC-125). Una autorización de la raíz que no ampara ninguna excepción de esta venta es 422 <c>core.autorizacion.no_valida</c>, salvo que la venta tenga
    /// además excepciones de otro módulo (existencia negativa o crédito), que la reciben ellos.
    /// </summary>
    internal async Task<(IReadOnlyList<ExcepcionAutorizada> Autorizadas, ErrorRegla? Error, bool RaizUsada)> ExigirAutorizacionesAsync(
        Guid documentoId, string tipoDeDocumento, VentaPreparada venta, IReadOnlyList<Guid> raices, bool hayExcepcionesDeOtros, CancellationToken cancelacion)
    {
        var excepciones = ExcepcionesDe(documentoId, venta.Cliente.EsPublicoGeneral ? Guid.Empty : venta.Cliente.Id, venta.Lineas, tipoDeDocumento);
        var consumidas = new Dictionary<TipoDeExcepcion, Guid>();
        var raizUsada = false;
        PeticionDeAutorizacion Peticion(ExcepcionDeDocumento x, Guid? id) =>
            new(x.Accion, tipoDeDocumento, x.HuellaId, x.Valor, x.Unidad, x.Limite, MotivoRequerido: true, AutorizacionId: id, Descripcion: x.Descripcion, Detalles: x.Detalles);

        foreach (var raiz in raices)
        {
            var usada = false;
            foreach (var (excepcion, _) in excepciones.Where(x => !consumidas.ContainsKey(x.Excepcion.Tipo)))
            {
                var conRaiz = await autorizaciones.ExigirAsync(Peticion(excepcion, raiz), cancelacion);
                if (conRaiz.EsCorrecto)
                {
                    consumidas[excepcion.Tipo] = conRaiz.Valor;
                    usada = true;
                    raizUsada = true;
                    break;
                }
            }

            if (!usada && excepciones.Count > 0 && !hayExcepcionesDeOtros)
            {
                return ([], ErroresVentas.AutorizacionNoValida(), false);
            }
        }

        foreach (var (excepcion, _) in excepciones.Where(x => !consumidas.ContainsKey(x.Excepcion.Tipo)))
        {
            // Sin identificador: usa la aprobada de esta misma persona para esta misma huella o deja la solicitud y lanza el 428.
            var sola = await autorizaciones.ExigirAsync(Peticion(excepcion, null), cancelacion);
            if (!sola.EsCorrecto)
            {
                return ([], sola.Error, raizUsada);
            }

            consumidas[excepcion.Tipo] = sola.Valor;
        }

        return ([.. excepciones.Select(x => new ExcepcionAutorizada(x.Excepcion, consumidas[x.Excepcion.Tipo], x.Lineas))], null, raizUsada);
    }

    private async Task<bool> NegativoPermitidoAsync(CancellationToken cancelacion)
    {
        var parametro = await parametros.ObtenerAsync(ParametrosDeVentas.NegativoPermitido, cancelacion);
        return parametro.EsCorrecto && parametro.Valor.EsVerdadero;
    }

    /// <summary>
    /// IT-460 (FR-VEN-006, SPEC-INV-003 §5.3): agrega al 422 BR-VEN-003 el bloque <c>enRed</c>, solo informativo. Es de solo lectura, sin transacción ni bloqueos propios, con tope de tiempo
    /// (<see cref="TopeDeConsultaEnRed"/>): nunca cambia el código, el mensaje ni las líneas del error, ni lo retrasa más que el tope. La cancelación del cliente sí se propaga.
    /// </summary>
    private async Task<ErrorRegla> ConExistenciaEnRedAsync(ErrorRegla error, IEnumerable<LineaPreparada> lineas, CancellationToken cancelacion)
    {
        using var tope = CancellationTokenSource.CreateLinkedTokenSource(cancelacion);
        tope.CancelAfter(TopeDeConsultaEnRed);
        FaltanteEnRed red;
        try
        {
            red = await existenciaEnRed.ConsultarAsync([.. lineas.Select(l => l.Copia.ConceptoId)], tope.Token);
        }
        catch (OperationCanceledException) when (!cancelacion.IsCancellationRequested)
        {
            red = FaltanteEnRed.SinDato;
        }

        var datos = new Dictionary<string, object?>(error.Datos ?? new Dictionary<string, object?>()) { [DatoEnRed] = red };
        return error with { Datos = datos };
    }

    internal static List<object> LineasConFaltante(IEnumerable<LineaPreparada> lineas) =>
        [.. lineas.Select(l => (object)new { lineaId = l.Solicitud.LineaId, conceptoId = l.Copia.ConceptoId, solicitada = l.Solicitud.Cantidad, disponible = l.Disponible ?? 0m, almacenId = l.AlmacenId })];

    /// <summary>
    /// INV ya tiene bloqueados los saldos de esta venta y dijo que no alcanza: se vuelve a leer el disponible y se responde con <b>solo</b> las líneas que faltan (última pieza).
    /// Sin decisión, BR-VEN-003; si todas pedían vender en negativo, BR-INV-006. No se guarda ninguna de las demás: todo o nada.
    /// </summary>
    private async Task<ErrorRegla> FaltantesAlMomentoAsync(ConfirmarVentaComando comando, IReadOnlyList<LineaSolicitada> lineas, CancellationToken cancelacion)
    {
        var otraVez = await calculo.PrepararAsync(comando.ClienteId, lineas, paraConfirmar: true, cancelacion);
        if (!otraVez.EsCorrecto)
        {
            return otraVez.Error!;
        }

        var faltan = otraVez.Valor.Lineas.Where(l => l.MueveInventario && l.Faltante > 0).ToList();
        var sinDecidir = faltan.Where(l => !l.Solicitud.AutorizaNegativo).ToList();
        return sinDecidir.Count > 0
            ? ErroresVentas.Faltantes(LineasConFaltante(sinDecidir), await NegativoPermitidoAsync(cancelacion))
            : ErroresVentas.NegativoNoPermitido(LineasConFaltante(faltan));
    }

    /// <summary>
    /// Si otra petición ya confirmó este mismo documento, lanza <see cref="OperacionGanadaPorOtraException"/>: esta operación se aborta entera (nada de lo suyo queda, ni eventos)
    /// y el dueño de la transacción la repite; la comprobación inicial devuelve entonces la misma venta, o 409 si el contenido es otro. Sin gemelo confirmado no hace nada y
    /// quien llama deja salir el error original.
    /// </summary>
    private async Task AbortarSiGanoOtraAsync(ConfirmarVentaComando comando, Exception? original, CancellationToken cancelacion)
    {
        if (await consulta.ConfirmadaAsync(comando.DocumentoId, cancelacion) is not null)
        {
            throw original is null ? new OperacionGanadaPorOtraException() : new OperacionGanadaPorOtraException("Otra petición confirmó este documento.", original);
        }
    }

    /// <summary>Con el 428 de INV: las líneas que faltan ahora y nadie decidió vender en negativo; nulo si todas las que faltan pidieron autorizarNegativo.</summary>
    private async Task<ErrorRegla?> FaltantesSinDecidirAlMomentoAsync(ConfirmarVentaComando comando, IReadOnlyList<LineaSolicitada> lineas, CancellationToken cancelacion)
    {
        var otraVez = await calculo.PrepararAsync(comando.ClienteId, lineas, paraConfirmar: true, cancelacion);
        if (!otraVez.EsCorrecto)
        {
            return otraVez.Error!;
        }

        var sinDecidir = otraVez.Valor.Lineas.Where(l => l.MueveInventario && l.Faltante > 0 && !l.Solicitud.AutorizaNegativo).ToList();
        return sinDecidir.Count > 0 ? ErroresVentas.Faltantes(LineasConFaltante(sinDecidir), await NegativoPermitidoAsync(cancelacion)) : null;
    }

    internal async Task InsertarLineasAsync(
        Actor actor, Guid documentoId, VentaPreparada venta, Dictionary<Guid, decimal> costos, IReadOnlyList<ExcepcionAutorizada> autorizadas,
        IReadOnlyDictionary<Guid, ResolucionDeAutorizacion> resoluciones, CancellationToken cancelacion)
    {
        var numero = 0;
        foreach (var l in venta.Lineas)
        {
            numero++;
            var i = l.Importes;
            _ = await sql.EjecutarAsync(
                "INSERT INTO ven_documento_linea (id, empresa_id, sucursal_id, documento_id, numero, concepto_id, tipo_concepto, codigo, descripcion, unidad_clave, unidad_nombre, categoria_nombre, marca_nombre, "
                + "cantidad, lista_precio_id, precio_lista, precio_manual, precio_aplicado, descuento_tipo, descuento_porcentaje, descuento_monto, descuento_regla_id, base, importe, costo_unitario, "
                + "surtida_por_origen, almacen_id, origen_linea_id, precio_origen, creado_en) VALUES (@id, @e, @s, @d, @n, @c, @tipo, @codigo, @desc, @uc, @un, @cat, @marca, @cant, @lista, @pl, @pm, @pa, @dt, @dp, @dm, @regla, @base, @imp, "
                + "@costo, @surtida, @alm, @olinea, @porigen, @ahora)",
                cancelacion,
                ("@id", l.Solicitud.LineaId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@d", documentoId), ("@n", numero), ("@c", l.Copia.ConceptoId), ("@tipo", l.Copia.Tipo),
                ("@codigo", l.Copia.Codigo), ("@desc", l.Copia.Nombre), ("@uc", l.Copia.UnidadClave), ("@un", l.Copia.UnidadNombre), ("@cat", l.Copia.CategoriaNombre), ("@marca", l.Copia.MarcaNombre),
                ("@cant", i.Cantidad), ("@lista", l.Copia.Precio.ListaPrecioId), ("@pl", i.PrecioLista), ("@pm", i.PrecioEsManual ? i.PrecioUsado : null), ("@pa", i.PrecioAplicado),
                ("@dt", i.Descuento.Tipo), ("@dp", i.Descuento.Porcentaje), ("@dm", i.Descuento.Monto), ("@regla", l.ReglaId), ("@base", i.Base), ("@imp", i.Importe),
                ("@costo", costos.TryGetValue(l.Solicitud.LineaId, out var costo) ? costo : null), ("@surtida", l.Solicitud.SurtidaPorOrigen), ("@alm", l.MueveInventario ? l.AlmacenId : null), ("@olinea", OrigenDeLaLinea(l)), ("@porigen", l.Copia.Precio.Origen), ("@ahora", venta.Fecha));
            for (var n = 0; n < i.Impuestos.Count; n++)
            {
                var impuesto = i.Impuestos[n];
                _ = await sql.EjecutarAsync(
                    "INSERT INTO ven_documento_linea_impuesto (id, empresa_id, linea_id, numero, clave, nombre, tasa, monto) VALUES (@id, @e, @l, @n, @clave, @nombre, @tasa, @monto)",
                    cancelacion,
                    ("@id", identificadores.Nuevo()), ("@e", actor.EmpresaId), ("@l", l.Solicitud.LineaId), ("@n", n + 1), ("@clave", impuesto.Clave), ("@nombre", impuesto.Nombre),
                    ("@tasa", impuesto.Tasa), ("@monto", impuesto.Monto));
            }
        }

        foreach (var a in autorizadas)
        {
            foreach (var l in a.Lineas)
            {
                _ = await sql.EjecutarAsync(
                    "INSERT INTO ven_documento_linea_autorizacion (id, empresa_id, linea_id, accion, excepcion, autorizacion_id, autorizador_id, heredada) VALUES (@id, @e, @l, @accion, @x, @aut, @quien, 0)",
                    cancelacion,
                    ("@id", identificadores.Nuevo()), ("@e", actor.EmpresaId), ("@l", l.Solicitud.LineaId), ("@accion", a.Excepcion.Accion), ("@x", Nombre(a.Excepcion.Tipo)),
                    ("@aut", a.AutorizacionId), ("@quien", resoluciones[a.AutorizacionId].AutorizadorId));
            }
        }
    }

    /// <summary>Las autorizaciones de la cotización que la línea de la venta hereda sin consumir otra (<c>heredada = 1</c>).</summary>
    private async Task InsertarHeredadasAsync(Actor actor, VentaPreparada venta, CancellationToken cancelacion)
    {
        foreach (var l in venta.Lineas.Where(x => x.Solicitud.Firme is not null))
        {
            foreach (var h in l.Solicitud.Firme!.Autorizaciones)
            {
                _ = await sql.EjecutarAsync(
                    "INSERT INTO ven_documento_linea_autorizacion (id, empresa_id, linea_id, accion, excepcion, autorizacion_id, autorizador_id, heredada) VALUES (@id, @e, @l, @accion, @x, @aut, @quien, 1)",
                    cancelacion, ("@id", identificadores.Nuevo()), ("@e", actor.EmpresaId), ("@l", l.Solicitud.LineaId), ("@accion", h.Accion), ("@x", h.Excepcion), ("@aut", h.AutorizacionId), ("@quien", h.AutorizadorId));
            }
        }
    }

    /// <summary>La línea de origen: la del módulo que creó el documento (IT-086) o la de la cotización convertida. Una copia firme por origen no tiene línea de cotización.</summary>
    internal static Guid? OrigenDeLaLinea(LineaPreparada l) =>
        l.Solicitud.OrigenLineaId ?? (l.Solicitud.Firme is { } f && f.CotizacionLineaId != Guid.Empty ? f.CotizacionLineaId : null);

    private static object CuerpoDeConfirmado(
        Actor actor, ConfirmarVentaComando comando, VentaPreparada venta, FolioAsignado folio, DateOnly fechaLocal, SaldosDelEvento saldos, Dictionary<Guid, decimal> costos,
        IReadOnlyList<ExcepcionAutorizada> autorizadas, IReadOnlyDictionary<Guid, ResolucionDeAutorizacion> resoluciones, Guid? autorizacionCreditoId,
        UnidadDeLaVenta? unidad) =>
        CuerpoDeConfirmado(
            actor, comando.DocumentoId, comando.TurnoId, comando.CotizacionId is { } cotizacionDeOrigen ? new { tipo = CotizacionDeOrigen.TipoDeOrigen, id = cotizacionDeOrigen } : null, "principal",
            venta, folio, fechaLocal, saldos, costos, autorizadas, resoluciones, autorizacionCreditoId, unidad);

    /// <summary>
    /// Cuerpo de <c>ven.documento.confirmado</c> (SPEC-VEN-001 §6.1, «Eventos publicados»): todas las líneas guardadas, con la cantidad vendida y su copia. IT-529 (SPEC-SYN-002 §13.2,
    /// DEC-143): <c>fechaLocal</c> es la misma que se guarda en el documento y <c>categoriaNombre</c>/<c>marcaNombre</c> la copia de la línea; campos opcionales, sin subir la versión (§9.2).
    /// IT-551 (DEC-265): <c>autorizacionCreditoId</c>, la que se guarda en <c>ven_documento</c> (nula sin crédito o sin autorización), también opcional.
    /// IT-598 (SPEC-VEN-004 §5): <c>unidadId</c>, <c>unidadIdentificador</c> y <c>unidadDescripcion</c>, la copia guardada; opcionales, nulos sin unidad.
    /// </summary>
    internal static object CuerpoDeConfirmado(
        Actor actor, Guid documentoId, Guid? turnoId, object? origen, string clase, VentaPreparada venta, FolioAsignado folio, DateOnly fechaLocal, SaldosDelEvento saldos, Dictionary<Guid, decimal> costos,
        IReadOnlyList<ExcepcionAutorizada> autorizadas, IReadOnlyDictionary<Guid, ResolucionDeAutorizacion> resoluciones, Guid? autorizacionCreditoId,
        UnidadDeLaVenta? unidad = null) => new
        {
            documentoId,
            folio = folio.Texto,
            folioSerie = folio.Prefijo,
            folioNumero = folio.Numero,
            estado = "confirmado",
            clase,
            clienteId = venta.Cliente.Id,
            clienteNombre = venta.Cliente.Nombre,
            vendedorId = actor.UsuarioId,
            turnoId,
            origen,
            moneda = venta.Moneda,
            preciosConImpuesto = venta.PreciosConImpuesto,
            subtotal = venta.Totales.Subtotal,
            descuentoTotal = venta.Totales.DescuentoTotal,
            impuestos = venta.Totales.Impuestos,
            total = venta.Totales.Total,
            aCredito = saldos.ImporteACredito > 0,
            saldos.ImporteACredito,
            saldos.ImportePagado,
            saldos.ImporteAnticipos,
            saldos.ImporteSaldoFavor,
            saldos.ImporteDevuelto,
            saldos.SaldoPorPagar,
            autorizacionCreditoId,
            unidadId = unidad?.Id,
            unidadIdentificador = unidad?.Identificador,
            unidadDescripcion = unidad?.Descripcion,
            version = 1,
            creadoEn = venta.Fecha,
            fechaLocal = fechaLocal.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            lineas = venta.Lineas.Select(l => new
            {
                lineaId = l.Solicitud.LineaId,
                conceptoId = l.Copia.ConceptoId,
                tipo = l.Copia.Tipo,
                codigo = l.Copia.Codigo,
                descripcion = l.Copia.Nombre,
                unidad = new UnidadCopiada(l.Copia.UnidadClave, l.Copia.UnidadNombre),
                categoriaNombre = l.Copia.CategoriaNombre,
                marcaNombre = l.Copia.MarcaNombre,
                cantidad = l.Importes.Cantidad,
                listaPrecioId = l.Copia.Precio.ListaPrecioId,
                precioLista = l.Importes.PrecioLista,
                origenPrecio = l.Copia.Precio.Origen,
                precioAplicado = l.Importes.PrecioAplicado,
                descuento = l.Importes.Descuento,
                @base = l.Importes.Base,
                impuestos = l.Importes.Impuestos,
                importe = l.Importes.Importe,
                costoUnitario = costos.TryGetValue(l.Solicitud.LineaId, out var costo) ? costo : (decimal?)null,
                almacenId = l.MueveInventario ? l.AlmacenId : null,
                surtidaPorOrigen = l.Solicitud.SurtidaPorOrigen,
                origenLineaId = OrigenDeLaLinea(l),
                autorizaciones = autorizadas.Where(a => a.Lineas.Contains(l)).Select(a => new { accion = a.Excepcion.Accion, autorizacionId = a.AutorizacionId, autorizadorId = resoluciones[a.AutorizacionId].AutorizadorId, heredada = false })
                    .Concat((l.Solicitud.Firme?.Autorizaciones ?? []).Select(h => new { accion = h.Accion, autorizacionId = h.AutorizacionId, autorizadorId = h.AutorizadorId, heredada = true })).ToList(),
            }).ToList(),
        };
}
