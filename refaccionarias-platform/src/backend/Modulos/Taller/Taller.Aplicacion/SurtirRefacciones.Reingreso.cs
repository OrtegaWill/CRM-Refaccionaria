using Plataforma.Compartido;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// Pieza que vuelve después del cierre (SPEC-TAL-004 §6.1 punto 9; IT-554, OC-19b): la devolución de SPEC-TAL-003 (misma tabla, misma compensación <c>CompensarAsync</c>, origen
/// <c>tal.entrega_refaccion</c>) con <c>reponer: false</c> y el tope <c>consumida − cobrada + devuelta</c>. Lo devuelto lo dice VEN (<c>LineaDeDocumento.CantidadDevuelta</c>), leído sin
/// bloquear: una devolución en VEN solo sube el tope, y la orden <c>FOR UPDATE</c> serializa los reingresos de la misma línea.
/// </summary>
public sealed partial class SurtirRefacciones
{
    public async Task<Resultado<ReingresoRespuesta>> ReingresarAsync(Guid ordenId, ReingresarPiezaPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var errores = new List<DetalleError>();
        if (p.ReingresoId is null || p.ReingresoId == Guid.Empty)
        {
            errores.Add(new DetalleError("reingresoId", "Es obligatorio: el identificador de este reingreso, generado por la terminal."));
        }

        if (p.LineaId is null || p.LineaId == Guid.Empty)
        {
            errores.Add(new DetalleError("lineaId", "Es obligatoria: la línea de la refacción que vuelve."));
        }

        if (p.EntregaOriginalId is null || p.EntregaOriginalId == Guid.Empty)
        {
            errores.Add(new DetalleError("entregaOriginalId", "Es obligatoria: la entrega de la que regresa la pieza."));
        }

        if (!Refacciones.CantidadValida(p.Cantidad))
        {
            errores.Add(new DetalleError("cantidad", "Debe ser mayor que cero, con cuatro decimales como máximo."));
        }

        if (p.Version is null)
        {
            errores.Add(new DetalleError("version", "Es obligatoria: la de la orden que se consultó."));
        }

        errores.AddRange(Refacciones.ValidarDevolucion(p.Motivo, p.Condicion, reponer: false, p.Nota, p.AlmacenDestinoId));
        if (errores.Count > 0)
        {
            return Resultado.Fallo<ReingresoRespuesta>(ErroresTaller.DatosInvalidos(errores));
        }

        // Orden de bloqueo: la orden FOR UPDATE, sus líneas por número, INV; VEN se lee sin bloquear (nunca un documento después de la orden).
        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        if (orden is null)
        {
            return Resultado.Fallo<ReingresoRespuesta>(ErroresTaller.NoExiste("La orden"));
        }

        var reingresoId = p.ReingresoId!.Value;
        if (await EntregaAsync(actor, reingresoId, ct) is { } guardada)
        {
            return Resultado.Fallo<ReingresoRespuesta>(ErroresTaller.EntregaRepetida(guardada));
        }

        if (p.Version != orden.Version)
        {
            return Resultado.Fallo<ReingresoRespuesta>(ErroresTaller.VersionObsoleta("La orden"));
        }

        if (!Reingresos.AdmiteReingresar(orden.Estado))
        {
            return Resultado.Fallo<ReingresoRespuesta>(ErroresTaller.EstadoNoAdmitido(orden.Estado));
        }

        var lineaId = p.LineaId!.Value;
        var lineas = await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: true, ct);
        if (lineas.FirstOrDefault(l => l.Id == lineaId) is not { } linea)
        {
            return Resultado.Fallo<ReingresoRespuesta>(ErroresTaller.DatoInvalido("lineaId", "No es una línea de esta orden."));
        }

        if (linea.Tipo != LineasDeOrden.Refaccion)
        {
            return Resultado.Fallo<ReingresoRespuesta>(ErroresTaller.NoSurtible());
        }

        // 1. Lo que queda de la entrega original (BR-TAL-009).
        var original = await EntregaAsync(actor, p.EntregaOriginalId!.Value, ct);
        if (original is null || original.LineaId != lineaId || original.Sentido != Refacciones.Entrega)
        {
            return Resultado.Fallo<ReingresoRespuesta>(ErroresTaller.EntregaOriginalInvalida());
        }

        var yaDevuelta = (decimal)(await sql.EscalarAsync(
            "SELECT COALESCE(SUM(cantidad), 0) FROM tal_entrega_refaccion WHERE entrega_original_id = @o AND empresa_id = @e AND sucursal_id = @s", ct,
            ("@o", original.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)) ?? 0m);
        var devolvible = Refacciones.Devolvible(original.Cantidad, yaDevuelta);
        var cantidad = p.Cantidad!.Value;
        if (cantidad > devolvible)
        {
            return Resultado.Fallo<ReingresoRespuesta>(ErroresTaller.DevolucionMayor(devolvible));
        }

        // 2. El tope: consumida − cobrada + lo que VEN ya devolvió de esa línea (§6.1 punto 9).
        var devueltaEnVentas = await DevueltaEnVentasAsync(actor, lineaId, ct);
        var tope = Reingresos.Tope(linea.Consumida, linea.Cobrada, devueltaEnVentas);
        if (cantidad > tope)
        {
            return Resultado.Fallo<ReingresoRespuesta>(ErroresTaller.ReingresoMayorQueLoDevuelto(tope));
        }

        // 3. INV: la entrada compensa la salida original (BR-INV-001), al costo con que salió.
        var compensada = await CompensarAsync(ordenId, reingresoId, original, p.Condicion!, p.AlmacenDestinoId, cantidad, ct);
        if (!compensada.EsCorrecto)
        {
            return Resultado.Fallo<ReingresoRespuesta>(compensada.Error!);
        }

        var (movimientoId, almacenFinal) = compensada.Valor;

        // 4. La fila de devolución (reponer = 0, el técnico de la entrega original) y, en un solo UPDATE, lo consumido baja y lo no requerido sube lo mismo: lo pendiente sigue en cero y lo
        // cobrado no cambia. La condición del UPDATE repite la regla.
        var ahora = Utiles.Truncar(reloj.Ahora);
        var nota = Utiles.Limpio(p.Nota);
        await InsertarAsync(
            actor, ahora, reingresoId, ordenId, lineaId, Refacciones.Devolucion, cantidad, almacenFinal, original.TecnicoId, movimientoId, null, original.Id, Refacciones.Motivos[p.Motivo!],
            Refacciones.Condiciones[p.Condicion!], reponer: false, nota, ct);
        var cambiadas = await sql.EjecutarAsync(
            $"UPDATE tal_orden_linea SET cantidad_consumida = cantidad_consumida - @q, cantidad_no_requerida = cantidad_no_requerida + @q, {Utiles.AsignacionDeCambio} "
            + "WHERE id = @l AND orden_id = @o AND cantidad_consumida >= @q AND cantidad_consumida - cantidad_cobrada + @d >= @q AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(("@q", cantidad), ("@d", devueltaEnVentas), ("@l", lineaId), ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        if (cambiadas == 0)
        {
            return Resultado.Fallo<ReingresoRespuesta>(ErroresTaller.ReingresoMayorQueLoDevuelto(tope));
        }

        // 5. Renglón, versión de la orden (el estado no cambia), bitácora y evento.
        var detalle = new { reingresoId, entregaOriginalId = original.Id, lineaId, cantidad, motivo = p.Motivo, condicion = p.Condicion, movimientoId, devueltaEnVentas };
        var dominio = await EscrituraDePresupuesto.DominioAsync(registro, actor, orden, ct);
        dominio.Registrar(Reingresos.AccionDeRenglon, Contexto(actor, ahora, detalle, nota));
        await EscrituraDePresupuesto.CerrarAsync(sql, registro, actor, orden, dominio, ahora, ct);
        var despues = (await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: false, ct)).Single(l => l.Id == lineaId);
        var fila = (await EntregaAsync(actor, reingresoId, ct))!;
        await registro.BitacoraAsync(
            "tal_entrega_refaccion", reingresoId, "reingresar", null,
            new Dictionary<string, object?>
            {
                ["ordenId"] = ordenId,
                ["lineaId"] = lineaId,
                ["sentido"] = fila.Sentido,
                ["cantidad"] = cantidad,
                ["tecnicoId"] = fila.TecnicoId,
                ["almacenId"] = fila.AlmacenId,
                ["movimientoId"] = movimientoId,
                ["entregaOriginalId"] = original.Id,
                ["motivo"] = fila.Motivo,
                ["condicion"] = fila.Condicion,
                ["devueltaEnVentas"] = devueltaEnVentas,
                ["dispositivoId"] = actor.DispositivoId,
            }, ct);
        await registro.EventoAsync(actor, EventosDeTaller.RefaccionDevuelta, new
        {
            entrega = fila,
            reingreso = true,
            folio = orden.Folio,
            linea = new
            {
                id = lineaId,
                autorizada = despues.Autorizada,
                consumida = despues.Consumida,
                noRequerida = despues.NoRequerida,
                cobrada = despues.Cobrada,
                estado = despues.Estado,
                version = await VersionDeLineaAsync(actor, lineaId, ct),
            },
            version = orden.Version + 1,
        }, ct);
        return Resultado.Correcto(new ReingresoRespuesta(
            reingresoId, lineaId, movimientoId, cantidad, despues.Consumida, despues.Cobrada, devueltaEnVentas, Reingresos.Tope(despues.Consumida, despues.Cobrada, devueltaEnVentas),
            EstadosDeOrden.ACamelCase(orden.Estado), orden.Version + 1));
    }

    /// <summary>
    /// Lo que VEN ya devolvió de la línea: la suma de <c>CantidadDevuelta</c> de sus líneas de documento en los cierres vigentes (buscadas por <c>documento_linea_id</c>). Cero si no hubo
    /// documento. VEN se lee por su contrato (<see cref="Ventas.Contratos.IConsultaDeDocumentos"/>), sin bloquear.
    /// </summary>
    internal async Task<decimal> DevueltaEnVentasAsync(Actor actor, Guid lineaId, CancellationToken ct)
    {
        var ligas = await sql.ListarAsync(
            "SELECT c.documento_id, cl.documento_linea_id FROM tal_cierre_linea cl JOIN tal_cierre c ON c.id = cl.cierre_id "
            + "WHERE cl.orden_linea_id = @l AND c.estado = 'vigente' AND c.documento_id IS NOT NULL AND cl.empresa_id = @e AND cl.sucursal_id = @s AND c.empresa_id = @e AND c.sucursal_id = @s",
            l => (Documento: l.GetGuid(0), Linea: l.GetGuid(1)), ct, ("@l", lineaId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        var devuelta = 0m;
        foreach (var grupo in ligas.GroupBy(x => x.Documento))
        {
            if (await documentos.ObtenerAsync(grupo.Key, ct) is not { } documento)
            {
                continue;
            }

            var deLaLinea = grupo.Select(x => x.Linea).ToHashSet();
            devuelta += documento.Lineas.Where(l => deLaLinea.Contains(l.Id)).Sum(l => l.CantidadDevuelta);
        }

        return devuelta;
    }
}
