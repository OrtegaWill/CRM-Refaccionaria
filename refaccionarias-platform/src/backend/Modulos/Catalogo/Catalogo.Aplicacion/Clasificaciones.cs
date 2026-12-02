using Plataforma.Catalogo.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Catalogo.Aplicacion;

public sealed record CategoriaDto(Guid Id, string Clave, string Nombre, Guid? PadreId, bool Activo, int Version);

public sealed record MarcaDto(Guid Id, string Clave, string Nombre, bool Activo, int Version);

public sealed record ConversionDto(Guid HaciaUnidadId, decimal Factor);

public sealed record UnidadDto(Guid Id, string Clave, string Nombre, bool Activo, IReadOnlyList<ConversionDto> Conversiones, int Version);

public sealed record ImpuestoDto(Guid Id, string Clave, string Nombre, decimal Tasa, bool Activo, int Version);

/// <summary>Cuerpo de alta o cambio de una clasificación. En el cambio, un campo ausente no cambia; <c>padreId</c> en ceros deja la categoría en la raíz.</summary>
public sealed record DatosDeClasificacion(
    string? Clave, string? Nombre, Guid? PadreId, bool? Activo, decimal? Tasa, IReadOnlyList<ConversionDto>? Conversiones, int? Version);

/// <summary>Categorías, marcas, unidades de medida e impuestos (SPEC-CAT-001 §5.1, «Clasificaciones»; FR-CAT-005, 008). Nunca se borran: se desactivan (BR-CAT-004).</summary>
public sealed class AdministrarClasificaciones(
    IConexionOperacion operacion, ComandosSql sql, RegistroDeCambios registro, IReloj reloj, IGeneradorIdentificador identificadores)
{
    private const int LongitudClave = 50;
    private const int LongitudNombre = 200;

    // ---------- categorías ----------

    public async Task<PaginaDeDatos<CategoriaDto>> ListarCategoriasAsync(
        SesionActual sesion, Guid? padreId, bool? activo, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        const string Filtro = " FROM cat_categoria WHERE empresa_id = @e AND (@p IS NULL OR padre_id = @p) AND (@a IS NULL OR activo = @a)";
        var p = new (string, object?)[] { ("@e", sesion.EmpresaId), ("@p", padreId), ("@a", activo) };
        var total = (int)await sql.ContarAsync("SELECT COUNT(*)" + Filtro, cancelacion, p);
        var datos = await sql.ListarAsync(
            "SELECT id, clave, nombre, padre_id, activo, version" + Filtro + " ORDER BY clave, id LIMIT @t OFFSET @s", MapaCategoria, cancelacion,
            [.. p, ("@t", pagina.Tamano), ("@s", pagina.Saltar)]);
        return new PaginaDeDatos<CategoriaDto>(datos, pagina.Pagina, pagina.Tamano, total);
    }

    public async Task<Resultado<CategoriaDto>> ObtenerCategoriaAsync(SesionActual sesion, Guid id, CancellationToken cancelacion) =>
        await BuscarCategoriaAsync(sesion.EmpresaId, id, false, cancelacion) is { } c ? Resultado.Correcto(c) : Resultado.Fallo<CategoriaDto>(ErroresCatalogo.NoExiste("Categoría"));

    public Task<Resultado<CategoriaDto>> CrearCategoriaAsync(SesionActual sesion, DatosDeClasificacion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                var clave = Validacion.Texto("clave", datos.Clave, LongitudClave, errores);
                var nombre = Validacion.Texto("nombre", datos.Nombre, LongitudNombre, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<CategoriaDto>(ErroresCatalogo.DatosInvalidos(errores));
                }

                if (datos.PadreId is { } padre && padre != Guid.Empty && await BuscarCategoriaAsync(sesion.EmpresaId, padre, false, ct) is null)
                {
                    return Resultado.Fallo<CategoriaDto>(ErroresCatalogo.ReferenciaNoValida("padreId"));
                }

                var id = identificadores.Nuevo();
                try
                {
                    _ = await sql.EjecutarAsync(
                        $"INSERT INTO cat_categoria (id, empresa_id, clave, nombre, padre_id, activo, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @c, @n, @p, 1, {Utiles.ValoresDeCreacion})",
                        ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@id", id), ("@e", sesion.EmpresaId), ("@c", clave), ("@n", nombre), ("@p", datos.PadreId == Guid.Empty ? null : datos.PadreId)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<CategoriaDto>(ErroresCatalogo.ClaveRepetida(ErroresCatalogo.CodigoCategoriaClaveRepetida, "una categoría"));
                }

                var creada = (await BuscarCategoriaAsync(sesion.EmpresaId, id, false, ct))!;
                await registro.BitacoraAsync("cat_categoria", id, "alta", null, Foto(creada), ct);
                return Resultado.Correcto(creada);
            },
            cancelacion);
    }

    public Task<Resultado<CategoriaDto>> EditarCategoriaAsync(SesionActual sesion, Guid id, DatosDeClasificacion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (datos.Version is null)
                {
                    return Resultado.Fallo<CategoriaDto>(ErroresCatalogo.DatoInvalido("version", "Es obligatoria."));
                }

                var actual = await BuscarCategoriaAsync(sesion.EmpresaId, id, true, ct);
                if (actual is null)
                {
                    return Resultado.Fallo<CategoriaDto>(ErroresCatalogo.NoExiste("Categoría"));
                }

                if (actual.Version != datos.Version)
                {
                    return Resultado.Fallo<CategoriaDto>(ErroresCatalogo.VersionObsoleta("Categoría"));
                }

                var errores = new List<DetalleError>();
                var clave = datos.Clave is null ? actual.Clave : Validacion.Texto("clave", datos.Clave, LongitudClave, errores);
                var nombre = datos.Nombre is null ? actual.Nombre : Validacion.Texto("nombre", datos.Nombre, LongitudNombre, errores);
                var activo = datos.Activo ?? actual.Activo;
                var padre = datos.PadreId is null ? actual.PadreId : (datos.PadreId == Guid.Empty ? null : datos.PadreId);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<CategoriaDto>(ErroresCatalogo.DatosInvalidos(errores));
                }

                if (padre != actual.PadreId && padre is { } nuevoPadre)
                {
                    if (await BuscarCategoriaAsync(sesion.EmpresaId, nuevoPadre, false, ct) is null)
                    {
                        return Resultado.Fallo<CategoriaDto>(ErroresCatalogo.ReferenciaNoValida("padreId"));
                    }

                    if (await FormaCicloAsync(sesion.EmpresaId, id, nuevoPadre, ct))
                    {
                        return Resultado.Fallo<CategoriaDto>(ErroresCatalogo.CategoriaCiclo());
                    }
                }

                if (actual.Activo && !activo && await sql.ContarAsync(
                    "SELECT COUNT(*) FROM cat_concepto WHERE empresa_id = @e AND categoria_id = @i AND estado <> 'inactivo'", ct, ("@e", sesion.EmpresaId), ("@i", id)) > 0)
                {
                    return Resultado.Fallo<CategoriaDto>(ErroresCatalogo.ClasificacionEnUso("la categoría"));
                }

                try
                {
                    _ = await sql.EjecutarAsync(
                        $"UPDATE cat_categoria SET clave = @c, nombre = @n, padre_id = @p, activo = @a, {Utiles.AsignacionDeCambio} WHERE id = @id AND empresa_id = @e",
                        ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@c", clave), ("@n", nombre), ("@p", padre), ("@a", activo), ("@id", id), ("@e", sesion.EmpresaId)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<CategoriaDto>(ErroresCatalogo.ClaveRepetida(ErroresCatalogo.CodigoCategoriaClaveRepetida, "una categoría"));
                }

                var cambiada = (await BuscarCategoriaAsync(sesion.EmpresaId, id, false, ct))!;
                var (antes, despues) = RegistroDeCambios.Diferencia(Foto(actual), Foto(cambiada));
                await registro.BitacoraAsync("cat_categoria", id, "cambio", antes, despues, ct);
                return Resultado.Correcto(cambiada);
            },
            cancelacion);
    }

    private async Task<bool> FormaCicloAsync(Guid empresaId, Guid categoriaId, Guid padreNuevo, CancellationToken ct)
    {
        var cursor = (Guid?)padreNuevo;
        for (var i = 0; i < 100 && cursor is { } actual; i++)
        {
            if (actual == categoriaId)
            {
                return true;
            }

            var siguiente = await sql.ListarAsync(
                "SELECT padre_id FROM cat_categoria WHERE id = @i AND empresa_id = @e", l => Lectura.GuidONulo(l, 0), ct, ("@i", actual), ("@e", empresaId));
            cursor = siguiente.Count > 0 ? siguiente[0] : null;
        }

        return false;
    }

    private async Task<CategoriaDto?> BuscarCategoriaAsync(Guid empresaId, Guid id, bool bloquear, CancellationToken ct) =>
        await sql.PrimeroAsync(
            "SELECT id, clave, nombre, padre_id, activo, version FROM cat_categoria WHERE id = @i AND empresa_id = @e" + (bloquear ? " FOR UPDATE" : string.Empty),
            MapaCategoria, ct, ("@i", id), ("@e", empresaId));

    private static CategoriaDto MapaCategoria(System.Data.Common.DbDataReader l) =>
        new(l.GetGuid(0), l.GetString(1), l.GetString(2), Lectura.GuidONulo(l, 3), l.GetBoolean(4), l.GetInt32(5));

    private static Dictionary<string, object?> Foto(CategoriaDto c) =>
        new() { ["clave"] = c.Clave, ["nombre"] = c.Nombre, ["padreId"] = c.PadreId, ["activo"] = c.Activo };

    // ---------- marcas ----------

    public async Task<PaginaDeDatos<MarcaDto>> ListarMarcasAsync(SesionActual sesion, bool? activo, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        const string Filtro = " FROM cat_marca WHERE empresa_id = @e AND (@a IS NULL OR activo = @a)";
        var p = new (string, object?)[] { ("@e", sesion.EmpresaId), ("@a", activo) };
        var total = (int)await sql.ContarAsync("SELECT COUNT(*)" + Filtro, cancelacion, p);
        var datos = await sql.ListarAsync(
            "SELECT id, clave, nombre, activo, version" + Filtro + " ORDER BY clave, id LIMIT @t OFFSET @s", MapaMarca, cancelacion,
            [.. p, ("@t", pagina.Tamano), ("@s", pagina.Saltar)]);
        return new PaginaDeDatos<MarcaDto>(datos, pagina.Pagina, pagina.Tamano, total);
    }

    public async Task<Resultado<MarcaDto>> ObtenerMarcaAsync(SesionActual sesion, Guid id, CancellationToken cancelacion) =>
        await BuscarMarcaAsync(sesion.EmpresaId, id, false, cancelacion) is { } m ? Resultado.Correcto(m) : Resultado.Fallo<MarcaDto>(ErroresCatalogo.NoExiste("Marca"));

    public Task<Resultado<MarcaDto>> CrearMarcaAsync(SesionActual sesion, DatosDeClasificacion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                var clave = Validacion.Texto("clave", datos.Clave, LongitudClave, errores);
                var nombre = Validacion.Texto("nombre", datos.Nombre, LongitudNombre, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<MarcaDto>(ErroresCatalogo.DatosInvalidos(errores));
                }

                var id = identificadores.Nuevo();
                try
                {
                    _ = await sql.EjecutarAsync(
                        $"INSERT INTO cat_marca (id, empresa_id, clave, nombre, activo, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @c, @n, 1, {Utiles.ValoresDeCreacion})",
                        ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@id", id), ("@e", sesion.EmpresaId), ("@c", clave), ("@n", nombre)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<MarcaDto>(ErroresCatalogo.ClaveRepetida(ErroresCatalogo.CodigoMarcaClaveRepetida, "una marca"));
                }

                var creada = (await BuscarMarcaAsync(sesion.EmpresaId, id, false, ct))!;
                await registro.BitacoraAsync("cat_marca", id, "alta", null, FotoMarca(creada), ct);
                return Resultado.Correcto(creada);
            },
            cancelacion);
    }

    public Task<Resultado<MarcaDto>> EditarMarcaAsync(SesionActual sesion, Guid id, DatosDeClasificacion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (datos.Version is null)
                {
                    return Resultado.Fallo<MarcaDto>(ErroresCatalogo.DatoInvalido("version", "Es obligatoria."));
                }

                var actual = await BuscarMarcaAsync(sesion.EmpresaId, id, true, ct);
                if (actual is null)
                {
                    return Resultado.Fallo<MarcaDto>(ErroresCatalogo.NoExiste("Marca"));
                }

                if (actual.Version != datos.Version)
                {
                    return Resultado.Fallo<MarcaDto>(ErroresCatalogo.VersionObsoleta("Marca"));
                }

                var errores = new List<DetalleError>();
                var clave = datos.Clave is null ? actual.Clave : Validacion.Texto("clave", datos.Clave, LongitudClave, errores);
                var nombre = datos.Nombre is null ? actual.Nombre : Validacion.Texto("nombre", datos.Nombre, LongitudNombre, errores);
                var activo = datos.Activo ?? actual.Activo;
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<MarcaDto>(ErroresCatalogo.DatosInvalidos(errores));
                }

                if (actual.Activo && !activo && await sql.ContarAsync(
                    "SELECT COUNT(*) FROM cat_concepto WHERE empresa_id = @e AND marca_id = @i AND estado <> 'inactivo'", ct, ("@e", sesion.EmpresaId), ("@i", id)) > 0)
                {
                    return Resultado.Fallo<MarcaDto>(ErroresCatalogo.ClasificacionEnUso("la marca"));
                }

                try
                {
                    _ = await sql.EjecutarAsync(
                        $"UPDATE cat_marca SET clave = @c, nombre = @n, activo = @a, {Utiles.AsignacionDeCambio} WHERE id = @id AND empresa_id = @e",
                        ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@c", clave), ("@n", nombre), ("@a", activo), ("@id", id), ("@e", sesion.EmpresaId)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<MarcaDto>(ErroresCatalogo.ClaveRepetida(ErroresCatalogo.CodigoMarcaClaveRepetida, "una marca"));
                }

                var cambiada = (await BuscarMarcaAsync(sesion.EmpresaId, id, false, ct))!;
                var (antes, despues) = RegistroDeCambios.Diferencia(FotoMarca(actual), FotoMarca(cambiada));
                await registro.BitacoraAsync("cat_marca", id, "cambio", antes, despues, ct);
                return Resultado.Correcto(cambiada);
            },
            cancelacion);
    }

    private async Task<MarcaDto?> BuscarMarcaAsync(Guid empresaId, Guid id, bool bloquear, CancellationToken ct) =>
        await sql.PrimeroAsync(
            "SELECT id, clave, nombre, activo, version FROM cat_marca WHERE id = @i AND empresa_id = @e" + (bloquear ? " FOR UPDATE" : string.Empty),
            MapaMarca, ct, ("@i", id), ("@e", empresaId));

    private static MarcaDto MapaMarca(System.Data.Common.DbDataReader l) => new(l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetBoolean(3), l.GetInt32(4));

    private static Dictionary<string, object?> FotoMarca(MarcaDto m) => new() { ["clave"] = m.Clave, ["nombre"] = m.Nombre, ["activo"] = m.Activo };

    // ---------- unidades de medida ----------

    public async Task<PaginaDeDatos<UnidadDto>> ListarUnidadesAsync(SesionActual sesion, bool? activo, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        const string Filtro = " FROM cat_unidad_medida WHERE empresa_id = @e AND (@a IS NULL OR activo = @a)";
        var p = new (string, object?)[] { ("@e", sesion.EmpresaId), ("@a", activo) };
        var total = (int)await sql.ContarAsync("SELECT COUNT(*)" + Filtro, cancelacion, p);
        var filas = await sql.ListarAsync(
            "SELECT id, clave, nombre, activo, version" + Filtro + " ORDER BY clave, id LIMIT @t OFFSET @s",
            l => new UnidadDto(l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetBoolean(3), [], l.GetInt32(4)), cancelacion,
            [.. p, ("@t", pagina.Tamano), ("@s", pagina.Saltar)]);
        var datos = new List<UnidadDto>(filas.Count);
        foreach (var u in filas)
        {
            datos.Add(u with { Conversiones = await ConversionesDeAsync(u.Id, cancelacion) });
        }

        return new PaginaDeDatos<UnidadDto>(datos, pagina.Pagina, pagina.Tamano, total);
    }

    public async Task<Resultado<UnidadDto>> ObtenerUnidadAsync(SesionActual sesion, Guid id, CancellationToken cancelacion) =>
        await BuscarUnidadAsync(sesion.EmpresaId, id, false, cancelacion) is { } u ? Resultado.Correcto(u) : Resultado.Fallo<UnidadDto>(ErroresCatalogo.NoExiste("Unidad de medida"));

    public Task<Resultado<UnidadDto>> CrearUnidadAsync(SesionActual sesion, DatosDeClasificacion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                var clave = Validacion.Texto("clave", datos.Clave, 20, errores);
                var nombre = Validacion.Texto("nombre", datos.Nombre, 100, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<UnidadDto>(ErroresCatalogo.DatosInvalidos(errores));
                }

                var id = identificadores.Nuevo();
                try
                {
                    _ = await sql.EjecutarAsync(
                        $"INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, activo, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @c, @n, 1, {Utiles.ValoresDeCreacion})",
                        ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@id", id), ("@e", sesion.EmpresaId), ("@c", clave), ("@n", nombre)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<UnidadDto>(ErroresCatalogo.ClaveRepetida(ErroresCatalogo.CodigoUnidadClaveRepetida, "una unidad de medida"));
                }

                if (datos.Conversiones is { } conversiones)
                {
                    var error = await ReemplazarConversionesAsync(sesion, id, conversiones, ct);
                    if (error is not null)
                    {
                        return Resultado.Fallo<UnidadDto>(error);
                    }
                }

                var creada = (await BuscarUnidadAsync(sesion.EmpresaId, id, false, ct))!;
                await registro.BitacoraAsync("cat_unidad_medida", id, "alta", null, FotoUnidad(creada), ct);
                return Resultado.Correcto(creada);
            },
            cancelacion);
    }

    public Task<Resultado<UnidadDto>> EditarUnidadAsync(SesionActual sesion, Guid id, DatosDeClasificacion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (datos.Version is null)
                {
                    return Resultado.Fallo<UnidadDto>(ErroresCatalogo.DatoInvalido("version", "Es obligatoria."));
                }

                var actual = await BuscarUnidadAsync(sesion.EmpresaId, id, true, ct);
                if (actual is null)
                {
                    return Resultado.Fallo<UnidadDto>(ErroresCatalogo.NoExiste("Unidad de medida"));
                }

                if (actual.Version != datos.Version)
                {
                    return Resultado.Fallo<UnidadDto>(ErroresCatalogo.VersionObsoleta("Unidad de medida"));
                }

                var errores = new List<DetalleError>();
                var clave = datos.Clave is null ? actual.Clave : Validacion.Texto("clave", datos.Clave, 20, errores);
                var nombre = datos.Nombre is null ? actual.Nombre : Validacion.Texto("nombre", datos.Nombre, 100, errores);
                var activo = datos.Activo ?? actual.Activo;
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<UnidadDto>(ErroresCatalogo.DatosInvalidos(errores));
                }

                if (actual.Activo && !activo && await sql.ContarAsync(
                    "SELECT COUNT(*) FROM cat_concepto WHERE empresa_id = @e AND unidad_medida_id = @i AND estado <> 'inactivo'", ct, ("@e", sesion.EmpresaId), ("@i", id)) > 0)
                {
                    return Resultado.Fallo<UnidadDto>(ErroresCatalogo.ClasificacionEnUso("la unidad de medida"));
                }

                try
                {
                    _ = await sql.EjecutarAsync(
                        $"UPDATE cat_unidad_medida SET clave = @c, nombre = @n, activo = @a, {Utiles.AsignacionDeCambio} WHERE id = @id AND empresa_id = @e",
                        ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@c", clave), ("@n", nombre), ("@a", activo), ("@id", id), ("@e", sesion.EmpresaId)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<UnidadDto>(ErroresCatalogo.ClaveRepetida(ErroresCatalogo.CodigoUnidadClaveRepetida, "una unidad de medida"));
                }

                if (datos.Conversiones is { } conversiones)
                {
                    var error = await ReemplazarConversionesAsync(sesion, id, conversiones, ct);
                    if (error is not null)
                    {
                        return Resultado.Fallo<UnidadDto>(error);
                    }
                }

                var cambiada = (await BuscarUnidadAsync(sesion.EmpresaId, id, false, ct))!;
                var (antes, despues) = RegistroDeCambios.Diferencia(FotoUnidad(actual), FotoUnidad(cambiada));
                await registro.BitacoraAsync("cat_unidad_medida", id, "cambio", antes, despues, ct);
                return Resultado.Correcto(cambiada);
            },
            cancelacion);
    }

    private async Task<ErrorRegla?> ReemplazarConversionesAsync(SesionActual sesion, Guid desde, IReadOnlyList<ConversionDto> conversiones, CancellationToken ct)
    {
        var vistas = new HashSet<Guid>();
        foreach (var c in conversiones)
        {
            if (c.Factor <= 0)
            {
                return ErroresCatalogo.ConversionInvalida("El factor debe ser positivo.");
            }

            if (c.HaciaUnidadId == desde)
            {
                return ErroresCatalogo.ConversionInvalida("No puede convertir una unidad hacia sí misma.");
            }

            if (!vistas.Add(c.HaciaUnidadId))
            {
                return ErroresCatalogo.ConversionInvalida("La unidad destino se repite.");
            }

            if (await sql.ContarAsync("SELECT COUNT(*) FROM cat_unidad_medida WHERE id = @i AND empresa_id = @e", ct, ("@i", c.HaciaUnidadId), ("@e", sesion.EmpresaId)) == 0)
            {
                return ErroresCatalogo.ConversionInvalida("La unidad destino no existe.");
            }
        }

        _ = await sql.EjecutarAsync("DELETE FROM cat_conversion_unidad WHERE desde_unidad_id = @d AND empresa_id = @e", ct, ("@d", desde), ("@e", sesion.EmpresaId));
        foreach (var c in conversiones)
        {
            _ = await sql.EjecutarAsync(
                $"INSERT INTO cat_conversion_unidad (id, empresa_id, desde_unidad_id, hacia_unidad_id, factor, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @d, @h, @f, {Utiles.ValoresDeCreacion})",
                ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@id", identificadores.Nuevo()), ("@e", sesion.EmpresaId), ("@d", desde), ("@h", c.HaciaUnidadId), ("@f", c.Factor)));
        }

        return null;
    }

    private async Task<IReadOnlyList<ConversionDto>> ConversionesDeAsync(Guid unidadId, CancellationToken ct) =>
        await sql.ListarAsync(
            "SELECT hacia_unidad_id, factor FROM cat_conversion_unidad WHERE desde_unidad_id = @d ORDER BY id", l => new ConversionDto(l.GetGuid(0), l.GetDecimal(1)), ct, ("@d", unidadId));

    private async Task<UnidadDto?> BuscarUnidadAsync(Guid empresaId, Guid id, bool bloquear, CancellationToken ct)
    {
        var unidad = await sql.PrimeroAsync(
            "SELECT id, clave, nombre, activo, version FROM cat_unidad_medida WHERE id = @i AND empresa_id = @e" + (bloquear ? " FOR UPDATE" : string.Empty),
            l => new UnidadDto(l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetBoolean(3), [], l.GetInt32(4)), ct, ("@i", id), ("@e", empresaId));
        return unidad is null ? null : unidad with { Conversiones = await ConversionesDeAsync(id, ct) };
    }

    private static Dictionary<string, object?> FotoUnidad(UnidadDto u) => new()
    {
        ["clave"] = u.Clave,
        ["nombre"] = u.Nombre,
        ["activo"] = u.Activo,
        ["conversiones"] = string.Join(";", u.Conversiones.OrderBy(c => c.HaciaUnidadId).Select(c => $"{c.HaciaUnidadId}={c.Factor}")),
    };

    // ---------- impuestos ----------

    public async Task<PaginaDeDatos<ImpuestoDto>> ListarImpuestosAsync(SesionActual sesion, bool? activo, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        const string Filtro = " FROM cat_impuesto WHERE empresa_id = @e AND (@a IS NULL OR activo = @a)";
        var p = new (string, object?)[] { ("@e", sesion.EmpresaId), ("@a", activo) };
        var total = (int)await sql.ContarAsync("SELECT COUNT(*)" + Filtro, cancelacion, p);
        var datos = await sql.ListarAsync(
            "SELECT id, clave, nombre, tasa, activo, version" + Filtro + " ORDER BY clave, id LIMIT @t OFFSET @s", MapaImpuesto, cancelacion,
            [.. p, ("@t", pagina.Tamano), ("@s", pagina.Saltar)]);
        return new PaginaDeDatos<ImpuestoDto>(datos, pagina.Pagina, pagina.Tamano, total);
    }

    public async Task<Resultado<ImpuestoDto>> ObtenerImpuestoAsync(SesionActual sesion, Guid id, CancellationToken cancelacion) =>
        await BuscarImpuestoAsync(sesion.EmpresaId, id, false, cancelacion) is { } i ? Resultado.Correcto(i) : Resultado.Fallo<ImpuestoDto>(ErroresCatalogo.NoExiste("Impuesto"));

    public Task<Resultado<ImpuestoDto>> CrearImpuestoAsync(SesionActual sesion, DatosDeClasificacion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                var clave = Validacion.Texto("clave", datos.Clave, 20, errores);
                var nombre = Validacion.Texto("nombre", datos.Nombre, 100, errores);
                var tasa = ValidarTasa(datos.Tasa, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ImpuestoDto>(ErroresCatalogo.DatosInvalidos(errores));
                }

                var id = identificadores.Nuevo();
                try
                {
                    _ = await sql.EjecutarAsync(
                        $"INSERT INTO cat_impuesto (id, empresa_id, clave, nombre, tasa, activo, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @c, @n, @t, 1, {Utiles.ValoresDeCreacion})",
                        ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@id", id), ("@e", sesion.EmpresaId), ("@c", clave), ("@n", nombre), ("@t", tasa)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<ImpuestoDto>(ErroresCatalogo.ClaveRepetida(ErroresCatalogo.CodigoImpuestoClaveRepetida, "un impuesto"));
                }

                var creado = (await BuscarImpuestoAsync(sesion.EmpresaId, id, false, ct))!;
                await registro.BitacoraAsync("cat_impuesto", id, "alta", null, FotoImpuesto(creado), ct);
                return Resultado.Correcto(creado);
            },
            cancelacion);
    }

    public Task<Resultado<ImpuestoDto>> EditarImpuestoAsync(SesionActual sesion, Guid id, DatosDeClasificacion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (datos.Version is null)
                {
                    return Resultado.Fallo<ImpuestoDto>(ErroresCatalogo.DatoInvalido("version", "Es obligatoria."));
                }

                var actual = await BuscarImpuestoAsync(sesion.EmpresaId, id, true, ct);
                if (actual is null)
                {
                    return Resultado.Fallo<ImpuestoDto>(ErroresCatalogo.NoExiste("Impuesto"));
                }

                if (actual.Version != datos.Version)
                {
                    return Resultado.Fallo<ImpuestoDto>(ErroresCatalogo.VersionObsoleta("Impuesto"));
                }

                var errores = new List<DetalleError>();
                var clave = datos.Clave is null ? actual.Clave : Validacion.Texto("clave", datos.Clave, 20, errores);
                var nombre = datos.Nombre is null ? actual.Nombre : Validacion.Texto("nombre", datos.Nombre, 100, errores);
                var tasa = datos.Tasa is null ? actual.Tasa : ValidarTasa(datos.Tasa, errores);
                var activo = datos.Activo ?? actual.Activo;
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ImpuestoDto>(ErroresCatalogo.DatosInvalidos(errores));
                }

                try
                {
                    _ = await sql.EjecutarAsync(
                        $"UPDATE cat_impuesto SET clave = @c, nombre = @n, tasa = @t, activo = @a, {Utiles.AsignacionDeCambio} WHERE id = @id AND empresa_id = @e",
                        ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@c", clave), ("@n", nombre), ("@t", tasa), ("@a", activo), ("@id", id), ("@e", sesion.EmpresaId)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<ImpuestoDto>(ErroresCatalogo.ClaveRepetida(ErroresCatalogo.CodigoImpuestoClaveRepetida, "un impuesto"));
                }

                var cambiado = (await BuscarImpuestoAsync(sesion.EmpresaId, id, false, ct))!;
                var (antes, despues) = RegistroDeCambios.Diferencia(FotoImpuesto(actual), FotoImpuesto(cambiado));
                await registro.BitacoraAsync("cat_impuesto", id, "cambio", antes, despues, ct);
                return Resultado.Correcto(cambiado);
            },
            cancelacion);
    }

    private static decimal ValidarTasa(decimal? tasa, List<DetalleError> errores)
    {
        if (tasa is not { } t)
        {
            errores.Add(new DetalleError("tasa", "Es obligatoria."));
            return 0m;
        }

        if (t is < 0m or > 100m)
        {
            errores.Add(new DetalleError("tasa", "Va de 0 a 100 (porcentaje)."));
        }

        return t;
    }

    private async Task<ImpuestoDto?> BuscarImpuestoAsync(Guid empresaId, Guid id, bool bloquear, CancellationToken ct) =>
        await sql.PrimeroAsync(
            "SELECT id, clave, nombre, tasa, activo, version FROM cat_impuesto WHERE id = @i AND empresa_id = @e" + (bloquear ? " FOR UPDATE" : string.Empty),
            MapaImpuesto, ct, ("@i", id), ("@e", empresaId));

    private static ImpuestoDto MapaImpuesto(System.Data.Common.DbDataReader l) =>
        new(l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetDecimal(3), l.GetBoolean(4), l.GetInt32(5));

    private static Dictionary<string, object?> FotoImpuesto(ImpuestoDto i) =>
        new() { ["clave"] = i.Clave, ["nombre"] = i.Nombre, ["tasa"] = i.Tasa, ["activo"] = i.Activo };
}
