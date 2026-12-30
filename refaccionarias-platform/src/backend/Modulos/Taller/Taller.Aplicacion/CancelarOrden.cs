using System.Globalization;
using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// Cancelar la orden y clasificar lo que no regresa (SPEC-TAL-001 §6 «Cancelar», filas 19 a 21 de la tabla B; SPEC-TAL-004 §6.1 punto 9; IT-531, OC-16). Cada operación es una transacción en el
/// orden del modelo común E: la orden (<c>FOR UPDATE</c>) siempre primero, sus actividades y líneas, CORE (autorización), INV (soltar reservas) y al final renglones, bitácora y eventos.
/// Cancelar no mueve existencia ni crea documento comercial: solo suelta lo reservado. Lo entregado se devuelve o se clasifica antes; lo clasificado conserva su consumo (modelo común C).
/// </summary>
public sealed class CancelarOrden(
    IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, ConsultarOrdenes consulta, RegistroDeTaller registro, IReloj reloj, IPermisos permisos,
    IAutorizaciones autorizaciones, IAnticipos anticipos, IIntegracionOpcional<IReservas> reservas, IGeneradorIdentificador identificadores)
{
    /// <summary>El origen con que VEN guarda los anticipos de una orden (modelo común A).</summary>
    public const string OrigenDeAnticipos = "tal.orden";

    private void RequerirTransaccion()
    {
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("La operación se ejecuta dentro de la transacción de la operación.");
        }
    }

    // ---------- Clasificar lo que no regresa ----------

    public async Task<Resultado<ClasificarConsumoRespuesta>> ClasificarAsync(Guid ordenId, ClasificarConsumoPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var errores = Cancelacion.ValidarConsumos(p.Consumos);
        if (p.Version is null)
        {
            errores.Add(new DetalleError("version", "Es obligatoria: la de la orden que se consultó."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<ClasificarConsumoRespuesta>(ErroresTaller.DatosInvalidos(errores));
        }

        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        if (orden is null)
        {
            return Resultado.Fallo<ClasificarConsumoRespuesta>(ErroresTaller.NoExiste("La orden"));
        }

        if (p.Version != orden.Version)
        {
            return Resultado.Fallo<ClasificarConsumoRespuesta>(ErroresTaller.VersionObsoleta("La orden"));
        }

        if (!Cancelacion.AdmiteClasificar(orden.Estado))
        {
            return Resultado.Fallo<ClasificarConsumoRespuesta>(ErroresTaller.EstadoNoAdmitido(orden.Estado));
        }

        if (Cancelacion.ConTrabajoIniciado(await ActividadesAsync(actor, ordenId, ct)))
        {
            return Resultado.Fallo<ClasificarConsumoRespuesta>(ErroresTaller.TransicionInvalida(orden.Estado, EstadosDeOrden.Cancelada));
        }

        // Cada línea pedida: refacción autorizada de esta orden (una referencia que no lo es, 422 en su campo).
        var lineas = (await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: true, ct)).ToDictionary(l => l.Id);
        var consumos = p.Consumos!;
        for (var i = 0; i < consumos.Count; i++)
        {
            if (!lineas.TryGetValue(consumos[i].LineaId!.Value, out var l) || l is not { Tipo: LineasDeOrden.Refaccion, Estado: AutorizacionesDelCliente.Autorizada })
            {
                errores.Add(new DetalleError($"consumos[{i}].lineaId", "No es una refacción autorizada de la orden."));
            }
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<ClasificarConsumoRespuesta>(ErroresTaller.DatosInvalidos(errores));
        }

        // BR-TAL-021: lo clasificado (lo de antes más lo de ahora) no pasa de lo consumido.
        var clasificadas = await ClasificadasAsync(actor, ordenId, ct);
        var exceden = Cancelacion.Exceden(
            lineas.Values.ToDictionary(l => l.Id, l => (l.Consumida, clasificadas.GetValueOrDefault(l.Id))), consumos.Select(c => (c.LineaId!.Value, c.Cantidad!.Value)));
        if (exceden.Count > 0)
        {
            return Resultado.Fallo<ClasificarConsumoRespuesta>(ErroresTaller.ExcedeLoConsumido(exceden));
        }

        // El mismo 428 del cierre (SPEC-TAL-004 §6.1 punto 6, paso 3): valor = precio × cantidad de lo no cobrado, límite 0; las tres clasificaciones lo piden (N4).
        var importes = await permisos.TieneAsync(PermisosDeTaller.ImporteConsultar, ct);
        var valor = decimal.Round(consumos.Sum(c => (lineas[c.LineaId!.Value].PrecioAplicado ?? 0m) * c.Cantidad!.Value), 4, MidpointRounding.AwayFromZero);
        var detalles = new List<DetalleDeAutorizacion> { new("Folio", orden.Folio) };
        detalles.AddRange(consumos.Take(11).Select(c =>
        {
            var l = lineas[c.LineaId!.Value];
            return new DetalleDeAutorizacion(Recortar($"{l.Codigo} {l.Descripcion}", 120), $"{Cantidad(c.Cantidad!.Value)} · {c.Clasificacion}");
        }));
        var autorizada = await autorizaciones.ExigirAsync(
            new PeticionDeAutorizacion(
                PermisosDeTaller.ConsumoNoCobradoAutorizar, Cancelacion.DocumentoDeAutorizacion, ordenId, valor, UnidadDeValor.Importe, 0m, MotivoRequerido: true, AutorizacionId: p.AutorizacionId,
                Descripcion: "Refacciones consumidas que no se cobran", Detalles: detalles, ReservadoParaQuienAutoriza: !importes), ct);
        if (!autorizada.EsCorrecto)
        {
            return Resultado.Fallo<ClasificarConsumoRespuesta>(autorizada.Error!);
        }

        // Solo inserción; no mueve inventario: la salida ya ocurrió.
        var ahora = Utiles.Truncar(reloj.Ahora);
        var filas = new List<ConsumoNoCobradoDto>();
        foreach (var c in consumos)
        {
            var id = identificadores.Nuevo();
            var clasificacion = Cancelacion.Clasificaciones[c.Clasificacion!];
            var motivo = c.Motivo!.Trim();
            _ = await sql.EjecutarAsync(
                "INSERT INTO tal_consumo_no_cobrado (id, empresa_id, sucursal_id, orden_id, orden_linea_id, cantidad, clasificacion, motivo, autorizacion_id, "
                + $"{Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @o, @l, @q, @c, @m, @a, {Utiles.ValoresDeCreacion})", ct,
                Utiles.Origen(actor, ahora).Con(
                    ("@id", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@o", ordenId), ("@l", c.LineaId), ("@q", c.Cantidad), ("@c", clasificacion), ("@m", motivo),
                    ("@a", autorizada.Valor)));
            filas.Add(new ConsumoNoCobradoDto(id, ordenId, c.LineaId!.Value, c.Cantidad!.Value, Cancelacion.ClasificacionApi(clasificacion), motivo, autorizada.Valor, ahora));
        }

        var dominio = await EscrituraDePresupuesto.DominioAsync(registro, actor, orden, ct);
        dominio.Registrar(
            "consumo_clasificado",
            new ContextoDeCambio(
                actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime, null, JsonSerializer.Serialize(new { consumos = filas.Select(f => new { f.LineaId, f.Cantidad, f.Clasificacion }) }), autorizada.Valor));
        await EscrituraDePresupuesto.CerrarAsync(sql, registro, actor, orden, dominio, ahora, ct);
        await registro.BitacoraAsync(
            "tal_orden", ordenId, "clasificar_consumo", null,
            new Dictionary<string, object?> { ["consumos"] = filas.Select(f => new { f.Id, f.LineaId, f.Cantidad, f.Clasificacion, f.Motivo }).ToList(), ["autorizacionId"] = autorizada.Valor }, ct);
        await registro.EventoAsync(actor, EventosDeTaller.ConsumoClasificado, new { ordenId, folio = orden.Folio, consumos = filas }, ct);
        return Resultado.Correcto(new ClasificarConsumoRespuesta(filas, EstadosDeOrden.ACamelCase(orden.Estado), orden.Version + 1));
    }

    // ---------- Cancelar la orden ----------

    public async Task<Resultado<OrdenDetalle>> CancelarAsync(Guid ordenId, CancelarOrdenPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var motivo = Utiles.Limpio(p.Motivo);
        var errores = new List<DetalleError>();
        if (motivo is null || motivo.Length < Cancelacion.MotivoMinimo || motivo.Length > Cancelacion.MotivoMaximo)
        {
            errores.Add(new DetalleError("motivo", $"Es obligatorio, de {Cancelacion.MotivoMinimo} a {Cancelacion.MotivoMaximo} caracteres."));
        }

        if (p.Version is null)
        {
            errores.Add(new DetalleError("version", "Es obligatoria: la de la orden que se consultó."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<OrdenDetalle>(ErroresTaller.DatosInvalidos(errores));
        }

        // 1. La orden bloqueada, su versión y la transición (filas 19 a 21); con una actividad de trabajo iniciada, 409.
        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        if (orden is null)
        {
            return Resultado.Fallo<OrdenDetalle>(ErroresTaller.NoExiste("La orden"));
        }

        if (p.Version != orden.Version)
        {
            return Resultado.Fallo<OrdenDetalle>(ErroresTaller.VersionObsoleta("La orden"));
        }

        var actividades = await ActividadesAsync(actor, ordenId, ct);
        if (!Cancelacion.AdmiteCancelar(orden.Estado) || Cancelacion.ConTrabajoIniciado(actividades))
        {
            return Resultado.Fallo<OrdenDetalle>(ErroresTaller.TransicionInvalida(orden.Estado, EstadosDeOrden.Cancelada));
        }

        // 2. Por línea, lo consumido menos lo clasificado debe ser cero (BR-TAL-017).
        var lineas = await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: true, ct);
        var clasificadas = await ClasificadasAsync(actor, ordenId, ct);
        var sinClasificar = Cancelacion.SinClasificar(lineas.Select(l => (l.Id, l.Codigo, l.Consumida, clasificadas.GetValueOrDefault(l.Id))));
        if (sinClasificar.Count > 0)
        {
            return Resultado.Fallo<OrdenDetalle>(ErroresTaller.SinClasificar(sinClasificar));
        }

        // 3. Anticipos con saldo: primero se devuelven en caja (N9).
        var conSaldo = (await anticipos.ConsultarAsync(orden.ClienteId, new OrigenDeDocumento(OrigenDeAnticipos, ordenId), ct)).Where(a => a.Saldo > 0m).Select(a => a.Folio).ToList();
        if (conSaldo.Count > 0)
        {
            return Resultado.Fallo<OrdenDetalle>(ErroresTaller.ConAnticipoPendiente(conSaldo));
        }

        // 4. Con límite 0 en tal.orden.cancelar, autorización de otra persona (428 la primera vez).
        Guid? autorizacionId = null;
        if ((await permisos.DeLaSesionAsync(ct)).De(PermisosDeTaller.OrdenCancelar)?.Limite == 0m)
        {
            var autorizada = await autorizaciones.ExigirAsync(
                new PeticionDeAutorizacion(
                    PermisosDeTaller.OrdenCancelacionAutorizar, Cancelacion.DocumentoDeAutorizacion, ordenId, 1m, UnidadDeValor.Cantidad, 0m, MotivoRequerido: true, AutorizacionId: p.AutorizacionId,
                    Motivo: motivo, Descripcion: "Cancelar la orden de servicio",
                    Detalles:
                    [
                        new("Folio", orden.Folio), new("Cliente", orden.ClienteNombre), new("Unidad", Recortar($"{orden.UnidadIdentificador} {orden.UnidadDescripcion}", 120)),
                        new("Estado", EstadosDeOrden.ACamelCase(orden.Estado)),
                    ]), ct);
            if (!autorizada.EsCorrecto)
            {
                return Resultado.Fallo<OrdenDetalle>(autorizada.Error!);
            }

            autorizacionId = autorizada.Valor;
        }

        // 5. Suelta todo lo reservado de la orden (si INV está habilitado). No se mueve existencia.
        if (await reservas.ObtenerAsync(ct) is { } inv)
        {
            var liberada = await inv.LiberarReservaAsync(EsperaDeRefacciones.OrigenDeReserva, ordenId, null, motivo!, ct);
            if (!liberada.EsCorrecto)
            {
                return Resultado.Fallo<OrdenDetalle>(liberada.Error!);
            }
        }

        // 6. Líneas propuestas y autorizadas a cancelada con el motivo; la clasificada conserva su consumo y sus filas (no se cobra ni da garantía).
        var ahora = Utiles.Truncar(reloj.Ahora);
        var canceladas = lineas.Where(l => Cancelacion.SeCancelaConLaOrden(l.Estado)).Select(l => l.Id).ToList();
        foreach (var id in canceladas)
        {
            _ = await sql.EjecutarAsync(
                $"UPDATE tal_orden_linea SET estado = 'cancelada', motivo_cancelacion = @m, {Utiles.AsignacionDeCambio} "
                + "WHERE id = @l AND orden_id = @o AND estado IN ('propuesta', 'autorizada') AND empresa_id = @e AND sucursal_id = @s", ct,
                Utiles.Origen(actor, ahora).Con(("@m", motivo), ("@l", id), ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        }

        // 7. Versión abierta a descartado; actividades sin terminar a cancelada con su tramo cerrado; asignaciones vigentes con «hasta»; la orden, cancelada.
        _ = await sql.EjecutarAsync(
            $"UPDATE tal_presupuesto SET estado = 'descartado', motivo_descarte = @m, {Utiles.AsignacionDeCambio} "
            + "WHERE orden_id = @o AND estado IN ('borrador', 'enviado') AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(("@m", motivo), ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        foreach (var a in actividades.Where(a => Actividades.EstaAbierta(a.Estado)))
        {
            await CancelarActividadAsync(actor, a.Id, motivo!, ahora, ct);
        }

        _ = await sql.EjecutarAsync(
            $"UPDATE tal_asignacion SET hasta = @ahora, motivo_cambio = @m, {Utiles.AsignacionDeCambio} WHERE orden_id = @o AND hasta IS NULL AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(("@m", motivo), ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));

        var dominio = await EscrituraDePresupuesto.DominioAsync(registro, actor, orden, ct);
        var cambio = dominio.CambiarEstado(
            EstadosDeOrden.Cancelada, "cancelar",
            new ContextoDeCambio(actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime, motivo, JsonSerializer.Serialize(new { lineasCanceladas = canceladas }), autorizacionId));
        if (!cambio.EsCorrecto)
        {
            return Resultado.Fallo<OrdenDetalle>(cambio.Error!);
        }

        // Un solo UPDATE: la restricción (estado = 'cancelada') = (cancelada_en IS NOT NULL) se evalúa por sentencia.
        _ = await sql.EjecutarAsync(
            "UPDATE tal_orden SET estado = @st, estado_desde = @ahora, cancelada_en = @ahora, motivo_cancelacion = @m, cancelacion_autorizacion_id = @a, complementario_pendiente = 0, "
            + $"{Utiles.AsignacionDeCambio} WHERE id = @o AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(("@st", dominio.Estado), ("@m", motivo), ("@a", autorizacionId), ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        await registro.RenglonesAsync(actor, ordenId, dominio, ct);
        await registro.BitacoraAsync(
            "tal_orden", ordenId, "cancelar", new Dictionary<string, object?> { ["estado"] = orden.Estado },
            new Dictionary<string, object?> { ["estado"] = EstadosDeOrden.Cancelada, ["motivo"] = motivo, ["autorizacionId"] = autorizacionId, ["lineasCanceladas"] = canceladas }, ct);
        await registro.EventoAsync(
            actor, EventosDeTaller.OrdenCancelada,
            new
            {
                ordenId,
                folio = orden.Folio,
                clienteId = orden.ClienteId,
                unidadId = orden.UnidadId,
                estadoAnterior = EstadosDeOrden.ACamelCase(orden.Estado),
                motivo,
                autorizacionId,
                lineasCanceladas = canceladas,
                version = orden.Version + 1,
                canceladaEn = ahora,
            }, ct);
        return Resultado.Correcto((await consulta.ObtenerAsync(ordenId, ct, conAlcance: false))!);
    }

    // ---------- Comunes ----------

    /// <summary>Las actividades de la orden, bloqueadas (después de la orden, modelo común E).</summary>
    private Task<IReadOnlyList<ActividadParaCancelar>> ActividadesAsync(Actor actor, Guid ordenId, CancellationToken ct) => sql.ListarAsync(
        "SELECT id, clase, estado, inicio IS NOT NULL FROM tal_actividad WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s ORDER BY creado_en, id FOR UPDATE",
        l => new ActividadParaCancelar(l.GetGuid(0), l.GetString(1), l.GetString(2), Convert.ToInt64(l.GetValue(3), CultureInfo.InvariantCulture) == 1), ct, ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));

    /// <summary>Lo clasificado de cada línea de la orden (sin cierre: OC-18 agrega <c>cierre_id</c>).</summary>
    private async Task<Dictionary<Guid, decimal>> ClasificadasAsync(Actor actor, Guid ordenId, CancellationToken ct) =>
        (await sql.ListarAsync(
            "SELECT orden_linea_id, SUM(cantidad) FROM tal_consumo_no_cobrado WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s GROUP BY orden_linea_id",
            l => (Linea: l.GetGuid(0), Cantidad: l.GetDecimal(1)), ct, ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId))).ToDictionary(x => x.Linea, x => x.Cantidad);

    /// <summary>Cierra el tramo abierto con la hora del servidor, recalcula los minutos y deja la actividad cancelada con el motivo de la cancelación de la orden.</summary>
    private async Task CancelarActividadAsync(Actor actor, Guid actividadId, string motivo, DateTimeOffset ahora, CancellationToken ct)
    {
        _ = await sql.EjecutarAsync(
            $"UPDATE tal_actividad_tramo SET fin = GREATEST(inicio, @ahora), {Utiles.AsignacionDeCambio} WHERE actividad_id = @a AND fin IS NULL AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(("@a", actividadId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        var minutos = Actividades.MinutosReales(await sql.ListarAsync(
            "SELECT inicio, fin FROM tal_actividad_tramo WHERE actividad_id = @a AND fin IS NOT NULL AND empresa_id = @e AND sucursal_id = @s",
            l => (ComandosSql.Fecha(l, 0).UtcDateTime, ComandosSql.Fecha(l, 1).UtcDateTime), ct, ("@a", actividadId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        _ = await sql.EjecutarAsync(
            $"UPDATE tal_actividad SET estado = 'cancelada', minutos_reales = @min, fin = @ahora, motivo_cancelacion = @m, {Utiles.AsignacionDeCambio} "
            + "WHERE id = @a AND estado IN ('pendiente', 'en_curso', 'pausada') AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(("@min", minutos), ("@m", motivo), ("@a", actividadId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
    }

    private static string Recortar(string texto, int maximo) => texto.Length <= maximo ? texto : texto[..maximo];

    private static string Cantidad(decimal c) => decimal.Round(c, 4).ToString("0.####", CultureInfo.InvariantCulture);
}
