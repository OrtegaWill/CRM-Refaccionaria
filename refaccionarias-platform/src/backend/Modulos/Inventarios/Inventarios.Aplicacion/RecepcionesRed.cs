using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Inventarios.Dominio;

namespace Plataforma.Inventarios.Aplicacion;

/// <summary><c>AlmacenId</c> solo hace falta si el traspaso entrante aún no tiene almacén (no vino de una solicitud ni hubo recepción antes). <c>RecepcionId</c> (opcional) es el identificador de la terminal (IT-167).</summary>
public sealed record PeticionDeRecepcionRed(Guid? RecepcionId, Guid? AlmacenId, IReadOnlyList<LineaARecibir>? Lineas, int? Version);

/// <summary>
/// Recibir en el destino un traspaso que otra sucursal envió (SPEC-INV-003 §5.1 y §6.5, RP-INV-03, 05 y 06; IT-459). Se puede recibir varias veces: cada entrega es una <c>inv_recepcion_red</c> con una
/// <c>entrada_traspaso</c> por línea, **al costo de envío del origen** (nunca el costo vigente del destino), por lo recibido en buen estado; lo dañado no entra a inventario y sí resta del tránsito. El tránsito
/// del destino es derivado de las líneas del entrante (D-T06): <c>inv_saldo.en_transito</c> no se toca (BR-INV-002). Publica <c>inv.traspaso.recibido</c> en la misma transacción para que el origen lo refleje.
/// Orden de bloqueos: entrante, sus líneas, y después el libro (<c>inv_costo</c>, <c>inv_saldo</c> por identificador ascendente).
/// </summary>
public sealed class AdministrarRecepcionesRed(
    IConexionOperacion operacion, ComandosSql sql, LibroDeMovimientos libro, RegistroDeCambios registro, ConsultarTraspasosEntrantes consulta, IGeneradorIdentificador identificadores, IReloj reloj)
{
    private sealed record Entrante(Guid Id, Guid Origen, string Folio, Guid? Almacen, string Estado, int Version);

    private sealed record Linea(Guid Id, Guid ConceptoId, decimal Enviada, decimal Recibida, decimal Danada, decimal Costo);

    public Task<Resultado<TraspasoEntranteDto>> RecibirAsync(SesionActual sesion, Guid id, PeticionDeRecepcionRed datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                var errores = new List<DetalleError>();
                if (datos.Version is null)
                {
                    errores.Add(new DetalleError("version", "Es obligatoria."));
                }

                Validacion.IdentificadorDeTerminal("recepcionId", datos.RecepcionId, errores);
                Validacion.IdentificadorDeTerminal("almacenId", datos.AlmacenId, errores);
                var recepcion = new List<(Guid Linea, decimal Buena, decimal Danada)>();
                for (var i = 0; i < (datos.Lineas?.Count ?? 0); i++)
                {
                    var l = datos.Lineas![i];
                    if (l.LineaId is null)
                    {
                        errores.Add(new DetalleError($"lineas[{i}].lineaId", "Es obligatorio."));
                        continue;
                    }

                    if (recepcion.Any(r => r.Linea == l.LineaId))
                    {
                        errores.Add(new DetalleError($"lineas[{i}].lineaId", "La línea está repetida."));
                        continue;
                    }

                    var buena = Validacion.CantidadNoNegativa($"lineas[{i}].cantidadRecibida", l.CantidadRecibida, errores);
                    var danada = l.CantidadDanada is null ? 0m : Validacion.CantidadNoNegativa($"lineas[{i}].cantidadDanada", l.CantidadDanada, errores);
                    recepcion.Add((l.LineaId.Value, buena, danada));
                }

                if (datos.Lineas is not { Count: > 0 })
                {
                    errores.Add(new DetalleError("lineas", "Es obligatoria."));
                }
                else if (errores.Count == 0 && recepcion.All(r => r.Buena == 0 && r.Danada == 0))
                {
                    errores.Add(new DetalleError("lineas", "No hay nada que recibir."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<TraspasoEntranteDto>(ErroresInventarios.DatosInvalidos(errores));
                }

                // Igual que el traspaso y el ajuste (IT-167): el reenvío con otra clave de idempotencia no recibe dos veces.
                if (datos.RecepcionId is { } repetida && await ExisteRecepcionAsync(sesion, repetida, string.Empty, ct))
                {
                    return Resultado.Fallo<TraspasoEntranteDto>(ErroresInventarios.RecepcionYaRegistrada());
                }

                var actor = Actor.De(sesion);
                var t = await sql.PrimeroAsync(
                    "SELECT id, sucursal_origen_id, folio_origen, almacen_destino_id, estado, version FROM inv_traspaso_entrante WHERE id = @id AND empresa_id = @e AND sucursal_id = @s FOR UPDATE",
                    l => new Entrante(l.GetGuid(0), l.GetGuid(1), l.GetString(2), Lectura.GuidONulo(l, 3), l.GetString(4), l.GetInt32(5)), ct,
                    ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                if (t is null)
                {
                    // El evento de envío no ha llegado (§8). Una sucursal no distingue esto de un traspaso ajeno: ambos dan lo mismo.
                    return Resultado.Fallo<TraspasoEntranteDto>(ErroresInventarios.TraspasoAunNoLlega());
                }

                if (t.Version != datos.Version)
                {
                    return Resultado.Fallo<TraspasoEntranteDto>(ErroresInventarios.VersionObsoleta());
                }

                if (t.Estado is not ("enviado" or "recibido_parcial"))
                {
                    return Resultado.Fallo<TraspasoEntranteDto>(ErroresInventarios.TraspasoTransicion());
                }

                // El almacén: el que ya tiene el entrante o, la primera vez, el que elige quien recibe (D-T06).
                Guid almacen;
                if (t.Almacen is { } fijado)
                {
                    if (datos.AlmacenId is { } otro && otro != fijado)
                    {
                        return Resultado.Fallo<TraspasoEntranteDto>(ErroresInventarios.DatoInvalido("almacenId", "El traspaso ya tiene su almacén de destino."));
                    }

                    almacen = fijado;
                }
                else
                {
                    if (datos.AlmacenId is not { } elegido)
                    {
                        return Resultado.Fallo<TraspasoEntranteDto>(ErroresInventarios.DatoInvalido("almacenId", "Es obligatorio: el traspaso no trae almacén de destino."));
                    }

                    if (await sql.ContarAsync("SELECT COUNT(*) FROM inv_almacen WHERE id = @a AND empresa_id = @e AND sucursal_id = @s AND activo = 1", ct, ("@a", elegido), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) != 1)
                    {
                        return Resultado.Fallo<TraspasoEntranteDto>(ErroresInventarios.NoExiste());
                    }

                    almacen = elegido;
                }

                var lineas = (await sql.ListarAsync(
                    "SELECT id, concepto_id, cantidad_enviada, cantidad_recibida, cantidad_danada, costo_envio FROM inv_traspaso_entrante_linea WHERE traspaso_entrante_id = @t AND empresa_id = @e AND sucursal_id = @s FOR UPDATE",
                    l => new Linea(l.GetGuid(0), l.GetGuid(1), l.GetDecimal(2), l.GetDecimal(3), l.GetDecimal(4), l.GetDecimal(5)), ct, ("@t", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)))
                    .ToDictionary(l => l.Id);
                foreach (var (lineaId, buena, danada) in recepcion)
                {
                    if (!lineas.TryGetValue(lineaId, out var l))
                    {
                        return Resultado.Fallo<TraspasoEntranteDto>(ErroresInventarios.DatoInvalido("lineas", "Hay una línea que no es del traspaso."));
                    }

                    // RP-INV-05: lo recibido más lo dañado, acumulado, no pasa de lo enviado.
                    if (l.Recibida + l.Danada + buena + danada > l.Enviada)
                    {
                        return Resultado.Fallo<TraspasoEntranteDto>(ErroresInventarios.TraspasoRecibidoMayorEnviado());
                    }
                }

                var unidad = libro.Nueva(actor);
                var bloqueo = await unidad.BloquearAsync(recepcion.Where(r => r.Buena > 0).Select(r => (lineas[r.Linea].ConceptoId, almacen)), true, ct);
                if (!bloqueo.EsCorrecto)
                {
                    return Resultado.Fallo<TraspasoEntranteDto>(bloqueo.Error!);
                }

                var recepcionId = datos.RecepcionId ?? identificadores.Nuevo();
                var ahora = Utiles.Truncar(reloj.Ahora);
                try
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO inv_recepcion_red (id, empresa_id, sucursal_id, traspaso_entrante_id, almacen_id, recibido_por, recibido_en, " + Utiles.ColumnasDeCreacion + ") VALUES (@id, @e, @s, @t, @a, @u, @ahora, " + Utiles.ValoresDeCreacion + ")",
                        ct, Utiles.Origen(actor, ahora).Con(("@id", recepcionId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@t", id), ("@a", almacen)));
                }
                catch (Exception ex) when (datos.RecepcionId is not null && Utiles.EsLlavePrimaria(ex))
                {
                    return Resultado.Fallo<TraspasoEntranteDto>(
                        await ExisteRecepcionAsync(sesion, recepcionId, " FOR SHARE", ct) ? ErroresInventarios.RecepcionYaRegistrada() : ErroresInventarios.IdentificadorNoUtilizable("recepcionId"));
                }

                foreach (var (lineaId, buena, danada) in recepcion)
                {
                    var l = lineas[lineaId];
                    var lineaDeRecepcion = identificadores.Nuevo();
                    Guid? movimiento = null;
                    if (buena > 0)
                    {
                        var aplicado = await unidad.AplicarAsync(
                            new SolicitudDeMovimiento
                            {
                                Origen = new OrigenDocumento(OrigenesDeInventario.RecepcionDeTraspaso, id, lineaDeRecepcion),
                                Tipo = TiposDeMovimiento.EntradaTraspaso,
                                Sentido = 1,
                                ConceptoId = l.ConceptoId,
                                AlmacenId = almacen,
                                Cantidad = buena,

                                // RP-INV-03: la entrada usa el costo con que salió del origen, no el costo vigente del destino.
                                CostoUnitario = l.Costo,
                            },
                            ct);
                        if (!aplicado.EsCorrecto)
                        {
                            return Resultado.Fallo<TraspasoEntranteDto>(aplicado.Error!);
                        }

                        movimiento = aplicado.Valor.Resultado.MovimientoId;
                    }

                    _ = await sql.EjecutarAsync(
                        "INSERT INTO inv_recepcion_red_linea (id, empresa_id, sucursal_id, recepcion_id, traspaso_entrante_linea_id, concepto_id, cantidad_recibida, cantidad_danada, movimiento_id, creado_en) "
                        + "VALUES (@i, @e, @s, @r, @l, @c, @b, @d, @m, @ahora)", ct,
                        ("@i", lineaDeRecepcion), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@r", recepcionId), ("@l", l.Id), ("@c", l.ConceptoId), ("@b", buena), ("@d", danada), ("@m", movimiento), ("@ahora", ahora));
                    _ = await sql.EjecutarAsync(
                        "UPDATE inv_traspaso_entrante_linea SET cantidad_recibida = cantidad_recibida + @b, cantidad_danada = cantidad_danada + @d WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", ct,
                        ("@b", buena), ("@d", danada), ("@id", l.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                }

                await unidad.GuardarAsync(ct);
                var completo = lineas.Values.All(l =>
                {
                    var (b, d) = recepcion.Where(r => r.Linea == l.Id).Aggregate((0m, 0m), (a, r) => (a.Item1 + r.Buena, a.Item2 + r.Danada));
                    return l.Recibida + l.Danada + b + d >= l.Enviada;
                });
                var estado = completo ? "recibido" : "recibido_parcial";
                _ = await sql.EjecutarAsync(
                    "UPDATE inv_traspaso_entrante SET estado = @est, almacen_destino_id = @a, actualizado_en = @ahora, version = version + 1 WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", ct,
                    Utiles.Origen(actor, ahora).Con(("@est", estado), ("@a", almacen), ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
                await registro.BitacoraAsync(
                    "inv_traspaso_entrante", id, "recibir", new Dictionary<string, object?> { ["estado"] = t.Estado },
                    new Dictionary<string, object?> { ["estado"] = estado, ["recepcionId"] = recepcionId, ["recibido"] = recepcion.Sum(r => r.Buena), ["danado"] = recepcion.Sum(r => r.Danada) }, ct);
                await registro.EventoAsync(actor, EventosDeInventarios.TraspasoRecibido, await CargaAsync(sesion, t, recepcionId, almacen, estado, ahora, ct), ct);
                return await consulta.ObtenerAsync(sesion, id, ct);
            },
            cancelacion);
    }

    private async Task<bool> ExisteRecepcionAsync(SesionActual sesion, Guid id, string candado, CancellationToken ct) =>
        await sql.ContarAsync("SELECT COUNT(*) FROM inv_recepcion_red WHERE id = @id AND empresa_id = @e AND sucursal_id = @s" + candado, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) > 0;

    /// <summary>La carga congelada de <c>inv.traspaso.recibido</c> (IT-452), leída de lo ya guardado en la transacción: solo las líneas de esta entrega, con lo de ella y lo acumulado.</summary>
    private async Task<CargaTraspasoRecibidoRed> CargaAsync(SesionActual sesion, Entrante t, Guid recepcionId, Guid almacen, string estado, DateTimeOffset ahora, CancellationToken ct)
    {
        var lineas = await sql.ListarAsync(
            "SELECT e.id, e.concepto_id, r.cantidad_recibida, r.cantidad_danada, e.cantidad_recibida, e.cantidad_danada, r.id, r.movimiento_id FROM inv_recepcion_red_linea r JOIN inv_traspaso_entrante_linea e ON e.id = r.traspaso_entrante_linea_id "
            + "WHERE r.recepcion_id = @r AND r.empresa_id = @e AND r.sucursal_id = @s ORDER BY e.id",
            l => new LineaDeTraspasoRecibido(l.GetGuid(0), l.GetGuid(1), Utiles.Cuatro(l.GetDecimal(2)), Utiles.Cuatro(l.GetDecimal(3)), Utiles.Cuatro(l.GetDecimal(4)), Utiles.Cuatro(l.GetDecimal(5)),
                l.GetGuid(6), Lectura.GuidONulo(l, 7)), ct,
            ("@r", recepcionId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return new CargaTraspasoRecibidoRed(t.Id, recepcionId, t.Origen, Nombres.Camel(estado), ahora, lineas, almacen);
    }
}
