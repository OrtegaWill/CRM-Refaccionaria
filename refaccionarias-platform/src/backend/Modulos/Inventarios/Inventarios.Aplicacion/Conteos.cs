using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Serialization;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Inventarios.Dominio;

namespace Plataforma.Inventarios.Aplicacion;

public sealed record AlcanceDeConteoDto(Guid? UbicacionId, IReadOnlyList<Guid>? ConceptoIds);

/// <summary>
/// Una línea del conteo. Mientras el conteo está <c>abierto</c>, <c>existenciaFoto</c>, <c>movimientosDurante</c> y <c>diferencia</c> se omiten para todos (conteo a ciegas, FR-INV-009).
/// </summary>
public sealed record LineaDeConteoDto(
    Guid Id, Guid ConceptoId, string Codigo, string Nombre, Guid? UbicacionId, decimal? CantidadContada, bool NoContado,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? ExistenciaFoto,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? MovimientosDurante,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Diferencia,
    IReadOnlyList<Guid> ContadoPor);

public sealed record AjusteGeneradoDto(Guid Id, string Folio);

public sealed record ConteoDto(
    Guid Id, string Folio, Guid AlmacenId, string Tipo, AlcanceDeConteoDto Alcance, string Estado, PersonaDto AbiertoPor, DateTimeOffset AbiertoEn, PersonaDto? CerradoPor, DateTimeOffset? CerradoEn,
    PersonaDto? AutorizadoPor, DateTimeOffset? AutorizadoEn, Guid? AjusteId, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<LineaDeConteoDto>? Lineas,
    int Pagina, int Tamano, int TotalLineas, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AjusteGeneradoDto? Ajuste, int Version);

public sealed record PeticionDeConteo(Guid? AlmacenId, string? Tipo, Guid? UbicacionId, IReadOnlyList<Guid>? ConceptoIds);

public sealed record CapturaDeLinea(Guid? ConceptoId, decimal? Cantidad, Guid? UbicacionId);

public sealed record PeticionDeCaptura(IReadOnlyList<CapturaDeLinea>? Lineas, int? Version);

public sealed record PeticionDeCierre(int? Version);

public sealed record PeticionDeAutorizacionDeConteo(IReadOnlyList<Guid>? LineaIds, string? Motivo, Guid? AutorizacionId, int? Version);

public sealed record PeticionDeCancelacion(string? Motivo, int? Version);

public sealed record FiltroDeConteos(Guid? AlmacenId, string? Estado, DateTimeOffset? Desde, DateTimeOffset? Hasta);

/// <summary>
/// Conteo físico ciego (SPEC-INV-002 §5.1, FR-INV-009): abrir toma la foto de la existencia; capturar reemplaza la captura anterior (que queda en bitácora) y fija el corte de
/// cada línea que incluye (<c>movimientos durante</c>: de la apertura a esa captura; enmienda H-46); cerrar calcula <c>diferencia = contado − (foto + movimientos durante)</c>; autorizar genera un ajuste con folio y un movimiento <c>ajuste_conteo</c> por diferencia (BR-INV-005, AC-INV-07).
/// Lo no contado no genera diferencia (DEC-127 punto 1). Quien cuenta no autoriza sus diferencias (§7).
/// </summary>
public sealed class AdministrarConteos(
    IConexionOperacion operacion, ComandosSql sql, IConceptos conceptos, IUsuarios usuarios, FoliosDeInventarios folios, IPermisos permisos, IAutorizaciones autorizaciones,
    LibroDeMovimientos libro, RegistroDeCambios registro, IGeneradorIdentificador identificadores, IReloj reloj)
{
    private const string Seleccion =
        "SELECT id, folio, almacen_id, tipo, ubicacion_id, concepto_ids, estado, abierto_por, abierto_en, cerrado_por, cerrado_en, autorizado_por, autorizado_en, ajuste_id, version FROM inv_conteo ";

    private sealed record Fila(
        Guid Id, string Folio, Guid AlmacenId, string Tipo, Guid? UbicacionId, string? ConceptoIds, string Estado, Guid AbiertoPor, DateTimeOffset AbiertoEn, Guid? CerradoPor, DateTimeOffset? CerradoEn,
        Guid? AutorizadoPor, DateTimeOffset? AutorizadoEn, Guid? AjusteId, int Version);

    private static Fila Mapa(DbDataReader l) => new(
        l.GetGuid(0), l.GetString(1), l.GetGuid(2), l.GetString(3), Lectura.GuidONulo(l, 4), Lectura.TextoONulo(l, 5), l.GetString(6), l.GetGuid(7), ComandosSql.Fecha(l, 8), Lectura.GuidONulo(l, 9),
        Lectura.FechaONula(l, 10), Lectura.GuidONulo(l, 11), Lectura.FechaONula(l, 12), Lectura.GuidONulo(l, 13), l.GetInt32(14));

    private sealed record LineaFila(Guid Id, Guid ConceptoId, Guid? UbicacionId, decimal? Contada, bool NoContado, decimal Foto, decimal? Durante, decimal? Diferencia, string? ContadoPor);

    private const string SeleccionDeLinea = "SELECT id, concepto_id, ubicacion_id, cantidad_contada, no_contado, existencia_foto, movimientos_durante, diferencia, contado_por FROM inv_conteo_linea ";

    private static LineaFila MapaDeLinea(DbDataReader l) =>
        new(l.GetGuid(0), l.GetGuid(1), Lectura.GuidONulo(l, 2), Lectura.DecimalONulo(l, 3), l.GetBoolean(4), l.GetDecimal(5), Lectura.DecimalONulo(l, 6), Lectura.DecimalONulo(l, 7), Lectura.TextoONulo(l, 8));

    private static List<Guid> Contadores(string? json) => json is null ? [] : JsonSerializer.Deserialize<List<Guid>>(json) ?? [];

    private async Task<bool> PuedeLeerAsync(CancellationToken ct) =>
        await permisos.TieneAsync(PermisosDeInventarios.ConteoEjecutar, ct) || await permisos.TieneAsync(PermisosDeInventarios.AjusteAutorizar, ct);

    // ---- lectura ----

    private async Task<ConteoDto> ComoDtoAsync(SesionActual sesion, Fila f, string? q, ParametrosDePagina pagina, bool conLineas, AjusteGeneradoDto? ajuste, CancellationToken ct)
    {
        var personas = await usuarios.ObtenerAsync(new[] { f.AbiertoPor, f.CerradoPor, f.AutorizadoPor }.OfType<Guid>(), ct);
        var alcance = new AlcanceDeConteoDto(f.UbicacionId, f.ConceptoIds is null ? null : JsonSerializer.Deserialize<List<Guid>>(f.ConceptoIds));
        IReadOnlyList<LineaDeConteoDto>? lineas = null;
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM inv_conteo_linea WHERE conteo_id = @c AND empresa_id = @e AND sucursal_id = @s", ct, ("@c", f.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        if (conLineas)
        {
            var condicion = "conteo_id = @c AND empresa_id = @e AND sucursal_id = @s";
            var p = new List<(string, object?)> { ("@c", f.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
            if (!string.IsNullOrWhiteSpace(q))
            {
                var ids = await conceptos.BuscarIdsAsync(sesion.EmpresaId, q, null, ConsultarExistencias.TopeDeFiltroDeConceptos, ct);
                if (ids.Count == 0)
                {
                    return Armar(f, personas, alcance, [], 0, pagina, ajuste);
                }

                var (cond, pars) = ConsultarExistencias.EnLista("concepto_id", ids, "@q");
                condicion += cond;
                p.AddRange(pars);
                total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM inv_conteo_linea WHERE " + condicion, ct, [.. p]);
            }

            var filas = await sql.ListarAsync(SeleccionDeLinea + "WHERE " + condicion + " ORDER BY creado_en, id LIMIT @n OFFSET @o", MapaDeLinea, ct, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
            var nombres = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, [.. filas.Select(l => l.ConceptoId).Distinct()], ct);
            var ciego = f.Estado == "abierto";
            lineas =
            [
                .. filas.Where(l => nombres.ContainsKey(l.ConceptoId)).Select(l => new LineaDeConteoDto(
                    l.Id, l.ConceptoId, nombres[l.ConceptoId].Codigo, nombres[l.ConceptoId].Nombre, l.UbicacionId, l.Contada, l.NoContado,
                    ciego ? null : l.Foto, ciego ? null : l.Durante, ciego ? null : l.Diferencia, Contadores(l.ContadoPor))),
            ];
        }

        return Armar(f, personas, alcance, lineas, total, pagina, ajuste);
    }

    private static ConteoDto Armar(Fila f, IReadOnlyDictionary<Guid, UsuarioResumen> personas, AlcanceDeConteoDto alcance, IReadOnlyList<LineaDeConteoDto>? lineas, int total, ParametrosDePagina pagina, AjusteGeneradoDto? ajuste) =>
        new(
            f.Id, f.Folio, f.AlmacenId, f.Tipo, alcance, f.Estado, Nombres.Persona(personas, f.AbiertoPor), f.AbiertoEn, Nombres.PersonaONula(personas, f.CerradoPor), f.CerradoEn,
            Nombres.PersonaONula(personas, f.AutorizadoPor), f.AutorizadoEn, f.AjusteId, lineas, lineas is null ? 1 : pagina.Pagina, lineas is null ? 0 : pagina.Tamano, total, ajuste, f.Version);

    public async Task<Resultado<PaginaDeDatos<ConteoDto>>> ListarAsync(SesionActual sesion, FiltroDeConteos filtro, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        if (!await PuedeLeerAsync(ct))
        {
            return Resultado.Fallo<PaginaDeDatos<ConteoDto>>(ErroresInventarios.PermisoDenegado());
        }

        if (filtro.Estado is not null and not ("abierto" or "cerrado" or "autorizado" or "cancelado"))
        {
            return Resultado.Fallo<PaginaDeDatos<ConteoDto>>(ErroresInventarios.DatoInvalido("estado", "Debe ser abierto, cerrado, autorizado o cancelado."));
        }

        const string Filtro = " WHERE empresa_id = @e AND sucursal_id = @s AND (@a IS NULL OR almacen_id = @a) AND (@est IS NULL OR estado = @est) AND (@desde IS NULL OR abierto_en >= @desde) AND (@hasta IS NULL OR abierto_en <= @hasta)";
        (string, object?)[] p = [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@a", filtro.AlmacenId), ("@est", filtro.Estado), ("@desde", filtro.Desde is { } d ? Utiles.Truncar(d) : null), ("@hasta", filtro.Hasta is { } h ? Utiles.Truncar(h) : null)];
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM inv_conteo" + Filtro, ct, p);
        var filas = await sql.ListarAsync(Seleccion + Filtro + " ORDER BY abierto_en DESC, id DESC LIMIT @n OFFSET @o", Mapa, ct, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        var datos = new List<ConteoDto>();
        foreach (var f in filas)
        {
            datos.Add(await ComoDtoAsync(sesion, f, null, pagina, false, null, ct));
        }

        return Resultado.Correcto(new PaginaDeDatos<ConteoDto>(datos, pagina.Pagina, pagina.Tamano, total));
    }

    public async Task<Resultado<ConteoDto>> ObtenerAsync(SesionActual sesion, Guid id, string? q, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (!await PuedeLeerAsync(ct))
        {
            return Resultado.Fallo<ConteoDto>(ErroresInventarios.PermisoDenegado());
        }

        var f = await sql.PrimeroAsync(Seleccion + "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return f is null ? Resultado.Fallo<ConteoDto>(ErroresInventarios.NoExiste()) : Resultado.Correcto(await ComoDtoAsync(sesion, f, q, pagina, true, null, ct));
    }

    // ---- abrir ----

    public Task<Resultado<ConteoDto>> AbrirAsync(SesionActual sesion, PeticionDeConteo datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                var errores = new List<DetalleError>();
                if (datos.AlmacenId is null)
                {
                    errores.Add(new DetalleError("almacenId", "Es obligatorio."));
                }

                var tipo = datos.Tipo ?? string.Empty;
                if (tipo is not ("completo" or "ciclico"))
                {
                    errores.Add(new DetalleError("tipo", "Debe ser completo o ciclico."));
                }
                else if (tipo == "ciclico" && datos.UbicacionId is null && datos.ConceptoIds is not { Count: > 0 })
                {
                    errores.Add(new DetalleError("conceptoIds", "Un conteo cíclico exige conceptoIds o ubicacionId."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ConteoDto>(ErroresInventarios.DatosInvalidos(errores));
                }

                var actor = Actor.De(sesion);
                var almacen = datos.AlmacenId!.Value;

                // El almacén se bloquea mientras se abre: dos aperturas a la vez no pueden meter el mismo producto en dos conteos (§7).
                if (await sql.ContarAsync("SELECT COUNT(*) FROM inv_almacen WHERE id = @a AND empresa_id = @e AND sucursal_id = @s AND activo = 1 FOR UPDATE", ct, ("@a", almacen), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) == 0)
                {
                    return Resultado.Fallo<ConteoDto>(ErroresInventarios.NoExiste());
                }

                if (datos.UbicacionId is { } ubicacion
                    && await sql.ContarAsync("SELECT COUNT(*) FROM inv_ubicacion WHERE id = @u AND almacen_id = @a AND empresa_id = @e AND sucursal_id = @s", ct, ("@u", ubicacion), ("@a", almacen), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) == 0)
                {
                    return Resultado.Fallo<ConteoDto>(ErroresInventarios.NoExiste());
                }

                // El alcance: los productos con saldo en el almacén (o en la ubicación y las de abajo), o los que se piden.
                var alcance = new Dictionary<Guid, decimal>();
                if (tipo == "ciclico" && datos.ConceptoIds is { Count: > 0 })
                {
                    var pedidos = datos.ConceptoIds.Distinct().ToList();
                    var resumenes = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, pedidos, ct);
                    if (pedidos.Any(c => !resumenes.ContainsKey(c)))
                    {
                        return Resultado.Fallo<ConteoDto>(ErroresInventarios.NoExiste());
                    }

                    if (resumenes.Values.Any(c => !c.ManejaExistencias))
                    {
                        return Resultado.Fallo<ConteoDto>(ErroresInventarios.SinExistencias());
                    }

                    foreach (var lote in pedidos.Chunk(500))
                    {
                        foreach (var (c, e) in await sql.ListarAsync(
                            "SELECT concepto_id, existencia FROM inv_saldo WHERE empresa_id = @e AND sucursal_id = @s AND almacen_id = @a AND concepto_id IN (" + string.Join(", ", lote.Select((_, i) => "@c" + i)) + ")",
                            l => (l.GetGuid(0), l.GetDecimal(1)), ct, [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@a", almacen), .. lote.Select((c, i) => ("@c" + i, (object?)c))]))
                        {
                            alcance[c] = e;
                        }
                    }

                    foreach (var c in pedidos.Where(c => !alcance.ContainsKey(c)))
                    {
                        alcance[c] = 0m;
                    }
                }
                else
                {
                    var filtroUbicacion = datos.UbicacionId is null
                        ? string.Empty
                        : " AND s.concepto_id IN (SELECT pa.concepto_id FROM inv_producto_almacen pa WHERE pa.almacen_id = @a AND pa.ubicacion_id IN (SELECT id FROM u))";
                    var cte = datos.UbicacionId is null
                        ? string.Empty
                        : "WITH RECURSIVE u AS (SELECT id FROM inv_ubicacion WHERE id = @u UNION ALL SELECT x.id FROM inv_ubicacion x JOIN u ON x.padre_id = u.id) ";
                    foreach (var (c, e) in await sql.ListarAsync(
                        cte + "SELECT s.concepto_id, s.existencia FROM inv_saldo s WHERE s.empresa_id = @e AND s.sucursal_id = @s AND s.almacen_id = @a" + filtroUbicacion,
                        l => (l.GetGuid(0), l.GetDecimal(1)), ct, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@a", almacen), ("@u", datos.UbicacionId)))
                    {
                        alcance[c] = e;
                    }
                }

                if (alcance.Count == 0)
                {
                    return Resultado.Fallo<ConteoDto>(ErroresInventarios.ConteoAlcanceVacio());
                }

                foreach (var lote in alcance.Keys.Chunk(500))
                {
                    var abierto = await sql.ListarAsync(
                        "SELECT DISTINCT c.id, c.estado FROM inv_conteo c JOIN inv_conteo_linea l ON l.conteo_id = c.id WHERE c.empresa_id = @e AND c.sucursal_id = @s AND c.almacen_id = @a AND c.estado IN ('abierto', 'cerrado') AND l.concepto_id IN ("
                        + string.Join(", ", lote.Select((_, i) => "@c" + i)) + ") LIMIT 1",
                        l => (Id: l.GetGuid(0), Estado: l.GetString(1)), ct, [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@a", almacen), .. lote.Select((c, i) => ("@c" + i, (object?)c))]);
                    if (abierto.Count > 0)
                    {
                        return Resultado.Fallo<ConteoDto>(ErroresInventarios.ConteoProductoEnOtro(abierto[0].Id, abierto[0].Estado));
                    }
                }

                var folio = await folios.SiguienteAsync(sesion.SucursalId, "inv.conteo", ct);
                if (!folio.EsCorrecto)
                {
                    return Resultado.Fallo<ConteoDto>(folio.Error!);
                }

                var id = identificadores.Nuevo();
                var ahora = Utiles.Truncar(reloj.Ahora);
                _ = await sql.EjecutarAsync(
                    "INSERT INTO inv_conteo (id, empresa_id, sucursal_id, folio, almacen_id, tipo, ubicacion_id, concepto_ids, estado, abierto_por, abierto_en, " + Utiles.ColumnasDeCreacion + ") "
                    + "VALUES (@id, @e, @s, @folio, @a, @tipo, @u2, @ids, 'abierto', @u, @ahora, " + Utiles.ValoresDeCreacion + ")",
                    ct,
                    Utiles.Origen(actor, ahora).Con(
                        ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@folio", folio.Valor.Texto), ("@a", almacen), ("@tipo", tipo), ("@u2", datos.UbicacionId),
                        ("@ids", tipo == "ciclico" && datos.ConceptoIds is { Count: > 0 } ? JsonSerializer.Serialize(datos.ConceptoIds.Distinct()) : null)));
                foreach (var lote in alcance.Chunk(500))
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO inv_conteo_linea (id, empresa_id, sucursal_id, conteo_id, concepto_id, ubicacion_id, existencia_foto, creado_en) VALUES "
                        + string.Join(", ", lote.Select((_, i) => $"(@i{i}, @e, @s, @c, @p{i}, @ub, @f{i}, @ahora)")),
                        ct,
                        [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@c", id), ("@ub", datos.UbicacionId), ("@ahora", ahora),
                            .. lote.SelectMany((x, i) => new (string, object?)[] { ($"@i{i}", identificadores.Nuevo()), ($"@p{i}", x.Key), ($"@f{i}", x.Value) })]);
                }

                await registro.BitacoraAsync(
                    "inv_conteo", id, "abrir", null, new Dictionary<string, object?> { ["folio"] = folio.Valor.Texto, ["almacenId"] = almacen, ["tipo"] = tipo, ["productos"] = alcance.Count }, ct);
                return await DespuesDeCambiarAsync(sesion, id, ct);
            },
            cancelacion);
    }

    /// <summary>
    /// R27-2: bloquea el almacén (dos autorizaciones del mismo almacén no se cruzan) y busca, por cada línea, un <c>ajuste_conteo</c> de otro conteo registrado después de
    /// la apertura de este. La lectura es con bloqueo para ver lo confirmado mientras se esperaba. Un ajuste manual no cuenta (DEC-196).
    /// </summary>
    private async Task<IReadOnlyList<LineaConAjustePosterior>> AjustesPosterioresAsync(
        SesionActual sesion, Guid conteoId, Guid almacenId, DateTimeOffset abiertoEn, List<(Guid LineaId, Guid ConceptoId)> lineas, CancellationToken ct)
    {
        _ = await sql.ContarAsync("SELECT COUNT(*) FROM inv_almacen WHERE id = @a AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", ct, ("@a", almacenId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        var ajustados = new Dictionary<Guid, (Guid ConteoId, string Folio)>();
        foreach (var lote in lineas.Select(l => l.ConceptoId).Distinct().Chunk(500))
        {
            var filas = await sql.ListarAsync(
                "SELECT m.concepto_id, c.id, c.folio FROM inv_movimiento m JOIN inv_ajuste a ON a.id = m.origen_id JOIN inv_conteo c ON c.id = a.conteo_id "
                + "WHERE m.empresa_id = @e AND m.sucursal_id = @s AND m.almacen_id = @a AND m.tipo = @t AND m.creado_en > @desde AND c.id <> @self AND m.concepto_id IN ("
                + string.Join(", ", lote.Select((_, i) => "@c" + i)) + ") ORDER BY m.secuencia FOR SHARE",
                l => (Concepto: l.GetGuid(0), Conteo: l.GetGuid(1), Folio: l.GetString(2)), ct,
                [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@a", almacenId), ("@t", TiposDeMovimiento.AjusteConteo), ("@desde", abiertoEn.UtcDateTime), ("@self", conteoId), .. lote.Select((c, i) => ("@c" + i, (object?)c))]);
            foreach (var fila in filas)
            {
                ajustados[fila.Concepto] = (fila.Conteo, fila.Folio);
            }
        }

        if (ajustados.Count == 0)
        {
            return [];
        }

        var resumenes = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, ajustados.Keys.ToList(), ct);
        return lineas.Where(l => ajustados.ContainsKey(l.ConceptoId))
            .Select(l => new LineaConAjustePosterior(l.LineaId, l.ConceptoId, resumenes.TryGetValue(l.ConceptoId, out var r) ? r.Codigo : string.Empty, ajustados[l.ConceptoId].ConteoId, ajustados[l.ConceptoId].Folio))
            .ToList();
    }

    private async Task<Resultado<ConteoDto>> DespuesDeCambiarAsync(SesionActual sesion, Guid id, CancellationToken ct, AjusteGeneradoDto? ajuste = null)
    {
        var f = (await sql.PrimeroAsync(Seleccion + "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)))!;
        return Resultado.Correcto(await ComoDtoAsync(sesion, f, null, ParametrosDePagina.Normalizar(null, null), true, ajuste, ct));
    }

    private Task<Fila?> BloquearAsync(SesionActual sesion, Guid id, CancellationToken ct) =>
        sql.PrimeroAsync(Seleccion + "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));

    private async Task SubirVersionAsync(Actor actor, Guid id, string asignaciones, CancellationToken ct, params (string, object?)[] parametros) =>
        _ = await sql.EjecutarAsync(
            "UPDATE inv_conteo SET " + asignaciones + (asignaciones.Length > 0 ? ", " : string.Empty) + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
            ct, Utiles.Origen(actor, reloj.Ahora).Con(("@id", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)).Con(parametros));

    // ---- capturar ----

    public Task<Resultado<ConteoDto>> CapturarAsync(SesionActual sesion, Guid id, PeticionDeCaptura datos, CancellationToken cancelacion)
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

                if (datos.Lineas is not { Count: > 0 })
                {
                    errores.Add(new DetalleError("lineas", "Es obligatoria."));
                }

                var capturas = new List<(Guid Concepto, decimal Cantidad, Guid? Ubicacion)>();
                for (var i = 0; i < (datos.Lineas?.Count ?? 0); i++)
                {
                    var l = datos.Lineas![i];
                    if (l.ConceptoId is null)
                    {
                        errores.Add(new DetalleError($"lineas[{i}].conceptoId", "Es obligatorio."));
                        continue;
                    }

                    var c = Validacion.CantidadNoNegativa($"lineas[{i}].cantidad", l.Cantidad, errores);
                    capturas.Add((l.ConceptoId.Value, c, l.UbicacionId));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ConteoDto>(ErroresInventarios.DatosInvalidos(errores));
                }

                var actor = Actor.De(sesion);
                var conteo = await BloquearAsync(sesion, id, ct);
                if (conteo is null)
                {
                    return Resultado.Fallo<ConteoDto>(ErroresInventarios.NoExiste());
                }

                if (conteo.Version != datos.Version)
                {
                    return Resultado.Fallo<ConteoDto>(ErroresInventarios.VersionObsoleta());
                }

                if (conteo.Estado != "abierto")
                {
                    return Resultado.Fallo<ConteoDto>(ErroresInventarios.ConteoTransicion());
                }

                var lineas = (await sql.ListarAsync(SeleccionDeLinea + "WHERE conteo_id = @c AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", MapaDeLinea, ct, ("@c", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)))
                    .ToDictionary(l => l.ConceptoId);
                var nuevos = capturas.Select(c => c.Concepto).Distinct().Where(c => !lineas.ContainsKey(c)).ToList();
                if (nuevos.Count > 0)
                {
                    // Algo no esperado: se agrega si el producto es válido y no está en otro conteo abierto del almacén.
                    var resumenes = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, nuevos, ct);
                    if (nuevos.Any(c => !resumenes.ContainsKey(c)))
                    {
                        return Resultado.Fallo<ConteoDto>(ErroresInventarios.NoExiste());
                    }

                    if (resumenes.Values.Any(c => !c.ManejaExistencias))
                    {
                        return Resultado.Fallo<ConteoDto>(ErroresInventarios.SinExistencias());
                    }

                    // Como al abrir, el almacén se bloquea antes de mirar los otros conteos: dos capturas a la vez no pueden meter el mismo producto en dos (§7).
                    _ = await sql.ContarAsync("SELECT COUNT(*) FROM inv_almacen WHERE id = @a AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", ct, ("@a", conteo.AlmacenId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));

                    var enOtro = await sql.ListarAsync(
                        "SELECT DISTINCT c.id, c.estado FROM inv_conteo c JOIN inv_conteo_linea l ON l.conteo_id = c.id WHERE c.empresa_id = @e AND c.sucursal_id = @s AND c.almacen_id = @a AND c.estado IN ('abierto', 'cerrado') AND c.id <> @self AND l.concepto_id IN ("
                        + string.Join(", ", nuevos.Select((_, i) => "@c" + i)) + ") LIMIT 1",
                        l => (Id: l.GetGuid(0), Estado: l.GetString(1)), ct, [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@a", conteo.AlmacenId), ("@self", id), .. nuevos.Select((c, i) => ("@c" + i, (object?)c))]);
                    if (enOtro.Count > 0)
                    {
                        return Resultado.Fallo<ConteoDto>(ErroresInventarios.ConteoProductoEnOtro(enOtro[0].Id, enOtro[0].Estado));
                    }

                }

                // El corte (H-46): con los saldos bloqueados no hay movimiento del concepto a medias; cada uno queda entero antes o después de esta captura.
                var existencias = await BloquearExistenciasAsync(sesion, conteo.AlmacenId, capturas.Select(c => c.Concepto), ct);
                foreach (var c in nuevos)
                {
                    // La foto del agregado es lo que había al abrir: la existencia de ahora menos lo movido desde entonces.
                    var foto = existencias[c] - await MovidoDesdeAsync(sesion, conteo.AlmacenId, c, conteo.AbiertoEn, ct);
                    var lineaId = identificadores.Nuevo();
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO inv_conteo_linea (id, empresa_id, sucursal_id, conteo_id, concepto_id, existencia_foto, creado_en) VALUES (@i, @e, @s, @c, @p, @f, @ahora)", ct,
                        ("@i", lineaId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@c", id), ("@p", c), ("@f", foto), ("@ahora", Utiles.Truncar(reloj.Ahora)));
                    lineas[c] = new LineaFila(lineaId, c, null, null, false, foto, null, null, null);
                }

                var cambios = new List<Dictionary<string, object?>>();
                foreach (var (concepto, cantidad, ubicacion) in capturas)
                {
                    var linea = lineas[concepto];
                    var contadores = Contadores(linea.ContadoPor);
                    if (!contadores.Contains(actor.UsuarioId!.Value))
                    {
                        contadores.Add(actor.UsuarioId.Value);
                    }

                    _ = await sql.EjecutarAsync(
                        "UPDATE inv_conteo_linea SET cantidad_contada = @q, movimientos_durante = @d, no_contado = 0, ubicacion_id = COALESCE(@u, ubicacion_id), contado_por = @cp, actualizado_en = @ahora WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                        ct, ("@q", cantidad), ("@d", existencias[concepto] - linea.Foto), ("@u", ubicacion), ("@cp", JsonSerializer.Serialize(contadores)), ("@ahora", Utiles.Truncar(reloj.Ahora)), ("@id", linea.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                    lineas[concepto] = linea with { Contada = cantidad, ContadoPor = JsonSerializer.Serialize(contadores) };

                    // Una captura nueva reemplaza la anterior y la anterior queda en bitácora (SPEC-INV-002 duda T3).
                    cambios.Add(new Dictionary<string, object?> { ["conceptoId"] = concepto, ["anterior"] = linea.Contada, ["cantidad"] = cantidad });
                }

                await SubirVersionAsync(actor, id, string.Empty, ct);
                await registro.BitacoraAsync("inv_conteo", id, "capturar", null, new Dictionary<string, object?> { ["capturas"] = cambios }, ct);
                return await DespuesDeCambiarAsync(sesion, id, ct);
            },
            cancelacion);
    }

    /// <summary>
    /// La existencia de cada concepto en el almacén, con el saldo bloqueado. Mismo orden que el libro (el almacén y después los saldos por concepto ascendente); el saldo
    /// que falte se crea en cero, para que también la primera entrada de un producto espere el corte.
    /// </summary>
    private async Task<Dictionary<Guid, decimal>> BloquearExistenciasAsync(SesionActual sesion, Guid almacenId, IEnumerable<Guid> conceptoIds, CancellationToken ct)
    {
        const string Saldo = "SELECT existencia FROM inv_saldo WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c AND almacen_id = @a FOR UPDATE";
        _ = await sql.ContarAsync("SELECT COUNT(*) FROM inv_almacen WHERE id = @a AND empresa_id = @e AND sucursal_id = @s FOR SHARE", ct, ("@a", almacenId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        var existencias = new Dictionary<Guid, decimal>();
        foreach (var concepto in conceptoIds.Distinct().Order(Comparer<Guid>.Create(Utiles.Comparar)))
        {
            (string, object?)[] p = [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@c", concepto), ("@a", almacenId)];
            var filas = await sql.ListarAsync(Saldo, l => l.GetDecimal(0), ct, p);
            if (filas.Count == 0)
            {
                _ = await sql.EjecutarAsync(
                    "INSERT INTO inv_saldo (id, empresa_id, sucursal_id, concepto_id, almacen_id, existencia, reservado, en_transito, actualizado_en, version) "
                    + "VALUES (@id, @e, @s, @c, @a, 0, 0, 0, @ahora, 1) ON DUPLICATE KEY UPDATE version = version",
                    ct, [.. p, ("@id", identificadores.Nuevo()), ("@ahora", Utiles.Truncar(reloj.Ahora))]);
                filas = await sql.ListarAsync(Saldo, l => l.GetDecimal(0), ct, p);
            }

            existencias[concepto] = filas[0];
        }

        return existencias;
    }

    /// <summary>La suma con signo de los movimientos del concepto en el almacén desde un momento. Se llama con su saldo ya bloqueado.</summary>
    private async Task<decimal> MovidoDesdeAsync(SesionActual sesion, Guid almacenId, Guid conceptoId, DateTimeOffset desde, CancellationToken ct) =>
        (await sql.ListarAsync(
            "SELECT COALESCE(SUM(sentido * cantidad), 0) FROM inv_movimiento WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c AND almacen_id = @a AND creado_en > @desde",
            l => l.GetDecimal(0), ct, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@c", conceptoId), ("@a", almacenId), ("@desde", desde.UtcDateTime)))[0];

    // ---- cerrar ----

    public Task<Resultado<ConteoDto>> CerrarAsync(SesionActual sesion, Guid id, PeticionDeCierre datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                if (datos.Version is null)
                {
                    return Resultado.Fallo<ConteoDto>(ErroresInventarios.DatoInvalido("version", "Es obligatoria."));
                }

                var actor = Actor.De(sesion);
                var conteo = await BloquearAsync(sesion, id, ct);
                if (conteo is null)
                {
                    return Resultado.Fallo<ConteoDto>(ErroresInventarios.NoExiste());
                }

                if (conteo.Version != datos.Version)
                {
                    return Resultado.Fallo<ConteoDto>(ErroresInventarios.VersionObsoleta());
                }

                if (conteo.Estado != "abierto")
                {
                    return Resultado.Fallo<ConteoDto>(ErroresInventarios.ConteoTransicion());
                }

                var lineas = await sql.ListarAsync(SeleccionDeLinea + "WHERE conteo_id = @c AND empresa_id = @e AND sucursal_id = @s ORDER BY creado_en, id FOR UPDATE", MapaDeLinea, ct, ("@c", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                if (lineas.All(l => l.Contada is null))
                {
                    return Resultado.Fallo<ConteoDto>(ErroresInventarios.ConteoSinCapturas());
                }

                // Capturada sin corte (antes de la enmienda H-46): no se adivina cuándo se contó.
                var sinCorte = lineas.Where(l => l.Contada is not null && l.Durante is null).ToList();
                if (sinCorte.Count > 0)
                {
                    var resumenes = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, sinCorte.Select(l => l.ConceptoId).ToList(), ct);
                    return Resultado.Fallo<ConteoDto>(ErroresInventarios.ConteoRecapturaRequerida(
                        sinCorte.Select(l => new LineaSinCorte(l.Id, l.ConceptoId, resumenes.TryGetValue(l.ConceptoId, out var r) ? r.Codigo : string.Empty)).ToList()));
                }

                // El corte de cada línea se fijó al capturarla: lo movido después no entra en la diferencia (§8).
                var ahora = Utiles.Truncar(reloj.Ahora);
                foreach (var l in lineas)
                {
                    var durante = l.Contada is null ? null : l.Durante;
                    decimal? diferencia = l.Contada is { } contada ? contada - (l.Foto + durante!.Value) : null;
                    _ = await sql.EjecutarAsync(
                        "UPDATE inv_conteo_linea SET movimientos_durante = @d, diferencia = @dif, no_contado = @nc, actualizado_en = @ahora WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                        ct, ("@d", durante), ("@dif", diferencia), ("@nc", l.Contada is null), ("@ahora", ahora), ("@id", l.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                }

                await SubirVersionAsync(actor, id, "estado = 'cerrado', cerrado_por = @u, cerrado_en = @ahora", ct);
                await registro.BitacoraAsync("inv_conteo", id, "cerrar", new Dictionary<string, object?> { ["estado"] = "abierto" }, new Dictionary<string, object?> { ["estado"] = "cerrado", ["lineas"] = lineas.Count }, ct);
                await registro.EventoAsync(actor, EventosDeInventarios.ConteoCerrado, await FotoDeDocumento.ConteoAsync(sql, actor, id, ct), ct);
                return await DespuesDeCambiarAsync(sesion, id, ct);
            },
            cancelacion);
    }

    // ---- cancelar ----

    public Task<Resultado<ConteoDto>> CancelarAsync(SesionActual sesion, Guid id, PeticionDeCancelacion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                var errores = new List<DetalleError>();
                var motivo = Validacion.Texto("motivo", datos.Motivo, 200, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ConteoDto>(ErroresInventarios.ConteoMotivoRequerido());
                }

                if (datos.Version is null)
                {
                    return Resultado.Fallo<ConteoDto>(ErroresInventarios.DatoInvalido("version", "Es obligatoria."));
                }

                var actor = Actor.De(sesion);
                var conteo = await BloquearAsync(sesion, id, ct);
                if (conteo is null)
                {
                    return Resultado.Fallo<ConteoDto>(ErroresInventarios.NoExiste());
                }

                if (conteo.Version != datos.Version)
                {
                    return Resultado.Fallo<ConteoDto>(ErroresInventarios.VersionObsoleta());
                }

                if (conteo.Estado is not ("abierto" or "cerrado"))
                {
                    return Resultado.Fallo<ConteoDto>(ErroresInventarios.ConteoTransicion());
                }

                await SubirVersionAsync(actor, id, "estado = 'cancelado', cancelado_por = @u, cancelado_en = @ahora, cancelacion_motivo = @m", ct, ("@m", motivo));
                await registro.BitacoraAsync("inv_conteo", id, "cancelar", new Dictionary<string, object?> { ["estado"] = conteo.Estado }, new Dictionary<string, object?> { ["estado"] = "cancelado", ["motivo"] = motivo }, ct);
                await registro.EventoAsync(actor, EventosDeInventarios.ConteoCancelado, await FotoDeDocumento.ConteoAsync(sql, actor, id, ct), ct);
                return await DespuesDeCambiarAsync(sesion, id, ct);
            },
            cancelacion);
    }

    // ---- autorizar ----

    public Task<Resultado<ConteoDto>> AutorizarAsync(SesionActual sesion, Guid id, PeticionDeAutorizacionDeConteo datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                var errores = new List<DetalleError>();
                var motivo = Validacion.TextoOpcional("motivo", datos.Motivo, 200, errores);
                if (datos.Version is null)
                {
                    errores.Add(new DetalleError("version", "Es obligatoria."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ConteoDto>(ErroresInventarios.DatosInvalidos(errores));
                }

                var actor = Actor.De(sesion);
                var conteo = await BloquearAsync(sesion, id, ct);
                if (conteo is null)
                {
                    return Resultado.Fallo<ConteoDto>(ErroresInventarios.NoExiste());
                }

                if (conteo.Version != datos.Version)
                {
                    return Resultado.Fallo<ConteoDto>(ErroresInventarios.VersionObsoleta());
                }

                if (conteo.Estado != "cerrado")
                {
                    return Resultado.Fallo<ConteoDto>(ErroresInventarios.ConteoTransicion());
                }

                var lineas = await sql.ListarAsync(SeleccionDeLinea + "WHERE conteo_id = @c AND empresa_id = @e AND sucursal_id = @s ORDER BY creado_en, id FOR UPDATE", MapaDeLinea, ct, ("@c", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));

                // Quien cuenta no autoriza sus diferencias: aunque la línea que capturó no sea de las que autoriza (§7).
                if (lineas.Any(l => Contadores(l.ContadoPor).Contains(sesion.UsuarioId)))
                {
                    return Resultado.Fallo<ConteoDto>(ErroresInventarios.ConteoAutorizacionDelContador());
                }

                var elegidas = lineas.Where(l => l.Diferencia is { } d && d != 0m && (datos.LineaIds is null || datos.LineaIds.Contains(l.Id))).ToList();
                var total = elegidas.Sum(l => Math.Abs(l.Diferencia!.Value));

                if (elegidas.Count > 0)
                {
                    var posteriores = await AjustesPosterioresAsync(sesion, conteo.Id, conteo.AlmacenId, conteo.AbiertoEn, elegidas.Select(l => (l.Id, l.ConceptoId)).ToList(), ct);
                    if (posteriores.Count > 0)
                    {
                        return Resultado.Fallo<ConteoDto>(ErroresInventarios.ConteoAjustePosterior(posteriores));
                    }
                }

                // Fuera del límite de quien autoriza (BR-CORE-004): 428 con la acción de autorizar ajustes, ligado a las líneas y a las diferencias que se aplican.
                Guid? autorizacionId = null;
                if (total > 0)
                {
                    var concedido = (await permisos.DeLaSesionAsync(ct)).De(PermisosDeInventarios.AjusteAutorizar);
                    if (concedido is null || (concedido.Limite is { } limite && limite < total))
                    {
                        var documento = Utiles.IdentificadorDe("inv.conteo|" + id + "|" + string.Join(';', elegidas.Select(l => l.Id + ":" + Utiles.Texto(l.Diferencia!.Value))) + "|" + (motivo ?? "-"));
                        var detalles = await DetallesDeAutorizacion.ArmarAsync(
                            conceptos, sesion.EmpresaId,
                            [
                                new DetalleDeAutorizacion("Almacén", await DetallesDeAutorizacion.NombreDeAlmacenAsync(sql, sesion.EmpresaId, sesion.SucursalId, conteo.AlmacenId, ct)),
                                new DetalleDeAutorizacion("Motivo", motivo ?? string.Empty),
                            ],
                            elegidas.Select(l => (l.ConceptoId, l.Diferencia!.Value)), true, ct);
                        var autorizada = await autorizaciones.ExigirAsync(
                            new PeticionDeAutorizacion(
                                PermisosDeInventarios.AjusteAutorizar, "inv.conteo", documento, total, UnidadDeValor.Cantidad, concedido?.Limite ?? 0m, true, datos.AutorizacionId, motivo,
                                "Ajuste por las diferencias de un conteo", detalles,
                                // §7: quien contó cualquier línea del conteo no aprueba, y ningún parámetro lo permite.
                                Excluidos: [.. lineas.SelectMany(l => Contadores(l.ContadoPor)).Distinct().Select(u => new ExclusionDeAutorizador(u, false))]), ct);
                        if (!autorizada.EsCorrecto)
                        {
                            return Resultado.Fallo<ConteoDto>(autorizada.Error!);
                        }

                        autorizacionId = autorizada.Valor;

                        // Tampoco por el 428: quien contó no aprueba la excepción de su propia diferencia (§7). Al fallar, el consumo se revierte.
                        if ((await autorizaciones.ResolucionAsync(autorizada.Valor, ct)) is { } resolucion && lineas.Any(l => Contadores(l.ContadoPor).Contains(resolucion.AutorizadorId)))
                        {
                            return Resultado.Fallo<ConteoDto>(ErroresInventarios.ConteoAutorizacionDelContador());
                        }
                    }
                }

                AjusteGeneradoDto? generado = null;
                Guid? ajusteId = null;
                if (elegidas.Count > 0)
                {
                    var unidad = libro.Nueva(actor);
                    var bloqueo = await unidad.BloquearAsync(elegidas.Select(l => (l.ConceptoId, conteo.AlmacenId)), true, ct);
                    if (!bloqueo.EsCorrecto)
                    {
                        return Resultado.Fallo<ConteoDto>(bloqueo.Error!);
                    }

                    var folio = await folios.SiguienteAsync(sesion.SucursalId, "inv.ajuste", ct);
                    if (!folio.EsCorrecto)
                    {
                        return Resultado.Fallo<ConteoDto>(folio.Error!);
                    }

                    ajusteId = identificadores.Nuevo();
                    var ahora = Utiles.Truncar(reloj.Ahora);
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO inv_ajuste (id, empresa_id, sucursal_id, folio, clase, almacen_id, observaciones, estado, conteo_id, solicitado_por, solicitado_en, autorizado_por, autorizado_en, autoautorizada, resolucion_motivo, autorizacion_id, "
                        + Utiles.ColumnasDeCreacion + ") VALUES (@id, @e, @s, @folio, 'ajuste', @a, @obs, 'autorizado', @conteo, @sol, @solen, @u, @ahora, @auto, @mot, @aut, " + Utiles.ValoresDeCreacion + ")",
                        ct,
                        Utiles.Origen(actor, ahora).Con(
                            ("@id", ajusteId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@folio", folio.Valor.Texto), ("@a", conteo.AlmacenId), ("@obs", "Conteo " + conteo.Folio), ("@conteo", id),
                            ("@sol", conteo.CerradoPor ?? conteo.AbiertoPor), ("@solen", conteo.CerradoEn ?? conteo.AbiertoEn), ("@auto", (conteo.CerradoPor ?? conteo.AbiertoPor) == sesion.UsuarioId), ("@mot", motivo), ("@aut", autorizacionId)));
                    foreach (var l in elegidas)
                    {
                        var lineaDeAjuste = identificadores.Nuevo();
                        var sentido = l.Diferencia > 0 ? 1 : -1;
                        var cantidad = Math.Abs(l.Diferencia!.Value);
                        var costo = unidad.CostoVigente(l.ConceptoId);
                        if (sentido > 0 && costo is null)
                        {
                            return Resultado.Fallo<ConteoDto>(ErroresInventarios.CostoRequerido());
                        }

                        var aplicado = await unidad.AplicarAsync(
                            new SolicitudDeMovimiento
                            {
                                Origen = new OrigenDocumento(OrigenesDeInventario.LineaDeAjuste, ajusteId.Value, lineaDeAjuste),
                                Tipo = TiposDeMovimiento.AjusteConteo,
                                Sentido = sentido,
                                ConceptoId = l.ConceptoId,
                                AlmacenId = conteo.AlmacenId,
                                Cantidad = cantidad,
                                CostoUnitario = sentido > 0 ? costo : null,
                                AutorizacionConsumidaId = autorizacionId,
                                Observaciones = "Conteo " + conteo.Folio,
                                PermiteNegativo = false,
                            },
                            ct);
                        if (!aplicado.EsCorrecto)
                        {
                            return Resultado.Fallo<ConteoDto>(aplicado.Error!);
                        }

                        _ = await sql.EjecutarAsync(
                            "INSERT INTO inv_ajuste_linea (id, empresa_id, sucursal_id, ajuste_id, concepto_id, sentido, cantidad, costo_unitario, movimiento_id, creado_en) VALUES (@i, @e, @s, @aj, @c, @sen, @q, @k, @m, @ahora)",
                            ct, ("@i", lineaDeAjuste), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@aj", ajusteId), ("@c", l.ConceptoId), ("@sen", sentido), ("@q", cantidad),
                            ("@k", sentido > 0 ? costo : null), ("@m", aplicado.Valor.Resultado.MovimientoId), ("@ahora", ahora));
                    }

                    await unidad.GuardarAsync(ct);
                    generado = new AjusteGeneradoDto(ajusteId.Value, folio.Valor.Texto);
                    await registro.EventoAsync(actor, EventosDeInventarios.AjusteAutorizado, await FotoDeDocumento.AjusteAsync(sql, actor, ajusteId.Value, ct), ct);
                }

                foreach (var l in lineas)
                {
                    _ = await sql.EjecutarAsync(
                        "UPDATE inv_conteo_linea SET resolucion = @r WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", ct,
                        ("@r", elegidas.Contains(l) ? "autorizada" : "descartada"), ("@id", l.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                }

                await SubirVersionAsync(actor, id, "estado = 'autorizado', autorizado_por = @u, autorizado_en = @ahora, ajuste_id = @aj", ct, ("@aj", ajusteId));
                await registro.BitacoraAsync(
                    "inv_conteo", id, "autorizar", new Dictionary<string, object?> { ["estado"] = "cerrado" },
                    new Dictionary<string, object?> { ["estado"] = "autorizado", ["lineasAutorizadas"] = elegidas.Count, ["ajusteId"] = ajusteId, ["motivo"] = motivo }, ct, autorizacionId);
                await registro.EventoAsync(actor, EventosDeInventarios.ConteoAutorizado, await FotoDeDocumento.ConteoAsync(sql, actor, id, ct), ct);
                return await DespuesDeCambiarAsync(sesion, id, ct, generado);
            },
            cancelacion);
    }
}
