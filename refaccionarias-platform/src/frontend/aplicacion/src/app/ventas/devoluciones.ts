import {
  ChangeDetectionStrategy,
  Component,
  TemplateRef,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { CampoFecha, validarPeriodo } from '../administracion/compartido/campo-fecha';
import { SesionServicio } from '@nucleo';
import { hoyEnZona } from '@nucleo/comun/hoy-en-zona';
import { formatearImporte } from '@nucleo/comun/importe';
import { DevolucionesServicio } from '@nucleo/ventas';
import type { ElementoDeDevolucion } from '@nucleo/ventas';
import { Boton, Campo, SuperposicionServicio } from '@ui';
import { ListaInv } from '../inventarios/lista-inv';
import { mostrarFecha } from '../ter-cat/comun';
import {
  DatosDeLaDevolucion,
  DevolucionDetalle,
  RESOLUCIONES_DE_DEVOLUCION,
} from './devolucion-detalle';
import { PERMISOS_VEN, cualquiera } from './permisos';

/**
 * Devoluciones de venta (IT-477; SPEC-VEN-003 §5.1, `GET /ven/devoluciones`): solo consulta, de esta sucursal. Se abre con
 * `ven.devolucion.registrar` o `rep.ventas.consultar`; registrar sigue siendo del documento.
 */
@Component({
  selector: 'app-devoluciones',
  imports: [Boton, Campo, ListaInv, CampoFecha],
  template: `
    <app-lista-inv
      titulo="Devoluciones"
      etiquetaTabla="Devoluciones"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para consultar las devoluciones"
      [revision]="revision()"
      [habilitada]="fechasValidas()"
      [mensajeSinFiltro]="periodo().aviso"
      tituloVacio="No hay devoluciones con esos filtros"
      descripcionVacio="Las devoluciones que se registren desde un documento aparecen aquí."
      elementos="devoluciones"
      (activar)="ver($event)"
    >
      <div filtros class="herramientas">
        <ui-campo etiqueta="Folio" [(valor)]="folio" />
        <app-campo-fecha
          etiqueta="Desde (AAAA-MM-DD)"
          [(valor)]="desde"
          [error]="periodo().desde"
        />
        <app-campo-fecha
          etiqueta="Hasta (AAAA-MM-DD)"
          [(valor)]="hasta"
          [error]="periodo().hasta"
        />
      </div>
    </app-lista-inv>
    <ng-template #celdaAcciones let-d>
      <button
        tamano="compacto"
        uiBoton
        type="button"
        [attr.aria-label]="'Ver ' + d.folio"
        (click)="ver(d)"
      >
        Ver
      </button>
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Devoluciones {
  private readonly api = inject(DevolucionesServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly celdaAcciones =
    viewChild<TemplateRef<{ $implicit: ElementoDeDevolucion }>>('celdaAcciones');

  protected readonly folio = signal('');
  protected readonly desde = signal('');
  protected readonly hasta = signal('');
  protected readonly puedeVer = computed(() =>
    cualquiera(PERMISOS_VEN.devolver, PERMISOS_VEN.consultarVentas)(this.sesion.permisos()),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  private readonly zona = signal<string | undefined>(undefined);
  /**
   * Fechas reales, en orden y sin pasar del hoy de la sucursal (IT-565; pedido de Will, 2026-12); sin zona no se limita y
   * filtra el servidor. El error va junto al campo y con error no se consulta.
   */
  protected readonly periodo = computed(() =>
    validarPeriodo(this.desde(), this.hasta(), hoyEnZona(this.zona())),
  );
  protected readonly fechasValidas = computed(() => this.periodo().valido);
  protected readonly revision = computed(() => `${this.folio()}|${this.desde()}|${this.hasta()}`);

  constructor() {
    void this.sesion.contextoDeSesion().then((c) => this.zona.set(c?.sucursal.zonaHoraria));
  }

  protected readonly columnas = computed(() => [
    { clave: 'folio', encabezado: 'Folio', valor: (d: ElementoDeDevolucion) => d.folio },
    {
      clave: 'documento',
      encabezado: 'Documento',
      valor: (d: ElementoDeDevolucion) => d.documentoFolio ?? '',
    },
    {
      clave: 'importe',
      encabezado: 'Importe',
      tipo: 'cifra' as const,
      valor: (d: ElementoDeDevolucion) => formatearImporte(d.importeDevolucion),
    },
    {
      clave: 'resolucion',
      encabezado: 'Resolución',
      valor: (d: ElementoDeDevolucion) => RESOLUCIONES_DE_DEVOLUCION[d.resolucion] ?? d.resolucion,
    },
    { clave: 'estado', encabezado: 'Estado', valor: () => 'Registrada' },
    {
      clave: 'fecha',
      encabezado: 'Fecha',
      valor: (d: ElementoDeDevolucion) => mostrarFecha(d.creadoEn),
    },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaAcciones() },
  ]);
  protected readonly claveFila = (d: ElementoDeDevolucion) => d.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarDevoluciones({
      ...p,
      ...(this.folio().trim() ? { folio: this.folio().trim() } : {}),
      ...(this.desde().trim() ? { desde: this.desde().trim() } : {}),
      ...(this.hasta().trim() ? { hasta: this.hasta().trim() } : {}),
    });

  protected ver(d: ElementoDeDevolucion): void {
    const datos: DatosDeLaDevolucion = { id: d.id };
    this.superposicion.abrirPanel(DevolucionDetalle, {
      titulo: `Devolución ${d.folio}`,
      datos,
      ancho: 'amplio',
    });
  }
}
