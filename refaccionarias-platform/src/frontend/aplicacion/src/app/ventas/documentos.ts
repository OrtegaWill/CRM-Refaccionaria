import { ENTORNO } from '@nucleo/configuracion/entorno';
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
import { formatearCantidad } from '@nucleo/comun/decimal';
import { formatearImporte } from '@nucleo/comun/importe';
import { VentasServicio } from '@nucleo/ventas';
import type { DocumentoDetalle as Detalle, ElementoDeDocumento } from '@nucleo/ventas';
import type { ErrorDeApi } from '@nucleo/ventas';
import { Aviso, Boton, Campo, DATOS_SUPERPOSICION, Insignia, SuperposicionServicio } from '@ui';
import { Segmentado } from '@ui/pesados';
import { EstadoFiscal } from '../fiscal/estado-fiscal';
import { ListaInv } from '../inventarios/lista-inv';
import { esFecha } from '../inventarios/comun-inv';
import { mostrarFecha } from '../ter-cat/comun';
import { CancelacionPanel } from './cancelacion-panel';
import { abrirComprobante } from './comprobante';
import { DevolucionPanel } from './devolucion-panel';
import { PERMISOS_VEN, cualquiera } from './permisos';

type FiltroDeEstado = '' | 'confirmado' | 'cancelado';
const ESTADOS: readonly { valor: FiltroDeEstado; etiqueta: string }[] = [
  { valor: '', etiqueta: 'Todos' },
  { valor: 'confirmado', etiqueta: 'Confirmados' },
  { valor: 'cancelado', etiqueta: 'Cancelados' },
];

/** El detalle de un documento: la copia de lo vendido (BR-VEN-007). El costo y el margen salen solo si el servidor los manda. */
@Component({
  selector: 'app-documento-detalle',
  imports: [Aviso, Boton, CancelacionPanel, DevolucionPanel, EstadoFiscal, Insignia],
  template: `
    <div class="formulario">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-detalle>{{ e.mensaje }}</ui-aviso>
      }
      @if (doc(); as d) {
        <p class="fila-acciones">
          <ui-insignia
            [tono]="d.estado === 'confirmado' ? 'correcto' : 'neutra'"
            [texto]="d.estado === 'confirmado' ? 'Confirmado' : 'Cancelado'"
          />
          @if (d.saldoPorPagar > 0) {
            <ui-insignia
              tono="advertencia"
              [texto]="'Falta cobrar ' + importe(d, d.saldoPorPagar)"
            />
          }
        </p>
        <dl class="resumen">
          <dt>Folio</dt>
          <dd data-folio>{{ d.folio }}</dd>
          <dt>Cliente</dt>
          <dd>{{ d.cliente.nombre }}</dd>
          <dt>Vendedor</dt>
          <dd>{{ d.vendedor.nombre }}</dd>
          <dt>Fecha</dt>
          <dd>{{ fecha(d.creadoEn) }}</dd>
        </dl>
        <table class="tabla-simple" data-lineas-detalle>
          <caption class="texto">
            Líneas del documento
          </caption>
          <thead>
            <tr>
              <th scope="col">Producto</th>
              <th scope="col" class="cifra">Cantidad</th>
              <th scope="col" class="cifra">Descuento</th>
              <th scope="col" class="cifra">Importe</th>
              @if (conCosto(d)) {
                <th scope="col" class="cifra">Costo</th>
              }
            </tr>
          </thead>
          <tbody>
            @for (l of d.lineas; track l.id) {
              <tr>
                <td>
                  <code>{{ l.codigo }}</code> {{ l.descripcion }}
                </td>
                <td class="cifra">{{ cantidad(l.cantidad) }} {{ l.unidad.clave }}</td>
                <td class="cifra">
                  {{
                    l.descuento.tipo === 'ninguno' ? '' : cantidad(l.descuento.porcentaje) + ' %'
                  }}
                </td>
                <td class="cifra">{{ importe(d, l.importe) }}</td>
                @if (conCosto(d)) {
                  <td class="cifra">
                    {{ l.costoUnitario === undefined ? '' : importe(d, l.costoUnitario) }}
                  </td>
                }
              </tr>
            }
          </tbody>
        </table>
        <dl class="resumen">
          <dt>Subtotal</dt>
          <dd>{{ importe(d, d.subtotal) }}</dd>
          <dt>Impuestos</dt>
          <dd>{{ importe(d, d.impuestos) }}</dd>
          <dt>Total</dt>
          <dd data-total-documento>{{ importe(d, d.total) }}</dd>
        </dl>
        <app-estado-fiscal [documentoId]="d.id" [facturable]="facturable(d)" />
        @switch (modo()) {
          @case ('devolver') {
            <app-devolucion-panel [doc]="d" (recargar)="cargar()" (terminar)="volver()" />
          }
          @case ('cancelar') {
            <app-cancelacion-panel [doc]="d" (recargar)="cargar()" (terminar)="volver()" />
          }
          @default {
            <div class="acciones">
              @if (puedeImprimir()) {
                <button uiBoton type="button" data-reimprimir (click)="reimprimir(d)">
                  Reimprimir comprobante
                </button>
              }
              @if (puedeDevolver(d)) {
                <button uiBoton type="button" data-devolver (click)="modo.set('devolver')">
                  Devolver
                </button>
              }
              @if (puedeCancelar(d)) {
                <button
                  uiBoton
                  type="button"
                  variante="destructivo"
                  data-cancelar
                  (click)="modo.set('cancelar')"
                >
                  Cancelar la venta
                </button>
              }
            </div>
          }
        }
      }
    </div>
  `,
  styleUrls: ['../ter-cat/estilos.css', './estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DocumentoDetalle {
  private readonly datos = inject(DATOS_SUPERPOSICION) as { id: string };
  /** Sin la bandera `devoluciones` no hay botón de devolver ni de cancelar (IT-049). */
  private readonly devolucionesEncendidas = inject(ENTORNO).banderas?.devoluciones === true;
  private readonly api = inject(VentasServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  protected readonly doc = signal<Detalle | null>(null);
  protected readonly modo = signal<'ver' | 'devolver' | 'cancelar'>('ver');
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly cantidad = formatearCantidad;
  protected readonly fecha = mostrarFecha;
  protected readonly puedeImprimir = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_VEN.cobrar),
  );

  constructor() {
    void this.cargar();
  }

  protected volver(): void {
    this.modo.set('ver');
    void this.cargar();
  }

  /** Confirmada, sin devolver por completo y cobrada (o a crédito, que el servidor decide): lo demás no se factura. */
  protected facturable(d: Detalle): boolean {
    return (
      d.estado === 'confirmado' &&
      d.devuelto?.total !== true &&
      (d.aCredito || d.saldoPorPagar === 0)
    );
  }

  /** Solo un documento confirmado con algo por devolver; el servidor sigue siendo la autoridad. */
  protected puedeDevolver(d: Detalle): boolean {
    return (
      d.estado === 'confirmado' &&
      d.devuelto?.total !== true &&
      this.devolucionesEncendidas &&
      tienePermiso(this.sesion.permisos(), PERMISOS_VEN.devolver)
    );
  }

  /** Una venta con devoluciones no se cancela: lo que falta se devuelve (BR-VEN-009). */
  protected puedeCancelar(d: Detalle): boolean {
    return (
      d.estado === 'confirmado' &&
      (d.devuelto?.importe ?? 0) === 0 &&
      this.devolucionesEncendidas &&
      tienePermiso(this.sesion.permisos(), PERMISOS_VEN.cancelar)
    );
  }

  protected async cargar(): Promise<void> {
    const r = await this.api.obtenerDocumento(this.datos.id);
    if (r.ok) this.doc.set(r.valor);
    else this.error.set(r.error);
  }

  protected importe(d: Detalle, n: number): string {
    return formatearImporte(n, d.moneda);
  }

  /** Sin `cat.costo.consultar` el servidor omite el costo: la columna no existe. */
  protected conCosto(d: Detalle): boolean {
    return d.lineas.some((l) => l.costoUnitario !== undefined);
  }

  /** Toda impresión desde un documento ya hecho es una reimpresión: copia, y queda en bitácora. */
  protected reimprimir(d: Detalle): void {
    abrirComprobante(this.superposicion, d.id, true);
  }
}

/** Documentos de venta (IT-033; SPEC-VEN-001 §6.1, «Consultar»): solo se consultan; un documento confirmado no se edita ni se borra. */
@Component({
  selector: 'app-documentos',
  imports: [Boton, Campo, Insignia, ListaInv, Segmentado],
  template: `
    <app-lista-inv
      titulo="Documentos de venta"
      etiquetaTabla="Documentos de venta"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para consultar las ventas"
      [revision]="revision()"
      [habilitada]="fechasValidas()"
      mensajeSinFiltro="Escribe las fechas como AAAA-MM-DD."
      tituloVacio="No hay documentos con esos filtros"
      descripcionVacio="Cambia los filtros o espera a que se confirme una venta."
      elementos="documentos"
      (activar)="ver($event)"
    >
      <div filtros class="herramientas">
        <ui-campo etiqueta="Folio" [(valor)]="folio" />
        <ui-segmentado
          etiqueta="Estado"
          [opciones]="estados"
          [valor]="estado()"
          (valorChange)="cambiarEstado($event)"
        />
        <ui-campo etiqueta="Desde (AAAA-MM-DD)" [(valor)]="desde" />
        <ui-campo etiqueta="Hasta (AAAA-MM-DD)" [(valor)]="hasta" />
        <label class="casilla-fila">
          <input
            class="casilla"
            type="checkbox"
            data-pendientes
            [checked]="pendientes()"
            (change)="pendientes.set($any($event.target).checked)"
          />
          Solo pendientes de cobro
        </label>
      </div>
    </app-lista-inv>
    <ng-template #celdaEstado let-d>
      <ui-insignia
        [tono]="d.estado === 'confirmado' ? 'correcto' : 'neutra'"
        [texto]="d.estado === 'confirmado' ? 'Confirmado' : 'Cancelado'"
      />
      @if (d.saldoPorPagar > 0) {
        <ui-insignia tono="advertencia" texto="Pendiente de cobro" />
      }
    </ng-template>
    <ng-template #celdaAcciones let-d>
      <button
        uiBoton
        type="button"
        variante="fantasma"
        [attr.aria-label]="'Ver documento ' + d.folio"
        (click)="ver(d)"
      >
        Ver
      </button>
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Documentos {
  private readonly api = inject(VentasServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);

  protected readonly puedeVer = computed(() =>
    cualquiera(PERMISOS_VEN.vender, PERMISOS_VEN.consultarVentas)(this.sesion.permisos()),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly estados = ESTADOS;
  protected readonly estado = signal<FiltroDeEstado>('');
  protected readonly folio = signal('');
  protected readonly desde = signal('');
  protected readonly hasta = signal('');
  protected readonly pendientes = signal(false);
  protected readonly fechasValidas = computed(
    () =>
      (!this.desde().trim() || esFecha(this.desde())) &&
      (!this.hasta().trim() || esFecha(this.hasta())),
  );
  protected readonly revision = computed(
    () => `${this.estado()}|${this.folio()}|${this.desde()}|${this.hasta()}|${this.pendientes()}`,
  );
  private readonly celdaEstado =
    viewChild<TemplateRef<{ $implicit: ElementoDeDocumento }>>('celdaEstado');
  private readonly celdaAcciones =
    viewChild<TemplateRef<{ $implicit: ElementoDeDocumento }>>('celdaAcciones');

  protected readonly columnas = computed(() => [
    { clave: 'folio', encabezado: 'Folio', valor: (d: ElementoDeDocumento) => d.folio },
    {
      clave: 'cliente',
      encabezado: 'Cliente',
      peso: 2,
      valor: (d: ElementoDeDocumento) => d.cliente.nombre,
    },
    {
      clave: 'vendedor',
      encabezado: 'Vendedor',
      valor: (d: ElementoDeDocumento) => d.vendedor.nombre,
    },
    {
      clave: 'total',
      encabezado: 'Total',
      tipo: 'cifra' as const,
      valor: (d: ElementoDeDocumento) => formatearImporte(d.total),
    },
    {
      clave: 'saldo',
      encabezado: 'Por cobrar',
      tipo: 'cifra' as const,
      valor: (d: ElementoDeDocumento) => formatearImporte(d.saldoPorPagar),
    },
    { clave: 'estado', encabezado: 'Estado', plantilla: this.celdaEstado() },
    {
      clave: 'fecha',
      encabezado: 'Fecha',
      valor: (d: ElementoDeDocumento) => mostrarFecha(d.creadoEn),
    },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaAcciones() },
  ]);
  protected readonly claveFila = (d: ElementoDeDocumento) => d.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarDocumentos({
      ...p,
      ...(this.folio().trim() ? { folio: this.folio().trim() } : {}),
      estado: this.estado() || null,
      ...(this.desde().trim() ? { desde: this.desde().trim() } : {}),
      ...(this.hasta().trim() ? { hasta: this.hasta().trim() } : {}),
      ...(this.pendientes() ? { pendienteDeCobro: true } : {}),
    });

  protected cambiarEstado(v: FiltroDeEstado | null): void {
    if (v !== null) this.estado.set(v);
  }

  protected ver(d: ElementoDeDocumento): void {
    this.superposicion.abrirPanel(DocumentoDetalle, {
      titulo: `Documento ${d.folio}`,
      datos: { id: d.id },
      ancho: 'amplio',
    });
  }
}
