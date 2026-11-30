import { ChangeDetectionStrategy, Component } from '@angular/core';

/**
 * Rótulo de atajo de teclado (diseno-interfaz.md §4). Solo muestra la tecla; el comportamiento
 * del atajo vive en el servicio de atajos del núcleo. Ejemplo: `<kbd uiTecla>F9</kbd>`.
 */
@Component({
  selector: 'kbd[uiTecla]',
  template: '<ng-content />',
  styleUrl: './tecla.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Tecla {}
