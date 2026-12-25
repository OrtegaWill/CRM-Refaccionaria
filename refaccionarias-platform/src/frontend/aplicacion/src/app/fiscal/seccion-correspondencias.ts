import {
  ChangeDetectionStrategy,
  Component,
  effect,
  inject,
  input,
  output,
  signal,
  untracked,
} from '@angular/core';
import { CatalogoServicio } from '@nucleo/catalogo';
import type { ErrorDeApi } from '@nucleo/fiscal';
import { FiscalServicio } from '@nucleo/fiscal';
import { PosServicio } from '@nucleo/pos';
import { Aviso, Boton, EstadoVacio, Esqueleto, Insignia, SuperposicionServicio } from '@ui';
import { firstValueFrom } from 'rxjs';
import { FormularioDeCorrespondencia } from './correspondencia-formulario';
import { Fila, TipoDeCorrespondencia, cargarFilas, resumenDe } from './correspondencias';

const TITULOS: Readonly<Record<TipoDeCorrespondencia, string>> = {
  unidades: 'Unidades',
  impuestos: 'Impuestos',
  formas: 'Formas de pago',
};

/** Correspondencias con el SAT de unidades, impuestos o formas de pago, con lo pendiente a la vista. */
@Component({
  selector: 'app-seccion-correspondencias',
  imports: [Aviso, Boton, EstadoVacio, Esqueleto, Insignia],
  template: `
    <div class="seccion">
      <h3>{{ titulo() }}</h3>
      @if (cargando()) {
        <ui-esqueleto />
      } @else if (error(); as e) {
        <ui-estado-vacio variante="error" [titulo]="e.mensaje">
          <button uiBoton accion type="button" (click)="cargar()">Reintentar</button>
        </ui-estado-vacio>
      } @else {
        @if (errorDeOrigen(); as e) {
          <ui-aviso tono="advertencia" data-error-origen>
            No se pudo leer la lista del negocio ({{ e.mensaje }}). Solo se ve lo ya capturado.
          </ui-aviso>
        }
        @if (filas().length === 0) {
          <ui-estado-vacio
            titulo="No hay nada que relacionar"
            descripcion="Primero se capturan en el catálogo de la empresa."
          >
            <button uiBoton accion type="button" (click)="cargar()">Volver a consultar</button>
          </ui-estado-vacio>
        } @else {
          <div class="desplazable">
            <table class="tabla-simple" [attr.aria-label]="titulo()">
              <thead>
                <tr>
                  <th scope="col">En el negocio</th>
                  <th scope="col">En el SAT</th>
                  <th scope="col">Acciones</th>
                </tr>
              </thead>
              <tbody>
                @for (f of filas(); track f.id) {
                  <tr>
                    <td>{{ f.origen }}</td>
                    <td>
                      @if (resumen(f); as r) {
                        {{ r }}
                      } @else {
                        <ui-insignia tono="advertencia" texto="Sin correspondencia" />
                      }
                    </td>
                    <td>
                      <button
                        uiBoton
                        tamano="compacto"
                        type="button"
                        variante="fantasma"
                        [attr.aria-label]="(f.actual ? 'Editar ' : 'Capturar ') + f.origen"
                        (click)="abrir(f)"
                      >
                        {{ f.actual ? 'Editar' : 'Capturar' }}
                      </button>
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      }
    </div>
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SeccionCorrespondencias {
  private readonly api = inject(FiscalServicio);
  private readonly cat = inject(CatalogoServicio);
  private readonly pos = inject(PosServicio);
  private readonly superposicion = inject(SuperposicionServicio);

  readonly tipo = input.required<TipoDeCorrespondencia>();
  readonly cambio = output<void>();

  protected readonly titulo = signal('');
  protected readonly filas = signal<readonly Fila[]>([]);
  protected readonly cargando = signal(true);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly errorDeOrigen = signal<ErrorDeApi | null>(null);
  protected readonly resumen = resumenDe;
  private consulta = 0;

  constructor() {
    effect(() => {
      const tipo = this.tipo();
      untracked(() => {
        this.titulo.set(TITULOS[tipo]);
        void this.cargar();
      });
    });
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const r = await cargarFilas(this.tipo(), this.api, this.cat, this.pos);
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.filas.set(r.valor.filas);
    this.errorDeOrigen.set(r.valor.errorDeOrigen);
  }

  protected async abrir(f: Fila): Promise<void> {
    const ref = this.superposicion.abrirPanel<boolean, Fila>(FormularioDeCorrespondencia, {
      titulo: 'Correspondencia con el SAT',
      datos: f,
    });
    if ((await firstValueFrom(ref.cerrado)) === true) {
      void this.cargar();
      this.cambio.emit();
    }
  }
}
