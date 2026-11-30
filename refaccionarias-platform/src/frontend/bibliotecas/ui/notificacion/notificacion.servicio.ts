import { Injectable, computed, signal } from '@angular/core';

/** Duración por omisión de una notificación breve (diseno-interfaz.md §4): 3 segundos. */
export const DURACION_NOTIFICACION = 3000;

/** Por qué se detiene el tiempo de una notificación (SC-007). */
export type MotivoPausa = 'cursor' | 'foco';

export interface OpcionesNotificacion {
  /** Milisegundos en pantalla; 3000 por omisión. */
  duracion?: number;
  /**
   * Con `true` la notificación sustituye a la que se ve y a las que esperan («una a la vez»).
   * Con `false` (por omisión) se pone en cola y se muestra cuando termine la anterior.
   */
  reemplazar?: boolean;
}

export interface Notificacion {
  readonly id: number;
  readonly texto: string;
  readonly duracion: number;
}

/**
 * Notificaciones breves (diseno-interfaz.md §4 y §9): confirmaciones no críticas, sin tomar el
 * foco. El servicio solo guarda el estado; las dibuja `<ui-notificaciones />`, que la aplicación
 * pone una sola vez. Lo que bloquea al usuario no va aquí: va en un aviso en línea o un diálogo.
 *
 * Ejemplo: `inject(NotificacionServicio).mostrar('Cliente guardado')`.
 */
@Injectable({ providedIn: 'root' })
export class NotificacionServicio {
  private readonly cola = signal<readonly Notificacion[]>([]);
  private siguiente = 0;
  private temporizador: ReturnType<typeof setTimeout> | null = null;

  /** La notificación que se ve ahora, o `null`. */
  readonly actual = computed(() => this.cola()[0] ?? null);
  /** Cuántas esperan su turno. */
  readonly enEspera = computed(() => Math.max(0, this.cola().length - 1));
  private readonly enPausa = signal(false);
  /** `true` mientras el cursor o el foco detienen el tiempo de la que se ve (SC-007). */
  readonly pausada = this.enPausa.asReadonly();

  mostrar(texto: string, opciones: OpcionesNotificacion = {}): number {
    const duracion =
      opciones.duracion !== undefined && opciones.duracion > 0
        ? opciones.duracion
        : DURACION_NOTIFICACION;
    const nueva: Notificacion = { id: ++this.siguiente, texto, duracion };
    this.cola.update((c) => (opciones.reemplazar ? [nueva] : [...c, nueva]));
    this.programar();
    return nueva.id;
  }

  /** Cierra una notificación (la que se ve, si no se indica `id`). */
  cerrar(id?: number): void {
    const objetivo = id ?? this.cola()[0]?.id;
    if (objetivo === undefined) return;
    this.cola.update((c) => c.filter((n) => n.id !== objetivo));
    this.programar();
  }

  /** Vacía la cola y detiene el temporizador. */
  limpiar(): void {
    this.cola.set([]);
    this.programar();
  }

  /**
   * Detiene el tiempo de la que se ve mientras el usuario la señala con el cursor o tiene el foco
   * dentro (SC-007, WCAG 2.2.1). Cada motivo es independiente: el tiempo corre de nuevo solo
   * cuando ya no queda ninguno.
   */
  pausar(motivo: MotivoPausa): void {
    if (this.actual() === null) return;
    this.pausas.add(motivo);
    if (this.temporizador !== null) {
      clearTimeout(this.temporizador);
      this.temporizador = null;
      this.restante = Math.max(0, this.venceEn - Date.now());
    }
    this.enPausa.set(true);
  }

  /** Quita un motivo de pausa; sin motivos, la notificación sigue con el tiempo que le quedaba. */
  reanudar(motivo: MotivoPausa): void {
    if (!this.pausas.delete(motivo) || this.pausas.size > 0) return;
    this.enPausa.set(false);
    const cabeza = this.cola()[0];
    if (cabeza && this.temporizador === null) this.arrancar(cabeza, this.restante);
  }

  /** Arranca el tiempo de la que se ve; solo reinicia si cambió la cabeza de la cola. */
  private programar(): void {
    const cabeza = this.cola()[0] ?? null;
    if (this.temporizador !== null && this.idProgramado === cabeza?.id) return;
    if (this.temporizador === null && this.idProgramado === cabeza?.id && cabeza) return;
    if (this.temporizador !== null) clearTimeout(this.temporizador);
    this.temporizador = null;
    this.idProgramado = cabeza?.id ?? null;
    // Otra notificación: empieza sin pausa; las pausas eran de la anterior (su nodo ya no existe).
    this.pausas.clear();
    this.enPausa.set(false);
    if (cabeza) this.arrancar(cabeza, cabeza.duracion);
  }

  private arrancar(cabeza: Notificacion, ms: number): void {
    this.venceEn = Date.now() + ms;
    this.temporizador = setTimeout(() => {
      this.temporizador = null;
      this.idProgramado = null;
      this.cerrar(cabeza.id);
    }, ms);
  }

  private idProgramado: number | null = null;
  private venceEn = 0;
  private restante = 0;
  private readonly pausas = new Set<MotivoPausa>();
}
