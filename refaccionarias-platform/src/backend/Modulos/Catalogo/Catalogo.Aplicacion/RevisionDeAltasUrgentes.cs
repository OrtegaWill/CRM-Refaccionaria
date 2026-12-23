using System.Globalization;
using System.Text.Json.Serialization;
using Plataforma.Catalogo.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;

namespace Plataforma.Catalogo.Aplicacion;

/// <summary>
/// Quién revisa en el central: la empresa y el usuario de la sesión del portal (<c>SesionDelPortal</c>, que es de SYN y CAT no conoce; la ruta del portal la
/// traduce, BR-CORE-001). El permiso <c>syn.revision.resolver</c> lo exige esa ruta.
/// </summary>
public sealed record SesionDeRevision(Guid EmpresaId, Guid UsuarioId);

/// <summary>Lo que se corrige al adoptar (SPEC-CAT-003 §6 paso 2). Campo nulo: no cambia. Sin lista, la del precio vigente del concepto.</summary>
public sealed record PeticionDeAdopcion(string? Codigo = null, string? Nombre = null, Guid? CategoriaId = null, PrecioDeAltaUrgente? Precio = null, string? Nota = null);

/// <summary>Declara el sustituto del urgente. <c>Codigo</c>: el definitivo de la pieza unida cuando el suyo choca; sin él se le agrega un sufijo.</summary>
public sealed record PeticionDeUnion(Guid? SustitutoId, string? Nota, string? Codigo = null);

/// <summary>
/// Una sucursal que la sesión del portal puede revisar (IT-687): la empresa y la sucursal salen del alcance de la sesión, nunca de la petición;
/// <see cref="VeCosto"/> si además tiene <c>cat.costo.consultar</c> en ella.
/// </summary>
public sealed record SucursalDeRevision(Guid EmpresaId, Guid SucursalId, bool VeCosto);

/// <summary>El precio abierto del alta urgente (el primero de sus listas abiertas, por inicio).</summary>
public sealed record PrecioDeAltaUrgenteDto(Guid Id, Guid ListaPrecioId, decimal Importe, DateTimeOffset VigenteDesde);

/// <summary>Otro concepto de la empresa con el que choca: por su código interno (<c>codigo</c>) o por un código de barras o secundario (<c>codigoBarras</c>).</summary>
public sealed record ChoqueDeAltaUrgenteDto(Guid ConceptoId, string Codigo, string Nombre, string Por, string Valor);

/// <summary>
/// Una alta urgente en la bandeja del portal (SPEC-SYN-003 §6 y §7.3; SPEC-CAT-003 §6 paso 2). <c>Nota</c> es la del alta (el motivo de su precio).
/// <c>RevisionMotivo</c>: <c>codigo_repetido</c> si su código interno o alguno de sus códigos choca. El costo solo sale con <c>cat.costo.consultar</c>.
/// </summary>
public sealed record AltaUrgenteDto(
    Guid Id, Guid EmpresaId, Guid SucursalId, string Codigo, string Nombre, Guid? CategoriaId, string? CategoriaNombre, string Estado, string RevisionEstado,
    string? RevisionMotivo, PrecioDeAltaUrgenteDto? Precio, string? Nota, IReadOnlyList<ChoqueDeAltaUrgenteDto> ChocaCon, DateTimeOffset CreadoEn, int Version)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? CostoReferencia { get; init; }
}

/// <summary>
/// La oficina adopta o une una pieza dada de alta con urgencia (SPEC-CAT-003 §6 paso 2 y §8, CP-10; SPEC-SYN-003 §7.3; IT-549). Solo en el central: sin evento, porque
/// lo del central llega a la sucursal en la versión. No toca ventas ni existencia. Al resolver un choque limpia la marca <c>revision_motivo</c> de quien ya no choca,
/// para que la versión se pueda publicar.
/// Orden de bloqueos: las filas de los conceptos por identificador; el precio abierto; los códigos.
/// </summary>
public sealed class RevisarAltasUrgentes(IConexionOperacion operacion, ComandosSql sql, IReloj reloj, IGeneradorIdentificador identificadores)
{
    private const string PorRevisar = "por_revisar";
    private const string Adoptado = "adoptado";
    private const string Unido = "unido";

    private readonly LectorDeConceptos _lector = new(sql);

    private sealed record Fila(string Codigo, string Nombre, Guid? CategoriaId, string Estado, string? Revision, string? Motivo, decimal? Costo);

    public Task<Resultado<ConceptoDto>> AdoptarAsync(SesionDeRevision sesion, Guid conceptoId, PeticionDeAdopcion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                var codigo = datos.Codigo is null ? null : Validacion.Texto("codigo", datos.Codigo, 50, errores);
                var nombre = datos.Nombre is null ? null : Validacion.Texto("nombre", datos.Nombre, 200, errores);
                var importe = datos.Precio is null ? (decimal?)null : Validacion.Importe("precio.importe", datos.Precio.Importe, errores);
                var nota = Validacion.TextoOpcional("nota", datos.Nota, 500, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.DatosInvalidos(errores));
                }

                if (importe < 0m)
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.PrecioNegativo("precio.importe"));
                }

                var actual = await BloquearAsync(sesion.EmpresaId, conceptoId, ct);
                if (actual is null)
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.NoExiste("Concepto"));
                }

                if (actual.Revision != PorRevisar)
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.ConceptoTransicion("adoptar", actual.Revision ?? actual.Estado));
                }

                if (datos.CategoriaId is { } categoria
                    && await sql.ContarAsync("SELECT COUNT(*) FROM cat_categoria WHERE id = @i AND empresa_id = @e AND activo = 1", ct, ("@i", categoria), ("@e", sesion.EmpresaId)) == 0)
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.ReferenciaNoValida("categoriaId"));
                }

                // Lo adoptado entra en la siguiente versión: ni su código ni sus códigos de barras pueden ser de otro concepto.
                var definitivo = codigo ?? actual.Codigo;
                if (await OtroConElCodigoAsync(sesion.EmpresaId, conceptoId, definitivo, ct) is { } otro)
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.ConceptoCodigoRepetido(otro));
                }

                if ((await CodigosRepetidosAsync(sesion.EmpresaId, conceptoId, ct)) is [var repetido, ..])
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.CodigoRepetido(repetido.Valor, repetido.Otro));
                }

                var ahora = Utiles.Truncar(reloj.Ahora);
                decimal? anterior = null;
                if (importe is { } nuevo)
                {
                    var cambio = await CambiarPrecioAsync(sesion, conceptoId, datos.Precio!.ListaPrecioId, nuevo, actual.Costo, nota, ahora, ct);
                    if (!cambio.EsCorrecto)
                    {
                        return Resultado.Fallo<ConceptoDto>(cambio.Error!);
                    }

                    anterior = cambio.Valor;
                }

                var categoriaFinal = datos.CategoriaId ?? actual.CategoriaId;
                try
                {
                    _ = await sql.EjecutarAsync(
                        "UPDATE cat_concepto SET codigo = @cod, nombre = @nom, categoria_id = @cat, revision_estado = @rev, revision_motivo = NULL, revisado_por = @u, revisado_en = @ahora, "
                        + "actualizado_en = @ahora, actualizado_por = @u, version = version + 1 WHERE id = @id AND empresa_id = @e",
                        ct, ("@cod", definitivo), ("@nom", nombre ?? actual.Nombre), ("@cat", categoriaFinal), ("@rev", Adoptado), ("@u", sesion.UsuarioId), ("@ahora", ahora),
                        ("@id", conceptoId), ("@e", sesion.EmpresaId));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.ConceptoCodigoRepetido(await OtroConElCodigoAsync(sesion.EmpresaId, conceptoId, definitivo, ct) ?? Guid.Empty));
                }

                await LimpiarMarcasAsync(sesion.EmpresaId, [actual.Codigo, definitivo], [], ct);

                var antes = new Dictionary<string, object?> { ["revisionEstado"] = actual.Revision, ["codigo"] = actual.Codigo, ["nombre"] = actual.Nombre, ["categoriaId"] = actual.CategoriaId };
                var despues = new Dictionary<string, object?> { ["revisionEstado"] = Adoptado, ["codigo"] = definitivo, ["nombre"] = nombre ?? actual.Nombre, ["categoriaId"] = categoriaFinal };
                if (importe is not null)
                {
                    antes["importe"] = anterior;
                    despues["importe"] = importe;
                }

                despues["nota"] = nota;
                await BitacoraAsync(sesion, conceptoId, "adoptar", antes, despues, ahora, ct);
                return Resultado.Correcto((await _lector.UnoAsync(sesion.EmpresaId, conceptoId, false, ct))!);
            },
            cancelacion);
    }

    public Task<Resultado<ConceptoDto>> UnirAsync(SesionDeRevision sesion, Guid conceptoId, PeticionDeUnion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                var codigo = datos.Codigo is null ? null : Validacion.Texto("codigo", datos.Codigo, 50, errores);
                var nota = Validacion.Texto("nota", datos.Nota, 500, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.DatosInvalidos(errores));
                }

                if (datos.SustitutoId is not { } sustitutoId)
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.SustitutoRequerido());
                }

                if (sustitutoId == conceptoId)
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.SustitutoNoValido());
                }

                // Los dos bloqueados en el mismo orden siempre: dos uniones cruzadas no se cierran en ciclo.
                var filas = new Dictionary<Guid, Fila?>();
                foreach (var id in new[] { conceptoId, sustitutoId }.Order())
                {
                    filas[id] = await BloquearAsync(sesion.EmpresaId, id, ct);
                }

                if (filas[conceptoId] is not { } actual)
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.NoExiste("Concepto"));
                }

                if (actual.Revision != PorRevisar)
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.ConceptoTransicion("unir", actual.Revision ?? actual.Estado));
                }

                // Solo a uno activo y ya revisado: no tiene sustituto propio, así que no puede formar un ciclo, ni una cadena con otra alta sin revisar (IT-802).
                if (filas[sustitutoId] is not { Estado: "activo", Revision: not PorRevisar })
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.SustitutoNoValido());
                }

                var definitivo = codigo ?? actual.Codigo;
                if (await OtroConElCodigoAsync(sesion.EmpresaId, conceptoId, definitivo, ct) is { } otro)
                {
                    if (codigo is not null)
                    {
                        return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.ConceptoCodigoRepetido(otro));
                    }

                    // La sucursal rechazaría la versión con dos conceptos del mismo código: la pieza unida, que ya no se vende, cambia el suyo.
                    var sufijo = "~" + conceptoId.ToString("N", CultureInfo.InvariantCulture)[^12..];
                    definitivo = actual.Codigo[..Math.Min(actual.Codigo.Length, 50 - sufijo.Length)] + sufijo;
                }

                var ahora = Utiles.Truncar(reloj.Ahora);
                var quitados = await CodigosRepetidosAsync(sesion.EmpresaId, conceptoId, ct);
                foreach (var quitado in quitados)
                {
                    _ = await sql.EjecutarAsync("DELETE FROM cat_codigo WHERE id = @id AND empresa_id = @e", ct, ("@id", quitado.Id), ("@e", sesion.EmpresaId));
                }

                try
                {
                    _ = await sql.EjecutarAsync(
                        "UPDATE cat_concepto SET codigo = @cod, estado = 'sustituido', sustituto_id = @sus, revision_estado = @rev, revision_motivo = NULL, revisado_por = @u, revisado_en = @ahora, "
                        + "actualizado_en = @ahora, actualizado_por = @u, version = version + 1 WHERE id = @id AND empresa_id = @e",
                        ct, ("@cod", definitivo), ("@sus", sustitutoId), ("@rev", Unido), ("@u", sesion.UsuarioId), ("@ahora", ahora), ("@id", conceptoId), ("@e", sesion.EmpresaId));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.ConceptoCodigoRepetido(await OtroConElCodigoAsync(sesion.EmpresaId, conceptoId, definitivo, ct) ?? Guid.Empty));
                }

                await LimpiarMarcasAsync(sesion.EmpresaId, [actual.Codigo, definitivo], [.. quitados.Select(q => q.Valor)], ct);
                await BitacoraAsync(
                    sesion, conceptoId, "unir",
                    new Dictionary<string, object?> { ["revisionEstado"] = actual.Revision, ["estado"] = actual.Estado, ["codigo"] = actual.Codigo },
                    new Dictionary<string, object?>
                    {
                        ["revisionEstado"] = Unido,
                        ["estado"] = "sustituido",
                        ["sustitutoId"] = sustitutoId,
                        ["codigo"] = definitivo,
                        ["codigosQuitados"] = quitados.Count == 0 ? null : string.Join(";", quitados.Select(q => q.Valor)),
                        ["nota"] = nota,
                    },
                    ahora, ct);
                return Resultado.Correcto((await _lector.UnoAsync(sesion.EmpresaId, conceptoId, false, ct))!);
            },
            cancelacion);
    }

    /// <summary>Motivo de revisión que se filtra en la bandeja (IT-687).</summary>
    public const string MotivoCodigoRepetido = "codigo_repetido";

    /// <summary>El motivo del concepto o, si solo choca un código de barras, el de ese código.</summary>
    private const string Motivo =
        "COALESCE(c.revision_motivo, (SELECT MIN(k.revision_motivo) FROM cat_codigo k WHERE k.empresa_id = c.empresa_id AND k.concepto_id = c.id))";

    private const string Columnas =
        "c.id, c.empresa_id, c.alta_sucursal_id, c.codigo, c.nombre, c.categoria_id, g.nombre, c.estado, c.revision_estado, " + Motivo + ", c.costo_referencia, c.creado_en, c.version "
        + "FROM cat_concepto c LEFT JOIN cat_categoria g ON g.id = c.categoria_id AND g.empresa_id = c.empresa_id";

    private sealed record FilaDeAlta(
        Guid Id, Guid EmpresaId, Guid SucursalId, string Codigo, string Nombre, Guid? CategoriaId, string? Categoria, string Estado, string Revision, string? Motivo, decimal? Costo,
        DateTimeOffset CreadoEn, int Version);

    /// <summary>
    /// La bandeja de altas urgentes del portal (SPEC-SYN-003 §6 y §7.3; IT-687): las <c>por_revisar</c> cuya sucursal de alta está entre las dadas (el
    /// alcance de la sesión con <c>syn.revision.resolver</c>). Sin sucursales, vacía. Orden: alta y id. <paramref name="motivo"/> solo filtra.
    /// </summary>
    public async Task<Resultado<PaginaDeDatos<AltaUrgenteDto>>> ListarAsync(
        IReadOnlyCollection<SucursalDeRevision> sucursales, string? motivo, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sucursales);
        ArgumentNullException.ThrowIfNull(pagina);
        if (motivo is not (null or MotivoCodigoRepetido))
        {
            return Resultado.Fallo<PaginaDeDatos<AltaUrgenteDto>>(ErroresCatalogo.DatoInvalido("motivo", "Motivo no válido: codigo_repetido."));
        }

        if (sucursales.Count == 0)
        {
            return Resultado.Correcto(new PaginaDeDatos<AltaUrgenteDto>([], pagina.Pagina, pagina.Tamano, 0));
        }

        var (filtro, parametros) = Alcance(sucursales);
        filtro = "c.revision_estado = @porRevisar AND " + filtro;
        parametros.Add(("@porRevisar", PorRevisar));
        if (motivo is not null)
        {
            filtro += " AND " + Motivo + " = @motivo";
            parametros.Add(("@motivo", motivo));
        }

        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM cat_concepto c WHERE " + filtro, cancelacion, [.. parametros]);
        var filas = await sql.ListarAsync(
            "SELECT " + Columnas + " WHERE " + filtro + " ORDER BY c.creado_en, c.id LIMIT @t OFFSET @s", LeerAlta, cancelacion,
            [.. parametros, ("@t", pagina.Tamano), ("@s", pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<AltaUrgenteDto>(await CompletarAsync(filas, sucursales, cancelacion), pagina.Pagina, pagina.Tamano, total));
    }

    /// <summary>
    /// Una alta urgente (en cualquier estado de revisión) cuya sucursal de alta está entre las dadas; fuera de ellas, de otra organización o inexistente,
    /// nulo (IT-687). Quien llama decide 403 por la sucursal del resultado.
    /// </summary>
    public async Task<AltaUrgenteDto?> UnaAsync(IReadOnlyCollection<SucursalDeRevision> sucursales, Guid conceptoId, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sucursales);
        if (sucursales.Count == 0)
        {
            return null;
        }

        var (filtro, parametros) = Alcance(sucursales);
        var filas = await sql.ListarAsync(
            "SELECT " + Columnas + " WHERE c.id = @id AND c.revision_estado IS NOT NULL AND " + filtro, LeerAlta, cancelacion, [.. parametros, ("@id", conceptoId)]);
        return filas.Count == 0 ? null : (await CompletarAsync(filas, sucursales, cancelacion))[0];
    }

    private static FilaDeAlta LeerAlta(System.Data.Common.DbDataReader l) =>
        new(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetString(3), l.GetString(4), Lectura.GuidONulo(l, 5), Lectura.TextoONulo(l, 6), l.GetString(7), l.GetString(8),
            Lectura.TextoONulo(l, 9), Lectura.DecimalONulo(l, 10), ComandosSql.Fecha(l, 11), l.GetInt32(12));

    /// <summary>Cada par empresa y sucursal de alta, siempre con la empresa (BR-CORE-001).</summary>
    private static (string Filtro, List<(string, object?)> Parametros) Alcance(IReadOnlyCollection<SucursalDeRevision> sucursales)
    {
        var parametros = new List<(string, object?)>();
        var condiciones = new List<string>();
        foreach (var (empresaId, sucursalId) in sucursales.Select(s => (s.EmpresaId, s.SucursalId)).Distinct())
        {
            var i = condiciones.Count.ToString(CultureInfo.InvariantCulture);
            condiciones.Add($"(c.empresa_id = @e{i} AND c.alta_sucursal_id = @s{i})");
            parametros.Add(("@e" + i, empresaId));
            parametros.Add(("@s" + i, sucursalId));
        }

        return ("(" + string.Join(" OR ", condiciones) + ")", parametros);
    }

    /// <summary>
    /// Precio abierto, nota y choques de cada alta; el costo, solo donde la sucursal lo deja ver. Un número fijo de consultas por empresa de la página
    /// (IT-766): precios abiertos y choques por lote, con <c>empresa_id</c> siempre en el filtro (BR-CORE-001).
    /// </summary>
    private async Task<IReadOnlyList<AltaUrgenteDto>> CompletarAsync(IReadOnlyList<FilaDeAlta> filas, IReadOnlyCollection<SucursalDeRevision> sucursales, CancellationToken ct)
    {
        var precios = new Dictionary<(Guid Empresa, Guid Concepto), (PrecioDeAltaUrgenteDto Precio, string? Nota)>();
        var choques = new Dictionary<(Guid Empresa, Guid Concepto), List<ChoqueDeAltaUrgenteDto>>();
        foreach (var grupo in filas.GroupBy(f => f.EmpresaId))
        {
            var empresa = grupo.Key;
            var (ids, parametros) = ListaDeIds(grupo.Select(f => f.Id).ToList(), "c");
            var abiertos = await sql.ListarAsync(
                "SELECT concepto_id, id, lista_precio_id, importe, vigente_desde, motivo FROM cat_precio WHERE empresa_id = @e AND concepto_id IN (" + ids + ") AND abierto = 1 "
                + "ORDER BY concepto_id, vigente_desde, id",
                l => (Concepto: l.GetGuid(0), Precio: new PrecioDeAltaUrgenteDto(l.GetGuid(1), l.GetGuid(2), l.GetDecimal(3), ComandosSql.Fecha(l, 4)), Nota: Lectura.TextoONulo(l, 5)),
                ct, [("@e", empresa), .. parametros]);
            foreach (var a in abiertos)
            {
                _ = precios.TryAdd((empresa, a.Concepto), (a.Precio, a.Nota));
            }

            var conMotivo = grupo.Where(f => f.Motivo is not null).Select(f => f.Id).ToList();
            if (conMotivo.Count == 0)
            {
                continue;
            }

            var (idsMotivo, parametrosMotivo) = ListaDeIds(conMotivo, "m");
            var encontrados = await sql.ListarAsync(
                "SELECT a.id, o.id, o.codigo, o.nombre, 'codigo', o.codigo FROM cat_concepto a JOIN cat_concepto o ON o.empresa_id = a.empresa_id AND o.codigo = a.codigo AND o.id <> a.id "
                + "WHERE a.empresa_id = @e AND a.id IN (" + idsMotivo + ") "
                + "UNION ALL SELECT k.concepto_id, o.id, o.codigo, o.nombre, 'codigoBarras', k.valor FROM cat_codigo k "
                + "JOIN cat_codigo x ON x.empresa_id = k.empresa_id AND x.valor = k.valor AND x.concepto_id <> k.concepto_id "
                + "JOIN cat_concepto o ON o.id = x.concepto_id AND o.empresa_id = x.empresa_id WHERE k.empresa_id = @e AND k.concepto_id IN (" + idsMotivo + ") ORDER BY 1, 5, 6, 2",
                l => (Alta: l.GetGuid(0), Choque: new ChoqueDeAltaUrgenteDto(l.GetGuid(1), l.GetString(2), l.GetString(3), l.GetString(4), l.GetString(5))),
                ct, [("@e", empresa), .. parametrosMotivo]);
            foreach (var e in encontrados)
            {
                if (!choques.TryGetValue((empresa, e.Alta), out var lista))
                {
                    choques[(empresa, e.Alta)] = lista = [];
                }

                lista.Add(e.Choque);
            }
        }

        var resultado = new List<AltaUrgenteDto>(filas.Count);
        foreach (var f in filas)
        {
            var clave = (f.EmpresaId, f.Id);
            var hayPrecio = precios.TryGetValue(clave, out var abierto);
            IReadOnlyList<ChoqueDeAltaUrgenteDto> propios = choques.TryGetValue(clave, out var c) ? c : [];
            var veCosto = sucursales.Any(s => s.EmpresaId == f.EmpresaId && s.SucursalId == f.SucursalId && s.VeCosto);
            resultado.Add(new AltaUrgenteDto(
                f.Id, f.EmpresaId, f.SucursalId, f.Codigo, f.Nombre, f.CategoriaId, f.Categoria, f.Estado, f.Revision, f.Motivo, hayPrecio ? abierto.Precio : null,
                hayPrecio ? abierto.Nota : null, propios, f.CreadoEn, f.Version)
            {
                CostoReferencia = veCosto ? f.Costo : null,
            });
        }

        return resultado;
    }

    /// <summary>Los marcadores con nombre (<c>@c0…@cN</c>) de una lista <c>IN</c>; nunca valores concatenados.</summary>
    private static (string Marcadores, List<(string, object?)> Parametros) ListaDeIds(List<Guid> ids, string prefijo)
    {
        var parametros = new List<(string, object?)>(ids.Count);
        for (var i = 0; i < ids.Count; i++)
        {
            parametros.Add(("@" + prefijo + i.ToString(CultureInfo.InvariantCulture), ids[i]));
        }

        return (string.Join(", ", parametros.Select(p => p.Item1)), parametros);
    }

    private async Task<Fila?> BloquearAsync(Guid empresaId, Guid id, CancellationToken ct) =>
        await sql.PrimeroAsync(
            "SELECT codigo, nombre, categoria_id, estado, revision_estado, revision_motivo, costo_referencia FROM cat_concepto WHERE id = @i AND empresa_id = @e FOR UPDATE",
            l => new Fila(l.GetString(0), l.GetString(1), Lectura.GuidONulo(l, 2), l.GetString(3), Lectura.TextoONulo(l, 4), Lectura.TextoONulo(l, 5), Lectura.DecimalONulo(l, 6)),
            ct, ("@i", id), ("@e", empresaId));

    private async Task<Guid?> OtroConElCodigoAsync(Guid empresaId, Guid conceptoId, string codigo, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            "SELECT id FROM cat_concepto WHERE empresa_id = @e AND codigo = @c AND id <> @i ORDER BY id", l => l.GetGuid(0), ct, ("@e", empresaId), ("@c", codigo), ("@i", conceptoId));
        return filas.Count > 0 ? filas[0] : null;
    }

    /// <summary>Los códigos de barras o secundarios del concepto que también son de otro.</summary>
    private Task<IReadOnlyList<(Guid Id, string Valor, Guid Otro)>> CodigosRepetidosAsync(Guid empresaId, Guid conceptoId, CancellationToken ct) =>
        sql.ListarAsync(
            "SELECT c.id, c.valor, o.concepto_id FROM cat_codigo c JOIN cat_codigo o ON o.empresa_id = c.empresa_id AND o.valor = c.valor AND o.concepto_id <> c.concepto_id "
            + "WHERE c.empresa_id = @e AND c.concepto_id = @i ORDER BY c.valor",
            l => (Id: l.GetGuid(0), Valor: l.GetString(1), Otro: l.GetGuid(2)), ct, ("@e", empresaId), ("@i", conceptoId));

    /// <summary>Quien quedó solo con un código que estaba repetido ya no lleva la marca. Los códigos no se actualizan: se quitan e insertan (TablasDeCatalogo).</summary>
    private async Task LimpiarMarcasAsync(Guid empresaId, IEnumerable<string> internos, IReadOnlyList<string> codigos, CancellationToken ct)
    {
        foreach (var codigo in internos.Distinct())
        {
            if (await sql.ContarAsync("SELECT COUNT(*) FROM cat_concepto WHERE empresa_id = @e AND codigo = @c", ct, ("@e", empresaId), ("@c", codigo)) == 1)
            {
                _ = await sql.EjecutarAsync(
                    "UPDATE cat_concepto SET revision_motivo = NULL, version = version + 1 WHERE empresa_id = @e AND codigo = @c AND revision_motivo = 'codigo_repetido'",
                    ct, ("@e", empresaId), ("@c", codigo));
            }
        }

        foreach (var valor in codigos.Distinct())
        {
            var filas = await sql.ListarAsync(
                "SELECT id, concepto_id, valor, tipo, creado_en, revision_motivo FROM cat_codigo WHERE empresa_id = @e AND valor = @v FOR UPDATE",
                l => (Id: l.GetGuid(0), Concepto: l.GetGuid(1), Valor: l.GetString(2), Tipo: l.GetString(3), Creado: ComandosSql.Fecha(l, 4), Motivo: Lectura.TextoONulo(l, 5)),
                ct, ("@e", empresaId), ("@v", valor));
            if (filas is [{ Motivo: not null } solo])
            {
                _ = await sql.EjecutarAsync("DELETE FROM cat_codigo WHERE id = @id AND empresa_id = @e", ct, ("@id", solo.Id), ("@e", empresaId));
                _ = await sql.EjecutarAsync(
                    "INSERT INTO cat_codigo (id, empresa_id, concepto_id, valor, tipo, creado_en) VALUES (@id, @e, @c, @v, @t, @creado)",
                    ct, ("@id", solo.Id), ("@e", empresaId), ("@c", solo.Concepto), ("@v", solo.Valor), ("@t", solo.Tipo), ("@creado", solo.Creado));
            }
        }
    }

    /// <summary>
    /// Cierra el precio abierto de la lista y abre el nuevo desde ahora (un precio no se edita, BR-CAT-002). Devuelve el importe anterior. Bajo el costo se rechaza:
    /// exige autorización (DEC-116 punto 3, BR-CORE-004) y el portal todavía no la tiene.
    /// </summary>
    private async Task<Resultado<decimal?>> CambiarPrecioAsync(
        SesionDeRevision sesion, Guid conceptoId, Guid? listaId, decimal importe, decimal? costo, string? nota, DateTimeOffset ahora, CancellationToken ct)
    {
        var abiertos = await sql.ListarAsync(
            "SELECT id, lista_precio_id, importe, vigente_desde FROM cat_precio WHERE empresa_id = @e AND concepto_id = @c AND abierto = 1 FOR UPDATE",
            l => (Id: l.GetGuid(0), Lista: l.GetGuid(1), Importe: l.GetDecimal(2), Desde: ComandosSql.Fecha(l, 3)), ct, ("@e", sesion.EmpresaId), ("@c", conceptoId));
        var lista = listaId ?? (abiertos.Count == 1 ? abiertos[0].Lista : null);
        if (lista is null)
        {
            return Resultado.Fallo<decimal?>(ErroresCatalogo.DatoInvalido("precio.listaPrecioId", "Indique la lista de precios."));
        }

        var datosDeLista = await sql.ListarAsync(
            "SELECT activa, incluye_impuesto FROM cat_lista_precio WHERE id = @i AND empresa_id = @e FOR SHARE",
            l => (Activa: l.GetBoolean(0), IncluyeImpuesto: l.GetBoolean(1)), ct, ("@i", lista), ("@e", sesion.EmpresaId));
        if (datosDeLista.Count == 0 || !datosDeLista[0].Activa)
        {
            return Resultado.Fallo<decimal?>(ErroresCatalogo.ListaInactiva());
        }

        var abierto = abiertos.Where(a => a.Lista == lista).ToList();
        if (abierto.Count > 0 && abierto[0].Importe == importe)
        {
            return Resultado.Fallo<decimal?>(ErroresCatalogo.PrecioSinCambio());
        }

        if (abierto.Count > 0 && ahora <= abierto[0].Desde)
        {
            return Resultado.Fallo<decimal?>(ErroresCatalogo.PrecioVigenciaTraslape());
        }

        if (costo is { } c)
        {
            var tasas = await sql.ListarAsync(
                "SELECT " + PrecioNeto.SumaDeTasas + " FROM cat_concepto c WHERE c.id = @i AND c.empresa_id = @e", l => l.GetDecimal(0), ct, ("@i", conceptoId), ("@e", sesion.EmpresaId));
            if (PrecioNeto.De(importe, datosDeLista[0].IncluyeImpuesto, tasas[0]) < c)
            {
                return Resultado.Fallo<decimal?>(ErroresCatalogo.DatoInvalido("precio.importe", "Queda bajo el costo y requiere autorización (DEC-116 punto 3)."));
            }
        }

        if (abierto.Count > 0)
        {
            _ = await sql.EjecutarAsync(
                "UPDATE cat_precio SET vigente_hasta = @desde, actualizado_en = @desde, actualizado_por = @u, version = version + 1 WHERE id = @i AND empresa_id = @e",
                ct, ("@desde", ahora), ("@u", sesion.UsuarioId), ("@i", abierto[0].Id), ("@e", sesion.EmpresaId));
        }

        _ = await sql.EjecutarAsync(
            "INSERT INTO cat_precio (id, empresa_id, concepto_id, lista_precio_id, importe, vigente_desde, estado, motivo, creado_en, creado_por) "
            + "VALUES (@id, @e, @c, @l, @imp, @desde, 'activo', @m, @desde, @u)",
            ct, ("@id", identificadores.Nuevo()), ("@e", sesion.EmpresaId), ("@c", conceptoId), ("@l", lista), ("@imp", importe), ("@desde", ahora), ("@m", nota), ("@u", sesion.UsuarioId));
        return Resultado.Correcto<decimal?>(abierto.Count > 0 ? abierto[0].Importe : null);
    }

    private Task BitacoraAsync(
        SesionDeRevision sesion, Guid conceptoId, string accion, IReadOnlyDictionary<string, object?> antes, IReadOnlyDictionary<string, object?> despues, DateTimeOffset ahora, CancellationToken ct) =>
        EscritorDeBitacora.EscribirAsync(
            operacion, "cat_concepto", conceptoId, accion, EscritorDeBitacora.Serializar(antes), EscritorDeBitacora.Serializar(despues), sesion.UsuarioId, null, null, ct,
            sesion.EmpresaId, null, ahora);
}
