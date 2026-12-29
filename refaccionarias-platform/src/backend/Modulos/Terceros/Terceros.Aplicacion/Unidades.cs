using System.Data.Common;
using System.Text.Json.Serialization;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Terceros.Contratos;
using Plataforma.Terceros.Dominio;

namespace Plataforma.Terceros.Aplicacion;

public sealed record ClasificacionDto(Guid Id, string Clave, string Nombre, bool Activa, int Version);

public sealed record TipoDeUnidadDto(Guid Id, string Clave, string Nombre, string MedidaUso, bool Activo, int Version);

public sealed record PeticionDeClasificacion(string? Clave, string? Nombre, string? MedidaUso, bool? Activo, int? Version);

/// <summary>Clasificaciones de cliente y tipos de unidad (FR-TER-002, FR-TER-011). Sin semilla: las listas reales son del negocio. Se desactivan; no se borran.</summary>
public sealed class AdministrarClasificaciones(IConexionOperacion operacion, ComandosSql sql, RegistroDeCambios registro, IReloj reloj, IGeneradorIdentificador identificadores)
{
    public async Task<PaginaDeDatos<ClasificacionDto>> ListarClasificacionesAsync(SesionActual sesion, bool? activa, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        const string Filtro = " FROM ter_clasificacion WHERE empresa_id = @e AND (@a IS NULL OR activa = @a)";
        var total = (int)await sql.ContarAsync("SELECT COUNT(*)" + Filtro, cancelacion, ("@e", sesion.EmpresaId), ("@a", activa));
        var datos = await sql.ListarAsync(
            "SELECT id, clave, nombre, activa, version" + Filtro + " ORDER BY clave, id LIMIT @t OFFSET @s", MapaClasificacion, cancelacion,
            ("@e", sesion.EmpresaId), ("@a", activa), ("@t", pagina.Tamano), ("@s", pagina.Saltar));
        return new PaginaDeDatos<ClasificacionDto>(datos, pagina.Pagina, pagina.Tamano, total);
    }

    private static ClasificacionDto MapaClasificacion(DbDataReader l) => new(l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetBoolean(3), l.GetInt32(4));

    public Task<Resultado<ClasificacionDto>> CrearClasificacionAsync(SesionActual sesion, PeticionDeClasificacion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                var clave = Validacion.Texto("clave", datos.Clave, 50, errores);
                var nombre = Validacion.Texto("nombre", datos.Nombre, 200, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ClasificacionDto>(ErroresTerceros.DatosInvalidos(errores));
                }

                var id = identificadores.Nuevo();
                try
                {
                    _ = await sql.EjecutarAsync(
                        $"INSERT INTO ter_clasificacion (id, empresa_id, clave, nombre, activa, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @c, @n, 1, {Utiles.ValoresDeCreacion})",
                        ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@id", id), ("@e", sesion.EmpresaId), ("@c", clave), ("@n", nombre)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<ClasificacionDto>(ErroresTerceros.ClaveRepetida(ErroresTerceros.CodigoClasificacionClaveRepetida, "una clasificación"));
                }

                var creada = new ClasificacionDto(id, clave, nombre, true, 1);
                await registro.BitacoraAsync("ter_clasificacion", id, "alta", null, new Dictionary<string, object?> { ["clave"] = clave, ["nombre"] = nombre, ["activa"] = true }, ct);
                return Resultado.Correcto(creada);
            },
            cancelacion);
    }

    public Task<Resultado<ClasificacionDto>> EditarClasificacionAsync(SesionActual sesion, Guid id, PeticionDeClasificacion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (datos.Version is null)
                {
                    return Resultado.Fallo<ClasificacionDto>(ErroresTerceros.DatoInvalido("version", "Es obligatoria."));
                }

                var actual = await sql.PrimeroAsync(
                    "SELECT id, clave, nombre, activa, version FROM ter_clasificacion WHERE id = @i AND empresa_id = @e FOR UPDATE", MapaClasificacion, ct, ("@i", id), ("@e", sesion.EmpresaId));
                if (actual is null)
                {
                    return Resultado.Fallo<ClasificacionDto>(ErroresTerceros.NoExiste("Clasificación"));
                }

                if (actual.Version != datos.Version)
                {
                    return Resultado.Fallo<ClasificacionDto>(ErroresTerceros.VersionObsoleta("Clasificación"));
                }

                var errores = new List<DetalleError>();
                var clave = datos.Clave is null ? actual.Clave : Validacion.Texto("clave", datos.Clave, 50, errores);
                var nombre = datos.Nombre is null ? actual.Nombre : Validacion.Texto("nombre", datos.Nombre, 200, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ClasificacionDto>(ErroresTerceros.DatosInvalidos(errores));
                }

                var activa = datos.Activo ?? actual.Activa;
                try
                {
                    _ = await sql.EjecutarAsync(
                        $"UPDATE ter_clasificacion SET clave = @c, nombre = @n, activa = @a, {Utiles.AsignacionDeCambio} WHERE id = @id AND empresa_id = @e",
                        ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@c", clave), ("@n", nombre), ("@a", activa), ("@id", id), ("@e", sesion.EmpresaId)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<ClasificacionDto>(ErroresTerceros.ClaveRepetida(ErroresTerceros.CodigoClasificacionClaveRepetida, "una clasificación"));
                }

                var cambiada = new ClasificacionDto(id, clave, nombre, activa, actual.Version + 1);
                var (antes, despues) = RegistroDeCambios.Diferencia(
                    new Dictionary<string, object?> { ["clave"] = actual.Clave, ["nombre"] = actual.Nombre, ["activa"] = actual.Activa },
                    new Dictionary<string, object?> { ["clave"] = clave, ["nombre"] = nombre, ["activa"] = activa });
                await registro.BitacoraAsync("ter_clasificacion", id, "cambio", antes, despues, ct);
                return Resultado.Correcto(cambiada);
            },
            cancelacion);
    }

    public async Task<PaginaDeDatos<TipoDeUnidadDto>> ListarTiposAsync(SesionActual sesion, bool? activo, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        const string Filtro = " FROM ter_tipo_unidad WHERE empresa_id = @e AND (@a IS NULL OR activo = @a)";
        var total = (int)await sql.ContarAsync("SELECT COUNT(*)" + Filtro, cancelacion, ("@e", sesion.EmpresaId), ("@a", activo));
        var datos = await sql.ListarAsync(
            "SELECT id, clave, nombre, medida_uso, activo, version" + Filtro + " ORDER BY clave, id LIMIT @t OFFSET @s", MapaTipo, cancelacion,
            ("@e", sesion.EmpresaId), ("@a", activo), ("@t", pagina.Tamano), ("@s", pagina.Saltar));
        return new PaginaDeDatos<TipoDeUnidadDto>(datos, pagina.Pagina, pagina.Tamano, total);
    }

    private static TipoDeUnidadDto MapaTipo(DbDataReader l) => new(l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetString(3), l.GetBoolean(4), l.GetInt32(5));

    public Task<Resultado<TipoDeUnidadDto>> CrearTipoAsync(SesionActual sesion, PeticionDeClasificacion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                var clave = Validacion.Texto("clave", datos.Clave, 50, errores);
                var nombre = Validacion.Texto("nombre", datos.Nombre, 200, errores);
                if (datos.MedidaUso is not ("kilometros" or "horas"))
                {
                    errores.Add(new DetalleError("medidaUso", "Debe ser «kilometros» u «horas»."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<TipoDeUnidadDto>(ErroresTerceros.DatosInvalidos(errores));
                }

                var id = identificadores.Nuevo();
                try
                {
                    _ = await sql.EjecutarAsync(
                        $"INSERT INTO ter_tipo_unidad (id, empresa_id, clave, nombre, medida_uso, activo, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @c, @n, @m, 1, {Utiles.ValoresDeCreacion})",
                        ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@id", id), ("@e", sesion.EmpresaId), ("@c", clave), ("@n", nombre), ("@m", datos.MedidaUso)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<TipoDeUnidadDto>(ErroresTerceros.ClaveRepetida(ErroresTerceros.CodigoTipoUnidadClaveRepetida, "un tipo de unidad"));
                }

                await registro.BitacoraAsync(
                    "ter_tipo_unidad", id, "alta", null, new Dictionary<string, object?> { ["clave"] = clave, ["nombre"] = nombre, ["medidaUso"] = datos.MedidaUso }, ct);
                return Resultado.Correcto(new TipoDeUnidadDto(id, clave, nombre, datos.MedidaUso!, true, 1));
            },
            cancelacion);
    }

    public Task<Resultado<TipoDeUnidadDto>> EditarTipoAsync(SesionActual sesion, Guid id, PeticionDeClasificacion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (datos.Version is null)
                {
                    return Resultado.Fallo<TipoDeUnidadDto>(ErroresTerceros.DatoInvalido("version", "Es obligatoria."));
                }

                var actual = await sql.PrimeroAsync(
                    "SELECT id, clave, nombre, medida_uso, activo, version FROM ter_tipo_unidad WHERE id = @i AND empresa_id = @e FOR UPDATE", MapaTipo, ct, ("@i", id), ("@e", sesion.EmpresaId));
                if (actual is null)
                {
                    return Resultado.Fallo<TipoDeUnidadDto>(ErroresTerceros.NoExiste("Tipo de unidad"));
                }

                if (actual.Version != datos.Version)
                {
                    return Resultado.Fallo<TipoDeUnidadDto>(ErroresTerceros.VersionObsoleta("Tipo de unidad"));
                }

                var errores = new List<DetalleError>();
                var clave = datos.Clave is null ? actual.Clave : Validacion.Texto("clave", datos.Clave, 50, errores);
                var nombre = datos.Nombre is null ? actual.Nombre : Validacion.Texto("nombre", datos.Nombre, 200, errores);
                if (datos.MedidaUso is not null and not ("kilometros" or "horas"))
                {
                    errores.Add(new DetalleError("medidaUso", "Debe ser «kilometros» u «horas»."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<TipoDeUnidadDto>(ErroresTerceros.DatosInvalidos(errores));
                }

                var medida = datos.MedidaUso ?? actual.MedidaUso;
                var activo = datos.Activo ?? actual.Activo;
                try
                {
                    _ = await sql.EjecutarAsync(
                        $"UPDATE ter_tipo_unidad SET clave = @c, nombre = @n, medida_uso = @m, activo = @a, {Utiles.AsignacionDeCambio} WHERE id = @id AND empresa_id = @e",
                        ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@c", clave), ("@n", nombre), ("@m", medida), ("@a", activo), ("@id", id), ("@e", sesion.EmpresaId)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<TipoDeUnidadDto>(ErroresTerceros.ClaveRepetida(ErroresTerceros.CodigoTipoUnidadClaveRepetida, "un tipo de unidad"));
                }

                var (antes, despues) = RegistroDeCambios.Diferencia(
                    new Dictionary<string, object?> { ["clave"] = actual.Clave, ["nombre"] = actual.Nombre, ["medidaUso"] = actual.MedidaUso, ["activo"] = actual.Activo },
                    new Dictionary<string, object?> { ["clave"] = clave, ["nombre"] = nombre, ["medidaUso"] = medida, ["activo"] = activo });
                await registro.BitacoraAsync("ter_tipo_unidad", id, "cambio", antes, despues, ct);
                return Resultado.Correcto(new TipoDeUnidadDto(id, clave, nombre, medida, activo, actual.Version + 1));
            },
            cancelacion);
    }
}

public sealed record TipoDeUnidadResumen(Guid Id, string Nombre);

public sealed record PropietarioActualDto(Guid TerceroId, string Nombre, DateTimeOffset Desde);

public sealed record UnidadDto(
    Guid Id,
    Guid TipoUnidadId,
    TipoDeUnidadResumen TipoUnidad,
    string Identificador,
    string Descripcion,
    string MedidaUso,
    decimal? LecturaUso,
    string Estado,
    PropietarioActualDto PropietarioActual,
    int Version);

public sealed record PeticionDeUnidad(
    Guid? TipoUnidadId, string? Identificador, string? Descripcion, string? MedidaUso, decimal? LecturaUso, Guid? PropietarioId, string? Estado, int? Version);

public sealed record PeticionDeCambioDePropietario(Guid? NuevoPropietarioId, string? Motivo, int? Version);

public sealed record VigenciaAnteriorDto(Guid TerceroId, DateTimeOffset Desde, DateTimeOffset Hasta);

public sealed record VigenciaNuevaDto(Guid TerceroId, DateTimeOffset Desde);

public sealed record ResultadoDeCambioDePropietario(UnidadDto Unidad, VigenciaAnteriorDto PropietarioAnterior, VigenciaNuevaDto PropietarioNuevo);

public sealed record PropietarioHistoricoDto(Guid TerceroId, string Nombre, DateTimeOffset Desde, DateTimeOffset? Hasta);

public sealed record FiltroDeUnidades(string? Identificador, Guid? ClienteId, Guid? TipoUnidadId, string? Estado, string? Texto);

/// <summary>
/// Unidades del cliente y su historial de propietarios (SPEC-TER-001 §5.1; BR-TER-004). Nada del vehículo vive aquí (DEC-054). Siempre hay exactamente un
/// propietario vigente; el cambio de propietario cierra una vigencia y abre la otra en la misma transacción y las órdenes anteriores conservan su cliente.
/// </summary>
public sealed class AdministrarUnidades(
    IConexionOperacion operacion, ComandosSql sql, RegistroDeCambios registro, IReloj reloj, IGeneradorIdentificador identificadores)
{
    private const string Seleccion =
        "SELECT u.id, u.tipo_unidad_id, tu.nombre, u.identificador, u.descripcion, u.medida_uso, u.lectura_uso, u.estado, u.version, p.tercero_id, t.nombre, p.desde "
        + "FROM ter_unidad u JOIN ter_tipo_unidad tu ON tu.id = u.tipo_unidad_id JOIN ter_unidad_propietario p ON p.unidad_id = u.id AND p.hasta IS NULL "
        + "JOIN ter_tercero t ON t.id = p.tercero_id WHERE u.empresa_id = @e";

    private static UnidadDto Mapa(DbDataReader l) => new(
        l.GetGuid(0), l.GetGuid(1), new TipoDeUnidadResumen(l.GetGuid(1), l.GetString(2)), l.GetString(3), l.GetString(4), l.GetString(5), Lectura.DecimalONulo(l, 6), l.GetString(7),
        new PropietarioActualDto(l.GetGuid(9), l.GetString(10), ComandosSql.Fecha(l, 11)), l.GetInt32(8));

    public async Task<Resultado<PaginaDeDatos<UnidadDto>>> ListarAsync(SesionActual sesion, FiltroDeUnidades f, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(f);
        if (f.Estado is not null and not ("activa" or "baja" or FiltroDeEstado.Todos))
        {
            return Resultado.Fallo<PaginaDeDatos<UnidadDto>>(ErroresTerceros.DatoInvalido("estado", "Debe ser «activa», «baja» o «todos»."));
        }

        // Diseño 2026-12: «todos» quita el filtro de estado; sin estado sigue siendo «activa», como siempre.
        var filtro = " AND (@estado IS NULL OR u.estado = @estado) AND (@ident IS NULL OR u.identificador = @ident) AND (@cliente IS NULL OR p.tercero_id = @cliente) AND (@tipo IS NULL OR u.tipo_unidad_id = @tipo)"
            + " AND (@q IS NULL OR u.identificador LIKE @q OR u.descripcion LIKE @q)";
        var p = new (string, object?)[]
        {
            ("@e", sesion.EmpresaId), ("@estado", f.Estado == FiltroDeEstado.Todos ? null : f.Estado ?? "activa"), ("@ident", f.Identificador), ("@cliente", f.ClienteId), ("@tipo", f.TipoUnidadId),
            ("@q", f.Texto is null ? null : "%" + Utiles.EscaparLike(f.Texto) + "%"),
        };
        var total = (int)await sql.ContarAsync(
            "SELECT COUNT(*) FROM ter_unidad u JOIN ter_unidad_propietario p ON p.unidad_id = u.id AND p.hasta IS NULL WHERE u.empresa_id = @e" + filtro, cancelacion, p);
        var datos = await sql.ListarAsync(Seleccion + filtro + " ORDER BY u.identificador, u.id LIMIT @t OFFSET @s", Mapa, cancelacion, [.. p, ("@t", pagina.Tamano), ("@s", pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<UnidadDto>(datos, pagina.Pagina, pagina.Tamano, total));
    }

    public async Task<Resultado<UnidadDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken cancelacion) =>
        await UnoAsync(sesion.EmpresaId, id, false, cancelacion) is { } u ? Resultado.Correcto(u) : Resultado.Fallo<UnidadDto>(ErroresTerceros.NoExiste("Unidad"));

    public async Task<Resultado<IReadOnlyList<PropietarioHistoricoDto>>> PropietariosAsync(SesionActual sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (await UnoAsync(sesion.EmpresaId, id, false, cancelacion) is null)
        {
            return Resultado.Fallo<IReadOnlyList<PropietarioHistoricoDto>>(ErroresTerceros.NoExiste("Unidad"));
        }

        return Resultado.Correcto(await sql.ListarAsync(
            "SELECT p.tercero_id, t.nombre, p.desde, p.hasta FROM ter_unidad_propietario p JOIN ter_tercero t ON t.id = p.tercero_id AND t.empresa_id = p.empresa_id WHERE p.unidad_id = @u AND p.empresa_id = @e ORDER BY p.desde DESC, p.creado_en DESC",
            l => new PropietarioHistoricoDto(l.GetGuid(0), l.GetString(1), ComandosSql.Fecha(l, 2), ComandosSql.FechaONula(l, 3)), cancelacion, ("@u", id), ("@e", sesion.EmpresaId)));
    }

    public Task<Resultado<UnidadDto>> CrearAsync(SesionActual sesion, PeticionDeUnidad datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                var identificador = Validacion.Texto("identificador", datos.Identificador, 50, errores);
                var descripcion = Validacion.Texto("descripcion", datos.Descripcion, 200, errores);
                if (datos.TipoUnidadId is null)
                {
                    errores.Add(new DetalleError("tipoUnidadId", "Es obligatorio."));
                }

                if (datos.PropietarioId is null)
                {
                    errores.Add(new DetalleError("propietarioId", "Es obligatorio."));
                }

                if (datos.MedidaUso is not null and not ("kilometros" or "horas"))
                {
                    errores.Add(new DetalleError("medidaUso", "Debe ser «kilometros» u «horas»."));
                }

                if (datos.LecturaUso is < 0m)
                {
                    errores.Add(new DetalleError("lecturaUso", "No puede ser negativa."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<UnidadDto>(ErroresTerceros.DatosInvalidos(errores));
                }

                var tipo = await sql.ListarAsync(
                    "SELECT medida_uso FROM ter_tipo_unidad WHERE id = @i AND empresa_id = @e AND activo = 1", l => l.GetString(0), ct, ("@i", datos.TipoUnidadId), ("@e", sesion.EmpresaId));
                if (tipo.Count == 0)
                {
                    return Resultado.Fallo<UnidadDto>(ErroresTerceros.UnidadTipoNoValido());
                }

                if (!await PropietarioValidoAsync(sesion.EmpresaId, datos.PropietarioId!.Value, ct))
                {
                    return Resultado.Fallo<UnidadDto>(ErroresTerceros.UnidadPropietarioNoValido());
                }

                if (await ErrorDeIdentificadorAsync(sesion.EmpresaId, datos.TipoUnidadId!.Value, identificador, null, datos.PropietarioId, ct) is { } repetido)
                {
                    return Resultado.Fallo<UnidadDto>(repetido);
                }

                var id = identificadores.Nuevo();
                var ahora = reloj.Ahora;
                var origen = Utiles.Origen(sesion, ahora);
                try
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO ter_unidad (id, empresa_id, tipo_unidad_id, identificador, descripcion, medida_uso, lectura_uso, estado, " + Utiles.ColumnasDeCreacion
                        + ") VALUES (@id, @e, @t, @i, @d, @m, @l, 'activa', " + Utiles.ValoresDeCreacion + ")",
                        ct, origen.Con(("@id", id), ("@e", sesion.EmpresaId), ("@t", datos.TipoUnidadId), ("@i", identificador), ("@d", descripcion), ("@m", datos.MedidaUso ?? tipo[0]), ("@l", datos.LecturaUso)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<UnidadDto>(
                        await ErrorDeIdentificadorAsync(sesion.EmpresaId, datos.TipoUnidadId!.Value, identificador, null, datos.PropietarioId, ct) ?? ErroresTerceros.UnidadIdentificadorRepetido(new { }, false));
                }

                await AbrirVigenciaAsync(sesion, id, datos.PropietarioId.Value, null, origen, ct);
                var creada = (await UnoAsync(sesion.EmpresaId, id, false, ct))!;
                await registro.BitacoraAsync("ter_unidad", id, "alta", null, Foto(creada), ct);
                await registro.EventoAsync(sesion, EventosDeUnidades.Creada, await FotoDeRegistro.UnidadAsync(sql, sesion.EmpresaId, id, ct), ct);
                await registro.EventoAsync(
                    sesion, EventosDeTerceros.UnidadPropietarioCambiado,
                    new { unidadId = id, propietarioAnteriorId = (Guid?)null, propietarioNuevoId = datos.PropietarioId, desde = creada.PropietarioActual.Desde }, ct);
                return Resultado.Correcto(creada);
            },
            cancelacion);
    }

    public Task<Resultado<UnidadDto>> EditarAsync(SesionActual sesion, Guid id, PeticionDeUnidad datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (datos.Version is null)
                {
                    return Resultado.Fallo<UnidadDto>(ErroresTerceros.DatoInvalido("version", "Es obligatoria."));
                }

                if (await sql.ContarAsync("SELECT COUNT(*) FROM ter_unidad WHERE id = @i AND empresa_id = @e FOR UPDATE", ct, ("@i", id), ("@e", sesion.EmpresaId)) == 0)
                {
                    return Resultado.Fallo<UnidadDto>(ErroresTerceros.NoExiste("Unidad"));
                }

                var actual = (await UnoAsync(sesion.EmpresaId, id, false, ct))!;
                if (actual.Version != datos.Version)
                {
                    return Resultado.Fallo<UnidadDto>(ErroresTerceros.VersionObsoleta("Unidad"));
                }

                var errores = new List<DetalleError>();
                var identificador = datos.Identificador is null ? actual.Identificador : Validacion.Texto("identificador", datos.Identificador, 50, errores);
                var descripcion = datos.Descripcion is null ? actual.Descripcion : Validacion.Texto("descripcion", datos.Descripcion, 200, errores);
                if (datos.MedidaUso is not null and not ("kilometros" or "horas"))
                {
                    errores.Add(new DetalleError("medidaUso", "Debe ser «kilometros» u «horas»."));
                }

                if (datos.Estado is not null and not ("activa" or "baja"))
                {
                    errores.Add(new DetalleError("estado", "Debe ser «activa» o «baja»."));
                }

                if (datos.LecturaUso is < 0m)
                {
                    errores.Add(new DetalleError("lecturaUso", "No puede ser negativa."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<UnidadDto>(ErroresTerceros.DatosInvalidos(errores));
                }

                var tipoId = datos.TipoUnidadId ?? actual.TipoUnidadId;
                if (tipoId != actual.TipoUnidadId
                    && await sql.ContarAsync("SELECT COUNT(*) FROM ter_tipo_unidad WHERE id = @i AND empresa_id = @e AND activo = 1", ct, ("@i", tipoId), ("@e", sesion.EmpresaId)) == 0)
                {
                    return Resultado.Fallo<UnidadDto>(ErroresTerceros.UnidadTipoNoValido());
                }

                if ((tipoId != actual.TipoUnidadId || identificador != actual.Identificador)
                    && await ErrorDeIdentificadorAsync(sesion.EmpresaId, tipoId, identificador, id, actual.PropietarioActual.TerceroId, ct) is { } repetido)
                {
                    return Resultado.Fallo<UnidadDto>(repetido);
                }

                try
                {
                    _ = await sql.EjecutarAsync(
                        "UPDATE ter_unidad SET tipo_unidad_id = @t, identificador = @i, descripcion = @d, medida_uso = @m, lectura_uso = @l, estado = @s, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e",
                        ct, Utiles.Origen(sesion, reloj.Ahora).Con(
                            ("@t", tipoId), ("@i", identificador), ("@d", descripcion), ("@m", datos.MedidaUso ?? actual.MedidaUso), ("@l", datos.LecturaUso ?? actual.LecturaUso),
                            ("@s", datos.Estado ?? actual.Estado), ("@id", id), ("@e", sesion.EmpresaId)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<UnidadDto>(ErroresTerceros.UnidadIdentificadorRepetido(new { }, false));
                }

                var cambiada = (await UnoAsync(sesion.EmpresaId, id, false, ct))!;
                var (antes, despues) = RegistroDeCambios.Diferencia(Foto(actual), Foto(cambiada));
                var accion = actual.Estado != cambiada.Estado ? (cambiada.Estado == "baja" ? "baja" : "reactivar") : "cambio";
                await registro.BitacoraAsync("ter_unidad", id, accion, antes, despues, ct);
                await registro.EventoAsync(sesion, EventosDeUnidades.Actualizada, await FotoDeRegistro.UnidadAsync(sql, sesion.EmpresaId, id, ct), ct);
                return Resultado.Correcto(cambiada);
            },
            cancelacion);
    }

    public Task<Resultado<ResultadoDeCambioDePropietario>> CambiarPropietarioAsync(SesionActual sesion, Guid id, PeticionDeCambioDePropietario datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (datos.Version is null)
                {
                    return Resultado.Fallo<ResultadoDeCambioDePropietario>(ErroresTerceros.DatoInvalido("version", "Es obligatoria."));
                }

                if (datos.NuevoPropietarioId is null)
                {
                    return Resultado.Fallo<ResultadoDeCambioDePropietario>(ErroresTerceros.DatoInvalido("nuevoPropietarioId", "Es obligatorio."));
                }

                if (await sql.ContarAsync("SELECT COUNT(*) FROM ter_unidad WHERE id = @i AND empresa_id = @e FOR UPDATE", ct, ("@i", id), ("@e", sesion.EmpresaId)) == 0)
                {
                    return Resultado.Fallo<ResultadoDeCambioDePropietario>(ErroresTerceros.NoExiste("Unidad"));
                }

                var actual = (await UnoAsync(sesion.EmpresaId, id, false, ct))!;
                if (actual.Version != datos.Version)
                {
                    return Resultado.Fallo<ResultadoDeCambioDePropietario>(ErroresTerceros.VersionObsoleta("Unidad"));
                }

                if (actual.Estado == "baja")
                {
                    return Resultado.Fallo<ResultadoDeCambioDePropietario>(ErroresTerceros.UnidadEnBaja());
                }

                if (actual.PropietarioActual.TerceroId == datos.NuevoPropietarioId)
                {
                    return Resultado.Fallo<ResultadoDeCambioDePropietario>(ErroresTerceros.UnidadMismoPropietario());
                }

                if (!await PropietarioValidoAsync(sesion.EmpresaId, datos.NuevoPropietarioId.Value, ct))
                {
                    return Resultado.Fallo<ResultadoDeCambioDePropietario>(ErroresTerceros.UnidadPropietarioNoValido("nuevoPropietarioId"));
                }

                var ahora = Utiles.Truncar(reloj.Ahora);
                var cierre = ahora < actual.PropietarioActual.Desde ? actual.PropietarioActual.Desde : ahora;
                var origen = Utiles.Origen(sesion, reloj.Ahora);
                _ = await sql.EjecutarAsync(
                    $"UPDATE ter_unidad_propietario SET hasta = @cierre, {Utiles.AsignacionDeCambio} WHERE unidad_id = @un AND hasta IS NULL AND empresa_id = @e", ct, origen.Con(("@cierre", cierre), ("@un", id), ("@e", sesion.EmpresaId)));
                var motivo = string.IsNullOrWhiteSpace(datos.Motivo) ? null : datos.Motivo.Trim();
                await AbrirVigenciaAsync(sesion, id, datos.NuevoPropietarioId.Value, motivo, origen, ct, cierre);
                _ = await sql.EjecutarAsync($"UPDATE ter_unidad SET {Utiles.AsignacionDeCambio} WHERE id = @id AND empresa_id = @e", ct, origen.Con(("@id", id), ("@e", sesion.EmpresaId)));

                var nueva = (await UnoAsync(sesion.EmpresaId, id, false, ct))!;
                await registro.BitacoraAsync(
                    "ter_unidad", id, "cambiar_propietario",
                    new Dictionary<string, object?> { ["propietarioId"] = actual.PropietarioActual.TerceroId },
                    new Dictionary<string, object?> { ["propietarioId"] = datos.NuevoPropietarioId, ["motivo"] = motivo }, ct);
                await registro.EventoAsync(sesion, EventosDeUnidades.Actualizada, await FotoDeRegistro.UnidadAsync(sql, sesion.EmpresaId, id, ct), ct);
                await registro.EventoAsync(
                    sesion, EventosDeTerceros.UnidadPropietarioCambiado,
                    new { unidadId = id, propietarioAnteriorId = actual.PropietarioActual.TerceroId, propietarioNuevoId = datos.NuevoPropietarioId, desde = cierre }, ct);
                return Resultado.Correcto(new ResultadoDeCambioDePropietario(
                    nueva, new VigenciaAnteriorDto(actual.PropietarioActual.TerceroId, actual.PropietarioActual.Desde, cierre), new VigenciaNuevaDto(datos.NuevoPropietarioId.Value, cierre)));
            },
            cancelacion);
    }

    private async Task AbrirVigenciaAsync(SesionActual sesion, Guid unidadId, Guid terceroId, string? motivo, (string, object?)[] origen, CancellationToken ct, DateTimeOffset? desde = null) =>
        _ = await sql.EjecutarAsync(
            $"INSERT INTO ter_unidad_propietario (id, empresa_id, unidad_id, tercero_id, desde, motivo, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @un, @t, @desde, @m, {Utiles.ValoresDeCreacion})",
            ct, origen.Con(("@id", identificadores.Nuevo()), ("@e", sesion.EmpresaId), ("@un", unidadId), ("@t", terceroId), ("@desde", desde ?? Utiles.Truncar(reloj.Ahora)), ("@m", motivo)));

    private async Task<UnidadDto?> UnoAsync(Guid empresaId, Guid id, bool bloquear, CancellationToken ct) =>
        await sql.PrimeroAsync(Seleccion + " AND u.id = @i" + (bloquear ? " FOR UPDATE OF u" : string.Empty), Mapa, ct, ("@e", empresaId), ("@i", id));

    /// <summary>El propietario es un tercero activo con rol de cliente; puede ser el público en general (DEC-116 punto 12).</summary>
    private async Task<bool> PropietarioValidoAsync(Guid empresaId, Guid terceroId, CancellationToken ct) =>
        await sql.ContarAsync(
            "SELECT COUNT(*) FROM ter_tercero t WHERE t.id = @i AND t.empresa_id = @e AND t.estado = 'activo' AND EXISTS (SELECT 1 FROM ter_tercero_rol r WHERE r.tercero_id = t.id AND r.rol = 'cliente')",
            ct, ("@i", terceroId), ("@e", empresaId)) > 0;

    /// <summary>Si la combinación empresa, tipo e identificador ya existe, el error con la unidad existente y si se ofrece el cambio de propietario (§8).</summary>
    private async Task<ErrorRegla?> ErrorDeIdentificadorAsync(Guid empresaId, Guid tipoId, string identificador, Guid? salvo, Guid? propietarioSolicitado, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            Seleccion + " AND u.tipo_unidad_id = @t AND u.identificador = @i AND (@s IS NULL OR u.id <> @s)", Mapa, ct, ("@e", empresaId), ("@t", tipoId), ("@i", identificador), ("@s", salvo));
        if (filas.Count == 0)
        {
            return null;
        }

        var existente = filas[0];
        return ErroresTerceros.UnidadIdentificadorRepetido(
            new { id = existente.Id, propietarioActual = new { terceroId = existente.PropietarioActual.TerceroId, nombre = existente.PropietarioActual.Nombre } },
            propietarioSolicitado is { } p && p != existente.PropietarioActual.TerceroId);
    }

    private static Dictionary<string, object?> Foto(UnidadDto u) => new()
    {
        ["tipoUnidadId"] = u.TipoUnidadId,
        ["identificador"] = u.Identificador,
        ["descripcion"] = u.Descripcion,
        ["medidaUso"] = u.MedidaUso,
        ["lecturaUso"] = u.LecturaUso,
        ["estado"] = u.Estado,
        ["propietarioId"] = u.PropietarioActual.TerceroId,
    };
}

/// <summary>Contrato en proceso de unidades (<see cref="IUnidades"/>) para TAL y AUT.</summary>
public sealed class UnidadesEnProceso(ComandosSql sql, IConexionOperacion operacion, IContextoOperacion contexto, RegistroDeCambios registro, IReloj reloj) : IUnidades
{
    /// <summary>El mayor valor que cabe en <c>ter_unidad.lectura_uso</c> (<c>DECIMAL(14,4)</c>).</summary>
    private const decimal LecturaMaxima = 9_999_999_999.9999m;

    private const string SeleccionDeLectura = "SELECT lectura_uso FROM ter_unidad WHERE id = @i AND empresa_id = @e FOR UPDATE";

    public Task<Resultado<decimal>> RegistrarLecturaAsync(Guid empresaId, Guid unidadId, decimal lectura, bool permitirMenor, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                var sesion = contexto.SesionRequerida;
                if (lectura is < 0m or > LecturaMaxima)
                {
                    return Resultado.Fallo<decimal>(ErroresTerceros.DatoInvalido("lectura", "Va de 0 a 9999999999.9999."));
                }

                // Se compara lo que de verdad se guarda: la columna tiene cuatro decimales y MySQL redondea alejándose de cero.
                lectura = Math.Round(lectura, 4, MidpointRounding.AwayFromZero);

                // Con bloqueo desde la lectura: dos registros a la vez comparan uno después del otro.
                var filas = empresaId == sesion.EmpresaId
                    ? await sql.ListarAsync(SeleccionDeLectura, l => Lectura.DecimalONulo(l, 0), ct, ("@e", empresaId), ("@i", unidadId))
                    : [];
                if (filas.Count == 0)
                {
                    return Resultado.Fallo<decimal>(ErroresTerceros.NoExiste("Unidad"));
                }

                var anterior = filas[0];
                if (anterior is { } actual && (lectura == actual || (lectura < actual && !permitirMenor)))
                {
                    return Resultado.Correcto(actual);
                }

                _ = await sql.EjecutarAsync(
                    $"UPDATE ter_unidad SET lectura_uso = @l, {Utiles.AsignacionDeCambio} WHERE id = @i AND empresa_id = @e",
                    ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@l", lectura), ("@i", unidadId), ("@e", empresaId)));
                var guardada = (await sql.ListarAsync(SeleccionDeLectura, l => l.GetDecimal(0), ct, ("@e", empresaId), ("@i", unidadId)))[0];
                await registro.BitacoraAsync(
                    "ter_unidad", unidadId, "cambio", new Dictionary<string, object?> { ["lecturaUso"] = anterior }, new Dictionary<string, object?> { ["lecturaUso"] = guardada }, ct);
                await registro.EventoAsync(sesion, EventosDeUnidades.Actualizada, await FotoDeRegistro.UnidadAsync(sql, empresaId, unidadId, ct), ct);
                return Resultado.Correcto(guardada);
            },
            cancelacion);

    public async Task<UnidadResumen?> ObtenerAsync(Guid empresaId, Guid unidadId, CancellationToken cancelacion) =>
        await sql.PrimeroAsync(
            "SELECT u.id, u.tipo_unidad_id, u.identificador, u.descripcion, u.medida_uso, u.lectura_uso, u.estado, p.tercero_id FROM ter_unidad u "
            + "JOIN ter_unidad_propietario p ON p.unidad_id = u.id AND p.hasta IS NULL WHERE u.empresa_id = @e AND u.id = @i",
            l => new UnidadResumen(l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetString(3), l.GetString(4), Lectura.DecimalONulo(l, 5), l.GetString(6), l.GetGuid(7)),
            cancelacion, ("@e", empresaId), ("@i", unidadId));

    public async Task<IReadOnlyDictionary<Guid, decimal?>> LecturasAsync(Guid empresaId, IReadOnlyCollection<Guid> unidadIds, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(unidadIds);
        var lecturas = new Dictionary<Guid, decimal?>();
        foreach (var lote in unidadIds.Distinct().Chunk(500))
        {
            var marcas = string.Join(", ", lote.Select((_, i) => "@i" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            var parametros = new List<(string, object?)> { ("@e", empresaId) };
            parametros.AddRange(lote.Select((id, i) => ("@i" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), (object?)id)));
            var filas = await sql.ListarAsync(
                "SELECT u.id, u.lectura_uso FROM ter_unidad u JOIN ter_unidad_propietario p ON p.unidad_id = u.id AND p.hasta IS NULL "
                + $"WHERE u.empresa_id = @e AND u.id IN ({marcas})",
                l => (l.GetGuid(0), Lectura.DecimalONulo(l, 1)), cancelacion, [.. parametros]);
            foreach (var (id, lectura) in filas)
            {
                lecturas[id] = lectura;
            }
        }

        return lecturas;
    }

    public async Task<Guid?> PropietarioEnAsync(Guid empresaId, Guid unidadId, DateTimeOffset fecha, CancellationToken cancelacion)
    {
        var filas = await sql.ListarAsync(
            "SELECT p.tercero_id FROM ter_unidad_propietario p JOIN ter_unidad u ON u.id = p.unidad_id WHERE u.empresa_id = @e AND p.unidad_id = @u AND p.desde <= @f AND (p.hasta IS NULL OR @f < p.hasta) "
            + "ORDER BY p.desde DESC LIMIT 1",
            l => (Guid?)l.GetGuid(0), cancelacion, ("@e", empresaId), ("@u", unidadId), ("@f", Utiles.Truncar(fecha)));
        return filas.Count > 0 ? filas[0] : null;
    }
}

public sealed record TerceroDeHistorial(Guid Id, string Nombre);

public sealed record SeccionDeHistorial(
    string Modulo,
    string Titulo,
    int Total,
    int Pagina,
    int Tamano,
    IReadOnlyList<ElementoDeHistorial> Elementos,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Error,
    bool SoloLectura);

public sealed record VistaUnica(TerceroDeHistorial Tercero, IReadOnlyList<SeccionDeHistorial> Secciones);

/// <summary>
/// Vista única de un tercero (FR-TER-009, §6.3): TER pide su sección a cada módulo instalado por <see cref="ISeccionHistorialTercero"/>. Con el módulo
/// deshabilitado la lectura histórica permanece (D-12, DEC-204): la sección se entrega con <c>soloLectura</c>. Un módulo ausente no aporta sección; una
/// sección cuyo permiso no tiene el usuario se omite sin 403; si un módulo falla, su sección lleva <c>error: "no-disponible"</c> y las demás se entregan.
/// </summary>
public sealed class ConsultarHistorialDeTercero(
    ComandosSql sql, IEnumerable<ISeccionHistorialTercero> secciones, IModulosHabilitados habilitados, IPermisos permisos)
{
    public async Task<Resultado<VistaUnica>> EjecutarAsync(
        SesionActual sesion, Guid terceroId, string? modulo, DateTimeOffset? desde, DateTimeOffset? hasta, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var tercero = await sql.PrimeroAsync(
            "SELECT id, nombre FROM ter_tercero WHERE id = @i AND empresa_id = @e", l => new TerceroDeHistorial(l.GetGuid(0), l.GetString(1)), cancelacion, ("@i", terceroId), ("@e", sesion.EmpresaId));
        if (tercero is null)
        {
            return Resultado.Fallo<VistaUnica>(ErroresTerceros.NoExiste("Tercero"));
        }

        var resultado = new List<SeccionDeHistorial>();
        foreach (var seccion in secciones.Where(s => modulo is null || s.Modulo == modulo))
        {
            if (!await permisos.TieneAsync(seccion.PermisoRequerido, cancelacion))
            {
                continue;
            }

            var soloLectura = !await habilitados.EstaHabilitadoAsync(seccion.Modulo, sesion, cancelacion);

            try
            {
                var pedida = await seccion.ObtenerAsync(sesion.EmpresaId, terceroId, desde, hasta, pagina.Pagina, pagina.Tamano, cancelacion);
                resultado.Add(new SeccionDeHistorial(seccion.Modulo, seccion.Titulo, pedida.Total, pagina.Pagina, pagina.Tamano, pedida.Elementos, null, soloLectura));
            }
#pragma warning disable CA1031 // Una sección que falla no tumba la vista: su error se informa y las demás se entregan (§5.1).
            catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
            {
                resultado.Add(new SeccionDeHistorial(seccion.Modulo, seccion.Titulo, 0, pagina.Pagina, pagina.Tamano, [], "no-disponible", soloLectura));
            }
        }

        return Resultado.Correcto(new VistaUnica(tercero, resultado));
    }
}
