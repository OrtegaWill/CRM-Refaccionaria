using System.Text.Json.Serialization;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Inventarios.Dominio;

namespace Plataforma.Inventarios.Aplicacion;

public sealed record ProductoAlmacenDto(Guid ConceptoId, Guid AlmacenId, decimal? Minimo, decimal? Maximo, decimal? PuntoReorden, Guid? UbicacionId, int? Version, string Codigo, string Nombre);

/// <summary>Cuerpo de <c>PUT /inv/productos-almacen</c>: crea sin <c>version</c> y actualiza con ella; un campo ausente no cambia y uno en <c>null</c> se borra.</summary>
public sealed record PeticionDeProductoAlmacen(Guid? ConceptoId, Guid? AlmacenId, decimal? Minimo, decimal? Maximo, decimal? PuntoReorden, Guid? UbicacionId, int? Version)
{
    public IReadOnlySet<string>? Presentes { get; init; }
}

public sealed record SugerenciaDeResurtidoDto(
    Guid ConceptoId, string Codigo, string Nombre, Guid AlmacenId, decimal Existencia, decimal Disponible, decimal EnTransito, decimal? Minimo, decimal? Maximo, decimal PuntoReorden, decimal? CantidadSugerida,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool SinMaximo);

public sealed record RenglonSinMovimientoDto(
    Guid ConceptoId, string Codigo, string Nombre, Guid AlmacenId, decimal Existencia, DateTimeOffset? UltimoMovimientoEn, int DiasSinMovimiento,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CostoPromedio, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Valor);

/// <summary>
/// Mínimos, máximos y punto de reorden (FR-INV-010), lista de resurtido y productos sin movimiento (FR-INV-014 y 015; SPEC-INV-002 §5.1). Los umbrales y los días son valor del negocio:
/// nada se siembra ni se propone. INV no consulta a compras: la lista de resurtido no descuenta lo pendiente de recibir; COM la toma por <see cref="IResurtido"/> y lo descuenta.
/// </summary>
public sealed class AdministrarReposicion(
    IConexionOperacion operacion, ComandosSql sql, IConceptos conceptos, IPermisos permisos, RegistroDeCambios registro, IGeneradorIdentificador identificadores, IReloj reloj, IContextoOperacion contexto) : IResurtido
{
    // ---- mínimos y máximos ----

    private sealed record Fila(Guid ConceptoId, Guid AlmacenId, decimal? Minimo, decimal? Maximo, decimal? PuntoReorden, Guid? UbicacionId, int Version, Guid Id);

    private const string Seleccion = "SELECT concepto_id, almacen_id, minimo, maximo, punto_reorden, ubicacion_id, version, id FROM inv_producto_almacen ";

    private static Fila Mapa(System.Data.Common.DbDataReader l) =>
        new(l.GetGuid(0), l.GetGuid(1), Lectura.DecimalONulo(l, 2), Lectura.DecimalONulo(l, 3), Lectura.DecimalONulo(l, 4), Lectura.GuidONulo(l, 5), l.GetInt32(6), l.GetGuid(7));

    public async Task<Resultado<PaginaDeDatos<ProductoAlmacenDto>>> ListarAsync(SesionActual sesion, Guid? conceptoId, Guid? almacenId, string? q, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var condicion = "empresa_id = @e AND sucursal_id = @s AND (@c IS NULL OR concepto_id = @c) AND (@a IS NULL OR almacen_id = @a)";
        var p = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@c", conceptoId), ("@a", almacenId) };
        if (!string.IsNullOrWhiteSpace(q))
        {
            var ids = await conceptos.BuscarIdsAsync(sesion.EmpresaId, q, null, ConsultarExistencias.TopeDeFiltroDeConceptos, ct);
            if (ids.Count == 0)
            {
                return Resultado.Correcto(new PaginaDeDatos<ProductoAlmacenDto>([], pagina.Pagina, pagina.Tamano, 0));
            }

            var (cond, pars) = ConsultarExistencias.EnLista("concepto_id", ids, "@q");
            condicion += cond;
            p.AddRange(pars);
        }

        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM inv_producto_almacen WHERE " + condicion, ct, [.. p]);
        var filas = await sql.ListarAsync(Seleccion + "WHERE " + condicion + " ORDER BY almacen_id, concepto_id LIMIT @n OFFSET @o", Mapa, ct, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);

        // Un producto sin registro devuelve los valores en nulo (SPEC-INV-002 §5.1).
        if (total == 0 && conceptoId is { } cid && almacenId is { } aid && string.IsNullOrWhiteSpace(q)
            && await sql.ContarAsync("SELECT COUNT(*) FROM inv_almacen WHERE id = @a AND empresa_id = @e AND sucursal_id = @s", ct, ("@a", aid), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) > 0
            && await conceptos.ObtenerAsync(sesion.EmpresaId, cid, ct) is { ManejaExistencias: true } c)
        {
            return Resultado.Correcto(new PaginaDeDatos<ProductoAlmacenDto>([new ProductoAlmacenDto(cid, aid, null, null, null, null, null, c.Codigo, c.Nombre)], pagina.Pagina, pagina.Tamano, 1));
        }

        var nombres = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, [.. filas.Select(f => f.ConceptoId).Distinct()], ct);
        var datos = filas.Where(f => nombres.ContainsKey(f.ConceptoId))
            .Select(f => new ProductoAlmacenDto(f.ConceptoId, f.AlmacenId, f.Minimo, f.Maximo, f.PuntoReorden, f.UbicacionId, f.Version, nombres[f.ConceptoId].Codigo, nombres[f.ConceptoId].Nombre))
            .ToList();
        return Resultado.Correcto(new PaginaDeDatos<ProductoAlmacenDto>(datos, pagina.Pagina, pagina.Tamano, total));
    }

    public Task<Resultado<ProductoAlmacenDto>> GuardarAsync(SesionActual sesion, PeticionDeProductoAlmacen datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                var errores = new List<DetalleError>();
                if (datos.ConceptoId is null)
                {
                    errores.Add(new DetalleError("conceptoId", "Es obligatorio."));
                }

                if (datos.AlmacenId is null)
                {
                    errores.Add(new DetalleError("almacenId", "Es obligatorio."));
                }

                decimal? Umbral(string campo, decimal? valor) => Utiles.Presente(datos.Presentes, campo) && valor is not null ? Validacion.CantidadNoNegativa(campo, valor, errores) : null;
                var minimo = Umbral("minimo", datos.Minimo);
                var maximo = Umbral("maximo", datos.Maximo);
                var reorden = Umbral("puntoReorden", datos.PuntoReorden);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ProductoAlmacenDto>(ErroresInventarios.DatosInvalidos(errores));
                }

                var concepto = datos.ConceptoId!.Value;
                var almacen = datos.AlmacenId!.Value;
                if (await sql.ContarAsync("SELECT COUNT(*) FROM inv_almacen WHERE id = @a AND empresa_id = @e AND sucursal_id = @s AND activo = 1", ct, ("@a", almacen), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) == 0)
                {
                    return Resultado.Fallo<ProductoAlmacenDto>(ErroresInventarios.NoExiste());
                }

                var resumen = await conceptos.ObtenerAsync(sesion.EmpresaId, concepto, ct);
                if (resumen is null)
                {
                    return Resultado.Fallo<ProductoAlmacenDto>(ErroresInventarios.NoExiste());
                }

                if (!resumen.ManejaExistencias)
                {
                    return Resultado.Fallo<ProductoAlmacenDto>(ErroresInventarios.SinExistencias());
                }

                var actual = await sql.PrimeroAsync(Seleccion + "WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c AND almacen_id = @a FOR UPDATE", Mapa, ct, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@c", concepto), ("@a", almacen));
                if (actual is not null && actual.Version != datos.Version)
                {
                    return Resultado.Fallo<ProductoAlmacenDto>(ErroresInventarios.VersionObsoleta());
                }

                if (actual is null && datos.Version is not null)
                {
                    return Resultado.Fallo<ProductoAlmacenDto>(ErroresInventarios.NoExiste());
                }

                // Ausente no cambia; null explícito borra.
                var nuevoMinimo = Utiles.Presente(datos.Presentes, "minimo") ? minimo : actual?.Minimo;
                var nuevoMaximo = Utiles.Presente(datos.Presentes, "maximo") ? maximo : actual?.Maximo;
                var nuevoReorden = Utiles.Presente(datos.Presentes, "puntoReorden") ? reorden : actual?.PuntoReorden;
                var nuevaUbicacion = Utiles.Presente(datos.Presentes, "ubicacionId") ? datos.UbicacionId : actual?.UbicacionId;
                if ((nuevoMinimo is { } a && nuevoReorden is { } b && a > b) || (nuevoReorden is { } c && nuevoMaximo is { } d && c > d) || (nuevoMinimo is { } e && nuevoMaximo is { } f && e > f))
                {
                    return Resultado.Fallo<ProductoAlmacenDto>(ErroresInventarios.ProductoAlmacenRango());
                }

                if (nuevaUbicacion is { } ubicacion
                    && await sql.ContarAsync("SELECT COUNT(*) FROM inv_ubicacion WHERE id = @u AND almacen_id = @a AND empresa_id = @e AND sucursal_id = @s", ct, ("@u", ubicacion), ("@a", almacen), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) == 0)
                {
                    return Resultado.Fallo<ProductoAlmacenDto>(ErroresInventarios.NoExiste());
                }

                var actor = Actor.De(sesion);
                var ahora = Utiles.Truncar(reloj.Ahora);
                var origen = Utiles.Origen(actor, ahora);
                var filaId = actual?.Id ?? identificadores.Nuevo();
                int version;
                if (actual is null)
                {
                    version = 1;
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO inv_producto_almacen (id, empresa_id, sucursal_id, concepto_id, almacen_id, minimo, maximo, punto_reorden, ubicacion_id, " + Utiles.ColumnasDeCreacion + ") "
                        + "VALUES (@id, @e, @s, @c, @a, @mi, @ma, @pr, @ub, " + Utiles.ValoresDeCreacion + ")",
                        ct, origen.Con(("@id", filaId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@c", concepto), ("@a", almacen), ("@mi", nuevoMinimo), ("@ma", nuevoMaximo), ("@pr", nuevoReorden), ("@ub", nuevaUbicacion)));
                }
                else
                {
                    version = actual.Version + 1;
                    _ = await sql.EjecutarAsync(
                        "UPDATE inv_producto_almacen SET minimo = @mi, maximo = @ma, punto_reorden = @pr, ubicacion_id = @ub, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                        ct, origen.Con(("@mi", nuevoMinimo), ("@ma", nuevoMaximo), ("@pr", nuevoReorden), ("@ub", nuevaUbicacion), ("@id", actual.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
                }

                await registro.BitacoraAsync(
                    "inv_producto_almacen", filaId, "fijar_umbrales",
                    actual is null ? null : new Dictionary<string, object?> { ["minimo"] = actual.Minimo, ["maximo"] = actual.Maximo, ["puntoReorden"] = actual.PuntoReorden, ["ubicacionId"] = actual.UbicacionId },
                    new Dictionary<string, object?> { ["conceptoId"] = concepto, ["almacenId"] = almacen, ["minimo"] = nuevoMinimo, ["maximo"] = nuevoMaximo, ["puntoReorden"] = nuevoReorden, ["ubicacionId"] = nuevaUbicacion }, ct);

                // El mismo evento en el alta y en cada cambio, con el registro completo y su versión (SPEC-INV-001 §5; catalogo-api §7).
                await registro.EventoAsync(
                    actor, EventosDeInventarios.ProductoAlmacenActualizado,
                    new
                    {
                        productoAlmacenId = filaId,
                        conceptoId = concepto,
                        almacenId = almacen,
                        minimo = Utiles.Cuatro(nuevoMinimo),
                        maximo = Utiles.Cuatro(nuevoMaximo),
                        puntoReorden = Utiles.Cuatro(nuevoReorden),
                        ubicacionId = nuevaUbicacion,
                        version,
                        creadoEn = actual is null ? ahora : (DateTimeOffset?)null,
                        actualizadoEn = actual is null ? (DateTimeOffset?)null : ahora,
                    },
                    ct);
                return Resultado.Correcto(new ProductoAlmacenDto(concepto, almacen, nuevoMinimo, nuevoMaximo, nuevoReorden, nuevaUbicacion, version, resumen.Codigo, resumen.Nombre));
            },
            cancelacion);
    }

    // ---- resurtido ----

    private sealed record FilaDeResurtido(Guid ConceptoId, Guid AlmacenId, decimal Existencia, decimal Reservado, decimal EnTransito, decimal? Minimo, decimal? Maximo, decimal PuntoReorden);

    private async Task<IReadOnlyList<FilaDeResurtido>> BuscarResurtidoAsync(Guid empresaId, Guid sucursalId, Guid? almacenId, IReadOnlyList<Guid>? ids, int? tomar, int saltar, CancellationToken ct)
    {
        var condicion =
            "pa.empresa_id = @e AND pa.sucursal_id = @s AND pa.punto_reorden IS NOT NULL AND (COALESCE(s.existencia, 0) - COALESCE(s.reservado, 0)) <= pa.punto_reorden AND (@a IS NULL OR pa.almacen_id = @a)";
        var p = new List<(string, object?)> { ("@e", empresaId), ("@s", sucursalId), ("@a", almacenId) };
        if (ids is not null)
        {
            var (cond, pars) = ConsultarExistencias.EnLista("pa.concepto_id", ids, "@q");
            condicion += cond;
            p.AddRange(pars);
        }

        return await sql.ListarAsync(
            "SELECT pa.concepto_id, pa.almacen_id, COALESCE(s.existencia, 0), COALESCE(s.reservado, 0), COALESCE(s.en_transito, 0), pa.minimo, pa.maximo, pa.punto_reorden "
            + "FROM inv_producto_almacen pa JOIN inv_almacen al ON al.id = pa.almacen_id AND al.empresa_id = pa.empresa_id AND al.sucursal_id = pa.sucursal_id AND al.activo = 1 LEFT JOIN inv_saldo s ON s.sucursal_id = pa.sucursal_id AND s.almacen_id = pa.almacen_id AND s.concepto_id = pa.concepto_id WHERE " + condicion
            + " ORDER BY pa.almacen_id, pa.concepto_id" + (tomar is null ? string.Empty : " LIMIT @n OFFSET @o"),
            l => new FilaDeResurtido(l.GetGuid(0), l.GetGuid(1), l.GetDecimal(2), l.GetDecimal(3), l.GetDecimal(4), Lectura.DecimalONulo(l, 5), Lectura.DecimalONulo(l, 6), l.GetDecimal(7)),
            ct, [.. p, ("@n", tomar ?? 0), ("@o", saltar)]);
    }

    private static decimal? Sugerida(FilaDeResurtido f) => f.Maximo is { } m ? Math.Max(m - (f.Existencia - f.Reservado) - f.EnTransito, 0m) : null;

    public async Task<Resultado<PaginaDeDatos<SugerenciaDeResurtidoDto>>> ListarResurtidoAsync(SesionActual sesion, Guid? almacenId, Guid? categoriaId, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var ids = categoriaId is null ? null : await conceptos.BuscarIdsAsync(sesion.EmpresaId, null, categoriaId, ConsultarExistencias.TopeDeFiltroDeConceptos, ct);
        if (ids is { Count: 0 })
        {
            return Resultado.Correcto(new PaginaDeDatos<SugerenciaDeResurtidoDto>([], pagina.Pagina, pagina.Tamano, 0));
        }

        var todas = await BuscarResurtidoAsync(sesion.EmpresaId, sesion.SucursalId, almacenId, ids, null, 0, ct);
        var pedida = todas.Skip(pagina.Saltar).Take(pagina.Tamano).ToList();
        var nombres = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, [.. pedida.Select(f => f.ConceptoId).Distinct()], ct);
        var datos = pedida.Where(f => nombres.ContainsKey(f.ConceptoId))
            .Select(f => new SugerenciaDeResurtidoDto(
                f.ConceptoId, nombres[f.ConceptoId].Codigo, nombres[f.ConceptoId].Nombre, f.AlmacenId, f.Existencia, Saldos.Disponible(f.Existencia, f.Reservado), f.EnTransito, f.Minimo, f.Maximo, f.PuntoReorden, Sugerida(f), f.Maximo is null))
            .ToList();
        return Resultado.Correcto(new PaginaDeDatos<SugerenciaDeResurtidoDto>(datos, pagina.Pagina, pagina.Tamano, todas.Count));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SugerenciaDeReposicion>> SugerirAsync(Guid? almacenId, Guid? categoriaId, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var ids = categoriaId is null ? null : await conceptos.BuscarIdsAsync(sesion.EmpresaId, null, categoriaId, ConsultarExistencias.TopeDeFiltroDeConceptos, cancelacion);
        if (ids is { Count: 0 })
        {
            return [];
        }

        var filas = await BuscarResurtidoAsync(sesion.EmpresaId, sesion.SucursalId, almacenId, ids, null, 0, cancelacion);
        return [.. filas.Select(f => new SugerenciaDeReposicion(f.ConceptoId, f.AlmacenId, f.Existencia, Saldos.Disponible(f.Existencia, f.Reservado), f.EnTransito, f.Minimo, f.Maximo, f.PuntoReorden, Sugerida(f)))];
    }

    // ---- sin movimiento ----

    public async Task<Resultado<PaginaDeDatos<RenglonSinMovimientoDto>>> ListarSinMovimientoAsync(SesionActual sesion, int? dias, Guid? almacenId, Guid? categoriaId, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (dias is not > 0)
        {
            return Resultado.Fallo<PaginaDeDatos<RenglonSinMovimientoDto>>(ErroresInventarios.DatoInvalido("dias", "Es obligatorio y debe ser mayor que cero: lo decide el negocio."));
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        var condicion = "s.empresa_id = @e AND s.sucursal_id = @s AND s.existencia > 0 AND m.creado_en <= @limite AND (@a IS NULL OR s.almacen_id = @a)";
        var p = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@a", almacenId), ("@limite", ahora.AddDays(-dias.Value)) };
        if (categoriaId is not null)
        {
            var ids = await conceptos.BuscarIdsAsync(sesion.EmpresaId, null, categoriaId, ConsultarExistencias.TopeDeFiltroDeConceptos, ct);
            if (ids.Count == 0)
            {
                return Resultado.Correcto(new PaginaDeDatos<RenglonSinMovimientoDto>([], pagina.Pagina, pagina.Tamano, 0));
            }

            var (cond, pars) = ConsultarExistencias.EnLista("s.concepto_id", ids, "@q");
            condicion += cond;
            p.AddRange(pars);
        }

        const string Desde = "FROM inv_saldo s JOIN inv_movimiento m ON m.id = s.ultimo_movimiento_id LEFT JOIN inv_costo k ON k.sucursal_id = s.sucursal_id AND k.concepto_id = s.concepto_id WHERE ";
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) " + Desde + condicion, ct, [.. p]);
        var filas = await sql.ListarAsync(
            "SELECT s.concepto_id, s.almacen_id, s.existencia, m.creado_en, k.costo_promedio " + Desde + condicion + " ORDER BY m.creado_en, s.almacen_id, s.concepto_id LIMIT @n OFFSET @o",
            l => (Concepto: l.GetGuid(0), Almacen: l.GetGuid(1), Existencia: l.GetDecimal(2), Ultimo: ComandosSql.Fecha(l, 3), Costo: Lectura.DecimalONulo(l, 4)),
            ct, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        var nombres = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, [.. filas.Select(f => f.Concepto).Distinct()], ct);
        var verCosto = await permisos.TieneAsync(PermisosDeCatalogoCosto.CostoConsultar, ct);
        var datos = filas.Where(f => nombres.ContainsKey(f.Concepto))
            .Select(f => new RenglonSinMovimientoDto(
                f.Concepto, nombres[f.Concepto].Codigo, nombres[f.Concepto].Nombre, f.Almacen, f.Existencia, f.Ultimo, (int)Math.Floor((ahora - f.Ultimo).TotalDays),
                verCosto ? f.Costo : null, verCosto && f.Costo is { } k ? Math.Round(f.Existencia * k, 2, MidpointRounding.AwayFromZero) : null))
            .ToList();
        return Resultado.Correcto(new PaginaDeDatos<RenglonSinMovimientoDto>(datos, pagina.Pagina, pagina.Tamano, total));
    }
}
