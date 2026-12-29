import { signal } from '@angular/core';
import { pestanaLista, pestanaViva } from './diario-de-envios';
import { EnvioCongelado, EnvioResuelto, ResultadoEnviable } from './envio-congelado';
import type { ResultadoApi } from './llamar-api';
import type { CandadosLike } from './pestana';
import { type ClaveEnviada, consultarConSonda } from './sonda-de-clave';

/**
 * `enviando` y `consultando` bloquean la pantalla; `por-confirmar` y `no-registrada` solo dejan repetir ese envío o consultarlo;
 * `otra-pestana` es que otra pestaña viva tiene una operación en curso del mismo grupo: aquí no se captura nada nuevo.
 */
export type FaseDeOperacion =
  'libre' | 'enviando' | 'por-confirmar' | 'consultando' | 'no-registrada' | 'otra-pestana';

/** Lo que una entrada del diario tiene para esta clase: su identificador, su dueño y los datos con los que se envió. */
export interface EntradaConDatos<D> {
  readonly id: string;
  readonly dueno: string;
  readonly datos: D;
  /** La `Idempotency-Key` con la que salió y su primer envío: con ellos se sondea (H8, DEC-214). */
  readonly clave?: string;
  /** El latido de la entrada: solo cuenta si falta `enviadoEn` (entrada de antes). */
  readonly latido?: number;
  /** El primer envío; la vigencia de la clave se cuenta desde aquí, no desde el latido (N1). */
  readonly enviadoEn?: number;
}

/** Lo que el diario dejó sin resolver al recargar y qué dijo el servidor. */
export type OperacionRecuperada<D> = D & { readonly existe: 'si' | 'no' | 'desconocido' };

/** Cómo se conecta esta operación con el diario de su módulo (cada módulo tiene el suyo, con su clave de almacenamiento). */
export interface AdaptadorDeDiario<D> {
  readonly usuarioId: () => string | null;
  /** Pregunta al servidor si la operación quedó registrada: 200 sí, 404 no. */
  readonly consulta: (d: D) => Promise<ResultadoApi<unknown>>;
  /**
   * La sonda de la clave (H8, DEC-214; `sonda-de-clave.ts`): la misma ruta del envío original, con su clave y sin cuerpo.
   * Con ella un 404 de la consulta ya no es «no» por sí solo: se sondea. Sin ella (compras, inventarios) todo sigue como antes.
   */
  readonly sonda?: (d: D, clave: string) => Promise<ResultadoApi<unknown>>;
  readonly idDe: (d: D) => string;
  /** El grupo al que pertenece (la compra, el documento): una pestaña viva con algo en curso de él bloquea a las demás. */
  readonly grupoDe: (d: D) => string;
  /** `false`: no se pudo escribir y el primer envío no sale (DEC-195, DEC-196). */
  readonly anotar: (usuarioId: string, d: D, clave: string) => boolean | void;
  /** Sin persona en sesión no se puede anotar: si esto dice `true`, el envío no sale (DEC-196). */
  readonly exigeDiario?: (d: D) => boolean;
  readonly renovarLatido: (id: string) => void;
  readonly sinResolver: (usuarioId: string, grupo: string) => readonly EntradaConDatos<D>[];
  readonly deOtraPestana: (usuarioId: string, grupo: string) => readonly EntradaConDatos<D>[];
  readonly tomar: (id: string, ahora?: number, abandonada?: boolean) => boolean;
  readonly resolver: (id: string) => void;
  readonly intervaloDelLatidoMs: number;
  /**
   * La clase de operación dentro de su grupo (recepción, devolución…). Con una recuperada «desconocido» de la misma clase y
   * el mismo grupo no sale otra igual hasta saber qué pasó con la primera; las de otra clase no se bloquean.
   */
  readonly claseDe?: (d: D) => string;
}

/**
 * Una operación que mueve inventario o dinero, con su respuesta posiblemente perdida (L27, L29). Envuelve el `EnvioCongelado`
 * (misma clave y mismo cuerpo hasta tener una respuesta definitiva) y anota en el diario local, **antes** de salir y en cada
 * repetición, la clave y el identificador. Mientras no se sabe si el servidor la aplicó, **no sale nada más**: solo ese mismo
 * envío o la consulta de si ya está registrado. Nunca se recalcula ni se edita. La espera de `pestanaLista()` vive aquí, no en
 * cada pantalla; con `desconocido` no se resuelve la entrada; otra pestaña viva avisa y bloquea; una cerrada se recupera al
 * instante (Web Locks).
 */
/** Lo que se dice cuando `pestanaLista()` se rechaza (IT-109): sin la marca de la pestaña no hay exclusión entre pestañas. */
export const AVISO_SIN_PESTANA =
  'No se envió nada: no hay espacio en este navegador para asegurar que otra pestaña no haga la misma operación. Libere espacio de almacenamiento y recargue la página.';
/** Lo que se dice cuando, por lo mismo, no se puede comprobar nada (IT-110). */
export const AVISO_SIN_PESTANA_AL_COMPROBAR =
  'No se pudo comprobar: no hay espacio en este navegador para asegurar que otra pestaña no esté con la misma operación. Libere espacio de almacenamiento y recargue la página.';
/** Lo que se dice cuando no hay persona en sesión: sin ella no se puede anotar y el envío no sale (DEC-196). */
export const AVISO_SIN_SESION =
  'No se envió nada: no hay una sesión activa para anotar la operación. Vuelva a entrar e inténtelo de nuevo.';
/** Lo que se dice cuando no se pudo anotar el envío en el diario: no salió (DEC-195, DEC-196). */
export const AVISO_SIN_DIARIO =
  'No se envió nada: no hay espacio en este navegador para anotar la operación. Libere espacio de almacenamiento y vuelva a intentarlo.';
/** Como `pestanaLista()`, sin rechazarse: `false` es que no se puede enviar. */
export const pestanaDisponible = (): Promise<boolean> =>
  pestanaLista().then(
    () => true,
    () => false,
  );

/**
 * Los envíos de esta pestaña que siguen en el aire, aunque su operación ya se haya descartado (IT-182): mientras no responden,
 * un 404 de la consulta no dice que no vayan a quedar registrados, así que su entrada del diario no se borra.
 */
const enElAire = new Set<{ readonly id: string }>();
const sigueEnElAire = (id: string): boolean => [...enElAire].some((x) => x.id === id);

export class OperacionConDiario<D, R extends ResultadoEnviable> {
  readonly fase = signal<FaseDeOperacion>('libre');
  /** Lo que el diario recuperó (al abrir la pantalla o al comprobar de nuevo): la pantalla lo muestra. */
  readonly recuperadas = signal<readonly OperacionRecuperada<D>[]>([]);

  /** No se pudo consultar por falta de la marca de la pestaña: la pantalla muestra `AVISO_SIN_PESTANA_AL_COMPROBAR`. */
  readonly sinPestana = signal(false);

  private readonly envio = new EnvioCongelado<D, R>();
  private ultimo: D | null = null;
  private latido: ReturnType<typeof setInterval> | null = null;
  private grupoAjeno: string | null = null;
  /** La clave con la que salió el envío de esta pantalla y cuándo salió por última vez. */
  private claveEnviada: ClaveEnviada | null = null;
  /** Las claves de las recuperadas, por identificador, para sondearlas al comprobar de nuevo. */
  private readonly clavesRecuperadas = new Map<string, ClaveEnviada>();
  /** Cambia al descartar: lo que responda de antes ya no toca la pantalla ni el diario. */
  private vuelta = 0;
  /** La vuelta en la que hay un «comprobar de nuevo» de otra pestaña en curso: no se encima otro. */
  private comprobandoAjena: number | null = null;

  constructor(private readonly diario: AdaptadorDeDiario<D>) {}

  /** Hay un envío del que no se sabe si se aplicó (o que el servidor dijo no haber recibido y se puede repetir). */
  get hayEnvio(): boolean {
    return this.envio.porConfirmar();
  }

  /** Con algo sin resolver no se captura ni se envía nada distinto. */
  get ocupada(): boolean {
    return this.fase() !== 'libre';
  }

  /** ¿Una recuperada sin resolver de la misma clase y grupo impide enviar esto? Solo con `claseDe`. */
  bloqueaA(datos: D): boolean {
    const clase = this.diario.claseDe;
    if (!clase) return false;
    return this.recuperadas().some(
      (r) =>
        r.existe === 'desconocido' &&
        this.diario.grupoDe(r) === this.diario.grupoDe(datos) &&
        clase(r) === clase(datos),
    );
  }

  /** Hay recuperadas de las que el servidor no pudo decir nada (sin red, 5xx): se pueden volver a consultar. */
  get hayDesconocidas(): boolean {
    return this.recuperadas().some((r) => r.existe === 'desconocido');
  }

  /**
   * Vuelve a preguntar por las recuperadas «desconocido». Las que ya se saben salen de ese estado (`si` o `no`, y su entrada
   * del diario se resuelve: quedan libres). Devuelve cuántas siguen sin saberse.
   */
  async consultarRecuperadas(): Promise<number> {
    const vuelta = this.vuelta;
    // Sin la marca de la pestaña (IT-109) no se consulta ni se resuelve: la entrada puede ser de otra pestaña viva que aún
    // envía, y un 404 la borraría. Todo sigue «desconocido».
    if (!(await this.puedeComprobar()))
      return this.recuperadas().filter((r) => r.existe === 'desconocido').length;
    if (vuelta !== this.vuelta) return 0;
    const nuevas: OperacionRecuperada<D>[] = [];
    for (const r of this.recuperadas()) {
      if (r.existe !== 'desconocido') {
        nuevas.push(r);
        continue;
      }
      // Los datos son los de la entrada, sin el `existe` que se le agregó al recuperarla.
      const d = { ...r, existe: undefined } as unknown as D;
      const id = this.diario.idDe(d);
      const k = this.clavesRecuperadas.get(id);
      const x = await this.consultarEntrada(
        { id, dueno: '', datos: d, ...(k ? { clave: k.clave, enviadoEn: k.desde } : {}) },
        vuelta,
      );
      if (!x) return 0;
      nuevas.push(x);
    }
    this.recuperadas.set(nuevas);
    return nuevas.filter((r) => r.existe === 'desconocido').length;
  }

  async enviar(
    datos: D,
    llamada: (clave: string) => Promise<R>,
  ): Promise<EnvioResuelto<D, R> | null> {
    if (this.ocupada || this.bloqueaA(datos)) return null;
    const vuelta = this.vuelta;
    // Se ocupa de inmediato: un segundo clic mientras se espera la identidad de la pestaña no manda otra cosa.
    this.fase.set('enviando');
    // Hasta saber cuál es el dueño de esta pestaña (si era un duplicado) no se toca el diario.
    const hayPestana = await pestanaDisponible();
    // Descartada mientras esperaba: no sale nada.
    if (vuelta !== this.vuelta) return null;
    if (!hayPestana) {
      this.fase.set('libre');
      const error = { clase: 'regla', mensaje: AVISO_SIN_PESTANA, recargar: false };
      return { destino: 'no-aplicado', resultado: { ok: false, error } as unknown as R, datos };
    }
    // Otra pestaña viva tiene algo en curso de este grupo: no se envía nada hasta que termine.
    if (this.otraPestanaTieneAlgo(this.diario.grupoDe(datos), true)) return null;
    this.ultimo = datos;
    // Una vez que salió, las repeticiones no dependen de poder reescribir: la anotación ya está.
    let salio = false;
    const vuelo = { id: this.diario.idDe(datos) };
    const resuelto = await this.envio.enviar(datos, (clave) => {
      if (this.anotar(datos, clave) === false && !salio) {
        const mensaje = this.diario.usuarioId() === null ? AVISO_SIN_SESION : AVISO_SIN_DIARIO;
        const error = { clase: 'regla', mensaje, recargar: false };
        return Promise.resolve({ ok: false, error } as unknown as R);
      }
      salio = true;
      this.claveEnviada = { clave, desde: Date.now() };
      this.iniciarLatido(vuelo.id);
      enElAire.add(vuelo);
      // El latido de lo que salió es del vuelo, no de la pantalla: `descartar()` no lo detiene. Sin él, pasada la vigencia otra
      // pestaña tomaría la entrada y la borraría con un 404 mientras el envío sigue sin responder (IT-182).
      const latidoDelVuelo = setInterval(
        () => this.diario.renovarLatido(vuelo.id),
        this.diario.intervaloDelLatidoMs,
      );
      return llamada(clave).finally(() => {
        clearInterval(latidoDelVuelo);
        enElAire.delete(vuelo);
      });
    });
    return vuelta === this.vuelta ? this.cerrar(resuelto) : null;
  }

  /** Repite exactamente el envío congelado: la misma llamada, el mismo cuerpo y la misma clave. */
  async reintentar(): Promise<EnvioResuelto<D, R> | null> {
    if (!this.envio.porConfirmar() || this.fase() === 'enviando' || this.fase() === 'consultando')
      return null;
    this.fase.set('enviando');
    const vuelta = this.vuelta;
    const resuelto = await this.envio.reintentar();
    return vuelta === this.vuelta ? this.cerrar(resuelto) : null;
  }

  /**
   * Pregunta si la operación quedó registrada. `si`: se descarta el envío y no se repite; `no`: se puede repetir el mismo
   * envío o cancelarlo; `desconocido`: todo queda como estaba.
   */
  async consultar(): Promise<'si' | 'no' | 'desconocido'> {
    const vuelta = this.vuelta;
    // Sin la marca de la pestaña (IT-109) no se consulta ni se resuelve nada.
    if (!(await this.puedeComprobar()) || vuelta !== this.vuelta) return 'desconocido';
    if (this.fase() === 'otra-pestana') {
      // «Comprobar de nuevo»: si la otra pestaña ya terminó o murió, esta vuelve a quedar libre. Con Web Locks, una pestaña
      // cerrada se sabe al instante (no hay que esperar a que venza su latido) y se recupera lo que dejó.
      // Un segundo clic no libera la pantalla mientras el primero todavía consulta lo que tomó.
      if (this.grupoAjeno !== null && this.comprobandoAjena !== vuelta) {
        const grupo = this.grupoAjeno;
        this.comprobandoAjena = vuelta;
        try {
          await this.recuperarAbandonadas(grupo, vuelta);
        } finally {
          if (this.comprobandoAjena === vuelta) this.comprobandoAjena = null;
        }
        if (vuelta === this.vuelta) this.otraPestanaTieneAlgo(grupo);
      }
      return 'desconocido';
    }
    const datos = this.ultimo;
    if (!datos || this.fase() === 'consultando') return 'desconocido';
    const antes = this.fase() === 'no-registrada' ? 'no-registrada' : 'por-confirmar';
    this.fase.set('consultando');
    const x = await this.preguntar(datos, this.claveEnviada, vuelta);
    // Descartada mientras se preguntaba: la entrada se queda en el diario y se consulta otra vez después.
    if (!x || vuelta !== this.vuelta) return 'desconocido';
    if (x.existe === 'si') {
      this.terminar(datos);
      return 'si';
    }
    if (x.existe === 'no') {
      // R3: la sonda cerró la clave; el envío congelado ya no puede confirmarse y no se ofrece repetirlo.
      if (x.cerrada) {
        this.detenerLatido();
        this.diario.resolver(this.diario.idDe(datos));
        this.envio.descartar();
        this.claveEnviada = null;
      }
      this.fase.set('no-registrada');
      return 'no';
    }
    this.fase.set(antes);
    return 'desconocido';
  }

  /** Cancela un envío que el servidor confirmó que no registró: la captura vuelve a quedar disponible. */
  cancelarEnvio(): void {
    if (this.ultimo) this.terminar(this.ultimo);
  }

  /**
   * Después de recargar: lo que el diario dejó sin resolver de este grupo se consulta por su identificador; no se repite.
   * Una entrada que otra pestaña viva tiene en curso no se toca.
   */
  async recuperar(grupo: string): Promise<readonly OperacionRecuperada<D>[]> {
    const usuario = this.diario.usuarioId();
    if (usuario === null) return [];
    const vuelta = this.vuelta;
    // Sin esto, una pestaña duplicada tomaría como propia la operación viva de la original, la consultaría y, con un 404
    // mientras la original aún envía, la borraría.
    const hayPestana = await pestanaDisponible();
    if (vuelta !== this.vuelta) return [];
    if (!hayPestana) {
      // Sin exclusión no se toma ni se resuelve nada: lo pendiente queda «desconocido», a la vista y bloqueando.
      const pendientes = [
        ...this.diario.sinResolver(usuario, grupo),
        ...this.diario.deOtraPestana(usuario, grupo),
      ].map((e): OperacionRecuperada<D> => ({ ...e.datos, existe: 'desconocido' }));
      this.recuperadas.set(pendientes);
      this.sinPestana.set(pendientes.length > 0);
      return pendientes;
    }
    this.otraPestanaTieneAlgo(grupo);
    const recuperadas: OperacionRecuperada<D>[] = [];
    for (const e of this.diario.sinResolver(usuario, grupo)) {
      if (!this.diario.tomar(e.id)) continue;
      const x = await this.consultarEntrada(e, vuelta);
      if (!x) return [];
      recuperadas.push(x);
    }
    this.recuperadas.set(recuperadas);
    return recuperadas;
  }

  /**
   * La sesión terminó o la pantalla se limpió: el envío no pasa a otra persona. Lo que esté en el aire ya no cambia nada al
   * responder; su entrada se queda en el diario, a nombre de quien la envió, para consultarla (IT-182). Nunca se reenvía.
   */
  descartar(): void {
    this.vuelta++;
    this.detenerLatido();
    this.envio.descartar();
    this.ultimo = null;
    this.claveEnviada = null;
    this.clavesRecuperadas.clear();
    this.grupoAjeno = null;
    this.recuperadas.set([]);
    this.sinPestana.set(false);
    this.fase.set('libre');
  }

  private async puedeComprobar(): Promise<boolean> {
    const si = await pestanaDisponible();
    this.sinPestana.set(!si);
    return si;
  }

  /** `null`: la operación se descartó mientras se preguntaba; no se resuelve nada. */
  private async consultarEntrada(
    e: EntradaConDatos<D>,
    vuelta: number,
  ): Promise<OperacionRecuperada<D> | null> {
    const clave = e.clave ? { clave: e.clave, desde: e.enviadoEn ?? e.latido ?? Date.now() } : null;
    const x = await this.preguntar(e.datos, clave, vuelta);
    if (!x) return null;
    const existe = x.existe;
    // Con «desconocido» (error de red, 5xx, sonda sin respuesta) no se sabe nada: la entrada queda sin resolver.
    if (existe !== 'desconocido') {
      this.diario.resolver(e.id);
      this.clavesRecuperadas.delete(e.id);
    } else if (clave) this.clavesRecuperadas.set(e.id, clave);
    return { ...e.datos, existe };
  }

  /** Consulta y, con sonda, ante un 404 sondea (R1, R2, R4). `null`: se descartó mientras se preguntaba. */
  private preguntar(d: D, clave: ClaveEnviada | null, vuelta: number) {
    const id = this.diario.idDe(d);
    const sonda = this.diario.sonda;
    return consultarConSonda({
      consulta: () => this.diario.consulta(d),
      sonda: sonda ? (k) => sonda(d, k) : null,
      clave,
      enElAire: () => sigueEnElAire(id),
      vigente: () => vuelta === this.vuelta,
    });
  }

  /** Con Web Locks: lo de una pestaña que ya se cerró se recupera ya, aunque su latido sea reciente. */
  private async recuperarAbandonadas(grupo: string, vuelta: number): Promise<void> {
    const usuario = this.diario.usuarioId();
    if (usuario === null) return;
    const nuevas: OperacionRecuperada<D>[] = [];
    for (const e of this.diario.deOtraPestana(usuario, grupo)) {
      if ((await pestanaViva(e.dueno)) !== false) continue;
      if (vuelta !== this.vuelta) return;
      const tomada = await this.tomarDeMuerta(usuario, grupo, e, vuelta);
      // Si se descartó justo después de tomarla, queda en el diario a nombre de esta pestaña, para consultarla.
      if (vuelta !== this.vuelta) return;
      if (!tomada) continue;
      const x = await this.consultarEntrada(e, vuelta);
      if (!x) return;
      nuevas.push(x);
    }
    if (nuevas.length > 0) this.recuperadas.update((a) => [...a, ...nuevas]);
  }

  /**
   * Toma la entrada de una pestaña que los candados dan por muerta sin que dos pestañas puedan tomarla (IT-337). El diario no
   * sirve de árbitro (`tomar` con `abandonada` no mira el dueño y otra pestaña puede leerlo antes de ver la toma):
   * - con el candado de la dueña en la mano (un instante) se sabe que sigue muerta: si volvió al recargar, no se le quita;
   * - el candado de la toma, de ese envío y de esa dueña, se queda mientras esta pestaña viva: nadie más la toma;
   * - ya con él se relee el diario: la entrada debe seguir siendo de esa dueña y de ese envío.
   * Si los candados fallan no se toma y queda la espera del latido. Sin gestor `pestanaViva` no da a nadie por muerto; solo
   * una pestaña sustituida llega aquí sin él, y no hay otro árbitro que el diario.
   */
  private tomarDeMuerta(
    usuario: string,
    grupo: string,
    e: EntradaConDatos<D>,
    vuelta: number,
  ): Promise<boolean> {
    const candados = (globalThis.navigator as unknown as { locks?: CandadosLike } | undefined)
      ?.locks;
    if (!candados) return Promise.resolve(this.diario.tomar(e.id, undefined, true));
    const toma = `diario-toma:${grupo}:${e.id}:${e.dueno}:${e.clave ?? ''}`;
    const sigueIgual = (): boolean =>
      [
        ...this.diario.deOtraPestana(usuario, grupo),
        ...this.diario.sinResolver(usuario, grupo),
      ].some((x) => x.id === e.id && x.dueno === e.dueno && x.clave === e.clave);
    return new Promise((resolver) => {
      const nada = (): void => resolver(false);
      candados
        .request(`pos-pestana-${e.dueno}`, { ifAvailable: true }, (duena) => {
          if (!duena) {
            nada();
            return undefined;
          }
          return new Promise<void>((soltar) => {
            const fin = (tomada: boolean): void => {
              resolver(tomada);
              soltar();
            };
            candados
              .request(toma, { ifAvailable: true }, (mia) => {
                const tomada =
                  !!mia &&
                  vuelta === this.vuelta &&
                  sigueIgual() &&
                  this.diario.tomar(e.id, undefined, true);
                fin(tomada);
                return tomada ? new Promise<never>(() => undefined) : undefined;
              })
              .catch(() => fin(false));
          });
        })
        .catch(nada);
    });
  }

  /** ¿Otra pestaña viva de esta persona tiene algo en curso de ese grupo? Deja la fase al día en un sentido y en el otro. */
  private otraPestanaTieneAlgo(grupo: string, desdeEnvio = false): boolean {
    const usuario = this.diario.usuarioId();
    if (usuario === null) return false;
    const hay = this.diario.deOtraPestana(usuario, grupo).length > 0;
    if (desdeEnvio) {
      // Venía de `enviar`, que ocupó la fase mientras esperaba: o sigue (no hay nadie más) o queda avisando.
      this.grupoAjeno = hay ? grupo : null;
      this.fase.set(hay ? 'otra-pestana' : 'enviando');
    } else if (hay && this.fase() === 'libre') {
      this.grupoAjeno = grupo;
      this.fase.set('otra-pestana');
    } else if (!hay && this.fase() === 'otra-pestana') {
      this.grupoAjeno = null;
      this.fase.set('libre');
    }
    return hay;
  }

  private cerrar(r: EnvioResuelto<D, R> | null): EnvioResuelto<D, R> | null {
    if (!r) {
      this.fase.set('libre');
      return null;
    }
    if (r.destino === 'por-confirmar') {
      this.fase.set('por-confirmar');
      return r;
    }
    this.terminar(r.datos);
    return r;
  }

  private terminar(d: D): void {
    this.claveEnviada = null;
    this.detenerLatido();
    this.diario.resolver(this.diario.idDe(d));
    this.envio.descartar();
    this.fase.set('libre');
  }

  private anotar(d: D, clave: string): boolean | void {
    const usuario = this.diario.usuarioId();
    if (usuario === null) return this.diario.exigeDiario?.(d) ? false : undefined;
    return this.diario.anotar(usuario, d, clave);
  }

  private iniciarLatido(id: string): void {
    this.detenerLatido();
    this.latido = setInterval(
      () => this.diario.renovarLatido(id),
      this.diario.intervaloDelLatidoMs,
    );
  }

  private detenerLatido(): void {
    if (this.latido !== null) clearInterval(this.latido);
    this.latido = null;
  }
}
