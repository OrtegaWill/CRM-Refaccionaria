import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { IntentoLogico } from '@nucleo';
import { AutomotrizServicio } from '@nucleo/automotriz';
import type { Aplicacion, ErrorDeApi } from '@nucleo/automotriz';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { Selector } from '@ui/pesados';
import { firstValueFrom } from 'rxjs';
import { o_null, soloCambios } from '../ter-cat/comun';
import { describirVehiculo } from './comun-aut';
import { DialogoDeVehiculo } from './dialogo-de-vehiculo';
import { VehiculoElegido } from './pasos-de-vehiculo';
import { SelectorDeParte } from './selector-de-parte';
import { LADOS, POSICIONES, detalleDeError } from './valores';

export interface DatosDeFormularioDeAplicacion {
  /** `null`: aplicación nueva. */
  readonly aplicacion: Aplicacion | null;
}

/**
 * Alta y edición de una aplicación (SPEC-AUT-001 §5.1, FR-AUT-006). Una captura manual nace **sin revisar** (queda como
 * «verificar» hasta que alguien la revise) y es de la empresa. La parte y el vehículo no se editan: se retira la
 * aplicación y se crea otra. Cambiar la posición o el lado la devuelve a «sin revisar» (DEC-123, punto 5) y se avisa
 * antes. La fuente es texto libre y obligatorio: no se siembra ningún valor.
 */
@Component({
  selector: 'app-aplicacion-formulario',
  imports: [Aviso, Boton, Campo, SelectorDeParte, Selector],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          @for (d of detalle(); track d) {
            <span class="ayuda" data-detalle>{{ d }}</span>
          }
        </ui-aviso>
      }
      @if (a) {
        <p class="texto" data-parte>
          <strong>{{ a.parte.numero }}</strong> · {{ a.parte.descripcion ?? '' }}
        </p>
        <p class="texto" data-vehiculo-fijo>{{ describir(a.configuracion) }}</p>
        @if (cambiaRevision()) {
          <ui-aviso tono="advertencia" data-aviso-revision>
            Cambiar la posición o el lado devuelve la aplicación a «sin revisar»: habrá que
            revisarla de nuevo.
          </ui-aviso>
        }
      } @else {
        <app-selector-de-parte [(valor)]="parteId" [error]="errorParte()" />
        <div class="conversion">
          @if (vehiculo(); as v) {
            <span class="texto" data-vehiculo>{{ describir(v) }}</span>
          }
          <button uiBoton type="button" data-elegir-vehiculo (click)="elegirVehiculo()">
            {{ vehiculo() ? 'Cambiar vehículo' : 'Elegir vehículo' }}
          </button>
        </div>
        @if (errorVehiculo(); as m) {
          <p class="ayuda" role="alert" data-error-vehiculo>{{ m }}</p>
        }
      }
      <ui-selector
        etiqueta="Posición"
        [opciones]="posiciones"
        [(valor)]="posicion"
        [error]="errorPosicion()"
      />
      <ui-selector etiqueta="Lado" [opciones]="lados" [(valor)]="lado" [error]="errorLado()" />
      <ui-campo etiqueta="Nota" [(valor)]="nota" />
      <ui-campo etiqueta="Fuente" [(valor)]="fuente" [error]="errorFuente()" />
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(false)">
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
          {{ a ? 'Guardar cambios' : 'Crear aplicación' }}
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AplicacionFormulario {
  private readonly api = inject(AutomotrizServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeFormularioDeAplicacion;
  private readonly intento = new IntentoLogico();
  protected readonly a = this.datos.aplicacion;

  protected readonly posiciones = POSICIONES;
  protected readonly lados = LADOS;
  protected readonly describir = describirVehiculo;
  protected readonly parteId = signal<string | null>(null);
  protected readonly vehiculo = signal<VehiculoElegido | null>(null);
  protected readonly posicion = signal<string | null>(this.a?.posicion ?? null);
  protected readonly lado = signal<string | null>(this.a?.lado ?? null);
  protected readonly nota = signal(this.a?.nota ?? '');
  protected readonly fuente = signal(this.a?.fuente ?? '');
  protected readonly errorParte = signal<string | null>(null);
  protected readonly errorVehiculo = signal<string | null>(null);
  protected readonly errorPosicion = signal<string | null>(null);
  protected readonly errorLado = signal<string | null>(null);
  protected readonly errorFuente = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly detalle = signal<string[]>([]);
  protected readonly ocupado = signal(false);

  protected cambiaRevision(): boolean {
    return !!this.a && (this.posicion() !== this.a.posicion || this.lado() !== this.a.lado);
  }

  protected async elegirVehiculo(): Promise<void> {
    const ref = this.superposicion.abrirDialogo<VehiculoElegido, unknown>(DialogoDeVehiculo, {
      titulo: 'Elegir vehículo',
    });
    const v = await firstValueFrom(ref.cerrado);
    if (v) this.vehiculo.set(v);
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.error.set(null);
    this.detalle.set([]);
    this.errorParte.set(this.a || this.parteId() ? null : 'Elige la parte.');
    this.errorVehiculo.set(this.a || this.vehiculo() ? null : 'Elige el vehículo.');
    this.errorPosicion.set(this.posicion() ? null : 'Elige la posición.');
    this.errorLado.set(this.lado() ? null : 'Elige el lado.');
    this.errorFuente.set(this.fuente().trim() ? null : 'Escribe la fuente de la aplicación.');
    const posicion = this.posicion();
    const lado = this.lado();
    if (
      this.errorParte() ||
      this.errorVehiculo() ||
      this.errorPosicion() ||
      this.errorLado() ||
      this.errorFuente() ||
      !posicion ||
      !lado
    )
      return;

    this.ocupado.set(true);
    let r;
    if (!this.a) {
      const cuerpo = {
        parteReferenciaId: this.parteId() as string,
        configuracionId: (this.vehiculo() as VehiculoElegido).configuracionId,
        posicion,
        lado,
        ...(this.nota().trim() ? { nota: this.nota().trim() } : {}),
        fuente: this.fuente().trim(),
      };
      r = await this.intento.ejecutar(cuerpo, (k) => this.api.crearAplicacion(cuerpo, k));
    } else {
      const a = this.a;
      const cambios = soloCambios(
        { posicion, lado, nota: o_null(this.nota()), fuente: o_null(this.fuente()) },
        a,
      );
      const cuerpo = { ...cambios, version: a.version };
      r = await this.intento.ejecutar(cuerpo, (k) => this.api.editarAplicacion(a.id, cuerpo, k));
    }
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      this.detalle.set(detalleDeError(r.error.cuerpo));
      return;
    }
    this.notificaciones.mostrar(this.a ? 'Cambios guardados' : 'Aplicación creada');
    this.ref.cerrar(true);
  }
}
