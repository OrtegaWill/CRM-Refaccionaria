using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Inventarios.Dominio;

namespace Plataforma.Inventarios.Aplicacion;

/// <summary>
/// Reservas por línea de documento (BR-INV-004, BR-INV-010, BR-INV-012; SPEC-INV-001 §5.1). Una reserva no es una salida: solo mueve <c>reservado</c>. El saldo se
/// bloquea antes que la fila de la reserva, en todas las operaciones. Se llama dentro de la transacción de quien la usa.
/// </summary>
public sealed class Reservas(
    IContextoOperacion contexto, ComandosSql sql, IConexionOperacion operacion, IReloj reloj, IGeneradorIdentificador identificadores, LibroDeMovimientos libro, RegistroDeCambios registro) : IReservas
{
    private sealed record Fila(Guid Id, Guid ConceptoId, Guid AlmacenId, decimal Cantidad, decimal Consumida, string Estado, int Version, string OrigenTipo, Guid OrigenId, Guid LineaId);

    private const string Seleccion =
        "SELECT id, concepto_id, almacen_id, cantidad, cantidad_consumida, estado, version, origen_tipo, origen_id, origen_linea_id FROM inv_reserva ";

    private static Fila Mapa(System.Data.Common.DbDataReader l) =>
        new(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetDecimal(3), l.GetDecimal(4), l.GetString(5), l.GetInt32(6), l.GetString(7), l.GetGuid(8), l.GetGuid(9));

    private Task<Fila?> PorOrigenAsync(Actor actor, OrigenDocumento o, bool bloquear, CancellationToken ct) =>
        sql.PrimeroAsync(
            Seleccion + "WHERE empresa_id = @e AND sucursal_id = @s AND origen_tipo = @ot AND origen_id = @oi AND origen_linea_id = @ol" + (bloquear ? " FOR UPDATE" : string.Empty),
            Mapa, ct, ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@ot", o.Tipo), ("@oi", o.DocumentoId), ("@ol", o.LineaId));

    public Task<Resultado<ResultadoReserva>> ReservarAsync(
        OrigenDocumento origen, Guid conceptoId, Guid almacenId, decimal cantidad, DateTimeOffset? vigenteHasta, bool admiteParcial, CancellationToken cancelacion)
    {
        MovimientosPorDocumento.ExigirTransaccion(operacion);
        return ReservarComoAsync(Actor.De(contexto.SesionRequerida), origen, conceptoId, almacenId, cantidad, vigenteHasta, admiteParcial, cancelacion);
    }

    /// <summary>
    /// Reservar con un actor dado: el de la sesión o, sin sesión, el de una tarea (<see cref="ReservasDesatendidas"/>, K3). El saldo se bloquea antes que la
    /// fila de la reserva.
    /// </summary>
    internal async Task<Resultado<ResultadoReserva>> ReservarComoAsync(
        Actor actor, OrigenDocumento origen, Guid conceptoId, Guid almacenId, decimal cantidad, DateTimeOffset? vigenteHasta, bool admiteParcial, CancellationToken cancelacion)
    {
        MovimientosPorDocumento.ExigirTransaccion(operacion);
        var errores = new List<DetalleError>();
        ValidacionDeMovimientos.Origen("origen", origen, errores);
        var objetivo = Validacion.CantidadPositiva("cantidad", cantidad, errores);
        if (errores.Count > 0)
        {
            return Resultado.Fallo<ResultadoReserva>(ErroresInventarios.DatosInvalidos(errores));
        }

        var unidad = libro.Nueva(actor);
        var bloqueo = await unidad.BloquearAsync([(conceptoId, almacenId)], false, cancelacion);
        if (!bloqueo.EsCorrecto)
        {
            return Resultado.Fallo<ResultadoReserva>(bloqueo.Error!);
        }

        if (unidad.EsNoVendible(almacenId))
        {
            return Resultado.Fallo<ResultadoReserva>(ErroresInventarios.AlmacenNoVendible());
        }

        var saldo = unidad.Saldo(conceptoId, almacenId);
        var fila = await PorOrigenAsync(actor, origen, true, cancelacion);
        var ahora = Utiles.Truncar(reloj.Ahora);
        var vigencia = vigenteHasta is { } v ? Utiles.Truncar(v) : (DateTimeOffset?)null;

        if (fila is null)
        {
            var toma = Tomar(objetivo, saldo.Disponible, admiteParcial);
            if (toma.Error is not null)
            {
                return Resultado.Fallo<ResultadoReserva>(toma.Error);
            }

            if (toma.Cantidad <= 0)
            {
                return Resultado.Correcto(new ResultadoReserva(Guid.Empty, 0m, objetivo, "sinReserva"));
            }

            var id = identificadores.Nuevo();
            _ = await sql.EjecutarAsync(
                "INSERT INTO inv_reserva (id, empresa_id, sucursal_id, concepto_id, almacen_id, cantidad, cantidad_consumida, vigente_hasta, estado, origen_tipo, origen_id, origen_linea_id, "
                + Utiles.ColumnasDeCreacion + ", version) VALUES (@id, @e, @s, @c, @a, @q, 0, @vig, 'activa', @ot, @oi, @ol, " + Utiles.ValoresDeCreacion + ", 1)",
                cancelacion,
                Utiles.Origen(actor, ahora).Con(
                    ("@id", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@c", conceptoId), ("@a", almacenId), ("@q", toma.Cantidad), ("@vig", vigencia),
                    ("@ot", origen.Tipo), ("@oi", origen.DocumentoId), ("@ol", origen.LineaId)));
            saldo.Reservado += toma.Cantidad;
            saldo.Sucio = true;
            await unidad.GuardarAsync(cancelacion);
            await PublicarAsync(actor, EventosDeInventarios.ReservaCreada, id, conceptoId, almacenId, toma.Cantidad, 0m, EstadosDeReserva.Activa, origen, cancelacion);
            return Resultado.Correcto(new ResultadoReserva(id, toma.Cantidad, objetivo - toma.Cantidad, EstadosDeReserva.Activa));
        }

        if (fila.ConceptoId != conceptoId || fila.AlmacenId != almacenId)
        {
            return Resultado.Fallo<ResultadoReserva>(ErroresInventarios.OrigenConDatosDistintos());
        }

        if (objetivo < fila.Consumida)
        {
            return Resultado.Fallo<ResultadoReserva>(ErroresInventarios.DatoInvalido("cantidad", "No puede ser menor que lo que ya se consumió."));
        }

        decimal nuevaCantidad;
        string estado = EstadosDeReserva.Activa;
        var reactivada = false;
        var ajustada = false;
        if (fila.Estado == EstadosDeReserva.Activa)
        {
            var delta = objetivo - fila.Cantidad;
            var toma = delta > 0 ? Tomar(delta, saldo.Disponible, admiteParcial) : (Cantidad: delta, Error: (ErrorRegla?)null);
            if (toma.Error is not null)
            {
                return Resultado.Fallo<ResultadoReserva>(toma.Error);
            }

            nuevaCantidad = fila.Cantidad + toma.Cantidad;
            saldo.Reservado += toma.Cantidad;
            if (nuevaCantidad == fila.Consumida)
            {
                estado = EstadosDeReserva.Consumida;
            }

            // IT-525 (SPEC-SYN-002 §7.3): cambiar la cantidad o la vigencia de una activa también cambia la fila y debe llegar al central.
            var vigenciaGuardada = await sql.ListarAsync(
                "SELECT vigente_hasta FROM inv_reserva WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                l => Lectura.FechaONula(l, 0), cancelacion, ("@id", fila.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
            ajustada = nuevaCantidad != fila.Cantidad || (vigencia is not null && (vigenciaGuardada.Count == 0 || vigencia != vigenciaGuardada[0]));
        }
        else
        {
            // Liberada o consumida (K1, SPEC-TAL-003 T1): con el objetivo mayor que lo consumido se reactiva y toma la diferencia.
            var necesito = objetivo - fila.Consumida;
            if (necesito <= 0)
            {
                // Una consumida con el objetivo igual a lo consumido ya está en su total: no cambia nada.
                return fila.Estado == EstadosDeReserva.Consumida
                    ? Resultado.Correcto(new ResultadoReserva(fila.Id, fila.Cantidad, objetivo - fila.Cantidad, EstadosDeReserva.Consumida))
                    : Resultado.Fallo<ResultadoReserva>(ErroresInventarios.DatoInvalido("cantidad", "Debe ser mayor que lo que ya se consumió para reactivar la reserva."));
            }

            var toma = Tomar(necesito, saldo.Disponible, admiteParcial);
            if (toma.Error is not null)
            {
                return Resultado.Fallo<ResultadoReserva>(toma.Error);
            }

            if (toma.Cantidad <= 0)
            {
                // Nada que tomar: se queda como estaba (liberada o consumida), sin error.
                return Resultado.Correcto(new ResultadoReserva(fila.Id, fila.Cantidad, objetivo - fila.Cantidad, fila.Estado));
            }

            nuevaCantidad = fila.Consumida + toma.Cantidad;
            saldo.Reservado += toma.Cantidad;
            reactivada = true;
        }

        if (!reactivada && !ajustada && estado == EstadosDeReserva.Activa)
        {
            // IT-525: misma cantidad y misma vigencia en una activa: no hay nada que escribir ni publicar, y la versión no cambia.
            return Resultado.Correcto(new ResultadoReserva(fila.Id, fila.Cantidad, objetivo - fila.Cantidad, estado));
        }

        saldo.Sucio = true;
        // Una reactivada lleva solo la vigencia de esta llamada: si heredara la anterior, la tarea de vencidas la podría liberar enseguida.
        _ = await sql.EjecutarAsync(
            "UPDATE inv_reserva SET cantidad = @q, estado = @est, liberada_motivo = CASE WHEN @est = 'activa' THEN NULL ELSE liberada_motivo END, vigente_hasta = CASE WHEN @reac THEN @vig ELSE COALESCE(@vig, vigente_hasta) END, "
            + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
            cancelacion, Utiles.Origen(actor, ahora).Con(("@q", nuevaCantidad), ("@est", estado), ("@vig", vigencia), ("@reac", reactivada), ("@id", fila.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        await unidad.GuardarAsync(cancelacion);
        if (reactivada)
        {
            await PublicarAsync(actor, EventosDeInventarios.ReservaCreada, fila.Id, conceptoId, almacenId, nuevaCantidad, fila.Consumida, estado, origen, cancelacion);
        }
        else if (estado == EstadosDeReserva.Activa && ajustada)
        {
            // IT-525: «creada» también significa «cambio de cantidad o vigencia de una activa»; el aplicador del central avanza por la versión del cuerpo.
            await PublicarAsync(actor, EventosDeInventarios.ReservaCreada, fila.Id, conceptoId, almacenId, nuevaCantidad, fila.Consumida, estado, origen, cancelacion);
        }
        else if (estado == EstadosDeReserva.Consumida)
        {
            // Reducida hasta lo consumido: es un cambio de estado y se publica (SPEC-INV-001 §5).
            await PublicarAsync(actor, EventosDeInventarios.ReservaConsumida, fila.Id, conceptoId, almacenId, nuevaCantidad, fila.Consumida, estado, origen, cancelacion);
        }

        return Resultado.Correcto(new ResultadoReserva(fila.Id, nuevaCantidad, objetivo - nuevaCantidad, estado));
    }

    /// <summary>Lo que se puede reservar de <paramref name="necesito"/>: todo, o el disponible si admite parcial; sin parcial y sin disponible, <c>BR-INV-004</c>.</summary>
    private static (decimal Cantidad, ErrorRegla? Error) Tomar(decimal necesito, decimal disponible, bool admiteParcial)
    {
        if (necesito <= disponible)
        {
            return (necesito, null);
        }

        return admiteParcial ? (Math.Max(Math.Min(necesito, disponible), 0m), null) : (0m, ErroresInventarios.ReservaSinDisponible(disponible));
    }

    public async Task<Resultado<ResultadoMovimiento>> ConsumirReservaAsync(
        OrigenDocumento origenReserva, OrigenDocumento origenMovimiento, string tipo, decimal cantidad, CancellationToken cancelacion)
    {
        MovimientosPorDocumento.ExigirTransaccion(operacion);
        var actor = Actor.De(contexto.SesionRequerida);
        var errores = new List<DetalleError>();
        ValidacionDeMovimientos.Origen("origenReserva", origenReserva, errores);
        ValidacionDeMovimientos.Origen("origenMovimiento", origenMovimiento, errores);
        ValidacionDeMovimientos.Tipo("tipo", tipo, ValidacionDeMovimientos.TiposDeSalida, errores);
        var q = Validacion.CantidadPositiva("cantidad", cantidad, errores);
        if (errores.Count > 0)
        {
            return Resultado.Fallo<ResultadoMovimiento>(ErroresInventarios.DatosInvalidos(errores));
        }

        var sinBloqueo = await PorOrigenAsync(actor, origenReserva, false, cancelacion);
        if (sinBloqueo is null)
        {
            return Resultado.Fallo<ResultadoMovimiento>(ErroresInventarios.ReservaNoExiste());
        }

        var unidad = libro.Nueva(actor);
        var bloqueo = await unidad.BloquearAsync([(sinBloqueo.ConceptoId, sinBloqueo.AlmacenId)], true, cancelacion);
        if (!bloqueo.EsCorrecto)
        {
            return Resultado.Fallo<ResultadoMovimiento>(bloqueo.Error!);
        }

        var solicitud = new SolicitudDeMovimiento
        {
            Origen = origenMovimiento,
            Tipo = tipo,
            Sentido = -1,
            ConceptoId = sinBloqueo.ConceptoId,
            AlmacenId = sinBloqueo.AlmacenId,
            Cantidad = q,
            ValidaExistencia = true,
            LiberaReservado = q,
            ReservaId = sinBloqueo.Id,
        };

        // Repetir el consumo devuelve el movimiento que ya produjo y no vuelve a sumar lo consumido (BR-INV-009). Con otro producto, almacén o cantidad no es la misma operación.
        if (await unidad.BuscarRegistradoAsync(solicitud, cancelacion) is { } ya)
        {
            return ya.EsCorrecto ? Resultado.Correcto(ya.Valor.Resultado) : Resultado.Fallo<ResultadoMovimiento>(ya.Error!);
        }

        var fila = (await PorOrigenAsync(actor, origenReserva, true, cancelacion))!;
        if (fila.Estado != EstadosDeReserva.Activa)
        {
            return Resultado.Fallo<ResultadoMovimiento>(ErroresInventarios.ReservaTransicion());
        }

        if (q > fila.Cantidad - fila.Consumida)
        {
            return Resultado.Fallo<ResultadoMovimiento>(ErroresInventarios.ReservaExcedePendiente());
        }

        var consumida = fila.Consumida + q;
        var estado = consumida >= fila.Cantidad ? EstadosDeReserva.Consumida : EstadosDeReserva.Activa;
        solicitud.ReservaTrasConsumo = (consumida, estado, fila.Version + 1);
        var aplicado = await unidad.AplicarAsync(solicitud, cancelacion);
        if (!aplicado.EsCorrecto)
        {
            return Resultado.Fallo<ResultadoMovimiento>(aplicado.Error!);
        }
        _ = await sql.EjecutarAsync(
            "UPDATE inv_reserva SET cantidad_consumida = @c, estado = @est, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
            cancelacion, Utiles.Origen(actor, reloj.Ahora).Con(("@c", consumida), ("@est", estado), ("@id", fila.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        await unidad.GuardarAsync(cancelacion);
        if (estado == EstadosDeReserva.Consumida)
        {
            await PublicarAsync(actor, EventosDeInventarios.ReservaConsumida, fila.Id, fila.ConceptoId, fila.AlmacenId, fila.Cantidad, consumida, estado, origenReserva, cancelacion);
        }

        return Resultado.Correcto(aplicado.Valor.Resultado);
    }

    public async Task<Resultado<int>> LiberarReservaAsync(string origenTipo, Guid origenId, Guid? lineaId, string motivo, CancellationToken cancelacion)
    {
        MovimientosPorDocumento.ExigirTransaccion(operacion);
        var actor = Actor.De(contexto.SesionRequerida);
        var errores = new List<DetalleError>();
        var texto = Validacion.Texto("motivo", motivo, 200, errores);
        if (errores.Count > 0)
        {
            return Resultado.Fallo<int>(ErroresInventarios.ReservaMotivoRequerido());
        }

        var activas = await sql.ListarAsync(
            Seleccion + "WHERE empresa_id = @e AND sucursal_id = @s AND origen_tipo = @ot AND origen_id = @oi AND (@ol IS NULL OR origen_linea_id = @ol) AND estado = 'activa'",
            Mapa, cancelacion, ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@ot", origenTipo), ("@oi", origenId), ("@ol", lineaId));
        return await LiberarAsync(actor, activas.Select(f => f.Id).ToList(), texto, null, cancelacion);
    }

    /// <summary>
    /// Libera lo pendiente de las reservas activas dadas, con su saldo bloqueado antes que su fila. Devuelve cuántas liberó. Lo usan el contrato, la liberación manual
    /// (con versión) y la tarea de reservas vencidas (BR-INV-012).
    /// </summary>
    internal async Task<Resultado<int>> LiberarAsync(Actor actor, IReadOnlyList<Guid> ids, string motivo, int? versionEsperada, CancellationToken cancelacion)
    {
        if (ids.Count == 0)
        {
            return Resultado.Correcto(0);
        }

        var filas = new List<Fila>();
        foreach (var id in ids.Order(Comparer<Guid>.Create(Utiles.Comparar)))
        {
            if (await sql.PrimeroAsync(Seleccion + "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", Mapa, cancelacion, ("@id", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)) is { } f)
            {
                filas.Add(f);
            }
        }

        var unidad = libro.Nueva(actor);
        var bloqueo = await unidad.BloquearAsync(filas.Select(f => (f.ConceptoId, f.AlmacenId)), false, cancelacion);
        if (!bloqueo.EsCorrecto)
        {
            return Resultado.Fallo<int>(bloqueo.Error!);
        }

        var liberadas = 0;
        foreach (var inicial in filas)
        {
            var fila = (await sql.PrimeroAsync(Seleccion + "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", Mapa, cancelacion, ("@id", inicial.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)))!;
            if (versionEsperada is { } v && fila.Version != v)
            {
                return Resultado.Fallo<int>(ErroresInventarios.VersionObsoleta());
            }

            if (fila.Estado != EstadosDeReserva.Activa)
            {
                continue;
            }

            var pendiente = fila.Cantidad - fila.Consumida;
            var saldo = unidad.Saldo(fila.ConceptoId, fila.AlmacenId);
            saldo.Reservado -= pendiente;
            saldo.Sucio = true;
            _ = await sql.EjecutarAsync(
                "UPDATE inv_reserva SET estado = 'liberada', liberada_motivo = @m, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                cancelacion, Utiles.Origen(actor, reloj.Ahora).Con(("@m", motivo), ("@id", fila.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
            await PublicarAsync(
                actor, EventosDeInventarios.ReservaLiberada, fila.Id, fila.ConceptoId, fila.AlmacenId, fila.Cantidad, fila.Consumida, EstadosDeReserva.Liberada,
                new OrigenDocumento(fila.OrigenTipo, fila.OrigenId, fila.LineaId), cancelacion, motivo);
            liberadas++;
        }

        await unidad.GuardarAsync(cancelacion);
        return Resultado.Correcto(liberadas);
    }

    public async Task<ReservaConsultada?> ConsultarReservaAsync(OrigenDocumento origen, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(origen);
        var f = await PorOrigenAsync(Actor.De(contexto.SesionRequerida), origen, false, cancelacion);
        return f is null ? null : new ReservaConsultada(f.Id, f.Cantidad, f.Consumida, f.Cantidad - f.Consumida, f.Estado);
    }

    /// <summary>Documentos por consulta en <see cref="ConsultarDeDocumentosAsync"/>: acota el tamaño de la lista <c>IN</c>.</summary>
    internal const int DocumentosPorConsulta = 500;

    public async Task<IReadOnlyDictionary<Guid, ReservaConsultada>> ConsultarDeDocumentosAsync(string origenTipo, IReadOnlyCollection<Guid> documentoIds, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(origenTipo);
        ArgumentNullException.ThrowIfNull(documentoIds);
        var actor = Actor.De(contexto.SesionRequerida);
        var resultado = new Dictionary<Guid, ReservaConsultada>();
        foreach (var lote in documentoIds.Distinct().Chunk(DocumentosPorConsulta))
        {
            var (condicion, parametros) = ConsultarExistencias.EnLista("origen_id", lote, "@d");
            var filas = await sql.ListarAsync(
                Seleccion + "WHERE empresa_id = @e AND sucursal_id = @s AND origen_tipo = @ot" + condicion,
                Mapa, cancelacion, [("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@ot", origenTipo), .. parametros]);
            foreach (var f in filas)
            {
                resultado[f.LineaId] = new ReservaConsultada(f.Id, f.Cantidad, f.Consumida, f.Cantidad - f.Consumida, f.Estado);
            }
        }

        return resultado;
    }

    private async Task PublicarAsync(
        Actor actor, string evento, Guid id, Guid conceptoId, Guid almacenId, decimal cantidad, decimal consumida, string estado, OrigenDocumento origen, CancellationToken cancelacion, string? motivo = null)
    {
        // SPEC-SYN-002 §7.3 (IT-522): la vigencia y la versión viajan con la reserva, leídas de la fila ya guardada en esta transacción.
        var fila = await sql.ListarAsync(
            "SELECT vigente_hasta, version FROM inv_reserva WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
            l => (Vigencia: Lectura.FechaONula(l, 0), Version: l.GetInt32(1)),
            cancelacion, ("@id", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        await registro.EventoAsync(
            actor, evento,
            new
            {
                reservaId = id,
                conceptoId,
                almacenId,
                cantidad,
                cantidadConsumida = consumida,
                pendiente = cantidad - consumida,
                estado,
                motivo,
                vigenteHasta = fila.Count == 0 ? null : fila[0].Vigencia,
                version = fila.Count == 0 ? (int?)null : fila[0].Version,
                origen = new { tipo = origen.Tipo, documentoId = origen.DocumentoId, lineaId = origen.LineaId },
            },
            cancelacion);
    }
}

/// <summary>
/// Reservar sin sesión (K3, SPEC-TAL-003 T5): la tarea del módulo dueño del documento pone empresa y sucursal, que tomó de sus propias filas. Siempre parcial,
/// sin vigencia y sin usuario, como la tarea de reservas vencidas (<see cref="TareasDeInventarios"/>). El almacén debe ser de esa empresa y sucursal.
/// </summary>
public sealed class ReservasDesatendidas(Reservas reservas, IContextoOperacion contexto) : IReservasDesatendidas
{
    public Task<Resultado<ResultadoReserva>> ReservarAsync(
        Guid empresaId, Guid sucursalId, OrigenDocumento origen, Guid conceptoId, Guid almacenId, decimal cantidad, CancellationToken cancelacion)
    {
        // Empresa y sucursal vienen de las filas de la tarea, nunca de una petición (regla dura 4): llamarla con sesión es un error de programación.
        if (contexto.Sesion is not null)
        {
            throw new InvalidOperationException("IReservasDesatendidas es solo para tareas sin sesión; con sesión se usa IReservas.");
        }

        if (empresaId == Guid.Empty || sucursalId == Guid.Empty)
        {
            return Task.FromResult(Resultado.Fallo<ResultadoReserva>(ErroresInventarios.DatoInvalido(empresaId == Guid.Empty ? "empresaId" : "sucursalId", "Es obligatorio.")));
        }

        return reservas.ReservarComoAsync(new Actor(empresaId, sucursalId, null, null), origen, conceptoId, almacenId, cantidad, null, true, cancelacion);
    }
}
