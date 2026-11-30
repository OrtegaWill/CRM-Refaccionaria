import { Injectable, computed, signal } from '@angular/core';

/** Duración por omisión de una notificación breve (diseno-interfaz.md §4): 3 segundos. */
export const DURACION_NOTIFICACION = 3000;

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

  /** Arranca el tiempo de la que se ve; solo reinicia si cambió la cabeza de la cola. */
  private programar(): void {
    const cabeza = this.cola()[0] ?? null;
    if (this.temporizador !== null && this.idProgramado === cabeza?.id) return;
    if (this.temporizador !== null) clearTimeout(this.temporizador);
    this.temporizador = null;
    this.idProgramado = cabeza?.id ?? null;
    if (cabeza) {
      this.temporizador = setTimeout(() => {
        this.temporizador = null;
        this.idProgramado = null;
        this.cerrar(cabeza.id);
      }, cabeza.duracion);
    }
  }

  private idProgramado: number | null = null;
}
