import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  TemplateRef,
  computed,
  effect,
  inject,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { SesionServicio, tienePermiso } from '@nucleo';
import { formatearImporte } from '@nucleo/comun/importe';
import { FiscalServicio } from '@nucleo/fiscal';
import type {
  AvisoFiscal,
  Emisor,
  EntradaDeCola,
  ErrorDeApi,
  ResultadoApi,
  VentaSinComprobante,
} from '@nucleo/fiscal';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import { Aviso, Boton, Insignia, SuperposicionServicio } from '@ui';
import { CampoFecha } from '../administracion/compartido/campo-fecha';
import { esFecha } from '../inventarios/comun-inv';
import { ListaInv } from '../inventarios/lista-inv';
import { mostrarFecha } from '../ter-cat/comun';
import { ESTADOS_DE_COMPROBANTE, INTERVALOS_FISCALES, repetir } from './comprobante-comun';
import { abrirComprobanteFiscal } from './comprobante-panel';
import { DatosDeFacturar, FacturarDialogo } from './facturar-dialogo';
import { errorDeFecha, motivoEnPalabras, tonoDeAviso } from './global-comun';
import { PERMISOS_FIS } from './permisos';

/**
 * Cola y pendientes (IT-118; SPEC-FIS-001 §6.1 puntos 6, 8 y 17): avisos, lo que espera en orden, desde cuándo y por qué,
 * «Reanudar» si la cola está detenida y las ventas sin comprobante. Cancelar y corregir no están aquí.
 */
@Component({
  selector: 'app-cola-fiscal',
  imports: [Aviso, Boton, CampoFecha, Insignia, ListaInv, RouterLink],
  template: `
    @for (a of avisos(); track $index) {
      <ui-aviso [tono]="tono(a)" data-aviso>{{ a.mensaje }}</ui-aviso>
    }
    @if (errorDeAvisos(); as e) {
      <ui-aviso tono="peligro" data-error-avisos>{{ e.mensaje }}</ui-aviso>
    }
    <app-lista-inv
      titulo="Cola de timbrado"
      etiquetaTabla="Cola de timbrado"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para consultar la cola"
      tituloVacio="Al día"
      descripcionVacio="No hay comprobantes en espera."
      elementos="comprobantes"
      (activar)="ver($event.comprobanteId)"
    >
      <div encabezado>
        @if (puedeGlobal()) {
          <a class="enlace-accion" routerLink="/administracion/factura-global">Factura global</a>
        }
        <button uiBoton type="button" data-actualizar (click)="actualizar()">Actualizar</button>
      </div>
      <div filtros>
        @if (detenida()) {
          <ui-aviso tono="peligro" titulo="La cola está detenida" data-detenida>
            {{ motivoDeDetencion() || 'Sin motivo registrado.' }} Corrige la causa y reanuda.
            @if (puedeReanudar()) {
              <button
                uiBoton
                type="button"
                data-reanudar
                [disabled]="ocupado()"
                (click)="reanudar()"
              >
                {{ congelado() ? 'Repetir el mismo envío' : 'Reanudar' }}
              </button>
            }
          </ui-aviso>
        }
        @if (errorAlReanudar(); as e) {
          <ui-aviso tono="peligro" data-error-reanudar>{{ e.mensaje }}</ui-aviso>
        }
      </div>
    </app-lista-inv>
    @if (puedeGlobal()) {
      <section class="pagina" aria-labelledby="titulo-sin-comprobante">
        <h3 id="titulo-sin-comprobante">Ventas sin comprobante</h3>
        <form class="herramientas" (submit)="buscar($event)">
          <!-- Diseño 2026-12 (pedido de Will): fechas con calendario, escritas a mano o elegidas. -->
          <app-campo-fecha etiqueta="Desde (AAAA-MM-DD)" [(valor)]="desde" [error]="errorDesde()" />
          <app-campo-fecha etiqueta="Hasta (AAAA-MM-DD)" [(valor)]="hasta" [error]="errorHasta()" />
          <button uiBoton type="submit" data-buscar [disabled]="buscando()">Buscar ventas</button>
        </form>
        @if (errorDeVentas(); as e) {
          <ui-aviso tono="peligro" data-error-ventas>{{ e.mensaje }}</ui-aviso>
        }
        @if (ventas(); as vs) {
          @if (vs.length) {
            <ul>
              @for (v of vs; track v.documentoId) {
                <li data-venta>
                  {{ v.folio }} · {{ v.fechaLocal }} · {{ importe(v.total) }} ·
                  {{ v.motivo ? motivo(v.motivo) : 'Entraría a la global.' }}
                  @if (puedeFacturar()) {
                    <button
                      uiBoton
                      tamano="compacto"
                      type="button"
                      variante="fantasma"
                      data-facturar-venta
                      [attr.aria-label]="'Facturar ' + v.folio"
                      (click)="facturar(v.documentoId)"
                    >
                      Facturar
                    </button>
                  }
                </li>
              }
            </ul>
          } @else {
            <ui-aviso tono="correcto" data-sin-ventas>No hay ventas sin comprobante.</ui-aviso>
          }
        }
      </section>
    }
    <ng-template #celdaEstado let-c>
      <ui-insignia [tono]="estados[comp(c)].tono" [texto]="estados[comp(c)].texto" />
      @if (c.requiereAtencion) {
        <ui-insignia tono="peligro" texto="Requiere atención" />
      }
    </ng-template>
    <ng-template #celdaAcciones let-c>
      <button
        uiBoton
        tamano="compacto"
        type="button"
        variante="fantasma"
        [attr.aria-label]="'Ver comprobante ' + c.serie + c.folio"
        (click)="ver(c.comprobanteId)"
      >
        Ver
      </button>
    </ng-template>
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ColaFiscal {
  private readonly api = inject(FiscalServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly lista = viewChild(ListaInv);
  private readonly celdaEstado =
    viewChild<TemplateRef<{ $implicit: EntradaDeCola }>>('celdaEstado');
  private readonly celdaAcciones =
    viewChild<TemplateRef<{ $implicit: EntradaDeCola }>>('celdaAcciones');
  /** Reanudar sin respuesta definitiva: se repite con la misma versión y la misma clave. */
  private readonly envio = new EnvioCongelado<null, ResultadoApi<Emisor>>();

  private buscado: [string, string] | null = null;

  protected readonly estados = ESTADOS_DE_COMPROBANTE;
  protected readonly motivo = motivoEnPalabras;
  protected readonly tono = tonoDeAviso;
  protected readonly avisos = signal<readonly AvisoFiscal[]>([]);
  protected readonly errorDeAvisos = signal<ErrorDeApi | null>(null);
  protected readonly detenida = signal(false);
  protected readonly motivoDeDetencion = signal<string | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly congelado = this.envio.porConfirmar;
  protected readonly errorAlReanudar = signal<ErrorDeApi | null>(null);
  protected readonly desde = signal('');
  protected readonly hasta = signal('');
  /** Diseño 2026-12: el campo avisa en cuanto la fecha escrita no es AAAA-MM-DD. */
  protected readonly errorDesde = computed(() => errorDeFecha(this.desde()));
  protected readonly errorHasta = computed(() => errorDeFecha(this.hasta()));
  protected readonly buscando = signal(false);
  protected readonly ventas = signal<readonly VentaSinComprobante[] | null>(null);
  protected readonly errorDeVentas = signal<ErrorDeApi | null>(null);

  private tiene(permiso: string): boolean {
    return tienePermiso(this.sesion.permisos(), permiso);
  }
  protected readonly puedeVer = computed(() => this.tiene(PERMISOS_FIS.consultar));
  protected readonly puedeGlobal = computed(() => this.tiene(PERMISOS_FIS.global));
  protected readonly puedeReanudar = computed(() => this.tiene(PERMISOS_FIS.emisor));
  protected readonly puedeFacturar = computed(() => this.tiene(PERMISOS_FIS.emitir));
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());

  protected readonly columnas = computed(() => [
    { clave: 'folio', encabezado: 'Folio', valor: (c: EntradaDeCola) => c.serie + c.folio },
    {
      clave: 'receptor',
      encabezado: 'Receptor',
      peso: 2,
      valor: (c: EntradaDeCola) => c.receptorNombre,
    },
    {
      clave: 'total',
      encabezado: 'Total',
      tipo: 'cifra' as const,
      valor: (c: EntradaDeCola) => formatearImporte(c.total, 'MXN'),
    },
    {
      clave: 'operacion',
      encabezado: 'Espera',
      valor: (c: EntradaDeCola) => (c.operacion === 'cancelar' ? 'Cancelar' : 'Timbrar'),
    },
    { clave: 'estado', encabezado: 'Estado', peso: 2, plantilla: this.celdaEstado() },
    { clave: 'desde', encabezado: 'Desde', valor: (c: EntradaDeCola) => mostrarFecha(c.creadoEn) },
    {
      clave: 'porque',
      encabezado: 'Por qué',
      peso: 2,
      valor: (c: EntradaDeCola) => porQueEspera(c),
    },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaAcciones() },
  ]);
  protected readonly claveFila = (c: EntradaDeCola) => `${c.comprobanteId}-${c.operacion}`;
  protected readonly consulta = async (p: { pagina: number; tamano: number }) => {
    const r = await this.api.consultarCola(p);
    if (r.ok) {
      this.detenida.set(r.valor.detenida);
      this.motivoDeDetencion.set(r.valor.motivo ?? null);
    }
    return r;
  };

  constructor() {
    effect(() => {
      if (this.puedeVer()) untracked(() => void this.cargarAvisos());
    });
    const detener = repetir(
      inject(INTERVALOS_FISCALES).lista,
      () => this.puedeVer(),
      async () => this.actualizar(),
    );
    inject(DestroyRef).onDestroy(detener);
  }

  protected comp(c: EntradaDeCola) {
    return c.estadoComprobante;
  }

  protected importe(v: number): string {
    return formatearImporte(v, 'MXN');
  }

  protected actualizar(): void {
    this.lista()?.recargar();
    void this.cargarAvisos();
  }

  private async cargarAvisos(): Promise<void> {
    const r = await this.api.obtenerPreparacion();
    this.errorDeAvisos.set(r.ok ? null : r.error);
    if (r.ok) this.avisos.set(r.valor.avisos ?? []);
  }

  protected async reanudar(): Promise<void> {
    if (this.ocupado()) return;
    this.ocupado.set(true);
    this.errorAlReanudar.set(null);
    let envio;
    if (this.congelado()) {
      envio = await this.envio.reintentar();
    } else {
      // La versión se lee en cada intento nuevo: una obsoleta nunca se vuelve a mandar.
      const e = await this.api.obtenerEmisor();
      if (!e.ok) {
        this.ocupado.set(false);
        this.errorAlReanudar.set(e.error);
        return;
      }
      const version = e.valor.version;
      envio = await this.envio.enviar(null, (k) => this.api.reanudarCola(version, k));
    }
    this.ocupado.set(false);
    if (!envio) return;
    if (!envio.resultado.ok) this.errorAlReanudar.set(envio.resultado.error);
    if (envio.destino !== 'por-confirmar') this.actualizar();
  }

  protected async buscar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.buscando()) return;
    const desde = this.desde().trim();
    const hasta = this.hasta().trim();
    this.ventas.set(null);
    if (!esFecha(desde) || !esFecha(hasta)) {
      this.errorDeVentas.set({
        clase: 'regla',
        mensaje: 'Escribe las fechas como AAAA-MM-DD.',
        recargar: false,
      });
      return;
    }
    await this.cargarVentas(desde, hasta);
  }

  /** El mismo diálogo del detalle de la venta; al cerrarlo se releen las ventas, la cola y los avisos. */
  protected facturar(documentoId: string): void {
    const ref = this.superposicion.abrirDialogo<void, DatosDeFacturar>(FacturarDialogo, {
      titulo: 'Facturar',
      datos: { documentoId },
      ancho: 'amplio',
    });
    ref.cerrado.subscribe(() => {
      this.actualizar();
      if (this.buscado) void this.cargarVentas(...this.buscado);
    });
  }

  private async cargarVentas(desde: string, hasta: string): Promise<void> {
    this.buscado = [desde, hasta];
    this.errorDeVentas.set(null);
    this.buscando.set(true);
    const r = await this.api.ventasSinComprobante(desde, hasta);
    this.buscando.set(false);
    if (r.ok) this.ventas.set(r.valor.datos);
    else this.errorDeVentas.set(r.error);
  }

  protected ver(id: string): void {
    abrirComprobanteFiscal(this.superposicion, id).cerrado.subscribe(() => this.actualizar());
  }
}

function porQueEspera(c: EntradaDeCola): string {
  if (c.requiereAtencion && c.atencionMotivo) return c.atencionMotivo;
  if (c.estado === 'porConfirmar') return 'Se envió y falta confirmar la respuesta.';
  if (c.estado === 'enviando') return 'Se está enviando.';
  if (c.ultimaFalla)
    return `Falló (${c.ultimaFalla}); intentos: ${c.intentos}. Siguiente: ${mostrarFecha(c.proximoEn)}.`;
  return 'En turno.';
}
