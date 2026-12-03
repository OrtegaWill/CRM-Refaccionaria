import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { IntentoLogico } from '@nucleo';
import { CatalogoServicio } from '@nucleo/catalogo';
import type { AlcanceDeClave, ClaveConcepto, ErrorDeApi } from '@nucleo/fiscal';
import { FiscalServicio, errorDeCampo } from '@nucleo/fiscal';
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
import { CampoDeClave } from './campo-de-clave';

export interface DatosDeFormularioDeClave {
  /** `null`: asignar una clave a un concepto o categoría que se elige aquí. */
  readonly actual: ClaveConcepto | null;
  readonly nombre: string | null;
  /** Las claves ya capturadas: si el elegido tiene una, se corrige con su versión. */
  readonly existentes: readonly ClaveConcepto[];
}

const ALCANCES: OpcionSegmentada<AlcanceDeClave>[] = [
  { valor: 'categoria', etiqueta: 'Categoría' },
  { valor: 'concepto', etiqueta: 'Concepto' },
];

export const idDeClave = (c: Pick<ClaveConcepto, 'alcance' | 'conceptoId' | 'categoriaId'>) =>
  (c.alcance === 'concepto' ? c.conceptoId : c.categoriaId) ?? '';

/** Clave del SAT de una categoría o de un concepto (SPEC-FIS-001 §6.1 puntos 5 y 6). */
@Component({
  selector: 'app-clave-formulario',
  imports: [Aviso, Boton, Campo, CampoDeClave, Segmentado, Selector],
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
      @if (datos.actual) {
        <p>{{ datos.nombre }}</p>
      } @else {
        <ui-segmentado
          etiqueta="A qué se asigna"
          [opciones]="alcances"
          [valor]="alcance()"
          (valorChange)="cambiarAlcance($event)"
        />
        @if (alcance() === 'concepto') {
          <div class="conversion">
            <ui-campo
              etiqueta="Buscar concepto"
              tipo="search"
              [(valor)]="texto"
              (keydown.enter)="buscarConEnter($event)"
            />
            <button uiBoton type="button" (click)="buscarConceptos()">Consultar</button>
          </div>
        }
        <ui-selector
          [etiqueta]="alcance() === 'concepto' ? 'Concepto' : 'Categoría'"
          [opciones]="objetivos()"
          [valor]="objetivo()"
          (valorChange)="elegir($event)"
          [error]="errorObjetivo()"
        />
        @if (previa()) {
          <p class="ayuda" role="status" data-ya-tiene>Ya tiene clave: al guardar se corrige.</p>
        }
      }
      <app-campo-de-clave
        etiqueta="Clave de producto o servicio"
        catalogo="c_ClaveProdServ"
        [(valor)]="claveProducto"
        [error]="errorProducto()"
      />
      <app-campo-de-clave
        etiqueta="Clave de unidad (opcional)"
        catalogo="c_ClaveUnidad"
        [(valor)]="claveUnidad"
        [error]="errorUnidad()"
      />
      <app-campo-de-clave
        etiqueta="Objeto de impuesto (opcional)"
        catalogo="c_ObjetoImp"
        [(valor)]="objeto"
        [error]="errorObjeto()"
      />
      <p class="ayuda">Al guardar, la clave queda validada a tu nombre.</p>
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(false)">
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
          Guardar clave
        </button>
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
export class FormularioDeClave {
  private readonly api = inject(FiscalServicio);
  private readonly catalogo = inject(CatalogoServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeFormularioDeClave;
  private readonly intento = new IntentoLogico();
  private readonly a = this.datos.actual;

  protected readonly alcances = ALCANCES;
  protected readonly alcance = signal<AlcanceDeClave>(this.a?.alcance ?? 'categoria');
  protected readonly objetivo = signal<string | null>(this.a ? idDeClave(this.a) : null);
  protected readonly objetivos = signal<readonly OpcionSelector[]>([]);
  protected readonly texto = signal('');
  protected readonly previa = computed(
    () =>
      this.a ??
      this.datos.existentes.find(
        (c) => c.alcance === this.alcance() && idDeClave(c) === this.objetivo(),
      ) ??
      null,
  );
  protected readonly claveProducto = signal(this.a?.claveProducto ?? '');
  protected readonly claveUnidad = signal(this.a?.claveUnidad ?? '');
  protected readonly objeto = signal(this.a?.objetoImpuesto ?? '');
  protected readonly errorObjetivo = signal<string | null>(null);
  protected readonly errorProducto = signal<string | null>(null);
  protected readonly errorUnidad = signal<string | null>(null);
  protected readonly errorObjeto = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  private consulta = 0;
  /** Los campos muestran las claves guardadas de lo elegido: no deben pasar a otro. */
  private deLoElegido = false;

  constructor() {
    if (!this.a) void this.cargarCategorias();
  }

  protected cambiarAlcance(a: AlcanceDeClave | null): void {
    if (!a || a === this.alcance()) return;
    this.alcance.set(a);
    this.elegir(null);
    this.objetivos.set([]);
    this.consulta++;
    if (a === 'categoria') void this.cargarCategorias();
  }

  /**
   * Al elegir algo que ya tiene clave, se muestran sus valores para no borrarlos sin verlos; al dejarlo, se quitan. Lo
   * escrito sin haber cargado nada se conserva.
   */
  protected elegir(id: string | null): void {
    this.objetivo.set(id);
    const p = this.previa();
    if (!p && !this.deLoElegido) return;
    this.deLoElegido = !!p;
    this.claveProducto.set(p?.claveProducto ?? '');
    this.claveUnidad.set(p?.claveUnidad ?? '');
    this.objeto.set(p?.objetoImpuesto ?? '');
  }

  protected buscarConEnter(evento: Event): void {
    evento.preventDefault();
    void this.buscarConceptos();
  }

  protected async buscarConceptos(): Promise<void> {
    const mia = ++this.consulta;
    const r = await this.catalogo.listarConceptos({
      pagina: 1,
      tamano: 20,
      q: this.texto().trim(),
    });
    if (mia !== this.consulta) return;
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.elegir(null);
    this.objetivos.set(
      r.valor.datos.map((c) => ({ valor: c.id, etiqueta: `${c.codigo} ${c.nombre}` })),
    );
  }

  private async cargarCategorias(): Promise<void> {
    const mia = ++this.consulta;
    const r = await this.catalogo.listarClasificacion('categorias', {
      pagina: 1,
      tamano: 200,
      activo: true,
    });
    if (mia !== this.consulta) return;
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.objetivos.set(
      r.valor.datos.map((c) => ({ valor: c.id, etiqueta: `${c.clave} ${c.nombre}` })),
    );
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.error.set(null);
    const alcance = this.alcance();
    const objetivo = this.objetivo();
    const claveProducto = this.claveProducto().trim();
    this.errorObjetivo.set(objetivo ? null : 'Elige a qué se asigna la clave.');
    this.errorProducto.set(claveProducto ? null : 'Elige la clave de producto o servicio.');
    this.errorUnidad.set(null);
    this.errorObjeto.set(null);
    if (!objetivo || !claveProducto) return;

    const previa = this.previa();
    const cuerpo = {
      alcance,
      ...(alcance === 'concepto' ? { conceptoId: objetivo } : { categoriaId: objetivo }),
      claveProducto,
      claveUnidad: o_null(this.claveUnidad()),
      objetoImpuesto: o_null(this.objeto()),
      ...(previa ? { version: previa.version } : {}),
    };
    this.ocupado.set(true);
    const r = await this.intento.ejecutar(cuerpo, (k) => this.api.guardarClave(cuerpo, k));
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      this.errorProducto.set(errorDeCampo(r.error, 'claveProducto'));
      this.errorUnidad.set(errorDeCampo(r.error, 'claveUnidad'));
      this.errorObjeto.set(errorDeCampo(r.error, 'objetoImpuesto'));
      return;
    }
    this.notificaciones.mostrar('Clave guardada');
    this.ref.cerrar(true);
  }
}
