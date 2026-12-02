import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import type { PropietarioDeUnidad } from '@nucleo/terceros';
import { Aviso, DATOS_SUPERPOSICION } from '@ui';

export interface DatosDePropietarios {
  readonly propietarios: readonly PropietarioDeUnidad[];
  readonly error: string | null;
  readonly fecha: (iso: string | null) => string;
}

/** Historial de vigencias de una unidad, del más reciente al más antiguo (BR-TER-004). */
@Component({
  selector: 'app-propietarios-de-unidad',
  imports: [Aviso],
  template: `
    @if (datos.error) {
      <ui-aviso tono="peligro" data-error>{{ datos.error }}</ui-aviso>
    }
    <ul class="lista" aria-label="Propietarios de la unidad">
      @for (p of datos.propietarios; track p.desde) {
        <li>
          <span>
            <strong>{{ p.nombre }}</strong>
            · desde {{ datos.fecha(p.desde) }}
            {{ p.hasta ? 'hasta ' + datos.fecha(p.hasta) : '(propietario actual)' }}
          </span>
        </li>
      }
    </ul>
  `,
  styleUrl: '../administracion/compartido/estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PropietariosDeUnidad {
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDePropietarios;
}
