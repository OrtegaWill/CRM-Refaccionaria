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
/// Devoluciones de venta (SPEC-VEN-003 §5.1, «Devolver»; BR-VEN-010 y BR-VEN-013; IT-050 parte 1: sin dinero de caja). <see cref="CalcularAsync"/> es de solo lectura (sin transacción, sin bloqueos, sin
/// autorizaciones); <see cref="RegistrarAsync"/> <b>nunca abre ni cierra una transacción</b>: participa de la de su dueño, que repite toda la operación ante un 1205/1213.
/// <para>Orden de bloqueo: 1) el documento (<c>FOR UPDATE</c>); 2) autorizaciones; 3) INV (compensaciones por línea); 4) FIN (documento por cobrar y saldo a favor); 5) folio; 6) inserciones, bitácora y evento.
/// Dos devoluciones de la misma línea, o una cancelación y una devolución, se serializan en el primer paso: la segunda espera, ve lo ya devuelto y recibe el error que corresponde.</para>
/// </summary>
public sealed class DevolverVenta(
    IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, LectorDeDocumento lector, ConsultarDevoluciones consulta, IAutorizaciones autorizaciones, IParametros parametros,
    IMotivos motivos, ITerceros terceros, IIntegracionOpcional<IMovimientosPorDocumento> movimientos, IIntegracionOpcional<IAlmacenes> almacenes, IIntegracionOpcional<ICredito> credito, IIntegracionOpcional<ISaldosFavor> saldosFavor,
    IFolios folios, IZonaDeLaSucursal zona, IReloj reloj, RegistroDeVentas registro, IGeneradorIdentificador identificadores, RegresoDeAnticipos anticipos) : IDevolucionDeVentas
{
    public const string TipoDeFolio = "ven.devolucion";

    private sealed record Calculada(LineaAbierta Linea, decimal Cantidad, ParteDevuelta Parte, DestinoDeDevolucion? Destino, Guid? AlmacenDestino)
    {
        public decimal Importe { get; init; } = Parte.Importe;

        public decimal Base { get; init; } = Parte.Base;

        public IReadOnlyList<decimal> Montos { get; init; } = Parte.Impuestos;
    }

    private sealed record Preparada(
        DocumentoAbierto Documento, IReadOnlyList<Calculada> Lineas, decimal Importe, RepartoDeDevolucion Reparto, int Dias, int? Plazo, bool FueraDePlazo, IReadOnlyList<AdvertenciaDeCalculo> Advertencias,
        bool DevueltoTotal, bool UsaSaldoFavor, decimal PorAbonos);

    public async Task<Resultado<CalculoDevolucion>> CalcularAsync(CalcularDevolucionPeticion peticion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        var documento = await lector.CargarAsync(peticion.DocumentoId, bloquear: false, cancelacion);
        if (documento is null)
        {
            return Resultado.Fallo<CalculoDevolucion>(ErroresVentas.NoExiste("El documento"));
        }

        var preparada = await PrepararAsync(documento, peticion.Lineas, peticion.Resolucion, exigirDestino: false, cancelacion);
        if (!preparada.EsCorrecto)
        {
            return Resultado.Fallo<CalculoDevolucion>(preparada.Error!);
        }

        var p = preparada.Valor;
        var lineas = p.Lineas.Select(c => new LineaDeDevolucionCalculada(
            c.Linea.Id, c.Linea.Cantidad, c.Linea.CantidadDevuelta, c.Linea.Cantidad - c.Linea.CantidadDevuelta, c.Cantidad, c.Importe, c.Base, ImpuestosDe(c), c.Destino, c.AlmacenDestino)).ToList();
        return Resultado.Correcto(new CalculoDevolucion(
            documento.Id, documento.Folio, await FechaDelDocumentoAsync(documento, cancelacion), p.Dias, p.Plazo, p.FueraDePlazo, lineas, p.Importe, Desglose(p.Reparto), Requisitos(p), p.Advertencias, documento.Version));
    }

    public async Task<Resultado<DevolucionRegistrada>> RegistrarAsync(RegistrarDevolucionComando comando, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("Una devolución se registra dentro de la transacción de quien la llama (SPEC-VEN-003 §5.1; ADR-005).");
        }

        var sesion = contexto.SesionRequerida;
        var actor = Actor.De(sesion);
        if (comando.DevolucionId == Guid.Empty)
        {
            return Resultado.Fallo<DevolucionRegistrada>(ErroresVentas.DatoInvalido("devolucionId", "Es obligatorio."));
        }

        if (comando.Observaciones is { Length: > Correcciones.ObservacionesMaximo })
        {
            return Resultado.Fallo<DevolucionRegistrada>(ErroresVentas.DatoInvalido("observaciones", $"Admite hasta {Correcciones.ObservacionesMaximo} caracteres."));
        }

        // 1) El documento, bloqueado.
        var documento = await lector.CargarAsync(comando.DocumentoId, bloquear: true, cancelacion);
        if (documento is null)
        {
            return Resultado.Fallo<DevolucionRegistrada>(ErroresVentas.NoExiste("El documento"));
        }

        if (await consulta.ExisteAsync(comando.DevolucionId, cancelacion))
        {
            // El identificador ya se usó: 409 con el registro si es de esta sucursal (la terminal lo toma como éxito); sin él si no, para no revelar de quién es.
            return Resultado.Fallo<DevolucionRegistrada>(ErroresVentas.DevolucionRepetida(comando.DevolucionId, await consulta.ContratoAsync(comando.DevolucionId, cancelacion)));
        }

        if (documento.Estado == "cancelado")
        {
            return Resultado.Fallo<DevolucionRegistrada>(ErroresVentas.Cancelado());
        }

        if (comando.Version != documento.Version)
        {
            return Resultado.Fallo<DevolucionRegistrada>(ErroresVentas.VersionObsoleta("El documento"));
        }

        if (comando.MotivoId == Guid.Empty || !await motivos.ExisteActivoDeTipoAsync(actor.EmpresaId, comando.MotivoId, "devolucionVenta", cancelacion))
        {
            return Resultado.Fallo<DevolucionRegistrada>(ErroresVentas.SinMotivoDeDevolucion());
        }

        var preparada = await PrepararAsync(documento, comando.Lineas, comando.Resolucion, exigirDestino: true, cancelacion);
        if (!preparada.EsCorrecto)
        {
            return Resultado.Fallo<DevolucionRegistrada>(preparada.Error!);
        }

        var p = preparada.Valor;
        var reparto = p.Reparto;

        // Lo que el cliente pagó con abonos a una venta a crédito solo se devuelve como saldo a favor; lo que entró por caja al vender (venta mixta) sí se reembolsa.
        if (comando.Resolucion == ResolucionDeDevolucion.Reembolso && p.PorAbonos > 0m)
        {
            return Resultado.Fallo<DevolucionRegistrada>(ErroresVentas.AbonosSoloComoSaldoFavor(p.PorAbonos));
        }

        // Lo que sale de caja entra por POST /pos/reembolsos: la suma de los reembolsos es exactamente lo que se resuelve en dinero. Con saldo a favor, o sin caja, no hay reembolso.
        var aReembolsar = comando.Resolucion == ResolucionDeDevolucion.Reembolso ? reparto.Caja : 0m;
        if (aReembolsar > 0 && comando.ImporteReembolsado == 0m)
        {
            return Resultado.Fallo<DevolucionRegistrada>(ErroresVentas.RequiereCaja(aReembolsar));
        }

        if (comando.ImporteReembolsado != aReembolsar)
        {
            return Resultado.Fallo<DevolucionRegistrada>(ErroresVentas.ReembolsoDeDevolucionDistinto(aReembolsar));
        }

        // 2) Autorizaciones de un solo uso, una por vez y ligadas al contenido: importe y, si pasó el plazo, la de nivel superior (DEC-125).
        var huella = Utiles.IdentificadorDe(
            $"ven.devolucion|{documento.Id:N}|{comando.Resolucion}|{Utiles.Texto(p.Importe)}|" + string.Join(';', p.Lineas.Select(c => $"{c.Linea.Id:N}:{Utiles.Texto(c.Cantidad)}:{c.Destino}:{c.AlmacenDestino:N}")));
        var ofrecidas = comando.AutorizacionIds ?? [];
        var consumidas = new HashSet<Guid>();
        var porImporte = await Correcciones.ExigirAsync(
            autorizaciones,
            new PeticionDeAutorizacion(
                Correcciones.AccionDevolver, ConfirmarVenta.DocumentoDeAutorizacion, huella, p.Importe, UnidadDeValor.Importe, 0m, MotivoRequerido: true,
                Descripcion: "Devolución de una venta", Detalles: [new DetalleDeAutorizacion("Venta", documento.Folio), new DetalleDeAutorizacion("Importe", Utiles.Texto(p.Importe))]),
            ofrecidas, consumidas, esElPrimero: true, cancelacion);
        if (!porImporte.EsCorrecto)
        {
            return Resultado.Fallo<DevolucionRegistrada>(porImporte.Error!);
        }

        Guid? porPlazo = null;
        if (p.FueraDePlazo)
        {
            var retraso = p.Dias - p.Plazo!.Value;
            var plazo = await Correcciones.ExigirAsync(
                autorizaciones,
                new PeticionDeAutorizacion(
                    Correcciones.AccionFueraDePlazo, ConfirmarVenta.DocumentoDeAutorizacion, huella, retraso, UnidadDeValor.Cantidad, 0m, MotivoRequerido: true,
                    Descripcion: $"Devolución fuera del plazo: han pasado {p.Dias} días desde la venta y se permiten {p.Plazo.Value}", Detalles: [new DetalleDeAutorizacion("Venta", documento.Folio), new DetalleDeAutorizacion("Días de retraso", retraso.ToString(System.Globalization.CultureInfo.InvariantCulture))]),
                ofrecidas, consumidas, esElPrimero: false, cancelacion);
            if (!plazo.EsCorrecto)
            {
                return Resultado.Fallo<DevolucionRegistrada>(plazo.Error!);
            }

            porPlazo = plazo.Valor;
        }

        // Anticipos aplicados (nivel 3, antes de INV): la parte aAnticipos vuelve al saldo de sus anticipos, nunca a dinero.
        _ = await anticipos.RegresarAsync(documento.Id, reparto.Anticipos, Correcciones.OrigenDeDevolucion, comando.DevolucionId, cancelacion);

        // 3) INV: cada línea que reingresa regresa al costo con que salió, por compensación de su salida.
        var movimientosDeLinea = new Dictionary<Guid, (Guid? MovimientoId, decimal? Costo)>();
        var inv = p.Lineas.Any(c => c.Destino is DestinoDeDevolucion.Vendible or DestinoDeDevolucion.NoVendible) ? await movimientos.ObtenerAsync(cancelacion) : null;
        foreach (var c in p.Lineas)
        {
            if (c.Destino is not (DestinoDeDevolucion.Vendible or DestinoDeDevolucion.NoVendible))
            {
                movimientosDeLinea[c.Linea.Id] = (null, c.Linea.Costo);
                continue;
            }

            // Como al cancelar, todas las salidas de la línea: las piezas ya devueltas se descuentan de las salidas en orden y lo que se devuelve ahora sale de las siguientes.
            var salidas = (await inv!.PorOrigenAsync(Correcciones.OrigenDeSalida, documento.Id, c.Linea.Id, cancelacion)).Where(m => m.Sentido < 0).ToList();
            if (salidas.Count == 0)
            {
                return Resultado.Fallo<DevolucionRegistrada>(ErroresVentas.DestinoNoValido("lineas", "La línea no tiene salida de inventario que compensar."));
            }

            // Hoy ConfirmarVenta registra una sola salida por línea y nada más escribe ese origen. Dos salidas compensarían con el mismo origen y INV rechazaría la segunda: se dice claro.
            if (salidas.Count > 1)
            {
                return Resultado.Fallo<DevolucionRegistrada>(ErroresVentas.DatoInvalido("lineas", "La línea tiene más de una salida de inventario; esta versión compensa una sola por línea."));
            }

            var yaDevuelta = c.Linea.CantidadDevuelta;
            var porDevolver = c.Cantidad;
            Guid? primero = null;
            var valorTotal = 0m;
            foreach (var salida in salidas)
            {
                var consumida = Math.Min(yaDevuelta, salida.Cantidad);
                yaDevuelta -= consumida;
                var parte = salidas.Count == 1 ? porDevolver : Math.Min(porDevolver, salida.Cantidad - consumida);
                if (parte <= 0m)
                {
                    continue;
                }

                var compensada = await inv.CompensarAsync(
                    salida.MovimientoId, new OrigenDocumento(Correcciones.OrigenDeDevolucionLinea, comando.DevolucionId, c.Linea.Id), Correcciones.TipoDeEntrada, parte, cancelacion, c.AlmacenDestino);
                if (!compensada.EsCorrecto)
                {
                    return Resultado.Fallo<DevolucionRegistrada>(compensada.Error!);
                }

                primero ??= compensada.Valor.MovimientoId;
                valorTotal += parte * compensada.Valor.CostoUnitario;
                porDevolver -= parte;
            }

            if (porDevolver > 0m || primero is null)
            {
                return Resultado.Fallo<DevolucionRegistrada>(ErroresVentas.DestinoNoValido("lineas", "Las salidas de la línea no alcanzan para compensar lo que se devuelve."));
            }

            movimientosDeLinea[c.Linea.Id] = (primero, c.Cantidad == 0m ? null : valorTotal / c.Cantidad);
        }

        // 4) FIN: baja primero el adeudo; solo lo pagado va a saldo a favor.
        if (reparto.Credito > 0)
        {
            var finanzas = (await credito.ObtenerAsync(cancelacion))!;
            var reducido = await finanzas.ReducirSaldoDeDocumentoAsync(documento.Id, reparto.Credito, new OrigenDeOperacion(Correcciones.OrigenDeDevolucion, comando.DevolucionId), cancelacion);
            if (!reducido.EsCorrecto)
            {
                return Resultado.Fallo<DevolucionRegistrada>(reducido.Error!);
            }

            if (reducido.Valor.Reducido != reparto.Credito)
            {
                // Otro movimiento cambió el saldo entre leerlo y reducirlo: no se devuelve de más ni se ajusta en silencio.
                throw new OperacionGanadaPorOtraException("El saldo del documento por cobrar cambió durante la devolución; se repite completa.");
            }
        }

        // FIN guarda cuánto de lo abonado pasa a saldo a favor: con eso rechaza revertir esos abonos (DEC-219, H-45 A; DEC-228).
        if (p.PorAbonos > 0m)
        {
            var finanzas = (await credito.ObtenerAsync(cancelacion))!;
            var declarado = await finanzas.DeclararAbonosASaldoFavorAsync(documento.Id, p.PorAbonos, new OrigenDeOperacion(Correcciones.OrigenDeDevolucion, comando.DevolucionId), cancelacion);
            if (!declarado.EsCorrecto)
            {
                return Resultado.Fallo<DevolucionRegistrada>(declarado.Error!);
            }
        }

        var aSaldoFavor = (comando.Resolucion == ResolucionDeDevolucion.SaldoFavor ? reparto.Caja : 0m) + reparto.SaldoFavorAplicado;
        SaldoFavorDeDevolucion? saldoFavor = null;
        if (aSaldoFavor > 0)
        {
            var favor = (await saldosFavor.ObtenerAsync(cancelacion))!;
            var registrado = await favor.RegistrarAsync(documento.ClienteId, new OrigenDeOperacion(Correcciones.OrigenDeDevolucion, comando.DevolucionId), aSaldoFavor, "Devolución de la venta " + documento.Folio, cancelacion);
            if (!registrado.EsCorrecto)
            {
                return Resultado.Fallo<DevolucionRegistrada>(registrado.Error!);
            }

            saldoFavor = new SaldoFavorDeDevolucion(registrado.Valor.SaldoFavorId, aSaldoFavor);
        }

        // 5) El folio, casi al final.
        var folio = await folios.SiguienteAsync(actor.SucursalId, TipoDeFolio, cancelacion);
        if (!folio.EsCorrecto)
        {
            return Resultado.Fallo<DevolucionRegistrada>(folio.Error!);
        }

        // 6) Registros nuevos; el documento solo suma lo devuelto y baja lo que aún se debía.
        var observaciones = string.IsNullOrWhiteSpace(comando.Observaciones) ? null : comando.Observaciones.Trim();
        var origen = Utiles.Origen(actor, reloj.Ahora);
        var creadoEn = Utiles.Truncar(reloj.Ahora);
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO ven_devolucion (id, empresa_id, sucursal_id, documento_id, folio_serie, folio_numero, folio, resolucion, motivo_id, importe, importe_saldo_pendiente, importe_credito, importe_caja, "
                + "importe_saldo_favor_aplicado, importe_anticipos, importe_reembolsado, importe_saldo_favor, saldo_favor_id, autorizacion_id, autorizacion_plazo_id, observaciones, "
                + $"{Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @d, @serie, @numero, @folio, @res, @m, @imp, @pend, @cred, @caja, @sfa, @ant, @rem, @sf, @sfid, @a1, @a2, @obs, {Utiles.ValoresDeCreacion})",
                cancelacion,
                origen.Con(
                    ("@id", comando.DevolucionId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@d", documento.Id), ("@serie", folio.Valor.Prefijo), ("@numero", folio.Valor.Numero), ("@folio", folio.Valor.Texto),
                    ("@res", comando.Resolucion == ResolucionDeDevolucion.Reembolso ? "reembolso" : "saldoFavor"), ("@m", comando.MotivoId), ("@imp", p.Importe), ("@pend", reparto.SaldoPendiente),
                    ("@cred", reparto.Credito), ("@caja", reparto.Caja), ("@sfa", reparto.SaldoFavorAplicado), ("@ant", reparto.Anticipos), ("@rem", comando.ImporteReembolsado), ("@sf", aSaldoFavor), ("@sfid", saldoFavor?.Id), ("@a1", porImporte.Valor), ("@a2", porPlazo), ("@obs", observaciones)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            return Resultado.Fallo<DevolucionRegistrada>(ErroresVentas.DevolucionRepetida(comando.DevolucionId, null));
        }

        var eventoLineas = new List<object>();
        var lineasDevueltas = new List<LineaDevuelta>();
        foreach (var c in p.Lineas)
        {
            var filaId = identificadores.Nuevo();
            var (movimientoId, costo) = movimientosDeLinea[c.Linea.Id];
            var almacen = c.Destino is DestinoDeDevolucion.NoReingresa ? null : c.AlmacenDestino ?? c.Linea.AlmacenId;
            _ = await sql.EjecutarAsync(
                "INSERT INTO ven_devolucion_linea (id, empresa_id, sucursal_id, devolucion_id, documento_id, linea_id, numero, concepto_id, cantidad, importe, base, destino, almacen_id, costo_unitario, movimiento_id, creado_en) "
                + "VALUES (@id, @e, @s, @dev, @d, @l, @n, @c, @q, @imp, @base, @dest, @alm, @costo, @mov, @ahora)",
                cancelacion,
                origen.Con(
                    ("@id", filaId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@dev", comando.DevolucionId), ("@d", documento.Id), ("@l", c.Linea.Id), ("@n", c.Linea.Numero), ("@c", c.Linea.ConceptoId),
                    ("@q", c.Cantidad), ("@imp", c.Importe), ("@base", c.Base), ("@dest", NombreDeDestino(c.Destino!.Value)), ("@alm", almacen), ("@costo", costo), ("@mov", movimientoId)));
            for (var i = 0; i < c.Linea.Impuestos.Count; i++)
            {
                var impuesto = c.Linea.Impuestos[i];
                _ = await sql.EjecutarAsync(
                    "INSERT INTO ven_devolucion_linea_impuesto (id, empresa_id, devolucion_linea_id, numero, clave, nombre, tasa, monto) VALUES (@id, @e, @dl, @n, @clave, @nombre, @tasa, @monto)",
                    cancelacion,
                    ("@id", identificadores.Nuevo()), ("@e", actor.EmpresaId), ("@dl", filaId), ("@n", i + 1), ("@clave", impuesto.Clave), ("@nombre", impuesto.Nombre), ("@tasa", impuesto.Tasa), ("@monto", c.Montos[i]));
            }

            _ = await sql.EjecutarAsync(
                "UPDATE ven_documento_linea SET cantidad_devuelta = cantidad_devuelta + @q WHERE id = @l AND empresa_id = @e AND sucursal_id = @s",
                cancelacion, ("@q", c.Cantidad), ("@l", c.Linea.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
            lineasDevueltas.Add(new LineaDevuelta(c.Linea.Id, c.Cantidad, c.Importe, c.Destino!.Value, almacen, movimientoId));
            eventoLineas.Add(new
            {
                devolucionLineaId = filaId,
                lineaId = c.Linea.Id,
                conceptoId = c.Linea.ConceptoId,
                cantidad = c.Cantidad,
                cantidadDevuelta = c.Linea.CantidadDevuelta + c.Cantidad,
                importe = c.Importe,
                @base = c.Base,
                impuestos = ImpuestosDe(c).Select(i => new { i.Clave, i.Nombre, i.Tasa, i.Monto }),
                destino = NombreDeDestino(c.Destino!.Value),
                almacenId = almacen,
                costoUnitario = costo,
                movimientoId,
            });
        }

        var devueltoAcumulado = documento.Devuelto + p.Importe;
        var saldoNuevo = documento.Saldo - reparto.SaldoPendiente;
        _ = await sql.EjecutarAsync(
            $"UPDATE ven_documento SET importe_devuelto = @dev, saldo_por_pagar = @saldo, {Utiles.AsignacionDeCambio} WHERE id = @d AND empresa_id = @e AND sucursal_id = @s",
            cancelacion, origen.Con(("@dev", devueltoAcumulado), ("@saldo", saldoNuevo), ("@d", documento.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        var version = documento.Version + 1;
        await registro.BitacoraAsync(
            "ven_devolucion", comando.DevolucionId, "devolver", null,
            new Dictionary<string, object?>
            {
                ["folio"] = folio.Valor.Texto,
                ["documentoId"] = documento.Id,
                ["resolucion"] = comando.Resolucion.ToString(),
                ["motivoId"] = comando.MotivoId,
                ["observaciones"] = observaciones,
                ["importe"] = p.Importe,
                ["aSaldoPendiente"] = reparto.SaldoPendiente,
                ["aCredito"] = reparto.Credito,
                ["aSaldoFavor"] = aSaldoFavor,
                ["lineas"] = p.Lineas.Count,
            },
            cancelacion, porImporte.Valor);
        if (porPlazo is { } autorizacionDePlazo)
        {
            await registro.BitacoraAsync("ven_devolucion", comando.DevolucionId, "devolucion_fuera_de_plazo", null, new Dictionary<string, object?> { ["diasTranscurridos"] = p.Dias, ["plazoDias"] = p.Plazo }, cancelacion, autorizacionDePlazo);
        }

        var estadoFinal = documento.Estado;
        await registro.EventoAsync(
            actor, EventosDeVentas.DevolucionRegistrada,
            new
            {
                devolucionId = comando.DevolucionId,
                folio = folio.Valor.Texto,
                folioSerie = folio.Valor.Prefijo,
                folioNumero = folio.Valor.Numero,
                documentoId = documento.Id,
                documentoFolio = documento.Folio,
                clienteId = documento.ClienteId,
                moneda = documento.Moneda,
                preciosConImpuesto = documento.PreciosConImpuesto,
                motivoId = comando.MotivoId,
                resolucion = comando.Resolucion == ResolucionDeDevolucion.Reembolso ? "reembolso" : "saldoFavor",
                importeDevolucion = p.Importe,
                aResolver = reparto.Caja,
                importeReembolsado = comando.ImporteReembolsado,
                aCredito = reparto.Credito,
                aSaldoFavor,
                // IT-551 (SPEC-SYN-002 §7.3 y §13.2; DEC-265): lo que la fila guarda y no viajaba, para que el central la escriba sin preguntar. Opcionales, sin subir la versión.
                aSaldoPendiente = reparto.SaldoPendiente,
                aSaldoFavorAplicado = reparto.SaldoFavorAplicado,
                aAnticipos = reparto.Anticipos,
                saldoFavorId = saldoFavor?.Id,
                observaciones,
                autorizacionId = porImporte.Valor,
                autorizacionPlazoId = porPlazo,
                turnoId = comando.TurnoId,
                creadoEn,
                lineas = eventoLineas,
                documento = new
                {
                    estado = estadoFinal,
                    importeACredito = documento.ImporteACredito,
                    importePagado = documento.Pagado,
                    importeAnticipos = documento.Anticipos,
                    importeSaldoFavor = documento.SaldoFavor,
                    importeDevuelto = devueltoAcumulado,
                    saldoPorPagar = saldoNuevo,
                    version,
                },
            },
            cancelacion);
        return Resultado.Correcto(new DevolucionRegistrada(
            comando.DevolucionId, folio.Valor.Texto, documento.Id, documento.Folio, "registrada", p.Importe, Desglose(reparto), comando.Resolucion, lineasDevueltas, saldoFavor, comando.ImporteReembolsado, p.DevueltoTotal, version, creadoEn));
    }

    // ---------- Cálculo compartido por calcular y registrar ----------

    private async Task<Resultado<Preparada>> PrepararAsync(
        DocumentoAbierto documento, IReadOnlyList<LineaADevolver>? pedidas, ResolucionDeDevolucion resolucion, bool exigirDestino, CancellationToken cancelacion)
    {
        if (documento.Estado == "cancelado")
        {
            return Resultado.Fallo<Preparada>(ErroresVentas.Cancelado());
        }

        if (pedidas is null || pedidas.Count == 0)
        {
            return Resultado.Fallo<Preparada>(ErroresVentas.DevolucionSinLineasPedidas());
        }

        var lineas = await lector.LineasAsync(documento.Id, cancelacion);
        var errores = new List<DetalleError>();
        var excedidas = new List<object>();
        for (var i = 0; i < pedidas.Count; i++)
        {
            var p = pedidas[i];
            var linea = lineas.FirstOrDefault(l => l.Id == p.LineaId);
            if (linea is null)
            {
                errores.Add(new DetalleError($"lineas[{i}].lineaId", "No es una línea del documento."));
            }
            else if (pedidas.Take(i).Any(o => o.LineaId == p.LineaId))
            {
                errores.Add(new DetalleError($"lineas[{i}].lineaId", "La línea viene repetida."));
            }
            else if (p.Cantidad <= 0 || Utiles.PasaDe(p.Cantidad, 4))
            {
                errores.Add(new DetalleError($"lineas[{i}].cantidad", "Debe ser mayor que cero, con cuatro decimales como máximo."));
            }
            else if (p.Cantidad > linea.Cantidad - linea.CantidadDevuelta)
            {
                excedidas.Add(new { lineaId = linea.Id, vendida = linea.Cantidad, devuelta = linea.CantidadDevuelta, devolvible = linea.Cantidad - linea.CantidadDevuelta });
            }
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<Preparada>(ErroresVentas.DatosInvalidos(errores));
        }

        if (excedidas.Count > 0)
        {
            return Resultado.Fallo<Preparada>(ErroresVentas.DevolucionExcede(excedidas));
        }

        // Un documento que movió inventario o es a crédito no se corrige a medias, tampoco si lo que se devuelve no reingresa: sin su módulo se rechaza (calcular y registrar).
        if (await CorreccionSinModulo.RevisarAsync(documento, lineas, movimientos, credito, cancelacion) is { } sinModulo)
        {
            return Resultado.Fallo<Preparada>(sinModulo);
        }

        // Condición de la pieza (DP-20): la elige la persona, línea por línea.
        var inv = await movimientos.ObtenerAsync(cancelacion);
        // El almacén no vendible por omisión: el parámetro de la sucursal y, si no hay, el único no vendible activo de INV (cero o varios: se pide uno).
        var noVendible = await Correcciones.GuidAsync(parametros, ParametrosDeCorrecciones.AlmacenNoVendible, cancelacion);
        if (noVendible is null && pedidas.Any(x => x.Destino is DestinoDeDevolucion.NoVendible && x.AlmacenId is null) && await almacenes.ObtenerAsync(cancelacion) is { } deInv)
        {
            noVendible = await deInv.UnicoNoVendibleAsync(cancelacion);
        }

        var destinos = new List<(DestinoDeDevolucion? Destino, Guid? Almacen)>();
        for (var i = 0; i < pedidas.Count; i++)
        {
            var p = pedidas[i];
            var linea = lineas.First(l => l.Id == p.LineaId);
            if (p.Destino is null)
            {
                if (exigirDestino)
                {
                    return Resultado.Fallo<Preparada>(ErroresVentas.DatoInvalido($"lineas[{i}].destino", "Es obligatorio: vendible, noVendible o noReingresa."));
                }

                destinos.Add((null, null));
                continue;
            }

            if (p.Destino is DestinoDeDevolucion.NoReingresa)
            {
                destinos.Add((DestinoDeDevolucion.NoReingresa, null));
                continue;
            }

            if (linea.AlmacenId is null || linea.SurtidaPorOrigen || inv is null)
            {
                return Resultado.Fallo<Preparada>(ErroresVentas.DestinoNoValido($"lineas[{i}].destino", "Esta línea no maneja existencias o la surtió otro módulo: solo admite noReingresa."));
            }

            if (p.Destino is DestinoDeDevolucion.NoVendible && (p.AlmacenId ?? noVendible) is null)
            {
                return Resultado.Fallo<Preparada>(ErroresVentas.SinAlmacenNoVendible($"lineas[{i}].almacenId"));
            }

            // El almacén de regreso debe seguir activo (si se desactivó después de vender, se pide otro en la línea) y ser del tipo que pide el destino
            // (SPEC-VEN-003 §5.1), venga de la línea, del parámetro o de la salida: una pieza no vendible nunca entra a existencia de venta, ni al revés.
            var regreso = p.Destino is DestinoDeDevolucion.NoVendible ? p.AlmacenId ?? noVendible : p.AlmacenId ?? linea.AlmacenId;
            if (regreso is { } elegido && await almacenes.ObtenerAsync(cancelacion) is { } deAlmacenes)
            {
                var almacen = await deAlmacenes.ObtenerAsync(elegido, cancelacion);
                if (almacen is not { Activo: true })
                {
                    return Resultado.Fallo<Preparada>(ErroresVentas.AlmacenDeRegresoInactivo($"lineas[{i}].almacenId"));
                }

                if (almacen.Vendible != (p.Destino is DestinoDeDevolucion.Vendible))
                {
                    return Resultado.Fallo<Preparada>(ErroresVentas.DestinoNoValido($"lineas[{i}].almacenId", p.Destino is DestinoDeDevolucion.Vendible
                        ? "El destino vendible pide un almacén de venta: indica en la línea un almacén vendible."
                        : "El destino noVendible pide un almacén no vendible: indica uno en la línea o avisa al administrador para revisar el configurado."));
                }
            }

            destinos.Add((p.Destino, p.Destino is DestinoDeDevolucion.NoVendible ? p.AlmacenId ?? noVendible : p.AlmacenId));
        }

        // Saldo a favor: cliente identificado y FIN habilitado (BR-TER-005; sin FIN solo hay reembolso).
        var finanzas = await credito.ObtenerAsync(cancelacion);
        var favor = await saldosFavor.ObtenerAsync(cancelacion);
        if (resolucion == ResolucionDeDevolucion.SaldoFavor)
        {
            var cliente = await terceros.ObtenerAsync(contexto.SesionRequerida.EmpresaId, documento.ClienteId, cancelacion);
            if (cliente is null || cliente.EsPublicoGeneral)
            {
                return Resultado.Fallo<Preparada>(ErroresVentas.DevolucionSinCliente());
            }

            if (favor is null)
            {
                return Resultado.Fallo<Preparada>(ErroresVentas.SaldoFavorNoDisponible());
            }
        }

        var ya = await YaDevueltoAsync(documento.Id, cancelacion);
        var calculadas = new List<Calculada>();
        for (var i = 0; i < pedidas.Count; i++)
        {
            var linea = lineas.First(l => l.Id == pedidas[i].LineaId);
            var antes = ya.GetValueOrDefault(linea.Id) ?? YaDevueltoDeLinea.Nada(linea.Impuestos.Count);
            var parte = CalculoDeDevolucion.DeLinea(linea.Cantidad, linea.CantidadDevuelta, pedidas[i].Cantidad, linea.Base, [.. linea.Impuestos.Select(x => new ImpuestoDeLineaVendida(x.Clave, x.Monto))], antes);
            calculadas.Add(new Calculada(linea, pedidas[i].Cantidad, parte, destinos[i].Destino, destinos[i].Almacen));
        }

        // El centavo del documento (DEC-179): ninguna devolución pasa de total − devuelto y la que agota el documento vale exactamente eso; sin líneas negativas.
        var devueltoTotal = lineas.All(l => l.CantidadDevuelta + (calculadas.FirstOrDefault(c => c.Linea.Id == l.Id)?.Cantidad ?? 0m) == l.Cantidad);
        var ajustadas = CalculoDeDevolucion.AjustarAlDocumento([.. calculadas.Select(c => c.Parte)], documento.Total - documento.Devuelto, devueltoTotal);
        for (var i = 0; i < calculadas.Count; i++)
        {
            calculadas[i] = calculadas[i] with { Importe = ajustadas[i].Importe, Base = ajustadas[i].Base, Montos = ajustadas[i].Impuestos };
        }

        var importe = calculadas.Sum(c => c.Importe);
        var saldoACredito = documento.ACredito ? (await finanzas!.SaldoDeDocumentoAsync(documento.Id, cancelacion))?.Saldo ?? 0m : 0m;
        var previas = await sql.ListarAsync(
            "SELECT COALESCE(SUM(importe_caja), 0), COALESCE(SUM(importe_saldo_favor_aplicado), 0), COALESCE(SUM(importe_anticipos), 0) "
            + "FROM ven_devolucion WHERE documento_id = @d AND empresa_id = @e AND sucursal_id = @s",
            l => (Caja: l.GetDecimal(0), SaldoFavor: l.GetDecimal(1), Anticipos: l.GetDecimal(2)), cancelacion,
            ("@d", documento.Id), ("@e", contexto.SesionRequerida.EmpresaId), ("@s", contexto.SesionRequerida.SucursalId));
        var reparto = CalculoDeDevolucion.Repartir(
            importe, documento.Saldo, saldoACredito, documento.Pagado - previas[0].Caja, documento.SaldoFavor - previas[0].SaldoFavor, documento.Anticipos - previas[0].Anticipos);
        var porAbonos = 0m;
        if (documento.ACredito && reparto.Total < importe)
        {
            // Venta a crédito (decisión 1 de IT-050): lo que excede el adeudo es dinero que el cliente sí pagó (con abonos de FIN, aunque importe_pagado sea 0),
            // porque lo devuelto nunca supera el total menos lo ya devuelto. Se resuelve como saldo a favor o reembolso, no como error.
            porAbonos = importe - reparto.Total;
            reparto = reparto with { Caja = reparto.Caja + porAbonos };
        }

        if (reparto.Total < importe)
        {
            return Resultado.Fallo<Preparada>(ErroresVentas.DevolucionMayorQueLoPagado(importe - reparto.Total));
        }

        if (reparto.SaldoFavorAplicado > 0 && favor is null)
        {
            return Resultado.Fallo<Preparada>(ErroresVentas.SaldoFavorNoDisponible());
        }

        var plazo = await Correcciones.DiasAsync(parametros, ParametrosDeCorrecciones.DevolucionDias, cancelacion);
        var dias = Correcciones.DiasTranscurridos(documento.FechaLocal, await zona.FechaLocalAsync(reloj.Ahora, cancelacion));
        var advertencias = plazo is null
            ? new List<AdvertenciaDeCalculo> { new("ven.devolucion.plazo_no_configurado", "No están configurados los días de plazo para devolver una venta, así que el plazo no se revisa. Los pone quien administra, en Parámetros.") }
            : [];
        return Resultado.Correcto(new Preparada(documento, calculadas, importe, reparto, dias, plazo, plazo is { } p2 && dias > p2, advertencias, devueltoTotal, resolucion == ResolucionDeDevolucion.SaldoFavor, porAbonos));
    }

    private static List<ExcepcionPorAutorizar> Requisitos(Preparada p)
    {
        var lista = new List<ExcepcionPorAutorizar> { new(Correcciones.AccionDevolver, p.Importe, UnidadDeValor.Importe, 0m) };
        if (p.FueraDePlazo)
        {
            lista.Add(new ExcepcionPorAutorizar(Correcciones.AccionFueraDePlazo, p.Dias - p.Plazo!.Value, UnidadDeValor.Cantidad, 0m));
        }

        return lista;
    }

    private static DesgloseDeDevolucion Desglose(RepartoDeDevolucion r) => new(r.SaldoPendiente, r.Credito, r.Caja, r.Caja, r.SaldoFavorAplicado, r.Anticipos);

    private static IReadOnlyList<ImpuestoCalculado> ImpuestosDe(Calculada c) =>
        [.. c.Linea.Impuestos.Select((x, i) => new ImpuestoCalculado(x.Clave, x.Nombre, x.Tasa, c.Montos[i]))];

    private static string NombreDeDestino(DestinoDeDevolucion destino) => destino switch
    {
        DestinoDeDevolucion.Vendible => "vendible",
        DestinoDeDevolucion.NoVendible => "noVendible",
        _ => "noReingresa",
    };

    private async Task<DateTimeOffset> FechaDelDocumentoAsync(DocumentoAbierto documento, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var creado = await sql.ListarAsync(
            "SELECT creado_en FROM ven_documento WHERE id = @d AND empresa_id = @e AND sucursal_id = @s", l => ComandosSql.Fecha(l, 0), cancelacion, ("@d", documento.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return creado[0];
    }

    private async Task<Dictionary<Guid, YaDevueltoDeLinea>> YaDevueltoAsync(Guid documentoId, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        (string, object?)[] p = [("@d", documentoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)];
        var lineas = await lector.LineasAsync(documentoId, cancelacion);
        var totales = (await sql.ListarAsync(
            "SELECT linea_id, SUM(importe), SUM(base) FROM ven_devolucion_linea WHERE documento_id = @d AND empresa_id = @e AND sucursal_id = @s GROUP BY linea_id",
            l => (Linea: l.GetGuid(0), Importe: l.GetDecimal(1), Base: l.GetDecimal(2)), cancelacion, p)).ToDictionary(x => x.Linea);
        var impuestos = (await sql.ListarAsync(
            "SELECT dl.linea_id, i.clave, SUM(i.monto) FROM ven_devolucion_linea_impuesto i JOIN ven_devolucion_linea dl ON dl.id = i.devolucion_linea_id "
            + "WHERE dl.documento_id = @d AND dl.empresa_id = @e AND dl.sucursal_id = @s GROUP BY dl.linea_id, i.clave",
            l => (Linea: l.GetGuid(0), Clave: l.GetString(1), Monto: l.GetDecimal(2)), cancelacion, p)).ToLookup(x => x.Linea);
        var resultado = new Dictionary<Guid, YaDevueltoDeLinea>();
        foreach (var linea in lineas.Where(l => totales.ContainsKey(l.Id)))
        {
            var suma = totales[linea.Id];
            var porClave = impuestos[linea.Id].ToDictionary(x => x.Clave, x => x.Monto);
            resultado[linea.Id] = new YaDevueltoDeLinea(suma.Importe, suma.Base, [.. linea.Impuestos.Select(i => porClave.GetValueOrDefault(i.Clave))]);
        }

        return resultado;
    }
}
