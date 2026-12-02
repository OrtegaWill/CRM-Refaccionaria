import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import type { ResumenDeSeccion } from '@nucleo/automotriz';

/** Las secciones del paquete, en el orden del contrato (SPEC-AUT-001 §5.1). */
export const SECCIONES_DEL_PAQUETE: readonly string[] = [
  'marcas',
  'modelos',
  'configuraciones',
  'tiposParte',
  'partes',
  'aplicaciones',
  'referenciasCruzadas',
  'sinonimos',
  'reglasNormalizacion',
  'vinculos',
  'numerosAlternos',
];

/** El resumen de una versión por sección: creados, actualizados, sin cambio y retirados. Solo muestra lo que dice el servidor. */
@Component({
  selector: 'app-tabla-de-resumen',
  template: `
    @if (filas().length > 0) {
      <table class="tabla-simple" aria-label="Resumen por sección" data-resumen-secciones>
        <thead>
          <tr>
            <th scope="col">Sección</th>
            <th scope="col" class="cifra">Creados</th>
            <th scope="col" class="cifra">Actualizados</th>
            <th scope="col" class="cifra">Sin cambio</th>
            <th scope="col" class="cifra">Retirados</th>
          </tr>
        </thead>
        <tbody>
          @for (f of filas(); track f.seccion) {
            <tr>
              <th scope="row">{{ f.seccion }}</th>
              <td class="cifra">{{ f.r.creados }}</td>
              <td class="cifra">{{ f.r.actualizados }}</td>
              <td class="cifra">{{ f.r.sinCambio }}</td>
              <td class="cifra">{{ f.r.retirados }}</td>
            </tr>
          }
        </tbody>
      </table>
    }
  `,
  styleUrls: ['../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TablaDeResumen {
  readonly resumen = input.required<Readonly<Record<string, ResumenDeSeccion>>>();
  protected readonly filas = computed(() => {
    const r = this.resumen() ?? {};
    const conocidas = SECCIONES_DEL_PAQUETE.filter((s) => r[s]);
    const otras = Object.keys(r).filter((s) => !SECCIONES_DEL_PAQUETE.includes(s));
    return [...conocidas, ...otras].map((seccion) => ({ seccion, r: r[seccion] }));
  });
}
