import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { IntentoLogico } from '@nucleo';
import type { ErrorDeApi, ResultadoApi } from '@nucleo/fiscal';
import { FiscalServicio, errorDeCampo } from '@nucleo/fiscal';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { CampoDeClave } from './campo-de-clave';
import type { Fila } from './correspondencias';

/** Hasta seis decimales, como `tasa_o_cuota DECIMAL(8,6)`; con punto, nunca con coma. */
const CUOTA = /^\d{1,2}(\.\d{1,6})?$/;

/** Equivalencia en el SAT de una unidad, un impuesto o una forma de pago (SPEC-FIS-001 §6.1 puntos 5 y 6). */
@Component({
  selector: 'app-correspondencia-formulario',
  imports: [Aviso, Boton, Campo, CampoDeClave],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          @if (e.recargar) {
            <button uiBoton type="button" (click)="ref.cerrar(true)">Cerrar y recargar</button>
          }
        </ui-aviso>
      }
      <p>{{ fila.origen }}</p>
      @switch (fila.tipo) {
        @case ('unidades') {
          <app-campo-de-clave
            etiqueta="Clave de unidad del SAT"
            catalogo="c_ClaveUnidad"
            [(valor)]="clave"
            [error]="errorClave()"
          />
        }
        @case ('impuestos') {
          <app-campo-de-clave
            etiqueta="Impuesto del SAT"
            catalogo="c_Impuesto"
            [(valor)]="clave"
            [error]="errorClave()"
          />
          <app-campo-de-clave
            etiqueta="Tipo de factor"
            catalogo="c_TipoFactor"
            [(valor)]="factor"
            [error]="errorFactor()"
          />
          <ui-campo etiqueta="Tasa o cuota" [(valor)]="cuota" [error]="errorCuota()" />
          <p class="ayuda">
            Como fracción, con punto decimal y hasta seis decimales. Se deja vacía solo si el factor
            es exento.
          </p>
        }
        @default {
          <app-campo-de-clave
            etiqueta="Forma de pago del SAT"
            catalogo="c_FormaPago"
            [(valor)]="clave"
            [error]="errorClave()"
          />
        }
      }
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(false)">
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">Guardar</button>
      </div>
    </form>
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FormularioDeCorrespondencia {
  private readonly api = inject(FiscalServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  protected readonly fila = inject(DATOS_SUPERPOSICION) as Fila;
  private readonly intento = new IntentoLogico();

  protected readonly clave = signal(inicial(this.fila));
  protected readonly factor = signal(
    this.fila.tipo === 'impuestos' ? (this.fila.actual?.tipoFactor ?? '') : '',
  );
  protected readonly cuota = signal(
    this.fila.tipo === 'impuestos' ? String(this.fila.actual?.tasaOCuota ?? '') : '',
  );
  protected readonly errorClave = signal<string | null>(null);
  protected readonly errorFactor = signal<string | null>(null);
  protected readonly errorCuota = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.error.set(null);
    const f = this.fila;
    const clave = this.clave().trim();
    const factor = this.factor().trim();
    const cuota = this.cuota().trim();
    const esImpuesto = f.tipo === 'impuestos';
    this.errorClave.set(clave ? null : 'Elige la clave del SAT.');
    this.errorFactor.set(!esImpuesto || factor ? null : 'Elige el tipo de factor.');
    this.errorCuota.set(
      !esImpuesto || !cuota || CUOTA.test(cuota)
        ? null
        : 'Escribe un número con punto decimal y hasta seis decimales.',
    );
    if (this.errorClave() || this.errorFactor() || this.errorCuota()) return;

    const version = f.actual ? { version: f.actual.version } : {};
    let cuerpo: object;
    let enviar: (k: string) => Promise<ResultadoApi<unknown>>;
    if (f.tipo === 'unidades') {
      const c = { unidadClave: f.unidadClave, claveUnidad: clave, ...version };
      cuerpo = c;
      enviar = (k) => this.api.guardarUnidad(c, k);
    } else if (f.tipo === 'impuestos') {
      const c = {
        impuestoClave: f.impuestoClave,
        tasa: f.tasa,
        impuestoSat: clave,
        tipoFactor: factor,
        tasaOCuota: cuota ? Number(cuota) : null,
        ...version,
      };
      cuerpo = c;
      enviar = (k) => this.api.guardarImpuesto(c, k);
    } else {
      const c = { origen: f.origenDePago, formaClave: f.formaClave, claveSat: clave, ...version };
      cuerpo = c;
      enviar = (k) => this.api.guardarFormaDePago(c, k);
    }
    this.ocupado.set(true);
    const r = await this.intento.ejecutar(cuerpo, enviar);
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      const campo =
        f.tipo === 'unidades' ? 'claveUnidad' : f.tipo === 'impuestos' ? 'impuestoSat' : 'claveSat';
      this.errorClave.set(errorDeCampo(r.error, campo));
      this.errorFactor.set(errorDeCampo(r.error, 'tipoFactor'));
      this.errorCuota.set(errorDeCampo(r.error, 'tasaOCuota'));
      return;
    }
    this.notificaciones.mostrar('Correspondencia guardada');
    this.ref.cerrar(true);
  }
}

function inicial(f: Fila): string {
  if (f.tipo === 'unidades') return f.actual?.claveUnidad ?? '';
  if (f.tipo === 'impuestos') return f.actual?.impuestoSat ?? '';
  return f.actual?.claveSat ?? '';
}
