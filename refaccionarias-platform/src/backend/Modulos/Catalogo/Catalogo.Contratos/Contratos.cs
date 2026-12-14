namespace Plataforma.Catalogo.Contratos;

/// <summary>
/// Un concepto tal como lo ven los módulos que lo consultan por contrato en proceso (SPEC-CAT-001 §11). Tipo: <c>producto</c>,
/// <c>servicio</c> o <c>concepto</c>. Estado: <c>activo</c>, <c>descontinuado</c>, <c>sustituido</c> o <c>inactivo</c>. Quien expone el costo
/// de referencia por HTTP exige <c>cat.costo.consultar</c>; este contrato es de proceso a proceso.
/// </summary>
public sealed record ConceptoResumen(
    Guid Id,
    string Tipo,
    string Codigo,
    string Nombre,
    string Estado,
    bool ManejaExistencias,
    Guid UnidadMedidaId,
    Guid? SustitutoId,
    decimal? CostoReferencia,
    Guid? CategoriaId = null,
    Guid? MarcaId = null,
    string? UnidadClave = null,
    string? UnidadNombre = null,
    string? MarcaNombre = null,
    string? CategoriaNombre = null);

/// <summary>Conceptos de la empresa. Una empresa distinta a la del concepto devuelve nulo, igual que un concepto inexistente.</summary>
public interface IConceptos
{
    Task<ConceptoResumen?> ObtenerAsync(Guid empresaId, Guid conceptoId, CancellationToken cancelacion);

    /// <summary>Concepto cuyo código interno, de barras o secundario es exactamente <paramref name="codigo"/>.</summary>
    Task<ConceptoResumen?> BuscarPorCodigoAsync(Guid empresaId, string codigo, CancellationToken cancelacion);

    /// <summary>Los conceptos de la empresa con esos identificadores, en una consulta (INV muestra código y nombre sin leer las tablas de CAT). Un identificador ajeno o inexistente no aparece.</summary>
    Task<IReadOnlyDictionary<Guid, ConceptoResumen>> ObtenerVariosAsync(Guid empresaId, IReadOnlyCollection<Guid> conceptoIds, CancellationToken cancelacion);

    /// <summary>
    /// Identificadores de los conceptos de la empresa cuyo código, código de barras o nombre contiene <paramref name="texto"/>, o que son de la categoría exacta, hasta
    /// <paramref name="limite"/> (ordenados por código). Sin texto ni categoría devuelve todos hasta el límite. Es el filtro de INV para <c>q</c> y <c>categoriaId</c>.
    /// </summary>
    Task<IReadOnlyList<Guid>> BuscarIdsAsync(Guid empresaId, string? texto, Guid? categoriaId, int limite, CancellationToken cancelacion);

    /// <summary>
    /// Identificadores de los conceptos de la empresa cuyo <b>nombre o descripción</b> contienen todas las palabras de <paramref name="texto"/>, en cualquier orden (índice de
    /// texto completo; prefijo en las de tres letras o más), por relevancia y hasta <paramref name="limite"/>. No mira códigos. Un texto sin letras ni números no devuelve nada.
    /// Es la búsqueda «por texto» de AUT (SPEC-AUT-001 §5.1); <see cref="BuscarIdsAsync"/> no usa la descripción.
    /// </summary>
    Task<IReadOnlyList<Guid>> BuscarIdsPorTextoAsync(Guid empresaId, string texto, int limite, CancellationToken cancelacion);

    /// <summary>
    /// Los impuestos vigentes (activos) de cada concepto, ordenados por clave, tenga o no precio de lista. Un concepto de la empresa sin impuestos
    /// aparece con la lista vacía; un identificador ajeno o inexistente no aparece.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<ImpuestoDeConcepto>>> ImpuestosAsync(Guid empresaId, IReadOnlyCollection<Guid> conceptoIds, CancellationToken cancelacion);
}

/// <summary>Lo propio de un servicio: su precio mínimo, en la misma forma en que la empresa captura sus precios (con o sin impuesto), y su duración estimada.</summary>
public sealed record ServicioConsultado(Guid ConceptoId, decimal? PrecioMinimo, int? DuracionEstimadaMinutos);

/// <summary>Datos de los conceptos de tipo servicio, para quien los cotiza o programa.</summary>
public interface IServicios
{
    /// <summary>
    /// Por identificador de concepto, los que son servicios de la empresa; sin datos capturados vienen en nulo. Un identificador ajeno, inexistente
    /// o de un concepto que no es servicio no aparece.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, ServicioConsultado>> ObtenerVariosAsync(Guid empresaId, IReadOnlyCollection<Guid> conceptoIds, CancellationToken cancelacion);
}

/// <summary>Equivalencias generales entre conceptos (FR-CAT-015), para quien necesita saber si uno puede sustituir a otro.</summary>
public interface IEquivalencias
{
    /// <summary>
    /// Si <paramref name="conceptoId"/> se puede sustituir por <paramref name="equivalenteId"/>: hay una equivalencia activa que el primero declara
    /// hacia el segundo (en cualquier dirección) o una bidireccional declarada al revés (BR-AUT-004). No es transitiva; de otra empresa, falso.
    /// </summary>
    Task<bool> SonEquivalentesAsync(Guid empresaId, Guid conceptoId, Guid equivalenteId, CancellationToken cancelacion);
}

/// <summary>
/// El precio de un concepto en una lista, vigente en una fecha (§6.1). <see cref="Origen"/> dice de dónde salió (SPEC-CAT-002 §5; IT-603): <c>empresa</c> o <c>sucursal</c>
/// (ver <see cref="OrigenesDePrecio"/>). Nulo cuando no lo resolvió el catálogo (una copia firme o un precio convenido sin precio de lista): no se inventa.
/// </summary>
public sealed record PrecioVigente(
    Guid PrecioId,
    Guid ConceptoId,
    Guid ListaPrecioId,
    decimal Importe,
    bool ImpuestoIncluido,
    Guid MonedaId,
    DateTimeOffset VigenteDesde,
    DateTimeOffset? VigenteHasta,
    string? Origen = null);

/// <summary>Los valores de <see cref="PrecioVigente.Origen"/> (SPEC-CAT-002 §5).</summary>
public static class OrigenesDePrecio
{
    public const string Empresa = "empresa";
    public const string Sucursal = "sucursal";
}

/// <summary>Un impuesto aplicado a un concepto, con su tasa en porcentaje.</summary>
public sealed record ImpuestoDeConcepto(Guid Id, string Clave, string Nombre, decimal Tasa);

/// <summary>
/// Lo que una línea de venta o de orden guarda como copia de lo vendido (BR-VEN-007): el concepto y el precio tal como estaban en la fecha
/// de la operación. Un cambio de precio posterior no toca esta copia (BR-CAT-002). Trae la unidad (clave y nombre), la categoría y la marca
/// tal como estaban al vender (SC-015, DEC-143 punto 2): quien vende las copia a su línea y no vuelve a preguntarlas.
/// </summary>
public sealed record CopiaDeLoVendido(
    Guid ConceptoId,
    string Tipo,
    string Codigo,
    string Nombre,
    Guid UnidadMedidaId,
    bool ManejaExistencias,
    PrecioVigente Precio,
    IReadOnlyList<ImpuestoDeConcepto> Impuestos,
    string UnidadClave,
    string UnidadNombre,
    Guid? CategoriaId,
    string? CategoriaNombre,
    string? MarcaNombre);

/// <summary>
/// Precio vigente por lista y copia de lo vendido, para VEN, TAL y AUT (no pasan por HTTP). La regla es la de SPEC-CAT-001 §6.1 (el registro activo cuya vigencia contiene la
/// fecha, con el cierre excluido; sin registro, nulo) más la de SPEC-CAT-002 §6: con una sesión de la misma empresa, el precio de la sucursal de la sesión vigente en la fecha se
/// usa si está dentro de la política aplicable en esa fecha (rango sobre el precio de la empresa de esa fecha); si no, el de la empresa. Sin precio de empresa, nulo aunque haya
/// precio de sucursal. Sin sesión, siempre el de la empresa. La consulta individual y la de lote resuelven igual.
/// </summary>
public interface IPrecios
{
    Task<PrecioVigente?> VigenteAsync(Guid empresaId, Guid conceptoId, Guid listaPrecioId, DateTimeOffset fecha, CancellationToken cancelacion);

    /// <summary>La copia que debe guardar la línea; nula si el concepto no existe, está inactivo o no tiene precio vigente en la lista.</summary>
    Task<CopiaDeLoVendido?> CopiaParaLaLineaAsync(Guid empresaId, Guid conceptoId, Guid listaPrecioId, DateTimeOffset fecha, CancellationToken cancelacion);

    /// <summary>
    /// Las copias de varios conceptos en una sola consulta por tabla (IT-384, P-12b): para cada concepto, exactamente lo que daría <see cref="CopiaParaLaLineaAsync"/>. Los conceptos
    /// que no existen, están inactivos o no tienen precio vigente en la lista no aparecen en el resultado.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, CopiaDeLoVendido>> CopiasParaLasLineasAsync(Guid empresaId, IReadOnlyCollection<Guid> conceptoIds, Guid listaPrecioId, DateTimeOffset fecha, CancellationToken cancelacion);
}

/// <summary>
/// Margen mínimo de un concepto (FR-CAT-011; SC-015), para VEN y TAL: el del concepto y, si no tiene, el de su categoría; nulo si ninguno está definido
/// (entonces no se revisa el margen). Es un porcentaje sobre el precio sin impuesto. De proceso a proceso: quien lo exponga por HTTP exige <c>cat.costo.consultar</c>.
/// </summary>
public interface IMargenesMinimos
{
    Task<decimal?> MinimoAsync(Guid empresaId, Guid conceptoId, Guid? categoriaId, CancellationToken cancelacion);

    /// <summary>El mismo mínimo para varios conceptos en una sola consulta (IT-384): una entrada por concepto recibido, nula si no tiene mínimo propio ni de su categoría.</summary>
    Task<IReadOnlyDictionary<Guid, decimal?>> MinimosAsync(Guid empresaId, IReadOnlyCollection<ConceptoConCategoria> conceptos, CancellationToken cancelacion);
}

/// <summary>Un concepto con su categoría, para pedir su margen mínimo en lote.</summary>
public sealed record ConceptoConCategoria(Guid ConceptoId, Guid? CategoriaId);

/// <summary>Categorías, para quien necesita validar una referencia (VEN valida la categoría de una regla de descuento). Una de otra empresa no existe.</summary>
public interface ICategorias
{
    Task<bool> ExisteActivaAsync(Guid empresaId, Guid categoriaId, CancellationToken cancelacion);
}

/// <summary>Listas de precios, para quien necesita validar una referencia (TER valida la lista de las condiciones de un cliente, DEC-115 punto 3).</summary>
public interface IListasPrecio
{
    Task<bool> ExisteActivaAsync(Guid empresaId, Guid listaPrecioId, CancellationToken cancelacion);

    /// <summary>La lista activa de la empresa por su identificador, o nulo si no existe, está inactiva o es de otra empresa (AUT la muestra junto a los precios).</summary>
    Task<ListaDePrecioResumen?> ObtenerActivaAsync(Guid empresaId, Guid listaPrecioId, CancellationToken cancelacion);
}

/// <summary>Una lista de precios tal como la ven los módulos que la consultan: <see cref="Moneda"/> es la clave de la moneda (por ejemplo <c>MXN</c>).</summary>
public sealed record ListaDePrecioResumen(Guid Id, string Nombre, string Moneda, bool ImpuestoIncluido);

/// <summary>Un concepto que una fuente de búsqueda aporta, con el texto que explica por qué.</summary>
public sealed record CoincidenciaDeFuente(Guid ConceptoId, string? Detalle);

/// <summary>
/// Punto de extensión de la búsqueda general (§6.3): una extensión (por ejemplo AUT) agrega sus propias fuentes al mismo resultado.
/// CAT no interpreta lo que la fuente devuelve: solo la une al resultado con el nombre de la fuente como <c>coincidencia</c>.
/// </summary>
public interface IFuenteBusqueda
{
    string Nombre { get; }

    Task<IReadOnlyList<CoincidenciaDeFuente>> BuscarAsync(Guid empresaId, string texto, int limite, CancellationToken cancelacion);
}

/// <summary>
/// Un módulo dueño de movimientos de un concepto (INV) dice si ya tiene operaciones. Sin ninguno registrado, ningún concepto tiene
/// (DEC-116 punto 7: sin cambio de unidad de medida si hay movimientos).
/// </summary>
public interface IOperacionesDeConcepto
{
    Task<bool> TieneOperacionesAsync(Guid empresaId, Guid conceptoId, CancellationToken cancelacion);
}
