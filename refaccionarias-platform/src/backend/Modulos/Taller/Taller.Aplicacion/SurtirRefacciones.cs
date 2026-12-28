using System.Data.Common;
using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// Solicitar, entregar, devolver y ajustar lo requerido de las refacciones autorizadas (SPEC-TAL-003 §6.1 puntos 1, 2, 4, 5 y 6; IT-523, OC-12). Cuatro hechos distintos (regla dura 10):
/// autorizar reserva (OC-11), <b>entregar al técnico saca</b> (<c>ConsumirReservaAsync</c>, nunca <c>RegistrarSalidasAsync</c>), devolver compensa (<c>CompensarAsync</c>) y cobrar no mueve
/// nada. Una transacción por operación, en el orden del modelo común E: la orden (<c>FOR UPDATE</c>), sus líneas por número, INV y al final renglones, bitácora y eventos. Sin INV habilitado
/// (o con una refacción que no maneja existencias) es la implementación nula: sin reservas ni movimientos (<c>movimiento_id</c> nulo), sin faltante ni espera.
/// </summary>
public sealed partial class SurtirRefacciones(
    IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, ConsultarOrdenes consulta, RegistroDeTaller registro, IReloj reloj, EsperaDeRefacciones espera,
    IIntegracionOpcional<IReservas> reservas, IIntegracionOpcional<IMovimientosPorDocumento> movimientos, IIntegracionOpcional<IAlmacenes> almacenes,
    IIntegracionOpcional<IExistencias> existencias, IUsuarios usuarios, AlcanceDelTecnico alcance, IConsultaDeDocumentos documentos)
{
    private const string ColumnasDeEntrega =
        "id, orden_id, orden_linea_id, sentido, cantidad, almacen_id, tecnico_id, almacenista_id, movimiento_id, entrega_original_id, motivo, condicion, reponer, nota, creado_en";

    private static EntregaRefaccionDto LeerEntrega(DbDataReader l) => new(
        l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetString(3), l.GetDecimal(4), Utiles.GuidONulo(l, 5), l.GetGuid(6), l.GetGuid(7), Utiles.GuidONulo(l, 8), Utiles.GuidONulo(l, 9),
        l.IsDBNull(10) ? null : Refacciones.MotivoApi(l.GetString(10)), l.IsDBNull(11) ? null : Refacciones.CondicionApi(l.GetString(11)), l.GetBoolean(12), Utiles.TextoONulo(l, 13),
        ComandosSql.FechaONula(l, 14)!.Value);

    private void RequerirTransaccion()
    {
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("La operación se ejecuta dentro de la transacción de la operación.");
        }
    }

    // ---------- Solicitar ----------

    public async Task<Resultado<SolicitudSurtidoRespuesta>> SolicitarAsync(Guid ordenId, SolicitarSurtidoPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var nota = Utiles.Limpio(p.Nota);
        if (nota is { Length: > Refacciones.NotaMaxima })
        {
            return Resultado.Fallo<SolicitudSurtidoRespuesta>(ErroresTaller.DatoInvalido("nota", $"Admite hasta {Refacciones.NotaMaxima} caracteres."));
        }

        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        if (orden is null)
        {
            return Resultado.Fallo<SolicitudSurtidoRespuesta>(ErroresTaller.NoExiste("La orden"));
        }

        if (!Refacciones.AdmiteSurtir(orden.Estado))
        {
            return Resultado.Fallo<SolicitudSurtidoRespuesta>(ErroresTaller.EstadoNoAdmitido(orden.Estado));
        }

        var lineas = await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: true, ct);
        List<FilaLinea> elegidas;
        if (p.Lineas is { Count: > 0 } pedidas)
        {
            var porId = lineas.ToDictionary(l => l.Id);
            elegidas = [];
            foreach (var id in pedidas.Distinct())
            {
                if (porId.GetValueOrDefault(id) is not { } l || !Refacciones.LineaSurtible(l.Tipo, l.Estado))
                {
                    return Resultado.Fallo<SolicitudSurtidoRespuesta>(ErroresTaller.NoSurtible());
                }

                if (Pendiente(l) == 0m)
                {
                    return Resultado.Fallo<SolicitudSurtidoRespuesta>(ErroresTaller.SinPendiente());
                }

                elegidas.Add(l);
            }
        }
        else
        {
            elegidas = [.. lineas.Where(l => Refacciones.LineaSurtible(l.Tipo, l.Estado) && Pendiente(l) > 0m)];
            if (elegidas.Count == 0)
            {
                return Resultado.Fallo<SolicitudSurtidoRespuesta>(ErroresTaller.SinPendiente());
            }
        }

        // Repetirla conserva la primera hora y quien la pidió; la nota nueva sustituye a la anterior. No mueve ni reserva nada.
        var ahora = Utiles.Truncar(reloj.Ahora);
        foreach (var l in elegidas.OrderBy(l => l.Numero))
        {
            _ = await sql.EjecutarAsync(
                $"INSERT INTO tal_linea_surtido (id, empresa_id, sucursal_id, orden_id, solicitada_en, solicitada_por, solicitud_nota, {Utiles.ColumnasDeCreacion}) "
                + $"VALUES (@l, @e, @s, @o, @ahora, @u, @n, {Utiles.ValoresDeCreacion}) ON DUPLICATE KEY UPDATE solicitada_en = COALESCE(solicitada_en, @ahora), "
                + "solicitada_por = COALESCE(solicitada_por, @u), solicitud_nota = COALESCE(@n, solicitud_nota), actualizado_en = @ahora, actualizado_por = @u, version = version + 1", ct,
                Utiles.Origen(actor, ahora).Con(("@l", l.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@o", ordenId), ("@n", nota)));
        }

        var dominio = await EscrituraDePresupuesto.DominioAsync(registro, actor, orden, ct);
        dominio.Registrar("surtido_solicitado", Contexto(actor, ahora, new { lineas = elegidas.Select(l => l.Id), nota = nota is not null }, nota));
        var surtido = await espera.SurtidoAsync(ordenId, lineas, ct);
        await EscrituraDePresupuesto.CerrarAsync(sql, registro, actor, orden, dominio, ahora, ct);

        var solicitudes = await SolicitudesAsync(actor, ordenId, ct);
        var respuesta = elegidas.OrderBy(l => l.Numero).Select(l => Dto(l, surtido.GetValueOrDefault(l.Id), solicitudes.GetValueOrDefault(l.Id))).ToList();
        foreach (var l in respuesta)
        {
            await registro.EventoAsync(actor, EventosDeTaller.SurtidoActualizado, CuerpoDeSurtido(ordenId, orden.Folio, l, await VersionDeLineaAsync(actor, l.LineaId, ct)), ct);
        }

        return Resultado.Correcto(new SolicitudSurtidoRespuesta(respuesta, EstadosDeOrden.ACamelCase(dominio.Estado!), orden.Version + 1));
    }

    // ---------- Entregar ----------

    public async Task<Resultado<MovimientoDeRefaccionRespuesta>> EntregarAsync(Guid ordenId, Guid lineaId, EntregarRefaccionPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var errores = new List<DetalleError>();
        if (p.EntregaId is null || p.EntregaId == Guid.Empty)
        {
            errores.Add(new DetalleError("entregaId", "Es obligatorio: el identificador de esta entrega, generado por la terminal."));
        }

        if (!Refacciones.CantidadValida(p.Cantidad))
        {
            errores.Add(new DetalleError("cantidad", "Debe ser mayor que cero, con cuatro decimales como máximo."));
        }

        if (p.TecnicoId is null || p.TecnicoId == Guid.Empty)
        {
            errores.Add(new DetalleError("tecnicoId", "Es obligatorio: el técnico que recibe la pieza."));
        }

        if (p.Nota is { Length: > Refacciones.NotaMaxima })
        {
            errores.Add(new DetalleError("nota", $"Admite hasta {Refacciones.NotaMaxima} caracteres."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<MovimientoDeRefaccionRespuesta>(ErroresTaller.DatosInvalidos(errores));
        }

        // 1. La orden bloqueada (también serializa dos entregas de la misma línea: la segunda valida contra lo que dejó la primera).
        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        if (orden is null)
        {
            return Resultado.Fallo<MovimientoDeRefaccionRespuesta>(ErroresTaller.NoExiste("La orden"));
        }

        // 2. El mismo identificador con otra clave: 409 con el registro guardado; no se repite el efecto.
        var entregaId = p.EntregaId!.Value;
        if (await EntregaAsync(actor, entregaId, ct) is { } guardada)
        {
            return Resultado.Fallo<MovimientoDeRefaccionRespuesta>(ErroresTaller.EntregaRepetida(guardada));
        }

        if (!Refacciones.AdmiteSurtir(orden.Estado))
        {
            return Resultado.Fallo<MovimientoDeRefaccionRespuesta>(ErroresTaller.EstadoNoAdmitido(orden.Estado));
        }

        var lineas = await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: true, ct);
        if (lineas.FirstOrDefault(l => l.Id == lineaId) is not { } linea)
        {
            return Resultado.Fallo<MovimientoDeRefaccionRespuesta>(ErroresTaller.NoExiste("La línea"));
        }

        if (!Refacciones.LineaSurtible(linea.Tipo, linea.Estado))
        {
            return Resultado.Fallo<MovimientoDeRefaccionRespuesta>(ErroresTaller.NoSurtible());
        }

        if (p.AlmacenId is { } almacenPedido && almacenPedido != linea.AlmacenId)
        {
            return Resultado.Fallo<MovimientoDeRefaccionRespuesta>(ErroresTaller.OtroAlmacen());
        }

        var tecnicoId = p.TecnicoId!.Value;
        if (!await TecnicoAsignadoAsync(actor, ordenId, tecnicoId, soloVigente: true, ct))
        {
            return Resultado.Fallo<MovimientoDeRefaccionRespuesta>(ErroresTaller.NoAsignado());
        }

        var cantidad = p.Cantidad!.Value;
        if (!Refacciones.CabeEnLoAutorizado(linea.Autorizada, linea.Consumida, linea.NoRequerida, cantidad))
        {
            return Resultado.Fallo<MovimientoDeRefaccionRespuesta>(ErroresTaller.Excede(Pendiente(linea)));
        }

        // 3 y 4. INV: si lo pendiente de la reserva no cubre, se completa con el objetivo total y parcial; si aun así no alcanza, BR-INV-006 y se revierte todo (la orden no cambia).
        // La salida consume la reserva (origen de la reserva: la línea; del movimiento: la entrega, para que dos entregas parciales no choquen, BR-INV-009).
        Guid? movimientoId = null;
        decimal? costo = null;
        if (EsperaDeRefacciones.SeSurte(linea) && await reservas.ObtenerAsync(ct) is { } inv)
        {
            var origenReserva = new OrigenDocumento(EsperaDeRefacciones.OrigenDeReserva, ordenId, lineaId);
            var s = (await espera.SurtidoAsync(ordenId, [linea], ct))[lineaId];
            if (s.Reservada < cantidad)
            {
                var r = await inv.ReservarAsync(
                    origenReserva, linea.ConceptoId, linea.AlmacenId!.Value, SurtidoDeOrden.ObjetivoDeReserva(s.ConsumidoDeLaReserva, s.Pendiente), vigenteHasta: null, admiteParcial: true, ct);
                if (!r.EsCorrecto)
                {
                    return Resultado.Fallo<MovimientoDeRefaccionRespuesta>(r.Error!);
                }

                var ahoraReservada = await inv.ConsultarReservaAsync(origenReserva, ct) is { Estado: EsperaDeRefacciones.EstadoActiva } activa ? activa.Pendiente : 0m;
                if (ahoraReservada < cantidad)
                {
                    return Resultado.Fallo<MovimientoDeRefaccionRespuesta>(ErroresTaller.SinExistenciaParaEntregar(ahoraReservada));
                }
            }

            var mov = await inv.ConsumirReservaAsync(origenReserva, new OrigenDocumento(Refacciones.OrigenDeMovimiento, ordenId, entregaId), Refacciones.TipoSalida, cantidad, ct);
            if (!mov.EsCorrecto)
            {
                return Resultado.Fallo<MovimientoDeRefaccionRespuesta>(mov.Error!);
            }

            movimientoId = mov.Valor.MovimientoId;
            costo = mov.Valor.CostoUnitario;
        }

        // 5. La entrega (solo inserción) y lo consumido. El UPDATE lleva su propia barrera BR-TAL-008, aunque la validación previa falle.
        var ahora = Utiles.Truncar(reloj.Ahora);
        var nota = Utiles.Limpio(p.Nota);
        await InsertarAsync(actor, ahora, entregaId, ordenId, lineaId, Refacciones.Entrega, cantidad, linea.AlmacenId, tecnicoId, movimientoId, costo, null, null, null, false, nota, ct);
        var cambiadas = await sql.EjecutarAsync(
            $"UPDATE tal_orden_linea SET cantidad_consumida = cantidad_consumida + @q, {Utiles.AsignacionDeCambio} "
            + "WHERE id = @l AND orden_id = @o AND estado = 'autorizada' AND cantidad_consumida + cantidad_no_requerida + @q <= cantidad_autorizada AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(("@q", cantidad), ("@l", lineaId), ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        if (cambiadas == 0)
        {
            return Resultado.Fallo<MovimientoDeRefaccionRespuesta>(ErroresTaller.Excede(Pendiente(linea)));
        }

        // 6. RevisarEspera (una entrega no cambia el faltante, pero se llama igual), renglones, bitácora y eventos.
        var detalle = new { entregaId, lineaId, cantidad, tecnicoId, movimientoId };
        return Resultado.Correcto(await CerrarAsync(
            actor, orden, lineaId, entregaId, movimientoId, ahora, "refaccion_entregada", detalle, nota, EventosDeTaller.RefaccionEntregada, "entregar", ct));
    }

    // ---------- Devolver ----------

    public async Task<Resultado<MovimientoDeRefaccionRespuesta>> DevolverAsync(Guid ordenId, Guid lineaId, DevolverRefaccionPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var errores = new List<DetalleError>();
        if (p.DevolucionId is null || p.DevolucionId == Guid.Empty)
        {
            errores.Add(new DetalleError("devolucionId", "Es obligatorio: el identificador de esta devolución, generado por la terminal."));
        }

        if (p.EntregaOriginalId is null || p.EntregaOriginalId == Guid.Empty)
        {
            errores.Add(new DetalleError("entregaOriginalId", "Es obligatoria: la entrega de la que regresa la pieza."));
        }

        if (!Refacciones.CantidadValida(p.Cantidad))
        {
            errores.Add(new DetalleError("cantidad", "Debe ser mayor que cero, con cuatro decimales como máximo."));
        }

        if (p.TecnicoId is null || p.TecnicoId == Guid.Empty)
        {
            errores.Add(new DetalleError("tecnicoId", "Es obligatorio: el técnico que regresa la pieza."));
        }

        errores.AddRange(Refacciones.ValidarDevolucion(p.Motivo, p.Condicion, p.Reponer, p.Nota, p.AlmacenDestinoId));
        if (errores.Count > 0)
        {
            return Resultado.Fallo<MovimientoDeRefaccionRespuesta>(ErroresTaller.DatosInvalidos(errores));
        }

        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        if (orden is null)
        {
            return Resultado.Fallo<MovimientoDeRefaccionRespuesta>(ErroresTaller.NoExiste("La orden"));
        }

        var devolucionId = p.DevolucionId!.Value;
        if (await EntregaAsync(actor, devolucionId, ct) is { } guardada)
        {
            return Resultado.Fallo<MovimientoDeRefaccionRespuesta>(ErroresTaller.EntregaRepetida(guardada));
        }

        var reponer = p.Reponer!.Value;
        if (!Refacciones.AdmiteDevolver(orden.Estado, reponer))
        {
            return Resultado.Fallo<MovimientoDeRefaccionRespuesta>(ErroresTaller.EstadoNoAdmitido(orden.Estado));
        }

        var lineas = await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: true, ct);
        if (lineas.FirstOrDefault(l => l.Id == lineaId) is not { } linea)
        {
            return Resultado.Fallo<MovimientoDeRefaccionRespuesta>(ErroresTaller.NoExiste("La línea"));
        }

        if (!Refacciones.LineaSurtible(linea.Tipo, linea.Estado, paraDevolverEnCalidad: orden.Estado == EstadosDeOrden.EnControlCalidad))
        {
            return Resultado.Fallo<MovimientoDeRefaccionRespuesta>(ErroresTaller.NoSurtible());
        }

        var tecnicoId = p.TecnicoId!.Value;
        if (!await TecnicoAsignadoAsync(actor, ordenId, tecnicoId, soloVigente: false, ct))
        {
            return Resultado.Fallo<MovimientoDeRefaccionRespuesta>(ErroresTaller.NoAsignado());
        }

        // 1. Lo que queda de la entrega original (BR-TAL-009): de esta línea y que sea una entrega, no una devolución.
        var original = await EntregaAsync(actor, p.EntregaOriginalId!.Value, ct);
        if (original is null || original.LineaId != lineaId || original.Sentido != Refacciones.Entrega)
        {
            return Resultado.Fallo<MovimientoDeRefaccionRespuesta>(ErroresTaller.EntregaOriginalInvalida());
        }

        var yaDevuelta = (decimal)(await sql.EscalarAsync(
            "SELECT COALESCE(SUM(cantidad), 0) FROM tal_entrega_refaccion WHERE entrega_original_id = @o AND empresa_id = @e AND sucursal_id = @s", ct,
            ("@o", original.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)) ?? 0m);
        var devolvible = Refacciones.Devolvible(original.Cantidad, yaDevuelta);
        var cantidad = p.Cantidad!.Value;
        if (cantidad > devolvible)
        {
            return Resultado.Fallo<MovimientoDeRefaccionRespuesta>(ErroresTaller.DevolucionMayor(devolvible));
        }

        // Con la orden abierta, lo clasificado para cancelar ya no regresa por aquí: entra después, como reingreso (§6.1 punto 5; OC-16).
        var clasificada = (decimal)(await sql.EscalarAsync(
            "SELECT COALESCE(SUM(cantidad), 0) FROM tal_consumo_no_cobrado WHERE orden_linea_id = @l AND empresa_id = @e AND sucursal_id = @s", ct,
            ("@l", lineaId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)) ?? 0m);
        if (!Cancelacion.DevolucionRespetaLoClasificado(linea.Consumida, clasificada, cantidad))
        {
            return Resultado.Fallo<MovimientoDeRefaccionRespuesta>(ErroresTaller.DevolucionDeLoClasificado(clasificada));
        }

        // 2. INV: la entrada compensa la salida original, al costo con que salió.
        var compensada = await CompensarAsync(ordenId, devolucionId, original, p.Condicion!, p.AlmacenDestinoId, cantidad, ct);
        if (!compensada.EsCorrecto)
        {
            return Resultado.Fallo<MovimientoDeRefaccionRespuesta>(compensada.Error!);
        }

        var condicion = Refacciones.Condiciones[p.Condicion!];
        var (movimientoId, almacenFinal) = compensada.Valor;

        // 3. La devolución y, en un solo UPDATE, lo consumido baja y, sin reposición, lo no requerido sube lo mismo (lo pendiente no cambia).
        var ahora = Utiles.Truncar(reloj.Ahora);
        var nota = Utiles.Limpio(p.Nota);
        await InsertarAsync(
            actor, ahora, devolucionId, ordenId, lineaId, Refacciones.Devolucion, cantidad, almacenFinal, tecnicoId, movimientoId, null, original.Id, Refacciones.Motivos[p.Motivo!], condicion,
            reponer, nota, ct);
        var cambiadas = await sql.EjecutarAsync(
            $"UPDATE tal_orden_linea SET cantidad_consumida = cantidad_consumida - @q, cantidad_no_requerida = cantidad_no_requerida + @nr, {Utiles.AsignacionDeCambio} "
            + "WHERE id = @l AND orden_id = @o AND cantidad_consumida >= @q AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(("@q", cantidad), ("@nr", reponer ? 0m : cantidad), ("@l", lineaId), ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        if (cambiadas == 0)
        {
            return Resultado.Fallo<MovimientoDeRefaccionRespuesta>(ErroresTaller.DevolucionMayor(Math.Min(devolvible, linea.Consumida)));
        }

        // 4. Con reposición vuelve a quedar pendiente: se reserva lo que haya con el objetivo nuevo; lo que no, queda como faltante.
        if (reponer)
        {
            var error = await ReservarDeNuevoAsync(actor, ordenId, lineaId, ct);
            if (error is not null)
            {
                return Resultado.Fallo<MovimientoDeRefaccionRespuesta>(error);
            }
        }

        var detalle = new { devolucionId, entregaOriginalId = original.Id, lineaId, cantidad, motivo = p.Motivo, condicion = p.Condicion, reponer, tecnicoId, movimientoId };
        return Resultado.Correcto(await CerrarAsync(
            actor, orden, lineaId, devolucionId, movimientoId, ahora, "refaccion_devuelta", detalle, nota, EventosDeTaller.RefaccionDevuelta, "devolver", ct));
    }

    // ---------- Ajustar lo requerido ----------

    public async Task<Resultado<AjusteRequeridoRespuesta>> AjustarAsync(Guid ordenId, Guid lineaId, AjustarRequeridoPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var motivo = Utiles.Limpio(p.Motivo);
        var errores = new List<DetalleError>();
        if (p.CantidadNoRequerida is not { } valor || valor < 0m || valor != decimal.Round(valor, 4))
        {
            errores.Add(new DetalleError("cantidadNoRequerida", "Es obligatoria: cero o más, con cuatro decimales como máximo."));
        }

        if (motivo is null || motivo.Length > Refacciones.MotivoMaximo)
        {
            errores.Add(new DetalleError("motivo", $"Es obligatorio, hasta {Refacciones.MotivoMaximo} caracteres."));
        }

        if (p.Version is null)
        {
            errores.Add(new DetalleError("version", "Es obligatoria: la de la orden que se consultó."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<AjusteRequeridoRespuesta>(ErroresTaller.DatosInvalidos(errores));
        }

        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        if (orden is null)
        {
            return Resultado.Fallo<AjusteRequeridoRespuesta>(ErroresTaller.NoExiste("La orden"));
        }

        if (p.Version != orden.Version)
        {
            return Resultado.Fallo<AjusteRequeridoRespuesta>(ErroresTaller.VersionObsoleta("La orden"));
        }

        if (!Refacciones.AdmiteSurtir(orden.Estado))
        {
            return Resultado.Fallo<AjusteRequeridoRespuesta>(ErroresTaller.EstadoNoAdmitido(orden.Estado));
        }

        var lineas = await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: true, ct);
        if (lineas.FirstOrDefault(l => l.Id == lineaId) is not { } linea)
        {
            return Resultado.Fallo<AjusteRequeridoRespuesta>(ErroresTaller.NoExiste("La línea"));
        }

        if (!Refacciones.LineaSurtible(linea.Tipo, linea.Estado))
        {
            return Resultado.Fallo<AjusteRequeridoRespuesta>(ErroresTaller.NoSurtible());
        }

        var noRequerida = p.CantidadNoRequerida!.Value;
        var maximo = Refacciones.NoRequeridaMaxima(linea.Autorizada, linea.Consumida);
        if (noRequerida > maximo)
        {
            return Resultado.Fallo<AjusteRequeridoRespuesta>(ErroresTaller.NoRequeridaMayor(maximo));
        }

        // Mientras la sustituta siga viva (autorizada o realizada), el ajuste no baja de lo que ella reemplaza; si se rechazó o se canceló, sí (SPEC-TAL-003 §6.1 punto 4; IT-528, OC-14).
        var reemplazado = Sustituciones.MinimoNoRequerido(await sql.ListarAsync(
            "SELECT s.cantidad FROM tal_sustitucion s JOIN tal_orden_linea n ON n.id = s.linea_nueva_id WHERE s.linea_original_id = @l AND n.estado IN ('autorizada', 'realizada') "
            + "AND s.empresa_id = @e AND s.sucursal_id = @s AND n.empresa_id = @e AND n.sucursal_id = @s", r => r.GetDecimal(0), ct,
            ("@l", lineaId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        if (noRequerida < reemplazado)
        {
            return Resultado.Fallo<AjusteRequeridoRespuesta>(ErroresTaller.NoRequeridaMenorQueSustituida(reemplazado));
        }

        // Valor absoluto. Con todo no requerido y nada consumido, la línea pasa a cancelada con ese motivo (modelo común C) y su reserva se libera.
        var ahora = Utiles.Truncar(reloj.Ahora);
        var cancela = Refacciones.SeCancelaAlAjustar(linea.Autorizada, linea.Consumida, noRequerida);
        var cambiadas = await sql.EjecutarAsync(
            $"UPDATE tal_orden_linea SET cantidad_no_requerida = @nr, no_requerida_motivo = @m, estado = @estado, motivo_cancelacion = @mc, {Utiles.AsignacionDeCambio} "
            + "WHERE id = @l AND orden_id = @o AND estado = 'autorizada' AND cantidad_consumida + @nr <= cantidad_autorizada AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(
                ("@nr", noRequerida), ("@m", motivo), ("@estado", cancela ? LineasDeOrden.Cancelada : AutorizacionesDelCliente.Autorizada), ("@mc", cancela ? motivo : null), ("@l", lineaId), ("@o", ordenId),
                ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        if (cambiadas == 0)
        {
            return Resultado.Fallo<AjusteRequeridoRespuesta>(ErroresTaller.NoRequeridaMayor(maximo));
        }

        // Subirlo libera lo sobrante; bajarlo vuelve a reservar. Con pendiente cero se libera; con pendiente, el objetivo nuevo (consumido de la reserva + pendiente).
        if (EsperaDeRefacciones.SeSurte(linea) && await reservas.ObtenerAsync(ct) is { } inv)
        {
            if (SurtidoDeOrden.Pendiente(linea.Autorizada, linea.Consumida, noRequerida) == 0m)
            {
                var liberada = await inv.LiberarReservaAsync(EsperaDeRefacciones.OrigenDeReserva, ordenId, lineaId, motivo!, ct);
                if (!liberada.EsCorrecto)
                {
                    return Resultado.Fallo<AjusteRequeridoRespuesta>(liberada.Error!);
                }
            }
            else
            {
                var error = await ReservarDeNuevoAsync(actor, ordenId, lineaId, ct);
                if (error is not null)
                {
                    return Resultado.Fallo<AjusteRequeridoRespuesta>(error);
                }
            }
        }

        var dominio = await EscrituraDePresupuesto.DominioAsync(registro, actor, orden, ct);
        dominio.Registrar("requerido_ajustado", Contexto(actor, ahora, new { lineaId, anterior = linea.NoRequerida, nueva = noRequerida, cancelada = cancela }, motivo));
        var surtido = await espera.RevisarAsync(actor, ordenId, dominio, ahora, ct);
        await EscrituraDePresupuesto.CerrarAsync(sql, registro, actor, orden, dominio, ahora, ct);

        var final = (await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: false, ct)).Single(l => l.Id == lineaId);
        var solicitud = (await SolicitudesAsync(actor, ordenId, ct)).GetValueOrDefault(lineaId);
        var dto = Dto(final, surtido.GetValueOrDefault(lineaId), solicitud);
        await registro.EventoAsync(actor, EventosDeTaller.SurtidoActualizado, CuerpoDeSurtido(ordenId, orden.Folio, dto, await VersionDeLineaAsync(actor, lineaId, ct)), ct);
        await OrdenActualizadaAsync(actor, orden, dominio, ct);
        return Resultado.Correcto(new AjusteRequeridoRespuesta(dto, EstadosDeOrden.ACamelCase(dominio.Estado!), orden.Version + 1));
    }

    // ---------- Consultas ----------

    /// <summary>Entregas y devoluciones de una línea, en orden de registro; sin costo. Nulo si la orden (con el alcance del técnico) o la línea no existen.</summary>
    public async Task<IReadOnlyList<EntregaRefaccionDto>?> ListarEntregasAsync(Guid ordenId, Guid lineaId, CancellationToken ct)
    {
        var actor = Actor.De(contexto.SesionRequerida);
        if (await consulta.CargarAsync(ordenId, bloquear: false, ct) is null
            || await sql.ContarAsync("SELECT COUNT(*) FROM tal_orden_linea WHERE id = @l AND orden_id = @o AND empresa_id = @e AND sucursal_id = @s", ct,
                ("@l", lineaId), ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)) == 0)
        {
            return null;
        }

        return await sql.ListarAsync(
            $"SELECT {ColumnasDeEntrega} FROM tal_entrega_refaccion WHERE orden_linea_id = @l AND orden_id = @o AND empresa_id = @e AND sucursal_id = @s ORDER BY creado_en, id", LeerEntrega, ct,
            ("@l", lineaId), ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
    }

    /// <summary>
    /// Las líneas de la orden sin importes, incluidas las ya surtidas completas, por número (§6.1 punto 4; IT-557). Nulo si la orden (empresa, sucursal y alcance del técnico) no existe.
    /// </summary>
    public async Task<IReadOnlyList<LineaSinImportesDto>?> ListarLineasAsync(Guid ordenId, CancellationToken ct)
    {
        var actor = Actor.De(contexto.SesionRequerida);
        if (await consulta.CargarAsync(ordenId, bloquear: false, ct) is null)
        {
            return null;
        }

        var lineas = await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: false, ct);
        var surtido = await espera.SurtidoAsync(ordenId, lineas, ct);
        var movido = (await sql.ListarAsync(
            "SELECT orden_linea_id, sentido, SUM(cantidad) FROM tal_entrega_refaccion WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s GROUP BY orden_linea_id, sentido",
            l => (Linea: l.GetGuid(0), Sentido: l.GetString(1), Cantidad: l.GetDecimal(2)), ct,
            ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId))).ToDictionary(f => (f.Linea, f.Sentido), f => f.Cantidad);
        var sustitutas = lineas.Where(l => l.SustituyeAId is not null).ToLookup(l => l.SustituyeAId!.Value, l => l.Id);
        return [.. lineas.Select(l => new LineaSinImportesDto(
            l.Id, l.Numero, ArmadoDePresupuesto.TipoApi(l.Tipo), l.Codigo, l.Descripcion, l.UnidadNombre, l.AlmacenId, l.Estado, l.Cantidad, l.Autorizada,
            surtido.GetValueOrDefault(l.Id)?.Reservada ?? 0m, surtido.GetValueOrDefault(l.Id)?.PorSurtir ?? 0m, movido.GetValueOrDefault((l.Id, Refacciones.Entrega)), l.Consumida,
            movido.GetValueOrDefault((l.Id, Refacciones.Devolucion)), l.NoRequerida, l.Cobrada, l.SustituyeAId, [.. sustitutas[l.Id]]))];
    }

    private sealed record FilaPendiente(
        Guid OrdenId, string Folio, string Estado, string UnidadIdentificador, string UnidadDescripcion, Guid LineaId, Guid ConceptoId, string Codigo, string Descripcion, string UnidadNombre,
        Guid? AlmacenId, bool ManejaExistencias, decimal Autorizada, decimal Consumida, decimal NoRequerida, DateTimeOffset? SolicitadaEn, Guid? SolicitadaPor, string? Nota, Guid? TecnicoId,
        Guid? TecnicoUsuarioId);

    /// <summary>
    /// «Pendientes de surtir» (§6.1 punto 4): una fila por línea de refacción autorizada con <c>pendiente &gt; 0</c> de órdenes en los tres estados de entrega. Primero lo solicitado, por hora de
    /// solicitud; luego lo demás, por la fecha de la autorización vigente de su versión, y al final el identificador. Las reservas de la página en una sola llamada (K2) y el disponible por almacén.
    /// </summary>
    public async Task<PaginaDeDatos<SurtidoPendienteDto>> PendientesAsync(string? q, Guid? ordenId, bool? solicitadas, Guid? almacenId, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        var actor = Actor.De(contexto.SesionRequerida);
        var donde = "WHERE l.empresa_id = @e AND l.sucursal_id = @s AND o.empresa_id = @e AND o.sucursal_id = @s AND l.tipo = 'refaccion' AND l.estado = 'autorizada' "
            + "AND l.cantidad_autorizada - l.cantidad_consumida - l.cantidad_no_requerida > 0 AND o.estado IN ('autorizada', 'en_proceso', 'en_espera_refaccion')";
        var p = new List<(string, object?)> { ("@e", actor.EmpresaId), ("@s", actor.SucursalId) };
        if (ordenId is { } o)
        {
            donde += " AND o.id = @o";
            p.Add(("@o", o));
        }

        if (almacenId is { } a)
        {
            donde += " AND l.almacen_id = @a";
            p.Add(("@a", a));
        }

        if (solicitadas is { } sol)
        {
            donde += sol ? " AND s.solicitada_en IS NOT NULL" : " AND s.solicitada_en IS NULL";
        }

        if (Utiles.Limpio(q) is { } texto)
        {
            donde += " AND (o.folio LIKE @q OR l.codigo LIKE @q OR l.descripcion LIKE @q)";
            p.Add(("@q", $"%{Utiles.EscaparLike(texto)}%"));
        }

        if (await alcance.RestriccionAsync("o.id", ct) is { } restriccion)
        {
            donde += $" AND {restriccion.Condicion}";
            p.AddRange(restriccion.Parametros);
        }

        const string Desde = "FROM tal_orden_linea l JOIN tal_orden o ON o.id = l.orden_id LEFT JOIN tal_linea_surtido s ON s.id = l.id";
        var total = (int)await sql.ContarAsync($"SELECT COUNT(*) {Desde} {donde}", ct, [.. p]);
        var filas = await sql.ListarAsync(
            "SELECT o.id, o.folio, o.estado, o.unidad_identificador, o.unidad_descripcion, l.id, l.concepto_id, l.codigo, l.descripcion, l.unidad_nombre, l.almacen_id, l.maneja_existencias, "
            + "l.cantidad_autorizada, l.cantidad_consumida, l.cantidad_no_requerida, s.solicitada_en, s.solicitada_por, s.solicitud_nota, r.tecnico_id, t.usuario_id, "
            + "(SELECT MIN(au.autorizada_en) FROM tal_autorizacion au WHERE au.presupuesto_id = l.presupuesto_id AND au.empresa_id = @e "
            + "AND NOT EXISTS (SELECT 1 FROM tal_autorizacion c WHERE c.corrige_id = au.id)) AS autorizada_en "
            + $"{Desde} LEFT JOIN tal_asignacion r ON r.orden_id = o.id AND r.papel = 'responsable' AND r.hasta IS NULL LEFT JOIN tal_tecnico t ON t.id = r.tecnico_id "
            + $"{donde} ORDER BY s.solicitada_en IS NULL, s.solicitada_en, autorizada_en, l.id LIMIT @tomar OFFSET @saltar",
            l => new FilaPendiente(
                l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetString(3), l.GetString(4), l.GetGuid(5), l.GetGuid(6), l.GetString(7), l.GetString(8), l.GetString(9), Utiles.GuidONulo(l, 10),
                l.GetBoolean(11), l.GetDecimal(12), l.GetDecimal(13), l.GetDecimal(14), ComandosSql.FechaONula(l, 15), Utiles.GuidONulo(l, 16), Utiles.TextoONulo(l, 17), Utiles.GuidONulo(l, 18),
                Utiles.GuidONulo(l, 19)),
            ct, [.. p, ("@tomar", pagina.Tamano), ("@saltar", pagina.Saltar)]);

        var inv = await reservas.ObtenerAsync(ct);
        var reservasDeLaPagina = inv is null || filas.Count == 0
            ? new Dictionary<Guid, ReservaConsultada>()
            : await inv.ConsultarDeDocumentosAsync(EsperaDeRefacciones.OrigenDeReserva, [.. filas.Select(f => f.OrdenId).Distinct()], ct);
        var disponibles = new Dictionary<(Guid Almacen, Guid Concepto), decimal>();
        if (await existencias.ObtenerAsync(ct) is { } exi)
        {
            foreach (var grupo in filas.Where(f => f.ManejaExistencias && f.AlmacenId is not null).GroupBy(f => f.AlmacenId!.Value))
            {
                var r = await exi.ConsultarVariosAsync(grupo.Key, [.. grupo.Select(f => f.ConceptoId).Distinct()], ct);
                if (r.EsCorrecto)
                {
                    foreach (var x in r.Valor)
                    {
                        disponibles[(x.AlmacenId, x.ConceptoId)] = x.Disponible;
                    }
                }
            }
        }

        var nombres = await usuarios.ObtenerAsync(filas.Where(f => f.TecnicoUsuarioId is not null).Select(f => f.TecnicoUsuarioId!.Value).Distinct(), ct);
        var datos = filas.Select(f =>
        {
            var pendiente = SurtidoDeOrden.Pendiente(f.Autorizada, f.Consumida, f.NoRequerida);
            var surte = inv is not null && f.ManejaExistencias && f.AlmacenId is not null;
            var reservada = surte && reservasDeLaPagina.GetValueOrDefault(f.LineaId) is { Estado: EsperaDeRefacciones.EstadoActiva } res ? res.Pendiente : 0m;
            decimal? disponible = surte && disponibles.TryGetValue((f.AlmacenId!.Value, f.ConceptoId), out var d) ? d : null;
            var tecnico = f.TecnicoId is { } tid ? new TecnicoDeSurtido(tid, f.TecnicoUsuarioId is { } u && nombres.TryGetValue(u, out var n) ? n.Nombre : string.Empty) : null;
            return new SurtidoPendienteDto(
                f.OrdenId, f.Folio, EstadosDeOrden.ACamelCase(f.Estado), new UnidadDeSurtido(f.UnidadIdentificador, f.UnidadDescripcion), tecnico, f.LineaId, f.ConceptoId, f.Codigo, f.Descripcion,
                f.UnidadNombre, f.AlmacenId, f.Autorizada, f.Consumida, f.NoRequerida, pendiente, reservada, surte ? SurtidoDeOrden.Faltante(pendiente, reservada) : 0m, disponible, f.SolicitadaEn,
                f.SolicitadaPor, f.Nota);
        }).ToList();
        return new PaginaDeDatos<SurtidoPendienteDto>(datos, pagina.Pagina, pagina.Tamano, total);
    }

    // ---------- Comunes ----------

    private static decimal Pendiente(FilaLinea l) => SurtidoDeOrden.Pendiente(l.Autorizada, l.Consumida, l.NoRequerida);

    private static ContextoDeCambio Contexto(Actor actor, DateTimeOffset ahora, object detalle, string? nota = null) =>
        new(actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime, nota, JsonSerializer.Serialize(detalle));

    private static SurtidoLineaDto Dto(FilaLinea l, SurtidoDeLinea? s, (DateTimeOffset? En, Guid? Por, string? Nota) solicitud = default) => new(
        l.Id, l.Estado, l.Autorizada, l.Consumida, l.NoRequerida, SurtidoDeOrden.Pendiente(l.Autorizada, l.Consumida, l.NoRequerida), s?.Reservada ?? 0m, s?.PorSurtir ?? 0m, solicitud.En,
        solicitud.Por, solicitud.Nota);

    private static object CuerpoDeSurtido(Guid ordenId, string folio, SurtidoLineaDto l, int versionDeLinea) => new
    {
        ordenId,
        folio,
        surtido = l.SolicitadaEn is null ? null : new { id = l.LineaId, ordenId, solicitadaEn = l.SolicitadaEn, solicitadaPor = l.SolicitadaPor, solicitudNota = l.Nota },
        linea = new { id = l.LineaId, estado = l.Estado, autorizada = l.Autorizada, consumida = l.Consumida, noRequerida = l.NoRequerida, pendiente = l.Pendiente, version = versionDeLinea },
    };

    private async Task<int> VersionDeLineaAsync(Actor actor, Guid lineaId, CancellationToken ct) =>
        (int)await sql.ContarAsync("SELECT version FROM tal_orden_linea WHERE id = @l AND empresa_id = @e AND sucursal_id = @s", ct, ("@l", lineaId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));

    private async Task<Dictionary<Guid, (DateTimeOffset? En, Guid? Por, string? Nota)>> SolicitudesAsync(Actor actor, Guid ordenId, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            "SELECT id, solicitada_en, solicitada_por, solicitud_nota FROM tal_linea_surtido WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s",
            l => (Id: l.GetGuid(0), En: ComandosSql.FechaONula(l, 1), Por: Utiles.GuidONulo(l, 2), Nota: Utiles.TextoONulo(l, 3)), ct,
            ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        return filas.ToDictionary(f => f.Id, f => (f.En, f.Por, f.Nota));
    }

    private Task<EntregaRefaccionDto?> EntregaAsync(Actor actor, Guid id, CancellationToken ct) => sql.PrimeroAsync(
        $"SELECT {ColumnasDeEntrega} FROM tal_entrega_refaccion WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", LeerEntrega, ct,
        ("@i", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));

    /// <summary>El técnico (activo) tiene una asignación en la orden: vigente para recibir una pieza; vigente o pasada para regresarla.</summary>
    private async Task<bool> TecnicoAsignadoAsync(Actor actor, Guid ordenId, Guid tecnicoId, bool soloVigente, CancellationToken ct) =>
        await sql.ContarAsync(
            "SELECT COUNT(*) FROM tal_asignacion a JOIN tal_tecnico t ON t.id = a.tecnico_id WHERE a.orden_id = @o AND a.tecnico_id = @t AND t.activo = 1 "
            + $"AND a.empresa_id = @e AND a.sucursal_id = @s AND t.empresa_id = @e AND t.sucursal_id = @s{(soloVigente ? " AND a.hasta IS NULL" : string.Empty)}", ct,
            ("@o", ordenId), ("@t", tecnicoId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)) > 0;

    private async Task InsertarAsync(
        Actor actor, DateTimeOffset ahora, Guid id, Guid ordenId, Guid lineaId, string sentido, decimal cantidad, Guid? almacenId, Guid tecnicoId, Guid? movimientoId, decimal? costo,
        Guid? originalId, string? motivo, string? condicion, bool reponer, string? nota, CancellationToken ct)
    {
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO tal_entrega_refaccion (id, empresa_id, sucursal_id, orden_id, orden_linea_id, sentido, cantidad, almacen_id, tecnico_id, almacenista_id, movimiento_id, costo_unitario, "
                + $"entrega_original_id, motivo, condicion, reponer, nota, {Utiles.ColumnasDeCreacion}) "
                + $"VALUES (@id, @e, @s, @o, @l, @sen, @q, @a, @t, @u, @m, @c, @orig, @mot, @con, @rep, @n, {Utiles.ValoresDeCreacion})", ct,
                Utiles.Origen(actor, ahora).Con(
                    ("@id", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@o", ordenId), ("@l", lineaId), ("@sen", sentido), ("@q", cantidad), ("@a", almacenId), ("@t", tecnicoId),
                    ("@m", movimientoId), ("@c", costo), ("@orig", originalId), ("@mot", motivo), ("@con", condicion), ("@rep", reponer), ("@n", nota)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            throw new OperacionGanadaPorOtraException("Otra petición registró este movimiento de refacción.", ex);
        }
    }

    /// <summary>
    /// La entrada que compensa la salida original (<c>CompensarAsync</c>, al costo con que salió; BR-INV-001). Vendible: al almacén del que salió; no vendible: al indicado (activo y no vendible)
    /// o al único no vendible. Sin INV o sin movimiento original, nada: el movimiento queda nulo. Común a devolver y reingresar.
    /// </summary>
    private async Task<Resultado<(Guid? MovimientoId, Guid? AlmacenId)>> CompensarAsync(
        Guid ordenId, Guid registroId, EntregaRefaccionDto original, string condicionApi, Guid? almacenDestinoId, decimal cantidad, CancellationToken ct)
    {
        var condicion = Refacciones.Condiciones[condicionApi];
        Guid? almacenFinal = condicion == Refacciones.Vendible ? original.AlmacenId : almacenDestinoId;
        if (original.MovimientoId is not { } salida || await movimientos.ObtenerAsync(ct) is not { } inv)
        {
            return Resultado.Correcto<(Guid?, Guid?)>((null, almacenFinal));
        }

        Guid? destino = null;
        if (condicion == Refacciones.NoVendible)
        {
            var alm = await almacenes.ObtenerAsync(ct);
            if (almacenDestinoId is { } pedido)
            {
                if (alm is null || await alm.ObtenerAsync(pedido, ct) is not { Activo: true, Vendible: false })
                {
                    return Resultado.Fallo<(Guid?, Guid?)>(ErroresTaller.DestinoNoValido());
                }

                destino = pedido;
            }
            else
            {
                destino = alm is null ? null : await alm.UnicoNoVendibleAsync(ct);
                if (destino is null)
                {
                    return Resultado.Fallo<(Guid?, Guid?)>(ErroresTaller.SinAlmacenNoVendible());
                }
            }
        }

        var entrada = await inv.CompensarAsync(salida, new OrigenDocumento(Refacciones.OrigenDeMovimiento, ordenId, registroId), Refacciones.TipoEntrada, cantidad, ct, destino);
        return entrada.EsCorrecto ? Resultado.Correcto<(Guid?, Guid?)>((entrada.Valor.MovimientoId, destino ?? original.AlmacenId)) : Resultado.Fallo<(Guid?, Guid?)>(entrada.Error!);
    }

    /// <summary>Reserva otra vez la línea con el objetivo total (lo consumido de su reserva + lo pendiente), admitiendo parcial. Sin INV o si la línea no se surte, nada.</summary>
    private async Task<ErrorRegla?> ReservarDeNuevoAsync(Actor actor, Guid ordenId, Guid lineaId, CancellationToken ct)
    {
        var linea = (await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: false, ct)).Single(l => l.Id == lineaId);
        if (!EsperaDeRefacciones.SeSurte(linea) || await reservas.ObtenerAsync(ct) is not { } inv)
        {
            return null;
        }

        var s = (await espera.SurtidoAsync(ordenId, [linea], ct))[lineaId];
        var r = await inv.ReservarAsync(
            new OrigenDocumento(EsperaDeRefacciones.OrigenDeReserva, ordenId, lineaId), linea.ConceptoId, linea.AlmacenId!.Value, SurtidoDeOrden.ObjetivoDeReserva(s.ConsumidoDeLaReserva, s.Pendiente),
            vigenteHasta: null, admiteParcial: true, ct);
        return r.EsCorrecto ? null : r.Error;
    }

    /// <summary>Cierre común de entregar y devolver: renglón, RevisarEspera, versión de la orden, bitácora general y eventos (la fila sin costo y la línea con sus cantidades).</summary>
    private async Task<MovimientoDeRefaccionRespuesta> CerrarAsync(
        Actor actor, FilaDeOrden orden, Guid lineaId, Guid registroId, Guid? movimientoId, DateTimeOffset ahora, string accion, object detalle, string? nota, string evento, string accionDeBitacora,
        CancellationToken ct)
    {
        var dominio = await EscrituraDePresupuesto.DominioAsync(registro, actor, orden, ct);
        dominio.Registrar(accion, Contexto(actor, ahora, detalle, nota));
        var surtido = await espera.RevisarAsync(actor, orden.Id, dominio, ahora, ct);
        await EscrituraDePresupuesto.CerrarAsync(sql, registro, actor, orden, dominio, ahora, ct);

        var linea = (await EscrituraDePresupuesto.LineasAsync(sql, actor, orden.Id, bloquear: false, ct)).Single(l => l.Id == lineaId);
        var fila = (await EntregaAsync(actor, registroId, ct))!;
        var s = surtido.GetValueOrDefault(lineaId);
        var pendiente = SurtidoDeOrden.Pendiente(linea.Autorizada, linea.Consumida, linea.NoRequerida);
        await registro.BitacoraAsync(
            "tal_entrega_refaccion", registroId, accionDeBitacora, null,
            new Dictionary<string, object?>
            {
                ["ordenId"] = orden.Id,
                ["lineaId"] = lineaId,
                ["sentido"] = fila.Sentido,
                ["cantidad"] = fila.Cantidad,
                ["tecnicoId"] = fila.TecnicoId,
                ["almacenId"] = fila.AlmacenId,
                ["movimientoId"] = movimientoId,
                ["entregaOriginalId"] = fila.EntregaOriginalId,
                ["motivo"] = fila.Motivo,
                ["condicion"] = fila.Condicion,
                ["reponer"] = fila.Reponer,
                ["dispositivoId"] = actor.DispositivoId,
            }, ct);
        await registro.EventoAsync(actor, evento, new
        {
            entrega = fila,
            folio = orden.Folio,
            linea = new { id = lineaId, autorizada = linea.Autorizada, consumida = linea.Consumida, noRequerida = linea.NoRequerida, estado = linea.Estado, version = await VersionDeLineaAsync(actor, lineaId, ct) },
            version = orden.Version + 1,
        }, ct);
        await OrdenActualizadaAsync(actor, orden, dominio, ct);
        return new MovimientoDeRefaccionRespuesta(
            registroId, movimientoId, linea.Autorizada, linea.Consumida, linea.NoRequerida, pendiente, s?.Reservada ?? 0m, s?.PorSurtir ?? 0m, EstadosDeOrden.ACamelCase(dominio.Estado!),
            orden.Version + 1);
    }

    /// <summary>Un cambio de estado sin evento propio (filas 8, 10 y 11) sale como <c>tal.orden.actualizada</c>, una vez y con el estado final (SPEC-TAL-003 §6.1 punto 9).</summary>
    private async Task OrdenActualizadaAsync(Actor actor, FilaDeOrden orden, Orden dominio, CancellationToken ct)
    {
        if (dominio.Estado != orden.Estado)
        {
            await registro.EventoAsync(actor, EventosDeTaller.OrdenActualizada, AbrirOrden.CuerpoDeEvento((await consulta.ObtenerAsync(orden.Id, ct, conAlcance: false))!), ct);
        }
    }
}
