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
  readonly estado: EstadoDeLectura;
  /** Con `varios`: las opciones entre las que hay que elegir. */
  readonly resultados: readonly ResultadoDeMostrador[];
  readonly error: ErrorDeApi | null;
}

interface Interna extends Lectura {
  readonly promesa: Promise<ResultadoApi<RespuestaDeMostrador>>;
}

const mismoCodigo = (a: string, b: string) => a.trim().toLowerCase() === b.trim().toLowerCase();

/**
 * Cola de lectura del mostrador (IT-033, revisión). Un lector de código de barras puede leer varios códigos antes de que
 * llegue la primera respuesta: **cada Enter entra a la cola, en orden, y agrega su propio resultado**. Nunca se descarta una
 * lectura porque llegó otra después.
 *
 * - Cada búsqueda sale en cuanto se lee el código (no espera a las anteriores), pero **sus resultados se aplican en el orden
 *   de lectura**, aunque las respuestas lleguen revueltas.
 * - El mismo código dos veces suma dos.
 * - Un código que no existe, que da varios resultados o cuya búsqueda falla **no detiene a los siguientes** y queda a la vista
 *   hasta atenderlo (elegir, reintentar o descartar): nada se pierde en silencio.
 * - Con lecturas esperando o sin atender no se puede cobrar (`ocupada`).
 * Es independiente de las sugerencias que se muestran al escribir, que sí descartan la respuesta vieja.
 */
export class ColaDeLectura {
  private readonly _lecturas = signal<readonly Interna[]>([]);
  private numero = 0;
  private drenando = false;

  readonly lecturas = computed<readonly Lectura[]>(() => this._lecturas());
  readonly esperando = computed(() => this._lecturas().filter((l) => l.estado === 'esperando'));
  readonly porAtender = computed(() => this._lecturas().filter((l) => l.estado !== 'esperando'));
  /** Hay algo sin terminar: esperando respuesta o sin atender. */
  readonly ocupada = computed(() => this._lecturas().length > 0);

  constructor(
    private readonly buscador: BuscadorDeMostrador,
    /** Agrega el resultado al ticket. */
    private readonly agregar: (r: ResultadoDeMostrador) => void,
  ) {}

  /** Entra un código leído: se busca de inmediato y se agrega en su turno. */
  encolar(codigo: string): void {
    const q = codigo.trim();
    if (!q) return;
    this.poner(++this.numero, q);
  }

  /** Vuelve a buscar una lectura con error o sin resultados: entra de nuevo a la cola. */
  reintentar(id: number): void {
    const l = this._lecturas().find((x) => x.id === id);
    if (!l || l.estado === 'esperando') return;
    this._lecturas.update((ls) => ls.filter((x) => x.id !== id));
    this.poner(id, l.codigo);
  }

  /** Se eligió uno de los resultados de una lectura con varios. */
  elegir(id: number, r: ResultadoDeMostrador): void {
    if (!this._lecturas().some((l) => l.id === id)) return;
    this._lecturas.update((ls) => ls.filter((x) => x.id !== id));
    this.agregar(r);
  }

  descartar(id: number): void {
    this._lecturas.update((ls) => ls.filter((x) => x.id !== id));
  }

  /** La sesión terminó o se limpió la pantalla: lo que sigue en vuelo ya no entra a ningún ticket. */
  vaciar(): void {
    this._lecturas.set([]);
  }

  private poner(id: number, codigo: string): void {
    const l: Interna = {
      id,
      codigo,
      estado: 'esperando',
      resultados: [],
      error: null,
      promesa: this.buscador.buscar(codigo),
    };
    // En el orden en que se leyeron, aunque una reintentada vuelva a entrar después.
    this._lecturas.update((ls) => [...ls, l].sort((a, b) => a.id - b.id));
    void this.drenar();
  }

  /** Aplica las respuestas en el orden de lectura: la primera esperando se resuelve antes que las que siguen. */
  private async drenar(): Promise<void> {
    if (this.drenando) return;
    this.drenando = true;
    try {
      for (;;) {
        const primera = this._lecturas().find((l) => l.estado === 'esperando');
        if (!primera) break;
        let r: ResultadoApi<RespuestaDeMostrador>;
        try {
          r = await primera.promesa;
        } catch {
          r = {
            ok: false,
            error: { clase: 'sin-red', mensaje: 'No se pudo buscar.', recargar: false },
          };
        }
        // Si la lectura se descartó o se vació la cola mientras esperaba, no se aplica nada.
        if (!this._lecturas().some((l) => l === primera)) continue;
        this.resolver(primera, r);
      }
    } finally {
      this.drenando = false;
    }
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
