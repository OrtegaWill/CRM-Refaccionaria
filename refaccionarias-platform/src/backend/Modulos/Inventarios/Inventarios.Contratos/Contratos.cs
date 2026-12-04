using Plataforma.Compartido;

namespace Plataforma.Inventarios.Contratos;

/// <summary>
/// El documento y la línea que producen un movimiento o una reserva (SPEC-INV-001 §5). <see cref="Tipo"/> es un texto <c>modulo.entidad</c> que pone el
/// llamador (por ejemplo <c>ven.documento_linea</c>, <c>com.recepcion_linea</c>, <c>tal.entrega_refaccion</c>); INV no lo interpreta. La clave natural de un
/// movimiento es (<see cref="Tipo"/>, <see cref="DocumentoId"/>, <see cref="LineaId"/>, tipo de movimiento): repetirla no repite el efecto (BR-INV-009).
/// </summary>
public sealed record OrigenDocumento(string Tipo, Guid DocumentoId, Guid LineaId);

/// <summary>
/// Lo que devuelve registrar, consumir o compensar un movimiento. <see cref="YaExistia"/> es verdadero cuando la línea de origen ya había producido ese
/// movimiento: no se tocó el saldo. <see cref="CostoUnitario"/> es de proceso a proceso: quien lo exponga por HTTP exige <c>cat.costo.consultar</c>.
/// </summary>
public sealed record ResultadoMovimiento(
    Guid MovimientoId, string Tipo, int Sentido, decimal Cantidad, decimal CostoUnitario, decimal ExistenciaResultante, bool YaExistia, decimal? CostoPromedioResultante = null);

/// <summary>Existencia, reservado y disponible de un producto en un almacén (BR-INV-004). Un producto sin saldo devuelve ceros.</summary>
public sealed record ExistenciaConsultada(
    Guid ConceptoId, Guid AlmacenId, decimal Existencia, decimal Reservado, decimal Disponible, decimal EnTransito, decimal? CostoPromedio);

/// <summary>Consulta de existencia para VEN, COM y TAL: lectura sin bloqueo.</summary>
public interface IExistencias
{
    /// <summary>Un almacén que no es de la sucursal de la sesión es <c>core.no_existe</c>.</summary>
    Task<Resultado<ExistenciaConsultada>> ConsultarAsync(Guid conceptoId, Guid almacenId, CancellationToken cancelacion);

    Task<Resultado<IReadOnlyList<ExistenciaConsultada>>> ConsultarVariosAsync(Guid almacenId, IReadOnlyCollection<Guid> conceptoIds, CancellationToken cancelacion);

    /// <summary>
    /// Disponible (existencia menos reservas, BR-INV-004) de cada concepto sumado en los almacenes vendibles y activos de la sucursal de la sesión, en una sola consulta
    /// (DEC-127, DEC-130 punto 1). Todo identificador pedido aparece en el resultado: el que no tiene saldo vale 0. Lectura sin bloqueo.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, decimal>> DisponibleVendibleAsync(IReadOnlyCollection<Guid> conceptoIds, CancellationToken cancelacion);
}

/// <summary>Entrada a registrar. Tipos: <c>entrada_compra</c>, <c>entrada_devolucion_cliente</c>, <c>entrada_devolucion_taller</c>, <c>entrada_traspaso</c>, <c>entrada_apertura</c>.</summary>
public sealed record EntradaDeInventario(OrigenDocumento Origen, string Tipo, Guid ConceptoId, Guid AlmacenId, decimal Cantidad, decimal CostoUnitario);

/// <summary>
/// Salida a registrar, al costo promedio vigente. Tipos: <c>salida_venta</c>, <c>salida_merma</c>, <c>salida_devolucion_proveedor</c>, <c>salida_traspaso</c>,
/// <c>salida_consumo_orden</c>. <see cref="AutorizacionId"/> es la autorización de existencia negativa con que se reenvía la operación.
/// Con <c>PermiteNegativo</c> en falso, sin disponible se responde <c>BR-INV-006</c> aunque el parámetro esté encendido (devolución a proveedor, SPEC-COM-001 §5.1).
/// </summary>
public sealed record SalidaDeInventario(OrigenDocumento Origen, string Tipo, Guid ConceptoId, Guid AlmacenId, decimal Cantidad, Guid? AutorizacionId = null, bool PermiteNegativo = true);

/// <summary>
/// Movimientos por documento (SPEC-INV-001 §5.1). Se llaman <b>dentro de la transacción del documento que los usa</b>: INV nunca abre ni cierra una
/// transacción propia. Un error de regla es un fallo del resultado; el llamador devuelve su propio fallo y su transacción se revierte completa (todo o nada).
/// <b>Bloqueos de la base:</b> un bloqueo mutuo (1213) o una espera agotada (1205) de MySQL sube como excepción de MySqlConnector, sin reintento: dentro de la transacción de VEN, COM o TAL
/// la reintenta su dueño, repitiendo todo el documento (INV solo reintenta lo que él mismo abre).
/// Una salida sin disponible con el parámetro <c>inv.negativo_permitido</c> encendido lanza <c>RequiereAutorizacionException</c> de CORE, que el canal traduce a 428.
/// </summary>
public interface IMovimientosPorDocumento
{
    Task<Resultado<IReadOnlyList<ResultadoMovimiento>>> RegistrarEntradasAsync(IReadOnlyList<EntradaDeInventario> entradas, CancellationToken cancelacion);

    Task<Resultado<IReadOnlyList<ResultadoMovimiento>>> RegistrarSalidasAsync(IReadOnlyList<SalidaDeInventario> salidas, CancellationToken cancelacion);

    /// <summary>
    /// Crea el movimiento contrario con <c>compensa_a_id</c> (BR-INV-001). Sin <paramref name="cantidad"/>, compensa el resto. Una entrada compensatoria va al costo
    /// del original y una salida compensatoria, al costo promedio vigente. El tipo lo pone el llamador y debe tener el sentido contrario al original.
    /// <paramref name="almacenDestinoId"/> (DEC-132, SC-016) solo vale cuando la compensación es una entrada: otro almacén activo de la sucursal, vendible o no (por omisión, el del original).
    /// Lo compensado, sumando todas las partes aunque vayan a almacenes distintos, no puede pasar de lo original.
    /// </summary>
    Task<Resultado<ResultadoMovimiento>> CompensarAsync(Guid movimientoOriginalId, OrigenDocumento origenQueCompensa, string tipo, decimal? cantidad, CancellationToken cancelacion, Guid? almacenDestinoId = null);

    /// <summary>Los movimientos de una línea de un documento, o de todas sus líneas si <paramref name="lineaId"/> es nulo. Nunca devuelve los de otra sucursal.</summary>
    Task<IReadOnlyList<ResultadoMovimiento>> PorOrigenAsync(string origenTipo, Guid documentoId, Guid? lineaId, CancellationToken cancelacion);
}

/// <summary>Una reserva tal como la ve quien la consulta.</summary>
public sealed record ReservaConsultada(Guid ReservaId, decimal Cantidad, decimal CantidadConsumida, decimal Pendiente, string Estado);

/// <summary>Resultado de reservar. <c>CantidadReservada</c> es el total de la línea, consumido incluido (SPEC-INV-001 §5.1): lo retenido hoy es el <c>Pendiente</c> de la consulta.</summary>
public sealed record ResultadoReserva(Guid ReservaId, decimal CantidadReservada, decimal CantidadNoReservada, string Estado);

/// <summary>Reservas por línea de documento (BR-INV-004, BR-INV-010, BR-INV-012). Una reserva no es una salida: no toca la existencia.</summary>
public interface IReservas
{
    /// <summary>
    /// <paramref name="cantidad"/> es el <b>total objetivo</b> de la línea: si no existe, la crea; si existe activa o liberada, la lleva al total (una liberada se
    /// reactiva), de modo que repetirla es idempotente y completar una reserva parcial es volver a llamarla (DEC-122 punto 1). Una <c>consumida</c> se trata como
    /// la liberada (K1, SPEC-TAL-003 T1): con el objetivo mayor que lo consumido se reactiva y toma la diferencia; si no hay nada que tomar (con parcial), sigue
    /// <c>consumida</c> con pendiente cero y sin error; con el objetivo igual a lo consumido no cambia nada. Sin <paramref name="admiteParcial"/>,
    /// si no hay disponible: <c>BR-INV-004</c> y no reserva nada.
    /// </summary>
    Task<Resultado<ResultadoReserva>> ReservarAsync(
        OrigenDocumento origen, Guid conceptoId, Guid almacenId, decimal cantidad, DateTimeOffset? vigenteHasta, bool admiteParcial, CancellationToken cancelacion);

    /// <summary>
    /// Salida contra la reserva: el origen de la reserva es la línea de la orden y el del movimiento es la entrega (SPEC-INV-001 §5). Se permite una cantidad
    /// parcial, sin exceder lo pendiente. Valida existencia, no disponible: lo reservado ya es de quien consume.
    /// </summary>
    Task<Resultado<ResultadoMovimiento>> ConsumirReservaAsync(
        OrigenDocumento origenReserva, OrigenDocumento origenMovimiento, string tipo, decimal cantidad, CancellationToken cancelacion);

    /// <summary>Sin <paramref name="lineaId"/>, libera todas las reservas activas del documento. Libera lo pendiente; repetirla devuelve cero.</summary>
    Task<Resultado<int>> LiberarReservaAsync(string origenTipo, Guid origenId, Guid? lineaId, string motivo, CancellationToken cancelacion);

    Task<ReservaConsultada?> ConsultarReservaAsync(OrigenDocumento origen, CancellationToken cancelacion);

    /// <summary>
    /// Las reservas de varios documentos de un mismo tipo de origen, en cualquier estado, indexadas por <b>línea de origen</b> (K2, SPEC-TAL-003 T2): sirve a un
    /// documento, a una lista que junta muchos y a un tablero con una sola consulta. Lectura sin bloqueo, de la empresa y la sucursal de la sesión; una línea sin
    /// reserva no aparece. Sin documentos, un diccionario vacío.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, ReservaConsultada>> ConsultarDeDocumentosAsync(string origenTipo, IReadOnlyCollection<Guid> documentoIds, CancellationToken cancelacion);
}

/// <summary>
/// Reservar sin sesión, para una tarea programada del módulo dueño del documento (K3, SPEC-TAL-003 T5). Empresa y sucursal las pone la tarea, que las tomó de
/// sus propias filas; nunca vienen de una petición. Siempre admite parcial, sin vigencia y sin usuario, como la tarea de reservas vencidas. Por lo demás, las
/// mismas reglas que <see cref="IReservas.ReservarAsync"/> (total objetivo, reactivación, K1). Se llama dentro de la transacción de quien la usa; con una sesión
/// en el contexto lanza <see cref="InvalidOperationException"/>.
/// </summary>
public interface IReservasDesatendidas
{
    Task<Resultado<ResultadoReserva>> ReservarAsync(
        Guid empresaId, Guid sucursalId, OrigenDocumento origen, Guid conceptoId, Guid almacenId, decimal cantidad, CancellationToken cancelacion);
}

/// <summary>Un producto cuyo disponible llegó al punto de reorden, con la cantidad que se sugiere reponer (SPEC-INV-002 §5.1).</summary>
public sealed record SugerenciaDeReposicion(
    Guid ConceptoId, Guid AlmacenId, decimal Existencia, decimal Disponible, decimal EnTransito, decimal? Minimo, decimal? Maximo, decimal PuntoReorden, decimal? CantidadSugerida);

/// <summary>Lista de resurtido para COM, de solo lectura. INV no consulta a compras: COM la combina con lo pendiente de recibir (FR-COM-009).</summary>
public interface IResurtido
{
    Task<IReadOnlyList<SugerenciaDeReposicion>> SugerirAsync(Guid? almacenId, Guid? categoriaId, CancellationToken cancelacion);
}
