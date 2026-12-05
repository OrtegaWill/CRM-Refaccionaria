import {
  ChangeDetectionStrategy,
  Component,
  effect,
  inject,
  input,
  signal,
  untracked,
} from '@angular/core';
import { formatearMoneda } from '@nucleo';
import type { ErrorDeApi, Historial } from '@nucleo/terceros';
import { TercerosServicio } from '@nucleo/terceros';
import { Aviso, Boton, EstadoVacio } from '@ui';
import { mostrarFecha } from '../ter-cat/comun';

/**
 * Historial del tercero, la vista única (IT-024; SPEC-TER-001 §6.3 y FR-TER-009). TER compone una sección por
 * cada módulo (la de uno deshabilitado llega con `soloLectura`, D-12); un módulo que falla llega con `error: "no-disponible"` y las demás se muestran. Una
 * sección sin permiso no llega: no hay pista de que exista. La pantalla no interpreta los elementos.
 */
@Component({
  selector: 'app-ficha-historial',
  imports: [Aviso, Boton, EstadoVacio],
  template: `
    <section class="seccion" aria-labelledby="titulo-historial">
      <h3 id="titulo-historial">Historial</h3>
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          <button uiBoton type="button" (click)="cargar()">Reintentar</button>
        </ui-aviso>
      }
      @if (historial(); as h) {
        @if (h.secciones.length === 0) {
          <ui-estado-vacio
            variante="sin-datos"
            titulo="Todavía no hay historial"
            descripcion="Aquí aparecerán las operaciones registradas en los módulos."
          />
        }
        <!-- Un módulo puede traer varias secciones (ventas y anticipos): la llave no puede ser solo el módulo (IT-102). -->
        @for (s of h.secciones; track s.modulo + '|' + s.titulo) {
          <section class="seccion" [attr.aria-label]="s.titulo" [attr.data-modulo]="s.modulo">
            <h4>{{ s.titulo }} ({{ s.total }})</h4>
            @if (s.soloLectura) {
              <p class="ayuda" data-solo-lectura>
                Solo lectura: el módulo está deshabilitado. Se consulta lo ya registrado, sin
                operaciones nuevas.
              </p>
            }
            @if (s.error) {
              <ui-aviso tono="advertencia" data-no-disponible>
                Esta sección no está disponible por ahora. Las demás sí se muestran.
              </ui-aviso>
            } @else {
              <table class="tabla-simple" [attr.aria-label]="s.titulo">
                <thead>
                  <tr>
                    <th scope="col">Fecha</th>
                    <th scope="col">Folio</th>
                    <th scope="col">Resumen</th>
                    <th scope="col" class="cifra">Importe</th>
                    <th scope="col">Estado</th>
                  </tr>
                </thead>
                <tbody>
                  @for (el of s.elementos; track el.id) {
                    <tr>
                      <td>{{ fecha(el.fecha) }}</td>
                      <td>{{ el.folio }}</td>
                      <td>{{ el.resumen }}</td>
                      <td class="cifra">{{ importe(el.importe) }}</td>
                      <td>{{ el.estado }}</td>
                    </tr>
                  }
                </tbody>
              </table>
            }
          </section>
        }
      }
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FichaHistorial {
  readonly terceroId = input.required<string>();

  private readonly api = inject(TercerosServicio);
  protected readonly historial = signal<Historial | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);

  constructor() {
    effect(() => {
      this.terceroId();
      untracked(() => void this.cargar());
    });
  }

  protected fecha = mostrarFecha;
  protected importe(v: number | null): string {
    return v === null ? '' : formatearMoneda(v);
  }

  protected async cargar(): Promise<void> {
    this.error.set(null);
    const r = await this.api.obtenerHistorial(this.terceroId(), { pagina: 1, tamano: 20 });
    if (r.ok) this.historial.set(r.valor);
    else this.error.set(r.error);
  }
}
