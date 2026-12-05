import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { IntentoLogico } from '@nucleo';
import type { Contacto, DatosDeContacto, ErrorDeApi } from '@nucleo/terceros';
import { TercerosServicio } from '@nucleo/terceros';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { o_null, soloCambios } from '../ter-cat/comun';

export interface DatosDeFormularioDeContacto {
  readonly terceroId: string;
  /** `null`: contacto nuevo. */
  readonly contacto: Contacto | null;
}

/**
 * Alta y edición de un contacto (SPEC-TER-001 §5.1; datos personales, §9). Necesita al menos un teléfono o un
 * correo (422 `ter.contacto.sin_medio`). Marcarlo principal deja de serlo al anterior: lo reasigna el servidor
 * (DEC-116, decisión 16). El consentimiento de comunicaciones se guarda por contacto; su fecha la fija el servidor.
 */
@Component({
  selector: 'app-contacto-formulario',
  imports: [Aviso, Boton, Campo],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      <ui-campo etiqueta="Nombre" [(valor)]="nombre" [error]="errorNombre()" />
      <ui-campo etiqueta="Puesto" [(valor)]="puesto" />
      <ui-campo etiqueta="Teléfono" tipo="tel" [(valor)]="telefono" [error]="errorMedio()" />
      <ui-campo etiqueta="Teléfono alterno" tipo="tel" [(valor)]="telefonoAlterno" />
      <ui-campo etiqueta="Correo" tipo="email" [(valor)]="correo" />
      <ui-campo etiqueta="Preferencia de contacto" [(valor)]="preferencia" />
      <label class="casilla-fila">
        <input
          class="casilla"
          type="checkbox"
          data-principal
          [checked]="esPrincipal()"
          (change)="esPrincipal.set($any($event.target).checked)"
        />
        Contacto principal
      </label>
      <label class="casilla-fila">
        <input
          class="casilla"
          type="checkbox"
          data-consentimiento
          [checked]="consentimiento()"
          (change)="consentimiento.set($any($event.target).checked)"
        />
        Acepta recibir comunicaciones
      </label>
      <div class="acciones">
        <button
          uiBoton
          type="button"
          variante="fantasma"
          [disabled]="ocupado()"
          (click)="ref.intentarCerrar(false)"
        >
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
          {{ datos.contacto ? 'Guardar cambios' : 'Crear contacto' }}
        </button>
      </div>
    </form>
  `,
  styleUrl: '../administracion/compartido/estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ContactoFormulario {
  private readonly api = inject(TercerosServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeFormularioDeContacto;
  private readonly intento = new IntentoLogico();
  private readonly c = this.datos.contacto;

  protected readonly nombre = signal(this.c?.nombre ?? '');
  protected readonly puesto = signal(this.c?.puesto ?? '');
  protected readonly telefono = signal(this.c?.telefono ?? '');
  protected readonly telefonoAlterno = signal(this.c?.telefonoAlterno ?? '');
  protected readonly correo = signal(this.c?.correo ?? '');
  protected readonly preferencia = signal(this.c?.preferenciaContacto ?? '');
  protected readonly esPrincipal = signal(this.c?.esPrincipal ?? false);
  protected readonly consentimiento = signal(this.c?.consentimientoComunicaciones ?? false);
  protected readonly errorNombre = signal<string | null>(null);
  protected readonly errorMedio = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);

  constructor() {
    // Con el envío en vuelo no se cierra: la clave del intento vive en el panel y volver a capturar duplicaría.
    this.ref.guardia = () => !this.ocupado();
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.error.set(null);
    this.errorNombre.set(this.nombre().trim() ? null : 'Escribe el nombre.');
    this.errorMedio.set(
      this.telefono().trim() || this.correo().trim() ? null : 'Escribe un teléfono o un correo.',
    );
    if (this.errorNombre() || this.errorMedio()) return;
    const cuerpo: DatosDeContacto = {
      nombre: this.nombre().trim(),
      puesto: o_null(this.puesto()),
      telefono: o_null(this.telefono()),
      telefonoAlterno: o_null(this.telefonoAlterno()),
      correo: o_null(this.correo()),
      preferenciaContacto: o_null(this.preferencia()),
      esPrincipal: this.esPrincipal(),
      consentimientoComunicaciones: this.consentimiento(),
    };
    this.ocupado.set(true);
    const id = this.datos.terceroId;
    const r = this.c
      ? await this.intento.ejecutar(
          { ...soloCambios(cuerpo, this.c), version: this.c.version },
          (k) =>
            this.api.editarContacto(
              id,
              this.c!.id,
              { ...soloCambios(cuerpo, this.c!), version: this.c!.version },
              k,
            ),
        )
      : await this.intento.ejecutar(cuerpo, (k) => this.api.crearContacto(id, cuerpo, k));
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar(this.c ? 'Contacto guardado' : 'Contacto creado');
    this.ref.cerrar(true);
  }
}
