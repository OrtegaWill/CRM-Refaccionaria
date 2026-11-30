import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import {
  LucideCircleCheck,
  LucideDynamicIcon,
  LucideIconInput,
  LucideInfo,
  LucideOctagonExclamationPoint,
  LucideTriangleExclamationPoint,
} from '@lucide/angular';

export type TonoAviso = 'correcto' | 'advertencia' | 'peligro' | 'informacion';

const ICONOS: Record<TonoAviso, LucideIconInput> = {
  correcto: LucideCircleCheck,
  advertencia: LucideTriangleExclamationPoint,
  peligro: LucideOctagonExclamationPoint,
  informacion: LucideInfo,
};

/**
 * Aviso en línea (diseno-interfaz.md §4 y §9). Dice qué hacer: el contenido proyectado debe
 * incluir la siguiente acción. Un aviso de peligro es `role="alert"`; los demás son una región
 * `role="status"` (`aria-live` cortés). Nunca se comunica solo con color: lleva icono y texto.
 */
@Component({
  selector: 'ui-aviso',
  imports: [LucideDynamicIcon],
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
