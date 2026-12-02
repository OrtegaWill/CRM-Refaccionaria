import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { Boton, RefSuperposicion } from '@ui';
import { PasosDeVehiculo, VehiculoElegido } from './pasos-de-vehiculo';

/**
 * Elige el vehículo en contexto de la búsqueda (SPEC-AUT-001 §5.1; FR-AUT-009). Los mismos pasos que la navegación por
 * vehículo, en un diálogo: al elegir el motor se cierra con el vehículo. Esc cierra sin cambiar nada.
 */
@Component({
  selector: 'app-dialogo-de-vehiculo',
  imports: [Boton, PasosDeVehiculo],
  template: `
    <div class="formulario">
      <p class="texto">
        Elige marca, modelo, año y motor. Con el vehículo, la búsqueda muestra primero lo que aplica
        y dice cuándo hay que verificar.
      </p>
      <app-pasos-de-vehiculo (elegida)="ref.cerrar($event)" />
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar()">Cancelar</button>
      </div>
    </div>
  `,
  styleUrls: ['../administracion/compartido/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DialogoDeVehiculo {
  protected readonly ref = inject<RefSuperposicion<VehiculoElegido>>(RefSuperposicion);
}
