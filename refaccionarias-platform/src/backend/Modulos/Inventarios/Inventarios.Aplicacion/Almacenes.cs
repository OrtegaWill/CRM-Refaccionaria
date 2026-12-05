using System.Data.Common;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Inventarios.Dominio;

namespace Plataforma.Inventarios.Aplicacion;

public sealed record AlmacenDto(Guid Id, string Clave, string Nombre, string Tipo, bool Activo, int Version);

/// <summary>Cuerpo del alta (<c>{ clave, nombre, tipo }</c>) y del cambio (<c>{ nombre?, tipo?, activo?, version }</c>); la clave no se edita (DEC-129 punto 1).</summary>
public sealed record PeticionDeAlmacen(string? Clave, string? Nombre, string? Tipo, bool? Activo, int? Version)
{
    public IReadOnlySet<string>? Presentes { get; init; }
}

public sealed record UbicacionDto(Guid Id, Guid AlmacenId, Guid? PadreId, string Nivel, string Clave, string Nombre, bool Activo, int Version);

/// <summary>Cuerpo del alta (<c>{ almacenId, padreId?, nivel, clave, nombre }</c>) y del cambio (<c>{ nombre?, activo?, version }</c>).</summary>
public sealed record PeticionDeUbicacion(Guid? AlmacenId, Guid? PadreId, string? Nivel, string? Clave, string? Nombre, bool? Activo, int? Version)
{
    public IReadOnlySet<string>? Presentes { get; init; }
}

/// <summary>
/// Almacenes y ubicaciones de la sucursal (SPEC-INV-001 §5.1, FR-INV-001). Se desactivan, nunca se borran. Los almacenes reales y sus claves son valor del negocio
/// pendiente (duda N5): no hay ninguno de origen.
/// </summary>
public sealed class AdministrarAlmacenes(IConexionOperacion operacion, ComandosSql sql, RegistroDeCambios registro, IReloj reloj, IGeneradorIdentificador identificadores, IPermisos permisos, IConceptos conceptos)
{
    private static readonly string[] Niveles = ["zona", "pasillo", "anaquel", "nivel", "posicion"];

    /// <summary>El registro completo del almacén, con su versión (catalogo-api §7): quien lo recibe no consulta nada más.</summary>
    private static object EventoDeAlmacen(AlmacenDto a, DateTimeOffset? creadoEn, DateTimeOffset? actualizadoEn) =>
        new { almacenId = a.Id, clave = a.Clave, nombre = a.Nombre, tipo = a.Tipo, activo = a.Activo, version = a.Version, creadoEn, actualizadoEn };

    private static object EventoDeUbicacion(UbicacionDto u, DateTimeOffset? creadoEn, DateTimeOffset? actualizadoEn) =>
        new { ubicacionId = u.Id, almacenId = u.AlmacenId, padreId = u.PadreId, nivel = u.Nivel, clave = u.Clave, nombre = u.Nombre, activo = u.Activo, version = u.Version, creadoEn, actualizadoEn };

    private const string SeleccionDeAlmacen = "SELECT id, clave, nombre, tipo, activo, version FROM inv_almacen WHERE empresa_id = @e AND sucursal_id = @s";

    private static AlmacenDto MapaDeAlmacen(DbDataReader l) => new(l.GetGuid(0), l.GetString(1), l.GetString(2), Nombres.Camel(l.GetString(3)), l.GetBoolean(4), l.GetInt32(5));

    private const string SeleccionDeUbicacion = "SELECT id, almacen_id, padre_id, nivel, clave, nombre, activo, version FROM inv_ubicacion WHERE empresa_id = @e AND sucursal_id = @s";

    private static UbicacionDto MapaDeUbicacion(DbDataReader l) =>
        new(l.GetGuid(0), l.GetGuid(1), Lectura.GuidONulo(l, 2), l.GetString(3), l.GetString(4), l.GetString(5), l.GetBoolean(6), l.GetInt32(7));

    private static Dictionary<string, object?> Foto(AlmacenDto a) =>
        new() { ["clave"] = a.Clave, ["nombre"] = a.Nombre, ["tipo"] = a.Tipo, ["activo"] = a.Activo };

    // ---- almacenes ----

    public async Task<Resultado<PaginaDeDatos<AlmacenDto>>> ListarAsync(SesionActual sesion, bool? activo, string? tipo, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (tipo is not null && tipo is not ("vendible" or "noVendible"))
        {
            return Resultado.Fallo<PaginaDeDatos<AlmacenDto>>(ErroresInventarios.DatoInvalido("tipo", "Debe ser vendible o noVendible."));
        }

        const string Filtro = " AND (@activo IS NULL OR activo = @activo) AND (@tipo IS NULL OR tipo = @tipo)";
        (string, object?)[] p = [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@activo", activo), ("@tipo", tipo is null ? null : Nombres.Serpiente(tipo))];
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM inv_almacen WHERE empresa_id = @e AND sucursal_id = @s" + Filtro, ct, p);
        var filas = await sql.ListarAsync(SeleccionDeAlmacen + Filtro + " ORDER BY clave, id LIMIT @n OFFSET @o", MapaDeAlmacen, ct, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<AlmacenDto>(filas, pagina.Pagina, pagina.Tamano, total));
    }

    public async Task<Resultado<AlmacenDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var a = await sql.PrimeroAsync(SeleccionDeAlmacen + " AND id = @id", MapaDeAlmacen, ct, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@id", id));
        return a is null ? Resultado.Fallo<AlmacenDto>(ErroresInventarios.NoExiste()) : Resultado.Correcto(a);
    }

    public Task<Resultado<AlmacenDto>> CrearAsync(SesionActual sesion, PeticionDeAlmacen datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                if (!await permisos.TieneAsync(PermisosDeCore.SucursalAdministrar, ct))
                {
                    return Resultado.Fallo<AlmacenDto>(ErroresInventarios.PermisoDenegado());
                }

                var errores = new List<DetalleError>();
                var clave = Validacion.Texto("clave", datos.Clave, 50, errores);
                var nombre = Validacion.Texto("nombre", datos.Nombre, 200, errores);
                var tipo = datos.Tipo ?? string.Empty;
                if (tipo is not ("vendible" or "noVendible"))
                {
                    errores.Add(new DetalleError("tipo", "Debe ser vendible o noVendible."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<AlmacenDto>(ErroresInventarios.DatosInvalidos(errores));
                }

                var id = identificadores.Nuevo();
                var ahora = Utiles.Truncar(reloj.Ahora);
                try
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO inv_almacen (id, empresa_id, sucursal_id, clave, nombre, tipo, activo, " + Utiles.ColumnasDeCreacion + ") VALUES (@id, @e, @s, @cl, @nom, @tipo, 1, " + Utiles.ValoresDeCreacion + ")",
                        ct, Utiles.Origen(Actor.De(sesion), ahora).Con(("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@cl", clave), ("@nom", nombre), ("@tipo", Nombres.Serpiente(tipo))));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<AlmacenDto>(ErroresInventarios.AlmacenClaveRepetida());
                }

                var creado = new AlmacenDto(id, clave, nombre, tipo, true, 1);
                await registro.BitacoraAsync("inv_almacen", id, "crear", null, Foto(creado), ct);
                await registro.EventoAsync(Actor.De(sesion), EventosDeInventarios.AlmacenRegistrado, EventoDeAlmacen(creado, ahora, null), ct);
                return Resultado.Correcto(creado);
            },
            cancelacion);
    }

    public Task<Resultado<AlmacenDto>> EditarAsync(SesionActual sesion, Guid id, PeticionDeAlmacen datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                if (!await permisos.TieneAsync(PermisosDeCore.SucursalAdministrar, ct))
                {
                    return Resultado.Fallo<AlmacenDto>(ErroresInventarios.PermisoDenegado());
                }

                var errores = new List<DetalleError>();
                if (datos.Version is null)
                {
                    errores.Add(new DetalleError("version", "Es obligatoria."));
                }

                var nombre = Utiles.Presente(datos.Presentes, "nombre") ? Validacion.Texto("nombre", datos.Nombre, 200, errores) : null;
                string? tipo = null;
                if (Utiles.Presente(datos.Presentes, "tipo"))
                {
                    tipo = datos.Tipo;
                    if (tipo is not ("vendible" or "noVendible"))
                    {
                        errores.Add(new DetalleError("tipo", "Debe ser vendible o noVendible."));
                    }
                }

                if (Utiles.Presente(datos.Presentes, "activo") && datos.Activo is null)
                {
                    errores.Add(new DetalleError("activo", "No puede ser nulo."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<AlmacenDto>(ErroresInventarios.DatosInvalidos(errores));
                }

                var actual = await sql.PrimeroAsync(SeleccionDeAlmacen + " AND id = @id FOR UPDATE", MapaDeAlmacen, ct, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@id", id));
                if (actual is null)
                {
                    return Resultado.Fallo<AlmacenDto>(ErroresInventarios.NoExiste());
                }

                if (actual.Version != datos.Version)
                {
                    return Resultado.Fallo<AlmacenDto>(ErroresInventarios.VersionObsoleta());
                }

                var activo = Utiles.Presente(datos.Presentes, "activo") ? datos.Activo!.Value : actual.Activo;
                if (actual.Activo && !activo
                    && await sql.ContarAsync(
                        "SELECT COUNT(*) FROM inv_saldo WHERE empresa_id = @e AND sucursal_id = @s AND almacen_id = @a AND (existencia <> 0 OR reservado <> 0 OR en_transito <> 0)", ct,
                        ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@a", id)) > 0)
                {
                    return Resultado.Fallo<AlmacenDto>(ErroresInventarios.AlmacenConExistencia());
                }

                // C-03 (DEC-213): con la fila del almacén bloqueada, ningún movimiento puede dejar un negativo nuevo antes de confirmar (Libro la lee FOR SHARE).
                if (actual.Activo && !activo && await NegativosPendientesAsync(sesion, id, ct) is { Count: > 0 } negativos)
                {
                    return Resultado.Fallo<AlmacenDto>(ErroresInventarios.AlmacenConNegativos(negativos));
                }

                var nuevo = actual with { Nombre = nombre ?? actual.Nombre, Tipo = tipo ?? actual.Tipo, Activo = activo, Version = actual.Version + 1 };
                var ahora = Utiles.Truncar(reloj.Ahora);
                _ = await sql.EjecutarAsync(
                    "UPDATE inv_almacen SET nombre = @nom, tipo = @tipo, activo = @act, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                    ct, Utiles.Origen(Actor.De(sesion), ahora).Con(("@nom", nuevo.Nombre), ("@tipo", Nombres.Serpiente(nuevo.Tipo)), ("@act", nuevo.Activo), ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
                await registro.BitacoraAsync("inv_almacen", id, "editar", Foto(actual), Foto(nuevo), ct);
                await registro.EventoAsync(Actor.De(sesion), EventosDeInventarios.AlmacenActualizado, EventoDeAlmacen(nuevo, null, ahora), ct);
                return Resultado.Correcto(nuevo);
            },
            cancelacion);
    }

    /// <summary>Lo que falta regularizar por artículo en ese almacén de la sucursal, ordenado por código.</summary>
    private async Task<IReadOnlyList<NegativoPorRegularizar>> NegativosPendientesAsync(SesionActual sesion, Guid almacenId, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            "SELECT concepto_id, SUM(cantidad - cantidad_regularizada) FROM inv_negativo_pendiente "
            + "WHERE empresa_id = @e AND sucursal_id = @s AND almacen_id = @a AND estado = 'pendiente' GROUP BY concepto_id",
            l => (ConceptoId: l.GetGuid(0), Pendiente: l.GetDecimal(1)), ct,
            ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@a", almacenId));
        if (filas.Count == 0)
        {
            return [];
        }

        var datos = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, [.. filas.Select(f => f.ConceptoId)], ct);
        return [.. filas
            .Select(f => datos.TryGetValue(f.ConceptoId, out var c)
                ? new NegativoPorRegularizar(f.ConceptoId, c.Codigo, c.Nombre, f.Pendiente)
                : new NegativoPorRegularizar(f.ConceptoId, "sin código", "artículo sin datos", f.Pendiente))
            .OrderBy(n => n.Codigo, StringComparer.Ordinal).ThenBy(n => n.ConceptoId)];
    }

    // ---- ubicaciones ----

    public async Task<Resultado<PaginaDeDatos<UbicacionDto>>> ListarUbicacionesAsync(SesionActual sesion, Guid? almacenId, Guid? padreId, bool? activo, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        const string Filtro = " AND (@a IS NULL OR almacen_id = @a) AND (@p IS NULL OR padre_id = @p) AND (@activo IS NULL OR activo = @activo)";
        (string, object?)[] p = [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@a", almacenId), ("@p", padreId), ("@activo", activo)];
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM inv_ubicacion WHERE empresa_id = @e AND sucursal_id = @s" + Filtro, ct, p);
        var filas = await sql.ListarAsync(SeleccionDeUbicacion + Filtro + " ORDER BY almacen_id, nivel, clave, id LIMIT @n OFFSET @o", MapaDeUbicacion, ct, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<UbicacionDto>(filas, pagina.Pagina, pagina.Tamano, total));
    }

    public Task<Resultado<UbicacionDto>> CrearUbicacionAsync(SesionActual sesion, PeticionDeUbicacion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                if (!await permisos.TieneAsync(PermisosDeCore.SucursalAdministrar, ct))
                {
                    return Resultado.Fallo<UbicacionDto>(ErroresInventarios.PermisoDenegado());
                }

                var errores = new List<DetalleError>();
                var clave = Validacion.Texto("clave", datos.Clave, 50, errores);
                var nombre = Validacion.Texto("nombre", datos.Nombre, 200, errores);
                var nivel = datos.Nivel ?? string.Empty;
                if (!Niveles.Contains(nivel))
                {
                    errores.Add(new DetalleError("nivel", "Debe ser zona, pasillo, anaquel, nivel o posicion."));
                }

                if (datos.AlmacenId is null)
                {
                    errores.Add(new DetalleError("almacenId", "Es obligatorio."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<UbicacionDto>(ErroresInventarios.DatosInvalidos(errores));
                }

                if (await sql.ContarAsync("SELECT COUNT(*) FROM inv_almacen WHERE id = @a AND empresa_id = @e AND sucursal_id = @s", ct, ("@a", datos.AlmacenId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) == 0)
                {
                    return Resultado.Fallo<UbicacionDto>(ErroresInventarios.NoExiste());
                }

                string esperado = Niveles[0];
                if (datos.PadreId is { } padreId)
                {
                    var padre = await sql.PrimeroAsync(SeleccionDeUbicacion + " AND id = @id FOR SHARE", MapaDeUbicacion, ct, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@id", padreId));
                    if (padre is null)
                    {
                        return Resultado.Fallo<UbicacionDto>(ErroresInventarios.NoExiste());
                    }

                    if (padre.AlmacenId != datos.AlmacenId)
                    {
                        return Resultado.Fallo<UbicacionDto>(ErroresInventarios.DatoInvalido("padreId", "El padre debe ser del mismo almacén."));
                    }

                    var siguiente = Array.IndexOf(Niveles, padre.Nivel) + 1;
                    if (siguiente >= Niveles.Length)
                    {
                        return Resultado.Fallo<UbicacionDto>(ErroresInventarios.UbicacionNivel(Niveles[^1]));
                    }

                    esperado = Niveles[siguiente];
                }

                if (nivel != esperado)
                {
                    return Resultado.Fallo<UbicacionDto>(ErroresInventarios.UbicacionNivel(esperado));
                }

                var id = identificadores.Nuevo();
                var ahora = Utiles.Truncar(reloj.Ahora);
                try
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO inv_ubicacion (id, empresa_id, sucursal_id, almacen_id, padre_id, nivel, clave, nombre, activo, " + Utiles.ColumnasDeCreacion + ") "
                        + "VALUES (@id, @e, @s, @a, @p, @niv, @cl, @nom, 1, " + Utiles.ValoresDeCreacion + ")",
                        ct, Utiles.Origen(Actor.De(sesion), ahora).Con(("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@a", datos.AlmacenId), ("@p", datos.PadreId), ("@niv", nivel), ("@cl", clave), ("@nom", nombre)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<UbicacionDto>(ErroresInventarios.UbicacionClaveRepetida());
                }

                var creada = new UbicacionDto(id, datos.AlmacenId!.Value, datos.PadreId, nivel, clave, nombre, true, 1);
                await registro.BitacoraAsync("inv_ubicacion", id, "crear", null, new Dictionary<string, object?> { ["almacenId"] = creada.AlmacenId, ["padreId"] = creada.PadreId, ["nivel"] = nivel, ["clave"] = clave, ["nombre"] = nombre }, ct);
                await registro.EventoAsync(Actor.De(sesion), EventosDeInventarios.UbicacionRegistrada, EventoDeUbicacion(creada, ahora, null), ct);
                return Resultado.Correcto(creada);
            },
            cancelacion);
    }

    public Task<Resultado<UbicacionDto>> EditarUbicacionAsync(SesionActual sesion, Guid id, PeticionDeUbicacion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                if (!await permisos.TieneAsync(PermisosDeCore.SucursalAdministrar, ct))
                {
                    return Resultado.Fallo<UbicacionDto>(ErroresInventarios.PermisoDenegado());
                }

                var errores = new List<DetalleError>();
                if (datos.Version is null)
                {
                    errores.Add(new DetalleError("version", "Es obligatoria."));
                }

                var nombre = Utiles.Presente(datos.Presentes, "nombre") ? Validacion.Texto("nombre", datos.Nombre, 200, errores) : null;
                if (Utiles.Presente(datos.Presentes, "activo") && datos.Activo is null)
                {
                    errores.Add(new DetalleError("activo", "No puede ser nulo."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<UbicacionDto>(ErroresInventarios.DatosInvalidos(errores));
                }

                var actual = await sql.PrimeroAsync(SeleccionDeUbicacion + " AND id = @id FOR UPDATE", MapaDeUbicacion, ct, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@id", id));
                if (actual is null)
                {
                    return Resultado.Fallo<UbicacionDto>(ErroresInventarios.NoExiste());
                }

                if (actual.Version != datos.Version)
                {
                    return Resultado.Fallo<UbicacionDto>(ErroresInventarios.VersionObsoleta());
                }

                var nueva = actual with { Nombre = nombre ?? actual.Nombre, Activo = Utiles.Presente(datos.Presentes, "activo") ? datos.Activo!.Value : actual.Activo, Version = actual.Version + 1 };
                var ahora = Utiles.Truncar(reloj.Ahora);
                _ = await sql.EjecutarAsync(
                    "UPDATE inv_ubicacion SET nombre = @nom, activo = @act, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                    ct, Utiles.Origen(Actor.De(sesion), ahora).Con(("@nom", nueva.Nombre), ("@act", nueva.Activo), ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
                await registro.BitacoraAsync(
                    "inv_ubicacion", id, "editar",
                    new Dictionary<string, object?> { ["nombre"] = actual.Nombre, ["activo"] = actual.Activo }, new Dictionary<string, object?> { ["nombre"] = nueva.Nombre, ["activo"] = nueva.Activo }, ct);
                await registro.EventoAsync(Actor.De(sesion), EventosDeInventarios.UbicacionActualizada, EventoDeUbicacion(nueva, null, ahora), ct);
                return Resultado.Correcto(nueva);
            },
            cancelacion);
    }
}
