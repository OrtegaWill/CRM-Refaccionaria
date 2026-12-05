using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compras.Contratos;
using Plataforma.Compras.Dominio;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Compras.Aplicacion;

public sealed record LineaDeCorreccionNueva(Guid? RecepcionLineaId, decimal? CantidadRecibidaCorrecta, decimal? CantidadDanadaCorrecta);

/// <summary><see cref="Version"/> es la de la compra (la que trae la recepción que la pantalla leyó).</summary>
public sealed record PeticionDeCorreccion(Guid? CorreccionId, Guid? MotivoId, IReadOnlyList<LineaDeCorreccionNueva>? Lineas, Guid? AutorizacionId, int? Version);

/// <summary>
/// Corrección de un error de captura de una recepción (SPEC-COM-001 §5.1; BR-COM-003, BR-INV-001; AC-COM-04). Nunca edita la recepción: crea una recepción correctiva con las diferencias en negativo y
/// compensa en INV cada movimiento original (la salida compensatoria va al promedio vigente y no lo cambia). Solo corrige hacia menos y no baja de lo ya devuelto. Exige la autorización
/// <c>com.recepcion.autorizar</c>, que COM valida y consume. Orden de bloqueo: la compra (<c>FOR UPDATE</c>) y después INV; todo se decide ya con la compra bloqueada.
/// </summary>
public sealed class CorregirRecepciones(
    IConexionOperacion operacion, ComandosSql sql, IConceptos conceptos, IPermisos permisos, IAutorizaciones autorizaciones, IMotivos motivos, FoliosDeCompras folios,
    IIntegracionOpcional<IMovimientosPorDocumento> movimientos, RegistroDeCambios registro, IGeneradorIdentificador identificadores, IReloj reloj, RecibirCompras recepciones)
{
    /// <summary>Tipo del catálogo de motivos que vale para corregir una recepción (SPEC-COM-001).</summary>
    public const string TipoDeMotivo = "correccionRecepcion";

    private sealed record Existente(Guid Id, Guid? CorrigeA, string Huella);

    private sealed record Diferencia(LineaOriginal Linea, decimal DiferenciaRecibida, decimal DiferenciaDanada, decimal Acumulada);

    private static string Huella(Guid correccionId, Guid recepcionId, PeticionDeCorreccion d) =>
        Utiles.Huella(
            "correccion|" + correccionId + "|" + recepcionId + "|" + d.MotivoId + "|"
            + string.Join(';', (d.Lineas ?? []).OrderBy(l => l.RecepcionLineaId).Select(l => $"{l.RecepcionLineaId}:{(l.CantidadRecibidaCorrecta is { } r ? Utiles.Texto(r) : "-")}:{(l.CantidadDanadaCorrecta is { } x ? Utiles.Texto(x) : "-")}")));

    public Task<Resultado<RecepcionDto>> CorregirAsync(SesionActual sesion, Guid recepcionId, PeticionDeCorreccion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(operacion, ct => CorregirDentroAsync(sesion, recepcionId, datos, ct), cancelacion);
    }

    private async Task<Resultado<RecepcionDto>> CorregirDentroAsync(SesionActual sesion, Guid recepcionId, PeticionDeCorreccion datos, CancellationToken ct)
    {
        if (!await permisos.TieneAsync(PermisosDeCompras.RecepcionRegistrar, ct))
        {
            return Resultado.Fallo<RecepcionDto>(ErroresCompras.PermisoDenegado());
        }

        var inv = await movimientos.ObtenerAsync(ct);
        if (inv is null)
        {
            return Resultado.Fallo<RecepcionDto>(ErroresCompras.InventariosNoDisponible());
        }

        // La compra de una recepción no cambia nunca: se lee sin bloqueo solo para saber cuál bloquear primero; todo lo demás se decide con ella bloqueada.
        var origen = (await sql.ListarAsync(
            "SELECT compra_id, tipo FROM com_recepcion WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", l => (CompraId: l.GetGuid(0), Tipo: l.GetString(1)), ct,
            ("@id", recepcionId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId))).SingleOrDefault();
        if (origen == default)
        {
            return Resultado.Fallo<RecepcionDto>(ErroresCompras.NoExiste());
        }

        var compra = await ConsultasDeCompra.BloquearAsync(sql, sesion, origen.CompraId, ct);
        if (compra is null)
        {
            return Resultado.Fallo<RecepcionDto>(ErroresCompras.NoExiste());
        }

        var errores = new List<DetalleError>();
        var correccionId = Validacion.Identificador("correccionId", datos.CorreccionId, errores);
        if (correccionId != Guid.Empty)
        {
            var existente = (await sql.ListarAsync(
                "SELECT id, corrige_a_id, huella FROM com_recepcion WHERE id = @id AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", l => new Existente(l.GetGuid(0), Lectura.GuidONulo(l, 1), l.GetString(2)), ct,
                ("@id", correccionId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId))).SingleOrDefault();
            if (existente is not null)
            {
                return existente.CorrigeA == recepcionId && existente.Huella == Huella(correccionId, recepcionId, datos)
                    ? await recepciones.ObtenerPorIdAsync(sesion, correccionId, ct)
                    : Resultado.Fallo<RecepcionDto>(ErroresCompras.RecepcionYaRegistrada(correccionId));
            }
        }

        if (origen.Tipo != "recepcion")
        {
            return Resultado.Fallo<RecepcionDto>(ErroresCompras.RecepcionNoCorregible());
        }

        if (datos.Version is null)
        {
            errores.Add(new DetalleError("version", "Es obligatoria."));
        }

        var motivoId = Validacion.Identificador("motivoId", datos.MotivoId, errores);
        if (motivoId != Guid.Empty && !await motivos.ExisteActivoDeTipoAsync(sesion.EmpresaId, motivoId, TipoDeMotivo, ct))
        {
            errores.Add(new DetalleError("motivoId", "No es un motivo activo del tipo correccionRecepcion del catálogo."));
        }

        if (datos.Lineas is not { Count: > 0 })
        {
            errores.Add(new DetalleError("lineas", "La corrección necesita al menos una línea."));
        }

        var originales = await LineasDeRecepcionBase.OriginalesAsync(sql, sesion, recepcionId, ct);
        var acumulados = await LineasDeRecepcionBase.AcumuladosAsync(sql, sesion, [.. originales.Select(o => o.Id)], ct);
        var diferencias = new List<Diferencia>();
        var topes = new List<(Guid, decimal, decimal, decimal)>();
        var acumuladasDeCompra = await recepciones.AcumuladasDeCompraAsync(sesion, compra.Id, ct);
        for (var i = 0; i < (datos.Lineas?.Count ?? 0); i++)
        {
            var l = datos.Lineas![i];
            var lineaId = Validacion.Identificador($"lineas[{i}].recepcionLineaId", l.RecepcionLineaId, errores);
            var correctaR = Validacion.CantidadNoNegativa($"lineas[{i}].cantidadRecibidaCorrecta", l.CantidadRecibidaCorrecta, errores);
            var correctaD = Validacion.CantidadNoNegativa($"lineas[{i}].cantidadDanadaCorrecta", l.CantidadDanadaCorrecta, errores);
            var linea = originales.FirstOrDefault(o => o.Id == lineaId);
            if (lineaId != Guid.Empty && linea is null)
            {
                errores.Add(new DetalleError($"lineas[{i}].recepcionLineaId", "No es una línea de esta recepción."));
                continue;
            }

            if (linea is null || errores.Count > 0)
            {
                continue;
            }

            var a = acumulados[linea.Id];
            var actualR = linea.Recibida + a.CorregidaRecibida;
            var actualD = linea.Danada + a.CorregidaDanada;
            if (correctaR > actualR || correctaD > actualD)
            {
                errores.Add(new DetalleError($"lineas[{i}]", "Solo se corrige hacia menos: para recibir más, una recepción nueva."));
                continue;
            }

            // BR-COM-003: lo correcto no baja de lo que ya se devolvió.
            if (correctaR < a.DevueltaVendible || correctaD < a.DevueltaDanada)
            {
                // Las cifras son las de la condición que falló: lo vendible o, si no, lo dañado.
                var (recibida, devuelta) = correctaR < a.DevueltaVendible ? (actualR, a.DevueltaVendible) : (actualD, a.DevueltaDanada);
                topes.Add((linea.Id, recibida, devuelta, recibida - devuelta));
                continue;
            }

            if (correctaR < actualR || correctaD < actualD)
            {
                diferencias.Add(new Diferencia(linea, actualR - correctaR, actualD - correctaD, acumuladasDeCompra.GetValueOrDefault(linea.CompraLineaId)));
            }
        }

        if (errores.Count == 0 && datos.Lineas?.Select(l => l.RecepcionLineaId).Distinct().Count() != datos.Lineas?.Count)
        {
            errores.Add(new DetalleError("lineas", "Una línea viene repetida."));
        }

        if (errores.Count == 0 && topes.Count == 0 && diferencias.Count == 0)
        {
            errores.Add(new DetalleError("lineas", "La corrección no cambia ninguna cantidad."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<RecepcionDto>(ErroresCompras.DatosInvalidos(errores));
        }

        if (topes.Count > 0)
        {
            return Resultado.Fallo<RecepcionDto>(ErroresCompras.TopeDeDevolucion(topes));
        }

        if (datos.Version != compra.Version)
        {
            return Resultado.Fallo<RecepcionDto>(ErroresCompras.VersionObsoleta());
        }

        // La autorización se valida y se consume aquí, ligada a esta corrección y a lo que corrige (nunca a otra).
        var huella = Huella(correccionId, recepcionId, datos);
        var totalCorregido = diferencias.Sum(d => d.DiferenciaRecibida + d.DiferenciaDanada);
        var detalles = await DetallesDeExcedente.ArmarAsync(conceptos, sesion.EmpresaId, compra.Folio, diferencias.Select(d => (d.Linea.ConceptoId, d.DiferenciaRecibida + d.DiferenciaDanada)), ct, "-", "Compra");
        var autorizada = await autorizaciones.ExigirAsync(
            new PeticionDeAutorizacion(
                PermisosDeCompras.RecepcionAutorizar, "com.recepcion", Utiles.IdentificadorDe("com.recepcion.correccion|" + huella), totalCorregido, UnidadDeValor.Cantidad, 0m, true,
                datos.AutorizacionId, null, "Corregir una recepción", detalles),
            ct);
        if (!autorizada.EsCorrecto)
        {
            return Resultado.Fallo<RecepcionDto>(autorizada.Error!);
        }

        // INV: se compensa cada movimiento original por la diferencia, en orden estable de concepto para no cruzar bloqueos.
        var movimientosPorLinea = new Dictionary<(Guid Linea, bool Danada), Guid>();
        foreach (var d in diferencias.OrderBy(d => d.Linea.ConceptoId).ThenBy(d => d.Linea.Id))
        {
            if (d.DiferenciaRecibida > 0m && d.Linea.Movimiento is { } m)
            {
                var r = await inv.CompensarAsync(m, new OrigenDocumento(OrigenesDeCompras.Correccion, correccionId, d.Linea.Id), TiposDeMovimientoCompra.SalidaCorreccion, d.DiferenciaRecibida, ct);
                if (!r.EsCorrecto)
                {
                    return Resultado.Fallo<RecepcionDto>(Traducir(r.Error!, d.Linea.Id));
                }

                movimientosPorLinea[(d.Linea.Id, false)] = r.Valor.MovimientoId;
            }

            if (d.DiferenciaDanada > 0m && d.Linea.MovimientoDanados is { } md)
            {
                var r = await inv.CompensarAsync(md, new OrigenDocumento(OrigenesDeCompras.CorreccionDanada, correccionId, d.Linea.Id), TiposDeMovimientoCompra.SalidaCorreccion, d.DiferenciaDanada, ct);
                if (!r.EsCorrecto)
                {
                    return Resultado.Fallo<RecepcionDto>(Traducir(r.Error!, d.Linea.Id));
                }

                movimientosPorLinea[(d.Linea.Id, true)] = r.Valor.MovimientoId;
            }
        }

        var folio = await folios.SiguienteAsync(sesion.SucursalId, FoliosDeCompras.Recepcion, ct);
        if (!folio.EsCorrecto)
        {
            return Resultado.Fallo<RecepcionDto>(folio.Error!);
        }

        var actor = Actor.De(sesion);
        var ahora = Utiles.Truncar(reloj.Ahora);
        var almacenId = originales[0].AlmacenId;
        _ = await sql.EjecutarAsync(
            "INSERT INTO com_recepcion (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, compra_id, tipo, corrige_a_id, almacen_id, motivo_id, autorizacion_id, huella, " + Utiles.ColumnasDeCreacion + ") "
            + "VALUES (@id, @e, @s, @fs, @fn, @folio, @c, 'correccion', @o, @a, @mot, @aut, @h, " + Utiles.ValoresDeCreacion + ")",
            ct,
            Utiles.Origen(actor, ahora).Con(
                ("@id", correccionId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@fs", folio.Valor.Prefijo), ("@fn", folio.Valor.Numero), ("@folio", folio.Valor.Texto), ("@c", compra.Id),
                ("@o", recepcionId), ("@a", almacenId), ("@mot", motivoId), ("@aut", autorizada.Valor), ("@h", huella)));

        var costosCorregidos = new List<Guid>();
        var lineasDelEvento = new List<object>();
        foreach (var d in diferencias)
        {
            var nuevaLinea = identificadores.Nuevo();
            var l = d.Linea;
            var acumulada = d.Acumulada - d.DiferenciaRecibida;
            _ = await sql.EjecutarAsync(
                "INSERT INTO com_recepcion_linea (id, empresa_id, sucursal_id, recepcion_id, compra_linea_id, recepcion_linea_origen_id, cantidad_recibida, cantidad_danada, costo_unitario, movimiento_id, movimiento_danados_id, "
                + "almacen_danados_id, exceso, acumulada_resultante, costo_promedio_resultante, autorizacion_id, creado_en) VALUES (@id, @e, @s, @r, @cl, @o, @rec, @dan, @k, @m, @md, @ad, 0, @acu, NULL, @aut, @ahora)",
                ct,
                ("@id", nuevaLinea), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@r", correccionId), ("@cl", l.CompraLineaId), ("@o", l.Id), ("@rec", -d.DiferenciaRecibida), ("@dan", -d.DiferenciaDanada),
                ("@k", l.Costo), ("@m", movimientosPorLinea.TryGetValue((l.Id, false), out var m) ? m : null), ("@md", movimientosPorLinea.TryGetValue((l.Id, true), out var md) ? md : null),
                ("@ad", l.AlmacenDanados), ("@acu", acumulada), ("@aut", autorizada.Valor), ("@ahora", ahora));
            if (d.DiferenciaRecibida > 0m)
            {
                var historial = await sql.ListarAsync(
                    "SELECT id FROM com_costo_historial WHERE recepcion_linea_id = @l AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", x => x.GetGuid(0), ct, ("@l", l.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                _ = await sql.EjecutarAsync("UPDATE com_costo_historial SET corregido = 1 WHERE recepcion_linea_id = @l AND empresa_id = @e AND sucursal_id = @s", ct, ("@l", l.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                costosCorregidos.AddRange(historial);
            }

            lineasDelEvento.Add(new
            {
                recepcionLineaId = nuevaLinea,
                recepcionLineaOrigenId = l.Id,
                compraLineaId = l.CompraLineaId,
                conceptoId = l.ConceptoId,
                cantidadRecibida = -d.DiferenciaRecibida,
                cantidadDanada = -d.DiferenciaDanada,
                costoUnitario = l.Costo,
                movimientoId = movimientosPorLinea.TryGetValue((l.Id, false), out var m1) ? m1 : (Guid?)null,
                movimientoDanadosId = movimientosPorLinea.TryGetValue((l.Id, true), out var m2) ? m2 : (Guid?)null,
                exceso = 0m,
                autorizacionId = autorizada.Valor,
                costoHistorialId = (Guid?)null,
            });
        }

        // El recibido de la compra baja: el estado se deriva de nuevo (una compra cerrada o cancelada conserva el suyo).
        var lineasDeCompra = await ConsultasDeCompra.LineasAsync(sql, sesion, compra.Id, ct);
        var nuevas = await recepciones.AcumuladasDeCompraAsync(sesion, compra.Id, ct);
        var estado = compra.Estado is ReglasDeCompra.Cerrada or ReglasDeCompra.Cancelada
            ? compra.Estado
            : ReglasDeCompra.EstadoDerivado(true, lineasDeCompra.Select(c => ReglasDeCompra.Pendiente(c.Cantidad, nuevas.GetValueOrDefault(c.Id))));
        _ = await sql.EjecutarAsync(
            "UPDATE com_compra SET estado = @est, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(("@est", estado), ("@id", compra.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));

        await registro.BitacoraAsync(
            "com_recepcion", correccionId, "corregir", null,
            new Dictionary<string, object?>
            {
                ["folio"] = folio.Valor.Texto,
                ["recepcionOrigenId"] = recepcionId,
                ["compraId"] = compra.Id,
                ["motivoId"] = motivoId,
                ["lineas"] = diferencias.Count,
                ["piezasCorregidas"] = totalCorregido,
                ["estadoCompra"] = estado,
            },
            ct, autorizada.Valor);
        await registro.EventoAsync(
            actor, EventosDeCompras.RecepcionCorregida,
            new
            {
                recepcionId = correccionId,
                folio = folio.Valor.Texto,
                folioSerie = folio.Valor.Prefijo,
                folioNumero = folio.Valor.Numero,
                tipo = "correccion",
                recepcionOrigenId = recepcionId,
                compraId = compra.Id,
                proveedorId = compra.ProveedorId,
                almacenId,
                observaciones = (string?)null,
                motivoId,
                autorizacionId = autorizada.Valor,
                creadoEn = ahora,
                lineas = lineasDelEvento,
                costosCorregidos,
                compra = new { estado, version = compra.Version + 1 },
            },
            ct);
        return await recepciones.ObtenerPorIdAsync(sesion, correccionId, ct);
    }

    /// <summary>BR-INV-006 de una compensación es «la corrección dejaría la existencia debajo de cero»: no hay autorización de negativo en una corrección.</summary>
    private static ErrorRegla Traducir(ErrorRegla error, Guid recepcionLineaId) =>
        error.Codigo == "inv.compensacion.afecta_reservas" ? ErroresCompras.CorreccionAfectaReservas(error.Datos, recepcionLineaId)
        : error.Codigo == "BR-INV-006"
            ? ErroresCompras.SinExistenciaParaCorregir(error.Datos is { } d && d.TryGetValue("disponible", out var v) && v is decimal disp ? disp : 0m, recepcionLineaId)
            : error;
}
