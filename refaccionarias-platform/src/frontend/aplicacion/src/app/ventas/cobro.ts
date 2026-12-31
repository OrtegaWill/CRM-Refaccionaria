import { signal } from '@angular/core';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import type { ResultadoApi } from '@nucleo/comun/llamar-api';
import { enviadoEnDe } from '@nucleo/comun/diario-de-envios';
import {
  AVISO_SIN_DIARIO,
  AVISO_SIN_PESTANA,
  AVISO_SIN_SESION,
  pestanaDisponible,
} from '@nucleo/comun/operacion-con-diario';
import {
  type ClaveEnviada,
  type RutaDeSonda,
  consultarConSonda,
} from '@nucleo/comun/sonda-de-clave';
import {
  INTERVALO_DEL_LATIDO_MS,
  anotarCobro,
  cobrosPendientesDe,
  duenoDeEstaPestana,
  renovarLatido,
  resolverCobro,
  tomarCobro,
  type CobroPeticion,
  type CobroRegistrado,
  type EntradaDeDiario,
  type ErrorDeApi,
  type PagoConsultado,
  type PagoRegistrado,
  type PosServicio,
  type VentaConCobro,
  type VentaConCobroPeticion,
} from '@nucleo/pos';
import { reclamarCobro } from '@nucleo/pos/diario-de-cobro';
import type {
  AnticipoRecibido,
  AnticiposServicio,
  ConfirmarVentaPeticion,
  DocumentoDetalle,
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
  /** La ruta del envío (R5). `null` o ausente: no se sabe con certeza; no se sondea y un 404 queda «desconocido» (C4). */
  readonly ruta?: RutaDeSonda | null;
}

/** Lo que devuelve la consulta de «¿quedó registrado?»: el documento, el pago o el anticipo (con su folio). */
type Consultado = DocumentoDetalle | PagoConsultado | { readonly folio: string };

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
  readonly ruta?: RutaDeSonda | null;
  /** La clave de la entrada y su primer envío (`enviadoEn`, N1): con ellos se sondea (H8, DEC-214). */
  readonly clave?: ClaveEnviada;
}

/** Lo que se dice cuando un cobro anterior del mismo documento sigue sin saberse (H8, Pendientes). */
export const MENSAJE_COBRO_ANTERIOR_SIN_RESOLVER =
  'Hay un cobro anterior de este documento del que todavía no se sabe si quedó registrado. No se cobró nada: vuelva a intentarlo en un momento para consultarlo de nuevo.';
/** Lo que se dice cuando otra pestaña viva está cobrando el mismo documento. */
export const MENSAJE_COBRO_EN_OTRA_PESTANA =
  'Otra pestaña está cobrando este documento. No se cobró nada: espere a que termine.';

/**
 * La ruta a la que salió el cobro (R5 de la sonda, DEC-214): la venta con pagos a `/pos/ventas`; la que se deja pendiente o a
 * crédito a `/ven/documentos`; el cobro de un documento, el abono y el anticipo a `/pos/cobros`.
 */
export function rutaDeCobro(modo: ModoDeCobro): RutaDeSonda {
  if (modo === 'venta') return { tipo: 'venta' };
  if (modo === 'pendiente' || modo === 'credito') return { tipo: 'documento' };
  return { tipo: 'cobro' };
}

/**
 * Qué era lo que quedó en el diario (IT-284): de eso dependen los textos al recuperarlo y si tiene comprobante. `incierta`:
 * un `documento` sin ruta anotada, que pudo ser un cobro o la reversa de un abono.
 */
export type ClaseDeEntrada =
  'venta' | 'pendiente' | 'credito' | 'cobro' | 'abono' | 'reversa' | 'incierta';

export function claseDeEntrada(e: Pick<EntradaDeDiario, 'tipo' | 'ruta'>): ClaseDeEntrada {
  if (e.tipo === 'venta' || e.tipo === 'pendiente' || e.tipo === 'credito') return e.tipo;
  if (e.tipo === 'abono') return 'abono';
  if (e.tipo === 'documento' && e.ruta === 'reembolso') return 'reversa';
  if (e.tipo === 'documento' && e.ruta === 'cobro') return 'cobro';
  return 'incierta';
}

interface TextosDeRecuperacion {
  readonly consultando: string;
  readonly si: (folio?: string) => string;
  readonly no: string;
}

const conFolio = (folio?: string): string => (folio ? ` (folio ${folio})` : '');

export const TEXTOS_DE_RECUPERACION: Readonly<Record<ClaseDeEntrada, TextosDeRecuperacion>> = {
  venta: {
    consultando: 'Había un cobro sin confirmar. Consultando si quedó registrado…',
    si: (f) => `El cobro anterior sí quedó registrado${conFolio(f)}. No se cobró de nuevo.`,
    no: 'El cobro anterior no quedó registrado. Capture la venta de nuevo.',
  },
  pendiente: {
    consultando:
      'Había una venta pendiente de cobro sin confirmar. Consultando si quedó registrada…',
    si: (f) => `La venta que quedó pendiente de cobro sí se registró${conFolio(f)}. No se repitió.`,
    no: 'La venta que se iba a dejar pendiente de cobro no quedó registrada. Capture la venta de nuevo.',
  },
  credito: {
    consultando: 'Había una venta a crédito sin confirmar. Consultando si quedó registrada…',
    si: (f) => `La venta a crédito anterior sí quedó registrada${conFolio(f)}. No se repitió.`,
    no: 'La venta a crédito anterior no quedó registrada. Capture la venta de nuevo.',
  },
  cobro: {
    consultando: 'Había el cobro de un documento sin confirmar. Consultando si quedó registrado…',
    si: (f) =>
      `El cobro anterior de un documento sí quedó registrado${conFolio(f)}. No se cobró de nuevo.`,
    no: 'El cobro anterior de un documento no quedó registrado. Cóbrelo de nuevo desde Pendientes.',
  },
  abono: {
    consultando: 'Había un abono sin confirmar. Consultando si quedó registrado…',
    si: () => 'El abono anterior sí quedó registrado. No se cobró de nuevo.',
    no: 'El abono anterior no quedó registrado. Regístrelo de nuevo en Crédito, Abonos.',
  },
  reversa: {
    consultando: 'Había una reversa de abono sin confirmar. Consultando si quedó registrada…',
    si: () =>
      'La reversa de abono anterior sí quedó registrada. No se devolvió el dinero otra vez.',
    no: 'La reversa de abono anterior no quedó registrada. Repítala en Crédito, Abonos.',
  },
  incierta: {
    consultando: 'Había una operación de caja sin confirmar. Consultando si quedó registrada…',
    si: () => 'La operación de caja anterior sí quedó registrada. No se repitió.',
    no: 'La operación de caja anterior no quedó registrada. Revísela donde usted la capturó antes de repetirla.',
  },
};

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
  private readonly clases = new Map<string, ClaseDeEntrada>();

  /** Qué era la entrada recuperada de ese documento (IT-284), aunque ya se haya resuelto. */
  claseRecuperada(documentoId: string): ClaseDeEntrada {
    return this.clases.get(documentoId) ?? 'incierta';
  }

  private readonly envio = new EnvioCongelado<DatosDelEnvio, RespuestaDeEnvio>();
  private ultimo: DatosDelEnvio | null = null;
  /** La clave con la que salió (o con la que se anotó la entrada recuperada) y cuándo; sin ella no se sondea. */
  private claveEnviada: ClaveEnviada | null = null;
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

  private async lanzar(
    pedido: DatosDelEnvio,
    llamada: (clave: string) => Promise<RespuestaDeEnvio>,
  ): Promise<void> {
    const datos: DatosDelEnvio = { ...pedido, ruta: this.rutaDelEnvio(pedido.modo) };
    if (this.envio.porConfirmar() || this.fase() === 'enviando' || this.fase() === 'consultando')
      return;
    // La misma operación que quedó sin confirmar tras recargar no sale otra vez hasta saber qué pasó con la primera.
    if (this.sinConfirmar().some((x) => x.documentoId === datos.documentoId)) return;
    this.error.set(null);
    this.fase.set('enviando');
    this.modo.set(datos.modo);
    const vuelta = this.vuelta;
    // Pendientes, otra pantalla o una pestaña muerta pudieron dejar un cobro de este documento sin resolver: primero se sabe.
    if (!(await this.revisarAnterior(datos, vuelta))) return;
    this.ultimo = datos;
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
      this.claveEnviada = { clave, desde: Date.now() };
      this.iniciarLatido(datos.documentoId);
      return enVuelo(datos.documentoId, () => llamada(clave));
    });
    if (resuelto && vuelta === this.vuelta)
      this.aplicar(resuelto.destino, resuelto.resultado, datos);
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
    const respuesta = await this.preguntar(datos, this.claveEnviada);
    // Descartado mientras se preguntaba: la entrada se queda en el diario y se consulta otra vez después.
    if (!respuesta) return;
    const { existe, r, cerrada } = respuesta;
    if (r.ok) {
      const doc = 'folio' in r.valor ? r.valor : null;
      this.resuelto.set({
        documentoId: datos.documentoId,
        folio: doc?.folio ?? '',
        ...(doc && 'total' in doc && typeof doc.total === 'number' ? { total: doc.total } : {}),
      });
    }
    if (existe === 'si') {
      this.detenerLatido();
      this.envio.descartar();
      resolverCobro(datos.documentoId);
      this.fase.set('registrado');
    } else if (existe === 'no') {
      // R3: la sonda cerró la clave; el envío congelado ya no puede confirmarse y no se ofrece repetirlo.
      if (cerrada) {
        this.detenerLatido();
        this.envio.descartar();
        this.claveEnviada = null;
        resolverCobro(datos.documentoId);
      }
      this.fase.set('no-registrado');
    } else {
      this.fase.set(antes);
    }
  }

  /** Cancela un cobro que el servidor confirmó que no registró: la venta vuelve a capturarse. */
  cancelarEnvio(): void {
    this.detenerLatido();
    if (this.ultimo) resolverCobro(this.ultimo.documentoId);
    this.envio.descartar();
    this.claveEnviada = null;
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
    const mia = cobrosPendientesDe(e.usuarioId).some(
      (x) => x.documentoId === e.documentoId && x.dueno === duenoDeEstaPestana(),
    );
    if (mia) {
      if (!tomarCobro(e.documentoId)) return;
    } else {
      const antes = this.vuelta;
      const tomada = await this.reclamar(e.usuarioId, e.documentoId);
      if (!tomada || antes !== this.vuelta || e.usuarioId !== this.usuarioId()) return;
      // Mientras se preguntaba pudo salir otro envío desde aquí: no se pisa. La entrada queda a nombre de esta pestaña.
      if (this.envio.porConfirmar() || ['enviando', 'consultando'].includes(this.fase())) return;
      e = tomada;
    }
    const datos = datosDeEntrada(e);
    this.ultimo = datos;
    this.claveEnviada = claveDeEntrada(e);
    this.clases.set(e.documentoId, claseDeEntrada(e));
    // El modo es el de la entrada: lo que no es una venta no se anuncia ni vacía el ticket como si lo fuera (IT-284).
    this.modo.set(datos.modo);
    const vuelta = this.vuelta;
    await this.consultar();
    if (vuelta !== this.vuelta) return;
    if (this.fase() === 'no-registrado') {
      resolverCobro(e.documentoId);
    } else if (this.fase() === 'por-confirmar') {
      // Sin respuesta definitiva y sin cuerpo que repetir: se aparta para consultarla después.
      this.fase.set('captura');
      this.ultimo = null;
      const clave = this.claveEnviada;
      this.claveEnviada = null;
      this.sinConfirmar.update((a) => [
        ...a.filter((x) => x.documentoId !== e.documentoId),
        {
          documentoId: e.documentoId,
          modo: datos.modo,
          abono: e.tipo === 'abono',
          pagoIds: e.pagoIds,
          ruta: datos.ruta ?? null,
          ...(clave ? { clave } : {}),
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
    const respuesta = await this.preguntar(
      { modo: x.modo, documentoId, pagoIds: x.pagoIds, ruta: x.ruta ?? null },
      x.clave ?? null,
    );
    if (!respuesta) return 'desconocido';
    const { existe } = respuesta;
    if (existe !== 'desconocido') {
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
    this.clases.clear();
    this.envio.descartar();
    this.ultimo = null;
    this.claveEnviada = null;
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
  private preguntar(
    d: Pick<DatosDelEnvio, 'modo' | 'documentoId' | 'pagoIds' | 'ruta'>,
    clave: ClaveEnviada | null,
  ) {
    const vuelta = this.vuelta;
    const antes = salidas.get(d.documentoId);
    // El adaptador de crédito (abonos y reversas, fuera de IT-267) no trae sonda: ahí todo sigue como antes.
    const pos = this.pos as Partial<Pick<PosServicio, 'sondar'>>;
    const sondar = typeof pos.sondar === 'function' ? pos.sondar.bind(this.pos) : null;
    // Con la ruta dudosa no se sondea (C4: otra ruta da un «no» falso) y un 404 no basta para decir «no»: `desconocido`.
    const ruta = d.ruta ?? null;
    return consultarConSonda<Consultado>({
      consulta: () => this.consultaCruda(d) as Promise<ResultadoApi<Consultado>>,
      sonda: !sondar ? null : ruta ? (k) => sondar(ruta, k) : sinRutaCierta,
      clave,
      enElAire: () => sigueEnElAire(d.documentoId) || salidas.get(d.documentoId) !== antes,
      vigente: () => vuelta === this.vuelta,
    });
  }

  /**
   * Antes de cobrar un documento: si el diario tiene un cobro suyo sin resolver (Pendientes, otra pantalla, una pestaña muerta),
   * se consulta y, ante un 404, se sondea con su clave. Solo un «no» deja salir el nuevo. Sin persona, sin la marca de la
   * pestaña o con otra pestaña viva cobrándolo, no sale nada. `false`: no sale.
   */
  private async revisarAnterior(datos: DatosDelEnvio, vuelta: number): Promise<boolean> {
    const parar = (mensaje: string): false => {
      if (vuelta === this.vuelta) {
        this.error.set({ clase: 'regla', mensaje, recargar: false });
        this.fase.set('captura');
      }
      return false;
    };
    const usuario = this.usuarioId();
    if (usuario === null) return parar(AVISO_SIN_SESION);
    const hayPestana = await pestanaDisponible();
    if (vuelta !== this.vuelta) return false;
    if (!hayPestana) return parar(AVISO_SIN_PESTANA);
    const doc = datos.documentoId;
    if (!cobrosPendientesDe(usuario).some((x) => x.documentoId === doc)) return true;
    const previa = await this.reclamar(usuario, doc);
    if (vuelta !== this.vuelta) return false;
    if (!previa) return parar(MENSAJE_COBRO_EN_OTRA_PESTANA);
    const x = await this.preguntar(datosDeEntrada(previa), claveDeEntrada(previa));
    if (!x || vuelta !== this.vuelta) return false;
    if (x.existe === 'no') {
      resolverCobro(doc);
      return true;
    }
    if (x.existe === 'si') {
      resolverCobro(doc);
      const v = x.r.ok ? (x.r.valor as { folio?: unknown }) : null;
      this.resuelto.set({ documentoId: doc, folio: typeof v?.folio === 'string' ? v.folio : '' });
      this.fase.set('registrado');
      return false;
    }
    return parar(MENSAJE_COBRO_ANTERIOR_SIN_RESOLVER);
  }

  /**
   * La entrada de ese documento, si esta pestaña puede hacerse cargo. A una pestaña cerrada se le toma sin esperar solo si hay
   * sonda: sin ella un 404 recién cerrada diría «no» con su envío quizá todavía en camino (IT-329).
   */
  private reclamar(usuarioId: string, documentoId: string): Promise<EntradaDeDiario | null> {
    const pos = this.pos as Partial<Pick<PosServicio, 'sondar'>>;
    return reclamarCobro(usuarioId, documentoId, typeof pos.sondar === 'function');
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
    const ruta = d.ruta?.tipo;
    return anotarCobro({
      usuarioId: usuario,
      tipo: d.abono ? 'abono' : d.modo,
      clave,
      documentoId: d.documentoId,
      pagoIds: d.pagoIds,
      ...(ruta === 'venta' || ruta === 'documento' || ruta === 'cobro' || ruta === 'reembolso'
        ? { ruta }
        : {}),
    });
  }

  /**
   * A qué ruta sale este envío. El adaptador de crédito manda el «cobro de documento» a otra ruta (la reversa de un abono, a
   * `/pos/reembolsos`) y dice cuál, o `null` si no la conoce (B1 de la revisión de IT-267).
   */
  private rutaDelEnvio(modo: ModoDeCobro): RutaDeSonda | null {
    const pos = this.pos as { readonly rutaDelEnvio?: RutaDeSonda | null };
    if ('rutaDelEnvio' in pos) return pos.rutaDelEnvio ?? null;
    return rutaDeCobro(modo);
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

/** Lo que se envió, según la entrada del diario (solo identificadores). */
function datosDeEntrada(e: EntradaDeDiario): DatosDelEnvio {
  return {
    modo: e.tipo === 'abono' ? 'documento' : e.tipo,
    ...(e.tipo === 'abono' ? { abono: true } : {}),
    documentoId: e.documentoId,
    pagoIds: e.pagoIds,
    ruta: rutaDeEntrada(e),
  };
}

/**
 * La ruta del envío según la entrada (R5, C4). Si la anota, esa. Sin ella, un `documento` pudo ser la reversa de un abono
 * (`/pos/reembolsos`) y una `venta` sin pagos, una venta pendiente (`/ven/documentos`): la ruta no se sabe, `null`. Los demás
 * tipos solo salen a una ruta.
 */
export function rutaDeEntrada(
  e: Pick<EntradaDeDiario, 'tipo' | 'pagoIds' | 'ruta'>,
): RutaDeSonda | null {
  if (e.ruta) return { tipo: e.ruta };
  if (e.tipo === 'documento' || e.tipo === 'abono') return null;
  if (e.tipo === 'venta' && e.pagoIds.length === 0) return null;
  return rutaDeCobro(e.tipo);
}

/** Sonda de una ruta que no se sabe: no sale nada y la lectura es «desconocido» (C1), así un 404 no da «no». */
const sinRutaCierta = (): Promise<ResultadoApi<unknown>> =>
  Promise.resolve({ ok: false, error: { clase: 'servidor', mensaje: '', recargar: false } });

const claveDeEntrada = (e: EntradaDeDiario): ClaveEnviada => ({
  clave: e.clave,
  desde: enviadoEnDe(e),
});

/**
 * El latido de lo que salió es del envío, no de la pantalla: `descartar()` no lo detiene. Sin él, pasada la vigencia otra
 * pestaña tomaría la entrada y la borraría con un 404 mientras el envío sigue sin responder (IT-184).
 */
function enVuelo<R>(documentoId: string, llamada: () => Promise<R>): Promise<R> {
  const vuelo = { documentoId };
  enElAire.add(vuelo);
  salidas.set(documentoId, (salidas.get(documentoId) ?? 0) + 1);
  const latido = setInterval(() => renovarLatido(documentoId), INTERVALO_DEL_LATIDO_MS);
  return llamada().finally(() => {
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
