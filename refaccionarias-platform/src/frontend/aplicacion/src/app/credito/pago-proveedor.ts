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
import { Boton, Campo, Insignia, SuperposicionServicio } from '@ui';
import { ColumnaTabla } from '@ui/pesados';
import { SelectorTercero } from '../compras/selector-tercero';
import { ListaInv } from '../inventarios/lista-inv';
import { aFechaIso } from '../ter-cat/comun';
import {
  ETIQUETA_DE_PAGO,
  EstadoDePago,
  PagoProveedor,
  PagosProveedorServicio,
  importeFin,
} from './comun-fin';
import { PERMISOS_FIN } from './permisos';
import { PagoProveedorFormulario } from './pago-proveedor-formulario';
import { PagoProveedorReversa } from './pago-proveedor-reversa';

const MENSAJE_FECHA = 'Escribe una fecha real con el formato AAAA-MM-DD, por ejemplo 2026-12-31.';
function fechaDe(texto: string): { valida: boolean; valor: string | null } {
  const t = texto.trim();
  if (t === '') return { valida: true, valor: null };
  return aFechaIso(t) === null ? { valida: false, valor: null } : { valida: true, valor: t };
}

/**
 * Pagos a proveedores (SPEC-FIN-002 §5.2, US-FIN-011). Un pago no se edita ni se borra: se revierte, completo y con la
 * autorización de otra persona. Exige `fin.cxp.administrar`. No mueve caja ni banco.
 */
import { CampoFecha } from '../administracion/compartido/campo-fecha';

@Component({
  selector: 'app-pagos-proveedor',
  imports: [CampoFecha, Boton, Campo, Insignia, ListaInv, SelectorTercero],
  template: `
    <app-lista-inv
      titulo="Pagos a proveedores"
      etiquetaTabla="Pagos a proveedores"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeAdministrar()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para ver los pagos a proveedores"
      [revision]="revision()"
      [habilitada]="fechasValidas()"
      mensajeSinFiltro="Corrige las fechas del filtro: AAAA-MM-DD, por ejemplo 2026-12-31."
      tituloVacio="No hay pagos con ese filtro"
      descripcionVacio="Un pago registrado aquí baja el saldo de los documentos por pagar."
      varianteVacio="sin-resultados"
      elementos="pagos"
    >
      <div encabezado>
        @if (puedeAdministrar()) {
          <button uiBoton type="button" variante="primario" data-nuevo (click)="nuevo()">
            Registrar pago
          </button>
        }
      </div>
      <div filtros class="herramientas">
        <app-selector-tercero
          combo
          todos="Todos los proveedores"
          etiqueta="Proveedor"
          rol="proveedor"
          [(valor)]="proveedorId"
        />
        <ui-campo etiqueta="Folio" [(valor)]="folio" />
        <app-campo-fecha etiqueta="Desde (AAAA-MM-DD)" [(valor)]="desde" [error]="errorDesde()" />
        <app-campo-fecha etiqueta="Hasta (AAAA-MM-DD)" [(valor)]="hasta" [error]="errorHasta()" />
      </div>
    </app-lista-inv>
    <ng-template #celdaEstado let-p>
      <ui-insignia
        [tono]="p.estado === 'vigente' ? 'correcto' : 'neutra'"
        [texto]="etiqueta(p.estado)"
      />
    </ng-template>
    <ng-template #celdaAcciones let-p>
      @if (p.estado === 'vigente') {
        <button
          tamano="compacto"
          uiBoton
          type="button"
          variante="fantasma"
          data-revertir
          (click)="revertir(p)"
        >
          Revertir
        </button>
      }
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PagosProveedor {
  private readonly api = inject(PagosProveedorServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly lista = viewChild(ListaInv);

  protected readonly puedeAdministrar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_FIN.cxpAdministrar),
  );
  protected readonly sinPermiso = computed(
    () => this.sesion.permisosListos() && !this.puedeAdministrar(),
  );
  protected readonly proveedorId = signal<string | null>(null);
  protected readonly folio = signal('');
  protected readonly desde = signal('');
  protected readonly hasta = signal('');
  private readonly d = computed(() => fechaDe(this.desde()));
  private readonly h = computed(() => fechaDe(this.hasta()));
  protected readonly errorDesde = computed(() => (this.d().valida ? null : MENSAJE_FECHA));
  protected readonly errorHasta = computed(() => (this.h().valida ? null : MENSAJE_FECHA));
  protected readonly fechasValidas = computed(() => this.d().valida && this.h().valida);
  protected readonly revision = computed(
    () =>
      `${this.proveedorId() ?? ''}|${this.folio().trim()}|${this.d().valor ?? ''}|${this.h().valor ?? ''}`,
  );
  protected etiqueta = (e: EstadoDePago) => ETIQUETA_DE_PAGO[e];

  private readonly celdaEstado =
    viewChild<TemplateRef<{ $implicit: PagoProveedor }>>('celdaEstado');
  private readonly celdaAcciones =
    viewChild<TemplateRef<{ $implicit: PagoProveedor }>>('celdaAcciones');
  protected readonly columnas = computed<ColumnaTabla<PagoProveedor>[]>(() => [
    { clave: 'folio', encabezado: 'Folio', tipo: 'codigo', valor: (p) => p.folio },
    { clave: 'proveedor', encabezado: 'Proveedor', valor: (p) => p.proveedor.nombre },
    { clave: 'fecha', encabezado: 'Fecha', valor: (p) => p.fechaPago.slice(0, 10) },
    { clave: 'forma', encabezado: 'Forma de pago', valor: (p) => p.formaPago.descripcion },
    { clave: 'referencia', encabezado: 'Referencia', valor: (p) => p.referencia ?? '' },
    { clave: 'importe', encabezado: 'Importe', tipo: 'cifra', valor: (p) => importeFin(p.importe) },
    { clave: 'estado', encabezado: 'Estado', peso: 2, minimo: 4, plantilla: this.celdaEstado() },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaAcciones() },
  ]);
  protected readonly claveFila = (p: PagoProveedor) => p.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listar({
      ...p,
      proveedorId: this.proveedorId() || null,
      folio: this.folio().trim() || null,
      desde: this.d().valor,
      hasta: this.h().valor,
    });

  protected nuevo(): void {
    if (!this.puedeAdministrar()) return;
    this.superposicion.abrirPanel<boolean>(PagoProveedorFormulario, {
      titulo: 'Registrar pago a proveedor',
      ancho: 'amplio',
      releer: () => this.lista()?.recargar(),
    });
  }

  protected revertir(p: PagoProveedor): void {
    if (!this.puedeAdministrar()) return;
    this.superposicion.abrirPanel<boolean, { pago: PagoProveedor }>(PagoProveedorReversa, {
      titulo: `Revertir el pago ${p.folio}`,
      datos: { pago: p },
      ancho: 'amplio',
      releer: () => this.lista()?.recargar(),
    });
  }
}
