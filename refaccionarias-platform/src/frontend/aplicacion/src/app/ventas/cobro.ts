import { signal } from '@angular/core';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import {
  CODIGO_PLAZO_VENCIDO,
  MENSAJE_VENCIDO_SIN_ENCONTRAR,
  esVencimiento,
  type ResultadoApi,
} from '@nucleo/comun/llamar-api';
import { AVISO_SIN_DIARIO, AVISO_SIN_SESION } from '@nucleo/comun/operacion-con-diario';
import {
  INTERVALO_DEL_LATIDO_MS,
  anotarCobro,
  cobrosPendientesDe,
  renovarLatido,
  resolverCobro,
  tomarCobro,
  type CobroPeticion,
  type CobroRegistrado,
  type EntradaDeDiario,
  type ErrorDeApi,
  type PagoRegistrado,
  type PosServicio,
  type VentaConCobro,
  type VentaConCobroPeticion,
} from '@nucleo/pos';
import { cobroVencido, marcarCobroVencido, quitarCobroVencido } from '@nucleo/pos/diario-de-cobro';
import type {
  AnticipoRecibido,
  AnticiposServicio,
  ConfirmarVentaPeticion,
  RecibirAnticipoPeticion,
  VentaConfirmada,
  VentasServicio,
} from '@nucleo/ventas';

/**
 * Fases de un cobro (IT-033, criterio 3). `por-confirmar` es la más importante: la respuesta se perdió y **no se sabe** si el
 * servidor lo registró. Ahí no se cobra otra vez, no se edita nada y no se recalcula: se repite ese mismo envío con la misma
 * clave, o se consulta si quedó registrado.
 */
export type FaseDeCobro =
  'captura' | 'enviando' | 'por-confirmar' | 'consultando' | 'registrado' | 'no-registrado';

/** Lo que importa de un cobro ya registrado, venga de donde venga (la respuesta, o la consulta tras una respuesta perdida). */
export interface CobroResuelto {
  readonly documentoId: string;
  readonly folio: string;
  /** Faltan si el registro se encontró por consulta y no por la respuesta del cobro: el comprobante los trae. */
  readonly total?: number;
  readonly cambio?: number;
  readonly saldoPorPagar?: number;
  readonly pagos?: readonly PagoRegistrado[];
}

export type ModoDeCobro = 'venta' | 'documento' | 'pendiente' | 'credito' | 'anticipo';

interface DatosDelEnvio {
  readonly modo: ModoDeCobro;
  /** Un abono se anota aparte en el diario: su pantalla lo recupera y la del mostrador no. */
  readonly abono?: boolean;
  readonly documentoId: string;
  readonly pagoIds: readonly string[];
}

type RespuestaDeEnvio = ResultadoApi<
  VentaConCobro | CobroRegistrado | VentaConfirmada | AnticipoRecibido
>;

/** Códigos que significan «eso ya estaba registrado» y traen el folio al nivel del error. */
const YA_REGISTRADO = new Set(['ven.documento.ya_confirmado', 'pos.pago.ya_registrado']);
/** En un anticipo el «ya registrado» no trae folio seguro: se pregunta al servidor por él (IT-101). */
const ANTICIPO_REPETIDO = new Set(['ven.anticipo.ya_registrado', 'pos.pago.ya_registrado']);

/** Un cobro de una sesión anterior del que el servidor no contestó si existe: solo se puede consultar (IT-049, punto 5). */
export interface CobroSinConfirmar {
  readonly documentoId: string;
  readonly modo: ModoDeCobro;
  readonly abono: boolean;
  readonly pagoIds: readonly string[];
}

/**
 * Los envíos de esta pestaña que siguen en el aire, aunque su controlador ya se haya descartado (IT-184): mientras no
 * responden, un 404 de la consulta no dice que no vayan a quedar registrados, así que su entrada del diario no se borra.
 */
const enElAire = new Set<{ readonly documentoId: string }>();
const sigueEnElAire = (documentoId: string): boolean =>
  [...enElAire].some((x) => x.documentoId === documentoId);
/** Cuántos envíos han salido de cada documento: ve el que sale **y termina** mientras se consulta (IT-230). */
const salidas = new Map<string, number>();
/**
 * Los documentos de esta pestaña cuyo envío venció el plazo (IT-244, ciclo 2) sin que el servidor haya contestado después.
 * El servidor pudo seguir trabajando: un 404 de la consulta no dice «no registrado». Solo una respuesta del servidor al mismo
 * envío (misma clave y cuerpo) o un 200 de la consulta los saca de aquí. Al recargar, lo dice la entrada del diario.
 */
const vencidos = new Set<string>();
/**
 * La marca también queda en la entrada del diario de cobros (IT-244, decisión tras el segundo fallo): así sobrevive a recargar
 * o a cerrar la pestaña. El conjunto de arriba cubre lo que salió sin anotación (venta a crédito sin pagos).
 */
const estaVencido = (documentoId: string): boolean =>
  vencidos.has(documentoId) || cobroVencido(documentoId);
const recordarVencido = (documentoId: string): void => {
  vencidos.add(documentoId);
  marcarCobroVencido(documentoId);
};
const olvidarVencido = (documentoId: string): void => {
  vencidos.delete(documentoId);
  quitarCobroVencido(documentoId);
};
/** El cobro anterior del documento sí quedó registrado: no se envía otro. */
export const MENSAJE_COBRO_ANTERIOR_REGISTRADO =
  'El cobro anterior de este documento sí quedó registrado. No se cobró de nuevo: actualiza la lista.';

/** Lo que se dice cuando el documento ya tiene un cobro sin resolver de antes (IT-244, ciclo 2; IT-243, revisión 2). */
export const MENSAJE_COBRO_ANTERIOR_SIN_RESOLVER =
  'Este documento tiene un cobro anterior sin confirmar. No se envía otro: consulta si quedó registrado antes de volver a cobrar.';

/**
 * El cobro de una venta nueva, de un documento ya confirmado o de un documento que se deja pendiente de cobro. Envuelve el
 * `EnvioCongelado` (misma clave y mismo cuerpo hasta tener respuesta definitiva), anota en el diario local **antes** de salir
 * la clave, el documento y los pagos, y sabe consultar al servidor si el cobro quedó registrado.
 */
export class ControladorDeCobro {
  readonly fase = signal<FaseDeCobro>('captura');
  readonly error = signal<ErrorDeApi | null>(null);
  readonly resuelto = signal<CobroResuelto | null>(null);
  /** Qué se está cobrando: una venta nueva, un documento ya confirmado o un documento que se deja pendiente. */
  readonly modo = signal<ModoDeCobro>('venta');

  /**
   * Lo que se recuperó tras recargar y el servidor no pudo confirmar (red caída, 5xx). No hay cuerpo que repetir: solo se
   * consulta. No congela la captura (el cajero puede seguir con otra venta distinta), pero esa misma operación no se
   * vuelve a lanzar mientras no se resuelva.
   */
  readonly sinConfirmar = signal<readonly CobroSinConfirmar[]>([]);
  private readonly latidosApartados = new Map<string, ReturnType<typeof setInterval>>();

  private readonly envio = new EnvioCongelado<DatosDelEnvio, RespuestaDeEnvio>();
  private ultimo: DatosDelEnvio | null = null;
  private latido: ReturnType<typeof setInterval> | null = null;
  /** Cambia al descartar: lo que responda de antes ya no toca la pantalla ni el diario. */
  private vuelta = 0;

  constructor(
    private readonly pos: PosServicio,
    private readonly ventas: VentasServicio,
    private readonly usuarioId: () => string | null,
    /** Solo la pantalla de anticipos lo da (IT-101). */
    private readonly anticipos?: AnticiposServicio,
  ) {}

  /** Hay un envío congelado que se puede repetir tal cual (no es el caso tras recargar: ahí solo hay identificadores). */
  get hayEnvio(): boolean {
    return this.envio.porConfirmar();
  }

  /** ¿Hay un cobro sin respuesta? Mientras sea así, nada más sale (la pantalla bloquea la edición). */
  get sinRespuesta(): boolean {
    return this.fase() === 'por-confirmar' || this.fase() === 'consultando';
  }

  async cobrarVenta(cuerpo: VentaConCobroPeticion): Promise<void> {
    await this.lanzar(
      {
        modo: 'venta',
        documentoId: cuerpo.documentoId,
        pagoIds: cuerpo.pagos.map((p) => p.pagoId),
      },
      (clave) => this.pos.cobrarVenta(cuerpo, clave),
    );
  }

  async cobrarDocumento(cuerpo: CobroPeticion, abono = false): Promise<void> {
    await this.lanzar(
      {
        modo: 'documento',
        ...(abono ? { abono } : {}),
        documentoId: cuerpo.documentoId,
        pagoIds: cuerpo.pagos.map((p) => p.pagoId),
      },
      (clave) => this.pos.cobrarDocumento(cuerpo, clave),
    );
  }

  /** Recibir un anticipo (SPEC-VEN-003 §5.1): mismo envío congelado y mismo diario que un cobro. */
  async recibirAnticipo(cuerpo: RecibirAnticipoPeticion): Promise<void> {
    const anticipos = this.anticipos;
    if (!anticipos) return;
    const vuelta = this.vuelta;
    await this.lanzar(
      {
        modo: 'anticipo',
        documentoId: cuerpo.documentoId,
        pagoIds: cuerpo.pagos.map((p) => p.pagoId),
      },
      (clave) => anticipos.recibir(cuerpo, clave),
    );
    await this.confirmarRepetido(vuelta);
  }

  /** Tras un 409 «ya registrado» de un anticipo no queda envío que repetir: se pregunta enseguida si está completo. */
  private async confirmarRepetido(vuelta: number): Promise<void> {
    if (vuelta !== this.vuelta || this.fase() !== 'por-confirmar' || this.hayEnvio) return;
    if (ANTICIPO_REPETIDO.has(this.error()?.codigo ?? '')) await this.consultar();
  }

  async dejarPendiente(cuerpo: ConfirmarVentaPeticion): Promise<void> {
    await this.lanzar(
      { modo: 'pendiente', documentoId: cuerpo.documentoId, pagoIds: [] },
      (clave) => this.ventas.confirmarPendiente(cuerpo, clave),
    );
  }

  /** Venta a crédito (SPEC-VEN-001 §6.1): `POST /ven/documentos` con `aCredito: true` y sin pagos; no abre el cobro. */
  async venderACredito(cuerpo: ConfirmarVentaPeticion): Promise<void> {
    await this.lanzar({ modo: 'credito', documentoId: cuerpo.documentoId, pagoIds: [] }, (clave) =>
      this.ventas.confirmarPendiente({ ...cuerpo, aCredito: true }, clave),
    );
  }

  /** El envío en curso venció el plazo y el servidor no ha contestado: solo se repite el mismo envío (IT-244, ciclo 2). */
  get vencido(): boolean {
    return this.ultimo !== null && estaVencido(this.ultimo.documentoId);
  }

  private async lanzar(
    datos: DatosDelEnvio,
    llamada: (clave: string) => Promise<RespuestaDeEnvio>,
  ): Promise<void> {
    if (this.envio.porConfirmar() || this.fase() === 'enviando' || this.fase() === 'consultando')
      return;
    // La misma operación que quedó sin confirmar (tras recargar o en otra pantalla) no sale otra vez hasta saber qué pasó
    // con la primera.
    if (!(await this.sinAnteriorDe(datos))) return;
    this.error.set(null);
    this.fase.set('enviando');
    this.modo.set(datos.modo);
    this.ultimo = datos;
    const vuelta = this.vuelta;
    // Una vez que salió, las repeticiones no dependen de poder reescribir: la anotación ya está.
    let salio = false;
    const resuelto = await this.envio.enviar(datos, (clave) => {
      // Antes de salir (y en cada repetición): lo que permite saber, después de recargar, si quedó registrado.
      // Sin esa anotación, lo que mueve dinero (lleva pagos) no sale (DEC-195, DEC-196).
      if (this.anotar(datos, clave) === false && !salio && datos.pagoIds.length > 0) {
        const mensaje = this.usuarioId() === null ? AVISO_SIN_SESION : AVISO_SIN_DIARIO;
        const error: ErrorDeApi = { clase: 'regla', mensaje, recargar: false };
        return Promise.resolve({ ok: false as const, error });
      }
      salio = true;
      this.iniciarLatido(datos.documentoId);
      return enVuelo(datos.documentoId, () => llamada(clave));
    });
    if (resuelto && vuelta === this.vuelta)
      this.aplicar(resuelto.destino, resuelto.resultado, datos);
  }

  /**
   * ¿Puede salir un envío nuevo de este documento? Si el diario tiene uno sin resolver del mismo documento (de otra pantalla
   * que se dejó, o de otra pestaña), no sale otro con otra clave: se consulta ese primero (IT-243, revisión 2). Solo si el
   * servidor dice que no existe (y no venció ni sigue en el aire) queda libre.
   */
  private async sinAnteriorDe(datos: DatosDelEnvio): Promise<boolean> {
    if (this.sinConfirmar().some((x) => x.documentoId === datos.documentoId)) {
      // Cada intento vuelve a preguntar: es la salida cuando el servidor por fin sabe (nunca sale otro a ciegas).
      const vuelta = this.vuelta;
      const existe = await this.consultarSinConfirmar(datos.documentoId);
      if (vuelta !== this.vuelta) return false;
      if (existe === 'no') return true;
      const mensaje =
        existe === 'si' ? MENSAJE_COBRO_ANTERIOR_REGISTRADO : MENSAJE_COBRO_ANTERIOR_SIN_RESOLVER;
      this.error.set({ clase: 'regla', mensaje, recargar: false });
      return false;
    }
    const usuario = this.usuarioId();
    // Sin persona en sesión no se puede revisar el diario: no sale nada (IT-244, decisión tras el segundo fallo).
    if (usuario === null) {
      this.error.set({ clase: 'regla', mensaje: AVISO_SIN_SESION, recargar: false });
      return false;
    }
    const previa = cobrosPendientesDe(usuario).find((e) => e.documentoId === datos.documentoId);
    if (!previa) return true;
    const vuelta = this.vuelta;
    const otraPestana = !tomarCobro(previa.documentoId);
    if (!otraPestana) await this.recuperar(previa);
    if (vuelta !== this.vuelta) return false;
    if (!otraPestana && this.fase() === 'no-registrado') {
      // El servidor confirmó que no existe: se libera y sale el envío nuevo.
      this.ultimo = null;
      this.fase.set('captura');
      return true;
    }
    if (this.fase() !== 'registrado')
      this.error.set({
        clase: 'regla',
        mensaje: MENSAJE_COBRO_ANTERIOR_SIN_RESOLVER,
        recargar: false,
      });
    return false;
  }

  /** Repite el envío congelado: la misma llamada, el mismo cuerpo y la misma clave. Nunca calcula nada. */
  async reintentar(): Promise<void> {
    if (!this.envio.porConfirmar() || this.fase() === 'enviando') return;
    const datos = this.ultimo as DatosDelEnvio;
    this.fase.set('enviando');
    const vuelta = this.vuelta;
    const resuelto = await this.envio.reintentar();
    if (resuelto && vuelta === this.vuelta)
      this.aplicar(resuelto.destino, resuelto.resultado, datos);
    await this.confirmarRepetido(vuelta);
  }

  /**
   * Pregunta al servidor si el cobro quedó registrado: 200 es que sí (se descarta el envío y no se cobra de nuevo); 404 es
   * que no (se puede repetir el mismo envío o cancelarlo). Cualquier otra respuesta deja todo como estaba.
   */
  async consultar(): Promise<void> {
    const datos = this.ultimo;
    if (!datos || this.fase() === 'consultando') return;
    const antes = this.fase() === 'no-registrado' ? 'no-registrado' : 'por-confirmar';
    this.fase.set('consultando');
    this.error.set(null);
    const respuesta = await this.preguntar(datos);
    // Descartado mientras se preguntaba: la entrada se queda en el diario y se consulta otra vez después.
    if (!respuesta) return;
    const { existe, r } = respuesta;
    if (r.ok) {
      const doc = 'folio' in r.valor ? r.valor : null;
      this.resuelto.set({
        documentoId: datos.documentoId,
        folio: doc?.folio ?? '',
        ...(doc && 'total' in doc ? { total: doc.total } : {}),
      });
    }
    if (existe === 'si') {
      this.detenerLatido();
      this.envio.descartar();
      resolverCobro(datos.documentoId);
      olvidarVencido(datos.documentoId);
      this.fase.set('registrado');
    } else if (existe === 'no') {
      this.fase.set('no-registrado');
    } else {
      // Tras un vencimiento, el 404 no resuelve nada: se dice qué hacer (IT-244, ciclo 2).
      if (estaVencido(datos.documentoId) && !r.ok && r.error.clase === 'no-existe')
        this.error.set({
          clase: 'sin-red',
          codigo: CODIGO_PLAZO_VENCIDO,
          mensaje: MENSAJE_VENCIDO_SIN_ENCONTRAR,
          recargar: false,
        });
      this.fase.set(
        antes === 'no-registrado' && estaVencido(datos.documentoId) ? 'por-confirmar' : antes,
      );
    }
  }

  /** Cancela un cobro que el servidor confirmó que no registró: la venta vuelve a capturarse. */
  cancelarEnvio(): void {
    // Lo vencido no se cancela: el servidor pudo registrarlo (IT-244, ciclo 2).
    if (this.envio.porConfirmar() && this.vencido) return;
    this.detenerLatido();
    if (this.ultimo) resolverCobro(this.ultimo.documentoId);
    this.envio.descartar();
    this.error.set(null);
    this.fase.set('captura');
  }

  /**
   * Después de recargar: lo que el diario dejó sin resolver se consulta por su identificador; no se cobra de nuevo. Con una
   * respuesta que no dice ni sí ni no (sin red, 5xx) la entrada queda en `sinConfirmar`: solo se puede consultar de nuevo,
   * y la pantalla sigue libre para otra venta distinta.
   */
  async recuperar(e: EntradaDeDiario): Promise<void> {
    // La pantalla pudo leer la lista antes de que cambiara la sesión: lo de otra persona no se toma ni se enseña.
    if (e.usuarioId !== this.usuarioId()) return;
    // Una entrada que otra pestaña viva tiene en curso no se toca: un 404 mientras envía no dice que no exista.
    if (!tomarCobro(e.documentoId)) return;
    const datos: DatosDelEnvio = {
      modo: e.tipo === 'venta' || e.tipo === 'anticipo' ? e.tipo : 'documento',
      ...(e.tipo === 'abono' ? { abono: true } : {}),
      documentoId: e.documentoId,
      pagoIds: e.pagoIds,
    };
    this.ultimo = datos;
    if (datos.modo === 'anticipo') this.modo.set(datos.modo);
    const vuelta = this.vuelta;
    await this.consultar();
    if (vuelta !== this.vuelta) return;
    if (this.fase() === 'no-registrado') {
      resolverCobro(e.documentoId);
    } else if (this.fase() === 'por-confirmar') {
      // Sin respuesta definitiva y sin cuerpo que repetir: se aparta para consultarla después.
      this.fase.set('captura');
      this.ultimo = null;
      this.sinConfirmar.update((a) => [
        ...a.filter((x) => x.documentoId !== e.documentoId),
        {
          documentoId: e.documentoId,
          modo: datos.modo,
          abono: e.tipo === 'abono',
          pagoIds: e.pagoIds,
        },
      ]);
      clearInterval(this.latidosApartados.get(e.documentoId));
      this.latidosApartados.set(
        e.documentoId,
        setInterval(() => renovarLatido(e.documentoId), INTERVALO_DEL_LATIDO_MS),
      );
    }
  }

  /** Vuelve a preguntar por una operación apartada. `si`: quedó hecha (no se repite); `no`: no existe y se libera. */
  async consultarSinConfirmar(documentoId: string): Promise<'si' | 'no' | 'desconocido'> {
    const x = this.sinConfirmar().find((y) => y.documentoId === documentoId);
    if (!x) return 'desconocido';
    const respuesta = await this.preguntar({ modo: x.modo, documentoId, pagoIds: x.pagoIds });
    if (!respuesta) return 'desconocido';
    const { existe } = respuesta;
    if (existe !== 'desconocido') {
      olvidarVencido(documentoId);
      const t = this.latidosApartados.get(documentoId);
      if (t !== undefined) clearInterval(t);
      this.latidosApartados.delete(documentoId);
      resolverCobro(documentoId);
      this.sinConfirmar.update((a) => a.filter((y) => y.documentoId !== documentoId));
    }
    return existe;
  }

  /**
   * La sesión terminó o la pantalla se limpió: el envío no pasa a otra persona. Lo que esté en el aire ya no cambia nada al
   * responder; su entrada se queda en el diario, a nombre de quien lo envió, para consultarla (IT-184). Nunca se reenvía.
   */
  descartar(): void {
    this.vuelta++;
    this.detenerLatido();
    this.latidosApartados.forEach((t) => clearInterval(t));
    this.latidosApartados.clear();
    this.sinConfirmar.set([]);
    this.envio.descartar();
    this.ultimo = null;
    this.error.set(null);
    this.resuelto.set(null);
    this.fase.set('captura');
  }

  /** Una venta nueva: se olvida lo registrado, pero nunca un envío sin respuesta. */
  nuevaVenta(): void {
    if (this.sinRespuesta) return;
    this.resuelto.set(null);
    this.error.set(null);
    this.fase.set('captura');
  }

  /** Un anticipo está completo cuando existen el anticipo **y** su pago (SPEC-VEN-003, «Si se pierde la respuesta»). */
  private async consultaDeAnticipo(id: string, pagoId: string | undefined) {
    const error: ErrorDeApi = { clase: 'servidor', mensaje: '', recargar: false };
    const sinSaber = { ok: false as const, error };
    if (!this.anticipos || !pagoId) return sinSaber;
    const vuelta = this.vuelta;
    const a = await this.anticipos.obtener(id);
    if (!a.ok) return a;
    // Descartado a media consulta: la segunda pregunta ya no sale (iría con la sesión de otra persona).
    if (vuelta !== this.vuelta) return sinSaber;
    const p = await this.pos.consultarPago(pagoId);
    return p.ok ? { ok: true as const, valor: { folio: a.valor.folio } } : p;
  }

  private consultaCruda(d: Pick<DatosDelEnvio, 'modo' | 'documentoId' | 'pagoIds'>) {
    if (d.modo === 'anticipo') return this.consultaDeAnticipo(d.documentoId, d.pagoIds[0]);
    return d.modo === 'documento' && d.pagoIds[0]
      ? this.pos.consultarPago(d.pagoIds[0])
      : this.ventas.obtenerDocumento(d.documentoId);
  }

  /**
   * `null`: se descartó mientras se preguntaba; no se toca la pantalla ni el diario. Un 404 con el envío de ese documento
   * en el aire —antes de preguntar o al llegar la respuesta—, o con uno que salió durante la consulta, no dice que no
   * vaya a quedar registrado: es `desconocido`.
   */
  private async preguntar(d: Pick<DatosDelEnvio, 'modo' | 'documentoId' | 'pagoIds'>) {
    const vuelta = this.vuelta;
    const volaba = sigueEnElAire(d.documentoId);
    const antes = salidas.get(d.documentoId);
    const r = await this.consultaCruda(d);
    if (vuelta !== this.vuelta) return null;
    const noEsta = !r.ok && r.error.clase === 'no-existe';
    const existe: 'si' | 'no' | 'desconocido' = r.ok
      ? 'si'
      : noEsta &&
          !volaba &&
          !sigueEnElAire(d.documentoId) &&
          !estaVencido(d.documentoId) &&
          salidas.get(d.documentoId) === antes
        ? 'no'
        : 'desconocido';
    return { existe, r };
  }

  private iniciarLatido(documentoId: string): void {
    this.detenerLatido();
    this.latido = setInterval(() => renovarLatido(documentoId), INTERVALO_DEL_LATIDO_MS);
  }

  private detenerLatido(): void {
    if (this.latido !== null) clearInterval(this.latido);
    this.latido = null;
  }

  private anotar(d: DatosDelEnvio, clave: string): boolean | void {
    const usuario = this.usuarioId();
    // Sin persona en sesión no se puede anotar: lo que mueve dinero no sale.
    if (usuario === null) return false;
    return anotarCobro({
      usuarioId: usuario,
      tipo: d.abono ? 'abono' : d.modo === 'anticipo' || d.modo === 'documento' ? d.modo : 'venta',
      clave,
      documentoId: d.documentoId,
      pagoIds: d.pagoIds,
    });
  }

  private aplicar(
    destino: 'aplicado' | 'no-aplicado' | 'por-confirmar',
    r: RespuestaDeEnvio,
    d: DatosDelEnvio,
  ): void {
    if (destino === 'por-confirmar') {
      this.fase.set('por-confirmar');
      if (!r.ok) this.error.set(r.error);
      return;
    }
    // Un anticipo «ya registrado» sigue en el diario (con su latido) hasta que la consulta lo confirme.
    if (d.modo === 'anticipo' && !r.ok && ANTICIPO_REPETIDO.has(r.error.codigo ?? '')) {
      this.error.set(r.error);
      this.fase.set('por-confirmar');
      return;
    }
    this.detenerLatido();
    resolverCobro(d.documentoId);
    olvidarVencido(d.documentoId);
    if (destino === 'aplicado' && r.ok) {
      this.resuelto.set(normalizar(r.valor, d));
      this.error.set(null);
      this.fase.set('registrado');
      return;
    }
    if (!r.ok) {
      // «Ya estaba registrado»: un envío anterior sí llegó. Es un éxito, no un error.
      const folio = r.error.cuerpo?.['folio'];
      if (r.error.codigo && YA_REGISTRADO.has(r.error.codigo) && typeof folio === 'string') {
        this.resuelto.set({ documentoId: d.documentoId, folio });
        this.error.set(null);
        this.fase.set('registrado');
        return;
      }
      this.error.set(r.error);
    }
    this.fase.set('captura');
  }
}

/**
 * El latido de lo que salió es del envío, no de la pantalla: `descartar()` no lo detiene. Sin él, pasada la vigencia otra
 * pestaña tomaría la entrada y la borraría con un 404 mientras el envío sigue sin responder (IT-184).
 */
function enVuelo<R>(documentoId: string, llamada: () => Promise<R>): Promise<R> {
  const vuelo = { documentoId };
  enElAire.add(vuelo);
  salidas.set(documentoId, (salidas.get(documentoId) ?? 0) + 1);
  const latido = setInterval(() => renovarLatido(documentoId), INTERVALO_DEL_LATIDO_MS);
  return llamada()
    .then((r) => {
      if (esVencimiento(r as { ok: boolean })) recordarVencido(documentoId);
      return r;
    })
    .finally(() => {
      clearInterval(latido);
      enElAire.delete(vuelo);
    });
}

function normalizar(
  v: VentaConCobro | CobroRegistrado | VentaConfirmada | AnticipoRecibido,
  d: DatosDelEnvio,
): CobroResuelto {
  if ('anticipo' in v)
    return { documentoId: v.documentoId, folio: v.folio, cambio: v.cambio, pagos: v.pagos };
  if ('aplicado' in v)
    return {
      documentoId: v.documentoId,
      folio: v.folio,
      cambio: v.cambio,
      saldoPorPagar: v.saldoPorPagar,
      pagos: v.pagos,
    };
  return {
    documentoId: d.documentoId,
    folio: v.folio,
    total: v.total,
    cambio: v.cambio,
    saldoPorPagar: v.saldoPorPagar,
    ...('pagos' in v ? { pagos: v.pagos } : {}),
  };
}
