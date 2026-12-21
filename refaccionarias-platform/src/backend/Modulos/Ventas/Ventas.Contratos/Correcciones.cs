using Plataforma.Compartido;

namespace Plataforma.Ventas.Contratos;

// Cancelaciones, devoluciones, anticipos, documentos por origen y restricciones (SPEC-VEN-003 §5.1).
//
// Quién es dueño de la transacción: POS cuando hay dinero de caja (POST /pos/reembolsos, POST /pos/cobros con anticipo); VEN en sus rutas sin dinero de caja
// y TAL en la suya (IDocumentosPorOrigen). Nada de esto abre ni cierra una transacción propia. Orden de bloqueo común de los flujos de dinero: turno, documento
// de venta, anticipos, INV, FIN, folio, inserciones, pagos de POS. Un 1205/1213 lo reintenta el dueño repitiendo toda la operación; lo idempotente (por
// cancelacionId, devolucionId, anticipoId, aplicacionId o por origen y clase) se repite sin duplicar efecto. VEN nunca llama a POS.

/// <summary>Cancelar es el cuerpo de la ruta más lo que pone POS: <see cref="ImporteReembolsado"/> (cero si no hubo dinero de caja) y el <see cref="TurnoId"/> opaco.</summary>
public sealed record CancelarVentaComando(
    Guid DocumentoId, Guid CancelacionId, Guid MotivoId, string? Observaciones, Guid? AutorizacionId, int Version, decimal ImporteReembolsado, Guid? TurnoId);

/// <summary>El movimiento de inventario que compensó la salida de una línea.</summary>
public sealed record MovimientoDeCancelacion(Guid LineaId, Guid MovimientoId);

/// <summary>Resultado de cancelar. <see cref="Estado"/> es <c>cancelado</c>.</summary>
public sealed record VentaCancelada(
    Guid CancelacionId,
    Guid DocumentoId,
    string Folio,
    string Estado,
    decimal ImporteCancelado,
    IReadOnlyList<MovimientoDeCancelacion> Inventario,
    decimal Reembolsado,
    decimal SaldoFavorGenerado,
    decimal AnticiposRegresados,
    int Version);

/// <summary>
/// Cancelación de una venta (BR-VEN-009). Hace los pasos 1 a 5 de «Cancelar»; la autorización pendiente lanza <c>RequiereAutorizacionException</c>.
/// Repetir con el mismo <c>cancelacionId</c> devuelve lo guardado; otro sobre un documento cancelado es <c>ven.documento.cancelado</c>.
/// Errores propios: <c>ven.cancelacion.ya_registrada</c>, <c>ven.cancelacion.con_devoluciones</c>, <c>ven.cancelacion.fuera_de_plazo</c>, <c>ven.documento.cancelacion_bloqueada</c>,
/// <c>ven.operacion.requiere_caja</c>, <c>ven.cancelacion.motivo_requerido</c>, <c>ven.cancelacion.reembolso_distinto</c>.
/// </summary>
public interface ICancelacionDeVentas
{
    Task<Resultado<VentaCancelada>> CancelarAsync(CancelarVentaComando comando, CancellationToken cancelacion);
}

/// <summary>Condición de la pieza que se devuelve (DP-20): <c>vendible</c> regresa a existencia vendible, <c>noVendible</c> a un almacén no vendible y <c>noReingresa</c> no mueve inventario.</summary>
public enum DestinoDeDevolucion
{
    Vendible,
    NoVendible,
    NoReingresa,
}

/// <summary>Cómo se resuelve lo devuelto: dinero de caja o saldo a favor del cliente (exige cliente identificado y FIN habilitado).</summary>
public enum ResolucionDeDevolucion
{
    Reembolso,
    SaldoFavor,
}

/// <summary>Una línea a devolver. <see cref="Destino"/> es obligatorio al registrar y opcional al calcular.</summary>
public sealed record LineaADevolver(Guid LineaId, decimal Cantidad, DestinoDeDevolucion? Destino, Guid? AlmacenId);

/// <summary>Cuerpo de «Calcular» una devolución: solo lectura.</summary>
public sealed record CalcularDevolucionPeticion(Guid DocumentoId, IReadOnlyList<LineaADevolver> Lineas, ResolucionDeDevolucion Resolucion);

/// <summary>Una línea devuelta calculada con la copia de lo vendido (nunca con el catálogo vivo, BR-VEN-007).</summary>
public sealed record LineaDeDevolucionCalculada(
    Guid LineaId,
    decimal Vendida,
    decimal DevueltaAntes,
    decimal Devolvible,
    decimal Cantidad,
    decimal Importe,
    decimal Base,
    IReadOnlyList<ImpuestoCalculado> Impuestos,
    DestinoDeDevolucion? Destino,
    Guid? AlmacenDestino);

/// <summary>El reparto de lo devuelto, en el orden fijo de SPEC-VEN-003: saldo pendiente, crédito, y luego caja, saldo a favor aplicado y anticipos. Cuadra al centavo con el importe de la devolución.</summary>
public sealed record DesgloseDeDevolucion(
    decimal AbsorbidoPorSaldoPendiente, decimal AbsorbidoPorCredito, decimal AResolver, decimal APagosDeCaja, decimal ASaldoFavorAplicado, decimal AAnticipos);

/// <summary>El cálculo de una devolución.</summary>
public sealed record CalculoDevolucion(
    Guid DocumentoId,
    string Folio,
    DateTimeOffset FechaDocumento,
    int DiasTranscurridos,
    int? PlazoDias,
    bool FueraDePlazo,
    IReadOnlyList<LineaDeDevolucionCalculada> Lineas,
    decimal ImporteDevolucion,
    DesgloseDeDevolucion Desglose,
    IReadOnlyList<ExcepcionPorAutorizar> RequiereAutorizacion,
    IReadOnlyList<AdvertenciaDeCalculo> Advertencias,
    int Version);

/// <summary>Registrar una devolución es el cuerpo de la ruta más lo que pone POS: <see cref="ImporteReembolsado"/> y el <see cref="TurnoId"/> opaco. <see cref="AutorizacionIds"/> admite la de importe y la de fuera de plazo.</summary>
public sealed record RegistrarDevolucionComando(
    Guid DevolucionId,
    Guid DocumentoId,
    IReadOnlyList<LineaADevolver> Lineas,
    ResolucionDeDevolucion Resolucion,
    Guid MotivoId,
    string? Observaciones,
    IReadOnlyList<Guid>? AutorizacionIds,
    int Version,
    decimal ImporteReembolsado,
    Guid? TurnoId);

/// <summary>Una línea devuelta; <see cref="MovimientoId"/> es el de INV, nulo si no reingresa.</summary>
public sealed record LineaDevuelta(Guid LineaId, decimal Cantidad, decimal Importe, DestinoDeDevolucion Destino, Guid? AlmacenId, Guid? MovimientoId);

/// <summary>El saldo a favor que generó la devolución.</summary>
public sealed record SaldoFavorDeDevolucion(Guid Id, decimal Importe);

/// <summary>Resultado de registrar una devolución. <see cref="Estado"/> es <c>registrada</c>; <see cref="DevueltoTotal"/> es verdadero si todas las líneas quedaron devueltas por completo (el documento sigue <c>confirmado</c>).</summary>
public sealed record DevolucionRegistrada(
    Guid Id,
    string Folio,
    Guid DocumentoId,
    string DocumentoFolio,
    string Estado,
    decimal ImporteDevolucion,
    DesgloseDeDevolucion Desglose,
    ResolucionDeDevolucion Resolucion,
    IReadOnlyList<LineaDevuelta> Lineas,
    SaldoFavorDeDevolucion? SaldoFavor,
    decimal Reembolso,
    bool DevueltoTotal,
    int Version,
    DateTimeOffset CreadoEn);

/// <summary>
/// Devoluciones de venta (BR-VEN-010, BR-VEN-013). <see cref="CalcularAsync"/> es de solo lectura (sin transacción, idempotencia ni autorizaciones). Registrar:
/// idempotente por <c>devolucionId</c>; con <c>importeReembolsado</c> distinto de <c>aResolver</c> en <c>reembolso</c> falla con <c>ven.devolucion.reembolso_distinto</c> y todo se revierte.
/// Errores: <c>BR-VEN-013</c>, <c>ven.devolucion.ya_registrada</c>, <c>ven.devolucion.sin_lineas</c>, <c>ven.devolucion.destino_no_valido</c>, <c>ven.almacen.no_definido</c>,
/// <c>ven.devolucion.cliente_no_identificado</c>, <c>ven.saldo_favor.modulo_no_disponible</c>, <c>ven.operacion.requiere_caja</c>, <c>inv.compensacion.excede_original</c>.
/// </summary>
public interface IDevolucionDeVentas
{
    Task<Resultado<CalculoDevolucion>> CalcularAsync(CalcularDevolucionPeticion peticion, CancellationToken cancelacion);

    Task<Resultado<DevolucionRegistrada>> RegistrarAsync(RegistrarDevolucionComando comando, CancellationToken cancelacion);
}

/// <summary>Estado de un anticipo: <c>saldo = importe − aplicado − devuelto</c>, derivado de sus aplicaciones.</summary>
public enum EstadoDeAnticipo
{
    Vigente,
    Aplicado,
    Devuelto,
}

/// <summary>Un anticipo. Con <see cref="Origen"/> solo se aplica a documentos de ese origen; sin él, a cualquier documento del cliente.</summary>
public sealed record Anticipo(
    Guid Id,
    string Folio,
    PersonaNombrada Cliente,
    OrigenDeDocumento? Origen,
    decimal Importe,
    decimal Aplicado,
    decimal Devuelto,
    decimal Saldo,
    EstadoDeAnticipo Estado,
    string Moneda,
    int Version,
    DateTimeOffset CreadoEn);

/// <summary>Recibir un anticipo la llama POS. <see cref="Importe"/> es lo pagado menos el cambio; el cliente es obligatorio y no puede ser el «público en general».</summary>
public sealed record RecibirAnticipoComando(Guid AnticipoId, Guid ClienteId, OrigenDeDocumento? Origen, Guid? MotivoId, string? Observaciones, decimal Importe, Guid? TurnoId);

/// <summary>Lo que dejó recibir un anticipo, con el cliente (nombre) y la moneda tal como VEN los guardó, para que quien cobra no tenga que releerlo.</summary>
public sealed record AnticipoRecibido(Guid Id, string Folio, PersonaNombrada Cliente, string Moneda, decimal Importe, decimal Saldo);

/// <summary>Lo que dejó aplicar un anticipo a un documento.</summary>
public sealed record AplicacionDeAnticipo(Guid AnticipoId, Guid DocumentoId, decimal Aplicado, decimal SaldoAnticipo, decimal SaldoPorPagar, bool Pagado, int Version);

/// <summary>Devolver un anticipo: con dinero (POS, con <see cref="ImporteReembolsado"/>) o a saldo a favor (ruta de VEN, cero). Lo no devuelto sigue como saldo vigente; la retención no se construye (duda N7).</summary>
public sealed record DevolverAnticipoComando(
    Guid AnticipoId, Guid DevolucionId, decimal Importe, Guid MotivoId, string? Observaciones, Guid? AutorizacionId, int Version, decimal ImporteReembolsado, Guid? TurnoId);

/// <summary>Lo que dejó devolver un anticipo: <see cref="Reembolsado"/> es lo que salió de caja y <see cref="SaldoFavorGenerado"/>, lo que quedó como saldo a favor (uno de los dos es cero).</summary>
public sealed record AnticipoDevuelto(
    Guid AnticipoId, Guid DevolucionId, string Folio, decimal Importe, decimal Reembolsado, decimal SaldoFavorGenerado, decimal Saldo, EstadoDeAnticipo Estado, int Version);

/// <summary>
/// Anticipos (BR-VEN-012; FR-VEN-013). Idempotentes por <c>anticipoId</c>, <c>aplicacionId</c> y <c>devolucionId</c>. <see cref="RecibirAsync"/> y <see cref="DevolverAsync"/> los llama
/// POS dentro de su transacción; <see cref="AplicarAsync"/>, TAL o la ruta de VEN (bloquea el documento y luego el anticipo). Una aplicación no pasa por la caja.
/// Errores: <c>ven.anticipo.cliente_no_identificado</c>, <c>ven.anticipo.origen_distinto</c>, <c>ven.anticipo.saldo_insuficiente</c> (con <c>saldo</c>), <c>ven.documento.pago_excede_saldo</c>,
/// <c>ven.anticipo.ya_registrado</c>, <c>ven.aplicacion.ya_registrada</c>.
/// </summary>
public interface IAnticipos
{
    Task<Resultado<AnticipoRecibido>> RecibirAsync(RecibirAnticipoComando comando, CancellationToken cancelacion);

    Task<Resultado<AplicacionDeAnticipo>> AplicarAsync(Guid anticipoId, Guid aplicacionId, Guid documentoId, decimal importe, CancellationToken cancelacion);

    Task<Resultado<AnticipoDevuelto>> DevolverAsync(DevolverAnticipoComando comando, CancellationToken cancelacion);

    /// <summary>Lectura: los anticipos del cliente, con el origen indicado o sin filtro de origen. Con FIN no hay dependencia: el saldo de anticipos lo da VEN.</summary>
    Task<IReadOnlyList<Anticipo>> ConsultarAsync(Guid clienteId, OrigenDeDocumento? origen, CancellationToken cancelacion);
}

/// <summary>La clase de un documento por origen: un solo <c>principal</c> por origen (BR-TAL-012); un <c>complementario</c> es otro documento del mismo origen.</summary>
public enum ClaseDeDocumento
{
    Principal,
    Complementario,
}

/// <summary>
/// Una línea de un documento por cuenta de otro módulo: el precio ya viene decidido; VEN no recalcula descuentos con el algoritmo (SPEC-VEN-003 §5.1; SPEC-TAL-002 T4; SPEC-TAL-004 T2).
/// Con <see cref="Firme"/> el importe sale de la copia guardada, al centavo de lo autorizado (es la forma de las refacciones);
/// <see cref="PrecioAplicado"/> y <see cref="Descuento"/> no intervienen en el importe: solo cuentan para la huella que reconoce una repetición. Sin ella, <see cref="PrecioAplicado"/> es un precio convenido:
/// solo conceptos sin existencias y sin <see cref="Descuento"/> (las reglas de <see cref="ICalculoPorOrigen"/>). <see cref="CostoUnitario"/> solo con <see cref="SurtidaPorOrigen"/>: el costo de lo
/// que el módulo de origen ya sacó de INV (VEN no pide salida por esas líneas, BR-VEN-011). <see cref="Descripcion"/>, si viene, sustituye al nombre del catálogo en la copia.
/// </summary>
public sealed record LineaPorOrigen(
    Guid LineaId, Guid ConceptoId, string? Descripcion, decimal Cantidad, decimal PrecioAplicado, decimal? Descuento, bool SurtidaPorOrigen, Guid OrigenLineaId,
    CopiaFirme? Firme = null, decimal? CostoUnitario = null);

/// <summary>Un anticipo a aplicar en la misma transacción de la creación del documento.</summary>
public sealed record AnticipoAAplicar(Guid AnticipoId, decimal Importe);

/// <summary>Crear el documento de otro módulo. La llave única es <c>(Origen.Tipo, Origen.Id, Clase)</c>; <see cref="ClaveIdempotencia"/> viaja con la creación. <see cref="Unidad"/> (DEC-296, SPEC-VEN-004 §5) es la copia que guarda el módulo de origen: VEN la copia al documento (BR-VEN-007) sin revalidar propietario; identificador hasta 50 y descripción hasta 200 caracteres.</summary>
public sealed record CrearDocumentoPorOrigenComando(
    Guid DocumentoId,
    Guid ClienteId,
    OrigenDeDocumento Origen,
    ClaseDeDocumento Clase,
    IReadOnlyList<LineaPorOrigen> Lineas,
    IReadOnlyList<AnticipoAAplicar>? AnticiposAAplicar,
    decimal TotalEsperado,
    string ClaveIdempotencia,
    UnidadDelDocumento? Unidad = null);

/// <summary>El documento creado, o el existente si <see cref="YaExistia"/> (200 sin duplicar folio ni salidas).</summary>
public sealed record DocumentoPorOrigenCreado(
    Guid DocumentoId, string Folio, decimal Total, decimal SaldoPorPagar, bool YaExistia, IReadOnlyList<AnticipoAAplicar> AnticiposAplicados);

/// <summary>
/// Documento por cuenta de otro módulo (BR-VEN-011, BR-TAL-012). Lo llama el módulo de origen dentro de su propia transacción (dueño: el módulo de origen).
/// Se puede repetir con el mismo origen y clase: devuelve el existente. Con líneas o importes distintos, <c>ven.documento_por_origen.con_datos_distintos</c>. VEN no emite 428.
/// <b>Ante un <c>Fallo</c>, quien llama no confirma su transacción:</b> puede haber escrituras hechas (salidas, documento, anticipos ya aplicados) que solo se deshacen al revertirla.
/// Errores: <c>ven.cliente.no_valido</c>, <c>ven.cliente.bloqueado</c>, <c>ven.concepto.inactivo</c>, <c>ven.documento.sin_lineas</c>, <c>ven.calculo.desactualizado</c>, <c>ven.anticipo.*</c>, <c>core.no_existe</c>.
/// </summary>
public interface IDocumentosPorOrigen
{
    Task<Resultado<DocumentoPorOrigenCreado>> CrearAsync(CrearDocumentoPorOrigenComando comando, CancellationToken cancelacion);
}

/// <summary>Si un documento puede cancelarse y, si no, por qué (el motivo es texto del módulo que lo impide; VEN no sabe cuál es).</summary>
public sealed record RestriccionDeDocumento(bool Permitido, string? Motivo);

/// <summary>
/// Un módulo que tenga algo que resolver antes de cancelar un documento lo implementa; VEN solo conoce el contrato y pregunta a todas las implementaciones registradas.
/// Sin implementaciones, siempre permitido. Solo lectura; se llama dentro de la transacción de «Cancelar» con el documento ya bloqueado.
/// </summary>
public interface IRestriccionesDeDocumento
{
    Task<RestriccionDeDocumento> PuedeCancelarAsync(Guid documentoId, CancellationToken cancelacion);
}
