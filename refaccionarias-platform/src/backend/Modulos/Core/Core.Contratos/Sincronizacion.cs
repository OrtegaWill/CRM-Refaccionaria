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

/// <summary>Un folio que el sobre restaurado ya había usado (serie por tipo de documento y número). SYN avanza la serie con él (DEC-304, DEC-308).</summary>
public sealed record FolioRestaurado(string TipoDocumento, long Numero);

/// <summary>
/// Resultado de <see cref="IRestauradorDeEvento.RestaurarAsync"/>: <c>Aplicado</c> (restaurado), <c>Falta(ref)</c> (una referencia que el sobre cita no está en la
/// sucursal), <c>OtraEmpresa(ref)</c> o <c>Error</c>. Lo que no es <c>Aplicado</c> revierte la transacción de la operación completa y la deja en revisión.
/// <see cref="Folios"/> son los folios que el sobre había usado; solo cuentan si fue <c>Aplicado</c>.
/// </summary>
public sealed record ResultadoDeRestauracion(TipoDeAplicacion Tipo, ReferenciaDeEvento? Referencia, string? Detalle, IReadOnlyList<FolioRestaurado> Folios)
{
    /// <summary>Restaurado, sin folios.</summary>
    public static ResultadoDeRestauracion Restaurado { get; } = new(TipoDeAplicacion.Aplicado, null, null, []);

    public static ResultadoDeRestauracion RestauradoConFolios(IReadOnlyList<FolioRestaurado> folios) => new(TipoDeAplicacion.Aplicado, null, null, folios);

    public static ResultadoDeRestauracion Falta(ReferenciaDeEvento referencia) => new(TipoDeAplicacion.Falta, referencia, null, []);

    public static ResultadoDeRestauracion OtraEmpresa(ReferenciaDeEvento referencia) => new(TipoDeAplicacion.OtraEmpresa, referencia, null, []);

    public static ResultadoDeRestauracion Error(string detalle) => new(TipoDeAplicacion.Error, null, detalle, []);
}

/// <summary>
/// Restaura en la sucursal, desde un respaldo viejo, lo que dice un sobre que el central guardó (SPEC-SYN-002 §8.9 y su enmienda DEC-304, IT-912). Lo implementa
/// el módulo dueño del dato y se registra en DI como <c>IRestauradorDeEvento</c> (uno o varios por módulo; SYN elige por <see cref="Tipos"/>, como con
/// <see cref="IAplicadorDeEvento"/>). Reglas del contrato:
/// <list type="bullet">
/// <item>Copia por id las filas completas del sobre (<c>filas</c>), como dueño del dato; no recalcula (el central copia, no recalcula).</item>
/// <item>Idempotente: restaurar dos veces el mismo sobre deja las mismas filas, sin duplicar ni sumar.</item>
/// <item>No publica eventos ni registra cambios para otras sucursales (no hay eco): corre con la bandeja de salida apagada.</item>
/// <item>Corre en la transacción que abre SYN, una por operación (todos los sobres con el mismo <c>operacion_id</c>, en orden, aunque sean de varios módulos); no abre ni confirma otra. Si devuelve algo distinto de <c>Aplicado</c> o lanza, SYN revierte la operación completa. Un bloqueo mutuo o una espera agotada de MySQL (1213, 1205) se deja subir: SYN repite la operación.</item>
/// <item>Al regresar <c>Aplicado</c> ya escribió sus filas en la base: lo que quede pendiente en un contexto de datos no se guarda.</item>
/// <item>Los folios que el sobre había usado se devuelven en <see cref="ResultadoDeRestauracion.Folios"/>; el restaurador no avanza series por su cuenta.</item>
/// </list>
/// </summary>
public interface IRestauradorDeEvento
{
    /// <summary>Los tipos de evento que restaura.</summary>
    IReadOnlyList<string> Tipos { get; }

    /// <summary>Las versiones del cuerpo que sabe restaurar (SYN lleva las demás por los <see cref="IConversorDeEvento"/>).</summary>
    IReadOnlyList<int> Versiones { get; }

    /// <summary>Los documentos o registros (el agregado) que toca el sobre: una operación detenida detiene a las siguientes que comparten alguna. SYN también las pide para un sobre
    /// de una versión sin conversor (no se restaura, pero detiene lo suyo): si el cuerpo no deja sacarlas, lanza y el sobre queda en revisión.</summary>
    IReadOnlyList<ReferenciaDeEvento> Claves(SobreDeEvento sobre);

    Task<ResultadoDeRestauracion> RestaurarAsync(SobreDeEvento sobre, CancellationToken cancelacion);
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

/// <summary>
/// Una orden del central para la sucursal (SPEC-SYN-002 §10, lista cerrada): tipo, cuerpo JSON y quién la pidió. <see cref="OrganizacionId"/>,
/// <see cref="EmpresaId"/> y <see cref="SucursalId"/> son los del enlace que la recibió (IT-691): así un módulo que no depende de SYN (POS) ejecuta
/// la suya sin leer tablas ajenas. Son <c>init</c> para no romper a quien ya la construye.
/// </summary>
public sealed record OrdenDelCentral(Guid Id, string Tipo, string Cuerpo, Guid? SolicitadaPor)
{
    public Guid OrganizacionId { get; init; }

    public Guid EmpresaId { get; init; }

    public Guid SucursalId { get; init; }
}

/// <summary>Cómo terminó una orden: estado y detalle (lo que la sucursal contesta en <c>POST /ordenes/{id}/resultado</c>).</summary>
public sealed record ResultadoDeOrden(string Estado, string? Detalle);

/// <summary>Ejecuta en la sucursal lo que pidió el portal (SPEC-SYN-002 §7.2). Lo implementan SYN y CORE; no hay orden que ejecute texto, SQL ni archivos.</summary>
public interface IOrdenDelCentral
{
    string Tipo { get; }

    Task<ResultadoDeOrden> EjecutarAsync(OrdenDelCentral orden, CancellationToken cancelacion);
}

/// <summary>
/// Un cambio que el central manda a una sucursal (SPEC-SYN-002 §8.8): el mismo sobre del evento con el <see cref="Cursor"/> del flujo de esa
/// sucursal en lugar de época y secuencia. <see cref="SucursalId"/> es la sucursal destino; <see cref="Datos"/> es el cuerpo JSON.
/// </summary>
public sealed record SobreDeCambio(
    Guid Id,
    string Tipo,
    int Version,
    Guid OrganizacionId,
    Guid EmpresaId,
    Guid SucursalId,
    long Cursor,
    DateTimeOffset Ocurrio,
    string Datos);

/// <summary>
/// Aplica en la sucursal un cambio que bajó del central (SPEC-SYN-002 §8.8; IT-584). Lo implementa el módulo dueño del dato y corre en la transacción
/// que abre SYN, la misma en la que avanza el cursor: si no devuelve <c>Aplicado</c>, nada se guarda y el cursor no avanza. Debe ser idempotente:
/// el mismo cambio (mismo <see cref="SobreDeCambio.Id"/>) aplicado dos veces deja lo mismo.
/// </summary>
public interface IAplicadorDeCambio
{
    /// <summary>Los tipos de cambio que aplica.</summary>
    IReadOnlyList<string> Tipos { get; }

    /// <summary>Las versiones del cuerpo que sabe aplicar.</summary>
    IReadOnlyList<int> Versiones { get; }

    Task<ResultadoDeAplicacion> AplicarAsync(SobreDeCambio cambio, CancellationToken cancelacion);
}

/// <summary>
/// En el central: registra un cambio para una sucursal destino (SPEC-SYN-002 §8.8; IT-584, D1). Corre en la transacción del que lo llama, así el cambio
/// nace o se revierte con el hecho que lo produce. Devuelve el cursor asignado. La sucursal debe tener enlace con la empresa; si no, lanza
/// <see cref="InvalidOperationException"/>.
/// </summary>
public interface IRegistroDeCambios
{
    Task<long> RegistrarAsync(Guid empresaId, Guid sucursalDestinoId, string tipo, int version, string datos, CancellationToken cancelacion);

    /// <summary>
    /// Las sucursales a las que va un cambio que nació en <paramref name="sucursalOrigenId"/> (IT-617): las de la empresa con enlace no revocado, sin la de origen,
    /// en orden de identificador (el orden en que se bloquean sus contadores). Corre en la transacción del que llama.
    /// </summary>
    Task<IReadOnlyList<Guid>> DestinosAsync(Guid empresaId, Guid sucursalOrigenId, CancellationToken cancelacion);
}
