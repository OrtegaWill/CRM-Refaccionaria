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
import { FinanzasServicio } from '@nucleo/finanzas';
import type { SaldoFavorProveedor } from '@nucleo/finanzas';
import { Boton, SuperposicionServicio } from '@ui';
import { ColumnaTabla, Segmentado } from '@ui/pesados';
import { SelectorTercero } from '../compras/selector-tercero';
import { ListaInv } from '../inventarios/lista-inv';
import { mostrarFecha } from '../ter-cat/comun';
import { importeFin } from './comun-fin';
import { PERMISOS_FIN } from './permisos';
import {
  SaldoFavorProveedorDetalle,
  origenDeSaldoProveedor,
} from './saldos-favor-proveedor-detalle';

type Vista = 'con' | 'todos';
const VISTAS = [
  { valor: 'con' as Vista, etiqueta: 'Con saldo' },
  { valor: 'todos' as Vista, etiqueta: 'Todos' },
];

/**
 * Saldos a favor de proveedores (IT-631; SPEC-FIN-002 §5.2, US-FIN-011c). Nacen de una nota de crédito del proveedor en
 * Compras; aquí se consultan y, con `fin.cxp.administrar`, se aplican a un documento por pagar del mismo proveedor o se revierte
 * una aplicación. Importe, aplicado y saldo son del servidor: no se recalculan. Con `fin.cxp.consultar` solo se lee.
 */
@Component({
  selector: 'app-saldos-favor-proveedor',
  imports: [Boton, ListaInv, Segmentado, SelectorTercero],
  template: `
    <app-lista-inv
      titulo="Saldos a favor de proveedores"
      etiquetaTabla="Saldos a favor de proveedores"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para ver los saldos a favor de proveedores"
      [revision]="revision()"
      tituloVacio="No hay saldos a favor con ese filtro"
      descripcionVacio="Una nota de crédito del proveedor registrada en Compras deja aquí su saldo a favor."
      varianteVacio="sin-resultados"
      elementos="saldos"
      (activar)="abrir($event)"
    >
      <div filtros class="herramientas">
        <app-selector-tercero
          combo
          todos="Todos los proveedores"
          etiqueta="Proveedor"
          rol="proveedor"
          [(valor)]="proveedorId"
        />
        <ui-segmentado etiqueta="Qué ver" [opciones]="vistas" [(valor)]="vistaElegida" />
      </div>
    </app-lista-inv>
    <ng-template #celdaAcciones let-s>
      <button
        tamano="compacto"
        uiBoton
        type="button"
        variante="fantasma"
        data-ver
        (click)="abrir(s)"
      >
        Ver detalle
      </button>
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SaldosFavorProveedor {
  private readonly api = inject(FinanzasServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly lista = viewChild(ListaInv);

  protected readonly puedeVer = computed(
    () =>
      tienePermiso(this.sesion.permisos(), PERMISOS_FIN.cxpAdministrar) ||
      tienePermiso(this.sesion.permisos(), PERMISOS_FIN.cxpConsultar),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly vistas = VISTAS;
  protected readonly proveedorId = signal<string | null>(null);
  protected readonly vistaElegida = signal<Vista | null>('con');
  protected readonly revision = computed(
    () => `${this.proveedorId() ?? ''}|${this.vistaElegida() ?? ''}`,
  );

  private readonly celdaAcciones =
    viewChild<TemplateRef<{ $implicit: SaldoFavorProveedor }>>('celdaAcciones');
  protected readonly columnas = computed<ColumnaTabla<SaldoFavorProveedor>[]>(() => [
    { clave: 'proveedor', encabezado: 'Proveedor', peso: 2, valor: (s) => s.proveedor.nombre },
    { clave: 'origen', encabezado: 'Origen', valor: (s) => origenDeSaldoProveedor(s) },
    { clave: 'creado', encabezado: 'Desde', valor: (s) => mostrarFecha(s.creadoEn) },
    { clave: 'importe', encabezado: 'Importe', tipo: 'cifra', valor: (s) => importeFin(s.importe) },
    {
      clave: 'aplicado',
      encabezado: 'Aplicado',
      tipo: 'cifra',
      valor: (s) => importeFin(s.aplicado),
    },
    { clave: 'saldo', encabezado: 'Saldo', tipo: 'cifra', valor: (s) => importeFin(s.saldo) },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaAcciones() },
  ]);
  protected readonly claveFila = (s: SaldoFavorProveedor) => s.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarSaldosFavorProveedor({
      ...p,
      proveedorId: this.proveedorId() || null,
      conSaldo: this.vistaElegida() === 'con' ? true : null,
    });

  protected abrir(s: SaldoFavorProveedor): void {
    if (!this.puedeVer()) return;
    this.superposicion.abrirPanel<boolean, { id: string }>(SaldoFavorProveedorDetalle, {
      titulo: `Saldo a favor de ${s.proveedor.nombre}`,
      datos: { id: s.id },
      ancho: 'amplio',
      releer: () => this.lista()?.recargar(),
    });
  }
}
