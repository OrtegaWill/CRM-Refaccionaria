import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { Boton, EstadoVacio } from '@ui';
import { DATOS_SECCIONES } from '../cascaron/secciones';

/**
 * Lo que se ve al llegar por la dirección a un módulo que el tipo de esta PC no admite (IT-029, C4; BR-SYN-003): dice
 * que **esta PC** no lo abre, no que falte un permiso. El nombre sale de la sección conocida, nunca de lo que traiga la
 * dirección.
 */
@Component({
  selector: 'app-modulo-no-admitido',
  imports: [Boton, EstadoVacio],
  template: `
    <h1 class="titulo">{{ titulo }}</h1>
    <ui-estado-vacio
      variante="error"
      [titulo]="'Esta PC no abre ' + (nombre ? nombre : 'ese módulo')"
      descripcion="El tipo de esta PC no incluye ese módulo. Úsalo desde otra PC de la sucursal o pide al administrador que cambie el tipo de esta PC."
    >
      <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
    </ui-estado-vacio>
  `,
  styles: '.titulo { margin: 0 0 var(--space-4); font: var(--text-title); }',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ModuloNoAdmitido {
  private readonly router = inject(Router);
  protected readonly nombre =
    DATOS_SECCIONES.find(
      (s) => s.id === inject(ActivatedRoute).snapshot.queryParamMap.get('seccion'),
    )?.titulo ?? '';
  protected readonly titulo = this.nombre || 'Módulo no disponible';

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
