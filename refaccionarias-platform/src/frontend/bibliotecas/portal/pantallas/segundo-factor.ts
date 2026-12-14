import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { FormularioSegundoFactor } from './formulario-segundo-factor';

/** Segundo paso de la entrada (SPEC-SYN-003 §8.3, DEC-086): obligatorio para todos. */
@Component({
  selector: 'app-portal-segundo-factor',
  imports: [FormularioSegundoFactor],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1 class="oculto-visual">Segundo factor</h1>
    <app-portal-formulario-segundo-factor
      titulo="Escribe el código de tu aplicación"
      (listo)="continuar()"
    />
  `,
  styles: `
    .oculto-visual {
      position: absolute;
      width: 1px;
      height: 1px;
      overflow: hidden;
      clip-path: inset(50%);
      white-space: nowrap;
    }
  `,
})
export class SegundoFactorDelPortal {
  private readonly router = inject(Router);
  private readonly ruta = inject(ActivatedRoute);

  protected continuar(): void {
    void this.router.navigate(['../sesiones'], { relativeTo: this.ruta });
  }
}
