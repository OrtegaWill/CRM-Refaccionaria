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
import { AVISO_SIN_PESTANA_AL_COMPROBAR } from '@nucleo/comun/operacion-con-diario';
import {
  DevolucionesServicio,
  VentasServicio,
  dineroDeOtraPestana,
  dineroSinResolver,
} from '@nucleo/ventas';
import type { DocumentoDetalle as Detalle, ElementoDeDocumento } from '@nucleo/ventas';
import type { ErrorDeApi } from '@nucleo/ventas';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  Esqueleto,
  RefSuperposicion,
  Insignia,
  SuperposicionServicio,
} from '@ui';
import { Segmentado } from '@ui/pesados';
import { EstadoFiscal } from '../fiscal/estado-fiscal';
import { ListaInv } from '../inventarios/lista-inv';
import { esFecha } from '../inventarios/comun-inv';
import { mostrarFecha } from '../ter-cat/comun';
import { CancelacionPanel } from './cancelacion-panel';
import { abrirComprobante } from './comprobante';
import { DevolucionPanel, TEXTO_OTRA_PESTANA } from './devolucion-panel';
import { OperacionDeDinero, consultaDeOperacion, sondaDeOperacion } from './operacion-de-dinero';
import { guardarCierreDelPanel } from '../inventarios/captura-sesion';
import { PERMISOS_VEN, cualquiera } from './permisos';
import { ReembolsosPorVer } from './reembolsos-por-ver';
import { IndicadoresVentas } from './indicadores-ventas';
import { CampoFecha } from '../administracion/compartido/campo-fecha';
import { ATAJOS, periodoDe } from '@nucleo/reportes';
import type { AtajoDePeriodo } from '@nucleo/reportes';
import { hoyEnZona } from '@nucleo/comun/hoy-en-zona';

type FiltroDeEstado = '' | 'confirmado' | 'cancelado';
const ESTADOS: readonly { valor: FiltroDeEstado; etiqueta: string }[] = [
  { valor: '', etiqueta: 'Todos' },
  { valor: 'confirmado', etiqueta: 'Confirmados' },
  { valor: 'cancelado', etiqueta: 'Cancelados' },
];

/** El detalle de un documento: la copia de lo vendido (BR-VEN-007). El costo y el margen salen solo si el servidor los manda. */
@Component({
  selector: 'app-documento-detalle',
  providers: [ReembolsosPorVer],
  imports: [Esqueleto, Aviso, Boton, CancelacionPanel, DevolucionPanel, EstadoFiscal, Insignia],
  template: `
    <div class="formulario">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-detalle>
          {{ e.mensaje }}
          <button uiBoton type="button" data-reintentar-detalle (click)="cargar()">
            Reintentar
          </button>
        </ui-aviso>
      } @else if (!doc()) {
        <ui-esqueleto tipo="lineas" [cantidad]="6" texto="Cargando el documento" />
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
          @if (d.unidad; as u) {
            <dt>Unidad</dt>
            <dd data-unidad-documento>
              {{ u.descripcion ? u.identificador + ' · ' + u.descripcion : u.identificador }}
            </dd>
          }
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
                  @if (l.origenPrecio === 'sucursal') {
                    <span data-origen-precio>Precio de sucursal</span>
                  }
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
          @case ('reembolso') {
            <div data-vista-reembolso>
              @if (comprobando()) {
                <p class="texto" role="status">Comprobando la operación anterior…</p>
              }
              @if (op.sinPestana()) {
                <ui-aviso tono="peligro" data-sin-pestana>{{ avisoSinPestana }}</ui-aviso>
              }
              @if (op.fase() === 'otra-pestana') {
                <ui-aviso tono="advertencia" data-otra-pestana>
                  {{ textoOtraPestana }}
                  <button uiBoton type="button" data-comprobar-pestana (click)="comprobarPestana()">
                    Comprobar de nuevo
                  </button>
                </ui-aviso>
              }
              @for (r of op.recuperadas(); track r.operacionId) {
                <ui-aviso tono="informacion" data-recuperada>
                  {{
                    r.existe === 'si'
                      ? 'La operación anterior sí quedó registrada: no se devolvió dinero otra vez.'
                      : r.existe === 'no'
                        ? 'Un intento anterior no llegó a registrarse.'
                        : 'No se pudo comprobar la operación anterior: solo se puede consultar.'
                  }}
                  @if (r.existe === 'desconocido') {
                    <button uiBoton type="button" data-consultar-anterior (click)="consultar()">
                      Consultar si ya se registró
                    </button>
                  }
                  @if (r.existe === 'si' && r.pagoIds.length > 0) {
                    <button
                      uiBoton
                      type="button"
                      data-imprimir-recuperado
                      (click)="imprimirReembolso(d, r.operacionId, r.pagoIds)"
                    >
                      Imprimir comprobante de reembolso
                    </button>
                  }
                </ui-aviso>
              }
              <div class="acciones">
                <button uiBoton type="button" data-volver (click)="modo.set('ver')">Volver</button>
              </div>
            </div>
          }
          @default {
            <div class="acciones">
              @if (hayReembolsoPorRecuperar() && cerrada(d)) {
                <button uiBoton type="button" data-ver-reembolso (click)="verReembolso(d)">
                  Ver el reembolso anterior
                </button>
              } @else if (hayComprobantePorVer(d)) {
                <button
                  uiBoton
                  type="button"
                  data-ver-comprobante-reembolso
                  (click)="verComprobanteDeReembolso(d)"
                >
                  Ver comprobante de reembolso
                </button>
              }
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
  styleUrls: ['../ter-cat/estilos.css', './estilos.css', './panel-diseno.css'],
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
  protected readonly modo = signal<'ver' | 'devolver' | 'cancelar' | 'reembolso'>('ver');
  private readonly anticiposEncendidos = inject(ENTORNO).banderas?.anticipos === true;
  private readonly devoluciones = inject(DevolucionesServicio);
  private readonly porVer = inject(ReembolsosPorVer);
  /** Solo recupera y consulta (IT-111): desde aquí nunca se envía nada. Vive con el detalle: «Volver» no pierde lo recuperado. */
  protected readonly op = new OperacionDeDinero<
    Awaited<ReturnType<DevolucionesServicio['cancelar']>>
  >(
    () => this.sesion.usuario(),
    consultaDeOperacion(inject(VentasServicio), inject(DevolucionesServicio), this.porVer),
    sondaDeOperacion(inject(DevolucionesServicio)),
  );
  protected readonly hayReembolsoPorRecuperar = signal(false);
  protected readonly comprobando = signal(false);
  protected readonly avisoSinPestana = AVISO_SIN_PESTANA_AL_COMPROBAR;
  protected readonly textoOtraPestana = TEXTO_OTRA_PESTANA;
  private recuperado = false;
  /** La primera impresión no es copia; toda otra es reimpresión y queda en bitácora. */
  private readonly reembolsosImpresos = new Set<string>();
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly cantidad = formatearCantidad;
  protected readonly fecha = mostrarFecha;
  protected readonly puedeImprimir = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_VEN.cobrar),
  );

  private readonly ref = inject(RefSuperposicion);
  private readonly panelDeDevolucion = viewChild(DevolucionPanel);
  private readonly panelDeCancelacion = viewChild(CancelacionPanel);

  constructor() {
    guardarCierreDelPanel(this.ref, () => this.correccion()?.conCaptura() === true);
    // Mientras una devolución o cancelación está saliendo no se cierra: su respuesta debe llegar aquí.
    const guardia = this.ref.guardia;
    this.ref.guardia = () => !this.correccion()?.ocupado() && (guardia ? guardia() : true);
    void this.cargar();
  }

  private correccion(): DevolucionPanel | CancelacionPanel | undefined {
    return this.panelDeDevolucion() ?? this.panelDeCancelacion();
  }

  /** Cancelada o devuelta por completo: ya no abre los paneles que cancelan o devuelven. */
  protected cerrada(d: Detalle): boolean {
    return d.estado === 'cancelado' || d.devuelto?.total === true;
  }

  protected async verReembolso(d: Detalle): Promise<void> {
    this.modo.set('reembolso');
    if (this.recuperado) return;
    this.recuperado = true;
    this.comprobando.set(true);
    await this.op.recuperar(d.id);
    this.comprobando.set(false);
  }

  protected async consultar(): Promise<void> {
    await this.op.consultarRecuperadas();
  }

  protected async comprobarPestana(): Promise<void> {
    await this.op.consultar();
  }

  protected imprimirReembolso(d: Detalle, operacion: string, pagoIds: readonly string[]): void {
    const copia = this.reembolsosImpresos.has(operacion);
    this.reembolsosImpresos.add(operacion);
    this.porVer.marcarAbierto(d.id);
    abrirComprobante(this.superposicion, d.id, copia, 'reembolsoVenta', pagoIds);
  }

  /** Ya consultado y quizá cerrado sin imprimir (IT-123, C7). */
  protected hayComprobantePorVer(d: Detalle): boolean {
    return this.anticiposEncendidos && this.puedeImprimir() && this.porVer.de(d.id) !== undefined;
  }

  /** Solo lee el comprobante. */
  protected verComprobanteDeReembolso(d: Detalle): void {
    const visto = this.porVer.de(d.id);
    const copia = visto?.abierto !== false;
    this.porVer.marcarAbierto(d.id);
    abrirComprobante(this.superposicion, d.id, copia, 'reembolsoVenta', visto?.pagoIds);
  }

  /** El diario de dinero tiene un reembolso de este documento, de esta persona, sin resolver. */
  private anotarPendiente(documentoId: string): void {
    const usuario = this.sesion.usuario();
    if (!this.anticiposEncendidos || usuario === null) return;
    const entradas = [
      ...dineroSinResolver(usuario, documentoId),
      ...dineroDeOtraPestana(usuario, documentoId),
    ];
    if (entradas.some((e) => e.pagoIds.length > 0)) this.hayReembolsoPorRecuperar.set(true);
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
    this.error.set(null);
    const r = await this.api.obtenerDocumento(this.datos.id);
    if (r.ok) {
      this.anotarPendiente(r.valor.id);
      this.doc.set(r.valor);
    } else this.error.set(r.error);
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
  imports: [Boton, Campo, CampoFecha, IndicadoresVentas, Insignia, ListaInv, Segmentado],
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
      [mensajeSinFiltro]="mensajeFechas()"
      tituloVacio="No hay documentos con esos filtros"
      descripcionVacio="Cambia los filtros o espera a que se confirme una venta."
      elementos="documentos"
      (activar)="ver($event)"
    >
      <app-indicadores-ventas indicadores />
      <div filtros class="herramientas">
        <ui-campo etiqueta="Folio" [(valor)]="folio" />
        <ui-segmentado
          etiqueta="Estado"
          [opciones]="estados"
          [valor]="estado()"
          (valorChange)="cambiarEstado($event)"
        />
        <app-campo-fecha etiqueta="Desde (AAAA-MM-DD)" [(valor)]="desde" [error]="errorDesde()" />
        <app-campo-fecha etiqueta="Hasta (AAAA-MM-DD)" [(valor)]="hasta" [error]="errorHasta()" />
        <div class="periodos" role="group" aria-label="Periodo" data-periodos>
          @for (a of atajos; track a.valor) {
            <button
              uiBoton
              type="button"
              tamano="compacto"
              [attr.data-periodo]="a.valor"
              [attr.aria-pressed]="periodo() === a.valor"
              (click)="elegirPeriodo(a.valor)"
            >
              {{ a.etiqueta }}
            </button>
          }
        </div>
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
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './lista-diseno.css',
  ],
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
  /**
   * Fechas (pedido de Will, 2026-12): cada una vacía o una fecha real `AAAA-MM-DD`, y «Desde» no después de «Hasta».
   * Con un error no se consulta y el aviso dice cómo corregirlo, junto al campo.
   */
  protected readonly errorDesde = computed(() =>
    malEscrita(this.desde())
      ? 'Escribe una fecha real como AAAA-MM-DD, por ejemplo 2026-12-18, o elígela en el calendario.'
      : null,
  );
  protected readonly errorHasta = computed(() => {
    const d = this.desde().trim();
    const h = this.hasta().trim();
    if (malEscrita(h))
      return 'Escribe una fecha real como AAAA-MM-DD, por ejemplo 2026-12-19, o elígela en el calendario.';
    if (h && d && esFecha(d) && h < d)
      return '«Hasta» no puede ser antes de «Desde». Corrige una de las dos.';
    return null;
  });
  protected readonly fechasValidas = computed(
    () =>
      (!this.desde().trim() || esFecha(this.desde())) &&
      (!this.hasta().trim() || esFecha(this.hasta())) &&
      !this.errorHasta(),
  );
  protected readonly mensajeFechas = computed(() =>
    this.errorHasta()?.startsWith('«Hasta»')
      ? '«Hasta» no puede ser antes de «Desde».'
      : 'Escribe las fechas como AAAA-MM-DD.',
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
    // Diseño 2026-12: «Confirmado» y «Pendiente de cobro» caben completos, también en celular.
    { clave: 'estado', encabezado: 'Estado', peso: 2, minimo: 5, plantilla: this.celdaEstado() },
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

  /** Diseño 2026-12: atajos de periodo como en el prototipo; llenan «Desde» y «Hasta», que se siguen pudiendo escribir. */
  protected readonly atajos = ATAJOS.filter((a) => a.valor !== 'mesAnterior');
  protected readonly periodo = computed<AtajoDePeriodo | null>(() => {
    const hoy = this.hoy();
    if (!hoy) return null;
    return (
      this.atajos.find((a) => {
        const p = periodoDe(a.valor, hoy);
        return p.desde === this.desde().trim() && p.hasta === this.hasta().trim();
      })?.valor ?? null
    );
  });
  private readonly hoy = signal<string | null>(null);

  constructor() {
    void this.sesion
      .contextoDeSesion()
      .then((c) => this.hoy.set(hoyEnZona(c?.sucursal.zonaHoraria)));
  }

  protected elegirPeriodo(a: AtajoDePeriodo): void {
    const hoy = this.hoy();
    if (!hoy) return;
    if (this.periodo() === a) {
      this.desde.set('');
      this.hasta.set('');
      return;
    }
    const p = periodoDe(a, hoy);
    this.desde.set(p.desde);
    this.hasta.set(p.hasta);
  }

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

/** Mientras se escribe no se marca error: solo con 10 caracteres o más, o con algo que no sea número o guion. */
function malEscrita(texto: string): boolean {
  const t = texto.trim();
  return !!t && (t.length >= 10 || /[^\d-]/.test(t)) && !esFecha(t);
}
