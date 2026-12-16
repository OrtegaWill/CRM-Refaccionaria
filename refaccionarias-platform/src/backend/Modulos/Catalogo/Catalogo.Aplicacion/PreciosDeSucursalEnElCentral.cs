using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;

namespace Plataforma.Catalogo.Aplicacion;

/// <summary>
/// Un precio de sucursal tal como lo conoce el central por <c>cat.precio_sucursal.cambiado</c> (SPEC-CAT-002 §5 «Desde el portal central», DV2-10; IT-703).
/// <see cref="ConocidoEn"/> es <c>COALESCE(actualizado_en, creado_en)</c> de la copia del central. Sin costo.
/// </summary>
public sealed record PrecioDeSucursalConocidoDto(
    Guid Id,
    Guid SucursalId,
    Guid ConceptoId,
    Guid ListaPrecioId,
    decimal Importe,
    DateTimeOffset VigenteDesde,
    DateTimeOffset? VigenteHasta,
    string Estado,
    string Motivo,
    ConceptoDePrecioDto Concepto,
    DateTimeOffset ConocidoEn);

/// <summary>Nombre de una lista de precios para el portal (IT-703 D2). Sin moneda, impuesto ni costo.</summary>
public sealed record ListaDePrecioDelPortalDto(Guid Id, string Nombre, bool Activa);

/// <summary>Nombre de una categoría para el portal (IT-703 D2).</summary>
public sealed record CategoriaDelPortalDto(Guid Id, string Nombre, Guid? PadreId);

/// <summary>Cuerpo <c>{ datos: [...] }</c> de las listas de nombres del portal.</summary>
public sealed record DatosDelPortal<T>(IReadOnlyList<T> Datos);

/// <summary>
/// Lecturas del portal central sobre precios de sucursal, listas y categorías (SPEC-CAT-002 §5 y §6; SPEC-SYN-003 §6; IT-703). Solo lee: no escribe, no publica
/// eventos ni bitácora. La empresa y la sucursal llegan ya cruzadas con el alcance de la sesión del portal (lo hace la ruta); aquí toda consulta filtra por
/// empresa y, los precios, por sucursal. «Fuera de política» usa la misma regla que la sucursal (<see cref="AdministrarPreciosDeSucursal"/>), sobre las tablas
/// del central: la política y los precios del borrador (D1).
/// </summary>
public static class PreciosDeSucursalEnElCentral
{
    /// <summary>Abiertos y programados (activos que no han cerrado), por código del concepto, inicio e id. Los cancelados y los ya cerrados no salen.</summary>
    public static async Task<PaginaDeDatos<PrecioDeSucursalConocidoDto>> ListarAsync(
        ComandosSql sql, IReloj reloj, Guid empresa, Guid sucursal, Guid? conceptoId, Guid? listaId, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(reloj);
        ArgumentNullException.ThrowIfNull(pagina);
        const string Filtro =
            " FROM cat_precio_sucursal ps JOIN cat_concepto c ON c.id = ps.concepto_id AND c.empresa_id = ps.empresa_id"
            + " WHERE ps.empresa_id = @e AND ps.sucursal_id = @s AND ps.estado = 'activo' AND (ps.vigente_hasta IS NULL OR ps.vigente_hasta > @ahora)"
            + " AND (@c IS NULL OR ps.concepto_id = @c) AND (@l IS NULL OR ps.lista_precio_id = @l)";
        var p = new (string, object?)[] { ("@e", empresa), ("@s", sucursal), ("@ahora", Utiles.Truncar(reloj.Ahora)), ("@c", conceptoId), ("@l", listaId) };
        var total = (int)await sql.ContarAsync("SELECT COUNT(*)" + Filtro, cancelacion, p);
        var datos = await sql.ListarAsync(
            "SELECT ps.id, ps.sucursal_id, ps.concepto_id, ps.lista_precio_id, ps.importe, ps.vigente_desde, ps.vigente_hasta, ps.estado, ps.motivo, c.codigo, c.nombre, "
            + "COALESCE(ps.actualizado_en, ps.creado_en)" + Filtro + " ORDER BY c.codigo, ps.vigente_desde, ps.id LIMIT @t OFFSET @o",
            l => new PrecioDeSucursalConocidoDto(
                l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetGuid(3), l.GetDecimal(4), ComandosSql.Fecha(l, 5), ComandosSql.FechaONula(l, 6), l.GetString(7), l.GetString(8),
                new ConceptoDePrecioDto(l.GetString(9), l.GetString(10)), ComandosSql.Fecha(l, 11)),
            cancelacion,
            [.. p, ("@t", pagina.Tamano), ("@o", pagina.Saltar)]);
        return new PaginaDeDatos<PrecioDeSucursalConocidoDto>(datos, pagina.Pagina, pagina.Tamano, total);
    }

    /// <summary>Los que no se aplicarían, con la misma regla y la misma forma que <c>GET /cat/precios-sucursal/fuera-de-politica</c> de la sucursal.</summary>
    public static Task<PaginaDeDatos<PrecioFueraDePoliticaDto>> FueraDePoliticaAsync(
        ComandosSql sql, IReloj reloj, Guid empresa, Guid sucursal, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        return AdministrarPreciosDeSucursal.FueraDePoliticaAsync(sql, empresa, sucursal, reloj.Ahora, pagina, cancelacion);
    }

    /// <summary>Listas de precios de la empresa (activas e inactivas), por nombre e id.</summary>
    public static async Task<DatosDelPortal<ListaDePrecioDelPortalDto>> ListasAsync(ComandosSql sql, Guid empresa, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sql);
        return new DatosDelPortal<ListaDePrecioDelPortalDto>(await sql.ListarAsync(
            "SELECT id, nombre, activa FROM cat_lista_precio WHERE empresa_id = @e ORDER BY nombre, id",
            l => new ListaDePrecioDelPortalDto(l.GetGuid(0), l.GetString(1), l.GetBoolean(2)), cancelacion, ("@e", empresa)));
    }

    /// <summary>Categorías de la empresa, por nombre e id.</summary>
    public static async Task<DatosDelPortal<CategoriaDelPortalDto>> CategoriasAsync(ComandosSql sql, Guid empresa, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sql);
        return new DatosDelPortal<CategoriaDelPortalDto>(await sql.ListarAsync(
            "SELECT id, nombre, padre_id FROM cat_categoria WHERE empresa_id = @e ORDER BY nombre, id",
            l => new CategoriaDelPortalDto(l.GetGuid(0), l.GetString(1), Lectura.GuidONulo(l, 2)), cancelacion, ("@e", empresa)));
    }
}
