using System.Data.Common;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Inventarios.Dominio;

namespace Plataforma.Inventarios.Aplicacion;

public sealed record LineaDeTraspasoDto(
    Guid Id, Guid ConceptoId, string Codigo, string Nombre, decimal CantidadSolicitada, decimal CantidadEnviada, decimal CantidadRecibida, decimal CantidadDanada, decimal Diferencia);

public sealed record TraspasoDto(
    Guid Id, string Folio, Guid AlmacenOrigenId, Guid? AlmacenDestinoId, Guid? SucursalDestinoId, Guid? SolicitudId, string Estado, string? Motivo, PersonaDto SolicitadoPor, PersonaDto? AutorizadoPor, PersonaDto? EnviadoPor,
    DateTimeOffset? EnviadoEn, DateTimeOffset? CerradoEn, Guid? AjusteId, IReadOnlyList<LineaDeTraspasoDto> Lineas, int Version);

public sealed record LineaDeTraspasoNueva(Guid? ConceptoId, decimal? Cantidad);

/// <summary><c>TraspasoId</c> (opcional) es el identificador que genera la terminal y pasa a ser el del documento: con él se evita duplicar un envío sin respuesta (IT-167).</summary>
public sealed record PeticionDeTraspaso(Guid? AlmacenOrigenId, Guid? AlmacenDestinoId, string? Motivo, IReadOnlyList<LineaDeTraspasoNueva>? Lineas, Guid? TraspasoId = null, Guid? SucursalDestinoId = null, Guid? SolicitudId = null);

public sealed record LineaAEnviar(Guid? LineaId, decimal? Cantidad);

public sealed record PeticionDeEnvio(IReadOnlyList<LineaAEnviar>? Lineas, int? Version);

public sealed record LineaARecibir(Guid? LineaId, decimal? CantidadRecibida, decimal? CantidadDanada);

public sealed record PeticionDeRecepcion(IReadOnlyList<LineaARecibir>? Lineas, int? Version);

public sealed record PeticionDeAccionDeTraspaso(string? Motivo, int? Version);

/// <summary>`Destino`: «almacen» solo los traspasos entre almacenes de la sucursal; «sucursal» solo los que van a otra sucursal (IT-456); nulo, todos.</summary>
public sealed record FiltroDeTraspasos(string? Estado, Guid? AlmacenOrigenId, Guid? AlmacenDestinoId, DateTimeOffset? Desde, DateTimeOffset? Hasta, string? Destino = null);

/// <summary>
/// Traspasos entre almacenes de la sucursal (SPEC-INV-002 §5.1, BR-INV-007). Autorizar no reserva (DEC-122 punto 7): la disponibilidad se valida al enviar, que genera la salida del origen y
/// suma al tránsito del destino. Cada recepción es incremental: genera la entrada en buen estado al costo con que salió y resta del tránsito. Cerrar con diferencia exige motivo, libera el
/// tránsito que no llegó y crea un ajuste por autorizar. El costo viaja con la mercancía (SC-013).
/// </summary>
public sealed class AdministrarTraspasos(
    IConexionOperacion operacion, ComandosSql sql, IConceptos conceptos, IUsuarios usuarios, ISucursales sucursales, FoliosDeInventarios folios, IPermisos permisos, LibroDeMovimientos libro, RegistroDeCambios registro,
    IGeneradorIdentificador identificadores, IReloj reloj)
{
    private const string Seleccion =
        "SELECT id, folio, almacen_origen_id, almacen_destino_id, estado, motivo, solicitado_por, autorizado_por, enviado_por, enviado_en, cerrado_en, ajuste_id, version, sucursal_destino_id, solicitud_id FROM inv_traspaso t ";

    private sealed record Fila(
        Guid Id, string Folio, Guid Origen, Guid? Destino, string Estado, string? Motivo, Guid SolicitadoPor, Guid? AutorizadoPor, Guid? EnviadoPor, DateTimeOffset? EnviadoEn, DateTimeOffset? CerradoEn, Guid? AjusteId, int Version,
        Guid? SucursalDestino, Guid? SolicitudId);

    private static Fila Mapa(DbDataReader l) => new(
        l.GetGuid(0), l.GetString(1), l.GetGuid(2), Lectura.GuidONulo(l, 3), l.GetString(4), Lectura.TextoONulo(l, 5), l.GetGuid(6), Lectura.GuidONulo(l, 7), Lectura.GuidONulo(l, 8), Lectura.FechaONula(l, 9),
        Lectura.FechaONula(l, 10), Lectura.GuidONulo(l, 11), l.GetInt32(12), Lectura.GuidONulo(l, 13), Lectura.GuidONulo(l, 14));

    private sealed record CopiaDeSolicitud(string Estado, Guid Destino);

    private sealed record LineaFila(Guid Id, Guid ConceptoId, decimal Solicitada, decimal Enviada, decimal Recibida, decimal Danada, decimal Liberada, decimal? Costo);

    private const string SeleccionDeLinea = "SELECT id, concepto_id, cantidad_solicitada, cantidad_enviada, cantidad_recibida, cantidad_danada, cantidad_liberada, costo_envio FROM inv_traspaso_linea ";

    private static LineaFila MapaDeLinea(DbDataReader l) =>
        new(l.GetGuid(0), l.GetGuid(1), l.GetDecimal(2), l.GetDecimal(3), l.GetDecimal(4), l.GetDecimal(5), l.GetDecimal(6), Lectura.DecimalONulo(l, 7));

    private static string DeBaseAApi(string estado) => Nombres.Camel(estado);

    private async Task<bool> PuedeLeerAsync(CancellationToken ct) =>
        await permisos.TieneAsync(PermisosDeInventarios.TraspasoSolicitar, ct) || await permisos.TieneAsync(PermisosDeInventarios.TraspasoAutorizar, ct) || await permisos.TieneAsync(PermisosDeInventarios.TraspasoRecibir, ct);

    private async Task<TraspasoDto> ComoDtoAsync(SesionActual sesion, Fila f, CancellationToken ct)
    {
        var lineas = await sql.ListarAsync(SeleccionDeLinea + "WHERE traspaso_id = @t AND empresa_id = @e AND sucursal_id = @s ORDER BY creado_en, id", MapaDeLinea, ct, ("@t", f.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        var nombres = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, [.. lineas.Select(l => l.ConceptoId).Distinct()], ct);
        var personas = await usuarios.ObtenerAsync(new[] { f.SolicitadoPor, f.AutorizadoPor, f.EnviadoPor }.OfType<Guid>(), ct);
        return new TraspasoDto(
            f.Id, f.Folio, f.Origen, f.Destino, f.SucursalDestino, f.SolicitudId, DeBaseAApi(f.Estado), f.Motivo, Nombres.Persona(personas, f.SolicitadoPor), Nombres.PersonaONula(personas, f.AutorizadoPor), Nombres.PersonaONula(personas, f.EnviadoPor),
            f.EnviadoEn, f.CerradoEn, f.AjusteId,
            [.. lineas.Where(l => nombres.ContainsKey(l.ConceptoId)).Select(l => new LineaDeTraspasoDto(
                l.Id, l.ConceptoId, nombres[l.ConceptoId].Codigo, nombres[l.ConceptoId].Nombre, l.Solicitada, l.Enviada, l.Recibida, l.Danada, l.Enviada - l.Recibida))],
            f.Version);
    }

    private async Task<Resultado<TraspasoDto>> ObtenerInternoAsync(SesionActual sesion, Guid id, CancellationToken ct)
    {
        var f = await sql.PrimeroAsync(Seleccion + "WHERE t.id = @id AND t.empresa_id = @e AND t.sucursal_id = @s", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return f is null ? Resultado.Fallo<TraspasoDto>(ErroresInventarios.NoExiste()) : Resultado.Correcto(await ComoDtoAsync(sesion, f, ct));
    }

    public async Task<Resultado<TraspasoDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return await PuedeLeerAsync(ct) ? await ObtenerInternoAsync(sesion, id, ct) : Resultado.Fallo<TraspasoDto>(ErroresInventarios.PermisoDenegado());
    }

    public async Task<Resultado<PaginaDeDatos<TraspasoDto>>> ListarAsync(SesionActual sesion, FiltroDeTraspasos filtro, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        if (!await PuedeLeerAsync(ct))
        {
            return Resultado.Fallo<PaginaDeDatos<TraspasoDto>>(ErroresInventarios.PermisoDenegado());
        }

        var estado = filtro.Estado is null ? null : Nombres.Serpiente(filtro.Estado);
        if (estado is not null and not ("solicitado" or "autorizado" or "rechazado" or "enviado" or "recibido_parcial" or "recibido" or "cerrado"))
        {
            return Resultado.Fallo<PaginaDeDatos<TraspasoDto>>(ErroresInventarios.DatoInvalido("estado", "Estado no válido."));
        }

        if (filtro.Destino is not (null or "almacen" or "sucursal"))
        {
            return Resultado.Fallo<PaginaDeDatos<TraspasoDto>>(ErroresInventarios.DatoInvalido("destino", "Destino no válido: almacen o sucursal."));
        }

        // El destino se distingue en la consulta para que el total cuente lo mismo que se lista.
        const string Filtro =
            " WHERE t.empresa_id = @e AND t.sucursal_id = @s AND (@est IS NULL OR t.estado = @est) AND (@o IS NULL OR t.almacen_origen_id = @o) AND (@d IS NULL OR t.almacen_destino_id = @d) "
            + "AND (@desde IS NULL OR t.solicitado_en >= @desde) AND (@hasta IS NULL OR t.solicitado_en <= @hasta) "
            + "AND (@tipo IS NULL OR (@tipo = 'sucursal' AND t.sucursal_destino_id IS NOT NULL) OR (@tipo = 'almacen' AND t.sucursal_destino_id IS NULL))";
        (string, object?)[] p =
        [
            ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@est", estado), ("@o", filtro.AlmacenOrigenId), ("@d", filtro.AlmacenDestinoId), ("@tipo", filtro.Destino),
            ("@desde", filtro.Desde is { } a ? Utiles.Truncar(a) : null), ("@hasta", filtro.Hasta is { } b ? Utiles.Truncar(b) : null),
        ];
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM inv_traspaso t" + Filtro, ct, p);
        var filas = await sql.ListarAsync(Seleccion + Filtro + " ORDER BY t.solicitado_en DESC, t.id DESC LIMIT @n OFFSET @o2", Mapa, ct, [.. p, ("@n", pagina.Tamano), ("@o2", pagina.Saltar)]);
        var datos = new List<TraspasoDto>();
        foreach (var f in filas)
        {
            datos.Add(await ComoDtoAsync(sesion, f, ct));
        }

        return Resultado.Correcto(new PaginaDeDatos<TraspasoDto>(datos, pagina.Pagina, pagina.Tamano, total));
    }

    // ---- solicitar ----

    public Task<Resultado<TraspasoDto>> SolicitarAsync(SesionActual sesion, PeticionDeTraspaso datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                var errores = new List<DetalleError>();
                if (datos.AlmacenOrigenId is null)
                {
                    errores.Add(new DetalleError("almacenOrigenId", "Es obligatorio."));
                }

                // A otra sucursal (directo o desde una solicitud) no hay almacén de destino: lo elige quien recibe (SPEC-INV-003 §5.1, D-T08).
                var aSucursal = datos.SucursalDestinoId is not null || datos.SolicitudId is not null;
                if (aSucursal && datos.AlmacenDestinoId is not null)
                {
                    errores.Add(new DetalleError("almacenDestinoId", "No se envía junto con sucursalDestinoId o solicitudId."));
                }
                else if (!aSucursal && datos.AlmacenDestinoId is null)
                {
                    errores.Add(new DetalleError("almacenDestinoId", "Es obligatorio."));
                }

                if (datos.SolicitudId is not null && datos.Lineas is { Count: > 0 })
                {
                    errores.Add(new DetalleError("lineas", "Con solicitudId las líneas son las de la solicitud."));
                }

                var motivo = Validacion.TextoOpcional("motivo", datos.Motivo, 500, errores);
                Validacion.IdentificadorDeTerminal("traspasoId", datos.TraspasoId, errores);
                var lineas = new List<(Guid Concepto, decimal Cantidad)>();
                for (var i = 0; i < (datos.Lineas?.Count ?? 0); i++)
                {
                    var l = datos.Lineas![i];
                    if (l.ConceptoId is null)
                    {
                        errores.Add(new DetalleError($"lineas[{i}].conceptoId", "Es obligatorio."));
                        continue;
                    }

                    lineas.Add((l.ConceptoId.Value, Validacion.CantidadPositiva($"lineas[{i}].cantidad", l.Cantidad, errores)));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.DatosInvalidos(errores));
                }

                // Igual que en el ajuste (IT-167): el reenvío con otra clave de idempotencia no crea otro traspaso, y se dice antes de revisar lo que pudo cambiar desde el primer envío.
                if (datos.TraspasoId is { } repetido && await ExisteEnLaSucursalAsync(sesion, repetido, string.Empty, ct))
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.TraspasoYaRegistrado());
                }

                // Desde una solicitud: la copia recibida (la única que el origen puede leer, BR-SYN-005) se bloquea y debe estar solicitada. Una cancelada, rechazada, o ya atendida, no da traspaso.
                Guid? sucursalDestino = datos.SucursalDestinoId;
                if (datos.SolicitudId is { } solicitudId)
                {
                    var copia = await sql.PrimeroAsync(
                        "SELECT estado, sucursal_destino_id FROM inv_solicitud_red_recibida WHERE id = @id AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", l => new CopiaDeSolicitud(l.GetString(0), l.GetGuid(1)), ct,
                        ("@id", solicitudId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                    if (copia is null)
                    {
                        return Resultado.Fallo<TraspasoDto>(ErroresInventarios.NoExiste());
                    }

                    if (copia.Estado != "solicitada")
                    {
                        return Resultado.Fallo<TraspasoDto>(ErroresInventarios.TraspasoTransicion());
                    }

                    if (datos.SucursalDestinoId is { } indicada && indicada != copia.Destino)
                    {
                        return Resultado.Fallo<TraspasoDto>(ErroresInventarios.TraspasoSucursalNoValida("sucursalDestinoId"));
                    }

                    sucursalDestino = copia.Destino;
                    lineas = [.. (await sql.ListarAsync(
                        "SELECT concepto_id, cantidad FROM inv_solicitud_red_recibida_linea WHERE solicitud_recibida_id = @i AND empresa_id = @e AND sucursal_id = @s ORDER BY creado_en, id",
                        l => (Concepto: l.GetGuid(0), Cantidad: l.GetDecimal(1)), ct, ("@i", solicitudId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)))];
                }

                if (lineas.Count == 0)
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.TraspasoSinLineas());
                }

                if (lineas.Select(l => l.Concepto).Distinct().Count() != lineas.Count)
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.TraspasoConceptoRepetido());
                }

                if (datos.AlmacenOrigenId == datos.AlmacenDestinoId)
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.TraspasoOrigenIgualDestino());
                }

                // RP-INV-02: el otro extremo es una sucursal activa de la misma empresa y distinta de la propia. CORE trata la de otra empresa como inexistente.
                if (sucursalDestino is { } otra)
                {
                    var destinoValido = otra == sesion.SucursalId ? null : await sucursales.ConsultarAsync(sesion.EmpresaId, otra, ct);
                    if (destinoValido is null || !destinoValido.AceptaOperaciones)
                    {
                        return Resultado.Fallo<TraspasoDto>(ErroresInventarios.TraspasoSucursalNoValida("sucursalDestinoId"));
                    }
                }

                var almacenes = await sql.ContarAsync(
                    "SELECT COUNT(*) FROM inv_almacen WHERE empresa_id = @e AND sucursal_id = @s AND activo = 1 AND id IN (@o, @d)", ct,
                    ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@o", datos.AlmacenOrigenId), ("@d", datos.AlmacenDestinoId ?? datos.AlmacenOrigenId));
                if (almacenes != (sucursalDestino is null ? 2 : 1))
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.NoExiste());
                }

                var ids = lineas.Select(l => l.Concepto).ToList();
                var resumenes = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, ids, ct);
                if (ids.Any(c => !resumenes.ContainsKey(c)))
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.NoExiste());
                }

                if (resumenes.Values.Any(c => !c.ManejaExistencias))
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.SinExistencias());
                }

                var folio = await folios.SiguienteAsync(sesion.SucursalId, "inv.traspaso", ct);
                if (!folio.EsCorrecto)
                {
                    return Resultado.Fallo<TraspasoDto>(folio.Error!);
                }

                var id = datos.TraspasoId ?? identificadores.Nuevo();
                var ahora = Utiles.Truncar(reloj.Ahora);
                try
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO inv_traspaso (id, empresa_id, sucursal_id, folio, almacen_origen_id, almacen_destino_id, sucursal_destino_id, solicitud_id, estado, motivo, solicitado_por, solicitado_en, " + Utiles.ColumnasDeCreacion + ") "
                        + "VALUES (@id, @e, @s, @folio, @o, @d, @sd, @sol, 'solicitado', @mot, @u, @ahora, " + Utiles.ValoresDeCreacion + ")",
                        ct, Utiles.Origen(Actor.De(sesion), ahora).Con(
                            ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@folio", folio.Valor.Texto), ("@o", datos.AlmacenOrigenId), ("@d", datos.AlmacenDestinoId), ("@sd", sucursalDestino), ("@sol", datos.SolicitudId),
                            ("@mot", motivo)));
                }
                catch (Exception ex) when (datos.TraspasoId is not null && Utiles.EsLlavePrimaria(ex))
                {
                    return Resultado.Fallo<TraspasoDto>(
                        await ExisteEnLaSucursalAsync(sesion, id, " FOR SHARE", ct) ? ErroresInventarios.TraspasoYaRegistrado() : ErroresInventarios.IdentificadorNoUtilizable("traspasoId"));
                }

                foreach (var l in lineas)
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO inv_traspaso_linea (id, empresa_id, sucursal_id, traspaso_id, concepto_id, cantidad_solicitada, creado_en) VALUES (@i, @e, @s, @t, @c, @q, @ahora)", ct,
                        ("@i", identificadores.Nuevo()), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@t", id), ("@c", l.Concepto), ("@q", l.Cantidad), ("@ahora", ahora));
                }

                if (datos.SolicitudId is { } atendida)
                {
                    // La copia pasa a atendida y guarda el traspaso (opaco para el destino, que se entera con el envío).
                    _ = await sql.EjecutarAsync(
                        "UPDATE inv_solicitud_red_recibida SET estado = 'atendida', traspaso_id = @t, actualizado_en = @ahora, version = version + 1 WHERE id = @i AND empresa_id = @e AND sucursal_id = @s AND estado = 'solicitada'", ct,
                        ("@t", id), ("@ahora", ahora), ("@i", atendida), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                    await registro.BitacoraAsync(
                        "inv_solicitud_red_recibida", atendida, "atender", new Dictionary<string, object?> { ["estado"] = "solicitada" }, new Dictionary<string, object?> { ["estado"] = "atendida", ["traspasoId"] = id }, ct);
                }

                await registro.BitacoraAsync(
                    "inv_traspaso", id, "solicitar", null,
                    new Dictionary<string, object?>
                    {
                        ["folio"] = folio.Valor.Texto,
                        ["origen"] = datos.AlmacenOrigenId,
                        ["destino"] = datos.AlmacenDestinoId,
                        ["sucursalDestino"] = sucursalDestino,
                        ["solicitudId"] = datos.SolicitudId,
                        ["lineas"] = lineas.Count,
                    }, ct);
                await registro.EventoAsync(Actor.De(sesion), EventosDeInventarios.TraspasoSolicitado, await FotoDeDocumento.TraspasoAsync(sql, Actor.De(sesion), id, ct), ct);
                return await ObtenerInternoAsync(sesion, id, ct);
            },
            cancelacion);
    }

    private async Task<bool> ExisteEnLaSucursalAsync(SesionActual sesion, Guid id, string candado, CancellationToken ct) =>
        await sql.PrimeroAsync(Seleccion + "WHERE t.id = @id AND t.empresa_id = @e AND t.sucursal_id = @s" + candado, Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) is not null;

    private Task<Fila?> BloquearAsync(SesionActual sesion, Guid id, CancellationToken ct) =>
        sql.PrimeroAsync(Seleccion + "WHERE t.id = @id AND t.empresa_id = @e AND t.sucursal_id = @s FOR UPDATE", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));

    private Task<int> CambiarAsync(Actor actor, Guid id, string asignaciones, CancellationToken ct, params (string, object?)[] parametros) =>
        sql.EjecutarAsync(
            "UPDATE inv_traspaso SET " + asignaciones + (asignaciones.Length > 0 ? ", " : string.Empty) + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
            ct, Utiles.Origen(actor, reloj.Ahora).Con(("@id", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)).Con(parametros));

    // ---- autorizar y rechazar ----

    public Task<Resultado<TraspasoDto>> ResolverAsync(SesionActual sesion, Guid id, bool autorizar, PeticionDeAccionDeTraspaso datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                var errores = new List<DetalleError>();
                var motivo = autorizar ? Validacion.TextoOpcional("motivo", datos.Motivo, 200, errores) : Validacion.Texto("motivo", datos.Motivo, 200, errores);
                if (datos.Version is null)
                {
                    errores.Add(new DetalleError("version", "Es obligatoria."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.DatosInvalidos(errores));
                }

                var t = await BloquearAsync(sesion, id, ct);
                if (t is null)
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.NoExiste());
                }

                if (t.Version != datos.Version)
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.VersionObsoleta());
                }

                if (t.Estado != "solicitado")
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.TraspasoTransicion());
                }

                var actor = Actor.De(sesion);
                _ = autorizar
                    ? await CambiarAsync(actor, id, "estado = 'autorizado', autorizado_por = @u, autorizado_en = @ahora", ct)
                    : await CambiarAsync(actor, id, "estado = 'rechazado', rechazado_por = @u, rechazado_en = @ahora, rechazo_motivo = @m", ct, ("@m", motivo));
                await registro.BitacoraAsync(
                    "inv_traspaso", id, autorizar ? "autorizar" : "rechazar", new Dictionary<string, object?> { ["estado"] = "solicitado" },
                    new Dictionary<string, object?> { ["estado"] = autorizar ? "autorizado" : "rechazado", ["motivo"] = motivo }, ct);
                await registro.EventoAsync(actor, autorizar ? EventosDeInventarios.TraspasoAutorizado : EventosDeInventarios.TraspasoRechazado, await FotoDeDocumento.TraspasoAsync(sql, actor, id, ct), ct);
                return await ObtenerInternoAsync(sesion, id, ct);
            },
            cancelacion);
    }

    // ---- enviar ----

    public Task<Resultado<TraspasoDto>> EnviarAsync(SesionActual sesion, Guid id, PeticionDeEnvio datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                if (datos.Version is null)
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.DatoInvalido("version", "Es obligatoria."));
                }

                var actor = Actor.De(sesion);
                var t = await BloquearAsync(sesion, id, ct);
                if (t is null)
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.NoExiste());
                }

                if (t.Version != datos.Version)
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.VersionObsoleta());
                }

                if (t.Estado != "autorizado")
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.TraspasoTransicion());
                }

                var lineas = await sql.ListarAsync(SeleccionDeLinea + "WHERE traspaso_id = @t AND empresa_id = @e AND sucursal_id = @s ORDER BY creado_en, id FOR UPDATE", MapaDeLinea, ct, ("@t", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                var envio = new Dictionary<Guid, decimal>();
                var errores = new List<DetalleError>();
                if (datos.Lineas is null)
                {
                    foreach (var l in lineas)
                    {
                        envio[l.Id] = l.Solicitada;
                    }
                }
                else
                {
                    for (var i = 0; i < datos.Lineas.Count; i++)
                    {
                        var e = datos.Lineas[i];
                        if (e.LineaId is not { } lineaId || lineas.All(l => l.Id != lineaId))
                        {
                            errores.Add(new DetalleError($"lineas[{i}].lineaId", "No es una línea del traspaso."));
                            continue;
                        }

                        envio[lineaId] = Validacion.CantidadPositiva($"lineas[{i}].cantidad", e.Cantidad, errores);
                    }
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.DatosInvalidos(errores));
                }

                if (envio.Count == 0 || lineas.Any(l => envio.TryGetValue(l.Id, out var q) && q > l.Solicitada))
                {
                    return Resultado.Fallo<TraspasoDto>(envio.Count == 0 ? ErroresInventarios.DatoInvalido("lineas", "No hay nada que enviar.") : ErroresInventarios.TraspasoMayorSolicitada());
                }

                var unidad = libro.Nueva(actor);
                var enviadas = lineas.Where(l => envio.ContainsKey(l.Id)).ToList();
                // A otra sucursal solo se toca el saldo del origen: el destino lo conocerá por el evento y su tránsito es derivado (D-T06, BR-INV-002).
                var bloqueo = await unidad.BloquearAsync(enviadas.SelectMany(l => t.Destino is { } d ? new[] { (l.ConceptoId, t.Origen), (l.ConceptoId, d) } : [(l.ConceptoId, t.Origen)]), true, ct);
                if (!bloqueo.EsCorrecto)
                {
                    return Resultado.Fallo<TraspasoDto>(bloqueo.Error!);
                }

                foreach (var l in enviadas)
                {
                    var q = envio[l.Id];
                    var aplicado = await unidad.AplicarAsync(
                        new SolicitudDeMovimiento
                        {
                            Origen = new OrigenDocumento(OrigenesDeInventario.LineaDeTraspaso, id, l.Id),
                            Tipo = TiposDeMovimiento.SalidaTraspaso,
                            Sentido = -1,
                            ConceptoId = l.ConceptoId,
                            AlmacenId = t.Origen,
                            Cantidad = q,
                            PermiteNegativo = false,
                            ErrorSinDisponible = ErroresInventarios.TraspasoMayorDisponible,
                        },
                        ct);
                    if (!aplicado.EsCorrecto)
                    {
                        return Resultado.Fallo<TraspasoDto>(aplicado.Error!);
                    }

                    if (t.Destino is { } almacenDeDestino)
                    {
                        var destino = unidad.Saldo(l.ConceptoId, almacenDeDestino);
                        destino.EnTransito += q;
                        destino.Sucio = true;
                    }

                    _ = await sql.EjecutarAsync(
                        "UPDATE inv_traspaso_linea SET cantidad_enviada = @q, costo_envio = @k WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", ct,
                        ("@q", q), ("@k", aplicado.Valor.Resultado.CostoUnitario), ("@id", l.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                }

                await unidad.GuardarAsync(ct);
                _ = await CambiarAsync(actor, id, "estado = 'enviado', enviado_por = @u, enviado_en = @ahora", ct);
                await registro.BitacoraAsync("inv_traspaso", id, "enviar", new Dictionary<string, object?> { ["estado"] = "autorizado" }, new Dictionary<string, object?> { ["estado"] = "enviado", ["lineas"] = enviadas.Count }, ct);
                if (t.SucursalDestino is { } sucursalDestino)
                {
                    await registro.EventoAsync(actor, EventosDeInventarios.TraspasoEnviado, await CargaDeEnvioAsync(sesion, t, sucursalDestino, ct), ct);
                }
                else
                {
                    await registro.EventoAsync(actor, EventosDeInventarios.TraspasoEnviado, await FotoDeDocumento.TraspasoAsync(sql, actor, id, ct), ct);
                }

                return await ObtenerInternoAsync(sesion, id, ct);
            },
            cancelacion);
    }

    /// <summary>La carga congelada de <c>inv.traspaso.enviado</c> entre sucursales (IT-452), leída de lo ya guardado en la transacción: solo las líneas con algo enviado, con el costo promedio con que salieron.</summary>
    private async Task<CargaTraspasoEnviadoRed> CargaDeEnvioAsync(SesionActual sesion, Fila t, Guid sucursalDestino, CancellationToken ct)
    {
        var enviadoEn = (await sql.ListarAsync(
            "SELECT enviado_en FROM inv_traspaso WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", l => ComandosSql.Fecha(l, 0), ct, ("@id", t.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId))).Cast<DateTimeOffset?>().FirstOrDefault();
        var lineas = await sql.ListarAsync(
            "SELECT id, concepto_id, cantidad_solicitada, cantidad_enviada, costo_envio FROM inv_traspaso_linea WHERE traspaso_id = @t AND empresa_id = @e AND sucursal_id = @s AND cantidad_enviada > 0 ORDER BY id",
            l => new LineaDeTraspasoEnviado(l.GetGuid(0), l.GetGuid(1), Utiles.Cuatro(l.GetDecimal(2)), Utiles.Cuatro(l.GetDecimal(3)), Utiles.Cuatro(l.GetDecimal(4))), ct,
            ("@t", t.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return new CargaTraspasoEnviadoRed(t.Id, t.Folio, sucursalDestino, t.SolicitudId, "enviado", t.Motivo, enviadoEn ?? Utiles.Truncar(reloj.Ahora), lineas);
    }

    // ---- recibir ----

    public Task<Resultado<TraspasoDto>> RecibirAsync(SesionActual sesion, Guid id, PeticionDeRecepcion datos, CancellationToken cancelacion)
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

                var recepcion = new List<(Guid Linea, decimal Buena, decimal Danada)>();
                for (var i = 0; i < (datos.Lineas?.Count ?? 0); i++)
                {
                    var l = datos.Lineas![i];
                    if (l.LineaId is null)
                    {
                        errores.Add(new DetalleError($"lineas[{i}].lineaId", "Es obligatorio."));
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

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.DatosInvalidos(errores));
                }

                var actor = Actor.De(sesion);
                var t = await BloquearAsync(sesion, id, ct);
                if (t is null)
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.NoExiste());
                }

                if (t.Version != datos.Version)
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.VersionObsoleta());
                }

                // Un traspaso a otra sucursal no se recibe aquí: lo recibe el destino y el origen solo lo refleja (IN4).
                if (t.Destino is not { } almacenDestino || t.Estado is not ("enviado" or "recibido_parcial"))
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.TraspasoTransicion());
                }

                var lineas = (await sql.ListarAsync(SeleccionDeLinea + "WHERE traspaso_id = @t AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", MapaDeLinea, ct, ("@t", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)))
                    .ToDictionary(l => l.Id);
                foreach (var (linea, _, _) in recepcion)
                {
                    if (!lineas.TryGetValue(linea, out var l))
                    {
                        return Resultado.Fallo<TraspasoDto>(ErroresInventarios.DatoInvalido("lineas", "Hay una línea que no es del traspaso."));
                    }

                    // El acumulado de lo recibido más lo dañado no puede pasar de lo enviado (§7), sumando las veces que la línea venga en la misma petición.
                    if (l.Recibida + l.Danada + recepcion.Where(r => r.Linea == linea).Sum(r => r.Buena + r.Danada) > l.Enviada)
                    {
                        return Resultado.Fallo<TraspasoDto>(ErroresInventarios.TraspasoRecibidoMayorEnviado());
                    }
                }

                if (recepcion.All(r => r.Buena == 0 && r.Danada == 0))
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.DatoInvalido("lineas", "No hay nada que recibir."));
                }

                var unidad = libro.Nueva(actor);
                var bloqueo = await unidad.BloquearAsync(recepcion.Select(r => (lineas[r.Linea].ConceptoId, almacenDestino)), true, ct);
                if (!bloqueo.EsCorrecto)
                {
                    return Resultado.Fallo<TraspasoDto>(bloqueo.Error!);
                }

                foreach (var (lineaId, buena, danada) in recepcion)
                {
                    var l = lineas[lineaId];
                    if (buena > 0)
                    {
                        var aplicado = await unidad.AplicarAsync(
                            new SolicitudDeMovimiento
                            {
                                Origen = new OrigenDocumento(OrigenesDeInventario.RecepcionDeTraspaso, id, identificadores.Nuevo()),
                                Tipo = TiposDeMovimiento.EntradaTraspaso,
                                Sentido = 1,
                                ConceptoId = l.ConceptoId,
                                AlmacenId = almacenDestino,
                                Cantidad = buena,

                                // La entrada del destino usa el costo de su salida (SC-013).
                                CostoUnitario = l.Costo ?? 0m,
                            },
                            ct);
                        if (!aplicado.EsCorrecto)
                        {
                            return Resultado.Fallo<TraspasoDto>(aplicado.Error!);
                        }
                    }

                    var destino = unidad.Saldo(l.ConceptoId, almacenDestino);
                    destino.EnTransito -= buena + danada;
                    destino.Sucio = true;
                    _ = await sql.EjecutarAsync(
                        "UPDATE inv_traspaso_linea SET cantidad_recibida = cantidad_recibida + @b, cantidad_danada = cantidad_danada + @d WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", ct,
                        ("@b", buena), ("@d", danada), ("@id", l.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                }

                await unidad.GuardarAsync(ct);
                var despues = await sql.ListarAsync(SeleccionDeLinea + "WHERE traspaso_id = @t AND empresa_id = @e AND sucursal_id = @s", MapaDeLinea, ct, ("@t", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                var completo = despues.Where(l => l.Enviada > 0).All(l => l.Recibida + l.Danada >= l.Enviada);
                var estado = completo ? "recibido" : "recibido_parcial";
                _ = await CambiarAsync(actor, id, "estado = @est", ct, ("@est", estado));
                await registro.BitacoraAsync(
                    "inv_traspaso", id, "recibir", new Dictionary<string, object?> { ["estado"] = t.Estado },
                    new Dictionary<string, object?> { ["estado"] = estado, ["recibido"] = recepcion.Sum(r => r.Buena), ["danado"] = recepcion.Sum(r => r.Danada) }, ct);
                await registro.EventoAsync(actor, EventosDeInventarios.TraspasoRecibido, await FotoDeDocumento.TraspasoAsync(sql, actor, id, ct), ct);
                return await ObtenerInternoAsync(sesion, id, ct);
            },
            cancelacion);
    }

    // ---- cerrar ----

    public Task<Resultado<TraspasoDto>> CerrarAsync(SesionActual sesion, Guid id, PeticionDeAccionDeTraspaso datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                // La ruta solo pide sesión: entre almacenes se cierra con recibir, hacia otra sucursal con autorizar (SPEC-INV-003 §5.1). Sin ninguno de los dos, 403 antes de mirar nada.
                var puedeRecibir = await permisos.TieneAsync(PermisosDeInventarios.TraspasoRecibir, ct);
                var puedeAutorizar = await permisos.TieneAsync(PermisosDeInventarios.TraspasoAutorizar, ct);
                if (!puedeRecibir && !puedeAutorizar)
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.PermisoDenegado());
                }

                var errores = new List<DetalleError>();
                var motivo = Validacion.TextoOpcional("motivo", datos.Motivo, 200, errores);
                if (datos.Version is null)
                {
                    errores.Add(new DetalleError("version", "Es obligatoria."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.DatosInvalidos(errores));
                }

                var actor = Actor.De(sesion);
                var t = await BloquearAsync(sesion, id, ct);
                if (t is null)
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.NoExiste());
                }

                if (t.SucursalDestino is { } sucursalDestino)
                {
                    return puedeAutorizar ? await CerrarEnRedAsync(sesion, actor, t, sucursalDestino, datos.Version.GetValueOrDefault(), motivo, ct) : Resultado.Fallo<TraspasoDto>(ErroresInventarios.PermisoDenegado());
                }

                if (!puedeRecibir)
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.PermisoDenegado());
                }

                if (t.Version != datos.Version)
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.VersionObsoleta());
                }

                if (t.Destino is not { } almacenDestino || t.Estado is not ("recibido" or "recibido_parcial"))
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.TraspasoTransicion());
                }

                var lineas = await sql.ListarAsync(SeleccionDeLinea + "WHERE traspaso_id = @t AND empresa_id = @e AND sucursal_id = @s ORDER BY creado_en, id FOR UPDATE", MapaDeLinea, ct, ("@t", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                var conDiferencia = lineas.Where(l => l.Enviada - l.Recibida > 0).ToList();
                if (conDiferencia.Count > 0 && motivo is null)
                {
                    return Resultado.Fallo<TraspasoDto>(ErroresInventarios.TraspasoMotivoRequerido());
                }

                // Con todo recibido no hay saldos que tocar ni ajuste: se cierra sin más.
                Guid? ajusteId = null;
                if (conDiferencia.Count > 0)
                {
                    var unidad = libro.Nueva(actor);
                    var bloqueo = await unidad.BloquearAsync(conDiferencia.Select(l => (l.ConceptoId, almacenDestino)), false, ct);
                    if (!bloqueo.EsCorrecto)
                    {
                        return Resultado.Fallo<TraspasoDto>(bloqueo.Error!);
                    }

                    var folio = await folios.SiguienteAsync(sesion.SucursalId, "inv.ajuste", ct);
                    if (!folio.EsCorrecto)
                    {
                        return Resultado.Fallo<TraspasoDto>(folio.Error!);
                    }

                    // El ajuste documenta la diferencia (faltante y dañado) como merma por autorizar con inv.ajuste.autorizar (DEC-127 punto 2).
                    ajusteId = identificadores.Nuevo();
                    var ahora = Utiles.Truncar(reloj.Ahora);
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO inv_ajuste (id, empresa_id, sucursal_id, folio, clase, almacen_id, observaciones, estado, traspaso_id, solicitado_por, solicitado_en, " + Utiles.ColumnasDeCreacion + ") "
                        + "VALUES (@id, @e, @s, @folio, 'merma', @a, @obs, 'solicitado', @t, @u, @ahora, " + Utiles.ValoresDeCreacion + ")",
                        ct, Utiles.Origen(actor, ahora).Con(("@id", ajusteId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@folio", folio.Valor.Texto), ("@a", almacenDestino), ("@obs", "Traspaso " + t.Folio + ": " + motivo), ("@t", id)));
                    foreach (var l in conDiferencia)
                    {
                        _ = await sql.EjecutarAsync(
                            "INSERT INTO inv_ajuste_linea (id, empresa_id, sucursal_id, ajuste_id, concepto_id, sentido, cantidad, creado_en) VALUES (@i, @e, @s, @aj, @c, -1, @q, @ahora)", ct,
                            ("@i", identificadores.Nuevo()), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@aj", ajusteId), ("@c", l.ConceptoId), ("@q", l.Enviada - l.Recibida), ("@ahora", ahora));

                        // El destino ya no espera la parte que no llegó.
                        var faltante = l.Enviada - l.Recibida - l.Danada;
                        if (faltante > 0)
                        {
                            var saldo = unidad.Saldo(l.ConceptoId, almacenDestino);
                            saldo.EnTransito -= faltante;
                            saldo.Sucio = true;
                            _ = await sql.EjecutarAsync(
                                "UPDATE inv_traspaso_linea SET cantidad_liberada = @f WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", ct, ("@f", faltante), ("@id", l.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                        }
                    }

                    await unidad.GuardarAsync(ct);
                }

                _ = await CambiarAsync(actor, id, "estado = 'cerrado', cerrado_por = @u, cerrado_en = @ahora, ajuste_id = @aj", ct, ("@aj", ajusteId));
                await registro.BitacoraAsync(
                    "inv_traspaso", id, "cerrar", new Dictionary<string, object?> { ["estado"] = t.Estado },
                    new Dictionary<string, object?> { ["estado"] = "cerrado", ["ajusteId"] = ajusteId, ["motivo"] = motivo }, ct);

                // El ajuste que nace del cierre también viaja, antes que el traspaso que lo nombra (SPEC-SYN-002 §7.3: el evento completo; IT-507).
                if (ajusteId is { } nacido)
                {
                    await registro.EventoAsync(actor, EventosDeInventarios.AjusteSolicitado, await FotoDeDocumento.AjusteAsync(sql, actor, nacido, ct), ct);
                }

                await registro.EventoAsync(actor, EventosDeInventarios.TraspasoCerrado, await FotoDeDocumento.TraspasoAsync(sql, actor, id, ct), ct);
                return await ObtenerInternoAsync(sesion, id, ct);
            },
            cancelacion);
    }

    /// <summary>
    /// Cierre del origen de un traspaso a otra sucursal (SPEC-INV-003 §6.6, IT-461). La diferencia por línea es lo enviado menos lo recibido (incluye lo dañado). Con diferencia exige motivo y deja un ajuste
    /// <c>solicitado</c> que documenta una pérdida que ya salió del inventario: no se aplica solo, no genera movimientos (DEC-122 punto 3) y lo autoriza quien tenga el permiso y el límite (BR-CORE-004). No
    /// toca saldos ni movimientos (BR-INV-001) ni el tránsito, que el destino deriva de su copia. Publica <c>inv.traspaso.cerrado</c> con la carga congelada y, si hubo diferencia, <c>inv.ajuste.solicitado</c>.
    /// </summary>
    private async Task<Resultado<TraspasoDto>> CerrarEnRedAsync(SesionActual sesion, Actor actor, Fila t, Guid sucursalDestino, int version, string? motivo, CancellationToken ct)
    {
        if (t.Version != version)
        {
            return Resultado.Fallo<TraspasoDto>(ErroresInventarios.VersionObsoleta());
        }

        // El enviado sin nada recibido también se cierra: es la diferencia total (§6 paso 7 y §8, no hay cancelar tras enviar).
        if (t.Estado is not ("enviado" or "recibido_parcial" or "recibido"))
        {
            return Resultado.Fallo<TraspasoDto>(ErroresInventarios.TraspasoTransicion());
        }

        var lineas = (await sql.ListarAsync(
            SeleccionDeLinea + "WHERE traspaso_id = @t AND empresa_id = @e AND sucursal_id = @s AND cantidad_enviada > 0 ORDER BY creado_en, id FOR UPDATE", MapaDeLinea, ct,
            ("@t", t.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId))).ToList();
        var conDiferencia = lineas.Where(l => l.Enviada - l.Recibida > 0).ToList();
        if (conDiferencia.Count > 0 && motivo is null)
        {
            return Resultado.Fallo<TraspasoDto>(ErroresInventarios.TraspasoMotivoRequerido());
        }

        Guid? ajusteId = null;
        if (conDiferencia.Count > 0)
        {
            var creado = await CrearAjusteDeCierreAsync(sesion, actor, t, conDiferencia, motivo, ct);
            if (!creado.EsCorrecto)
            {
                return Resultado.Fallo<TraspasoDto>(creado.Error!);
            }

            ajusteId = creado.Valor;
            await registro.BitacoraAsync(
                "inv_ajuste", ajusteId.Value, "solicitar", null,
                new Dictionary<string, object?> { ["clase"] = "merma", ["almacenId"] = t.Origen, ["traspasoId"] = t.Id, ["lineas"] = conDiferencia.Count }, ct);
            await registro.EventoAsync(actor, EventosDeInventarios.AjusteSolicitado, await FotoDeDocumento.AjusteAsync(sql, actor, ajusteId.Value, ct), ct);
        }

        _ = await CambiarAsync(actor, t.Id, "estado = 'cerrado', cerrado_por = @u, cerrado_en = @ahora, ajuste_id = @aj", ct, ("@aj", ajusteId));
        await registro.BitacoraAsync(
            "inv_traspaso", t.Id, "cerrar", new Dictionary<string, object?> { ["estado"] = t.Estado },
            new Dictionary<string, object?> { ["estado"] = "cerrado", ["ajusteId"] = ajusteId, ["motivo"] = motivo }, ct);
        var cerradoEn = (await sql.ListarAsync(
            "SELECT cerrado_en FROM inv_traspaso WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", l => ComandosSql.Fecha(l, 0), ct, ("@id", t.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId))).Single();
        await registro.EventoAsync(
            actor, EventosDeInventarios.TraspasoCerrado,
            new CargaTraspasoCerradoRed(
                t.Id, sucursalDestino, t.SolicitudId, "cerrado", ajusteId, cerradoEn,
                [.. lineas.Select(l => new LineaDeTraspasoCerrado(l.Id, l.ConceptoId, Utiles.Cuatro(l.Enviada), Utiles.Cuatro(l.Recibida), Utiles.Cuatro(l.Danada), Utiles.Cuatro(l.Enviada - l.Recibida)))]),
            ct);
        return await ObtenerInternoAsync(sesion, t.Id, ct);
    }

    /// <summary>El ajuste por autorizar que documenta la diferencia (faltante y dañado) como merma del almacén de origen del traspaso (DEC-127 punto 2).</summary>
    private async Task<Resultado<Guid>> CrearAjusteDeCierreAsync(SesionActual sesion, Actor actor, Fila t, List<LineaFila> conDiferencia, string? motivo, CancellationToken ct)
    {
        var folio = await folios.SiguienteAsync(sesion.SucursalId, "inv.ajuste", ct);
        if (!folio.EsCorrecto)
        {
            return Resultado.Fallo<Guid>(folio.Error!);
        }

        var ajusteId = identificadores.Nuevo();
        var ahora = Utiles.Truncar(reloj.Ahora);
        _ = await sql.EjecutarAsync(
            "INSERT INTO inv_ajuste (id, empresa_id, sucursal_id, folio, clase, almacen_id, observaciones, estado, traspaso_id, solicitado_por, solicitado_en, " + Utiles.ColumnasDeCreacion + ") "
            + "VALUES (@id, @e, @s, @folio, 'merma', @a, @obs, 'solicitado', @t, @u, @ahora, " + Utiles.ValoresDeCreacion + ")",
            ct, Utiles.Origen(actor, ahora).Con(("@id", ajusteId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@folio", folio.Valor.Texto), ("@a", t.Origen), ("@obs", "Traspaso " + t.Folio + ": " + motivo), ("@t", t.Id)));
        foreach (var l in conDiferencia)
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO inv_ajuste_linea (id, empresa_id, sucursal_id, ajuste_id, concepto_id, sentido, cantidad, costo_unitario, creado_en) VALUES (@i, @e, @s, @aj, @c, -1, @q, @k, @ahora)", ct,
                ("@i", identificadores.Nuevo()), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@aj", ajusteId), ("@c", l.ConceptoId), ("@q", l.Enviada - l.Recibida), ("@k", l.Costo), ("@ahora", ahora));
        }

        return Resultado.Correcto(ajusteId);
    }
}
