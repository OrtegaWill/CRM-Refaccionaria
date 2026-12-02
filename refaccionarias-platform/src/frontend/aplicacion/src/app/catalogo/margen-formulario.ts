import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { IntentoLogico } from '@nucleo';
import type { Clasificacion, DatosDeMargen, ErrorDeApi, MargenMinimo } from '@nucleo/catalogo';
import { CatalogoServicio } from '@nucleo/catalogo';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { OpcionSegmentada, OpcionSelector, Segmentado, Selector } from '@ui/pesados';
import { SelectorConcepto } from './selector-concepto';

export interface DatosDeFormularioDeMargen {
  /** `null`: se fija un margen nuevo; con valor, se cambia ese. */
  readonly margen: MargenMinimo | null;
  /** Nombre de aquello a lo que pertenece el margen (al cambiar uno existente). */
  readonly nombre: string;
  readonly categorias: readonly Clasificacion[];
}

type Alcance = 'categoria' | 'producto';
const ALCANCES: OpcionSegmentada<Alcance>[] = [
  { valor: 'categoria', etiqueta: 'De una categoría' },
  { valor: 'producto', etiqueta: 'De un producto' },
];

/** De 0 a menos de 100, con cuatro decimales como máximo (SPEC-CAT-001, margen mínimo). */
const PORCENTAJE = /^\d{1,2}(\.\d{1,4})?$/;

/**
 * Fija o cambia un margen mínimo (IT-029, C6): de una categoría o de un producto, nunca de los dos. Si el destino ya
 * tiene margen, lo cambia con su `version`; la consulta previa la hace esta pantalla. El `PUT` lleva `conceptoId` o
 * `categoriaId`, el porcentaje y, al cambiar uno existente, la versión.
 */
@Component({
  selector: 'app-margen-formulario',
  imports: [Aviso, Boton, Campo, SelectorConcepto, Segmentado, Selector],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      @if (datos.margen) {
        <p class="texto" data-destino>{{ datos.nombre }}</p>
      } @else {
        <ui-segmentado
          etiqueta="Alcance del margen"
          [opciones]="alcances"
          [valor]="alcance()"
          (valorChange)="alcance.set($event ?? 'categoria')"
        />
        @if (alcance() === 'categoria') {
          <ui-selector
            etiqueta="Categoría"
            marcador="Elige la categoría"
            [opciones]="opcionesCategoria"
            [buscable]="true"
            [error]="errorDestino()"
            [(valor)]="categoriaId"
          />
        } @else {
          <app-selector-concepto
            etiqueta="Producto"
            [error]="errorDestino()"
            [(valor)]="conceptoId"
          />
        }
      }
      <ui-campo etiqueta="Margen mínimo (%)" [(valor)]="porcentaje" [error]="errorPorcentaje()" />
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(false)">
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
          {{ datos.margen ? 'Guardar cambios' : 'Fijar margen' }}
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MargenFormulario {
  private readonly api = inject(CatalogoServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeFormularioDeMargen;
  private readonly intento = new IntentoLogico();
  private readonly m = this.datos.margen;

  protected readonly alcances = ALCANCES;
  protected readonly opcionesCategoria: OpcionSelector[] = this.datos.categorias
    .filter((c) => c.activo)
    .map((c) => ({ valor: c.id, etiqueta: c.nombre }));
  protected readonly alcance = signal<Alcance>('categoria');
  protected readonly categoriaId = signal<string | null>(null);
  protected readonly conceptoId = signal<string | null>(null);
  protected readonly porcentaje = signal(this.m ? String(this.m.porcentaje) : '');
  protected readonly errorDestino = signal<string | null>(null);
  protected readonly errorPorcentaje = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly destinoElegido = computed(() =>
    this.alcance() === 'categoria' ? this.categoriaId() : this.conceptoId(),
  );

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.error.set(null);
    const texto = this.porcentaje().trim();
    this.errorPorcentaje.set(
      PORCENTAJE.test(texto) && Number(texto) < 100
        ? null
        : 'Escribe un porcentaje de 0 a menos de 100, con hasta cuatro decimales.',
    );
    this.errorDestino.set(
      this.m || this.destinoElegido()
        ? null
        : this.alcance() === 'categoria'
          ? 'Elige la categoría.'
          : 'Elige el producto.',
    );
    if (this.errorPorcentaje() || this.errorDestino()) return;
    const porcentaje = Number(texto);

    this.ocupado.set(true);
    const destino = this.m
      ? this.m.conceptoId
        ? { conceptoId: this.m.conceptoId }
        : { categoriaId: this.m.categoriaId as string }
      : this.alcance() === 'categoria'
        ? { categoriaId: this.categoriaId() as string }
        : { conceptoId: this.conceptoId() as string };
    // Si el destino ya tiene margen, se cambia con su versión (el servidor la exige).
    let version = this.m?.version;
    if (!this.m) {
      const previo = await this.api.listarMargenes({ pagina: 1, tamano: 1, ...destino });
      if (!previo.ok) {
        this.ocupado.set(false);
        this.error.set(previo.error);
        return;
      }
      version = previo.valor.datos[0]?.version;
    }
    const cuerpo: DatosDeMargen = { ...destino, porcentaje, ...(version ? { version } : {}) };
    const r = await this.intento.ejecutar(cuerpo, (k) => this.api.fijarMargen(cuerpo, k));
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar('Margen guardado');
    this.ref.cerrar(true);
  }
}
