import { computed, signal } from '@angular/core';
import type {
  BuscadorDeMostrador,
  ErrorDeApi,
  ResultadoApi,
  ResultadoDeMostrador,
  RespuestaDeMostrador,
} from '@nucleo/ventas';

export type EstadoDeLectura = 'esperando' | 'sin-resultados' | 'varios' | 'error';

/** Un código leído (con el lector o escrito) que todavía no terminó de entrar al ticket. */
export interface Lectura {
  readonly id: number;
  readonly codigo: string;
  /** El ticket al que pertenece (su `documentoId`): un resultado de otro ticket jamás entra a este. */
  readonly ticket: string;
  readonly estado: EstadoDeLectura;
  /** Con `varios`: las opciones entre las que hay que elegir. */
  readonly resultados: readonly ResultadoDeMostrador[];
  readonly error: ErrorDeApi | null;
}

interface Interna extends Lectura {
  readonly promesa: Promise<ResultadoApi<RespuestaDeMostrador>>;
  readonly aborto: AbortController;
}

/** Cuánto se espera una búsqueda antes de darla por perdida y avisar (no deja colgada la cola). */
export const TOPE_DE_BUSQUEDA_MS = 10_000;
export const MENSAJE_BUSQUEDA_LENTA = 'La búsqueda tardó demasiado.';

const mismoCodigo = (a: string, b: string) => a.trim().toLowerCase() === b.trim().toLowerCase();

/**
 * Cola de lectura del mostrador (IT-033, revisión). Un lector de código de barras puede leer varios códigos antes de que
 * llegue la primera respuesta: **cada Enter entra a la cola, en orden, y agrega su propio resultado**.
 *
 * - **La cola es de UN ticket.** Cada lectura lleva la identidad del ticket en que se leyó (`ticketActual()`, su
 *   `documentoId`); un resultado cuyo ticket ya no es el actual se descarta siempre. Así cancelar, dejar en espera,
 *   recuperar otra venta, cobrar, cambiar de persona o salir de la sesión quedan cubiertos aunque alguien olvide vaciarla.
 *   `vaciar()` además **aborta** las búsquedas en curso: una petición colgada no detiene las lecturas del ticket nuevo.
 * - Cada búsqueda sale en cuanto se lee el código, pero sus resultados se aplican **en el orden de lectura**.
 * - El mismo código dos veces suma dos. Un código sin resultado, con varios o con error (también por tardar demasiado) no
 *   detiene a los siguientes y queda a la vista hasta atenderlo. Con lecturas esperando o sin atender no se puede cobrar.
 * Es independiente de las sugerencias que se muestran al escribir, que sí descartan la respuesta vieja.
 */
export class ColaDeLectura {
  private readonly _lecturas = signal<readonly Interna[]>([]);
  /** El último ticket que la cola vio: para descartar lo del anterior aunque nadie la vacíe. */
  private ticketVisto = '';
  private numero = 0;
  private drenando = false;
  private esperas: (() => void)[] = [];

  /** Solo las del ticket actual. */
  readonly lecturas = computed<readonly Lectura[]>(() =>
    this._lecturas().filter((l) => l.ticket === this.ticketActual()),
  );
  readonly esperando = computed(() => this.lecturas().filter((l) => l.estado === 'esperando'));
  readonly porAtender = computed(() => this.lecturas().filter((l) => l.estado !== 'esperando'));
  /** Hay algo sin terminar: esperando respuesta o sin atender. */
  readonly ocupada = computed(() => this.lecturas().length > 0);

  constructor(
    private readonly buscador: BuscadorDeMostrador,
    /** Agrega el resultado al ticket. */
    private readonly agregar: (r: ResultadoDeMostrador) => void,
    /** La identidad del ticket actual. */
    private readonly ticketActual: () => string,
    private readonly topeMs = TOPE_DE_BUSQUEDA_MS,
  ) {
    this.ticketVisto = ticketActual();
  }

  /** Entra un código leído: se busca de inmediato y se agrega en su turno. */
  encolar(codigo: string): void {
    const q = codigo.trim();
    if (!q) return;
    this.sincronizar();
    this.poner(++this.numero, q);
  }

  /** Vuelve a buscar una lectura con error o sin resultados: entra de nuevo a la cola. */
  reintentar(id: number): void {
    this.sincronizar();
    const l = this.lecturas().find((x) => x.id === id);
    if (!l || l.estado === 'esperando') return;
    this._lecturas.update((ls) => ls.filter((x) => x.id !== id));
    this.poner(id, l.codigo);
  }

  /** Se eligió uno de los resultados de una lectura con varios. */
  elegir(id: number, r: ResultadoDeMostrador): void {
    this.sincronizar();
    if (!this.lecturas().some((l) => l.id === id)) return;
    this._lecturas.update((ls) => ls.filter((x) => x.id !== id));
    this.agregar(r);
  }

  descartar(id: number): void {
    this._lecturas.update((ls) => ls.filter((x) => x.id !== id));
  }

  /**
   * Empezó otro ticket (o terminó la sesión): lo que sigue en vuelo ya no entra a ningún ticket y sus búsquedas se
   * abortan, para que una colgada no detenga las del ticket nuevo.
   */
  vaciar(): void {
    for (const l of this._lecturas()) l.aborto.abort();
    this._lecturas.set([]);
    this.ticketVisto = this.ticketActual();
    this.avisarSiTermino();
  }

  /** Se resuelve cuando ya no queda ninguna lectura esperando respuesta (cada búsqueda tiene su tope de tiempo). */
  alTerminar(): Promise<void> {
    if (this.esperando().length === 0) return Promise.resolve();
    return new Promise((resolver) => this.esperas.push(resolver));
  }

  /** Si cambió el ticket sin que nadie vaciara la cola, lo del anterior se descarta aquí. */
  private sincronizar(): void {
    const actual = this.ticketActual();
    if (actual === this.ticketVisto) return;
    this.ticketVisto = actual;
    for (const l of this._lecturas().filter((x) => x.ticket !== actual)) l.aborto.abort();
    this._lecturas.update((ls) => ls.filter((x) => x.ticket === actual));
  }

  private poner(id: number, codigo: string): void {
    const aborto = new AbortController();
    const l: Interna = {
      id,
      codigo,
      ticket: this.ticketActual(),
      estado: 'esperando',
      resultados: [],
      error: null,
      aborto,
      promesa: this.buscarConTope(codigo, aborto),
    };
    // En el orden en que se leyeron, aunque una reintentada vuelva a entrar después.
    this._lecturas.update((ls) => [...ls, l].sort((a, b) => a.id - b.id));
    void this.drenar();
  }

  /** La búsqueda, abortable y con tope de tiempo: nunca deja la cola esperando para siempre. */
  private buscarConTope(
    codigo: string,
    aborto: AbortController,
  ): Promise<ResultadoApi<RespuestaDeMostrador>> {
    const errorDe = (mensaje: string): ResultadoApi<RespuestaDeMostrador> => ({
      ok: false,
      error: { clase: 'sin-red', mensaje, recargar: false },
    });
    return new Promise((resolver) => {
      const reloj = setTimeout(() => {
        resolver(errorDe(MENSAJE_BUSQUEDA_LENTA));
        aborto.abort();
      }, this.topeMs);
      const terminar = (r: ResultadoApi<RespuestaDeMostrador>) => {
        clearTimeout(reloj);
        resolver(r);
      };
      aborto.signal.addEventListener('abort', () => terminar(errorDe('Búsqueda cancelada.')));
      this.buscador
        .buscar(codigo, { signal: aborto.signal })
        .then(terminar, () => terminar(errorDe('No se pudo buscar.')));
    });
  }

  /** Aplica las respuestas en el orden de lectura: la primera esperando se resuelve antes que las que siguen. */
  private async drenar(): Promise<void> {
    if (this.drenando) return;
    this.drenando = true;
    try {
      for (;;) {
        const primera = this._lecturas().find((l) => l.estado === 'esperando');
        if (!primera) break;
        const r = await primera.promesa;
        // Se descartó, se vació la cola o el ticket ya no es este: no se aplica nada.
        if (!this._lecturas().some((l) => l === primera)) continue;
        if (primera.ticket !== this.ticketActual()) {
          this.sincronizar();
          continue;
        }
        this.resolver(primera, r);
      }
    } finally {
      this.drenando = false;
      this.avisarSiTermino();
    }
  }

  private avisarSiTermino(): void {
    if (this.esperando().length > 0) return;
    const e = this.esperas;
    this.esperas = [];
    for (const r of e) r();
  }

  private resolver(l: Interna, r: ResultadoApi<RespuestaDeMostrador>): void {
    const quitar = () => this._lecturas.update((ls) => ls.filter((x) => x !== l));
    const cambiar = (c: Partial<Lectura>) =>
      this._lecturas.update((ls) => ls.map((x) => (x === l ? { ...x, ...c } : x)));
    if (!r.ok) return cambiar({ estado: 'error', error: r.error });
    const datos = r.valor.datos;
    if (datos.length === 0) return cambiar({ estado: 'sin-resultados' });
    // Uno solo, o el primero es exactamente el código leído: no hay duda de qué producto es.
    if (datos.length === 1 || mismoCodigo(datos[0].codigo, l.codigo)) {
      quitar();
      this.agregar(datos[0]);
      return;
    }
    cambiar({ estado: 'varios', resultados: datos });
  }
}
