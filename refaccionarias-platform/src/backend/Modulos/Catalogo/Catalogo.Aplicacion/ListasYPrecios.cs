using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using Plataforma.Catalogo.Contratos;
using Plataforma.Catalogo.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Catalogo.Aplicacion;

/// <summary>Una lista de precios (SPEC-CAT-001 §5.1). <c>IncluyeImpuesto</c>: cada lista dice si su precio incluye impuesto (DEC-116 punto 1).</summary>
public sealed record ListaDto(Guid Id, string Clave, string Nombre, string? Descripcion, Guid MonedaId, bool ImpuestoIncluido, bool Activa, int Version);

public sealed record PeticionDeLista(string? Clave, string? Nombre, string? Descripcion, Guid? MonedaId, bool? ImpuestoIncluido, bool? Activa, int? Version);

public sealed record PrecioDto(
    Guid Id,
    Guid ConceptoId,
    Guid ListaPrecioId,
    decimal Importe,
    bool ImpuestoIncluido,
    DateTimeOffset VigenteDesde,
    DateTimeOffset? VigenteHasta,
    string Estado,
    string? Motivo,
    PersonaDto CreadoPor,
    DateTimeOffset CreadoEn,
    bool Cancelado = false,
    ConceptoDePrecioDto? Concepto = null);

/// <summary>El concepto de un precio, para que la pantalla no pida cada uno por separado (IT-028).</summary>
public sealed record ConceptoDePrecioDto(string Codigo, string Nombre);

public sealed record PrecioAnteriorDto(Guid Id, decimal Importe, DateTimeOffset? VigenteHasta);

public sealed record AdvertenciaDto(string Codigo, string Mensaje);

public sealed record ResultadoDePrecio(PrecioDto Precio, PrecioAnteriorDto? Anterior, IReadOnlyList<AdvertenciaDto> Advertencias);

public sealed record PeticionDePrecio(Guid? ConceptoId, Guid? ListaPrecioId, decimal? Importe, DateTimeOffset? VigenteDesde, string? Motivo, Guid? AutorizacionId);

public sealed record CancelacionDePrecio(string? Motivo);

public sealed record AlcanceDeCambio(Guid? CategoriaId, Guid? MarcaId, IReadOnlyList<Guid>? ConceptoIds, string? Tipo);

public sealed record AjusteDePrecio(string? Tipo, decimal? Valor, string? Redondeo);

/// <summary>
/// Cuerpo del cambio masivo. <c>Simular</c> calcula sin escribir y devuelve la huella de lo que haría; aplicar exige esa huella
/// (<c>Huella</c>): la simulación previa es obligatoria (DEC-116 punto 6).
/// </summary>
public sealed record PeticionDeCambioMasivo(
    Guid? ListaPrecioId,
    AlcanceDeCambio? Alcance,
    AjusteDePrecio? Ajuste,
    DateTimeOffset? VigenteDesde,
    string? Motivo,
    bool? Simular,
    string? Huella,
    Guid? AutorizacionId);

public sealed record OmitidoDelCambio(Guid ConceptoId, string Codigo, string Motivo);

public sealed record AdvertenciaDeConcepto(Guid ConceptoId, string Codigo, string Mensaje);

public sealed record MuestraDelCambio(Guid ConceptoId, string Codigo, decimal ImporteActual, decimal ImporteNuevo);

public sealed record TotalesDelCambio(int Cambiados, int Omitidos, int Advertencias);

public sealed record ResultadoDeCambioMasivo(
    int Cambiados,
    IReadOnlyList<OmitidoDelCambio> Omitidos,
    IReadOnlyList<AdvertenciaDeConcepto> Advertencias,
    DateTimeOffset VigenteDesde,
    bool Simulacion,
    string? Huella,
    IReadOnlyList<MuestraDelCambio> Previsualizacion,
    TotalesDelCambio Totales);

public static class MonedasDeCatalogo
{
    /// <summary>La moneda MXN de la plataforma (<c>core_moneda</c>, core/0005): en E1 es la única (DEC-116 punto 2).</summary>
    public static readonly Guid Mxn = Guid.Parse("00000000-0000-7000-8000-000000d10001");
}

internal static class Documentos
{
    /// <summary>Identificador estable de lo que una autorización respalda: la misma operación da el mismo identificador al reenviarla.</summary>
    public static Guid IdentificadorDe(string texto) => new(SHA256.HashData(Encoding.UTF8.GetBytes(texto))[..16]);
}

/// <summary>
/// El costo de referencia es sin impuesto: el costo y el margen mínimo se comparan contra el precio sin impuesto (DEC-116 punto 3, BR-CORE-004),
/// como en la venta (DEC-204). En una lista con impuesto incluido se le quitan las tasas activas del concepto.
/// </summary>
internal static class PrecioNeto
{
    /// <summary>Suma de las tasas activas del concepto <c>c</c> de la consulta que la incluye; cero si no tiene.</summary>
    public const string SumaDeTasas =
        "(SELECT COALESCE(SUM(i.tasa), 0) FROM cat_concepto_impuesto ci JOIN cat_impuesto i ON i.id = ci.impuesto_id AND i.empresa_id = ci.empresa_id "
        + "WHERE ci.concepto_id = c.id AND ci.empresa_id = c.empresa_id AND i.activo = 1)";

    public static decimal De(decimal importe, bool impuestoIncluido, decimal tasas) => impuestoIncluido ? importe * 100m / (100m + tasas) : importe;
}

/// <summary>Listas de precios (FR-CAT-007). Nunca se borran: se desactivan con <c>activa: false</c>.</summary>
public sealed class AdministrarListas(
    IConexionOperacion operacion, ComandosSql sql, RegistroDeCambios registro, IReloj reloj, IGeneradorIdentificador identificadores, IConfiguracionDeEmpresa empresa)
{
    private const string Seleccion = "SELECT id, clave, nombre, descripcion, moneda_id, incluye_impuesto, activa, version FROM cat_lista_precio WHERE empresa_id = @e";

    private static ListaDto Mapa(DbDataReader l) =>
        new(l.GetGuid(0), l.GetString(1), l.GetString(2), Lectura.TextoONulo(l, 3), l.GetGuid(4), l.GetBoolean(5), l.GetBoolean(6), l.GetInt32(7));

    public async Task<PaginaDeDatos<ListaDto>> ListarAsync(SesionActual sesion, bool? activa, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        const string Filtro = " AND (@a IS NULL OR activa = @a)";
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM cat_lista_precio WHERE empresa_id = @e" + Filtro, cancelacion, ("@e", sesion.EmpresaId), ("@a", activa));
        var datos = await sql.ListarAsync(
            Seleccion + Filtro + " ORDER BY clave, id LIMIT @t OFFSET @s", Mapa, cancelacion, ("@e", sesion.EmpresaId), ("@a", activa), ("@t", pagina.Tamano), ("@s", pagina.Saltar));
        return new PaginaDeDatos<ListaDto>(datos, pagina.Pagina, pagina.Tamano, total);
    }

    public async Task<Resultado<ListaDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken cancelacion) =>
        await BuscarAsync(sesion.EmpresaId, id, false, cancelacion) is { } l ? Resultado.Correcto(l) : Resultado.Fallo<ListaDto>(ErroresCatalogo.NoExiste("Lista de precios"));

    public Task<Resultado<ListaDto>> CrearAsync(SesionActual sesion, PeticionDeLista datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                var clave = Validacion.Texto("clave", datos.Clave, 50, errores);
                var nombre = Validacion.Texto("nombre", datos.Nombre, 200, errores);
                var descripcion = Validacion.TextoOpcional("descripcion", datos.Descripcion, 500, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ListaDto>(ErroresCatalogo.DatosInvalidos(errores));
                }

                if ((datos.MonedaId ?? MonedasDeCatalogo.Mxn) != MonedasDeCatalogo.Mxn)
                {
                    return Resultado.Fallo<ListaDto>(ErroresCatalogo.ListaMonedaNoValida());
                }

                // DEC-125 punto 6: sin «impuestoIncluido», la lista toma lo que la empresa decidió en su primera configuración.
                var incluyeImpuesto = datos.ImpuestoIncluido ?? await empresa.PreciosConImpuestoAsync(sesion.EmpresaId, ct) ?? true;
                var id = identificadores.Nuevo();
                try
                {
                    _ = await sql.EjecutarAsync(
                        $"INSERT INTO cat_lista_precio (id, empresa_id, clave, nombre, descripcion, moneda_id, incluye_impuesto, activa, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @c, @n, @d, @m, @i, 1, {Utiles.ValoresDeCreacion})",
                        ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@id", id), ("@e", sesion.EmpresaId), ("@c", clave), ("@n", nombre), ("@d", descripcion), ("@m", MonedasDeCatalogo.Mxn), ("@i", incluyeImpuesto)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<ListaDto>(ErroresCatalogo.ClaveRepetida(ErroresCatalogo.CodigoListaClaveRepetida, "una lista de precios"));
                }

                var creada = (await BuscarAsync(sesion.EmpresaId, id, false, ct))!;
                await registro.BitacoraAsync("cat_lista_precio", id, "alta", null, Foto(creada), ct);
                return Resultado.Correcto(creada);
            },
            cancelacion);
    }

    public Task<Resultado<ListaDto>> EditarAsync(SesionActual sesion, Guid id, PeticionDeLista datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (datos.Version is null)
                {
                    return Resultado.Fallo<ListaDto>(ErroresCatalogo.DatoInvalido("version", "Es obligatoria."));
                }

                var actual = await BuscarAsync(sesion.EmpresaId, id, true, ct);
                if (actual is null)
                {
                    return Resultado.Fallo<ListaDto>(ErroresCatalogo.NoExiste("Lista de precios"));
                }

                if (actual.Version != datos.Version)
                {
                    return Resultado.Fallo<ListaDto>(ErroresCatalogo.VersionObsoleta("Lista de precios"));
                }

                var errores = new List<DetalleError>();
                var clave = datos.Clave is null ? actual.Clave : Validacion.Texto("clave", datos.Clave, 50, errores);
                var nombre = datos.Nombre is null ? actual.Nombre : Validacion.Texto("nombre", datos.Nombre, 200, errores);
                var descripcion = datos.Descripcion is null ? actual.Descripcion : Validacion.TextoOpcional("descripcion", datos.Descripcion, 500, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ListaDto>(ErroresCatalogo.DatosInvalidos(errores));
                }

                if ((datos.MonedaId ?? actual.MonedaId) != MonedasDeCatalogo.Mxn)
                {
                    return Resultado.Fallo<ListaDto>(ErroresCatalogo.ListaMonedaNoValida());
                }

                // La fila de la lista está bloqueada y quien define un precio la toma compartida: no entra un precio entre esta cuenta y el cambio.
                if (datos.ImpuestoIncluido is { } forma && forma != actual.ImpuestoIncluido
                    && await sql.ContarAsync("SELECT EXISTS (SELECT 1 FROM cat_precio WHERE empresa_id = @e AND lista_precio_id = @id)", ct, ("@e", sesion.EmpresaId), ("@id", id)) > 0)
                {
                    return Resultado.Fallo<ListaDto>(ErroresCatalogo.ListaImpuestoNoModificable());
                }

                try
                {
                    _ = await sql.EjecutarAsync(
                        $"UPDATE cat_lista_precio SET clave = @c, nombre = @n, descripcion = @d, incluye_impuesto = @i, activa = @a, {Utiles.AsignacionDeCambio} WHERE id = @id AND empresa_id = @e",
                        ct, Utiles.Origen(sesion, reloj.Ahora).Con(
                            ("@c", clave), ("@n", nombre), ("@d", descripcion), ("@i", datos.ImpuestoIncluido ?? actual.ImpuestoIncluido), ("@a", datos.Activa ?? actual.Activa), ("@id", id), ("@e", sesion.EmpresaId)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<ListaDto>(ErroresCatalogo.ClaveRepetida(ErroresCatalogo.CodigoListaClaveRepetida, "una lista de precios"));
                }

                var cambiada = (await BuscarAsync(sesion.EmpresaId, id, false, ct))!;
                var (antes, despues) = RegistroDeCambios.Diferencia(Foto(actual), Foto(cambiada));
                await registro.BitacoraAsync("cat_lista_precio", id, "cambio", antes, despues, ct);
                return Resultado.Correcto(cambiada);
            },
            cancelacion);
    }

    private async Task<ListaDto?> BuscarAsync(Guid empresaId, Guid id, bool bloquear, CancellationToken ct) =>
        await sql.PrimeroAsync(Seleccion + " AND id = @i" + (bloquear ? " FOR UPDATE" : string.Empty), Mapa, ct, ("@e", empresaId), ("@i", id));

    private static Dictionary<string, object?> Foto(ListaDto l) => new()
    {
        ["clave"] = l.Clave,
        ["nombre"] = l.Nombre,
        ["descripcion"] = l.Descripcion,
        ["monedaId"] = l.MonedaId,
        ["impuestoIncluido"] = l.ImpuestoIncluido,
        ["activa"] = l.Activa,
    };
}

/// <summary>
/// Define y cancela precios y los cambia en bloque (§6.1, §8; BR-CAT-002, BR-CAT-006). Un precio nunca se edita: un cambio inserta un registro
/// nuevo y cierra la vigencia del anterior; un precio programado se cancela antes de entrar en vigor (DEC-116 punto 4). Ninguna operación
/// toca un documento: cada línea guarda copia de lo vendido (BR-VEN-007).
/// </summary>
public sealed class AdministrarPrecios(
    IConexionOperacion operacion,
    ComandosSql sql,
    RegistroDeCambios registro,
    IReloj reloj,
    IGeneradorIdentificador identificadores,
    PermisosDelActor permisos,
    IAutorizaciones autorizaciones,
    IUsuarios usuarios)
{
    private const int Lote = 200;
    private const string Columnas =
    "p.id, p.concepto_id, p.lista_precio_id, p.importe, l.incluye_impuesto, p.vigente_desde, p.vigente_hasta, p.estado, p.motivo, p.creado_por, p.creado_en, c.codigo, c.nombre";

    // El concepto sale en la misma consulta, con la empresa en el JOIN: una sola consulta aunque la lista tenga más filas.
    private const string Origen =
        " FROM cat_precio p JOIN cat_lista_precio l ON l.id = p.lista_precio_id AND l.empresa_id = p.empresa_id JOIN cat_concepto c ON c.id = p.concepto_id AND c.empresa_id = p.empresa_id";

    private sealed record FilaDePrecio(
        Guid Id, Guid ConceptoId, Guid ListaId, decimal Importe, bool IncluyeImpuesto, DateTimeOffset Desde, DateTimeOffset? Hasta, string Estado, string? Motivo, Guid? CreadoPor, DateTimeOffset CreadoEn, string ConceptoCodigo, string ConceptoNombre);

    private static FilaDePrecio Fila(DbDataReader l) => new(
        l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetDecimal(3), l.GetBoolean(4), ComandosSql.Fecha(l, 5), ComandosSql.FechaONula(l, 6), l.GetString(7),
        Lectura.TextoONulo(l, 8), Lectura.GuidONulo(l, 9), ComandosSql.Fecha(l, 10), l.GetString(11), l.GetString(12));

    private async Task<IReadOnlyList<PrecioDto>> ADtoAsync(IReadOnlyList<FilaDePrecio> filas, CancellationToken ct)
    {
        var nombres = await usuarios.ObtenerAsync(filas.Where(f => f.CreadoPor is not null).Select(f => f.CreadoPor!.Value), ct);
        return [.. filas.Select(f => new PrecioDto(
            f.Id, f.ConceptoId, f.ListaId, f.Importe, f.IncluyeImpuesto, f.Desde, f.Hasta, f.Estado, f.Motivo,
            f.CreadoPor is { } u && nombres.TryGetValue(u, out var n) ? new PersonaDto(n.Id, n.Nombre) : new PersonaDto(Guid.Empty, "Sistema"), f.CreadoEn, f.Estado == "cancelado", new ConceptoDePrecioDto(f.ConceptoCodigo, f.ConceptoNombre)))];
    }

    // ---------- consulta ----------

    public async Task<Resultado<PaginaDeDatos<PrecioDto>>> ListarAsync(
        SesionActual sesion, Guid? conceptoId, Guid? listaId, DateTimeOffset? vigenteEn, DateTimeOffset? desde, DateTimeOffset? hasta, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (conceptoId is null && listaId is null)
        {
            return Resultado.Fallo<PaginaDeDatos<PrecioDto>>(ErroresCatalogo.DatoInvalido("conceptoId", "Indique conceptoId o listaPrecioId."));
        }

        var filtro =
            Origen + " WHERE p.empresa_id = @e AND (@c IS NULL OR p.concepto_id = @c) AND (@l IS NULL OR p.lista_precio_id = @l)"
            + " AND (@d IS NULL OR p.vigente_desde >= @d) AND (@h IS NULL OR p.vigente_desde <= @h)"
            + (vigenteEn is null ? string.Empty : " AND p.estado = 'activo' AND p.vigente_desde <= @f AND (p.vigente_hasta IS NULL OR @f < p.vigente_hasta)");
        var p = new (string, object?)[] { ("@e", sesion.EmpresaId), ("@c", conceptoId), ("@l", listaId), ("@d", desde), ("@h", hasta), ("@f", vigenteEn) };
        var total = (int)await sql.ContarAsync("SELECT COUNT(*)" + filtro, cancelacion, p);
        var filas = await sql.ListarAsync(
            "SELECT " + Columnas + filtro + " ORDER BY p.vigente_desde DESC, p.id DESC LIMIT @t OFFSET @s", Fila, cancelacion, [.. p, ("@t", pagina.Tamano), ("@s", pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<PrecioDto>(await ADtoAsync(filas, cancelacion), pagina.Pagina, pagina.Tamano, total));
    }

    // ---------- un precio ----------

    public Task<Resultado<ResultadoDePrecio>> DefinirAsync(SesionActual sesion, PeticionDePrecio datos, CancellationToken cancelacion) =>
        DefinirAsync(sesion, datos, null, cancelacion);

    /// <summary>
    /// <paramref name="claveDeAutorizacion"/>: a qué se liga la autorización de un precio bajo el costo cuando el concepto nace en la misma operación (alta urgente,
    /// SPEC-CAT-003): su identificador cambia en cada intento, así que no sirve. Nula: concepto, lista e importe.
    /// </summary>
    internal Task<Resultado<ResultadoDePrecio>> DefinirAsync(SesionActual sesion, PeticionDePrecio datos, string? claveDeAutorizacion, CancellationToken cancelacion)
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
                var motivo = Validacion.TextoOpcional("motivo", datos.Motivo, 500, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ResultadoDePrecio>(ErroresCatalogo.DatosInvalidos(errores));
                }

                if (importe < 0m)
                {
                    return Resultado.Fallo<ResultadoDePrecio>(ErroresCatalogo.PrecioNegativo());
                }

                var ahora = Utiles.Truncar(reloj.Ahora);
                var desde = datos.VigenteDesde is { } v ? Utiles.Truncar(v) : ahora;
                if (desde < ahora)
                {
                    return Resultado.Fallo<ResultadoDePrecio>(ErroresCatalogo.PrecioVigenciaPasado());
                }

                // Compartida hasta confirmar: si la lista está cambiando de forma, se espera y el precio se juzga con la que quede.
                var lista = await ListaAsync(sesion.EmpresaId, datos.ListaPrecioId!.Value, ct, compartida: true);
                if (lista is null)
                {
                    return Resultado.Fallo<ResultadoDePrecio>(ErroresCatalogo.NoExiste("Lista de precios"));
                }

                if (!lista.Value.Activa)
                {
                    return Resultado.Fallo<ResultadoDePrecio>(ErroresCatalogo.ListaInactiva());
                }

                var concepto = await ConceptoAsync(sesion.EmpresaId, datos.ConceptoId!.Value, ct);
                if (concepto is null || concepto.Value.Estado == "inactivo")
                {
                    return Resultado.Fallo<ResultadoDePrecio>(ErroresCatalogo.PrecioConceptoNoValido());
                }

                var abierto = await AbiertoAsync(sesion.EmpresaId, datos.ConceptoId.Value, datos.ListaPrecioId.Value, ct);
                if (abierto is not null)
                {
                    if (desde <= abierto.Desde)
                    {
                        return Resultado.Fallo<ResultadoDePrecio>(ErroresCatalogo.PrecioVigenciaTraslape());
                    }

                    if (abierto.Importe == importe)
                    {
                        return Resultado.Fallo<ResultadoDePrecio>(ErroresCatalogo.PrecioSinCambio());
                    }
                }

                var verCosto = await permisos.TieneAsync(PermisosDeCatalogo.CostoConsultar, ct);
                var advertencias = new List<AdvertenciaDto>();
                Guid? autorizacionUsada = null;
                var neto = PrecioNeto.De(importe, lista.Value.IncluyeImpuesto, concepto.Value.Tasas);
                if (concepto.Value.Costo is { } costo && neto < costo)
                {
                    // Un precio bajo el costo exige autorización (DEC-116 punto 3, BR-CORE-004). El cuerpo del 428 no lleva el costo.
                    var documento = Documentos.IdentificadorDe(claveDeAutorizacion ?? $"cat_precio|{datos.ConceptoId}|{datos.ListaPrecioId}|{importe.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)}");
                    var autorizada = await autorizaciones.ExigirAsync(
                        new PeticionDeAutorizacion(
                            PermisosDeCatalogo.PrecioAutorizar, "cat_precio", documento, importe, UnidadDeValor.Importe, 0m, true, datos.AutorizacionId, motivo,
                            "Precio bajo el costo",
                            [
                                // DEC-137: quien decide ve qué se vende, en qué lista y a cuánto. Nunca el costo ni el margen, aunque no vea costos.
                                new DetalleDeAutorizacion("Producto", $"{concepto.Value.Codigo} · {concepto.Value.Nombre}"),
                                new DetalleDeAutorizacion("Lista de precios", lista.Value.Nombre),
                                new DetalleDeAutorizacion("Precio pedido", "$" + importe.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)),
                            ]), ct);
                    if (!autorizada.EsCorrecto)
                    {
                        return Resultado.Fallo<ResultadoDePrecio>(autorizada.Error!);
                    }

                    autorizacionUsada = autorizada.Valor;
                    if (verCosto)
                    {
                        advertencias.Add(new AdvertenciaDto("cat.precio.bajo_el_costo", "El importe es menor que el costo de referencia."));
                    }
                }

                if (verCosto && concepto.Value.Costo is { } c2 && neto >= c2 && await MargenMinimoAsync(sesion.EmpresaId, datos.ConceptoId.Value, concepto.Value.CategoriaId, ct) is { } minimo
                    && neto > 0m && (neto - c2) / neto * 100m < minimo)
                {
                    advertencias.Add(new AdvertenciaDto("cat.precio.bajo_el_margen_minimo", "El margen sobre el precio queda por debajo del margen mínimo."));
                }

                var id = identificadores.Nuevo();
                try
                {
                    if (abierto is not null)
                    {
                        _ = await sql.EjecutarAsync(
                            $"UPDATE cat_precio SET vigente_hasta = @desde, {Utiles.AsignacionDeCambio} WHERE id = @i AND empresa_id = @e", ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@desde", desde), ("@i", abierto.Id), ("@e", sesion.EmpresaId)));
                    }

                    _ = await sql.EjecutarAsync(
                        $"INSERT INTO cat_precio (id, empresa_id, concepto_id, lista_precio_id, importe, vigente_desde, estado, motivo, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @c, @l, @imp, @desde, 'activo', @m, {Utiles.ValoresDeCreacion})",
                        ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@id", id), ("@e", sesion.EmpresaId), ("@c", datos.ConceptoId), ("@l", datos.ListaPrecioId), ("@imp", importe), ("@desde", desde), ("@m", motivo)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    // Otra operación tomó el mismo hueco de vigencia entre la lectura y la escritura.
                    return Resultado.Fallo<ResultadoDePrecio>(ErroresCatalogo.PrecioVigenciaTraslape());
                }

                await EscribirRastroAsync(sesion, id, datos.ConceptoId.Value, datos.ListaPrecioId.Value, abierto?.Importe, importe, desde, motivo, autorizacionUsada, ct);
                var creado = (await ADtoAsync(await sql.ListarAsync("SELECT " + Columnas + Origen + " WHERE p.id = @i AND p.empresa_id = @e", Fila, ct, ("@i", id), ("@e", sesion.EmpresaId)), ct))[0];
                return Resultado.Correcto(new ResultadoDePrecio(creado, abierto is null ? null : new PrecioAnteriorDto(abierto.Id, abierto.Importe, desde), advertencias));
            },
            cancelacion);
    }

    private async Task EscribirRastroAsync(
        SesionActual sesion, Guid precioId, Guid conceptoId, Guid listaId, decimal? anterior, decimal nuevo, DateTimeOffset desde, string? motivo, Guid? autorizacionId, CancellationToken ct)
    {
        await registro.BitacoraAsync(
            "cat_concepto", conceptoId, "precio",
            anterior is null ? null : new Dictionary<string, object?> { ["importe"] = anterior },
            new Dictionary<string, object?> { ["importe"] = nuevo, ["listaPrecioId"] = listaId, ["vigenteDesde"] = desde, ["motivo"] = motivo }, ct, autorizacionId);
        await registro.EventoAsync(sesion, EventosDeCatalogo.PrecioCambiado, await RegistroCompletoAsync(sesion, precioId, anterior, ct), ct);
    }

    /// <summary>
    /// El cuerpo de <c>cat.precio.cambiado</c>: la fila entera como quedó, la marca de su concepto y la sucursal de origen (SPEC-SYN-002 §7.3 y §13.3). Sin subir
    /// la versión del evento.
    /// </summary>
    private async Task<object> RegistroCompletoAsync(SesionActual sesion, Guid precioId, decimal? importeAnterior, CancellationToken ct) =>
        (await sql.ListarAsync(
            "SELECT p.concepto_id, p.lista_precio_id, p.importe, p.vigente_desde, p.vigente_hasta, p.estado, p.motivo, p.version, p.creado_en, p.cancelado_en, p.cancelado_por, p.motivo_cancelacion, c.revision_estado "
            + "FROM cat_precio p JOIN cat_concepto c ON c.id = p.concepto_id AND c.empresa_id = p.empresa_id WHERE p.id = @i AND p.empresa_id = @e",
            object (l) => new
            {
                Id = precioId,
                PrecioId = precioId,
                sesion.EmpresaId,
                sesion.SucursalId,
                ConceptoId = l.GetGuid(0),
                ListaPrecioId = l.GetGuid(1),
                Importe = l.GetDecimal(2),
                ImporteAnterior = importeAnterior,
                VigenteDesde = ComandosSql.Fecha(l, 3),
                VigenteHasta = ComandosSql.FechaONula(l, 4),
                Estado = l.GetString(5),
                Motivo = Lectura.TextoONulo(l, 6),
                Version = l.GetInt32(7),
                CreadoEn = ComandosSql.Fecha(l, 8),
                Cancelado = l.GetString(5) == "cancelado",
                CanceladoEn = ComandosSql.FechaONula(l, 9),
                CanceladoPor = Lectura.GuidONulo(l, 10),
                MotivoCancelacion = Lectura.TextoONulo(l, 11),
                RevisionEstado = Lectura.TextoONulo(l, 12),
            },
            ct, ("@i", precioId), ("@e", sesion.EmpresaId)))[0];

    public Task<Resultado<PrecioDto>> CancelarAsync(SesionActual sesion, Guid id, CancelacionDePrecio datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var fila = await sql.PrimeroAsync(
                    "SELECT " + Columnas + Origen + " WHERE p.id = @i AND p.empresa_id = @e FOR UPDATE OF p", Fila, ct, ("@i", id), ("@e", sesion.EmpresaId));
                if (fila is null)
                {
                    return Resultado.Fallo<PrecioDto>(ErroresCatalogo.NoExiste("Precio"));
                }

                var ahora = Utiles.Truncar(reloj.Ahora);
                if (fila.Estado != "activo" || fila.Desde <= ahora)
                {
                    return Resultado.Fallo<PrecioDto>(ErroresCatalogo.PrecioNoCancelable());
                }

                var origen = Utiles.Origen(sesion, reloj.Ahora);
                var motivo = string.IsNullOrWhiteSpace(datos.Motivo) ? null : datos.Motivo.Trim();
                _ = await sql.EjecutarAsync(
                    $"UPDATE cat_precio SET estado = 'cancelado', cancelado_en = @ahora, cancelado_por = @u, motivo_cancelacion = @m, {Utiles.AsignacionDeCambio} WHERE id = @i AND empresa_id = @e",
                    ct, origen.Con(("@m", motivo), ("@i", id), ("@e", sesion.EmpresaId)));
                _ = await sql.EjecutarAsync(
                    $"UPDATE cat_precio SET vigente_hasta = @hasta, {Utiles.AsignacionDeCambio} WHERE concepto_id = @c AND lista_precio_id = @l AND estado = 'activo' AND vigente_hasta = @desde AND id <> @i AND empresa_id = @e",
                    ct, origen.Con(("@e", sesion.EmpresaId), ("@hasta", fila.Hasta), ("@c", fila.ConceptoId), ("@l", fila.ListaId), ("@desde", fila.Desde), ("@i", id)));
                await registro.BitacoraAsync(
                    "cat_concepto", fila.ConceptoId, "precio_cancelado",
                    new Dictionary<string, object?> { ["importe"] = fila.Importe, ["vigenteDesde"] = fila.Desde },
                    new Dictionary<string, object?> { ["estado"] = "cancelado", ["listaPrecioId"] = fila.ListaId, ["motivo"] = motivo }, ct);
                await registro.EventoAsync(sesion, EventosDeCatalogo.PrecioCambiado, await RegistroCompletoAsync(sesion, id, null, ct), ct);
                var cancelado = await sql.ListarAsync("SELECT " + Columnas + Origen + " WHERE p.id = @i AND p.empresa_id = @e", Fila, ct, ("@i", id), ("@e", sesion.EmpresaId));
                return Resultado.Correcto((await ADtoAsync(cancelado, ct))[0]);
            },
            cancelacion);
    }

    // ---------- cambio masivo ----------

    private sealed record Candidato(Guid ConceptoId, string Codigo, decimal? Costo, Guid? CategoriaId, Guid? PrecioId, decimal? Importe, DateTimeOffset? Desde, decimal Tasas);

    public Task<Resultado<ResultadoDeCambioMasivo>> CambiarMasivoAsync(SesionActual sesion, PeticionDeCambioMasivo datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                if (datos.ListaPrecioId is null)
                {
                    errores.Add(new DetalleError("listaPrecioId", "Es obligatoria."));
                }

                var alcance = datos.Alcance;
                if (alcance is null || (alcance.CategoriaId is null && alcance.MarcaId is null && alcance.Tipo is null && (alcance.ConceptoIds is null || alcance.ConceptoIds.Count == 0)))
                {
                    errores.Add(new DetalleError("alcance", "Indique al menos un criterio: categoría, marca, tipo o conceptos."));
                }

                if (alcance?.Tipo is not null && alcance.Tipo is not ("producto" or "servicio" or "concepto"))
                {
                    errores.Add(new DetalleError("alcance.tipo", "No es un tipo de concepto."));
                }

                TipoDeAjuste tipoAjuste = default;
                if (datos.Ajuste?.Tipo is not ("porcentaje" or "importe"))
                {
                    errores.Add(new DetalleError("ajuste.tipo", "Debe ser «porcentaje» o «importe»."));
                }
                else
                {
                    tipoAjuste = datos.Ajuste.Tipo == "porcentaje" ? TipoDeAjuste.Porcentaje : TipoDeAjuste.Importe;
                }

                if (datos.Ajuste?.Valor is null)
                {
                    errores.Add(new DetalleError("ajuste.valor", "Es obligatorio."));
                }

                var redondeo = datos.Ajuste?.Redondeo switch
                {
                    null or "centavo" => Redondeo.Centavo,
                    "0.00" => Redondeo.Entero,
                    "0.50" => Redondeo.Medio,
                    _ => (Redondeo?)null,
                };
                if (redondeo is null)
                {
                    errores.Add(new DetalleError("ajuste.redondeo", "Debe ser «0.00» o «0.50» (o ausente: a centavo)."));
                }

                var motivo = Validacion.Texto("motivo", datos.Motivo, 500, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ResultadoDeCambioMasivo>(ErroresCatalogo.DatosInvalidos(errores));
                }

                var simular = datos.Simular ?? false;
                var ahora = Utiles.Truncar(reloj.Ahora);
                var desde = datos.VigenteDesde is { } v ? Utiles.Truncar(v) : ahora;
                if (desde < ahora)
                {
                    return Resultado.Fallo<ResultadoDeCambioMasivo>(ErroresCatalogo.PrecioVigenciaPasado());
                }

                // La lista antes que los precios, el mismo orden que el alta y la importación: insertar el precio nuevo también la toma (llave foránea).
                var lista = await ListaAsync(sesion.EmpresaId, datos.ListaPrecioId!.Value, ct, compartida: true);
                if (lista is null)
                {
                    return Resultado.Fallo<ResultadoDeCambioMasivo>(ErroresCatalogo.NoExiste("Lista de precios"));
                }

                if (!lista.Value.Activa)
                {
                    return Resultado.Fallo<ResultadoDeCambioMasivo>(ErroresCatalogo.ListaInactiva());
                }

                var candidatos = await CandidatosAsync(sesion.EmpresaId, datos.ListaPrecioId.Value, alcance!, !simular, ct);
                if (candidatos.Count == 0)
                {
                    return Resultado.Fallo<ResultadoDeCambioMasivo>(ErroresCatalogo.CambioMasivoVacio());
                }

                var verCosto = await permisos.TieneAsync(PermisosDeCatalogo.CostoConsultar, ct);
                var omitidos = new List<OmitidoDelCambio>();
                var advertencias = new List<AdvertenciaDeConcepto>();
                var cambios = new List<(Candidato Candidato, decimal Nuevo)>();
                var bajoElCosto = new List<Guid>();
                foreach (var c in candidatos)
                {
                    if (c.Importe is not { } actual)
                    {
                        omitidos.Add(new OmitidoDelCambio(c.ConceptoId, c.Codigo, "sin_precio"));
                        continue;
                    }

                    var nuevo = ReglasDePrecio.Ajustar(actual, tipoAjuste, datos.Ajuste!.Valor!.Value, redondeo!.Value);
                    if (nuevo < 0m)
                    {
                        return Resultado.Fallo<ResultadoDeCambioMasivo>(ErroresCatalogo.PrecioNegativo("ajuste.valor"));
                    }

                    if (desde <= c.Desde)
                    {
                        return Resultado.Fallo<ResultadoDeCambioMasivo>(ErroresCatalogo.PrecioVigenciaTraslape());
                    }

                    if (nuevo == actual)
                    {
                        omitidos.Add(new OmitidoDelCambio(c.ConceptoId, c.Codigo, "sin_cambio"));
                        continue;
                    }

                    if (c.Costo is { } costo)
                    {
                        var neto = PrecioNeto.De(nuevo, lista.Value.IncluyeImpuesto, c.Tasas);
                        if (neto < costo)
                        {
                            bajoElCosto.Add(c.ConceptoId);
                            if (verCosto)
                            {
                                advertencias.Add(new AdvertenciaDeConcepto(c.ConceptoId, c.Codigo, "El importe queda por debajo del costo de referencia."));
                            }
                        }
                        else if (verCosto && neto > 0m && await MargenMinimoAsync(sesion.EmpresaId, c.ConceptoId, c.CategoriaId, ct) is { } minimo && (neto - costo) / neto * 100m < minimo)
                        {
                            advertencias.Add(new AdvertenciaDeConcepto(c.ConceptoId, c.Codigo, "El margen queda por debajo del margen mínimo."));
                        }
                    }

                    cambios.Add((c, nuevo));
                }

                var huellaCalculada = Huella(datos.ListaPrecioId.Value, tipoAjuste, datos.Ajuste!.Valor!.Value, redondeo!.Value, alcance!, datos.VigenteDesde is { } vd ? Utiles.Truncar(vd).ToString("O", System.Globalization.CultureInfo.InvariantCulture) : "ahora", motivo, cambios, bajoElCosto);
                var muestra = cambios.Select(x => new MuestraDelCambio(x.Candidato.ConceptoId, x.Candidato.Codigo, x.Candidato.Importe!.Value, x.Nuevo)).ToList();
                var totales = new TotalesDelCambio(cambios.Count, omitidos.Count, advertencias.Count);
                if (simular)
                {
                    return Resultado.Correcto(new ResultadoDeCambioMasivo(cambios.Count, omitidos, advertencias, desde, true, huellaCalculada, muestra, totales));
                }

                // La simulación previa es obligatoria y la exige el servidor (DEC-116 punto 6): aplicar lleva la huella de la simulación.
                if (string.IsNullOrWhiteSpace(datos.Huella))
                {
                    return Resultado.Fallo<ResultadoDeCambioMasivo>(ErroresCatalogo.SimulacionRequerida());
                }

                if (!string.Equals(datos.Huella, huellaCalculada, StringComparison.Ordinal))
                {
                    return Resultado.Fallo<ResultadoDeCambioMasivo>(ErroresCatalogo.SimulacionObsoleta());
                }

                Guid? autorizacionUsada = null;
                if (bajoElCosto.Count > 0)
                {
                    var documento = Documentos.IdentificadorDe($"cat_cambio_masivo|{huellaCalculada}");
                    var autorizada = await autorizaciones.ExigirAsync(
                        new PeticionDeAutorizacion(
                            PermisosDeCatalogo.PrecioAutorizar, "cat_cambio_masivo", documento, bajoElCosto.Count, UnidadDeValor.Cantidad, 0m, true, datos.AutorizacionId, motivo,
                            "Cambio masivo de precios con artículos bajo el costo",
                            [
                                new DetalleDeAutorizacion("Lista de precios", lista.Value.Nombre),
                                new DetalleDeAutorizacion(
                                    "Ajuste",
                                    (tipoAjuste == TipoDeAjuste.Porcentaje ? "porcentaje " : "importe ") + datos.Ajuste!.Valor!.Value.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)),
                                new DetalleDeAutorizacion("Artículos que cambian de precio", cambios.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                                new DetalleDeAutorizacion("Artículos que quedan bajo el costo", bajoElCosto.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                            ]), ct);
                    if (!autorizada.EsCorrecto)
                    {
                        return Resultado.Fallo<ResultadoDeCambioMasivo>(autorizada.Error!);
                    }

                    autorizacionUsada = autorizada.Valor;
                }

                await AplicarAsync(sesion, datos.ListaPrecioId.Value, cambios, desde, motivo, autorizacionUsada, ct);
                await registro.BitacoraAsync(
                    "cat_lista_precio", datos.ListaPrecioId.Value, "cambio_masivo", null,
                    new Dictionary<string, object?>
                    {
                        ["cambiados"] = cambios.Count,
                        ["omitidos"] = omitidos.Count,
                        ["ajusteTipo"] = datos.Ajuste.Tipo,
                        ["ajusteValor"] = datos.Ajuste.Valor,
                        ["redondeo"] = datos.Ajuste.Redondeo ?? "centavo",
                        ["vigenteDesde"] = desde,
                        ["motivo"] = motivo,
                    }, ct, autorizacionUsada);
                return Resultado.Correcto(new ResultadoDeCambioMasivo(cambios.Count, omitidos, advertencias, desde, false, null, simular ? muestra : [], totales));
            },
            cancelacion);
    }

    private async Task<IReadOnlyList<Candidato>> CandidatosAsync(Guid empresaId, Guid listaId, AlcanceDeCambio alcance, bool bloquear, CancellationToken ct)
    {
        var condiciones = "c.empresa_id = @e AND c.estado <> 'inactivo'";
        var parametros = new List<(string, object?)> { ("@e", empresaId), ("@l", listaId) };
        if (alcance.CategoriaId is { } cat)
        {
            condiciones += " AND c.categoria_id = @cat";
            parametros.Add(("@cat", cat));
        }

        if (alcance.MarcaId is { } mar)
        {
            condiciones += " AND c.marca_id = @mar";
            parametros.Add(("@mar", mar));
        }

        if (alcance.Tipo is not null)
        {
            condiciones += " AND c.tipo = @tipo";
            parametros.Add(("@tipo", alcance.Tipo));
        }

        if (alcance.ConceptoIds is { Count: > 0 } ids)
        {
            condiciones += $" AND c.id IN ({Utiles.ListaDeParametros("@k", ids.Count)})";
            parametros.AddRange(Utiles.Parametros("@k", ids));
        }

        return await sql.ListarAsync(
            "SELECT c.id, c.codigo, c.costo_referencia, c.categoria_id, p.id, p.importe, p.vigente_desde, " + PrecioNeto.SumaDeTasas + " FROM cat_concepto c "
            + "LEFT JOIN cat_precio p ON p.concepto_id = c.id AND p.empresa_id = c.empresa_id AND p.lista_precio_id = @l AND p.abierto = 1 WHERE " + condiciones + " ORDER BY c.id" + (bloquear ? " FOR UPDATE OF p" : string.Empty),
            l => new Candidato(l.GetGuid(0), l.GetString(1), Lectura.DecimalONulo(l, 2), Lectura.GuidONulo(l, 3), Lectura.GuidONulo(l, 4), Lectura.DecimalONulo(l, 5), ComandosSql.FechaONula(l, 6), l.GetDecimal(7)),
            ct, [.. parametros]);
    }

    private async Task AplicarAsync(
        SesionActual sesion, Guid listaId, List<(Candidato Candidato, decimal Nuevo)> cambios, DateTimeOffset desde, string motivo, Guid? autorizacionId, CancellationToken ct)
    {
        var origen = Utiles.Origen(sesion, reloj.Ahora);
        foreach (var lote in cambios.Chunk(Lote))
        {
            _ = await sql.EjecutarAsync(
                $"UPDATE cat_precio SET vigente_hasta = @desde, {Utiles.AsignacionDeCambio} WHERE empresa_id = @e AND id IN ({Utiles.ListaDeParametros("@o", lote.Length)})",
                ct, origen.Con(("@desde", desde), ("@e", sesion.EmpresaId)).Con(Utiles.Parametros("@o", lote.Select(x => x.Candidato.PrecioId!.Value))));
            var valores = new List<string>();
            var parametros = new List<(string, object?)>(origen) { ("@e", sesion.EmpresaId), ("@l", listaId), ("@desde", desde), ("@m", motivo) };
            var nuevosIds = new List<Guid>();
            for (var i = 0; i < lote.Length; i++)
            {
                var id = identificadores.Nuevo();
                nuevosIds.Add(id);
                valores.Add($"(@id{i}, @e, @c{i}, @l, @i{i}, @desde, 'activo', @m, {Utiles.ValoresDeCreacion})");
                parametros.Add(("@id" + i, id));
                parametros.Add(("@c" + i, lote[i].Candidato.ConceptoId));
                parametros.Add(("@i" + i, lote[i].Nuevo));
            }

            _ = await sql.EjecutarAsync(
                $"INSERT INTO cat_precio (id, empresa_id, concepto_id, lista_precio_id, importe, vigente_desde, estado, motivo, {Utiles.ColumnasDeCreacion}) VALUES {string.Join(", ", valores)}",
                ct, [.. parametros]);
            for (var i = 0; i < lote.Length; i++)
            {
                await EscribirRastroAsync(sesion, nuevosIds[i], lote[i].Candidato.ConceptoId, listaId, lote[i].Candidato.Importe, lote[i].Nuevo, desde, motivo, autorizacionId, ct);
            }
        }
    }

    /// <summary>
    /// Huella de lo que el cambio masivo aplicaría: todo lo que se escribe o decide entra en ella (lista, ajuste, redondeo, alcance, vigencia, motivo y,
    /// por concepto, el precio abierto que se cierra, el importe actual y el nuevo). Cambiar cualquiera después de simular la vuelve obsoleta, y la
    /// autorización de un precio bajo el costo va ligada a ella.
    /// </summary>
    private static string Huella(
        Guid listaId, TipoDeAjuste tipo, decimal valor, Redondeo redondeo, AlcanceDeCambio alcance, string vigencia, string motivo, List<(Candidato Candidato, decimal Nuevo)> cambios,
        List<Guid> bajoElCosto)
    {
        var texto = new StringBuilder();
        var ids = string.Join(',', (alcance.ConceptoIds ?? []).Distinct().Order());
        _ = texto.Append(System.Globalization.CultureInfo.InvariantCulture, $"{listaId}|{tipo}|{valor}|{redondeo}|{alcance.CategoriaId}|{alcance.MarcaId}|{alcance.Tipo}|{ids}|{vigencia}|{motivo}");
        foreach (var (c, nuevo) in cambios.OrderBy(x => x.Candidato.ConceptoId))
        {
            _ = texto.Append(System.Globalization.CultureInfo.InvariantCulture, $"\n{c.ConceptoId}:{c.PrecioId}:{c.Importe}:{nuevo}");
        }

        // Los conceptos que quedan bajo el costo (sus ids, no el costo, que no se revela sin cat.costo.consultar): si el conjunto cambia, la autorización
        // que se pidió para el anterior ya no ampara este cambio.
        _ = texto.Append(System.Globalization.CultureInfo.InvariantCulture, $"\nbajo-el-costo:{string.Join(',', bajoElCosto.Order())}");
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(texto.ToString())));
    }

    // ---------- lecturas internas ----------

    private async Task<(bool Activa, bool IncluyeImpuesto, string Nombre)?> ListaAsync(Guid empresaId, Guid listaId, CancellationToken ct, bool compartida = false)
    {
        var filas = await sql.ListarAsync(
            "SELECT activa, incluye_impuesto, nombre FROM cat_lista_precio WHERE id = @i AND empresa_id = @e" + (compartida ? " FOR SHARE" : string.Empty),
            l => (l.GetBoolean(0), l.GetBoolean(1), l.GetString(2)), ct, ("@i", listaId), ("@e", empresaId));
        return filas.Count > 0 ? filas[0] : null;
    }

    private async Task<(string Estado, decimal? Costo, Guid? CategoriaId, string Codigo, string Nombre, decimal Tasas)?> ConceptoAsync(Guid empresaId, Guid conceptoId, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            "SELECT c.estado, c.costo_referencia, c.categoria_id, c.codigo, c.nombre, " + PrecioNeto.SumaDeTasas + " FROM cat_concepto c WHERE c.id = @i AND c.empresa_id = @e",
            l => (l.GetString(0), Lectura.DecimalONulo(l, 1), Lectura.GuidONulo(l, 2), l.GetString(3), l.GetString(4), l.GetDecimal(5)), ct,
            ("@i", conceptoId), ("@e", empresaId));
        return filas.Count > 0 ? filas[0] : null;
    }

    private sealed record Abierto(Guid Id, decimal Importe, DateTimeOffset Desde);

    /// <summary>El precio sin cierre de un concepto y lista, con su fila bloqueada: dos cambios del mismo precio se ejecutan uno tras otro.</summary>
    private async Task<Abierto?> AbiertoAsync(Guid empresaId, Guid conceptoId, Guid listaId, CancellationToken ct) =>
        await sql.PrimeroAsync(
            "SELECT id, importe, vigente_desde FROM cat_precio WHERE empresa_id = @e AND concepto_id = @c AND lista_precio_id = @l AND abierto = 1 FOR UPDATE",
            l => new Abierto(l.GetGuid(0), l.GetDecimal(1), ComandosSql.Fecha(l, 2)), ct, ("@e", empresaId), ("@c", conceptoId), ("@l", listaId));

    private async Task<decimal?> MargenMinimoAsync(Guid empresaId, Guid conceptoId, Guid? categoriaId, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            "SELECT porcentaje FROM cat_margen_minimo WHERE empresa_id = @e AND (concepto_id = @c OR (@k IS NOT NULL AND categoria_id = @k)) ORDER BY concepto_id IS NULL LIMIT 1",
            l => l.GetDecimal(0), ct, ("@e", empresaId), ("@c", conceptoId), ("@k", categoriaId));
        return filas.Count > 0 ? filas[0] : null;
    }
}

/// <summary>
/// Contratos en proceso de precios y listas para VEN, TAL, AUT y TER (SPEC-CAT-001 §11): la misma regla de §6.1, sin pasar por HTTP, y el precio de sucursal de SPEC-CAT-002 §6
/// (IT-603). La sucursal sale de la sesión de la operación (<see cref="IContextoOperacion"/>), nunca de quien llama; sin sesión, o con la de otra empresa, el de la empresa.
/// </summary>
public sealed class PreciosEnProceso(ComandosSql sql, IContextoOperacion contexto) : IPrecios, IListasPrecio, IMargenesMinimos, ICategorias
{
    private const string SeleccionDePrecio =
        "SELECT p.id, p.concepto_id, p.lista_precio_id, p.importe, l.incluye_impuesto, l.moneda_id, p.vigente_desde, p.vigente_hasta FROM cat_precio p "
        + "JOIN cat_lista_precio l ON l.id = p.lista_precio_id AND l.empresa_id = p.empresa_id WHERE p.empresa_id = @e AND p.concepto_id = @c AND p.lista_precio_id = @l AND p.estado = 'activo' AND p.vigente_desde <= @f AND (p.vigente_hasta IS NULL OR @f < p.vigente_hasta) "
        + "ORDER BY p.vigente_desde DESC LIMIT 1";

    /// <summary>Un precio de sucursal vigente en la fecha.</summary>
    private sealed record DeSucursal(Guid Id, Guid ConceptoId, decimal Importe, DateTimeOffset Desde, DateTimeOffset? Hasta);

    private static PrecioVigente LeerPrecio(DbDataReader l) =>
        new(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetDecimal(3), l.GetBoolean(4), l.GetGuid(5), ComandosSql.Fecha(l, 6), ComandosSql.FechaONula(l, 7));

    /// <summary>La sucursal de la sesión, solo si la sesión es de la misma empresa que se consulta.</summary>
    private Guid? SucursalDe(Guid empresaId) => contexto.Sesion is { } sesion && sesion.EmpresaId == empresaId ? sesion.SucursalId : null;

    /// <summary>Las políticas activas de la lista (son pocas: una por categoría y una general). La vigencia en la fecha la decide <see cref="ReglasDePrecioDeSucursal.Aplicable"/>.</summary>
    private async Task<IReadOnlyList<PoliticaDePrecioSucursal>> PoliticasAsync(Guid empresaId, Guid listaPrecioId, CancellationToken ct) =>
        await sql.ListarAsync(
            "SELECT id, categoria_id, variacion_min_pct, variacion_max_pct, activa, vigente_desde FROM cat_politica_precio_sucursal WHERE empresa_id = @e AND lista_precio_id = @l AND activa = 1",
            l => new PoliticaDePrecioSucursal(l.GetGuid(0), Lectura.GuidONulo(l, 1), l.GetDecimal(2), l.GetDecimal(3), l.GetBoolean(4), ComandosSql.Fecha(l, 5)),
            ct, ("@e", empresaId), ("@l", listaPrecioId));

    /// <summary>Los precios de sucursal vigentes en la fecha, uno por concepto (el de vigencia más reciente, como el de la empresa).</summary>
    private async Task<Dictionary<Guid, DeSucursal>> DeSucursalAsync(
        Guid empresaId, Guid sucursalId, IReadOnlyList<Guid> conceptoIds, Guid listaPrecioId, DateTimeOffset fecha, CancellationToken ct)
    {
        var resultado = new Dictionary<Guid, DeSucursal>();
        if (conceptoIds.Count == 0)
        {
            return resultado;
        }

        var (ids, parametros) = EnLista("s", conceptoIds);
        foreach (var p in await sql.ListarAsync(
            "SELECT id, concepto_id, importe, vigente_desde, vigente_hasta FROM cat_precio_sucursal WHERE empresa_id = @e AND sucursal_id = @su AND lista_precio_id = @l AND concepto_id IN (" + ids + ") "
            + "AND estado = 'activo' AND vigente_desde <= @f AND (vigente_hasta IS NULL OR @f < vigente_hasta) ORDER BY vigente_desde DESC",
            l => new DeSucursal(l.GetGuid(0), l.GetGuid(1), l.GetDecimal(2), ComandosSql.Fecha(l, 3), ComandosSql.FechaONula(l, 4)),
            ct, [.. parametros, ("@e", empresaId), ("@su", sucursalId), ("@l", listaPrecioId), ("@f", Utiles.Truncar(fecha))]))
        {
            resultado.TryAdd(p.ConceptoId, p);
        }

        return resultado;
    }

    /// <summary>El precio que rige: el de sucursal si está dentro de la política aplicable en la fecha, si no el de la empresa (SPEC-CAT-002 §6).</summary>
    private static PrecioVigente Resolver(PrecioVigente empresa, DeSucursal? sucursal, IReadOnlyList<PoliticaDePrecioSucursal> politicas, Guid? categoriaId, DateTimeOffset fecha)
    {
        var (importe, origen) = ReglasDePrecioDeSucursal.Resolver(empresa.Importe, sucursal?.Importe, politicas, categoriaId, Utiles.Truncar(fecha));
        return origen == OrigenesDePrecio.Sucursal && sucursal is not null
            ? empresa with { PrecioId = sucursal.Id, Importe = importe, VigenteDesde = sucursal.Desde, VigenteHasta = sucursal.Hasta, Origen = OrigenesDePrecio.Sucursal }
            : empresa with { Origen = OrigenesDePrecio.Empresa };
    }

    public Task<PrecioVigente?> VigenteAsync(Guid empresaId, Guid conceptoId, Guid listaPrecioId, DateTimeOffset fecha, CancellationToken cancelacion) =>
        VigenteAsync(empresaId, conceptoId, listaPrecioId, fecha, null, cancelacion);

    /// <summary>La consulta individual. La categoría (para elegir la política) se pide solo si hay precio de sucursal, salvo que quien llama ya la tenga.</summary>
    private async Task<PrecioVigente?> VigenteAsync(
        Guid empresaId, Guid conceptoId, Guid listaPrecioId, DateTimeOffset fecha, (Guid? Id, bool Conocida)? categoria, CancellationToken cancelacion)
    {
        var empresa = await sql.PrimeroAsync(
            SeleccionDePrecio, LeerPrecio, cancelacion, ("@e", empresaId), ("@c", conceptoId), ("@l", listaPrecioId), ("@f", Utiles.Truncar(fecha)));
        if (empresa is null)
        {
            return null;
        }

        if (SucursalDe(empresaId) is not { } sucursalId)
        {
            return empresa with { Origen = OrigenesDePrecio.Empresa };
        }

        var politicas = await PoliticasAsync(empresaId, listaPrecioId, cancelacion);
        if (politicas.Count == 0 || (await DeSucursalAsync(empresaId, sucursalId, [conceptoId], listaPrecioId, fecha, cancelacion)).GetValueOrDefault(conceptoId) is not { } deSucursal)
        {
            return empresa with { Origen = OrigenesDePrecio.Empresa };
        }

        var categoriaId = categoria is { Conocida: true } c
            ? c.Id
            : (await sql.ListarAsync(
                "SELECT categoria_id FROM cat_concepto WHERE id = @c AND empresa_id = @e", l => Lectura.GuidONulo(l, 0), cancelacion, ("@c", conceptoId), ("@e", empresaId))) is [var fila, ..] ? fila : null;
        return Resolver(empresa, deSucursal, politicas, categoriaId, fecha);
    }

    public async Task<CopiaDeLoVendido?> CopiaParaLaLineaAsync(Guid empresaId, Guid conceptoId, Guid listaPrecioId, DateTimeOffset fecha, CancellationToken cancelacion)
    {
        var filas = await sql.ListarAsync(
            "SELECT c.tipo, c.codigo, c.nombre, c.unidad_medida_id, c.maneja_existencias, u.clave, u.nombre, c.categoria_id, k.nombre, m.nombre FROM cat_concepto c "
            + "JOIN cat_unidad_medida u ON u.id = c.unidad_medida_id AND u.empresa_id = c.empresa_id "
            + "LEFT JOIN cat_categoria k ON k.id = c.categoria_id AND k.empresa_id = c.empresa_id LEFT JOIN cat_marca m ON m.id = c.marca_id AND m.empresa_id = c.empresa_id "
            + "WHERE c.id = @i AND c.empresa_id = @e AND c.estado <> 'inactivo'",
            l => (Tipo: l.GetString(0), Codigo: l.GetString(1), Nombre: l.GetString(2), Unidad: l.GetGuid(3), Existencias: l.GetBoolean(4), UnidadClave: l.GetString(5), UnidadNombre: l.GetString(6),
                CategoriaId: Lectura.GuidONulo(l, 7), Categoria: Lectura.TextoONulo(l, 8), Marca: Lectura.TextoONulo(l, 9)),
            cancelacion, ("@i", conceptoId), ("@e", empresaId));
        if (filas.Count == 0 || await VigenteAsync(empresaId, conceptoId, listaPrecioId, fecha, (filas[0].CategoriaId, true), cancelacion) is not { } precio)
        {
            return null;
        }

        var concepto = filas[0];
        var impuestos = await sql.ListarAsync(
            "SELECT i.id, i.clave, i.nombre, i.tasa FROM cat_concepto_impuesto ci JOIN cat_impuesto i ON i.id = ci.impuesto_id AND i.empresa_id = ci.empresa_id WHERE ci.concepto_id = @c AND ci.empresa_id = @e AND i.activo = 1 ORDER BY i.clave",
            l => new ImpuestoDeConcepto(l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetDecimal(3)), cancelacion, ("@c", conceptoId), ("@e", empresaId));
        return new CopiaDeLoVendido(
            conceptoId, concepto.Tipo, concepto.Codigo, concepto.Nombre, concepto.Unidad, concepto.Existencias, precio, impuestos, concepto.UnidadClave, concepto.UnidadNombre,
            concepto.CategoriaId, concepto.Categoria, concepto.Marca);
    }

    /// <summary>Tope de identificadores por consulta, para no rebasar el límite de parámetros.</summary>
    private const int TamanoDeLote = 200;

    private static (string Lista, (string, object?)[] Parametros) EnLista(string prefijo, IReadOnlyList<Guid> ids) =>
        (string.Join(",", ids.Select((_, i) => $"@{prefijo}{i}")), [.. ids.Select((id, i) => ($"@{prefijo}{i}", (object?)id))]);

    public async Task<IReadOnlyDictionary<Guid, CopiaDeLoVendido>> CopiasParaLasLineasAsync(
        Guid empresaId, IReadOnlyCollection<Guid> conceptoIds, Guid listaPrecioId, DateTimeOffset fecha, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(conceptoIds);
        var resultado = new Dictionary<Guid, CopiaDeLoVendido>();
        // La sucursal y sus políticas, una vez por llamada; sin política activa en la lista no se consultan precios de sucursal (nunca aplicarían).
        var sucursalId = SucursalDe(empresaId);
        var politicas = sucursalId is null ? [] : await PoliticasAsync(empresaId, listaPrecioId, cancelacion);
        foreach (var lote in conceptoIds.Distinct().Chunk(TamanoDeLote))
        {
            var (ids, parametros) = EnLista("i", lote);
            var conceptos = (await sql.ListarAsync(
                "SELECT c.id, c.tipo, c.codigo, c.nombre, c.unidad_medida_id, c.maneja_existencias, u.clave, u.nombre, c.categoria_id, k.nombre, m.nombre FROM cat_concepto c "
                + "JOIN cat_unidad_medida u ON u.id = c.unidad_medida_id AND u.empresa_id = c.empresa_id "
                + "LEFT JOIN cat_categoria k ON k.id = c.categoria_id AND k.empresa_id = c.empresa_id LEFT JOIN cat_marca m ON m.id = c.marca_id AND m.empresa_id = c.empresa_id "
                + $"WHERE c.id IN ({ids}) AND c.empresa_id = @e AND c.estado <> 'inactivo'",
                l => (Id: l.GetGuid(0), Tipo: l.GetString(1), Codigo: l.GetString(2), Nombre: l.GetString(3), Unidad: l.GetGuid(4), Existencias: l.GetBoolean(5), UnidadClave: l.GetString(6), UnidadNombre: l.GetString(7),
                    CategoriaId: Lectura.GuidONulo(l, 8), Categoria: Lectura.TextoONulo(l, 9), Marca: Lectura.TextoONulo(l, 10)),
                cancelacion, [.. parametros, ("@e", empresaId)])).ToDictionary(c => c.Id);
            if (conceptos.Count == 0)
            {
                continue;
            }

            // Un solo precio por concepto: el de vigencia más reciente que contiene la fecha, como el LIMIT 1 de la consulta individual.
            var (idsP, parametrosP) = EnLista("i", [.. conceptos.Keys]);
            var preciosDe = new Dictionary<Guid, PrecioVigente>();
            foreach (var p in await sql.ListarAsync(
                "SELECT p.id, p.concepto_id, p.lista_precio_id, p.importe, l.incluye_impuesto, l.moneda_id, p.vigente_desde, p.vigente_hasta FROM cat_precio p "
                + "JOIN cat_lista_precio l ON l.id = p.lista_precio_id AND l.empresa_id = p.empresa_id WHERE p.empresa_id = @e AND p.concepto_id IN (" + idsP + ") AND p.lista_precio_id = @l AND p.estado = 'activo' "
                + "AND p.vigente_desde <= @f AND (p.vigente_hasta IS NULL OR @f < p.vigente_hasta) ORDER BY p.vigente_desde DESC",
                LeerPrecio, cancelacion, [.. parametrosP, ("@e", empresaId), ("@l", listaPrecioId), ("@f", Utiles.Truncar(fecha))]))
            {
                preciosDe.TryAdd(p.ConceptoId, p);
            }

            if (preciosDe.Count == 0)
            {
                continue;
            }

            var deSucursal = sucursalId is { } s && politicas.Count > 0
                ? await DeSucursalAsync(empresaId, s, [.. preciosDe.Keys], listaPrecioId, fecha, cancelacion)
                : [];
            var (idsI, parametrosI) = EnLista("i", [.. preciosDe.Keys]);
            var impuestosDe = (await sql.ListarAsync(
                "SELECT ci.concepto_id, i.id, i.clave, i.nombre, i.tasa FROM cat_concepto_impuesto ci JOIN cat_impuesto i ON i.id = ci.impuesto_id AND i.empresa_id = ci.empresa_id "
                + "WHERE ci.concepto_id IN (" + idsI + ") AND ci.empresa_id = @e AND i.activo = 1 ORDER BY i.clave",
                l => (Concepto: l.GetGuid(0), Impuesto: new ImpuestoDeConcepto(l.GetGuid(1), l.GetString(2), l.GetString(3), l.GetDecimal(4))), cancelacion, [.. parametrosI, ("@e", empresaId)]))
                .GroupBy(x => x.Concepto).ToDictionary(g => g.Key, g => (IReadOnlyList<ImpuestoDeConcepto>)[.. g.Select(x => x.Impuesto)]);
            foreach (var (id, deEmpresa) in preciosDe)
            {
                var c = conceptos[id];
                var precio = Resolver(deEmpresa, deSucursal.GetValueOrDefault(id), politicas, c.CategoriaId, fecha);
                resultado[id] = new CopiaDeLoVendido(
                    id, c.Tipo, c.Codigo, c.Nombre, c.Unidad, c.Existencias, precio, impuestosDe.GetValueOrDefault(id, []), c.UnidadClave, c.UnidadNombre, c.CategoriaId, c.Categoria, c.Marca);
            }
        }

        return resultado;
    }

    public async Task<IReadOnlyDictionary<Guid, decimal?>> MinimosAsync(Guid empresaId, IReadOnlyCollection<ConceptoConCategoria> conceptos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(conceptos);
        var resultado = new Dictionary<Guid, decimal?>();
        foreach (var lote in conceptos.DistinctBy(c => c.ConceptoId).Chunk(TamanoDeLote))
        {
            var (idsC, parametrosC) = EnLista("c", [.. lote.Select(c => c.ConceptoId)]);
            var categorias = lote.Where(c => c.CategoriaId is not null).Select(c => c.CategoriaId!.Value).Distinct().ToList();
            var (idsK, parametrosK) = EnLista("k", categorias);
            var filtro = categorias.Count > 0 ? $"(concepto_id IN ({idsC}) OR categoria_id IN ({idsK}))" : $"concepto_id IN ({idsC})";
            var filas = await sql.ListarAsync(
                $"SELECT concepto_id, categoria_id, porcentaje FROM cat_margen_minimo WHERE empresa_id = @e AND {filtro}",
                l => (Concepto: Lectura.GuidONulo(l, 0), Categoria: Lectura.GuidONulo(l, 1), Porcentaje: l.GetDecimal(2)), cancelacion, [.. parametrosC, .. parametrosK, ("@e", empresaId)]);
            foreach (var c in lote)
            {
                // El del concepto gana al de su categoría, como el ORDER BY concepto_id IS NULL de la consulta individual.
                resultado[c.ConceptoId] =
                    filas.Where(f => f.Concepto == c.ConceptoId).Select(f => (decimal?)f.Porcentaje).FirstOrDefault()
                    ?? (c.CategoriaId is { } k ? filas.Where(f => f.Concepto is null && f.Categoria == k).Select(f => (decimal?)f.Porcentaje).FirstOrDefault() : null);
            }
        }

        return resultado;
    }

    /// <summary>El margen del concepto y, si no tiene, el de su categoría (FR-CAT-011).</summary>
    public async Task<decimal?> MinimoAsync(Guid empresaId, Guid conceptoId, Guid? categoriaId, CancellationToken cancelacion)
    {
        var filas = await sql.ListarAsync(
            "SELECT porcentaje FROM cat_margen_minimo WHERE empresa_id = @e AND (concepto_id = @c OR (@k IS NOT NULL AND categoria_id = @k)) ORDER BY concepto_id IS NULL LIMIT 1",
            l => l.GetDecimal(0), cancelacion, ("@e", empresaId), ("@c", conceptoId), ("@k", categoriaId));
        return filas.Count > 0 ? filas[0] : null;
    }

    async Task<bool> ICategorias.ExisteActivaAsync(Guid empresaId, Guid categoriaId, CancellationToken cancelacion) =>
        await sql.ContarAsync("SELECT COUNT(*) FROM cat_categoria WHERE id = @i AND empresa_id = @e AND activo = 1", cancelacion, ("@i", categoriaId), ("@e", empresaId)) > 0;

    public async Task<bool> ExisteActivaAsync(Guid empresaId, Guid listaPrecioId, CancellationToken cancelacion) =>
        await sql.ContarAsync("SELECT COUNT(*) FROM cat_lista_precio WHERE id = @i AND empresa_id = @e AND activa = 1", cancelacion, ("@i", listaPrecioId), ("@e", empresaId)) > 0;

    public async Task<ListaDePrecioResumen?> ObtenerActivaAsync(Guid empresaId, Guid listaPrecioId, CancellationToken cancelacion) =>
        await sql.PrimeroAsync(
            "SELECT id, nombre, moneda_id, incluye_impuesto FROM cat_lista_precio WHERE id = @i AND empresa_id = @e AND activa = 1",
            // En E1 la única moneda es MXN (DEC-116 punto 2); cualquier otra se devuelve por su identificador, sin leer tablas de CORE.
            l => new ListaDePrecioResumen(l.GetGuid(0), l.GetString(1), l.GetGuid(2) == MonedasDeCatalogo.Mxn ? "MXN" : l.GetGuid(2).ToString(), l.GetBoolean(3)), cancelacion, ("@i", listaPrecioId), ("@e", empresaId));
}
