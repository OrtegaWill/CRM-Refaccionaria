import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import type { ErrorUi } from '@nucleo/administracion';
import { ControlServicio, IntentoLogico, SerieDeFolio } from '@nucleo/control';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { enteroPositivo, MENSAJE_LONGITUD, validarSiguiente } from './validacion';

/** `null`: serie nueva. */
export type DatosDeSerie = SerieDeFolio | null;

/**
 * Alta y edición de una serie de folios (IT-020, alcance 7; SPEC-CORE-002 §5.1 y §6.2). La serie es de
 * la sucursal de la sesión. Al editar, `siguiente` solo puede avanzar: se valida aquí y el servidor
 * responde 422 `retroceso_no_permitido` si no. Los folios los asigna el servidor, no esta pantalla.
 * Se cierra con `true` si algo cambió.
 */
@Component({
  selector: 'app-serie-formulario',
  imports: [Aviso, Boton, Campo],
  template: `
    <div class="formulario">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          @if (e.recargar) {
            <button uiBoton type="button" data-recargar [disabled]="ocupado()" (click)="recargar()">
              Recargar
            </button>
          }
        </ui-aviso>
      }
      <form class="formulario" novalidate (submit)="guardar($event)">
        <ui-campo
          etiqueta="Tipo de documento"
          [(valor)]="tipoDocumento"
          [error]="errorTipo()"
          [deshabilitado]="!nueva"
        />
        <ui-campo etiqueta="Prefijo" [(valor)]="prefijo" />
        <ui-campo
          etiqueta="Siguiente folio"
          tipo="number"
          [(valor)]="siguiente"
          [error]="errorSiguiente()"
        />
        @if (!nueva) {
          <p class="ayuda" data-ayuda-siguiente>
            Solo puede avanzar: el folio vigente es {{ actual()?.siguiente }}.
          </p>
        }
        <ui-campo
          etiqueta="Longitud"
          tipo="number"
          [(valor)]="longitud"
          [error]="errorLongitud()"
        />
        @if (!nueva) {
          <label class="casilla-fila">
            <input
              class="casilla"
              type="checkbox"
              data-activa
              [checked]="activa()"
              (change)="activa.set($any($event.target).checked)"
            />
            Serie activa
          </label>
        }
        <div class="acciones">
          <button uiBoton type="button" variante="fantasma" (click)="cerrar()">Cancelar</button>
          <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
            {{ nueva ? 'Crear serie' : 'Guardar cambios' }}
          </button>
        </div>
      </form>
    </div>
  `,
  styleUrls: ['../compartido/estilos.css', '../compartido/estilos-control.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SerieFormulario {
  private readonly api = inject(ControlServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly inicial = inject(DATOS_SUPERPOSICION) as DatosDeSerie;
  private readonly intento = new IntentoLogico();
  private cambio = false;

  protected readonly nueva = this.inicial === null;
  protected readonly actual = signal<SerieDeFolio | null>(this.inicial);
  protected readonly tipoDocumento = signal(this.inicial?.tipoDocumento ?? '');
  protected readonly prefijo = signal(this.inicial?.prefijo ?? '');
  protected readonly siguiente = signal(String(this.inicial?.siguiente ?? 1));
  protected readonly longitud = signal(String(this.inicial?.longitud ?? 6));
  protected readonly activa = signal(this.inicial?.activa ?? true);
  protected readonly errorTipo = signal<string | null>(null);
  protected readonly errorSiguiente = signal<string | null>(null);
  protected readonly errorLongitud = signal<string | null>(null);
  protected readonly error = signal<ErrorUi | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly esNueva = computed(() => this.actual() === null);

  protected cerrar(): void {
    this.ref.cerrar(this.cambio);
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.error.set(null);
    const actual = this.actual();
    this.errorTipo.set(
      actual || this.tipoDocumento().trim() ? null : 'Escribe el tipo de documento.',
    );
    const sig = validarSiguiente(this.siguiente(), actual ? actual.siguiente : null);
    this.errorSiguiente.set('error' in sig ? sig.error : null);
    const largo = enteroPositivo(this.longitud());
    this.errorLongitud.set(largo === null ? MENSAJE_LONGITUD : null);
    if (this.errorTipo() || 'error' in sig || largo === null) return;

    this.ocupado.set(true);
    if (!actual) {
      const datos = {
        tipoDocumento: this.tipoDocumento().trim(),
        prefijo: this.prefijo().trim(),
        siguiente: sig.valor,
        longitud: largo,
      };
      const r = await this.intento.ejecutar(datos, (k) => this.api.crearSerie(datos, k));
      this.ocupado.set(false);
      if (!r.ok) {
        this.error.set(r.error);
        return;
      }
      this.notificaciones.mostrar('Serie creada');
      this.ref.cerrar(true);
      return;
    }
    // Solo viaja lo que cambió; `siguiente` solo si se adelantó.
    const cambio = {
      ...(this.prefijo().trim() !== actual.prefijo ? { prefijo: this.prefijo().trim() } : {}),
      ...(largo !== actual.longitud ? { longitud: largo } : {}),
      ...(this.activa() !== actual.activa ? { activa: this.activa() } : {}),
      ...(sig.valor > actual.siguiente ? { siguiente: sig.valor } : {}),
      version: actual.version,
    };
    const r = await this.intento.ejecutar(cambio, (k) =>
      this.api.editarSerie(actual.id, cambio, k),
    );
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.cambio = true;
    this.aplicar(r.valor);
    this.notificaciones.mostrar('Serie guardada');
  }

  private aplicar(s: SerieDeFolio): void {
    this.actual.set(s);
    this.prefijo.set(s.prefijo);
    this.siguiente.set(String(s.siguiente));
    this.longitud.set(String(s.longitud));
    this.activa.set(s.activa);
  }

  /** Tras un 409 de versión: vuelve a leer la serie y descarta lo escrito. */
  protected async recargar(): Promise<void> {
    const actual = this.actual();
    if (!actual) return;
    this.ocupado.set(true);
    const r = await this.api.listarSeries({
      pagina: 1,
      tamano: 200,
      tipoDocumento: actual.tipoDocumento,
    });
    this.ocupado.set(false);
    const fresca = r.ok ? r.valor.datos.find((x) => x.id === actual.id) : undefined;
    if (r.ok && fresca) {
      this.aplicar(fresca);
      this.error.set(null);
      this.cambio = true;
    } else {
      this.error.set(
        r.ok
          ? { clase: 'no-existe', mensaje: 'No existe o no tienes acceso.', recargar: false }
          : r.error,
      );
    }
  }
}
