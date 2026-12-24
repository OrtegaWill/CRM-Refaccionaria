import {
  ChangeDetectionStrategy,
  Component,
  TemplateRef,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { hoyEnZona } from '@nucleo/comun/hoy-en-zona';
import { InventariosServicio } from '@nucleo/inventarios';
import type { RenglonDeValuacion } from '@nucleo/inventarios';
import { Boton, Insignia } from '@ui';
import { CampoFecha } from '../administracion/compartido/campo-fecha';
import { ColumnaTabla } from '@ui/pesados';
import { AlmacenesDeInv } from './almacenes.servicio';
import { cantidad, concepto, costoUnitario, esFecha, importe } from './comun-inv';
import { ListaInv } from './lista-inv';
import { ResumenVigente } from './lista-inv-resumen';
import { PERMISOS_INV } from './permisos';
import { SelectorAlmacen } from './selector-almacen';

/**
 * Valuación del inventario a una fecha (IT-030; SPEC-INV-001 §5.1, FR-INV-007). Costos e importes **solo con
 * `cat.costo.consultar`**: sin él no se pide ni se muestra nada. El costo promedio es por producto y sucursal (SC-013) y
 * viaja con cuatro decimales; los importes, con dos. La fecha es obligatoria y no puede ser futura. Una existencia
 * negativa se valúa y se señala. «Hoy» es el de la zona de la sucursal que da la sesión, no el del aparato (IT-562); si
 * no llega, la fecha queda vacía y es el servidor quien rechaza una futura.
 */
@Component({
  selector: 'app-valuacion',
  imports: [Boton, CampoFecha, Insignia, ListaInv, SelectorAlmacen],
  template: `
    <app-lista-inv
      titulo="Valuación"
      etiquetaTabla="Valuación"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para consultar costos"
      [revision]="revision()"
      [habilitada]="fechaAplicada() !== null"
      mensajeSinFiltro="Escribe una fecha válida (AAAA-MM-DD) que no sea futura y pulsa «Consultar»."
      tituloVacio="No hay existencias que valuar a esa fecha"
      elementos="renglones"
    >
      <form
        filtros
        class="herramientas"
        novalidate
        (submit)="consultar($event)"
        aria-label="Filtros de la valuación"
      >
        <app-campo-fecha etiqueta="Fecha (AAAA-MM-DD)" [(valor)]="fecha" [error]="errorFecha()" />
        <app-selector-almacen
          etiqueta="Almacén"
          marcador="Todos los almacenes"
          [conTodos]="true"
          [(valor)]="almacen"
        />
        <button uiBoton type="submit" variante="primario" data-consultar>Consultar</button>
      </form>
      @if (total.dato(); as t) {
        <p class="texto" data-valor-total>
          Valor total al {{ fechaAplicada() }}: <strong>{{ importe(t.valor, t.moneda) }}</strong>
        </p>
      }
    </app-lista-inv>
    <ng-template #celdaConcepto let-r>
      {{ nombre(r) }}
      @if (r.negativa) {
        <ui-insignia tono="peligro" texto="Existencia negativa" />
      }
    </ng-template>
    <ng-template #celdaAlmacen let-r>{{ almacenes.nombre(r.almacenId) }}</ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Valuacion {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  protected readonly almacenes = inject(AlmacenesDeInv);

  /** Sin `cat.costo.consultar` la pantalla no consulta nada. */
  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.costo),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());

  private zona: string | undefined;
  protected readonly fecha = signal('');
  protected readonly almacen = signal<string | null>('');
  protected readonly errorFecha = signal<string | null>(null);
  /** La fecha ya validada con la que se consulta; `null` mientras no hay una válida. */
  protected readonly fechaAplicada = signal<string | null>(null);
  private readonly almacenAplicado = signal('');
  protected readonly revision = computed(() => `${this.fechaAplicada()}|${this.almacenAplicado()}`);
  protected readonly total = new ResumenVigente<{ valor: number; moneda: string }>(() =>
    this.revision(),
  );
  protected readonly moneda = computed(() => this.total.dato()?.moneda ?? 'MXN');
  protected importe = importe;
  protected nombre = concepto;

  private readonly celdaConcepto =
    viewChild<TemplateRef<{ $implicit: RenglonDeValuacion }>>('celdaConcepto');
  private readonly celdaAlmacen =
    viewChild<TemplateRef<{ $implicit: RenglonDeValuacion }>>('celdaAlmacen');
  protected readonly columnas = computed<ColumnaTabla<RenglonDeValuacion>[]>(() => [
    { clave: 'concepto', encabezado: 'Producto', peso: 3, plantilla: this.celdaConcepto() },
    { clave: 'almacen', encabezado: 'Almacén', peso: 2, plantilla: this.celdaAlmacen() },
    {
      clave: 'existencia',
      encabezado: 'Existencia',
      tipo: 'cifra',
      valor: (r) => cantidad(r.existencia),
    },
    {
      clave: 'costoPromedio',
      encabezado: 'Costo promedio',
      minimo: 3,
      tipo: 'cifra',
      valor: (r) => costoUnitario(r.costoPromedio),
    },
    {
      clave: 'valor',
      encabezado: 'Valor',
      tipo: 'cifra',
      valor: (r) => importe(r.valor, this.moneda()),
    },
  ]);
  protected readonly claveFila = (r: RenglonDeValuacion) => `${r.conceptoId}|${r.almacenId}`;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.total.pedir(
      () =>
        this.api.obtenerValuacion({
          ...p,
          fecha: this.fechaAplicada() as string,
          almacenId: this.almacenAplicado() || null,
        }),
      (v) => ({ valor: v.valorTotal, moneda: v.moneda }),
    );

  constructor() {
    void this.sesion.contextoDeSesion().then((c) => {
      this.zona = c?.sucursal.zonaHoraria;
      const hoy = hoyEnZona(this.zona);
      // Lo que la persona ya haya escrito no se pisa.
      if (hoy === null || this.fecha() !== '') return;
      this.fecha.set(hoy);
      this.fechaAplicada.set(hoy);
    });
  }

  protected consultar(evento: Event): void {
    evento.preventDefault();
    const f = this.fecha().trim();
    if (!esFecha(f)) {
      this.errorFecha.set('Escribe una fecha real como AAAA-MM-DD o elígela en el calendario.');
      this.fechaAplicada.set(null);
      return;
    }
    const hoy = hoyEnZona(this.zona);
    if (hoy !== null && f > hoy) {
      this.errorFecha.set('La fecha no puede ser futura.');
      this.fechaAplicada.set(null);
      return;
    }
    this.errorFecha.set(null);
    this.almacenAplicado.set(this.almacen() ?? '');
    this.fechaAplicada.set(f);
  }
}
