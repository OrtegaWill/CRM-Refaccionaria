using System.Data.Common;
using System.Text.Json.Serialization;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Inventarios.Dominio;

namespace Plataforma.Inventarios.Aplicacion;

public sealed record LineaDeAjusteDto(
    Guid Id, Guid ConceptoId, string Codigo, string Nombre, int Sentido, decimal Cantidad, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CostoUnitario, Guid? MovimientoId);

public sealed record AjusteDto(
    Guid Id, string Folio, string Clase, Guid AlmacenId, Guid? MotivoId, string? Observaciones, string Estado, Guid? ConteoId, Guid? TraspasoId, PersonaDto SolicitadoPor, DateTimeOffset SolicitadoEn,
    PersonaDto? AutorizadoPor, DateTimeOffset? AutorizadoEn, bool Autoautorizada, IReadOnlyList<LineaDeAjusteDto> Lineas, int Version);

public sealed record LineaDeAjusteNueva(Guid? ConceptoId, int? Sentido, decimal? Cantidad, decimal? CostoUnitario);

/// <summary><c>AjusteId</c> (opcional) es el identificador que genera la terminal y pasa a ser el del documento: con él se evita duplicar un envío sin respuesta (IT-167).</summary>
public sealed record PeticionDeAjuste(string? Clase, Guid? AlmacenId, Guid? MotivoId, string? Observaciones, IReadOnlyList<LineaDeAjusteNueva>? Lineas, Guid? AjusteId = null);

public sealed record PeticionDeResolucionDeAjuste(string? Motivo, Guid? AutorizacionId, int? Version);

public sealed record FiltroDeAjustes(string? Estado, string? Clase, Guid? AlmacenId, Guid? ConceptoId, DateTimeOffset? Desde, DateTimeOffset? Hasta);

/// <summary>
/// Ajustes y mermas con autorización (SPEC-INV-002 §5.1, BR-INV-005): se solicitan con motivo del catálogo, se autorizan con el límite de quien autoriza (BR-CORE-004) y su autorización
/// genera un movimiento por línea con origen en la línea del ajuste. Un ajuste nunca deja el saldo en negativo (duda T4). El que nace del cierre de un traspaso con diferencia
/// documenta una pérdida que ya salió del inventario y no genera movimientos (DEC-122 punto 3).
/// </summary>
public sealed class AdministrarAjustes(
    IConexionOperacion operacion, ComandosSql sql, IConceptos conceptos, IUsuarios usuarios, FoliosDeInventarios folios, IPermisos permisos, IAutorizaciones autorizaciones, IParametros parametros, IMotivos motivos,
    LibroDeMovimientos libro, RegistroDeCambios registro, IGeneradorIdentificador identificadores, IReloj reloj)
{
    private const string Seleccion =
        "SELECT id, folio, clase, almacen_id, motivo_id, observaciones, estado, conteo_id, traspaso_id, solicitado_por, solicitado_en, autorizado_por, autorizado_en, autoautorizada, version FROM inv_ajuste a ";

    private sealed record Fila(
        Guid Id, string Folio, string Clase, Guid AlmacenId, Guid? MotivoId, string? Observaciones, string Estado, Guid? ConteoId, Guid? TraspasoId, Guid SolicitadoPor, DateTimeOffset SolicitadoEn,
        Guid? AutorizadoPor, DateTimeOffset? AutorizadoEn, bool Autoautorizada, int Version);

    private static Fila Mapa(DbDataReader l) => new(
        l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetGuid(3), Lectura.GuidONulo(l, 4), Lectura.TextoONulo(l, 5), l.GetString(6), Lectura.GuidONulo(l, 7), Lectura.GuidONulo(l, 8), l.GetGuid(9),
        ComandosSql.Fecha(l, 10), Lectura.GuidONulo(l, 11), Lectura.FechaONula(l, 12), l.GetBoolean(13), l.GetInt32(14));

    private sealed record LineaFila(Guid Id, Guid ConceptoId, int Sentido, decimal Cantidad, decimal? Costo, Guid? MovimientoId);

    private static LineaFila MapaDeLinea(DbDataReader l) => new(l.GetGuid(0), l.GetGuid(1), l.GetInt32(2), l.GetDecimal(3), Lectura.DecimalONulo(l, 4), Lectura.GuidONulo(l, 5));

    private const string SeleccionDeLinea = "SELECT id, concepto_id, sentido, cantidad, costo_unitario, movimiento_id FROM inv_ajuste_linea ";

    /// <summary>Quien autoriza ve todos los ajustes; quien solo solicita, los suyos (SPEC-INV-002 §5.1). Nulo: no puede leer.</summary>
    private async Task<bool?> VeTodosAsync(CancellationToken ct) =>
        await permisos.TieneAsync(PermisosDeInventarios.AjusteAutorizar, ct) ? true : await permisos.TieneAsync(PermisosDeInventarios.AjusteSolicitar, ct) ? false : null;

    private async Task<AjusteDto> ComoDtoAsync(SesionActual sesion, Fila f, CancellationToken ct)
    {
        var lineas = await sql.ListarAsync(SeleccionDeLinea + "WHERE ajuste_id = @a AND empresa_id = @e AND sucursal_id = @s ORDER BY creado_en, id", MapaDeLinea, ct, ("@a", f.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        var nombres = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, [.. lineas.Select(l => l.ConceptoId).Distinct()], ct);
        var personas = await usuarios.ObtenerAsync(new[] { f.SolicitadoPor, f.AutorizadoPor }.OfType<Guid>(), ct);
        var verCosto = await permisos.TieneAsync(PermisosDeCatalogoCosto.CostoConsultar, ct);
        return new AjusteDto(
            f.Id, f.Folio, f.Clase, f.AlmacenId, f.MotivoId, f.Observaciones, f.Estado, f.ConteoId, f.TraspasoId, Nombres.Persona(personas, f.SolicitadoPor), f.SolicitadoEn,
            Nombres.PersonaONula(personas, f.AutorizadoPor), f.AutorizadoEn, f.Autoautorizada,
            [.. lineas.Where(l => nombres.ContainsKey(l.ConceptoId)).Select(l => new LineaDeAjusteDto(l.Id, l.ConceptoId, nombres[l.ConceptoId].Codigo, nombres[l.ConceptoId].Nombre, l.Sentido, l.Cantidad, verCosto ? l.Costo : null, l.MovimientoId))],
            f.Version);
    }

    public async Task<Resultado<PaginaDeDatos<AjusteDto>>> ListarAsync(SesionActual sesion, FiltroDeAjustes filtro, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        if (await VeTodosAsync(ct) is not { } todos)
        {
            return Resultado.Fallo<PaginaDeDatos<AjusteDto>>(ErroresInventarios.PermisoDenegado());
        }

        if ((filtro.Estado is not null and not ("solicitado" or "autorizado" or "rechazado")) || (filtro.Clase is not null and not ("ajuste" or "merma")))
        {
            return Resultado.Fallo<PaginaDeDatos<AjusteDto>>(ErroresInventarios.DatoInvalido("estado", "Estado o clase no válidos."));
        }

        const string Filtro =
            " WHERE a.empresa_id = @e AND a.sucursal_id = @s AND (@propios = 0 OR a.solicitado_por = @u) AND (@est IS NULL OR a.estado = @est) AND (@cl IS NULL OR a.clase = @cl) AND (@al IS NULL OR a.almacen_id = @al) "
            + "AND (@c IS NULL OR EXISTS (SELECT 1 FROM inv_ajuste_linea x WHERE x.ajuste_id = a.id AND x.concepto_id = @c)) AND (@desde IS NULL OR a.solicitado_en >= @desde) AND (@hasta IS NULL OR a.solicitado_en <= @hasta)";
        (string, object?)[] p =
        [
            ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@propios", todos ? 0 : 1), ("@u", sesion.UsuarioId), ("@est", filtro.Estado), ("@cl", filtro.Clase), ("@al", filtro.AlmacenId), ("@c", filtro.ConceptoId),
            ("@desde", filtro.Desde is { } d ? Utiles.Truncar(d) : null), ("@hasta", filtro.Hasta is { } h ? Utiles.Truncar(h) : null),
        ];
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM inv_ajuste a" + Filtro, ct, p);
        var filas = await sql.ListarAsync(Seleccion + Filtro + " ORDER BY a.solicitado_en DESC, a.id DESC LIMIT @n OFFSET @o", Mapa, ct, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        var datos = new List<AjusteDto>();
        foreach (var f in filas)
        {
            datos.Add(await ComoDtoAsync(sesion, f, ct));
        }

        return Resultado.Correcto(new PaginaDeDatos<AjusteDto>(datos, pagina.Pagina, pagina.Tamano, total));
    }

    public async Task<Resultado<AjusteDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (await VeTodosAsync(ct) is not { } todos)
        {
            return Resultado.Fallo<AjusteDto>(ErroresInventarios.PermisoDenegado());
        }

        var f = await sql.PrimeroAsync(
            Seleccion + "WHERE a.id = @id AND a.empresa_id = @e AND a.sucursal_id = @s AND (@propios = 0 OR a.solicitado_por = @u)", Mapa, ct,
            ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@propios", todos ? 0 : 1), ("@u", sesion.UsuarioId));
        return f is null ? Resultado.Fallo<AjusteDto>(ErroresInventarios.NoExiste()) : Resultado.Correcto(await ComoDtoAsync(sesion, f, ct));
    }

    // ---- solicitar ----

    public Task<Resultado<AjusteDto>> SolicitarAsync(SesionActual sesion, PeticionDeAjuste datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                var errores = new List<DetalleError>();
                var clase = datos.Clase ?? string.Empty;
                if (clase is not ("ajuste" or "merma"))
                {
                    errores.Add(new DetalleError("clase", "Debe ser ajuste o merma."));
                }

                if (datos.AlmacenId is null)
                {
                    errores.Add(new DetalleError("almacenId", "Es obligatorio."));
                }

                var observaciones = Validacion.TextoOpcional("observaciones", datos.Observaciones, 500, errores);
                Validacion.IdentificadorDeTerminal("ajusteId", datos.AjusteId, errores);
                if (datos.Lineas is not { Count: > 0 })
                {
                    if (errores.Count > 0)
                    {
                        return Resultado.Fallo<AjusteDto>(ErroresInventarios.DatosInvalidos(errores));
                    }

                    return Resultado.Fallo<AjusteDto>(ErroresInventarios.AjusteSinLineas());
                }

                var lineas = new List<(Guid Concepto, int Sentido, decimal Cantidad, decimal? Costo)>();
                var conCosto = false;
                for (var i = 0; i < datos.Lineas.Count; i++)
                {
                    var l = datos.Lineas[i];
                    if (l.ConceptoId is null)
                    {
                        errores.Add(new DetalleError($"lineas[{i}].conceptoId", "Es obligatorio."));
                    }

                    if (l.Sentido is not (1 or -1))
                    {
                        errores.Add(new DetalleError($"lineas[{i}].sentido", "Debe ser 1 (entrada) o -1 (salida)."));
                    }
                    else if (clase == "merma" && l.Sentido == 1)
                    {
                        errores.Add(new DetalleError($"lineas[{i}].sentido", "Una merma solo admite salidas (-1)."));
                    }

                    var cantidad = Validacion.CantidadPositiva($"lineas[{i}].cantidad", l.Cantidad, errores);
                    decimal? costo = null;
                    if (l.Sentido == 1 && l.CostoUnitario is not null)
                    {
                        costo = Validacion.Costo($"lineas[{i}].costoUnitario", l.CostoUnitario, errores);
                        conCosto = true;
                    }

                    if (l.ConceptoId is not null && l.Sentido is 1 or -1)
                    {
                        lineas.Add((l.ConceptoId.Value, l.Sentido!.Value, cantidad, costo));
                    }
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<AjusteDto>(ErroresInventarios.DatosInvalidos(errores));
                }

                if (conCosto && !await permisos.TieneAsync(PermisosDeCatalogoCosto.CostoConsultar, ct))
                {
                    return Resultado.Fallo<AjusteDto>(ErroresInventarios.PermisoDenegado());
                }

                // Un reintento con otra clave de idempotencia no duplica el documento: el identificador de la terminal es la llave primaria. Va antes de lo que pudo cambiar desde el
                // primer envío (motivo, almacén, folio), para que el reenvío diga siempre que ya quedó registrado.
                if (datos.AjusteId is { } repetido && await ExisteEnLaSucursalAsync(sesion, repetido, string.Empty, ct))
                {
                    return Resultado.Fallo<AjusteDto>(ErroresInventarios.AjusteYaRegistrado());
                }

                if (datos.MotivoId is not { } motivoId || !await motivos.ExisteActivoAsync(sesion.EmpresaId, motivoId, ct))
                {
                    return Resultado.Fallo<AjusteDto>(ErroresInventarios.MotivoNoValido());
                }

                if (await sql.ContarAsync("SELECT COUNT(*) FROM inv_almacen WHERE id = @a AND empresa_id = @e AND sucursal_id = @s AND activo = 1", ct, ("@a", datos.AlmacenId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) == 0)
                {
                    return Resultado.Fallo<AjusteDto>(ErroresInventarios.NoExiste());
                }

                var ids = lineas.Select(l => l.Concepto).Distinct().ToList();
                var resumenes = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, ids, ct);
                if (ids.Any(c => !resumenes.ContainsKey(c)))
                {
                    return Resultado.Fallo<AjusteDto>(ErroresInventarios.NoExiste());
                }

                if (resumenes.Values.Any(c => !c.ManejaExistencias))
                {
                    return Resultado.Fallo<AjusteDto>(ErroresInventarios.SinExistencias());
                }

                var folio = await folios.SiguienteAsync(sesion.SucursalId, "inv.ajuste", ct);
                if (!folio.EsCorrecto)
                {
                    return Resultado.Fallo<AjusteDto>(folio.Error!);
                }

                var actor = Actor.De(sesion);
                var id = datos.AjusteId ?? identificadores.Nuevo();
                var ahora = Utiles.Truncar(reloj.Ahora);
                try
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO inv_ajuste (id, empresa_id, sucursal_id, folio, clase, almacen_id, motivo_id, observaciones, estado, solicitado_por, solicitado_en, " + Utiles.ColumnasDeCreacion + ") "
                        + "VALUES (@id, @e, @s, @folio, @clase, @a, @mot, @obs, 'solicitado', @u, @ahora, " + Utiles.ValoresDeCreacion + ")",
                        ct, Utiles.Origen(actor, ahora).Con(("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@folio", folio.Valor.Texto), ("@clase", clase), ("@a", datos.AlmacenId), ("@mot", motivoId), ("@obs", observaciones)));
                }
                catch (Exception ex) when (datos.AjusteId is not null && Utiles.EsLlavePrimaria(ex))
                {
                    // Dos envíos a la vez, o el identificador es de otra sucursal o empresa, de lo que no se dice nada. La lectura con candado ve lo ya confirmado por el otro envío.
                    return Resultado.Fallo<AjusteDto>(
                        await ExisteEnLaSucursalAsync(sesion, id, " FOR SHARE", ct) ? ErroresInventarios.AjusteYaRegistrado() : ErroresInventarios.IdentificadorNoUtilizable("ajusteId"));
                }

                foreach (var l in lineas)
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO inv_ajuste_linea (id, empresa_id, sucursal_id, ajuste_id, concepto_id, sentido, cantidad, costo_unitario, creado_en) VALUES (@i, @e, @s, @aj, @c, @sen, @q, @k, @ahora)",
                        ct, ("@i", identificadores.Nuevo()), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@aj", id), ("@c", l.Concepto), ("@sen", l.Sentido), ("@q", l.Cantidad), ("@k", l.Costo), ("@ahora", ahora));
                }

                await registro.BitacoraAsync(
                    "inv_ajuste", id, "solicitar", null,
                    new Dictionary<string, object?> { ["folio"] = folio.Valor.Texto, ["clase"] = clase, ["almacenId"] = datos.AlmacenId, ["motivoId"] = motivoId, ["lineas"] = lineas.Count }, ct);
                await registro.EventoAsync(actor, EventosDeInventarios.AjusteSolicitado, await FotoDeDocumento.AjusteAsync(sql, actor, id, ct), ct);
                return await Obtener(sesion, id, ct);
            },
            cancelacion);
    }

    private async Task<bool> ExisteEnLaSucursalAsync(SesionActual sesion, Guid id, string candado, CancellationToken ct) =>
        await sql.PrimeroAsync(Seleccion + "WHERE a.id = @id AND a.empresa_id = @e AND a.sucursal_id = @s" + candado, Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) is not null;

    private async Task<Resultado<AjusteDto>> Obtener(SesionActual sesion, Guid id, CancellationToken ct)
    {
        var f = (await sql.PrimeroAsync(Seleccion + "WHERE a.id = @id AND a.empresa_id = @e AND a.sucursal_id = @s", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)))!;
        return Resultado.Correcto(await ComoDtoAsync(sesion, f, ct));
    }

    // ---- autorizar ----

    public Task<Resultado<AjusteDto>> AutorizarAsync(SesionActual sesion, Guid id, PeticionDeResolucionDeAjuste datos, CancellationToken cancelacion)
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
                    return Resultado.Fallo<AjusteDto>(ErroresInventarios.DatosInvalidos(errores));
                }

                var actor = Actor.De(sesion);
                var ajuste = await sql.PrimeroAsync(Seleccion + "WHERE a.id = @id AND a.empresa_id = @e AND a.sucursal_id = @s FOR UPDATE", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                if (ajuste is null)
                {
                    return Resultado.Fallo<AjusteDto>(ErroresInventarios.NoExiste());
                }

                if (ajuste.Version != datos.Version)
                {
                    return Resultado.Fallo<AjusteDto>(ErroresInventarios.VersionObsoleta());
                }

                if (ajuste.Estado != "solicitado")
                {
                    return Resultado.Fallo<AjusteDto>(ErroresInventarios.AjusteTransicion());
                }

                // IT-461 ciclo 2 (B1): el ajuste de un traspaso cerrado dio por perdido enviado - recibido; si desde entonces el origen reflejó más recepción, sobrevalúa la pérdida y no se autoriza.
                if (ajuste.TraspasoId is { } traspasoDelAjuste)
                {
                    var recibidoDespues = await sql.ListarAsync(
                        "SELECT concepto_id, cantidad_enviada - cantidad_recibida FROM inv_traspaso_linea WHERE traspaso_id = @t AND empresa_id = @e AND sucursal_id = @s FOR UPDATE",
                        l => (Concepto: l.GetGuid(0), Diferencia: l.GetDecimal(1)), ct, ("@t", traspasoDelAjuste), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                    var delAjuste = await sql.ListarAsync(
                        "SELECT concepto_id, cantidad FROM inv_ajuste_linea WHERE ajuste_id = @a AND empresa_id = @e AND sucursal_id = @s",
                        l => (Concepto: l.GetGuid(0), Cantidad: l.GetDecimal(1)), ct, ("@a", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                    if (delAjuste.Any(a => a.Cantidad > recibidoDespues.Where(r => r.Concepto == a.Concepto).Sum(r => r.Diferencia)))
                    {
                        return Resultado.Fallo<AjusteDto>(ErroresInventarios.AjusteRecepcionPosterior());
                    }
                }

                // Quien solicitó el ajuste solo lo autoriza si el parámetro de CORE lo permite (BR-CORE-011).
                var autoautorizada = ajuste.SolicitadoPor == sesion.UsuarioId;
                if (autoautorizada)
                {
                    var parametro = await parametros.ObtenerAsync("core.autorizacion.autoautorizacion_permitida", ct);
                    if (!parametro.EsCorrecto || !parametro.Valor.EsVerdadero)
                    {
                        return Resultado.Fallo<AjusteDto>(ErroresInventarios.AjusteAutoautorizacion());
                    }
                }

                var lineas = await sql.ListarAsync(SeleccionDeLinea + "WHERE ajuste_id = @a AND empresa_id = @e AND sucursal_id = @s ORDER BY creado_en, id", MapaDeLinea, ct, ("@a", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));

                // El límite de quien autoriza, por cantidad (BR-CORE-004, duda N1): ligado a este ajuste y a lo que mueve.
                var total = lineas.Sum(l => l.Cantidad);
                Guid? autorizacionId = null;
                var concedido = (await permisos.DeLaSesionAsync(ct)).De(PermisosDeInventarios.AjusteAutorizar);
                if (concedido?.Limite is { } limite && limite < total)
                {
                    var documento = Utiles.IdentificadorDe("inv.ajuste|" + id + "|" + string.Join(';', lineas.Select(l => l.Id + ":" + l.Sentido + ":" + Utiles.Texto(l.Cantidad) + ":" + (l.Costo is { } c ? Utiles.Texto(c) : "-"))) + "|" + (motivo ?? "-"));
                    var detalles = await DetallesDeAutorizacion.ArmarAsync(
                        conceptos, sesion.EmpresaId,
                        [
                            new DetalleDeAutorizacion("Almacén", await DetallesDeAutorizacion.NombreDeAlmacenAsync(sql, sesion.EmpresaId, sesion.SucursalId, ajuste.AlmacenId, ct)),
                            new DetalleDeAutorizacion("Motivo", (ajuste.MotivoId is { } mid ? await motivos.DescripcionAsync(sesion.EmpresaId, mid, ct) : null) ?? string.Empty),
                        ],
                        lineas.Select(l => (l.ConceptoId, l.Cantidad * l.Sentido)), true, ct);
                    var autorizada = await autorizaciones.ExigirAsync(
                        new PeticionDeAutorizacion(
                            PermisosDeInventarios.AjusteAutorizar, "inv.ajuste", documento, total, UnidadDeValor.Cantidad, limite, true, datos.AutorizacionId, motivo,
                            ajuste.Clase == "merma" ? "Merma de inventario" : "Ajuste de inventario", detalles,
                            // BR-CORE-011: quien pidió el ajuste no lo aprueba, salvo que la empresa permita la autoautorización.
                            Excluidos: [new ExclusionDeAutorizador(ajuste.SolicitadoPor, true)]), ct);
                    if (!autorizada.EsCorrecto)
                    {
                        return Resultado.Fallo<AjusteDto>(autorizada.Error!);
                    }

                    autorizacionId = autorizada.Valor;

                    // Tampoco por el 428: si quien aprobó la excepción es quien solicitó el ajuste, vale la misma regla (BR-CORE-011). Al fallar, el consumo se revierte.
                    if ((await autorizaciones.ResolucionAsync(autorizada.Valor, ct))?.AutorizadorId == ajuste.SolicitadoPor)
                    {
                        var parametro = await parametros.ObtenerAsync("core.autorizacion.autoautorizacion_permitida", ct);
                        if (!parametro.EsCorrecto || !parametro.Valor.EsVerdadero)
                        {
                            return Resultado.Fallo<AjusteDto>(ErroresInventarios.AjusteAutoautorizacion());
                        }

                        autoautorizada = true;
                    }
                }

                if (ajuste.TraspasoId is null)
                {
                    var unidad = libro.Nueva(actor);
                    var bloqueo = await unidad.BloquearAsync(lineas.Select(l => (l.ConceptoId, ajuste.AlmacenId)), true, ct);
                    if (!bloqueo.EsCorrecto)
                    {
                        return Resultado.Fallo<AjusteDto>(bloqueo.Error!);
                    }

                    foreach (var l in lineas)
                    {
                        var costo = l.Costo ?? unidad.CostoVigente(l.ConceptoId);
                        if (l.Sentido > 0 && costo is null)
                        {
                            return Resultado.Fallo<AjusteDto>(ErroresInventarios.CostoRequerido());
                        }

                        var aplicado = await unidad.AplicarAsync(
                            new SolicitudDeMovimiento
                            {
                                Origen = new OrigenDocumento(OrigenesDeInventario.LineaDeAjuste, id, l.Id),
                                Tipo = l.Sentido > 0 ? TiposDeMovimiento.EntradaAjuste : ajuste.Clase == "merma" ? TiposDeMovimiento.SalidaMerma : TiposDeMovimiento.SalidaAjuste,
                                Sentido = l.Sentido,
                                ConceptoId = l.ConceptoId,
                                AlmacenId = ajuste.AlmacenId,
                                Cantidad = l.Cantidad,
                                CostoUnitario = l.Sentido > 0 ? costo : null,
                                AutorizacionConsumidaId = autorizacionId,
                                MotivoId = ajuste.MotivoId,
                                Observaciones = ajuste.Observaciones,
                                PermiteNegativo = false,
                            },
                            ct);
                        if (!aplicado.EsCorrecto)
                        {
                            return Resultado.Fallo<AjusteDto>(aplicado.Error!);
                        }

                        _ = await sql.EjecutarAsync(
                            "UPDATE inv_ajuste_linea SET movimiento_id = @m WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", ct,
                            ("@m", aplicado.Valor.Resultado.MovimientoId), ("@id", l.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                    }

                    await unidad.GuardarAsync(ct);
                }

                _ = await sql.EjecutarAsync(
                    "UPDATE inv_ajuste SET estado = 'autorizado', autorizado_por = @u, autorizado_en = @ahora, autoautorizada = @auto, resolucion_motivo = @mot, autorizacion_id = @aut, " + Utiles.AsignacionDeCambio
                    + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                    ct, Utiles.Origen(actor, reloj.Ahora).Con(("@auto", autoautorizada), ("@mot", motivo), ("@aut", autorizacionId), ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
                await registro.BitacoraAsync(
                    "inv_ajuste", id, "autorizar", new Dictionary<string, object?> { ["estado"] = "solicitado" },
                    new Dictionary<string, object?> { ["estado"] = "autorizado", ["folio"] = ajuste.Folio, ["cantidad"] = total, ["motivo"] = motivo, ["autoautorizada"] = autoautorizada }, ct, autorizacionId);
                await registro.EventoAsync(actor, EventosDeInventarios.AjusteAutorizado, await FotoDeDocumento.AjusteAsync(sql, actor, id, ct), ct);
                return await Obtener(sesion, id, ct);
            },
            cancelacion);
    }

    public Task<Resultado<AjusteDto>> RechazarAsync(SesionActual sesion, Guid id, PeticionDeResolucionDeAjuste datos, CancellationToken cancelacion)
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
                    return Resultado.Fallo<AjusteDto>(ErroresInventarios.AjusteMotivoRequerido());
                }

                if (datos.Version is null)
                {
                    return Resultado.Fallo<AjusteDto>(ErroresInventarios.DatoInvalido("version", "Es obligatoria."));
                }

                var ajuste = await sql.PrimeroAsync(Seleccion + "WHERE a.id = @id AND a.empresa_id = @e AND a.sucursal_id = @s FOR UPDATE", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                if (ajuste is null)
                {
                    return Resultado.Fallo<AjusteDto>(ErroresInventarios.NoExiste());
                }

                if (ajuste.Version != datos.Version)
                {
                    return Resultado.Fallo<AjusteDto>(ErroresInventarios.VersionObsoleta());
                }

                if (ajuste.Estado != "solicitado")
                {
                    return Resultado.Fallo<AjusteDto>(ErroresInventarios.AjusteTransicion());
                }

                _ = await sql.EjecutarAsync(
                    "UPDATE inv_ajuste SET estado = 'rechazado', autorizado_por = @u, autorizado_en = @ahora, resolucion_motivo = @mot, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                    ct, Utiles.Origen(Actor.De(sesion), reloj.Ahora).Con(("@mot", motivo), ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
                await registro.BitacoraAsync("inv_ajuste", id, "rechazar", new Dictionary<string, object?> { ["estado"] = "solicitado" }, new Dictionary<string, object?> { ["estado"] = "rechazado", ["motivo"] = motivo }, ct);
                await registro.EventoAsync(Actor.De(sesion), EventosDeInventarios.AjusteRechazado, await FotoDeDocumento.AjusteAsync(sql, Actor.De(sesion), id, ct), ct);
                return await Obtener(sesion, id, ct);
            },
            cancelacion);
    }
}
