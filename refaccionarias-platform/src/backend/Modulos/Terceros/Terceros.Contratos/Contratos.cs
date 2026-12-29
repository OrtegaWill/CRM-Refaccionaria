using Plataforma.Compartido;

namespace Plataforma.Terceros.Contratos;

/// <summary>Un tercero tal como lo ven los módulos que lo consultan por contrato en proceso (SPEC-TER-001 §11).</summary>
public sealed record TerceroResumen(
    Guid Id,
    string Nombre,
    string Estado,
    bool BloqueadoVentas,
    bool BloqueadoCompras,
    bool EsPublicoGeneral,
    IReadOnlyList<string> Roles);

/// <summary>
/// Condiciones comerciales de un cliente. El descuento es un dato: que gane el mayor de los descuentos de una línea y que no se sumen
/// lo decide VEN (regla dura 7). El tope es un porcentaje (DEC-116 punto 11). <c>ExigeUnidad</c>: VEN no confirma una venta del cliente sin unidad (SPEC-VEN-004 §7).
/// </summary>
public sealed record CondicionesDeCliente(
    Guid TerceroId,
    Guid? ListaPrecioId,
    decimal? DescuentoPorcentaje,
    DateTimeOffset? DescuentoDesde,
    DateTimeOffset? DescuentoHasta,
    decimal? DescuentoTope,
    Guid? VendedorId,
    bool ExigeUnidad = false);

/// <summary>
/// Terceros para VEN, COM, FIN, CRM y TAL. Un tercero de otra empresa devuelve nulo, igual que uno inexistente. VEN consulta aquí el
/// bloqueo y rechaza la venta con su propio código; TER no conoce las ventas.
/// </summary>
public interface ITerceros
{
    Task<TerceroResumen?> ObtenerAsync(Guid empresaId, Guid terceroId, CancellationToken cancelacion);

    /// <summary>El cliente «público en general» de la empresa (BR-TER-005); lo crea la primera vez que se pide si aún no existe.</summary>
    Task<TerceroResumen> PublicoEnGeneralAsync(Guid empresaId, CancellationToken cancelacion);

    /// <summary>Las condiciones de cliente; nulo si el tercero no existe, no es cliente o no tiene condiciones guardadas.</summary>
    Task<CondicionesDeCliente?> CondicionesDeClienteAsync(Guid empresaId, Guid terceroId, CancellationToken cancelacion);

    /// <summary>
    /// Los nombres de varios terceros en un lote (SPEC-REP-001 §2.5). Solo trae los de la empresa: un identificador inexistente o de otra empresa no aparece en el resultado; los repetidos cuentan una vez.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, string>> NombresAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken cancelacion);

    /// <summary>
    /// Los terceros de la empresa por su clave externa (SPEC-FIN-001 §14.4; SPEC-TER-001 §14.5), en lote y sin bloqueo. La comparación no distingue
    /// mayúsculas. El diccionario usa la clave pedida; las que no existen (o son de otra empresa) no aparecen.
    /// </summary>
    Task<IReadOnlyDictionary<string, TerceroResumen>> BuscarPorClavesExternasAsync(Guid empresaId, IReadOnlyCollection<string> claves, CancellationToken cancelacion);
}

/// <summary>Una unidad tal como la ven TAL y AUT (que le agrega los datos del vehículo con la misma llave, DEC-054).</summary>
public sealed record UnidadResumen(
    Guid Id,
    Guid TipoUnidadId,
    string Identificador,
    string Descripcion,
    string MedidaUso,
    decimal? LecturaUso,
    string Estado,
    Guid PropietarioActualId);

public interface IUnidades
{
    Task<UnidadResumen?> ObtenerAsync(Guid empresaId, Guid unidadId, CancellationToken cancelacion);

    /// <summary>
    /// La última lectura de uso de varias unidades en un lote: para cada una, lo mismo que la de <see cref="ObtenerAsync"/>. No aparecen las inexistentes, las de otra empresa ni las que no
    /// tienen propietario vigente; una sin lectura aparece con nulo. Los repetidos cuentan una vez, una lista vacía no consulta y el diccionario no tiene orden.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, decimal?>> LecturasAsync(Guid empresaId, IReadOnlyCollection<Guid> unidadIds, CancellationToken cancelacion);

    /// <summary>El propietario de la unidad en una fecha, según el historial; nulo si no tenía. Las órdenes anteriores conservan su cliente original.</summary>
    Task<Guid?> PropietarioEnAsync(Guid empresaId, Guid unidadId, DateTimeOffset fecha, CancellationToken cancelacion);

    /// <summary>
    /// Registra la lectura de uso de la unidad y devuelve la que queda guardada. Va en la transacción de quien llama (si no hay una, abre la suya) y usa su
    /// sesión: una empresa distinta a la de la sesión no tiene la unidad. Una lectura menor que la guardada sin <paramref name="permitirMenor"/> devuelve la
    /// actual y no cambia nada, igual que una igual. Quien llama decide cuándo se permite una menor. Un cambio sube la versión, queda en bitácora y publica
    /// <c>ter.unidad.actualizada</c>.
    /// </summary>
    Task<Resultado<decimal>> RegistrarLecturaAsync(Guid empresaId, Guid unidadId, decimal lectura, bool permitirMenor, CancellationToken cancelacion);
}

/// <summary>Un renglón de la vista única de un tercero. TER no lo interpreta: cada módulo lo llena (SPEC-TER-001 §5.1).</summary>
public sealed record ElementoDeHistorial(string Tipo, Guid Id, string? Folio, DateTimeOffset Fecha, string Resumen, decimal? Importe, string Estado);

public sealed record PaginaDeSeccion(int Total, IReadOnlyList<ElementoDeHistorial> Elementos);

/// <summary>
/// Sección de la vista única (<c>GET /ter/terceros/{id}/historial</c>) que aporta un módulo (VEN, FIN, FIS, CRM, TAL). Se pide solo a los
/// módulos habilitados y al usuario que tiene <see cref="PermisoRequerido"/>; un módulo ausente no aporta sección.
/// </summary>
public interface ISeccionHistorialTercero
{
    string Modulo { get; }

    string Titulo { get; }

    string PermisoRequerido { get; }

    Task<PaginaDeSeccion> ObtenerAsync(Guid empresaId, Guid terceroId, DateTimeOffset? desde, DateTimeOffset? hasta, int pagina, int tamano, CancellationToken cancelacion);
}

/// <summary>
/// Valores genéricos del identificador fiscal (por ejemplo el de público en general), que aporta la localización fiscal (FIS). TER no
/// decide cuáles son: sin una implementación registrada, ninguno es genérico y todos son únicos por empresa (DEC-115 punto 8).
/// </summary>
public interface IIdentificadoresGenericos
{
    bool EsGenerico(string identificadorFiscal);
}
