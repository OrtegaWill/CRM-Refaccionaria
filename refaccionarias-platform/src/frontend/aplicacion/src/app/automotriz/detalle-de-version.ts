import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { AutomotrizServicio, mensajeDeFila } from '@nucleo/automotriz';
import type { ErrorDeApi, VersionDeCatalogo } from '@nucleo/automotriz';
import { Aviso, Boton, DATOS_SUPERPOSICION, Esqueleto } from '@ui';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { TablaDeResumen } from './tabla-de-resumen';

const TAMANO = 100;

/**
 * Detalle de una versión del catálogo (SPEC-AUT-001 §5.1): su resumen por sección y **todos** los errores por fila,
 * paginados (la carga solo trae los primeros 100). Una versión con errores no se puede activar (§7).
 */
@Component({
  selector: 'app-detalle-de-version',
  imports: [Aviso, Boton, Esqueleto, PiePaginacion, TablaDeResumen],
  template: `
    @if (cargando()) {
      <ui-esqueleto tipo="lineas" />
    } @else if (error(); as e) {
      <ui-aviso tono="peligro" data-error>
        {{ e.mensaje }}
        <button uiBoton type="button" (click)="cargar()">Reintentar</button>
      </ui-aviso>
    } @else if (v(); as v) {
      <div class="formulario" data-detalle>
        <p class="texto">
          Versión {{ v.numero }} · {{ v.nombreArchivo }} · {{ v.filasProcesadas }} de
          {{ v.totalFilas }} filas · {{ v.filasConError }} con error
        </p>
        <app-tabla-de-resumen [resumen]="v.resumen" />
        @if (v.errores.length > 0) {
          <table class="tabla-simple" aria-label="Errores por fila">
            <thead>
              <tr>
                <th scope="col">Sección</th>
                <th scope="col">Fila</th>
                <th scope="col">Columna</th>
                <th scope="col">Error</th>
              </tr>
            </thead>
            <tbody>
              @for (e of v.errores; track $index) {
                <tr data-fila-error>
                  <td>{{ e.seccion }}</td>
                  <td>{{ e.fila }}</td>
                  <td>{{ e.columna ?? '' }}</td>
                  <td>{{ mensaje(e.codigo, e.mensaje) }}</td>
                </tr>
              }
            </tbody>
          </table>
          <app-pie-paginacion
            [pagina]="pagina()"
            [total]="v.filasConError"
            [tamano]="tamano"
            elementos="errores"
            (ir)="irA($event)"
          />
        } @else {
          <p class="texto" data-sin-errores>Esta versión no tiene errores.</p>
        }
      </div>
    }
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DetalleDeVersion {
  private readonly api = inject(AutomotrizServicio);
  private readonly id = (inject(DATOS_SUPERPOSICION) as { id: string }).id;
  protected readonly tamano = TAMANO;
  protected readonly mensaje = mensajeDeFila;
  protected readonly cargando = signal(true);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly v = signal<VersionDeCatalogo | null>(null);
  protected readonly pagina = signal(1);
  private numero = 0;

  constructor() {
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.numero;
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.obtenerVersion(this.id, { pagina: this.pagina(), tamano: TAMANO });
    if (mia !== this.numero) return;
    this.cargando.set(false);
    if (r.ok) this.v.set(r.valor);
    else this.error.set(r.error);
  }

  protected irA(p: number): void {
    if (p < 1) return;
    this.pagina.set(p);
    void this.cargar();
  }
}
