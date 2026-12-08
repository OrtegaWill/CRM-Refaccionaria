using System.Data.Common;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Inventarios.Dominio;

namespace Plataforma.Inventarios.Aplicacion;

public sealed record LineaDeSolicitudRedDto(Guid ConceptoId, string Codigo, string Nombre, decimal Cantidad);

/// <summary>
/// Una solicitud entre sucursales tal como la ve quien la consulta. <c>Direccion</c> es <c>enviadas</c> (la hizo esta sucursal, el otro extremo es el origen) o <c>recibidas</c>
/// (copia de solo lectura de lo que pidió otra sucursal, el otro extremo es el destino). <c>Folio</c> es el de la sucursal que la hizo.
/// </summary>
public sealed record SolicitudRedDto(
    Guid Id, string Folio, string Direccion, Guid SucursalOrigenId, Guid SucursalDestinoId, Guid? AlmacenDestinoId, string Estado, string? Motivo, string? RechazoMotivo, string? CancelacionMotivo,
    DateTimeOffset SolicitadaEn, DateTimeOffset? ResueltaEn, IReadOnlyList<LineaDeSolicitudRedDto> Lineas, int Version);

public sealed record LineaDeSolicitudRedNueva(Guid? ConceptoId, decimal? Cantidad);

/// <summary><c>SolicitudId</c> (opcional) es el identificador que genera la terminal y pasa a ser el del documento (IT-167). <c>SucursalOrigenId</c> es el otro extremo, no el alcance (SC-033 E-4).</summary>
public sealed record PeticionDeSolicitudRed(Guid? SolicitudId, Guid? SucursalOrigenId, Guid? AlmacenDestinoId, string? Motivo, IReadOnlyList<LineaDeSolicitudRedNueva>? Lineas);

public sealed record PeticionDeResolucionDeSolicitudRed(string? Motivo, int? Version);

public sealed record FiltroDeSolicitudesRed(string? Direccion, string? Estado, DateTimeOffset? Desde, DateTimeOffset? Hasta);

/// <summary>
/// Solicitudes de mercancía entre sucursales de la empresa (SPEC-INV-003 §5.1, §6.1-6.2, §7 RP-INV-02; IT-455). El destino la crea y la cancela sobre su propio documento; el origen la ve
/// como copia recibida y solo puede rechazarla, también sobre su copia (D-T03, BR-SYN-005: cada sucursal escribe solo lo suyo y el otro lado se entera por evento). No mueve existencias
/// ni reserva (BR-INV-004). Cancelar y rechazar bloquean la fila del documento y revisan primero el estado: dos peticiones sobre la misma versión no ganan las dos.
/// </summary>
public sealed class AdministrarSolicitudesRed(
    IConexionOperacion operacion, ComandosSql sql, IConceptos conceptos, ISucursales sucursales, FoliosDeInventarios folios, IPermisos permisos, RegistroDeCambios registro,
    IGeneradorIdentificador identificadores, IReloj reloj)
{
    private const string SeleccionEnviada =
        "SELECT id, folio, sucursal_origen_id, sucursal_id, almacen_destino_id, estado, motivo, rechazo_motivo, cancelacion_motivo, solicitado_en, resuelto_en, version FROM inv_solicitud_red s ";

    private const string SeleccionRecibida =
        "SELECT id, folio_destino, sucursal_id, sucursal_destino_id, almacen_destino_id, estado, motivo, rechazo_motivo, NULL, solicitada_en, actualizado_en, version FROM inv_solicitud_red_recibida s ";

    private sealed record Fila(
        Guid Id, string Folio, Guid Origen, Guid Destino, Guid? Almacen, string Estado, string? Motivo, string? Rechazo, string? Cancelacion, DateTimeOffset Solicitada, DateTimeOffset? Resuelta, int Version);

    private static Fila Mapa(DbDataReader l) => new(
        l.GetGuid(0), l.GetString(1), l.GetGuid(2), l.GetGuid(3), Lectura.GuidONulo(l, 4), l.GetString(5), Lectura.TextoONulo(l, 6), Lectura.TextoONulo(l, 7), Lectura.TextoONulo(l, 8),
        ComandosSql.Fecha(l, 9), Lectura.FechaONula(l, 10), l.GetInt32(11));

    private async Task<bool> PuedeLeerAsync(CancellationToken ct) =>
        await permisos.TieneAsync(PermisosDeInventarios.TraspasoSolicitar, ct) || await permisos.TieneAsync(PermisosDeInventarios.TraspasoAutorizar, ct) || await permisos.TieneAsync(PermisosDeInventarios.TraspasoRecibir, ct);

    private async Task<IReadOnlyList<LineaDeSolicitudRedDto>> LineasAsync(SesionActual sesion, Guid id, bool enviada, CancellationToken ct)
    {
        var tabla = enviada ? "inv_solicitud_red_linea" : "inv_solicitud_red_recibida_linea";
        var columna = enviada ? "solicitud_id" : "solicitud_recibida_id";
        var lineas = await sql.ListarAsync(
            $"SELECT concepto_id, cantidad FROM {tabla} WHERE {columna} = @i AND empresa_id = @e AND sucursal_id = @s ORDER BY creado_en, id", l => (Concepto: l.GetGuid(0), Cantidad: l.GetDecimal(1)), ct,
            ("@i", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        var nombres = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, [.. lineas.Select(l => l.Concepto).Distinct()], ct);
        return [.. lineas.Where(l => nombres.ContainsKey(l.Concepto)).Select(l => new LineaDeSolicitudRedDto(l.Concepto, nombres[l.Concepto].Codigo, nombres[l.Concepto].Nombre, l.Cantidad))];
    }

    private async Task<SolicitudRedDto> ComoDtoAsync(SesionActual sesion, Fila f, bool enviada, CancellationToken ct) =>
        new(f.Id, f.Folio, enviada ? "enviadas" : "recibidas", f.Origen, f.Destino, f.Almacen, f.Estado, f.Motivo, f.Rechazo, f.Cancelacion, f.Solicitada, f.Resuelta, await LineasAsync(sesion, f.Id, enviada, ct), f.Version);

    // ---- listar ----

    public async Task<Resultado<PaginaDeDatos<SolicitudRedDto>>> ListarAsync(SesionActual sesion, FiltroDeSolicitudesRed filtro, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        if (!await PuedeLeerAsync(ct))
        {
            return Resultado.Fallo<PaginaDeDatos<SolicitudRedDto>>(ErroresInventarios.PermisoDenegado());
        }

        var direccion = string.IsNullOrWhiteSpace(filtro.Direccion) ? "enviadas" : filtro.Direccion.Trim().ToLowerInvariant();
        if (direccion is not ("enviadas" or "recibidas"))
        {
            return Resultado.Fallo<PaginaDeDatos<SolicitudRedDto>>(ErroresInventarios.DatoInvalido("direccion", "Use enviadas o recibidas."));
        }

        var estado = filtro.Estado?.Trim().ToLowerInvariant();
        if (estado is not null and not ("solicitada" or "atendida" or "rechazada" or "cancelada"))
        {
            return Resultado.Fallo<PaginaDeDatos<SolicitudRedDto>>(ErroresInventarios.DatoInvalido("estado", "Estado no válido."));
        }

        var enviada = direccion == "enviadas";
        var tabla = enviada ? "inv_solicitud_red" : "inv_solicitud_red_recibida";
        var fecha = enviada ? "s.solicitado_en" : "s.solicitada_en";
        var where =
            $" WHERE s.empresa_id = @e AND s.sucursal_id = @s AND (@est IS NULL OR s.estado = @est) AND (@desde IS NULL OR {fecha} >= @desde) AND (@hasta IS NULL OR {fecha} <= @hasta)";
        (string, object?)[] p =
        [
            ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@est", estado), ("@desde", filtro.Desde is { } a ? Utiles.Truncar(a) : null), ("@hasta", filtro.Hasta is { } b ? Utiles.Truncar(b) : null),
        ];
        var total = (int)await sql.ContarAsync($"SELECT COUNT(*) FROM {tabla} s" + where, ct, p);
        var filas = await sql.ListarAsync((enviada ? SeleccionEnviada : SeleccionRecibida) + where + $" ORDER BY {fecha} DESC, s.id DESC LIMIT @n OFFSET @o", Mapa, ct, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        var datos = new List<SolicitudRedDto>();
        foreach (var f in filas)
        {
            datos.Add(await ComoDtoAsync(sesion, f, enviada, ct));
        }

        return Resultado.Correcto(new PaginaDeDatos<SolicitudRedDto>(datos, pagina.Pagina, pagina.Tamano, total));
    }

    private async Task<Resultado<SolicitudRedDto>> ObtenerEnviadaAsync(SesionActual sesion, Guid id, CancellationToken ct)
    {
        var f = await sql.PrimeroAsync(SeleccionEnviada + "WHERE s.id = @id AND s.empresa_id = @e AND s.sucursal_id = @s", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return f is null ? Resultado.Fallo<SolicitudRedDto>(ErroresInventarios.NoExiste()) : Resultado.Correcto(await ComoDtoAsync(sesion, f, true, ct));
    }

    private async Task<Resultado<SolicitudRedDto>> ObtenerRecibidaAsync(SesionActual sesion, Guid id, CancellationToken ct)
    {
        var f = await sql.PrimeroAsync(SeleccionRecibida + "WHERE s.id = @id AND s.empresa_id = @e AND s.sucursal_id = @s", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return f is null ? Resultado.Fallo<SolicitudRedDto>(ErroresInventarios.NoExiste()) : Resultado.Correcto(await ComoDtoAsync(sesion, f, false, ct));
    }

    // ---- solicitar (el destino) ----

    public Task<Resultado<SolicitudRedDto>> SolicitarAsync(SesionActual sesion, PeticionDeSolicitudRed datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                var errores = new List<DetalleError>();
                if (datos.SucursalOrigenId is null)
                {
                    errores.Add(new DetalleError("sucursalOrigenId", "Es obligatoria."));
                }

                if (datos.AlmacenDestinoId is null)
                {
                    errores.Add(new DetalleError("almacenDestinoId", "Es obligatorio."));
                }

                var motivo = Validacion.TextoOpcional("motivo", datos.Motivo, 500, errores);
                Validacion.IdentificadorDeTerminal("solicitudId", datos.SolicitudId, errores);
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
                    return Resultado.Fallo<SolicitudRedDto>(ErroresInventarios.DatosInvalidos(errores));
                }

                if (lineas.Count == 0)
                {
                    return Resultado.Fallo<SolicitudRedDto>(ErroresInventarios.TraspasoSinLineas());
                }

                if (lineas.Select(l => l.Concepto).Distinct().Count() != lineas.Count)
                {
                    return Resultado.Fallo<SolicitudRedDto>(ErroresInventarios.TraspasoConceptoRepetido());
                }

                // RP-INV-02: el otro extremo es una sucursal activa de la misma empresa y distinta de la propia. CORE trata la de otra empresa como inexistente.
                var origenId = datos.SucursalOrigenId!.Value;
                var origen = origenId == sesion.SucursalId ? null : await sucursales.ConsultarAsync(sesion.EmpresaId, origenId, ct);
                if (origen is null || !origen.AceptaOperaciones)
                {
                    return Resultado.Fallo<SolicitudRedDto>(ErroresInventarios.TraspasoSucursalNoValida("sucursalOrigenId"));
                }

                if (datos.SolicitudId is { } repetido && await ExisteEnLaSucursalAsync(sesion, repetido, string.Empty, ct))
                {
                    return Resultado.Fallo<SolicitudRedDto>(ErroresInventarios.TraspasoYaRegistrado());
                }

                var almacenes = await sql.ContarAsync(
                    "SELECT COUNT(*) FROM inv_almacen WHERE empresa_id = @e AND sucursal_id = @s AND activo = 1 AND id = @a", ct, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@a", datos.AlmacenDestinoId));
                if (almacenes != 1)
                {
                    return Resultado.Fallo<SolicitudRedDto>(ErroresInventarios.NoExiste());
                }

                var ids = lineas.Select(l => l.Concepto).ToList();
                var resumenes = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, ids, ct);
                if (ids.Any(c => !resumenes.ContainsKey(c)))
                {
                    return Resultado.Fallo<SolicitudRedDto>(ErroresInventarios.NoExiste());
                }

                if (resumenes.Values.Any(c => !c.ManejaExistencias))
                {
                    return Resultado.Fallo<SolicitudRedDto>(ErroresInventarios.SinExistencias());
                }

                var folio = await folios.SiguienteAsync(sesion.SucursalId, FoliosDeInventarios.SolicitudRed, ct);
                if (!folio.EsCorrecto)
                {
                    return Resultado.Fallo<SolicitudRedDto>(folio.Error!);
                }

                var id = datos.SolicitudId ?? identificadores.Nuevo();
                var ahora = Utiles.Truncar(reloj.Ahora);
                var actor = Actor.De(sesion);
                try
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO inv_solicitud_red (id, empresa_id, sucursal_id, folio, sucursal_origen_id, almacen_destino_id, estado, motivo, solicitado_por, solicitado_en, " + Utiles.ColumnasDeCreacion + ") "
                        + "VALUES (@id, @e, @s, @folio, @o, @a, 'solicitada', @mot, @u, @ahora, " + Utiles.ValoresDeCreacion + ")",
                        ct, Utiles.Origen(actor, ahora).Con(("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@folio", folio.Valor.Texto), ("@o", origenId), ("@a", datos.AlmacenDestinoId), ("@mot", motivo)));
                }
                catch (Exception ex) when (datos.SolicitudId is not null && Utiles.EsLlavePrimaria(ex))
                {
                    return Resultado.Fallo<SolicitudRedDto>(
                        await ExisteEnLaSucursalAsync(sesion, id, " FOR SHARE", ct) ? ErroresInventarios.TraspasoYaRegistrado() : ErroresInventarios.IdentificadorNoUtilizable("solicitudId"));
                }

                foreach (var l in lineas)
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO inv_solicitud_red_linea (id, empresa_id, sucursal_id, solicitud_id, concepto_id, cantidad, creado_en) VALUES (@i, @e, @s, @t, @c, @q, @ahora)", ct,
                        ("@i", identificadores.Nuevo()), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@t", id), ("@c", l.Concepto), ("@q", l.Cantidad), ("@ahora", ahora));
                }

                await registro.BitacoraAsync(
                    "inv_solicitud_red", id, "solicitar", null,
                    new Dictionary<string, object?> { ["folio"] = folio.Valor.Texto, ["origen"] = origenId, ["almacenDestino"] = datos.AlmacenDestinoId, ["lineas"] = lineas.Count }, ct);
                await registro.EventoAsync(
                    actor, EventosDeInventarios.SolicitudRedRegistrada,
                    new CargaSolicitudRed(
                        id, folio.Valor.Texto, origenId, sesion.SucursalId, datos.AlmacenDestinoId!.Value, "solicitada", motivo, [.. lineas.Select(l => new LineaDeSolicitudRed(l.Concepto, Utiles.Cuatro(l.Cantidad)))], actor.UsuarioId, ahora), ct);
                return await ObtenerEnviadaAsync(sesion, id, ct);
            },
            cancelacion);
    }

    private async Task<bool> ExisteEnLaSucursalAsync(SesionActual sesion, Guid id, string candado, CancellationToken ct) =>
        await sql.PrimeroAsync(SeleccionEnviada + "WHERE s.id = @id AND s.empresa_id = @e AND s.sucursal_id = @s" + candado, Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) is not null;

    // ---- cancelar (el destino) y rechazar (el origen) ----

    public Task<Resultado<SolicitudRedDto>> CancelarAsync(SesionActual sesion, Guid id, PeticionDeResolucionDeSolicitudRed datos, CancellationToken cancelacion) =>
        ResolverAsync(sesion, id, datos, enviada: true, cancelacion);

    public Task<Resultado<SolicitudRedDto>> RechazarAsync(SesionActual sesion, Guid id, PeticionDeResolucionDeSolicitudRed datos, CancellationToken cancelacion) =>
        ResolverAsync(sesion, id, datos, enviada: false, cancelacion);

    private Task<Resultado<SolicitudRedDto>> ResolverAsync(SesionActual sesion, Guid id, PeticionDeResolucionDeSolicitudRed datos, bool enviada, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                var errores = new List<DetalleError>();
                var motivo = Validacion.Texto("motivo", datos.Motivo, 200, errores);
                if (datos.Version is null)
                {
                    errores.Add(new DetalleError("version", "Es obligatoria."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<SolicitudRedDto>(ErroresInventarios.DatosInvalidos(errores));
                }

                // Cancelar es del destino y actúa sobre su original; rechazar es del origen y actúa sobre su copia. Cada una bloquea solo su fila.
                var tabla = enviada ? "inv_solicitud_red" : "inv_solicitud_red_recibida";
                var f = await sql.PrimeroAsync((enviada ? SeleccionEnviada : SeleccionRecibida) + "WHERE s.id = @id AND s.empresa_id = @e AND s.sucursal_id = @s FOR UPDATE", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                if (f is null)
                {
                    return Resultado.Fallo<SolicitudRedDto>(ErroresInventarios.NoExiste());
                }

                // El estado antes que la versión: quien llega tarde a una solicitud ya resuelta recibe la transición inválida, no una versión vencida.
                if (f.Estado != "solicitada")
                {
                    return Resultado.Fallo<SolicitudRedDto>(ErroresInventarios.TraspasoTransicion());
                }

                if (f.Version != datos.Version)
                {
                    return Resultado.Fallo<SolicitudRedDto>(ErroresInventarios.VersionObsoleta());
                }

                var ahora = Utiles.Truncar(reloj.Ahora);
                var actor = Actor.De(sesion);
                _ = enviada
                    ? await sql.EjecutarAsync(
                        "UPDATE inv_solicitud_red SET estado = 'cancelada', cancelacion_motivo = @m, resuelto_en = @ahora, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                        ct, Utiles.Origen(actor, ahora).Con(("@m", motivo), ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)))
                    : await sql.EjecutarAsync(
                        "UPDATE inv_solicitud_red_recibida SET estado = 'rechazada', rechazo_motivo = @m, actualizado_en = @ahora, version = version + 1 WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                        ct, [("@m", motivo), ("@ahora", ahora), ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)]);

                var lineas = await sql.ListarAsync(
                    $"SELECT concepto_id, cantidad FROM {tabla}_linea WHERE {(enviada ? "solicitud_id" : "solicitud_recibida_id")} = @i AND empresa_id = @e AND sucursal_id = @s ORDER BY creado_en, id",
                    l => new LineaDeSolicitudRed(l.GetGuid(0), Utiles.Cuatro(l.GetDecimal(1))), ct, ("@i", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                await registro.BitacoraAsync(
                    tabla, id, enviada ? "cancelar" : "rechazar", new Dictionary<string, object?> { ["estado"] = "solicitada" },
                    new Dictionary<string, object?> { ["estado"] = enviada ? "cancelada" : "rechazada", ["motivo"] = motivo }, ct);
                await registro.EventoAsync(
                    actor, enviada ? EventosDeInventarios.SolicitudRedCancelada : EventosDeInventarios.SolicitudRedRechazada,
                    new CargaSolicitudRed(
                        id, f.Folio, f.Origen, f.Destino, f.Almacen ?? Guid.Empty, enviada ? "cancelada" : "rechazada", motivo, lineas, actor.UsuarioId, ahora), ct);
                return enviada ? await ObtenerEnviadaAsync(sesion, id, ct) : await ObtenerRecibidaAsync(sesion, id, ct);
            },
            cancelacion);
    }
}
