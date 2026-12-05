using System.Data.Common;
using Plataforma.Catalogo.Contratos;
using Plataforma.Catalogo.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Catalogo.Aplicacion;

public sealed record MargenDto(Guid Id, Guid? ConceptoId, Guid? CategoriaId, decimal Porcentaje, int Version);

public sealed record PeticionDeMargen(Guid? ConceptoId, Guid? CategoriaId, decimal? Porcentaje, int? Version);

/// <summary>
/// Margen mínimo por concepto o por categoría (FR-CAT-011). Leerlo exige <c>cat.costo.consultar</c> (§9); escribirlo, además,
/// <c>cat.precio.administrar</c> con alcance de empresa (DEC-209), que exige la ruta. Un precio bajo el margen solo genera una advertencia
/// (DEC-116 punto 3); el margen se mide sobre el precio: <c>(precio − costo) / precio</c>.
/// </summary>
public sealed class AdministrarMargenes(
    IConexionOperacion operacion, ComandosSql sql, RegistroDeCambios registro, IReloj reloj, IGeneradorIdentificador identificadores, PermisosDelActor permisos)
{
    private const string Seleccion = "SELECT id, concepto_id, categoria_id, porcentaje, version FROM cat_margen_minimo WHERE empresa_id = @e";

    private static MargenDto Mapa(DbDataReader l) => new(l.GetGuid(0), Lectura.GuidONulo(l, 1), Lectura.GuidONulo(l, 2), l.GetDecimal(3), l.GetInt32(4));

    public async Task<PaginaDeDatos<MargenDto>> ListarAsync(SesionActual sesion, Guid? conceptoId, Guid? categoriaId, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        const string Filtro = " AND (@c IS NULL OR concepto_id = @c) AND (@k IS NULL OR categoria_id = @k)";
        var p = new (string, object?)[] { ("@e", sesion.EmpresaId), ("@c", conceptoId), ("@k", categoriaId) };
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM cat_margen_minimo WHERE empresa_id = @e" + Filtro, cancelacion, p);
        var datos = await sql.ListarAsync(Seleccion + Filtro + " ORDER BY id LIMIT @t OFFSET @s", Mapa, cancelacion, [.. p, ("@t", pagina.Tamano), ("@s", pagina.Saltar)]);
        return new PaginaDeDatos<MargenDto>(datos, pagina.Pagina, pagina.Tamano, total);
    }

    /// <summary>Fija el margen de un concepto o de una categoría: lo crea o, si ya existe, lo cambia (la versión es obligatoria en el cambio).</summary>
    public Task<Resultado<MargenDto>> FijarAsync(SesionActual sesion, PeticionDeMargen datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (!await permisos.TieneAsync(PermisosDeCatalogo.CostoConsultar, ct))
                {
                    return Resultado.Fallo<MargenDto>(ErroresCatalogo.PermisoDenegado());
                }

                if ((datos.ConceptoId is null) == (datos.CategoriaId is null))
                {
                    return Resultado.Fallo<MargenDto>(ErroresCatalogo.MargenAlcance());
                }

                if (datos.Porcentaje is not { } porcentaje || porcentaje < 0m || porcentaje >= 100m || Math.Round(porcentaje, 4) != porcentaje)
                {
                    return Resultado.Fallo<MargenDto>(ErroresCatalogo.DatoInvalido("porcentaje", "Va de 0 a menos de 100, con cuatro decimales como máximo."));
                }

                var existeObjetivo = datos.ConceptoId is { } c
                    ? await sql.ContarAsync("SELECT COUNT(*) FROM cat_concepto WHERE id = @i AND empresa_id = @e", ct, ("@i", c), ("@e", sesion.EmpresaId))
                    : await sql.ContarAsync("SELECT COUNT(*) FROM cat_categoria WHERE id = @i AND empresa_id = @e", ct, ("@i", datos.CategoriaId), ("@e", sesion.EmpresaId));
                if (existeObjetivo == 0)
                {
                    return Resultado.Fallo<MargenDto>(ErroresCatalogo.NoExiste(datos.ConceptoId is null ? "Categoría" : "Concepto"));
                }

                var actual = await sql.PrimeroAsync(
                    Seleccion + " AND ((@c IS NOT NULL AND concepto_id = @c) OR (@k IS NOT NULL AND categoria_id = @k)) FOR UPDATE", Mapa, ct,
                    ("@e", sesion.EmpresaId), ("@c", datos.ConceptoId), ("@k", datos.CategoriaId));
                var origen = Utiles.Origen(sesion, reloj.Ahora);
                if (actual is null)
                {
                    var id = identificadores.Nuevo();
                    try
                    {
                        _ = await sql.EjecutarAsync(
                            $"INSERT INTO cat_margen_minimo (id, empresa_id, concepto_id, categoria_id, porcentaje, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @c, @k, @p, {Utiles.ValoresDeCreacion})",
                            ct, origen.Con(("@id", id), ("@e", sesion.EmpresaId), ("@c", datos.ConceptoId), ("@k", datos.CategoriaId), ("@p", porcentaje)));
                    }
                    catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                    {
                        return Resultado.Fallo<MargenDto>(ErroresCatalogo.VersionObsoleta("Margen mínimo"));
                    }

                    await registro.BitacoraAsync(
                        "cat_margen_minimo", id, "alta", null,
                        new Dictionary<string, object?> { ["conceptoId"] = datos.ConceptoId, ["categoriaId"] = datos.CategoriaId, ["margenMinimo"] = porcentaje }, ct);
                    return Resultado.Correcto(new MargenDto(id, datos.ConceptoId, datos.CategoriaId, porcentaje, 1));
                }

                if (datos.Version is null)
                {
                    return Resultado.Fallo<MargenDto>(ErroresCatalogo.DatoInvalido("version", "Es obligatoria para cambiar un margen que ya existe."));
                }

                if (actual.Version != datos.Version)
                {
                    return Resultado.Fallo<MargenDto>(ErroresCatalogo.VersionObsoleta("Margen mínimo"));
                }

                _ = await sql.EjecutarAsync(
                    $"UPDATE cat_margen_minimo SET porcentaje = @p, {Utiles.AsignacionDeCambio} WHERE id = @i AND empresa_id = @e", ct, origen.Con(("@p", porcentaje), ("@i", actual.Id), ("@e", sesion.EmpresaId)));
                await registro.BitacoraAsync(
                    "cat_margen_minimo", actual.Id, "cambio", new Dictionary<string, object?> { ["margenMinimo"] = actual.Porcentaje }, new Dictionary<string, object?> { ["margenMinimo"] = porcentaje }, ct);
                return Resultado.Correcto(actual with { Porcentaje = porcentaje, Version = actual.Version + 1 });
            },
            cancelacion);
    }
}

public sealed record EquivalenciaDto(
    Guid Id, Guid ConceptoId, Guid EquivalenteId, string EquivalenteCodigo, string EquivalenteNombre, string Direccion, string? Nota, bool Activa, int Version, bool Inversa = false);

public sealed record PeticionDeEquivalencia(Guid? EquivalenteId, string? Direccion, string? Nota, bool? Activa, int? Version);

/// <summary>
/// Equivalencias generales entre conceptos (FR-CAT-015, PROPUESTO). La compatibilidad vehicular y las referencias cruzadas son de AUT. Una
/// equivalencia <c>direccional</c> dice que el concepto se puede sustituir por el equivalente y no al revés; <c>bidireccional</c>, que vale en los dos sentidos.
/// </summary>
public sealed class AdministrarEquivalencias(IConexionOperacion operacion, ComandosSql sql, RegistroDeCambios registro, IReloj reloj, IGeneradorIdentificador identificadores)
{
    private const string Seleccion =
        "SELECT q.id, q.concepto_id, e.id, e.codigo, e.nombre, q.direccion, q.nota, q.activa, q.version FROM cat_equivalencia q JOIN cat_concepto e ON e.id = q.equivalente_id AND e.empresa_id = q.empresa_id WHERE q.empresa_id = @e";

    private static EquivalenciaDto Mapa(DbDataReader l) => Mapa(l, false);

    /// <summary><paramref name="inversa"/>: la declaró el otro concepto; solo se edita desde él (IT-028).</summary>
    private static EquivalenciaDto Mapa(DbDataReader l, bool inversa) =>
        new(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetString(3), l.GetString(4), l.GetString(5), Lectura.TextoONulo(l, 6), l.GetBoolean(7), l.GetInt32(8), inversa);

    /// <summary>Las equivalencias del concepto: las que él declara y, de las demás, las bidireccionales que lo nombran (vistas desde él).</summary>
    public async Task<Resultado<PaginaDeDatos<EquivalenciaDto>>> ListarAsync(SesionActual sesion, Guid conceptoId, bool? activa, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (await sql.ContarAsync("SELECT COUNT(*) FROM cat_concepto WHERE id = @i AND empresa_id = @e", cancelacion, ("@i", conceptoId), ("@e", sesion.EmpresaId)) == 0)
        {
            return Resultado.Fallo<PaginaDeDatos<EquivalenciaDto>>(ErroresCatalogo.NoExiste("Concepto"));
        }

        const string Directas = Seleccion + " AND q.concepto_id = @c AND (@a IS NULL OR q.activa = @a)";
        var p = new (string, object?)[] { ("@e", sesion.EmpresaId), ("@c", conceptoId), ("@a", activa) };
        var directas = await sql.ListarAsync(Directas + " ORDER BY e.codigo", Mapa, cancelacion, p);
        var inversas = await sql.ListarAsync(
            "SELECT q.id, @c, e.id, e.codigo, e.nombre, q.direccion, q.nota, q.activa, q.version FROM cat_equivalencia q JOIN cat_concepto e ON e.id = q.concepto_id AND e.empresa_id = q.empresa_id "
            + "WHERE q.empresa_id = @e AND q.equivalente_id = @c AND q.direccion = 'bidireccional' AND (@a IS NULL OR q.activa = @a) ORDER BY e.codigo",
            l => Mapa(l, true), cancelacion, p);
        var todas = directas.Concat(inversas).ToList();
        return Resultado.Correcto(new PaginaDeDatos<EquivalenciaDto>([.. todas.Skip(pagina.Saltar).Take(pagina.Tamano)], pagina.Pagina, pagina.Tamano, todas.Count));
    }

    public Task<Resultado<EquivalenciaDto>> CrearAsync(SesionActual sesion, Guid conceptoId, PeticionDeEquivalencia datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                if (datos.EquivalenteId is null)
                {
                    errores.Add(new DetalleError("equivalenteId", "Es obligatorio."));
                }
                else if (datos.EquivalenteId == conceptoId)
                {
                    errores.Add(new DetalleError("equivalenteId", "Un concepto no es equivalente de sí mismo."));
                }

                if (datos.Direccion is not ("bidireccional" or "direccional"))
                {
                    errores.Add(new DetalleError("direccion", "Debe ser «bidireccional» o «direccional»."));
                }

                var nota = Validacion.TextoOpcional("nota", datos.Nota, 500, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<EquivalenciaDto>(ErroresCatalogo.DatosInvalidos(errores));
                }

                if (await sql.ContarAsync("SELECT COUNT(*) FROM cat_concepto WHERE id = @i AND empresa_id = @e", ct, ("@i", conceptoId), ("@e", sesion.EmpresaId)) == 0)
                {
                    return Resultado.Fallo<EquivalenciaDto>(ErroresCatalogo.NoExiste("Concepto"));
                }

                if (await sql.ContarAsync("SELECT COUNT(*) FROM cat_concepto WHERE id = @i AND empresa_id = @e", ct, ("@i", datos.EquivalenteId), ("@e", sesion.EmpresaId)) == 0)
                {
                    return Resultado.Fallo<EquivalenciaDto>(ErroresCatalogo.ReferenciaNoValida("equivalenteId"));
                }

                var id = identificadores.Nuevo();
                try
                {
                    _ = await sql.EjecutarAsync(
                        $"INSERT INTO cat_equivalencia (id, empresa_id, concepto_id, equivalente_id, direccion, nota, activa, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @c, @q, @d, @n, 1, {Utiles.ValoresDeCreacion})",
                        ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@id", id), ("@e", sesion.EmpresaId), ("@c", conceptoId), ("@q", datos.EquivalenteId), ("@d", datos.Direccion), ("@n", nota)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<EquivalenciaDto>(ErroresCatalogo.EquivalenciaRepetida());
                }

                var creada = (await sql.ListarAsync(Seleccion + " AND q.id = @i", Mapa, ct, ("@e", sesion.EmpresaId), ("@i", id)))[0];
                await registro.BitacoraAsync(
                    "cat_concepto", conceptoId, "equivalencia_alta", null,
                    new Dictionary<string, object?> { ["equivalenteId"] = datos.EquivalenteId, ["direccion"] = datos.Direccion, ["nota"] = nota }, ct);
                return Resultado.Correcto(creada);
            },
            cancelacion);
    }

    public Task<Resultado<EquivalenciaDto>> EditarAsync(SesionActual sesion, Guid conceptoId, Guid id, PeticionDeEquivalencia datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (datos.Version is null)
                {
                    return Resultado.Fallo<EquivalenciaDto>(ErroresCatalogo.DatoInvalido("version", "Es obligatoria."));
                }

                var actual = await sql.PrimeroAsync(Seleccion + " AND q.id = @i AND q.concepto_id = @c FOR UPDATE OF q", Mapa, ct, ("@e", sesion.EmpresaId), ("@i", id), ("@c", conceptoId));
                if (actual is null)
                {
                    return Resultado.Fallo<EquivalenciaDto>(ErroresCatalogo.NoExiste("Equivalencia"));
                }

                if (actual.Version != datos.Version)
                {
                    return Resultado.Fallo<EquivalenciaDto>(ErroresCatalogo.VersionObsoleta("Equivalencia"));
                }

                var errores = new List<DetalleError>();
                var nota = datos.Nota is null ? actual.Nota : Validacion.TextoOpcional("nota", datos.Nota, 500, errores);
                if (datos.Direccion is not null and not ("bidireccional" or "direccional"))
                {
                    errores.Add(new DetalleError("direccion", "Debe ser «bidireccional» o «direccional»."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<EquivalenciaDto>(ErroresCatalogo.DatosInvalidos(errores));
                }

                var direccion = datos.Direccion ?? actual.Direccion;
                var activa = datos.Activa ?? actual.Activa;
                _ = await sql.EjecutarAsync(
                    $"UPDATE cat_equivalencia SET direccion = @d, nota = @n, activa = @a, {Utiles.AsignacionDeCambio} WHERE id = @i AND empresa_id = @e",
                    ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@d", direccion), ("@n", nota), ("@a", activa), ("@i", id), ("@e", sesion.EmpresaId)));
                await registro.BitacoraAsync(
                    "cat_concepto", conceptoId, "equivalencia_cambio",
                    new Dictionary<string, object?> { ["equivalenciaId"] = id, ["direccion"] = actual.Direccion, ["nota"] = actual.Nota, ["activa"] = actual.Activa },
                    new Dictionary<string, object?> { ["equivalenciaId"] = id, ["direccion"] = direccion, ["nota"] = nota, ["activa"] = activa }, ct);
                return Resultado.Correcto(actual with { Direccion = direccion, Nota = nota, Activa = activa, Version = actual.Version + 1 });
            },
            cancelacion);
    }
}
