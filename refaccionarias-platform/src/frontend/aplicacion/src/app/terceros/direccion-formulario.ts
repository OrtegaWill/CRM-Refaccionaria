import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { IntentoLogico } from '@nucleo';
import type { DatosDeDireccion, Direccion, ErrorDeApi, TipoDeDireccion } from '@nucleo/terceros';
import { TercerosServicio } from '@nucleo/terceros';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';
import { o_null, soloCambios } from '../ter-cat/comun';

export interface DatosDeFormularioDeDireccion {
  readonly terceroId: string;
  /** `null`: dirección nueva. */
  readonly direccion: Direccion | null;
}

export const TIPOS_DE_DIRECCION: OpcionSelector<TipoDeDireccion>[] = [
  { valor: 'fiscal', etiqueta: 'Fiscal' },
  { valor: 'entrega', etiqueta: 'Entrega' },
  { valor: 'cobranza', etiqueta: 'Cobranza' },
];

/**
 * Alta y edición de una dirección (SPEC-TER-001 §5.1). Son campos de texto: la dirección fiscal para el
 * comprobante la valida FIS, no TER. El tipo es obligatorio y se admiten varias por tipo.
 */
@Component({
  selector: 'app-direccion-formulario',
  imports: [Aviso, Boton, Campo, Selector],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      <ui-selector
        etiqueta="Tipo de dirección"
        [opciones]="tipos"
        [(valor)]="tipo"
        [error]="errorTipo()"
      />
      <ui-campo etiqueta="Calle" [(valor)]="calle" />
      <ui-campo etiqueta="Número exterior" [(valor)]="numeroExterior" />
      <ui-campo etiqueta="Número interior" [(valor)]="numeroInterior" />
      <ui-campo etiqueta="Colonia" [(valor)]="colonia" />
      <ui-campo etiqueta="Municipio" [(valor)]="municipio" />
      <ui-campo etiqueta="Estado" [(valor)]="estado" />
      <ui-campo etiqueta="Código postal" [(valor)]="codigoPostal" />
      <ui-campo etiqueta="País" [(valor)]="pais" />
      <ui-campo etiqueta="Referencias" [(valor)]="referencias" />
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
          {{ datos.direccion ? 'Guardar cambios' : 'Crear dirección' }}
        </button>
      </div>
    </form>
  `,
  styleUrl: '../administracion/compartido/estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DireccionFormulario {
  private readonly api = inject(TercerosServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeFormularioDeDireccion;
  private readonly intento = new IntentoLogico();
  private readonly d = this.datos.direccion;

  protected readonly tipos = TIPOS_DE_DIRECCION;
  protected readonly tipo = signal<TipoDeDireccion | null>(this.d?.tipo ?? null);
  protected readonly calle = signal(this.d?.calle ?? '');
  protected readonly numeroExterior = signal(this.d?.numeroExterior ?? '');
  protected readonly numeroInterior = signal(this.d?.numeroInterior ?? '');
  protected readonly colonia = signal(this.d?.colonia ?? '');
  protected readonly municipio = signal(this.d?.municipio ?? '');
  protected readonly estado = signal(this.d?.estado ?? '');
  protected readonly codigoPostal = signal(this.d?.codigoPostal ?? '');
  protected readonly pais = signal(this.d?.pais ?? '');
  protected readonly referencias = signal(this.d?.referencias ?? '');
  protected readonly errorTipo = signal<string | null>(null);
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
    const tipo = this.tipo();
    this.errorTipo.set(tipo ? null : 'Elige el tipo de dirección.');
    if (!tipo) return;
    const cuerpo: DatosDeDireccion = {
      tipo,
      calle: o_null(this.calle()),
      numeroExterior: o_null(this.numeroExterior()),
      numeroInterior: o_null(this.numeroInterior()),
      colonia: o_null(this.colonia()),
      municipio: o_null(this.municipio()),
      estado: o_null(this.estado()),
      codigoPostal: o_null(this.codigoPostal()),
      pais: o_null(this.pais()),
      referencias: o_null(this.referencias()),
    };
    this.ocupado.set(true);
    const id = this.datos.terceroId;
    const r = this.d
      ? await this.intento.ejecutar(
          { ...soloCambios(cuerpo, this.d), version: this.d.version },
          (k) =>
            this.api.editarDireccion(
              id,
              this.d!.id,
              { ...soloCambios(cuerpo, this.d!), version: this.d!.version },
              k,
            ),
        )
      : await this.intento.ejecutar(cuerpo, (k) => this.api.crearDireccion(id, cuerpo, k));
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar(this.d ? 'Dirección guardada' : 'Dirección creada');
    this.ref.cerrar(true);
  }
}
