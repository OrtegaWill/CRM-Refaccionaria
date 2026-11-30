import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { LucidePlus, LucideSearch, LucideTrash } from '@lucide/angular';
import { Aviso, Boton, Campo, Insignia, Tecla } from '@ui';

/**
 * Página de muestra del Design System (IT-002, T5). Solo existe en desarrollo (/muestra): muestra
 * cada componente en cada estado para revisarlo a ojo. Los textos son de ejemplo, no de negocio.
 */
@Component({
  selector: 'app-muestra',
  imports: [Aviso, Boton, Campo, Insignia, Tecla],
  templateUrl: './muestra.html',
  styleUrl: './muestra.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Muestra {
  protected readonly iconos = { agregar: LucidePlus, buscar: LucideSearch, eliminar: LucideTrash };
  protected readonly texto = signal('Texto de ejemplo');
  protected readonly vacio = signal('');
}
