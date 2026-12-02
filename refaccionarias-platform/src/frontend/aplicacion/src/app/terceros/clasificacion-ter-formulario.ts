import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { IntentoLogico } from '@nucleo';
import type { ErrorDeApi, MedidaDeUso } from '@nucleo/terceros';
import { TercerosServicio } from '@nucleo/terceros';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { OpcionSegmentada, Segmentado } from '@ui/pesados';

export type VistaTer = 'clasificaciones' | 'tipos';

/** Una clasificación de cliente o un tipo de unidad, con `activo` ya unificado (el servidor manda `activa` o `activo`). */
export interface ElementoTer {
  readonly id: string;
  readonly clave: string;
  readonly nombre: string;
  readonly activo: boolean;
  readonly medidaUso?: MedidaDeUso;
  readonly version: number;
}

export interface DatosDeFormularioDeClasificacionTer {
  readonly vista: VistaTer;
  /** «clasificación» o «tipo de unidad». */
  readonly singular: string;
  /** `null`: elemento nuevo. */
  readonly elemento: ElementoTer | null;
}

const MEDIDAS: OpcionSegmentada<MedidaDeUso>[] = [
  { valor: 'kilometros', etiqueta: 'Kilómetros' },
  { valor: 'horas', etiqueta: 'Horas' },
];

/**
 * Alta y edición de una clasificación de cliente o de un tipo de unidad (IT-029, C1; SPEC-TER-001 §5.1). La clave no se
 * edita. Nunca se borra: se desactiva con `activo: false`. Un tipo lleva la medida de uso (kilómetros u horas).
 */
@Component({
  selector: 'app-clasificacion-ter-formulario',
  imports: [Aviso, Boton, Campo, Segmentado],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      <ui-campo
        etiqueta="Clave"
        [(valor)]="clave"
        [error]="errorClave()"
        [deshabilitado]="!!datos.elemento"
      />
      <ui-campo etiqueta="Nombre" [(valor)]="nombre" [error]="errorNombre()" />
      @if (datos.vista === 'tipos') {
        <ui-segmentado
          etiqueta="Medida de uso"
          [opciones]="medidas"
          [valor]="medidaUso()"
          (valorChange)="medidaUso.set($event)"
        />
        @if (errorMedida(); as m) {
          <p class="ayuda" role="alert" data-error-medida>{{ m }}</p>
        }
      }
      @if (datos.elemento) {
        <label class="casilla-fila">
          <input
            class="casilla"
            type="checkbox"
            data-activo
            [checked]="activo()"
            (change)="activo.set($any($event.target).checked)"
          />
          Activo
        </label>
      }
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(false)">
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
          {{ datos.elemento ? 'Guardar cambios' : 'Crear ' + datos.singular }}
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FormularioDeClasificacionTer {
  private readonly api = inject(TercerosServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeFormularioDeClasificacionTer;
  private readonly intento = new IntentoLogico();
  private readonly e = this.datos.elemento;

  protected readonly medidas = MEDIDAS;
  protected readonly clave = signal(this.e?.clave ?? '');
  protected readonly nombre = signal(this.e?.nombre ?? '');
  protected readonly medidaUso = signal<MedidaDeUso | null>(this.e?.medidaUso ?? null);
  protected readonly activo = signal(this.e?.activo ?? true);
  protected readonly errorClave = signal<string | null>(null);
  protected readonly errorNombre = signal<string | null>(null);
  protected readonly errorMedida = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.error.set(null);
    const esTipo = this.datos.vista === 'tipos';
    const medida = this.medidaUso();
    this.errorClave.set(this.e || this.clave().trim() ? null : 'Escribe la clave.');
    this.errorNombre.set(this.nombre().trim() ? null : 'Escribe el nombre.');
    this.errorMedida.set(!esTipo || medida ? null : 'Elige si se mide en kilómetros o en horas.');
    if (this.errorClave() || this.errorNombre() || this.errorMedida()) return;

    this.ocupado.set(true);
    const nombre = this.nombre().trim();
    let r;
    if (!this.e) {
      const base = { clave: this.clave().trim(), nombre };
      if (esTipo) {
        const cuerpo = { ...base, medidaUso: medida as MedidaDeUso };
        r = await this.intento.ejecutar(cuerpo, (k) => this.api.crearTipoDeUnidad(cuerpo, k));
      } else {
        r = await this.intento.ejecutar(base, (k) => this.api.crearClasificacion(base, k));
      }
    } else {
      const e = this.e;
      const comun = {
        ...(nombre !== e.nombre ? { nombre } : {}),
        ...(this.activo() !== e.activo ? { activo: this.activo() } : {}),
        version: e.version,
      };
      if (esTipo) {
        const cuerpo = {
          ...comun,
          ...(medida && medida !== e.medidaUso ? { medidaUso: medida } : {}),
        };
        r = await this.intento.ejecutar(cuerpo, (k) =>
          this.api.editarTipoDeUnidad(e.id, cuerpo, k),
        );
      } else {
        r = await this.intento.ejecutar(comun, (k) => this.api.editarClasificacion(e.id, comun, k));
      }
    }
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar(this.e ? 'Cambios guardados' : 'Creado');
    this.ref.cerrar(true);
  }
}
