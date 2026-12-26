import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import type { LucideIconData } from '@lucide/angular';
import { Icono } from '../iconos/icono';
import {
  ICONO_ADVERTENCIA,
  ICONO_CORRECTO,
  ICONO_INFORMACION,
  ICONO_PELIGRO,
} from '../iconos/iconos-de-aviso';

export type TonoAviso = 'correcto' | 'advertencia' | 'peligro' | 'informacion';

// Iconos como datos, no como componentes: cada componente de Lucide entra al paquete inicial con su plantilla (IT-878).
const ICONOS: Record<TonoAviso, LucideIconData> = {
  correcto: ICONO_CORRECTO,
  advertencia: ICONO_ADVERTENCIA,
  peligro: ICONO_PELIGRO,
  informacion: ICONO_INFORMACION,
};

/**
 * Aviso en línea (diseno-interfaz.md §4 y §9). Dice qué hacer: el contenido proyectado debe
 * incluir la siguiente acción. Un aviso de peligro es `role="alert"`; los demás son una región
 * `role="status"` (`aria-live` cortés). Nunca se comunica solo con color: lleva icono y texto.
 */
@Component({
  selector: 'ui-aviso',
  imports: [Icono],
  templateUrl: './aviso.html',
  styleUrl: './aviso.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '[attr.data-tono]': 'tono()',
    '[attr.role]': 'tono() === "peligro" ? "alert" : "status"',
  },
})
export class Aviso {
  readonly tono = input<TonoAviso>('informacion');
  /** Título opcional en negritas, antes del mensaje. */
  readonly titulo = input<string | null>(null);

  protected readonly icono = computed(() => ICONOS[this.tono()]);
}
