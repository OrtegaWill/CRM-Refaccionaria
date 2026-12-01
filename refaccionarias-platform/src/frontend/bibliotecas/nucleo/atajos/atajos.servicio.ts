import { Dialog } from '@angular/cdk/dialog';
import { DOCUMENT } from '@angular/common';
import { DestroyRef, Injectable, computed, inject, signal } from '@angular/core';

/** Alcances del servicio (diseno-interfaz.md §7): el diálogo abierto manda sobre la pantalla y esta sobre el global. */
export type AlcanceAtajo = 'global' | 'pantalla' | 'dialogo';

/**
 * Teclas que el navegador o el sistema usan y que la aplicación nunca captura (§7): ayuda,
 * recargar, barra de direcciones, navegación con cursor y las tres últimas.
 */
export const TECLAS_RESERVADAS: readonly string[] = ['F1', 'F5', 'F6', 'F7', 'F10', 'F11', 'F12'];

export interface OpcionesAtajo {
  /** Tecla con modificadores: `F9`, `Escape`, `Ctrl+K`. */
  readonly tecla: string;
  readonly alcance: AlcanceAtajo;
  /** Texto corto para la barra de estado (por ejemplo «Cobrar»). Sin él, el atajo no se muestra. */
  readonly descripcion?: string;
  /** Devuelve `false` para dejar pasar el evento (no se cancela ni se da por atendido). */
  readonly accion: () => void | boolean;
}

interface Registro extends OpcionesAtajo {
  readonly id: number;
  readonly normalizada: string;
}

export interface AtajoVisible {
  readonly tecla: string;
  readonly descripcion: string;
}

const ORDEN_ALCANCE: Record<AlcanceAtajo, number> = { dialogo: 0, pantalla: 1, global: 2 };

/** Pone la tecla en su forma única: `ctrl+k` y `Ctrl+K` son la misma. */
export function normalizarTecla(tecla: string): string {
  const partes = tecla.split('+').map((p) => p.trim());
  const principal = partes.pop() ?? '';
  const mods = new Set(partes.map((m) => m.toLowerCase()));
  const nombre = nombreDeTecla(principal);
  return [
    mods.has('ctrl') ? 'Ctrl' : '',
    mods.has('alt') ? 'Alt' : '',
    mods.has('shift') ? 'Shift' : '',
    nombre,
  ]
    .filter(Boolean)
    .join('+');
}

function nombreDeTecla(tecla: string): string {
  if (tecla.length === 1) return tecla.toUpperCase();
  if (/^f\d{1,2}$/i.test(tecla)) return tecla.toUpperCase();
  return /^esc(ape)?$/i.test(tecla) ? 'Escape' : tecla;
}

function teclaDelEvento(e: KeyboardEvent): string {
  const nombre = nombreDeTecla(e.key);
  return [e.ctrlKey ? 'Ctrl' : '', e.altKey ? 'Alt' : '', e.shiftKey ? 'Shift' : '', nombre]
    .filter(Boolean)
    .join('+');
}

/**
 * Servicio único de atajos de teclado (diseno-interfaz.md §7). Una sola escucha en el documento.
 * - Alcances global, pantalla y diálogo. Con un panel o diálogo abierto, solo corren los atajos de
 *   alcance `dialogo`; los demás se callan y el navegador conserva su tecla.
 * - Con el mismo alcance y la misma tecla gana el último registrado.
 * - F1, F5, F6, F7, F10, F11 y F12 no se pueden registrar ni se cancelan nunca.
 * - Una tecla mantenida (repetición) no vuelve a disparar la acción: un F9 de más cobraría dos veces.
 * - `suspender(true)` apaga todo (pantalla bloqueada).
 */
@Injectable({ providedIn: 'root' })
export class AtajosServicio {
  private readonly documento = inject(DOCUMENT);
  private readonly dialogo = inject(Dialog);
  private readonly registros = signal<readonly Registro[]>([]);
  private readonly _suspendido = signal(false);
  private siguiente = 0;

  readonly suspendido = this._suspendido.asReadonly();
  /** Atajos con descripción, para la barra de estado, en el orden en que se registraron. */
  readonly visibles = computed<readonly AtajoVisible[]>(() => {
    const vistos = new Set<string>();
    const lista: AtajoVisible[] = [];
    for (const r of this.registros()) {
      if (!r.descripcion || vistos.has(r.normalizada)) continue;
      vistos.add(r.normalizada);
      lista.push({ tecla: r.normalizada.replace('+', ' '), descripcion: r.descripcion });
    }
    return lista;
  });

  constructor() {
    const alPulsar = (e: Event) => this.atender(e as KeyboardEvent);
    this.documento.addEventListener('keydown', alPulsar, true);
    inject(DestroyRef).onDestroy(() =>
      this.documento.removeEventListener('keydown', alPulsar, true),
    );
  }

  /** Registra un atajo y devuelve la función que lo da de baja. */
  registrar(opciones: OpcionesAtajo): () => void {
    const normalizada = normalizarTecla(opciones.tecla);
    if (TECLAS_RESERVADAS.includes(normalizada)) {
      throw new Error(
        `La tecla ${normalizada} está reservada y no se puede capturar (diseno-interfaz.md §7).`,
      );
    }
    const registro: Registro = { ...opciones, id: ++this.siguiente, normalizada };
    this.registros.update((r) => [...r, registro]);
    return () => this.registros.update((r) => r.filter((x) => x.id !== registro.id));
  }

  suspender(valor: boolean): void {
    this._suspendido.set(valor);
  }

  private atender(e: KeyboardEvent): void {
    if (e.defaultPrevented || e.isComposing || this._suspendido()) return;
    const tecla = teclaDelEvento(e);
    if (TECLAS_RESERVADAS.includes(tecla)) return;
    const conDialogo = this.dialogo.openDialogs.length > 0;
    const candidatos = this.registros()
      .filter(
        (r) =>
          r.normalizada === tecla &&
          (conDialogo ? r.alcance === 'dialogo' : r.alcance !== 'dialogo'),
      )
      .sort((a, b) => ORDEN_ALCANCE[a.alcance] - ORDEN_ALCANCE[b.alcance] || b.id - a.id);
    for (const r of candidatos) {
      if (e.repeat) {
        e.preventDefault();
        return;
      }
      if (r.accion() !== false) {
        e.preventDefault();
        return;
      }
    }
  }
}
