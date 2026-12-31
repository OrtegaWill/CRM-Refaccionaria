using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// Completar reservas (SPEC-TAL-003 §6.1 puntos 4 y 6; IT-528, OC-14): la ruta <c>POST /ordenes/{id}/completar-reservas</c> y la tarea <c>tal.completar_reservas</c>. Las dos intentan reservar
/// cada faltante con el objetivo total (MC §B) y llaman a <c>RevisarEspera</c>; sin faltantes, la orden en espera vuelve a <c>en_proceso</c>. La tarea no tiene sesión: toma empresa y sucursal
/// de las filas de la orden y reserva con <see cref="IReservasDesatendidas"/> (K3, siempre parcial). El turno entre órdenes es el de la recomendación de N7: primero la que se autorizó antes,
/// luego por identificador; cambiarlo es cambiar el <c>ORDER BY</c> de <see cref="Candidatas"/>.
/// </summary>
public sealed class CompletarReservas(
    IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, ConsultarOrdenes consulta, RegistroDeTaller registro, IReloj reloj, EsperaDeRefacciones espera,
    IIntegracionOpcional<IReservas> reservas, IIntegracionOpcional<IReservasDesatendidas> desatendidas)
{
    public const string Tarea = "tal.completar_reservas";
    private const int Lote = 200;

    /// <summary>
    /// Órdenes en los tres estados de entrega con alguna refacción autorizada que se surte y tiene pendiente, en el turno de N7: la fecha de autorización más antigua de sus líneas pendientes
    /// (la vigente de su versión; una sustituta que heredó comparte la versión de su original) y después el identificador.
    /// </summary>
    internal const string Candidatas =
        "SELECT o.empresa_id, o.sucursal_id, o.id, COALESCE(MIN((SELECT MIN(au.autorizada_en) FROM tal_autorizacion au WHERE au.presupuesto_id = l.presupuesto_id AND au.empresa_id = o.empresa_id "
        + "AND NOT EXISTS (SELECT 1 FROM tal_autorizacion c WHERE c.corrige_id = au.id))), CAST('1000-01-01' AS DATETIME(3))) AS autorizada_en "
        + "FROM tal_orden o JOIN tal_orden_linea l ON l.orden_id = o.id AND l.empresa_id = o.empresa_id AND l.sucursal_id = o.sucursal_id "
        + "WHERE o.estado IN ('autorizada', 'en_proceso', 'en_espera_refaccion') AND l.tipo = 'refaccion' AND l.estado = 'autorizada' AND l.maneja_existencias = 1 AND l.almacen_id IS NOT NULL "
        + "AND l.cantidad_autorizada - l.cantidad_consumida - l.cantidad_no_requerida > 0 "
        + "GROUP BY o.empresa_id, o.sucursal_id, o.id";

    /// <summary>Un lote de <see cref="Candidatas"/> en el turno de N7, después del cursor (fecha, id): la vuelta recorre lotes hasta agotar, así ninguna orden queda sin atender por el tope.</summary>
    internal const string LoteDeCandidatas =
        $"SELECT empresa_id, sucursal_id, id, autorizada_en FROM ({Candidatas}) t WHERE (t.autorizada_en, t.id) > (@f, @i) ORDER BY t.autorizada_en, t.id LIMIT @lote";

    // ---------- Ruta ----------

    public async Task<Resultado<CompletarReservasRespuesta>> CompletarAsync(Guid ordenId, CancellationToken ct)
    {
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("La operación se ejecuta dentro de la transacción de la operación.");
        }

        var actor = Actor.De(contexto.SesionRequerida);
        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        if (orden is null)
        {
            return Resultado.Fallo<CompletarReservasRespuesta>(ErroresTaller.NoExiste("La orden"));
        }

        if (!Refacciones.AdmiteSurtir(orden.Estado))
        {
            return Resultado.Fallo<CompletarReservasRespuesta>(ErroresTaller.EstadoNoAdmitido(orden.Estado));
        }

        var lineas = await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: true, ct);
        var surtido = await espera.SurtidoAsync(ordenId, lineas, ct);
        var conFaltante = lineas.Where(l => surtido.GetValueOrDefault(l.Id)?.PorSurtir > 0m).OrderBy(l => l.ConceptoId).ThenBy(l => l.AlmacenId).ThenBy(l => l.Numero).ToList();
        if (conFaltante.Count > 0 && await reservas.ObtenerAsync(ct) is { } inv)
        {
            foreach (var l in conFaltante)
            {
                var s = surtido[l.Id];
                var r = await inv.ReservarAsync(
                    new OrigenDocumento(EsperaDeRefacciones.OrigenDeReserva, ordenId, l.Id), l.ConceptoId, l.AlmacenId!.Value, SurtidoDeOrden.ObjetivoDeReserva(s.ConsumidoDeLaReserva, s.Pendiente),
                    vigenteHasta: null, admiteParcial: true, ct);
                if (!r.EsCorrecto)
                {
                    return Resultado.Fallo<CompletarReservasRespuesta>(r.Error!);
                }
            }
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        var dominio = await EscrituraDePresupuesto.DominioAsync(registro, actor, orden, ct);
        dominio.Registrar("reservas_completadas", new ContextoDeCambio(
            actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime, null, JsonSerializer.Serialize(new { lineas = conFaltante.Select(l => l.Id) })));
        var final = await espera.RevisarAsync(actor, ordenId, dominio, ahora, ct);
        await EscrituraDePresupuesto.CerrarAsync(sql, registro, actor, orden, dominio, ahora, ct);
        if (dominio.Estado != orden.Estado)
        {
            await registro.EventoAsync(actor, EventosDeTaller.OrdenActualizada, AbrirOrden.CuerpoDeEvento((await consulta.ObtenerAsync(ordenId, ct, conAlcance: false))!), ct);
        }

        var respuesta = lineas.Where(EsperaDeRefacciones.SeSurte)
            .Select(l => new ReservaCompletadaDto(l.Id, final.GetValueOrDefault(l.Id)?.Reservada ?? 0m, final.GetValueOrDefault(l.Id)?.PorSurtir ?? 0m)).ToList();
        return Resultado.Correcto(new CompletarReservasRespuesta(respuesta, EstadosDeOrden.ACamelCase(dominio.Estado!), orden.Version + 1));
    }

    // ---------- Tarea ----------

    /// <summary>
    /// Una vuelta de la tarea, sin sesión: recorre las candidatas en el turno de N7, una orden por transacción. Cada orden se bloquea con <c>FOR UPDATE SKIP LOCKED</c>: si alguien la tiene,
    /// queda para la vuelta siguiente. Dentro vuelve a calcular el faltante. Devuelve cuántas órdenes cambiaron de estado (entraron o salieron de la espera).
    /// </summary>
    public async Task<int> EjecutarAsync(CancellationToken ct)
    {
        if (contexto.Sesion is not null)
        {
            throw new InvalidOperationException("La tarea de reservas corre sin sesión; con sesión se usa la ruta completar-reservas.");
        }

        if (await desatendidas.ObtenerAsync(ct) is not { } inv)
        {
            return 0;
        }

        var cambiadas = 0;
        var (fecha, id) = (new DateTime(1000, 1, 1, 0, 0, 0, DateTimeKind.Unspecified), Guid.Empty);
        while (true)
        {
            var (f, i) = (fecha, id);
            var lote = (await operacion.EjecutarAsync(
                async c => Resultado.Correcto(await sql.ListarAsync(
                    LoteDeCandidatas, l => (Empresa: l.GetGuid(0), Sucursal: l.GetGuid(1), Orden: l.GetGuid(2), Fecha: l.GetDateTime(3)), c, ("@f", f), ("@i", i), ("@lote", Lote))), ct)).Valor;
            foreach (var (empresa, sucursal, ordenId, _) in lote)
            {
                var r = await operacion.EjecutarAsync(async c => await UnaOrdenAsync(inv, new Actor(empresa, sucursal, Guid.Empty, null), ordenId, c), ct);
                if (r.EsCorrecto && r.Valor)
                {
                    cambiadas++;
                }
            }

            if (lote.Count < Lote)
            {
                return cambiadas;
            }

            (fecha, id) = (lote[^1].Fecha, lote[^1].Orden);
        }
    }

    private async Task<Resultado<bool>> UnaOrdenAsync(IReservasDesatendidas inv, Actor sistema, Guid ordenId, CancellationToken ct)
    {
        var orden = await sql.PrimeroAsync(
            $"SELECT {ConsultarOrdenes.ColumnasDeOrden} FROM tal_orden WHERE id = @i AND empresa_id = @e AND sucursal_id = @s FOR UPDATE SKIP LOCKED", ConsultarOrdenes.Fila, ct,
            ("@i", ordenId), ("@e", sistema.EmpresaId), ("@s", sistema.SucursalId));
        if (orden is null || !Refacciones.AdmiteSurtir(orden.Estado))
        {
            return Resultado.Correcto(false); // ocupada (otra transacción la tiene) o ya no está en un estado de entrega
        }

        // Dentro del bloqueo se vuelve a calcular: lo entregado en bruto sale de las entregas con movimiento (lo que INV consumió de la reserva), sin la consulta K2, que pide sesión.
        var lineas = (await EscrituraDePresupuesto.LineasAsync(sql, sistema, ordenId, bloquear: true, ct)).Where(EsperaDeRefacciones.SeSurte)
            .OrderBy(l => l.ConceptoId).ThenBy(l => l.AlmacenId).ThenBy(l => l.Numero).ToList();
        var entregado = (await sql.ListarAsync(
            "SELECT orden_linea_id, SUM(cantidad) FROM tal_entrega_refaccion WHERE orden_id = @o AND sentido = 'entrega' AND movimiento_id IS NOT NULL AND empresa_id = @e AND sucursal_id = @s "
            + "GROUP BY orden_linea_id", l => (Linea: l.GetGuid(0), Cantidad: l.GetDecimal(1)), ct, ("@o", ordenId), ("@e", sistema.EmpresaId), ("@s", sistema.SucursalId)))
            .ToDictionary(x => x.Linea, x => x.Cantidad);
        var faltantes = new Dictionary<Guid, decimal>();
        foreach (var l in lineas)
        {
            var pendiente = SurtidoDeOrden.Pendiente(l.Autorizada, l.Consumida, l.NoRequerida);
            if (pendiente == 0m)
            {
                continue;
            }

            var r = await inv.ReservarAsync(
                sistema.EmpresaId, sistema.SucursalId, new OrigenDocumento(EsperaDeRefacciones.OrigenDeReserva, ordenId, l.Id), l.ConceptoId, l.AlmacenId!.Value,
                SurtidoDeOrden.ObjetivoDeReserva(entregado.GetValueOrDefault(l.Id), pendiente), ct);
            if (!r.EsCorrecto)
            {
                return Resultado.Fallo<bool>(r.Error!);
            }

            faltantes[l.Id] = r.Valor.CantidadNoReservada;
        }

        var conFaltante = faltantes.Where(f => f.Value > 0m).Select(f => f.Key).ToList();
        if (SurtidoDeOrden.DestinoDeEspera(orden.Estado, conFaltante.Count > 0) is not { } destino)
        {
            return Resultado.Correcto(false); // sin cambio de estado no deja renglón ni sube la versión: la tarea corre cada minuto
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        var dominio = await EscrituraDePresupuesto.DominioAsync(registro, sistema, orden, ct);
        _ = dominio.CambiarEstado(destino, "revisar_espera", new ContextoDeCambio(
            null, null, ahora.UtcDateTime, null,
            JsonSerializer.Serialize(new { tarea = Tarea, lineasConFaltante = conFaltante, faltante = conFaltante.Select(id => new { lineaId = id, porSurtir = faltantes[id] }) })));
        _ = await sql.EjecutarAsync(
            "UPDATE tal_orden SET estado = @estado, estado_desde = @ahora, actualizado_en = @ahora, actualizado_por = NULL, version = version + 1 WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", ct,
            ("@estado", dominio.Estado), ("@ahora", ahora), ("@i", ordenId), ("@e", sistema.EmpresaId), ("@s", sistema.SucursalId));
        await registro.RenglonesAsync(sistema, ordenId, dominio, ct);

        // Sin sesión no se arma el detalle completo (recepción y nombres los resuelve CORE con la sesión): el evento lleva la orden con su estado y versión nuevos.
        await registro.EventoAsync(sistema, EventosDeTaller.OrdenActualizada, new
        {
            ordenId,
            folio = orden.Folio,
            tipo = orden.Tipo,
            estado = EstadosDeOrden.ACamelCase(dominio.Estado!),
            clienteId = orden.ClienteId,
            clienteNombre = orden.ClienteNombre,
            unidad = new { id = orden.UnidadId, identificador = orden.UnidadIdentificador, descripcion = orden.UnidadDescripcion },
            asesorId = orden.AsesorId,
            fechaPrometida = orden.FechaPrometida,
            origen = Tarea,
            version = orden.Version + 1,
        }, ct);
        return Resultado.Correcto(true);
    }
}
