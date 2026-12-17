using System.Data.Common;
using System.Globalization;
using Plataforma.Catalogo.Contratos;
using Plataforma.Catalogo.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Catalogo.Aplicacion;

/// <summary>Política de precio de sucursal de una lista y, opcionalmente, de una categoría (SPEC-CAT-002 §4). Dato de la empresa.</summary>
public sealed record PoliticaDePrecioSucursalDto(
    Guid Id, Guid ListaPrecioId, Guid? CategoriaId, decimal VariacionMinPct, decimal VariacionMaxPct, bool Activa, DateTimeOffset VigenteDesde, int Version);

/// <summary>
/// Cuerpo del <c>PUT</c>: fija la política de (lista, categoría). Si no existe se crea (mínimo y máximo obligatorios); si existe se cambia en su lugar con
/// <c>version</c> (IT-596 D2). Un campo nulo no cambia.
/// </summary>
public sealed record PeticionDePoliticaDePrecioSucursal(
    Guid? ListaPrecioId, Guid? CategoriaId, decimal? VariacionMinPct, decimal? VariacionMaxPct, bool? Activa, DateTimeOffset? VigenteDesde, int? Version);

public sealed record PrecioDeSucursalDto(
    Guid Id,
    Guid SucursalId,
    Guid ConceptoId,
    Guid ListaPrecioId,
    decimal Importe,
    bool ImpuestoIncluido,
    DateTimeOffset VigenteDesde,
    DateTimeOffset? VigenteHasta,
    string Estado,
    string Motivo,
    PersonaDto CreadoPor,
    DateTimeOffset CreadoEn,
    bool Cancelado,
    ConceptoDePrecioDto Concepto);

public sealed record RangoDto(decimal Minimo, decimal Maximo);

/// <summary>Como la respuesta de <c>POST /cat/precios</c>, más el precio de la empresa y el rango con que se juzgó (SPEC-CAT-002 §5).</summary>
public sealed record ResultadoDePrecioDeSucursal(
    PrecioDeSucursalDto Precio, PrecioAnteriorDto? Anterior, IReadOnlyList<AdvertenciaDto> Advertencias, decimal PrecioEmpresa, RangoDto Rango);

/// <summary>Por qué un precio de sucursal no se aplicaría (SPEC-CAT-002 §6, DV2-12; IT-607).</summary>
public static class MotivosFueraDePolitica
{
    /// <summary>No hay política activa y vigente de la lista (ni de la categoría del concepto).</summary>
    public const string SinPolitica = "sinPolitica";

    /// <summary>No hay precio de la empresa vigente del que sacar el rango.</summary>
    public const string SinPrecioEmpresa = "sinPrecioEmpresa";

    /// <summary>El importe queda fuera del rango de la política sobre el precio de la empresa.</summary>
    public const string FueraDeRango = "fueraDeRango";
}

/// <summary>
/// Un precio de sucursal abierto o programado que, en <see cref="EvaluadoEn"/> (hoy, o su inicio si es futuro), no se aplicaría. <see cref="PrecioEmpresa"/> y
/// <see cref="Rango"/> son nulos cuando no hay de dónde sacarlos. Sin costo.
/// </summary>
public sealed record PrecioFueraDePoliticaDto(
    Guid Id,
    Guid ConceptoId,
    Guid ListaPrecioId,
    decimal Importe,
    DateTimeOffset VigenteDesde,
    DateTimeOffset? VigenteHasta,
    DateTimeOffset EvaluadoEn,
    decimal? PrecioEmpresa,
    RangoDto? Rango,
    string Motivo,
    ConceptoDePrecioDto Concepto);

/// <summary>Cuerpo del alta. No trae <c>sucursalId</c>: sale de la sesión (regla dura 4).</summary>
public sealed record PeticionDePrecioDeSucursal(Guid? ConceptoId, Guid? ListaPrecioId, decimal? Importe, DateTimeOffset? VigenteDesde, string? Motivo, Guid? AutorizacionId);

/// <summary>
/// Políticas de precio de sucursal (SPEC-CAT-002 §5). Las cambia quien tiene <c>cat.precio.administrar</c> con alcance de empresa: en la sucursal sin enlace
/// (<see cref="SesionActual"/>) o desde el portal central (<see cref="SesionDeOficina"/>, IT-702, enmienda E8). Las dos entradas comparten un solo núcleo:
/// la regla del rango, la versión y el orden de bloqueos son los mismos. Sin evento: la política viaja en la versión del catálogo.
/// </summary>
public sealed class AdministrarPoliticasDePrecioSucursal(
    IConexionOperacion operacion, ComandosSql sql, RegistroDeCambios registro, IReloj reloj, IGeneradorIdentificador identificadores)
{
    private const string Entidad = "cat_politica_precio_sucursal";

    private const string Seleccion =
        "SELECT id, lista_precio_id, categoria_id, variacion_min_pct, variacion_max_pct, activa, vigente_desde, version FROM cat_politica_precio_sucursal WHERE empresa_id = @e";

    /// <summary>Quién fija la política: la sesión de la sucursal o la de la oficina, nunca las dos. La empresa sale de ella, nunca de la petición.</summary>
    private sealed record Quien(SesionActual? DeSucursal, SesionDeOficina? DeOficina)
    {
        public Guid EmpresaId => DeSucursal?.EmpresaId ?? DeOficina!.EmpresaId;
    }

    private static PoliticaDePrecioSucursalDto Mapa(DbDataReader l) =>
        new(l.GetGuid(0), l.GetGuid(1), Lectura.GuidONulo(l, 2), l.GetDecimal(3), l.GetDecimal(4), l.GetBoolean(5), ComandosSql.Fecha(l, 6), l.GetInt32(7));

    public Task<PaginaDeDatos<PoliticaDePrecioSucursalDto>> ListarAsync(SesionActual sesion, Guid? listaId, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return ListarDeEmpresaAsync(sesion.EmpresaId, listaId, pagina, cancelacion);
    }

    /// <summary>Lo mismo desde el portal: la empresa la resolvió la ruta con el alcance de la sesión del portal.</summary>
    public Task<PaginaDeDatos<PoliticaDePrecioSucursalDto>> ListarAsync(SesionDeOficina sesion, Guid? listaId, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return ListarDeEmpresaAsync(sesion.EmpresaId, listaId, pagina, cancelacion);
    }

    public Task<Resultado<PoliticaDePrecioSucursalDto>> FijarAsync(SesionActual sesion, PeticionDePoliticaDePrecioSucursal datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return FijarEnEmpresaAsync(new Quien(sesion, null), datos, cancelacion);
    }

    /// <summary>Lo mismo desde el portal: origen sin terminal y bitácora con la empresa y sin sucursal (enmienda E8).</summary>
    public Task<Resultado<PoliticaDePrecioSucursalDto>> FijarAsync(SesionDeOficina sesion, PeticionDePoliticaDePrecioSucursal datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return FijarEnEmpresaAsync(new Quien(null, sesion), datos, cancelacion);
    }

    private async Task<PaginaDeDatos<PoliticaDePrecioSucursalDto>> ListarDeEmpresaAsync(Guid empresaId, Guid? listaId, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        const string Filtro = " AND (@l IS NULL OR lista_precio_id = @l)";
        var p = new (string, object?)[] { ("@e", empresaId), ("@l", listaId) };
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM cat_politica_precio_sucursal WHERE empresa_id = @e" + Filtro, cancelacion, p);
        var datos = await sql.ListarAsync(Seleccion + Filtro + " ORDER BY lista_precio_id, alcance, id LIMIT @t OFFSET @s", Mapa, cancelacion, [.. p, ("@t", pagina.Tamano), ("@s", pagina.Saltar)]);
        return new PaginaDeDatos<PoliticaDePrecioSucursalDto>(datos, pagina.Pagina, pagina.Tamano, total);
    }

    private (string, object?)[] OrigenDe(Quien quien) =>
        quien.DeSucursal is { } s ? Utiles.Origen(s, reloj.Ahora) : Utiles.Origen(quien.DeOficina!, reloj.Ahora);

    private Task BitacoraAsync(
        Quien quien, Guid id, string accion, IReadOnlyDictionary<string, object?>? antes, IReadOnlyDictionary<string, object?> despues, CancellationToken ct) =>
        quien.DeOficina is { } o
            ? EscritorDeBitacora.EscribirAsync(
                operacion, Entidad, id, accion, EscritorDeBitacora.Serializar(antes), EscritorDeBitacora.Serializar(despues), o.UsuarioId, null, null, ct, o.EmpresaId, null,
                Utiles.Truncar(reloj.Ahora))
            : registro.BitacoraAsync(Entidad, id, accion, antes, despues, ct);

    private Task<Resultado<PoliticaDePrecioSucursalDto>> FijarEnEmpresaAsync(Quien quien, PeticionDePoliticaDePrecioSucursal datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var empresaId = quien.EmpresaId;
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (datos.ListaPrecioId is not { } listaId)
                {
                    return Resultado.Fallo<PoliticaDePrecioSucursalDto>(ErroresCatalogo.DatoInvalido("listaPrecioId", "Es obligatoria."));
                }

                var ahora = Utiles.Truncar(reloj.Ahora);
                var desdePedido = datos.VigenteDesde is { } v ? Utiles.Truncar(v) : (DateTimeOffset?)null;
                if (desdePedido < ahora)
                {
                    return Resultado.Fallo<PoliticaDePrecioSucursalDto>(ErroresCatalogo.DatoInvalido("vigenteDesde", "No puede estar en el pasado."));
                }

                // Mismo orden que el alta de precio de sucursal: la lista compartida y después la política.
                if ((await sql.ListarAsync("SELECT id FROM cat_lista_precio WHERE id = @l AND empresa_id = @e FOR SHARE", l => l.GetGuid(0), ct, ("@l", listaId), ("@e", empresaId))).Count == 0)
                {
                    return Resultado.Fallo<PoliticaDePrecioSucursalDto>(ErroresCatalogo.DatoInvalido("listaPrecioId", "No existe."));
                }

                if (datos.CategoriaId is { } k
                    && await sql.ContarAsync("SELECT COUNT(*) FROM cat_categoria WHERE id = @k AND empresa_id = @e", ct, ("@k", k), ("@e", empresaId)) == 0)
                {
                    return Resultado.Fallo<PoliticaDePrecioSucursalDto>(ErroresCatalogo.DatoInvalido("categoriaId", "No existe."));
                }

                var actual = await sql.PrimeroAsync(
                    Seleccion + " AND lista_precio_id = @l AND " + (datos.CategoriaId is null ? "categoria_id IS NULL" : "categoria_id = @k") + " FOR UPDATE", Mapa, ct,
                    ("@e", empresaId), ("@l", listaId), ("@k", datos.CategoriaId));
                if (actual is not null && datos.Version is null)
                {
                    return Resultado.Fallo<PoliticaDePrecioSucursalDto>(ErroresCatalogo.DatoInvalido("version", "Es obligatoria para cambiar una política que ya existe."));
                }

                if (actual is not null && actual.Version != datos.Version)
                {
                    return Resultado.Fallo<PoliticaDePrecioSucursalDto>(ErroresCatalogo.VersionObsoleta("Política de precio de sucursal"));
                }

                // IT-603 D3: la política se edita en su lugar; mover a futuro una que ya rige la quitaría hasta esa fecha y los precios de sucursal dejarían de aplicar.
                if (actual is not null && actual.VigenteDesde <= ahora && desdePedido > ahora)
                {
                    return Resultado.Fallo<PoliticaDePrecioSucursalDto>(
                        ErroresCatalogo.DatoInvalido("vigenteDesde", "Una política que ya rige no se programa a futuro: cámbiela con efecto inmediato."));
                }

                var errores = new List<DetalleError>();
                var minimo = Porcentaje("variacionMinPct", datos.VariacionMinPct ?? actual?.VariacionMinPct, errores);
                var maximo = Porcentaje("variacionMaxPct", datos.VariacionMaxPct ?? actual?.VariacionMaxPct, errores);
                if (errores.Count == 0 && (minimo < -100m || minimo > maximo))
                {
                    errores.Add(new DetalleError("variacionMinPct", "No baja de -100 ni pasa de la variación máxima."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<PoliticaDePrecioSucursalDto>(ErroresCatalogo.DatosInvalidos(errores));
                }

                var nueva = new PoliticaDePrecioSucursalDto(
                    actual?.Id ?? identificadores.Nuevo(), listaId, datos.CategoriaId, minimo, maximo, datos.Activa ?? actual?.Activa ?? true, desdePedido ?? actual?.VigenteDesde ?? ahora,
                    (actual?.Version ?? 0) + 1);
                var origen = OrigenDe(quien);
                if (actual is null)
                {
                    try
                    {
                        _ = await sql.EjecutarAsync(
                            "INSERT INTO cat_politica_precio_sucursal (id, empresa_id, lista_precio_id, categoria_id, variacion_min_pct, variacion_max_pct, activa, vigente_desde, "
                            + $"{Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @l, @k, @min, @max, @a, @desde, {Utiles.ValoresDeCreacion})",
                            ct, origen.Con(("@id", nueva.Id), ("@e", empresaId), ("@l", listaId), ("@k", datos.CategoriaId), ("@min", minimo), ("@max", maximo), ("@a", nueva.Activa), ("@desde", nueva.VigenteDesde)));
                    }
                    catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                    {
                        // Otra petición la creó entre la lectura y la escritura.
                        return Resultado.Fallo<PoliticaDePrecioSucursalDto>(ErroresCatalogo.VersionObsoleta("Política de precio de sucursal"));
                    }

                    await BitacoraAsync(quien, nueva.Id, "alta", null, Foto(nueva), ct);
                    return Resultado.Correcto(nueva);
                }

                _ = await sql.EjecutarAsync(
                    $"UPDATE cat_politica_precio_sucursal SET variacion_min_pct = @min, variacion_max_pct = @max, activa = @a, vigente_desde = @desde, {Utiles.AsignacionDeCambio} WHERE id = @i AND empresa_id = @e",
                    ct, origen.Con(("@min", minimo), ("@max", maximo), ("@a", nueva.Activa), ("@desde", nueva.VigenteDesde), ("@i", actual.Id), ("@e", empresaId)));
                var (antes, despues) = RegistroDeCambios.Diferencia(Foto(actual), Foto(nueva));
                await BitacoraAsync(quien, actual.Id, "cambio", antes, despues, ct);
                return Resultado.Correcto(nueva);
            },
            cancelacion);
    }

    private static decimal Porcentaje(string campo, decimal? valor, List<DetalleError> errores)
    {
        if (valor is not { } v)
        {
            errores.Add(new DetalleError(campo, "Es obligatorio."));
            return 0m;
        }

        if (Math.Round(v, 4) != v || v > 999.9999m || v < -999.9999m)
        {
            errores.Add(new DetalleError(campo, "Admite cuatro decimales como máximo y cabe en ±999.9999."));
        }

        return v;
    }

    private static Dictionary<string, object?> Foto(PoliticaDePrecioSucursalDto p) => new()
    {
        ["listaPrecioId"] = p.ListaPrecioId,
        ["categoriaId"] = p.CategoriaId,
        ["variacionMinPct"] = p.VariacionMinPct,
        ["variacionMaxPct"] = p.VariacionMaxPct,
        ["activa"] = p.Activa,
        ["vigenteDesde"] = p.VigenteDesde,
    };
}

/// <summary>
/// Precio de sucursal (SPEC-CAT-002 §5 a §9; IT-596). Dato de la sucursal de la sesión, dentro del rango de la política de la empresa. Los registros no se editan:
/// un cambio cierra la vigencia del abierto y crea otro; uno programado se cancela. <c>IPrecios</c> los usa al resolver el precio de una línea (IT-603).
/// Bloqueos: lista (<c>FOR SHARE</c>), política (<c>FOR SHARE</c>) y precio de sucursal (<c>FOR UPDATE</c>).
/// </summary>
public sealed class AdministrarPreciosDeSucursal(
    IConexionOperacion operacion,
    ComandosSql sql,
    RegistroDeCambios registro,
    IReloj reloj,
    IGeneradorIdentificador identificadores,
    PermisosDelActor permisos,
    IAutorizaciones autorizaciones,
    IUsuarios usuarios)
{
    private const string Columnas =
        "p.id, p.sucursal_id, p.concepto_id, p.lista_precio_id, p.importe, l.incluye_impuesto, p.vigente_desde, p.vigente_hasta, p.estado, p.motivo, p.creado_por, p.creado_en, c.codigo, c.nombre";

    private const string Origen =
        " FROM cat_precio_sucursal p JOIN cat_lista_precio l ON l.id = p.lista_precio_id AND l.empresa_id = p.empresa_id JOIN cat_concepto c ON c.id = p.concepto_id AND c.empresa_id = p.empresa_id";

    private sealed record Fila(
        Guid Id, Guid SucursalId, Guid ConceptoId, Guid ListaId, decimal Importe, bool IncluyeImpuesto, DateTimeOffset Desde, DateTimeOffset? Hasta, string Estado, string Motivo,
        Guid? CreadoPor, DateTimeOffset CreadoEn, string Codigo, string Nombre);

    private static Fila Leer(DbDataReader l) => new(
        l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetGuid(3), l.GetDecimal(4), l.GetBoolean(5), ComandosSql.Fecha(l, 6), ComandosSql.FechaONula(l, 7), l.GetString(8), l.GetString(9),
        Lectura.GuidONulo(l, 10), ComandosSql.Fecha(l, 11), l.GetString(12), l.GetString(13));

    private async Task<IReadOnlyList<PrecioDeSucursalDto>> ADtoAsync(IReadOnlyList<Fila> filas, CancellationToken ct)
    {
        var nombres = await usuarios.ObtenerAsync(filas.Where(f => f.CreadoPor is not null).Select(f => f.CreadoPor!.Value), ct);
        return [.. filas.Select(f => new PrecioDeSucursalDto(
            f.Id, f.SucursalId, f.ConceptoId, f.ListaId, f.Importe, f.IncluyeImpuesto, f.Desde, f.Hasta, f.Estado, f.Motivo,
            f.CreadoPor is { } u && nombres.TryGetValue(u, out var n) ? new PersonaDto(n.Id, n.Nombre) : new PersonaDto(Guid.Empty, "Sistema"), f.CreadoEn, f.Estado == "cancelado",
            new ConceptoDePrecioDto(f.Codigo, f.Nombre)))];
    }

    private static T? Primero<T>(IReadOnlyList<T> filas) => filas.Count > 0 ? filas[0] : default;

    private async Task<PrecioDeSucursalDto> UnoAsync(SesionActual sesion, Guid id, CancellationToken ct) =>
        (await ADtoAsync(await sql.ListarAsync("SELECT " + Columnas + Origen + " WHERE p.id = @i AND p.empresa_id = @e AND p.sucursal_id = @s", Leer, ct, ("@i", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)), ct))[0];

    // ---------- consulta ----------

    public async Task<Resultado<PaginaDeDatos<PrecioDeSucursalDto>>> ListarAsync(
        SesionActual sesion, Guid? conceptoId, Guid? listaId, DateTimeOffset? vigenteEn, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (conceptoId is null && listaId is null)
        {
            return Resultado.Fallo<PaginaDeDatos<PrecioDeSucursalDto>>(ErroresCatalogo.DatoInvalido("conceptoId", "Indique conceptoId o listaPrecioId."));
        }

        var filtro = Origen + " WHERE p.empresa_id = @e AND p.sucursal_id = @su AND (@c IS NULL OR p.concepto_id = @c) AND (@l IS NULL OR p.lista_precio_id = @l)"
            + (vigenteEn is null ? string.Empty : " AND p.estado = 'activo' AND p.vigente_desde <= @f AND (p.vigente_hasta IS NULL OR @f < p.vigente_hasta)");
        var p = new (string, object?)[] { ("@e", sesion.EmpresaId), ("@su", sesion.SucursalId), ("@c", conceptoId), ("@l", listaId), ("@f", vigenteEn is { } f ? Utiles.Truncar(f) : null) };
        var total = (int)await sql.ContarAsync("SELECT COUNT(*)" + filtro, cancelacion, p);
        var filas = await sql.ListarAsync("SELECT " + Columnas + filtro + " ORDER BY p.vigente_desde DESC, p.id DESC LIMIT @t OFFSET @s", Leer, cancelacion, [.. p, ("@t", pagina.Tamano), ("@s", pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<PrecioDeSucursalDto>(await ADtoAsync(filas, cancelacion), pagina.Pagina, pagina.Tamano, total));
    }

    // ---------- fuera de política ----------

    /// <summary>
    /// Los precios abiertos o programados de la sucursal de la sesión que hoy (o en su inicio, si es futuro) no se aplicarían (SPEC-CAT-002 §5 y §6, AC-V2-06;
    /// IT-607), juzgados con <see cref="ReglasDePrecioDeSucursal"/> igual que al resolver. Cuatro consultas, cualquiera que sea el número de precios: los precios con
    /// la categoría de su concepto, las políticas de la empresa y los precios de la empresa de esas llaves vigentes desde hoy. Orden: código del concepto, inicio, id.
    /// </summary>
    public Task<PaginaDeDatos<PrecioFueraDePoliticaDto>> FueraDePoliticaAsync(SesionActual sesion, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return FueraDePoliticaAsync(sql, sesion.EmpresaId, sesion.SucursalId, reloj.Ahora, pagina, cancelacion);
    }

    /// <summary>
    /// La regla única de «fuera de política» (IT-703): la usan la ruta de la sucursal (empresa y sucursal de la sesión) y la del portal (la sucursal ya cruzada
    /// con el alcance de la sesión del portal). Solo lee; toda consulta filtra por <paramref name="empresaId"/> y, los precios, por <paramref name="sucursalId"/>.
    /// </summary>
    internal static async Task<PaginaDeDatos<PrecioFueraDePoliticaDto>> FueraDePoliticaAsync(
        ComandosSql sql, Guid empresaId, Guid sucursalId, DateTimeOffset ahora, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(pagina);
        ahora = Utiles.Truncar(ahora);
        var p = new (string, object?)[] { ("@e", empresaId), ("@s", sucursalId), ("@ahora", ahora) };
        const string Vigentes = "ps.empresa_id = @e AND ps.sucursal_id = @s AND ps.estado = 'activo' AND (ps.vigente_hasta IS NULL OR ps.vigente_hasta > @ahora)";

        var precios = await sql.ListarAsync(
            "SELECT ps.id, ps.concepto_id, ps.lista_precio_id, ps.importe, ps.vigente_desde, ps.vigente_hasta, c.categoria_id, c.codigo, c.nombre FROM cat_precio_sucursal ps "
            + "JOIN cat_concepto c ON c.id = ps.concepto_id AND c.empresa_id = ps.empresa_id WHERE " + Vigentes + " ORDER BY c.codigo, ps.vigente_desde, ps.id",
            l => (Id: l.GetGuid(0), Concepto: l.GetGuid(1), Lista: l.GetGuid(2), Importe: l.GetDecimal(3), Desde: ComandosSql.Fecha(l, 4), Hasta: ComandosSql.FechaONula(l, 5),
                Categoria: Lectura.GuidONulo(l, 6), Codigo: l.GetString(7), Nombre: l.GetString(8)),
            cancelacion, p);
        var politicas = (await sql.ListarAsync(
            "SELECT id, lista_precio_id, categoria_id, variacion_min_pct, variacion_max_pct, activa, vigente_desde FROM cat_politica_precio_sucursal WHERE empresa_id = @e ORDER BY id",
            l => (Lista: l.GetGuid(1), Politica: new PoliticaDePrecioSucursal(l.GetGuid(0), Lectura.GuidONulo(l, 2), l.GetDecimal(3), l.GetDecimal(4), l.GetBoolean(5), ComandosSql.Fecha(l, 6))),
            cancelacion, p)).ToLookup(x => x.Lista, x => x.Politica);

        // Los precios de la empresa de las mismas llaves que siguen vigentes hoy o después: el de la fecha evaluada (hoy o un inicio futuro) está entre ellos.
        var deEmpresa = (await sql.ListarAsync(
            "SELECT pr.concepto_id, pr.lista_precio_id, pr.importe, pr.vigente_desde, pr.vigente_hasta FROM cat_precio pr WHERE pr.empresa_id = @e AND pr.estado = 'activo' "
            + "AND (pr.vigente_hasta IS NULL OR pr.vigente_hasta > @ahora) AND EXISTS (SELECT 1 FROM cat_precio_sucursal ps WHERE " + Vigentes
            + " AND ps.concepto_id = pr.concepto_id AND ps.lista_precio_id = pr.lista_precio_id)",
            l => (Concepto: l.GetGuid(0), Lista: l.GetGuid(1), Importe: l.GetDecimal(2), Desde: ComandosSql.Fecha(l, 3), Hasta: ComandosSql.FechaONula(l, 4)),
            cancelacion, p)).ToLookup(x => (x.Concepto, x.Lista));

        var fuera = new List<PrecioFueraDePoliticaDto>();
        foreach (var x in precios)
        {
            var fecha = x.Desde > ahora ? x.Desde : ahora;
            var empresa = deEmpresa[(x.Concepto, x.Lista)].Where(e => e.Desde <= fecha && (e.Hasta is null || fecha < e.Hasta)).OrderByDescending(e => e.Desde).Select(e => (decimal?)e.Importe).FirstOrDefault();
            var politica = ReglasDePrecioDeSucursal.Aplicable(politicas[x.Lista], x.Categoria, fecha);
            var rango = politica is not null && empresa is { } pe ? ReglasDePrecioDeSucursal.Rango(pe, politica) : null;
            var motivo = politica is null ? MotivosFueraDePolitica.SinPolitica
                : rango is null ? MotivosFueraDePolitica.SinPrecioEmpresa
                : ReglasDePrecioDeSucursal.Dentro(x.Importe, rango) ? null
                : MotivosFueraDePolitica.FueraDeRango;
            if (motivo is not null)
            {
                fuera.Add(new PrecioFueraDePoliticaDto(
                    x.Id, x.Concepto, x.Lista, x.Importe, x.Desde, x.Hasta, fecha, empresa, rango is null ? null : new RangoDto(rango.Minimo, rango.Maximo), motivo,
                    new ConceptoDePrecioDto(x.Codigo, x.Nombre)));
            }
        }

        return new PaginaDeDatos<PrecioFueraDePoliticaDto>([.. fuera.Skip(pagina.Saltar).Take(pagina.Tamano)], pagina.Pagina, pagina.Tamano, fuera.Count);
    }

    // ---------- alta ----------

    public Task<Resultado<ResultadoDePrecioDeSucursal>> DefinirAsync(SesionActual sesion, PeticionDePrecioDeSucursal datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                if (datos.ConceptoId is null)
                {
                    errores.Add(new DetalleError("conceptoId", "Es obligatorio."));
                }

                if (datos.ListaPrecioId is null)
                {
                    errores.Add(new DetalleError("listaPrecioId", "Es obligatoria."));
                }

                var importe = Validacion.Importe("importe", datos.Importe, errores);
                var motivo = Validacion.Texto("motivo", datos.Motivo, 500, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ResultadoDePrecioDeSucursal>(ErroresCatalogo.DatosInvalidos(errores));
                }

                if (importe < 0m)
                {
                    return Resultado.Fallo<ResultadoDePrecioDeSucursal>(ErroresCatalogo.PrecioNegativo());
                }

                var ahora = Utiles.Truncar(reloj.Ahora);
                var desde = datos.VigenteDesde is { } v ? Utiles.Truncar(v) : ahora;
                if (desde < ahora)
                {
                    return Resultado.Fallo<ResultadoDePrecioDeSucursal>(ErroresCatalogo.PrecioVigenciaPasado());
                }

                var empresa = sesion.EmpresaId;
                var sucursal = sesion.SucursalId;
                var conceptoId = datos.ConceptoId!.Value;
                var listaId = datos.ListaPrecioId!.Value;

                // 1. La lista, compartida hasta confirmar.
                var lista = Primero(await sql.ListarAsync(
                    "SELECT activa, incluye_impuesto, nombre FROM cat_lista_precio WHERE id = @i AND empresa_id = @e FOR SHARE",
                    l => (Activa: l.GetBoolean(0), IncluyeImpuesto: l.GetBoolean(1), Nombre: l.GetString(2)), ct, ("@i", listaId), ("@e", empresa)));
                if (lista == default)
                {
                    return Resultado.Fallo<ResultadoDePrecioDeSucursal>(ErroresCatalogo.NoExiste("Lista de precios"));
                }

                if (!lista.Activa)
                {
                    return Resultado.Fallo<ResultadoDePrecioDeSucursal>(ErroresCatalogo.ListaInactiva());
                }

                var concepto = Primero(await sql.ListarAsync(
                    "SELECT c.estado, c.costo_referencia, c.categoria_id, c.codigo, c.nombre, " + PrecioNeto.SumaDeTasas + " FROM cat_concepto c WHERE c.id = @i AND c.empresa_id = @e",
                    l => (Estado: l.GetString(0), Costo: Lectura.DecimalONulo(l, 1), CategoriaId: Lectura.GuidONulo(l, 2), Codigo: l.GetString(3), Nombre: l.GetString(4), Tasas: l.GetDecimal(5)),
                    ct, ("@i", conceptoId), ("@e", empresa)));
                if (concepto == default || concepto.Estado == "inactivo")
                {
                    return Resultado.Fallo<ResultadoDePrecioDeSucursal>(ErroresCatalogo.PrecioConceptoNoValido());
                }

                // 2. La política, compartida: la de la categoría del concepto gana sobre la de la lista.
                var politicas = await sql.ListarAsync(
                    "SELECT id, categoria_id, variacion_min_pct, variacion_max_pct, activa, vigente_desde FROM cat_politica_precio_sucursal "
                    + "WHERE empresa_id = @e AND lista_precio_id = @l AND (categoria_id IS NULL OR categoria_id = @k) ORDER BY id FOR SHARE",
                    l => new PoliticaDePrecioSucursal(l.GetGuid(0), Lectura.GuidONulo(l, 1), l.GetDecimal(2), l.GetDecimal(3), l.GetBoolean(4), ComandosSql.Fecha(l, 5)),
                    ct, ("@e", empresa), ("@l", listaId), ("@k", concepto.CategoriaId));
                if (ReglasDePrecioDeSucursal.Aplicable(politicas, concepto.CategoriaId, desde) is not { } politica)
                {
                    return Resultado.Fallo<ResultadoDePrecioDeSucursal>(ErroresCatalogo.PrecioSucursalSinPolitica());
                }

                var precioEmpresa = Primero(await sql.ListarAsync(
                    "SELECT importe FROM cat_precio WHERE empresa_id = @e AND concepto_id = @c AND lista_precio_id = @l AND estado = 'activo' AND vigente_desde <= @f "
                    + "AND (vigente_hasta IS NULL OR @f < vigente_hasta) ORDER BY vigente_desde DESC LIMIT 1",
                    l => (decimal?)l.GetDecimal(0), ct, ("@e", empresa), ("@c", conceptoId), ("@l", listaId), ("@f", desde)));
                if (precioEmpresa is not { } base_)
                {
                    return Resultado.Fallo<ResultadoDePrecioDeSucursal>(ErroresCatalogo.PrecioSucursalSinPolitica("No hay precio de la empresa vigente en esa fecha del que sacar el rango."));
                }

                var rango = ReglasDePrecioDeSucursal.Rango(base_, politica);
                if (!ReglasDePrecioDeSucursal.Dentro(importe, rango))
                {
                    return Resultado.Fallo<ResultadoDePrecioDeSucursal>(ErroresCatalogo.PrecioSucursalFueraDePolitica(rango));
                }

                // 3. El precio de sucursal abierto, bloqueado. Si cambió mientras se esperaba el bloqueo, otro gerente ganó: 409.
                const string DelAbierto = " FROM cat_precio_sucursal WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c AND lista_precio_id = @l AND abierto = 1";
                var visto = Primero(await sql.ListarAsync("SELECT id" + DelAbierto, l => (Guid?)l.GetGuid(0), ct, ("@e", empresa), ("@s", sucursal), ("@c", conceptoId), ("@l", listaId)));
                var abierto = Primero(await sql.ListarAsync(
                    "SELECT id, importe, vigente_desde" + DelAbierto + " FOR UPDATE",
                    l => (Id: l.GetGuid(0), Importe: l.GetDecimal(1), Desde: ComandosSql.Fecha(l, 2)), ct, ("@e", empresa), ("@s", sucursal), ("@c", conceptoId), ("@l", listaId)));
                var hayAbierto = abierto != default;
                if ((hayAbierto ? abierto.Id : (Guid?)null) != visto || (hayAbierto && desde == abierto.Desde))
                {
                    return Resultado.Fallo<ResultadoDePrecioDeSucursal>(ErroresCatalogo.VersionObsoleta("Precio de sucursal"));
                }

                if (hayAbierto && desde < abierto.Desde)
                {
                    return Resultado.Fallo<ResultadoDePrecioDeSucursal>(ErroresCatalogo.PrecioVigenciaTraslape());
                }

                if (hayAbierto && abierto.Importe == importe)
                {
                    return Resultado.Fallo<ResultadoDePrecioDeSucursal>(ErroresCatalogo.PrecioSinCambio());
                }

                // Bajo el costo de referencia (sin impuesto): 428, como el precio de la empresa (DEC-116 punto 3). El cuerpo del 428 no lleva el costo.
                var verCosto = await permisos.TieneAsync(PermisosDeCatalogo.CostoConsultar, ct);
                var advertencias = new List<AdvertenciaDto>();
                Guid? autorizacionUsada = null;
                var neto = PrecioNeto.De(importe, lista.IncluyeImpuesto, concepto.Tasas);
                if (concepto.Costo is { } costo && neto < costo)
                {
                    var documento = Documentos.IdentificadorDe($"cat_precio_sucursal|{sucursal}|{conceptoId}|{listaId}|{importe.ToString("0.####", CultureInfo.InvariantCulture)}");
                    var autorizada = await autorizaciones.ExigirAsync(
                        new PeticionDeAutorizacion(
                            PermisosDeCatalogo.PrecioAutorizar, "cat_precio_sucursal", documento, importe, UnidadDeValor.Importe, 0m, true, datos.AutorizacionId, motivo,
                            "Precio de sucursal bajo el costo",
                            [
                                new DetalleDeAutorizacion("Producto", $"{concepto.Codigo} · {concepto.Nombre}"),
                                new DetalleDeAutorizacion("Lista de precios", lista.Nombre),
                                new DetalleDeAutorizacion("Precio pedido", "$" + importe.ToString("0.00", CultureInfo.InvariantCulture)),
                            ]), ct);
                    if (!autorizada.EsCorrecto)
                    {
                        return Resultado.Fallo<ResultadoDePrecioDeSucursal>(autorizada.Error!);
                    }

                    autorizacionUsada = autorizada.Valor;
                    if (verCosto)
                    {
                        advertencias.Add(new AdvertenciaDto("cat.precio.bajo_el_costo", "El importe es menor que el costo de referencia."));
                    }
                }

                var id = identificadores.Nuevo();
                var origen = Utiles.Origen(sesion, reloj.Ahora);
                try
                {
                    if (hayAbierto)
                    {
                        _ = await sql.EjecutarAsync(
                            $"UPDATE cat_precio_sucursal SET vigente_hasta = @desde, {Utiles.AsignacionDeCambio} WHERE id = @i AND empresa_id = @e AND sucursal_id = @s",
                            ct, origen.Con(("@desde", desde), ("@i", abierto.Id), ("@e", empresa), ("@s", sucursal)));
                    }

                    _ = await sql.EjecutarAsync(
                        "INSERT INTO cat_precio_sucursal (id, empresa_id, sucursal_id, concepto_id, lista_precio_id, importe, vigente_desde, estado, motivo, autorizacion_id, "
                        + $"{Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @c, @l, @imp, @desde, 'activo', @m, @aut, {Utiles.ValoresDeCreacion})",
                        ct, origen.Con(("@id", id), ("@e", empresa), ("@s", sucursal), ("@c", conceptoId), ("@l", listaId), ("@imp", importe), ("@desde", desde), ("@m", motivo), ("@aut", autorizacionUsada)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    // Otro gerente tomó el mismo abierto entre la lectura y la escritura.
                    return Resultado.Fallo<ResultadoDePrecioDeSucursal>(ErroresCatalogo.VersionObsoleta("Precio de sucursal"));
                }

                decimal? anterior = hayAbierto ? abierto.Importe : null;
                await registro.BitacoraAsync(
                    "cat_precio_sucursal", id, "alta",
                    anterior is null ? null : new Dictionary<string, object?> { ["importe"] = anterior, ["precioSucursalId"] = abierto.Id },
                    new Dictionary<string, object?>
                    {
                        ["importe"] = importe,
                        ["sucursalId"] = sucursal,
                        ["conceptoId"] = conceptoId,
                        ["listaPrecioId"] = listaId,
                        ["vigenteDesde"] = desde,
                        ["motivo"] = motivo,
                    },
                    ct, autorizacionUsada);
                await registro.EventoAsync(sesion, EventosDeCatalogo.PrecioSucursalCambiado, await RegistroCompletoAsync(sesion, id, anterior, ct), ct);
                return Resultado.Correcto(new ResultadoDePrecioDeSucursal(
                    await UnoAsync(sesion, id, ct), hayAbierto ? new PrecioAnteriorDto(abierto.Id, abierto.Importe, desde) : null, advertencias, base_, new RangoDto(rango.Minimo, rango.Maximo)));
            },
            cancelacion);
    }

    // ---------- cancelar ----------

    /// <summary>Solo un precio programado que aún no entra en vigor (como DEC-116 punto 4); el anterior recupera su cierre. Bloquea solo el precio de sucursal.</summary>
    public Task<Resultado<PrecioDeSucursalDto>> CancelarAsync(SesionActual sesion, Guid id, CancelacionDePrecio datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var fila = await sql.PrimeroAsync(
                    "SELECT " + Columnas + Origen + " WHERE p.id = @i AND p.empresa_id = @e AND p.sucursal_id = @s FOR UPDATE OF p", Leer, ct, ("@i", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                if (fila is null)
                {
                    return Resultado.Fallo<PrecioDeSucursalDto>(ErroresCatalogo.NoExiste("Precio de sucursal"));
                }

                var ahora = Utiles.Truncar(reloj.Ahora);
                if (fila.Estado != "activo" || fila.Desde <= ahora)
                {
                    return Resultado.Fallo<PrecioDeSucursalDto>(ErroresCatalogo.PrecioNoCancelable());
                }

                var origen = Utiles.Origen(sesion, reloj.Ahora);
                var motivo = string.IsNullOrWhiteSpace(datos.Motivo) ? null : datos.Motivo.Trim();
                _ = await sql.EjecutarAsync(
                    $"UPDATE cat_precio_sucursal SET estado = 'cancelado', cancelado_en = @ahora, cancelado_por = @u, motivo_cancelacion = @m, {Utiles.AsignacionDeCambio} WHERE id = @i AND empresa_id = @e AND sucursal_id = @s",
                    ct, origen.Con(("@m", motivo), ("@i", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
                _ = await sql.EjecutarAsync(
                    $"UPDATE cat_precio_sucursal SET vigente_hasta = @hasta, {Utiles.AsignacionDeCambio} WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c AND lista_precio_id = @l "
                    + "AND estado = 'activo' AND vigente_hasta = @desde AND id <> @i",
                    ct, origen.Con(("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@hasta", fila.Hasta), ("@c", fila.ConceptoId), ("@l", fila.ListaId), ("@desde", fila.Desde), ("@i", id)));
                await registro.BitacoraAsync(
                    "cat_precio_sucursal", id, "cancelacion",
                    new Dictionary<string, object?> { ["estado"] = "activo", ["importe"] = fila.Importe, ["vigenteDesde"] = fila.Desde },
                    new Dictionary<string, object?> { ["estado"] = "cancelado", ["motivo"] = motivo }, ct);
                await registro.EventoAsync(sesion, EventosDeCatalogo.PrecioSucursalCambiado, await RegistroCompletoAsync(sesion, id, null, ct), ct);
                return Resultado.Correcto(await UnoAsync(sesion, id, ct));
            },
            cancelacion);
    }

    /// <summary>El cuerpo de <c>cat.precio_sucursal.cambiado</c>: la fila entera como quedó. Sin costo.</summary>
    private async Task<object> RegistroCompletoAsync(SesionActual sesion, Guid id, decimal? importeAnterior, CancellationToken ct) =>
        (await sql.ListarAsync(
            "SELECT concepto_id, lista_precio_id, importe, vigente_desde, vigente_hasta, estado, motivo, autorizacion_id, version, creado_en, cancelado_en, cancelado_por, motivo_cancelacion "
            + "FROM cat_precio_sucursal WHERE id = @i AND empresa_id = @e AND sucursal_id = @s",
            object (l) => new
            {
                Id = id,
                PrecioSucursalId = id,
                sesion.EmpresaId,
                sesion.SucursalId,
                ConceptoId = l.GetGuid(0),
                ListaPrecioId = l.GetGuid(1),
                Importe = l.GetDecimal(2),
                ImporteAnterior = importeAnterior,
                VigenteDesde = ComandosSql.Fecha(l, 3),
                VigenteHasta = ComandosSql.FechaONula(l, 4),
                Estado = l.GetString(5),
                Motivo = l.GetString(6),
                AutorizacionId = Lectura.GuidONulo(l, 7),
                Version = l.GetInt32(8),
                CreadoEn = ComandosSql.Fecha(l, 9),
                CanceladoEn = ComandosSql.FechaONula(l, 10),
                CanceladoPor = Lectura.GuidONulo(l, 11),
                MotivoCancelacion = Lectura.TextoONulo(l, 12),
            },
            ct, ("@i", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)))[0];
}
