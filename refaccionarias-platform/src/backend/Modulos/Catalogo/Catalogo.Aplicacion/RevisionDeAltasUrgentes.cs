using System.Globalization;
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

                // Solo a uno activo: no tiene sustituto propio, así que no puede formar un ciclo.
                if (filas[sustitutoId] is not { Estado: "activo" })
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
