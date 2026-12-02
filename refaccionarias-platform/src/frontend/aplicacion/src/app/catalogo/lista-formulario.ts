import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { IntentoLogico } from '@nucleo';
import type { CambioDeLista, DatosDeLista, ErrorDeApi, ListaDePrecios } from '@nucleo/catalogo';
import { CatalogoServicio } from '@nucleo/catalogo';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';
import { sinVacio } from '../ter-cat/comun';

export interface DatosDeFormularioDeLista {
  /** `null`: lista nueva. */
  readonly lista: ListaDePrecios | null;
  /** Monedas del catálogo general de CORE; en E1 solo hay MXN. */
  readonly monedas: readonly OpcionSelector[];
}

/**
 * Alta y edición de una lista de precios (IT-024; SPEC-CAT-001 §5.1). La clave no se edita. Cada lista dice si
 * su precio incluye impuesto (DEC-116, decisión 1). Nunca se borra: se desactiva con `activa: false`. Las
 * listas reales del negocio son un valor pendiente y no se siembran.
 */
@Component({
  selector: 'app-lista-formulario',
  imports: [Aviso, Boton, Campo, Selector],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      <ui-campo
        etiqueta="Clave"
        [(valor)]="clave"
        [error]="errorClave()"
        [deshabilitado]="!!datos.lista"
      />
      <ui-campo etiqueta="Nombre" [(valor)]="nombre" [error]="errorNombre()" />
      <ui-campo etiqueta="Descripción" [(valor)]="descripcion" />
      <ui-selector
        etiqueta="Moneda"
        [opciones]="datos.monedas"
        [(valor)]="monedaId"
        [error]="errorMoneda()"
      />
      <label class="casilla-fila">
        <input
          class="casilla"
          type="checkbox"
          data-impuesto
          [checked]="impuestoIncluido()"
          (change)="impuestoIncluido.set($any($event.target).checked)"
        />
        El precio incluye impuesto
      </label>
      @if (datos.lista) {
        <label class="casilla-fila">
          <input
            class="casilla"
            type="checkbox"
            data-activa
            [checked]="activa()"
            (change)="activa.set($any($event.target).checked)"
          />
          Lista activa
        </label>
      }
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(false)">
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
          {{ datos.lista ? 'Guardar cambios' : 'Crear lista' }}
        </button>
      </div>
    </form>
  `,
  styleUrl: '../administracion/compartido/estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ListaFormulario {
  private readonly api = inject(CatalogoServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeFormularioDeLista;
  private readonly intento = new IntentoLogico();
  private readonly l = this.datos.lista;

  protected readonly clave = signal(this.l?.clave ?? '');
  protected readonly nombre = signal(this.l?.nombre ?? '');
  protected readonly descripcion = signal(this.l?.descripcion ?? '');
  protected readonly monedaId = signal<string | null>(
    this.l?.monedaId ?? this.datos.monedas[0]?.valor ?? null,
  );
  protected readonly impuestoIncluido = signal(this.l?.impuestoIncluido ?? false);
  protected readonly activa = signal(this.l?.activa ?? true);
  protected readonly errorClave = signal<string | null>(null);
  protected readonly errorNombre = signal<string | null>(null);
  protected readonly errorMoneda = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.error.set(null);
    this.errorClave.set(this.l || this.clave().trim() ? null : 'Escribe la clave.');
    this.errorNombre.set(this.nombre().trim() ? null : 'Escribe el nombre.');
    this.errorMoneda.set(this.monedaId() ? null : 'Elige la moneda.');
    if (this.errorClave() || this.errorNombre() || this.errorMoneda()) return;
    this.ocupado.set(true);
    let r;
    if (!this.l) {
      const cuerpo: DatosDeLista = {
        clave: this.clave().trim(),
        nombre: this.nombre().trim(),
        descripcion: sinVacio(this.descripcion()),
        monedaId: this.monedaId() as string,
        impuestoIncluido: this.impuestoIncluido(),
      };
      r = await this.intento.ejecutar(cuerpo, (k) => this.api.crearLista(cuerpo, k));
    } else {
      const l = this.l;
      const cuerpo: CambioDeLista = {
        ...(this.nombre().trim() !== l.nombre ? { nombre: this.nombre().trim() } : {}),
        ...(this.descripcion().trim() !== (l.descripcion ?? '')
          ? { descripcion: sinVacio(this.descripcion()) ?? null }
          : {}),
        ...(this.monedaId() !== l.monedaId ? { monedaId: this.monedaId() as string } : {}),
        ...(this.impuestoIncluido() !== (l.impuestoIncluido ?? false)
          ? { impuestoIncluido: this.impuestoIncluido() }
          : {}),
        ...(this.activa() !== l.activa ? { activa: this.activa() } : {}),
        version: l.version,
      };
      r = await this.intento.ejecutar(cuerpo, (k) => this.api.editarLista(l.id, cuerpo, k));
    }
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar(this.l ? 'Lista guardada' : 'Lista creada');
    this.ref.cerrar(true);
  }
}
