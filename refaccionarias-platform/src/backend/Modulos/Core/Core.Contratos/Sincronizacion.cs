namespace Plataforma.Core.Contratos;

/// <summary>
/// Sobre de un evento entre sucursal y central (SPEC-SYN-002 §7.1): el de <c>catalogo-api.md</c> §7 más <c>epoca</c> y <c>operacionId</c>.
/// La organización la agrega el despachador a partir de la empresa. <see cref="Ocurrio"/> va en hora universal; <see cref="Datos"/> es el
/// cuerpo JSON del evento tal como lo leyó la base.
/// </summary>
public sealed record SobreDeEvento(
    Guid Id,
    string Tipo,
    int Version,
    Guid OrganizacionId,
    Guid EmpresaId,
    Guid SucursalId,
    Guid? DispositivoId,
    Guid? UsuarioId,
    Guid OperacionId,
    int Epoca,
    long Secuencia,
    DateTimeOffset Ocurrio,
    string Datos);

/// <summary>Un documento o registro que toca un evento (SPEC-SYN-002 §8.3 punto 5): su tipo (por ejemplo <c>ven.documento</c>) y su identificador.</summary>
public sealed record ReferenciaDeEvento(string Tipo, Guid Id);

/// <summary>Cómo terminó la aplicación de un evento en el central (SPEC-SYN-002 §8.3 punto 6; SC-034, T-e).</summary>
public enum TipoDeAplicacion
{
    /// <summary>Se escribió lo que dice el evento.</summary>
    Aplicado,

    /// <summary>Una referencia aún no se recibe: el evento espera.</summary>
    Falta,

    /// <summary>Una referencia es de otra empresa: el evento va a revisión.</summary>
    OtraEmpresa,

    /// <summary>Cualquier otro error: el evento va a revisión.</summary>
    Error,
}

/// <summary>Resultado de <see cref="IAplicadorDeEvento.AplicarAsync"/>: <c>Aplicado</c>, <c>Falta(ref)</c>, <c>OtraEmpresa(ref)</c> o <c>Error</c>.</summary>
public sealed record ResultadoDeAplicacion(TipoDeAplicacion Tipo, ReferenciaDeEvento? Referencia, string? Detalle)
{
    public static ResultadoDeAplicacion Aplicado { get; } = new(TipoDeAplicacion.Aplicado, null, null);

    public static ResultadoDeAplicacion Falta(ReferenciaDeEvento referencia) => new(TipoDeAplicacion.Falta, referencia, null);

    public static ResultadoDeAplicacion OtraEmpresa(ReferenciaDeEvento referencia) => new(TipoDeAplicacion.OtraEmpresa, referencia, null);

    public static ResultadoDeAplicacion Error(string detalle) => new(TipoDeAplicacion.Error, null, detalle);
}

/// <summary>
/// Escribe en el central lo que dice un evento (SPEC-SYN-002 §7.2). Lo implementa el módulo dueño del evento y corre en la transacción que
/// abre SYN; en el central la aplicación no publica eventos nuevos (no hay eco).
/// </summary>
public interface IAplicadorDeEvento
{
    /// <summary>Los tipos de evento que aplica.</summary>
    IReadOnlyList<string> Tipos { get; }

    /// <summary>Las versiones del cuerpo que sabe aplicar.</summary>
    IReadOnlyList<int> Versiones { get; }

    /// <summary>Los documentos o registros que toca la operación del evento (§8.3 punto 5).</summary>
    IReadOnlyList<ReferenciaDeEvento> Claves(SobreDeEvento sobre);

    Task<ResultadoDeAplicacion> AplicarAsync(SobreDeEvento sobre, CancellationToken cancelacion);
}

/// <summary>Lleva el cuerpo de un evento de una versión vieja a la siguiente (SPEC-SYN-002 §7.2, §9.2). Lo implementa el módulo dueño.</summary>
public interface IConversorDeEvento
{
    string Tipo { get; }

    /// <summary>La versión que recibe; devuelve el cuerpo en la versión siguiente.</summary>
    int DeVersion { get; }

    string Convertir(string datos);
}

/// <summary>Un bloque de una versión publicada: el ámbito que la produjo y su contenido JSON.</summary>
public sealed record BloqueDeVersion(string Ambito, string Contenido);

/// <summary>Publica y activa versiones de lo que administra el central (SPEC-SYN-002 §7.2, §8.5). La implementan CORE, CAT, AUT y VEN (descuentos).</summary>
public interface ISeccionDeVersion
{
    string Ambito { get; }

    /// <summary>En el central: exporta la sección de la empresa para publicarla.</summary>
    Task<BloqueDeVersion> ExportarAsync(Guid empresaId, CancellationToken cancelacion);

    /// <summary>En la sucursal: los motivos por los que el bloque no se puede activar; vacío si es válido.</summary>
    Task<IReadOnlyList<string>> ValidarAsync(BloqueDeVersion bloque, CancellationToken cancelacion);

    /// <summary>En la sucursal: activa el bloque ya validado, en la transacción que abre SYN.</summary>
    Task ActivarAsync(BloqueDeVersion bloque, CancellationToken cancelacion);
}

/// <summary>Un bloque de la línea base de un módulo: el módulo, su número consecutivo y su contenido JSON.</summary>
public sealed record BloqueDeLineaBase(string Modulo, int Numero, string Contenido);

/// <summary>
/// La sucursal autenticada que carga una línea base en el central (BR-CORE-001): su organización, su empresa y ella misma. El módulo que carga rechaza,
/// sin escribir nada, un bloque que no sea de esa organización y empresa o que traiga una fila de otra empresa o sucursal.
/// </summary>
public sealed record ContextoDeCarga(Guid OrganizacionId, Guid EmpresaId, Guid SucursalId);

/// <summary>Totales de un módulo para la conciliación (SPEC-SYN-002 §8.10): nombre del total y valor.</summary>
public sealed record TotalesDeModulo(string Modulo, IReadOnlyDictionary<string, decimal> Totales);

/// <summary>
/// Línea base y conciliación (SPEC-SYN-002 §7.2; SC-034, T-g). <c>ExportarAsync</c> es el lado de la sucursal; <c>CargarAsync</c> el del
/// central; <c>TotalesAsync</c> da los totales del módulo para el día o rango que se concilia. La sucursal se nombra porque el central
/// guarda varias.
/// </summary>
public interface IExportadorDeLineaBase
{
    string Modulo { get; }

    IAsyncEnumerable<BloqueDeLineaBase> ExportarAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion);

    Task CargarAsync(BloqueDeLineaBase bloque, ContextoDeCarga contexto, CancellationToken cancelacion);

    Task<TotalesDeModulo> TotalesAsync(Guid sucursalId, DateOnly desde, DateOnly hasta, CancellationToken cancelacion);
}

/// <summary>Una orden del central para la sucursal (SPEC-SYN-002 §10, lista cerrada): tipo, cuerpo JSON y quién la pidió.</summary>
public sealed record OrdenDelCentral(Guid Id, string Tipo, string Cuerpo, Guid? SolicitadaPor);

/// <summary>Cómo terminó una orden: estado y detalle (lo que la sucursal contesta en <c>POST /ordenes/{id}/resultado</c>).</summary>
public sealed record ResultadoDeOrden(string Estado, string? Detalle);

/// <summary>Ejecuta en la sucursal lo que pidió el portal (SPEC-SYN-002 §7.2). Lo implementan SYN y CORE; no hay orden que ejecute texto, SQL ni archivos.</summary>
public interface IOrdenDelCentral
{
    string Tipo { get; }

    Task<ResultadoDeOrden> EjecutarAsync(OrdenDelCentral orden, CancellationToken cancelacion);
}
