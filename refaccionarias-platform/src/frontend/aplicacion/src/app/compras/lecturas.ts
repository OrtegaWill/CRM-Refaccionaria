import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { Boton } from '@ui';
import type { ColaDeLectura } from '../ventas/cola-de-lectura';

/**
 * Los códigos leídos que todavía no terminaron de entrar a la captura (IT-038, L29): esperando respuesta, sin resultado, con
 * error o con varios resultados. Nada se pierde en silencio: cada uno queda a la vista hasta atenderlo (elegir, reintentar o
 * descartar). Es la lista de `ColaDeLectura`, la misma del mostrador.
 */
@Component({
  selector: 'app-lecturas',
  imports: [Boton],
  template: `
    @if (cola().lecturas().length > 0) {
      <section class="lecturas" aria-live="polite" aria-label="Códigos leídos" data-lecturas>
        <ul class="recepciones">
          @for (l of cola().lecturas(); track l.id) {
            <li [attr.data-lectura]="l.id" [attr.data-estado]="l.estado">
              <span>
                <code>{{ l.codigo }}</code>
                @switch (l.estado) {
                  @case ('esperando') {
                    Buscando…
                  }
                  @case ('sin-resultados') {
                    Ese código no está en esta compra. No se sumó nada.
                  }
                  @case ('error') {
                    {{ l.error?.mensaje }} No se sumó; reintenta.
                  }
                  @case ('varios') {
                    Hay varios productos: elige cuál sumar.
                  }
                }
              </span>
              <span class="acciones-fila">
                @if (l.estado === 'varios') {
                  @for (r of l.resultados; track r.conceptoId) {
                    <button
                      uiBoton
                      type="button"
                      data-elegir-lectura
                      [attr.aria-label]="'Sumar ' + r.nombre"
                      (click)="cola().elegir(l.id, r)"
                    >
                      {{ r.codigo }} · {{ r.nombre }}
                    </button>
                  }
                }
                @if (l.estado === 'error' || l.estado === 'sin-resultados') {
                  <button
                    uiBoton
                    type="button"
                    data-reintentar-lectura
                    [attr.aria-label]="'Reintentar ' + l.codigo"
                    (click)="cola().reintentar(l.id)"
                  >
                    Reintentar
                  </button>
                }
                @if (l.estado !== 'esperando') {
                  <button
                    uiBoton
                    type="button"
                    variante="fantasma"
                    data-descartar-lectura
                    [attr.aria-label]="'Descartar ' + l.codigo"
                    (click)="cola().descartar(l.id)"
                  >
                    Descartar
                  </button>
                }
              </span>
            </li>
          }
        </ul>
      </section>
    }
  `,
  styleUrl: './estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Lecturas {
  readonly cola = input.required<ColaDeLectura>();
}
