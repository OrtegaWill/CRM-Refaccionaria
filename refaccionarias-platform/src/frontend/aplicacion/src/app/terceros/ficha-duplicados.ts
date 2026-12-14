import {
  ChangeDetectionStrategy,
  Component,
  effect,
  inject,
  input,
  signal,
  untracked,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import type { Coincidencia, CriterioDeDuplicado, ErrorDeApi, RolDeTercero } from '@nucleo/terceros';
import { DuplicadosServicio } from '@nucleo/terceros/duplicados.servicio';
import { Aviso, Boton, EstadoVacio } from '@ui';

const ROL: Record<RolDeTercero, string> = {
  cliente: 'Cliente',
  proveedor: 'Proveedor',
  prospecto: 'Prospecto',
};
const CRITERIO: Record<CriterioDeDuplicado, string> = {
  identificadorFiscal: 'Identificador fiscal',
  telefono: 'Teléfono',
  nombre: 'Nombre parecido',
};

/**
 * Pestaña «Duplicados» de la ficha (IT-637; SPEC-TER-001 §5, DEC-115 punto 2). Consulta los posibles
 * duplicados del tercero y cada fila abre su ficha. Cambiar de ficha vuelve a consultar y descarta la
 * respuesta anterior; un fallo ofrece reintentar y no afecta a las demás pestañas. Lo pide quien tiene
 * `ter.tercero.crear` (la ficha decide la pestaña).
 */
@Component({
  selector: 'app-ficha-duplicados',
  imports: [Aviso, Boton, EstadoVacio, RouterLink],
  template: `
    <section class="seccion" aria-labelledby="titulo-duplicados">
      <h3 id="titulo-duplicados">Posibles duplicados</h3>
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          <button uiBoton type="button" (click)="cargar()">Reintentar</button>
        </ui-aviso>
      } @else if (cargando()) {
        <p class="ayuda" role="status">Buscando posibles duplicados…</p>
      } @else if (coincidencias(); as lista) {
        @if (lista.length === 0) {
          <ui-estado-vacio
            variante="sin-datos"
            titulo="Sin coincidencias"
            descripcion="No hay otra ficha parecida por identificador fiscal, teléfono o nombre."
          >
            <button uiBoton accion type="button" (click)="cargar()">Buscar otra vez</button>
          </ui-estado-vacio>
        } @else {
          <table class="tabla-simple" aria-label="Posibles duplicados">
            <thead>
              <tr>
                <th scope="col">Nombre</th>
                <th scope="col">Identificador fiscal</th>
                <th scope="col">Roles</th>
                <th scope="col">Estado</th>
                <th scope="col">Coincide por</th>
              </tr>
            </thead>
            <tbody>
              @for (c of lista; track c.tercero.id) {
                <tr [attr.data-fila]="c.tercero.id">
                  <td>
                    <a [routerLink]="['/clientes/terceros', c.tercero.id]">{{
                      c.tercero.nombre
                    }}</a>
                  </td>
                  <td>{{ c.tercero.identificadorFiscal || '—' }}</td>
                  <td>{{ roles(c) }}</td>
                  <td>{{ c.tercero.estado === 'activo' ? 'Activo' : 'Inactivo' }}</td>
                  <td>{{ criterios(c) }}</td>
                </tr>
              }
            </tbody>
          </table>
        }
      }
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FichaDuplicados {
  readonly terceroId = input.required<string>();

  private readonly api = inject(DuplicadosServicio);
  protected readonly coincidencias = signal<Coincidencia[] | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly cargando = signal(false);
  /** Cada consulta toma un número; solo la última que sigue vigente puede escribir la pantalla. */
  private turno = 0;

  constructor() {
    effect(() => {
      this.terceroId();
      untracked(() => void this.cargar());
    });
  }

  protected roles(c: Coincidencia): string {
    return c.tercero.roles.map((r) => ROL[r]).join(', ');
  }

  protected criterios(c: Coincidencia): string {
    return c.criterios.map((k) => CRITERIO[k]).join(', ');
  }

  protected async cargar(): Promise<void> {
    const n = ++this.turno;
    const id = this.terceroId();
    this.coincidencias.set(null);
    this.error.set(null);
    this.cargando.set(true);
    const r = await this.api.listar(id);
    if (n !== this.turno) return;
    this.cargando.set(false);
    if (r.ok) this.coincidencias.set(r.valor.coincidencias);
    else this.error.set(r.error);
  }
}
