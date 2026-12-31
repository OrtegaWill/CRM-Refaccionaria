using System.Text.Json.Serialization;
using Plataforma.Compartido;

namespace Plataforma.Finanzas.Contratos;

// Contratos en proceso de FIN (SPEC-FIN-001 §5.1, «Contratos en proceso»). No son HTTP.
//
// Quién es dueño de la transacción: el módulo que llama (VEN en una venta a crédito o una devolución; POS en un abono o una reversa).
// FIN nunca abre ni cierra una transacción propia (ADR-005) y nunca llama a VEN ni a POS (regla dura 3). Un error de regla es un fallo del
// resultado; el llamador devuelve su propio fallo y su transacción se revierte completa.
//
// Qué se puede reintentar: un bloqueo mutuo (1213) o una espera agotada (1205) de MySQL sube como excepción de MySqlConnector y FIN no la
// reintenta: la reintenta el dueño de la transacción, repitiendo todo el documento. Lo idempotente (por documento de venta, por origen, por
// destino o por abono) se puede repetir sin duplicar efecto. La autorización pendiente (RequiereAutorizacionException de CORE) no guarda nada.

/// <summary>Un origen o destino genérico (<c>modulo.entidad</c> e identificador). FIN no lo interpreta; es la llave de idempotencia de la operación.</summary>
public sealed record OrigenDeOperacion(string Tipo, Guid Id);

/// <summary>Estado de la línea de crédito de un cliente.</summary>
public enum EstadoDeLineaDeCredito
{
    Activa,
    Cancelada,
}

/// <summary>Lo vencido de un cliente (BR-FIN-002). <see cref="Bloqueado"/> es verdadero si existe un documento con saldo cuyo vencimiento más los días de gracia ya pasó.</summary>
public sealed record VencidoDeCliente(bool Bloqueado, decimal Importe, int DiasMaximo);

/// <summary>Crédito de un cliente: <c>Disponible = max(0, Limite − Saldo)</c>; <see cref="Excedido"/> si <c>Saldo &gt; Limite</c>.</summary>
public sealed record CreditoConsultado(decimal Limite, decimal Saldo, decimal Disponible, bool Excedido, VencidoDeCliente Vencido, EstadoDeLineaDeCredito Estado);

/// <summary>El documento por cobrar que nace con una venta a crédito. <see cref="Vence"/> es la fecha local del documento más los días de plazo de la línea.</summary>
public sealed record DocumentoPorCobrarCreado(Guid DocumentoPorCobrarId, DateOnly Vence, decimal Saldo, decimal DisponibleDespues);

/// <summary>Importe y saldo vigente del documento por cobrar de un documento de venta.</summary>
public sealed record SaldoDeDocumento(decimal Importe, decimal Saldo);

/// <summary>Lo que se redujo del saldo de un documento por cobrar (aplicación <c>devolucion</c>) y el saldo que queda.</summary>
public sealed record SaldoReducido(decimal Reducido, decimal Saldo);

/// <summary>Lo que una devolución declaró: cuánto de lo abonado a ese documento por cobrar pasó a saldo a favor.</summary>
public sealed record AbonosDeclarados(Guid DocumentoPorCobrarId, decimal Importe);

/// <summary>Lo que se canceló de un documento por cobrar y lo que pasó a saldo a favor del cliente.</summary>
public sealed record DocumentoPorCobrarCancelado(decimal SaldoCancelado, decimal ASaldoFavor);

/// <summary>Crédito y documentos por cobrar, para VEN y POS (SPEC-FIN-001 §5.1). Con FIN deshabilitado, las ventas son de contado y las devoluciones solo con reembolso.</summary>
public interface ICredito
{
    /// <summary>Lectura sin bloqueo para calcular y avisar antes. No concede nada. Nulo si el cliente no tiene línea.</summary>
    Task<CreditoConsultado?> ConsultarDisponibleAsync(Guid terceroId, CancellationToken cancelacion);

    /// <summary>
    /// Bloquea la línea del cliente (<c>FOR UPDATE</c>), recalcula disponible y vencido y crea el documento por cobrar en la transacción de la venta.
    /// Sin disponible o con vencido y sin <paramref name="autorizacionId"/>, lanza <c>RequiereAutorizacionException</c> de CORE con los datos del 428
    /// (<c>fin.credito.autorizar_excedente</c>); con él, <c>IAutorizaciones.ExigirAsync</c> la consume. Idempotente por <paramref name="documentoVentaId"/>:
    /// si ya existe lo devuelve. Errores: <c>fin.credito.sin_linea</c>, <c>fin.credito.cancelada</c>, <c>fin.credito.cliente_no_valido</c>, <c>core.autorizacion.no_valida</c>.
    /// </summary>
    Task<Resultado<DocumentoPorCobrarCreado>> ValidarYCrearDocumentoAsync(
        Guid terceroId, Guid documentoVentaId, decimal importe, DateTimeOffset fechaOperacion, Guid? autorizacionId, CancellationToken cancelacion);

    /// <summary>VEN la llama después de asignar el folio (segunda llamada en la misma transacción) para que el estado de cuenta lo muestre sin consultar a VEN. No altera saldos. <paramref name="folio"/> es obligatorio: el texto del folio tal como lo formó CORE (<c>FolioAsignado.Texto</c>); FIN lo guarda y lo muestra tal cual, sin armarlo nunca (la longitud de la serie es configurable, DEC-143). Un folio vacío es un error de programación.</summary>
    Task FijarFolioAsync(Guid documentoVentaId, string serie, long numero, DateTimeOffset fecha, string folio, CancellationToken cancelacion);

    /// <summary>Lectura para el desglose de una devolución. Nulo si el documento no tiene documento por cobrar.</summary>
    Task<SaldoDeDocumento?> SaldoDeDocumentoAsync(Guid documentoVentaId, CancellationToken cancelacion);

    /// <summary>Bloquea el documento y reduce <c>min(importeMaximo, saldo)</c> como aplicación <c>devolucion</c>. Idempotente por <paramref name="origen"/>. Nunca deja saldo negativo. Un documento sin documento por cobrar es <c>fin.documento_cobrar.no_existe</c>.</summary>
    Task<Resultado<SaldoReducido>> ReducirSaldoDeDocumentoAsync(Guid documentoVentaId, decimal importeMaximo, OrigenDeOperacion origen, CancellationToken cancelacion);

    /// <summary>
    /// VEN la llama en la transacción de una devolución cuando parte de lo abonado a ese documento pasa a saldo a favor (después de reducir el adeudo). Bajo el candado del cliente
    /// comprueba que el adeudo está en cero y que los abonos vigentes alcanzan; si otro movimiento (la reversa de un abono) cambió eso, lanza
    /// <c>OperacionGanadaPorOtraException</c> y la devolución se repite completa. Si lo que falta es un descuento por liquidación vigente, responde <c>fin.abono.descuento_no_convertible</c> (con
    /// <c>importe</c>, lo convertible): solo lo abonado en dinero pasa a saldo a favor (SPEC-FIN-001 §15.7). Desde entonces los abonos de ese documento no se revierten. Idempotente por <paramref name="origen"/>.
    /// </summary>
    Task<Resultado<AbonosDeclarados>> DeclararAbonosASaldoFavorAsync(Guid documentoVentaId, decimal importe, OrigenDeOperacion origen, CancellationToken cancelacion);

    /// <summary>Cancela el documento por cobrar y pasa a saldo a favor lo ya abonado en dinero (origen del saldo <c>fin.documento_cobrar</c>); un descuento por liquidación se revierte sin pasar a saldo a favor. Idempotente por <paramref name="origen"/>.</summary>
    Task<Resultado<DocumentoPorCobrarCancelado>> CancelarDocumentoPorCobrarAsync(Guid documentoVentaId, OrigenDeOperacion origen, CancellationToken cancelacion);
}

/// <summary>Un saldo a favor registrado.</summary>
public sealed record SaldoFavorRegistrado(Guid SaldoFavorId);

/// <summary>Lo aplicado de los saldos a favor del cliente y lo que le queda.</summary>
public sealed record SaldoFavorAplicado(decimal Aplicado, decimal SaldoRestante);

/// <summary>Cuánto se revirtió al deshacer una aplicación (cero si ya estaba revertida).</summary>
public sealed record AplicacionRevertida(decimal Revertido);

/// <summary>Un saldo a favor con lo aplicado. <see cref="Estado"/>: <c>vigente</c> o <c>agotado</c>.</summary>
public sealed record SaldoFavorDeTercero(Guid Id, OrigenDeOperacion Origen, decimal Importe, decimal Aplicado, decimal Saldo, string Estado, DateTimeOffset CreadoEn);

/// <summary>Los saldos a favor de un cliente y su suma.</summary>
public sealed record SaldosFavorConsultados(decimal SaldoTotal, IReadOnlyList<SaldoFavorDeTercero> Saldos);

/// <summary>Saldos a favor de clientes (SPEC-FIN-001 §5.1). Sin FIN solo hay reembolso (arquitectura-modular §4).</summary>
public interface ISaldosFavor
{
    /// <summary>Crea el saldo. Idempotente por <paramref name="origen"/>. El cliente debe ser identificado (no el «público en general»).</summary>
    Task<Resultado<SaldoFavorRegistrado>> RegistrarAsync(Guid terceroId, OrigenDeOperacion origen, decimal importe, string? motivo, CancellationToken cancelacion);

    /// <summary>Del más antiguo al más reciente, bloqueando las filas por identificador. <c>fin.saldo_favor.insuficiente</c> (con <c>disponible</c> al nivel del error) si no alcanza. Idempotente por <paramref name="destino"/>.</summary>
    Task<Resultado<SaldoFavorAplicado>> AplicarAsync(Guid terceroId, OrigenDeOperacion destino, decimal importe, CancellationToken cancelacion);

    /// <summary>Inserta la reversa de una aplicación y vuelve a dar saldo, sin editar la fila original. Repetirla no falla (cero revertido).</summary>
    Task<Resultado<AplicacionRevertida>> RevertirAplicacionAsync(OrigenDeOperacion destino, CancellationToken cancelacion);

    Task<SaldosFavorConsultados> ConsultarAsync(Guid terceroId, CancellationToken cancelacion);
}

/// <summary>Qué hacer con lo que sobra de un abono sobre lo adeudado (SPEC-FIN-001 duda N2). Sin excedente indicado y con sobrante, el abono se rechaza.</summary>
public enum ExcedenteDeAbono
{
    SaldoFavor,
    Cambio,
}

/// <summary>Un importe del abono dirigido a un documento por cobrar concreto.</summary>
public sealed record AplicacionDeAbonoSolicitada(Guid DocumentoPorCobrarId, decimal Importe);

/// <summary>
/// El cuerpo del abono (<c>POST /pos/cobros</c> con <c>fin.abono</c>) más lo que POS ya validó forma por forma: <see cref="ImporteAbonado"/> y
/// <see cref="ImporteEnEfectivo"/> son sumas (FIN no conoce las formas de pago), <see cref="PagoIds"/> son los de los pagos, <see cref="TurnoId"/> es opaco.
/// Sin <see cref="Aplicaciones"/> se aplica por antigüedad; con ellas, exactamente lo indicado.
/// Con <see cref="Descuento"/> (SPEC-FIN-001 §15) el abono liquida por completo los documentos incluidos y <see cref="ImporteAbonado"/> menos el cambio es el saldo total menos el descuento;
/// <see cref="AutorizacionId"/> es la de ese descuento y sin él se ignora.
/// </summary>
public sealed record RegistrarAbonoComando(
    Guid AbonoId,
    Guid TerceroId,
    IReadOnlyList<AplicacionDeAbonoSolicitada>? Aplicaciones,
    ExcedenteDeAbono? Excedente,
    string? Observaciones,
    decimal ImporteAbonado,
    decimal ImporteEnEfectivo,
    IReadOnlyList<Guid> PagoIds,
    Guid? TurnoId,
    DateTimeOffset FechaOperacion,
    DescuentoSolicitado? Descuento = null,
    Guid? AutorizacionId = null);

/// <summary>Los tipos del descuento por liquidación (SPEC-FIN-001 §15.2, R-DL-2), tal como viajan y se guardan.</summary>
public static class TiposDeDescuento
{
    public const string Porcentaje = "porcentaje";
    public const string Monto = "monto";
}

/// <summary>El descuento por liquidación que se pide: <see cref="Tipo"/> es uno de <see cref="TiposDeDescuento"/>; <see cref="Valor"/>, el porcentaje o el importe, de dos decimales como máximo.</summary>
public sealed record DescuentoSolicitado(string Tipo, decimal Valor);

/// <summary>El descuento por liquidación que se otorgó: lo pedido, su <see cref="Importe"/>, el <see cref="SaldoTotal"/> que se liquidó y la autorización que lo respalda. No es dinero cobrado.</summary>
public sealed record DescuentoAplicado(string Tipo, decimal Valor, decimal Importe, decimal SaldoTotal, Guid AutorizacionId);

/// <summary>Lo que un abono dejó en un documento por cobrar: <see cref="Importe"/> es el dinero y <see cref="Descuento"/>, la parte del descuento por liquidación (cero si no hubo).</summary>
public sealed record AplicacionDeAbono(Guid DocumentoPorCobrarId, string Folio, decimal Importe, decimal SaldoDespues, decimal Descuento = 0m);

/// <summary>Saldo a favor que generó el excedente de un abono.</summary>
public sealed record SaldoFavorGenerado(Guid Id, decimal Importe);

/// <summary>Resultado de un abono. <see cref="TerceroNombre"/> es el nombre del cliente al abonar, para el comprobante (POS no depende de TER). <see cref="Cambio"/> es lo devuelto en efectivo cuando el excedente se pidió como cambio. <see cref="Importe"/> es solo el dinero: el descuento por liquidación va aparte, en <see cref="Descuento"/>.</summary>
public sealed record AbonoRegistrado(
    Guid Id, string Folio, Guid TerceroId, decimal Importe, IReadOnlyList<AplicacionDeAbono> Aplicaciones, SaldoFavorGenerado? SaldoFavor, decimal Cambio, decimal SaldoRestanteDelCliente,
    string TerceroNombre, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DescuentoAplicado? Descuento = null);

/// <summary>Un documento por cobrar que volvió a tener saldo al revertir un abono.</summary>
public sealed record DocumentoReabierto(Guid DocumentoPorCobrarId, decimal Saldo);

/// <summary>Resultado de revertir un abono completo. <see cref="Estado"/> es <c>revertido</c>.</summary>
public sealed record AbonoRevertido(Guid AbonoId, string Estado, decimal ImporteRevertido, IReadOnlyList<DocumentoReabierto> DocumentosReabiertos);

/// <summary>
/// Abonos, para POS (SPEC-FIN-001 §5.1): el abono entra por <c>POST /pos/cobros</c> y su reversa por <c>POST /pos/reembolsos</c>; POS abre la transacción.
/// FIN bloquea los documentos por cobrar involucrados por identificador y calcula la aplicación sobre los saldos ya bloqueados.
/// </summary>
public interface IAbonos
{
    /// <summary>Errores: <c>fin.abono.ya_registrado</c> (409 con el registro), <c>fin.abono.cliente_no_valido</c>, <c>fin.abono.sin_adeudo</c>, <c>fin.abono.excede_adeudo</c>, <c>fin.abono.excede_saldo</c>, <c>fin.abono.documento_no_es_del_cliente</c>. Un cliente con crédito cancelado sí puede abonar.
    /// Con <see cref="RegistrarAbonoComando.Descuento"/>, además: <c>fin.abono.descuento_no_liquida</c> (con <c>saldoTotal</c>, <c>descuento</c> y <c>aCobrar</c>), <c>core.datos_invalidos</c> en
    /// <c>abono.descuento.tipo</c>, <c>abono.descuento.valor</c> o <c>abono.excedente</c>, y siempre la autorización <c>fin.abono.autorizar_descuento</c> (428 sin ella; <c>core.autorizacion.no_valida</c> si no corresponde).</summary>
    Task<Resultado<AbonoRegistrado>> RegistrarAsync(RegistrarAbonoComando comando, CancellationToken cancelacion);

    /// <summary>Reversa total. Errores: <c>fin.abono.ya_revertido</c>, <c>fin.abono.saldo_favor_usado</c>, <c>fin.abono.devuelto_a_saldo_favor</c>. Exige <c>fin.abono.autorizar_reversa</c> (la autorización la consume POS en la misma transacción). Idempotente por <paramref name="origen"/>, cuyo <c>Id</c> es el identificador de la reversa (DEC-143). <paramref name="version"/> es la del abono que la pantalla leyó (DEC-145 punto 5): si no coincide, <c>core.version_obsoleta</c>; nula, no se compara, y aun así la reversa no se ejecuta dos veces (el abono ya revertido es <c>fin.abono.ya_revertido</c>, bajo bloqueo). Sin <paramref name="autorizacionId"/>, FIN pide la autorización (428) con la acción <c>fin.abono.autorizar_reversa</c>; con ella, FIN confía en que POS ya la consumió.</summary>
    Task<Resultado<AbonoRevertido>> RevertirAsync(Guid abonoId, Guid motivoId, Guid? autorizacionId, OrigenDeOperacion origen, DateTimeOffset fechaOperacion, CancellationToken cancelacion, int? version = null);
}
