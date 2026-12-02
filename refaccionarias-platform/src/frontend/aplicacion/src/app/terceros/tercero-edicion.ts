import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { IntentoLogico } from '@nucleo';
import type {
  CambioDeTercero,
  ClasificacionDeTercero,
  ErrorDeApi,
  Tercero,
  TipoPersona,
} from '@nucleo/terceros';
import { TercerosServicio } from '@nucleo/terceros';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { OpcionSegmentada, OpcionSelector, Segmentado, Selector } from '@ui/pesados';
import { o_null } from '../ter-cat/comun';

export interface DatosDeEdicionDeTercero {
  readonly tercero: Tercero;
  readonly clasificaciones: readonly ClasificacionDeTercero[];
}

/**
 * Edición de los datos de un tercero (`PUT /ter/terceros/{id}` con `version`). No cambia roles, estado ni
 * bloqueos: tienen sus propias acciones. Solo viaja lo que cambió; el público en general no admite cambiar el
 * identificador fiscal ni el tipo de persona (el servidor responde 422). Se cierra con el tercero guardado.
 */
@Component({
  selector: 'app-tercero-edicion',
  imports: [Aviso, Boton, Campo, Segmentado, Selector],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      <ui-campo etiqueta="Nombre" [(valor)]="nombre" [error]="errorNombre()" />
      <ui-segmentado
        etiqueta="Tipo de persona"
        [opciones]="tipos"
        [valor]="tipoPersona()"
        (valorChange)="tipoPersona.set($event ?? 'fisica')"
      />
      <ui-campo etiqueta="Nombre comercial" [(valor)]="nombreComercial" />
      <ui-campo etiqueta="Identificador fiscal" [(valor)]="identificadorFiscal" />
      <ui-selector
        etiqueta="Clasificación"
        marcador="Sin clasificación"
        [opciones]="clasificaciones"
        [buscable]="true"
        [(valor)]="clasificacionId"
      />
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(undefined)">
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
          Guardar cambios
        </button>
      </div>
    </form>
  `,
  styleUrl: '../administracion/compartido/estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TerceroEdicion {
  private readonly api = inject(TercerosServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<Tercero>>(RefSuperposicion);
  private readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeEdicionDeTercero;
  private readonly intento = new IntentoLogico();
  private readonly t = this.datos.tercero;

  protected readonly tipos: OpcionSegmentada<TipoPersona>[] = [
    { valor: 'fisica', etiqueta: 'Persona física' },
    { valor: 'moral', etiqueta: 'Persona moral' },
  ];
  protected readonly clasificaciones: OpcionSelector[] = this.datos.clasificaciones.map((c) => ({
    valor: c.id,
    etiqueta: c.nombre,
  }));
  protected readonly nombre = signal(this.t.nombre);
  protected readonly tipoPersona = signal<TipoPersona>(this.t.tipoPersona);
  protected readonly nombreComercial = signal(this.t.nombreComercial ?? '');
  protected readonly identificadorFiscal = signal(this.t.identificadorFiscal ?? '');
  protected readonly clasificacionId = signal<string | null>(this.t.clasificacionId);
  protected readonly errorNombre = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.error.set(null);
    this.errorNombre.set(this.nombre().trim() ? null : 'Escribe el nombre.');
    if (this.errorNombre()) return;
    const t = this.t;
    const cambio: CambioDeTercero = {
      ...(this.nombre().trim() !== t.nombre ? { nombre: this.nombre().trim() } : {}),
      ...(this.tipoPersona() !== t.tipoPersona ? { tipoPersona: this.tipoPersona() } : {}),
      ...(o_null(this.nombreComercial()) !== t.nombreComercial
        ? { nombreComercial: o_null(this.nombreComercial()) }
        : {}),
      ...(o_null(this.identificadorFiscal()) !== t.identificadorFiscal
        ? { identificadorFiscal: o_null(this.identificadorFiscal()) }
        : {}),
      ...(this.clasificacionId() !== t.clasificacionId
        ? { clasificacionId: this.clasificacionId() }
        : {}),
      version: t.version,
    };
    this.ocupado.set(true);
    const r = await this.intento.ejecutar(cambio, (k) => this.api.editarTercero(t.id, cambio, k));
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar('Tercero guardado');
    this.ref.cerrar(r.valor);
  }
}
