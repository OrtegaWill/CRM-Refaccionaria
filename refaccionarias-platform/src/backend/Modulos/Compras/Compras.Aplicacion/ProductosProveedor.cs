using System.Data.Common;
using System.Text.Json.Serialization;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Compras.Dominio;
using Plataforma.Core.Contratos;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Compras.Aplicacion;

public sealed record ProveedorDto(Guid Id, string Nombre);

public sealed record ProductoProveedorDto(
    Guid Id, Guid ProveedorId, ProveedorDto Proveedor, Guid ConceptoId, string Codigo, string Nombre, string? CodigoProveedor, bool EsPrincipal, bool Activo,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? UltimoCosto, int Version);

public sealed record PeticionDeProductoProveedor(Guid? ProveedorId, Guid? ConceptoId, string? CodigoProveedor, bool? EsPrincipal);

public sealed record CambioDeProductoProveedor(string? CodigoProveedor, bool? EsPrincipal, bool? Activo, int? Version);

public sealed record FiltroDeProductosProveedor(Guid? ProveedorId, Guid? ConceptoId, string? Texto, bool? Activo);

/// <summary>
/// Productos por proveedor (SPEC-COM-001 §5.1, FR-COM-001): son de la empresa. Un solo proveedor principal por concepto: marcar uno desmarca al anterior en la misma transacción. Se desactivan,
/// no se borran. El último costo es el de la sucursal de la sesión (C-04, DEC-213), salta las líneas corregidas a cero (H-19, DEC-224) y sale solo con <c>cat.costo.consultar</c> (se omite, no viaja en <c>null</c>).
/// </summary>
public sealed class AdministrarProductosProveedor(
    IConexionOperacion operacion, ComandosSql sql, IConceptos conceptos, ITerceros terceros, IPermisos permisos, RegistroDeCambios registro, IGeneradorIdentificador identificadores, IReloj reloj)
{
    private sealed record Fila(Guid Id, Guid ProveedorId, Guid ConceptoId, string? CodigoProveedor, bool EsPrincipal, bool Activo, int Version, decimal? UltimoCosto);

    private const string Seleccion =
        "SELECT p.id, p.proveedor_id, p.concepto_id, p.codigo_proveedor, p.es_principal, p.activo, p.version, "
        + "CASE WHEN @ver = 1 THEN (SELECT h.costo_unitario FROM com_costo_historial h JOIN com_recepcion_linea rl ON rl.id = h.recepcion_linea_id AND rl.empresa_id = h.empresa_id "
        + "WHERE h.empresa_id = p.empresa_id AND h.sucursal_id = @suc AND h.proveedor_id = p.proveedor_id AND h.concepto_id = p.concepto_id "
        // H-19 A (DEC-224): una línea corregida a cero no trajo mercancía con ese costo. Las correcciones guardan la diferencia en negativo.
        + "AND (h.corregido = 0 OR rl.cantidad_recibida + (SELECT COALESCE(SUM(c.cantidad_recibida), 0) FROM com_recepcion_linea c "
        + "WHERE c.recepcion_linea_origen_id = rl.id AND c.empresa_id = rl.empresa_id AND c.sucursal_id = rl.sucursal_id) > 0) "
        + "ORDER BY h.creado_en DESC, h.id DESC LIMIT 1) ELSE NULL END FROM com_producto_proveedor p ";

    private static Fila Mapa(DbDataReader l) => new(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), Lectura.TextoONulo(l, 3), l.GetBoolean(4), l.GetBoolean(5), l.GetInt32(6), Lectura.DecimalONulo(l, 7));

    private async Task<IReadOnlyList<ProductoProveedorDto>> ComoDtosAsync(SesionActual sesion, IReadOnlyList<Fila> filas, CancellationToken ct)
    {
        var nombresDeConceptos = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, [.. filas.Select(f => f.ConceptoId).Distinct()], ct);
        var proveedores = new Dictionary<Guid, ProveedorDto>();
        foreach (var id in filas.Select(f => f.ProveedorId).Distinct())
        {
            var t = await terceros.ObtenerAsync(sesion.EmpresaId, id, ct);
            proveedores[id] = new ProveedorDto(id, t?.Nombre ?? string.Empty);
        }

        return [.. filas.Where(f => nombresDeConceptos.ContainsKey(f.ConceptoId)).Select(f =>
            new ProductoProveedorDto(f.Id, f.ProveedorId, proveedores[f.ProveedorId], f.ConceptoId, nombresDeConceptos[f.ConceptoId].Codigo, nombresDeConceptos[f.ConceptoId].Nombre, f.CodigoProveedor, f.EsPrincipal, f.Activo, f.UltimoCosto, f.Version))];
    }

    public async Task<Resultado<PaginaDeDatos<ProductoProveedorDto>>> ListarAsync(SesionActual sesion, FiltroDeProductosProveedor filtro, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        IReadOnlyList<Guid>? porTexto = null;
        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            porTexto = await conceptos.BuscarIdsAsync(sesion.EmpresaId, filtro.Texto.Trim(), null, 5000, ct);
        }

        var ver = await permisos.TieneAsync(PermisosDeCatalogo.CostoConsultar, ct);
        var texto = filtro.Texto?.Trim();
        var parametrosDeConceptos = porTexto is { Count: > 0 } ? " OR p.concepto_id IN (" + Utiles.Parametros("@t", porTexto.Count) + ")" : string.Empty;
        var where =
            " WHERE p.empresa_id = @e AND (@prov IS NULL OR p.proveedor_id = @prov) AND (@con IS NULL OR p.concepto_id = @con) AND (@act IS NULL OR p.activo = @act)"
            + (texto is null ? string.Empty : " AND (p.codigo_proveedor LIKE @q" + parametrosDeConceptos + ")");
        List<(string, object?)> p =
        [
            ("@e", sesion.EmpresaId), ("@prov", filtro.ProveedorId), ("@con", filtro.ConceptoId), ("@act", filtro.Activo is { } a ? (a ? 1 : 0) : null),
        ];
        if (texto is not null)
        {
            p.Add(("@q", "%" + Utiles.EscaparLike(texto) + "%"));
            if (porTexto is not null)
            {
                p.AddRange(porTexto.Select((id, i) => ("@t" + i, (object?)id)));
            }
        }

        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM com_producto_proveedor p" + where, ct, [.. p]);
        var filas = await sql.ListarAsync(
            Seleccion + where + " ORDER BY p.creado_en DESC, p.id DESC LIMIT @n OFFSET @o", Mapa, ct, [.. p, ("@ver", ver ? 1 : 0), ("@suc", sesion.SucursalId), ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<ProductoProveedorDto>(await ComoDtosAsync(sesion, filas, ct), pagina.Pagina, pagina.Tamano, total));
    }

    public async Task<Resultado<ProductoProveedorDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var ver = await permisos.TieneAsync(PermisosDeCatalogo.CostoConsultar, ct);
        var f = await sql.PrimeroAsync(Seleccion + "WHERE p.id = @id AND p.empresa_id = @e", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@ver", ver ? 1 : 0), ("@suc", sesion.SucursalId));
        return f is null ? Resultado.Fallo<ProductoProveedorDto>(ErroresCompras.NoExiste()) : Resultado.Correcto((await ComoDtosAsync(sesion, [f], ct)).Single());
    }

    /// <summary>El proveedor debe tener rol de proveedor y estar activo (TER); uno de otra empresa no existe para TER.</summary>
    private async Task<ErrorRegla?> ValidarProveedorAsync(SesionActual sesion, Guid proveedorId, CancellationToken ct)
    {
        var t = await terceros.ObtenerAsync(sesion.EmpresaId, proveedorId, ct);
        return t is null || t.Estado != "activo" || !t.Roles.Contains("proveedor") ? ErroresCompras.ProveedorNoValido() : null;
    }

    private async Task<ErrorRegla?> ValidarConceptoAsync(SesionActual sesion, Guid conceptoId, CancellationToken ct)
    {
        var c = await conceptos.ObtenerAsync(sesion.EmpresaId, conceptoId, ct);
        return c is null
            ? ErroresCompras.DatoInvalido("conceptoId", "El concepto no existe.")
            : c.Estado != "activo" ? ErroresCompras.ConceptoInactivo() : !c.ManejaExistencias ? ErroresCompras.SinExistencias() : null;
    }

    public Task<Resultado<ProductoProveedorDto>> CrearAsync(SesionActual sesion, PeticionDeProductoProveedor datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                var errores = new List<DetalleError>();
                var proveedorId = Validacion.Identificador("proveedorId", datos.ProveedorId, errores);
                var conceptoId = Validacion.Identificador("conceptoId", datos.ConceptoId, errores);
                var codigo = Validacion.TextoOpcional("codigoProveedor", datos.CodigoProveedor, 50, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ProductoProveedorDto>(ErroresCompras.DatosInvalidos(errores));
                }

                if (await ValidarProveedorAsync(sesion, proveedorId, ct) is { } malProveedor)
                {
                    return Resultado.Fallo<ProductoProveedorDto>(malProveedor);
                }

                if (await ValidarConceptoAsync(sesion, conceptoId, ct) is { } malConcepto)
                {
                    return Resultado.Fallo<ProductoProveedorDto>(malConcepto);
                }

                // Se bloquean las filas del concepto: dos altas o cambios a la vez que quieren ser principal se serializan aquí.
                _ = await sql.ListarAsync("SELECT id FROM com_producto_proveedor WHERE empresa_id = @e AND concepto_id = @c ORDER BY id FOR UPDATE", l => l.GetGuid(0), ct, ("@e", sesion.EmpresaId), ("@c", conceptoId));
                if (await sql.ContarAsync("SELECT COUNT(*) FROM com_producto_proveedor WHERE empresa_id = @e AND proveedor_id = @p AND concepto_id = @c", ct, ("@e", sesion.EmpresaId), ("@p", proveedorId), ("@c", conceptoId)) > 0)
                {
                    return Resultado.Fallo<ProductoProveedorDto>(ErroresCompras.ProductoProveedorRepetido());
                }

                if (codigo is not null && await sql.ContarAsync("SELECT COUNT(*) FROM com_producto_proveedor WHERE empresa_id = @e AND proveedor_id = @p AND codigo_proveedor = @k", ct, ("@e", sesion.EmpresaId), ("@p", proveedorId), ("@k", codigo)) > 0)
                {
                    return Resultado.Fallo<ProductoProveedorDto>(ErroresCompras.ProductoProveedorCodigoRepetido());
                }

                var actor = Actor.De(sesion);
                var ahora = Utiles.Truncar(reloj.Ahora);
                var principal = datos.EsPrincipal == true;
                var id = identificadores.Nuevo();
                if (principal)
                {
                    await DesmarcarPrincipalAsync(sesion, actor, conceptoId, id, ahora, ct);
                }

                try
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO com_producto_proveedor (id, empresa_id, proveedor_id, concepto_id, codigo_proveedor, es_principal, activo, " + Utiles.ColumnasDeCreacion + ") VALUES (@id, @e, @p, @c, @k, @pr, 1, " + Utiles.ValoresDeCreacion + ")",
                        ct, Utiles.Origen(actor, ahora).Con(("@id", id), ("@e", sesion.EmpresaId), ("@p", proveedorId), ("@c", conceptoId), ("@k", codigo), ("@pr", principal ? 1 : 0)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<ProductoProveedorDto>(ErroresCompras.ProductoProveedorRepetido());
                }

                await registro.BitacoraAsync(
                    "com_producto_proveedor", id, "crear", null,
                    new Dictionary<string, object?> { ["proveedorId"] = proveedorId, ["conceptoId"] = conceptoId, ["codigoProveedor"] = codigo, ["esPrincipal"] = principal }, ct);
                return await ObtenerAsync(sesion, id, ct);
            },
            cancelacion);
    }

    private async Task DesmarcarPrincipalAsync(SesionActual sesion, Actor actor, Guid conceptoId, Guid excepto, DateTimeOffset ahora, CancellationToken ct)
    {
        var anteriores = await sql.ListarAsync(
            "SELECT id FROM com_producto_proveedor WHERE empresa_id = @e AND concepto_id = @c AND es_principal = 1 AND id <> @x ORDER BY id", l => l.GetGuid(0), ct,
            ("@e", sesion.EmpresaId), ("@c", conceptoId), ("@x", excepto));
        foreach (var anterior in anteriores)
        {
            _ = await sql.EjecutarAsync(
                "UPDATE com_producto_proveedor SET es_principal = 0, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e", ct,
                Utiles.Origen(actor, ahora).Con(("@id", anterior), ("@e", sesion.EmpresaId)));
            await registro.BitacoraAsync(
                "com_producto_proveedor", anterior, "desmarcar_principal", new Dictionary<string, object?> { ["esPrincipal"] = true }, new Dictionary<string, object?> { ["esPrincipal"] = false }, ct);
        }
    }

    public Task<Resultado<ProductoProveedorDto>> CambiarAsync(SesionActual sesion, Guid id, CambioDeProductoProveedor datos, IReadOnlySet<string> campos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(campos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                var errores = new List<DetalleError>();
                if (datos.Version is null)
                {
                    errores.Add(new DetalleError("version", "Es obligatoria."));
                }

                string? codigo = null;
                if (campos.Contains("codigoProveedor"))
                {
                    codigo = Validacion.TextoOpcional("codigoProveedor", datos.CodigoProveedor, 50, errores);
                }

                if (campos.Contains("esPrincipal") && datos.EsPrincipal is null)
                {
                    errores.Add(new DetalleError("esPrincipal", "No puede ser nulo."));
                }

                if (campos.Contains("activo") && datos.Activo is null)
                {
                    errores.Add(new DetalleError("activo", "No puede ser nulo."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ProductoProveedorDto>(ErroresCompras.DatosInvalidos(errores));
                }

                var actual = await sql.PrimeroAsync(Seleccion + "WHERE p.id = @id AND p.empresa_id = @e FOR UPDATE", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@ver", 0), ("@suc", sesion.SucursalId));
                if (actual is null)
                {
                    return Resultado.Fallo<ProductoProveedorDto>(ErroresCompras.NoExiste());
                }

                // Las filas del concepto se bloquean en el orden del identificador, igual que el alta.
                _ = await sql.ListarAsync("SELECT id FROM com_producto_proveedor WHERE empresa_id = @e AND concepto_id = @c ORDER BY id FOR UPDATE", l => l.GetGuid(0), ct, ("@e", sesion.EmpresaId), ("@c", actual.ConceptoId));
                actual = (await sql.PrimeroAsync(Seleccion + "WHERE p.id = @id AND p.empresa_id = @e", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@ver", 0), ("@suc", sesion.SucursalId)))!;
                if (actual.Version != datos.Version)
                {
                    return Resultado.Fallo<ProductoProveedorDto>(ErroresCompras.VersionObsoleta());
                }

                var nuevoCodigo = campos.Contains("codigoProveedor") ? codigo : actual.CodigoProveedor;
                var nuevoPrincipal = campos.Contains("esPrincipal") ? datos.EsPrincipal!.Value : actual.EsPrincipal;
                var nuevoActivo = campos.Contains("activo") ? datos.Activo!.Value : actual.Activo;
                if (nuevoActivo && !actual.Activo)
                {
                    if (await ValidarProveedorAsync(sesion, actual.ProveedorId, ct) is { } malProveedor)
                    {
                        return Resultado.Fallo<ProductoProveedorDto>(malProveedor);
                    }

                    if (await ValidarConceptoAsync(sesion, actual.ConceptoId, ct) is { } malConcepto)
                    {
                        return Resultado.Fallo<ProductoProveedorDto>(malConcepto);
                    }
                }

                if (nuevoCodigo is not null && nuevoCodigo != actual.CodigoProveedor
                    && await sql.ContarAsync("SELECT COUNT(*) FROM com_producto_proveedor WHERE empresa_id = @e AND proveedor_id = @p AND codigo_proveedor = @k AND id <> @id", ct, ("@e", sesion.EmpresaId), ("@p", actual.ProveedorId), ("@k", nuevoCodigo), ("@id", id)) > 0)
                {
                    return Resultado.Fallo<ProductoProveedorDto>(ErroresCompras.ProductoProveedorCodigoRepetido());
                }

                var actor = Actor.De(sesion);
                var ahora = Utiles.Truncar(reloj.Ahora);
                if (nuevoPrincipal && nuevoActivo)
                {
                    await DesmarcarPrincipalAsync(sesion, actor, actual.ConceptoId, id, ahora, ct);
                }

                try
                {
                    _ = await sql.EjecutarAsync(
                        "UPDATE com_producto_proveedor SET codigo_proveedor = @k, es_principal = @pr, activo = @a, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e", ct,
                        Utiles.Origen(actor, ahora).Con(("@k", nuevoCodigo), ("@pr", nuevoPrincipal ? 1 : 0), ("@a", nuevoActivo ? 1 : 0), ("@id", id), ("@e", sesion.EmpresaId)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<ProductoProveedorDto>(ErroresCompras.ProductoProveedorCodigoRepetido());
                }

                await registro.BitacoraAsync(
                    "com_producto_proveedor", id, "cambiar",
                    new Dictionary<string, object?> { ["codigoProveedor"] = actual.CodigoProveedor, ["esPrincipal"] = actual.EsPrincipal, ["activo"] = actual.Activo },
                    new Dictionary<string, object?> { ["codigoProveedor"] = nuevoCodigo, ["esPrincipal"] = nuevoPrincipal, ["activo"] = nuevoActivo }, ct);
                return await ObtenerAsync(sesion, id, ct);
            },
            cancelacion);
    }
}
