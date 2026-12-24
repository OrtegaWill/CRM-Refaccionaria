import {
  ChangeDetectionStrategy,
  Component,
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
  Comprobante,
  ResultadoApi,
  EmisionDeGlobal,
  ErrorDeApi,
  PeticionDeGlobal,
  Preparacion,
  PropuestaDeGlobal,
} from '@nucleo/fiscal';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import { Aviso, Boton, EstadoVacio, Insignia, SuperposicionServicio } from '@ui';
import { CampoFecha } from '../administracion/compartido/campo-fecha';
import { esFecha } from '../inventarios/comun-inv';
import { ListaInv } from '../inventarios/lista-inv';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { ESTADOS_DE_COMPROBANTE } from './comprobante-comun';
import { abrirComprobanteFiscal } from './comprobante-panel';
import { errorDeFecha, esAvisoDeGlobal, motivoEnPalabras, tonoDeAviso } from './global-comun';
import { PERMISOS_FIS } from './permisos';

/**
 * Factura global (IT-118; SPEC-FIS-001 §6.1 puntos 6, 12 y 17): preparación con faltantes y avisos, propuesta del periodo
 * con sus excluidas, emisión e historial (IT-120, `GET /globales`). El total y el conteo que se confirman son los de la propuesta, sin recalcular. Si la
 * respuesta se pierde, el envío queda congelado y solo se repite igual, con la misma clave y el mismo `globalId`.
 */
@Component({
  selector: 'app-factura-global',
  imports: [Aviso, Boton, CampoFecha, EstadoVacio, Insignia, ListaInv, RouterLink],
  template: `
    <section class="pagina" aria-labelledby="titulo-global">
      <header class="encabezado">
        <h2 id="titulo-global">Factura global</h2>
        @if (puedeConsultar()) {
          <a class="enlace-accion" routerLink="/administracion/cola-fiscal">Cola y pendientes</a>
        }
      </header>
      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para emitir la factura global">
          <a accion uiBoton routerLink="/">Volver al inicio</a>
        </ui-estado-vacio>
      } @else if (puede()) {
        @if (errorDePreparacion(); as e) {
          <ui-aviso tono="peligro" data-error-preparacion>
            {{ e.mensaje }}
            <button uiBoton type="button" (click)="preparar()">Reintentar</button>
          </ui-aviso>
        }
        @if (preparacion(); as p) {
          @if (!p.lista) {
            <ui-aviso tono="advertencia" titulo="Falta preparación para facturar" data-faltantes>
              <ul>
                @for (f of p.faltantes; track f.codigo) {
                  <li>{{ f.mensaje }}</li>
                }
              </ul>
            </ui-aviso>
          }
          @for (a of p.avisos ?? []; track $index) {
            <ui-aviso [tono]="tono(a)" data-aviso>
              {{ a.mensaje }}
              @if (a.desde && a.hasta) {
                <button
                  uiBoton
                  type="button"
                  data-usar-periodo
                  [disabled]="congelado()"
                  (click)="usarPeriodo(a.desde, a.hasta)"
                >
                  Revisar del {{ a.desde }} al {{ a.hasta }}
                </button>
              }
            </ui-aviso>
          }
        }
        <form class="herramientas" (submit)="proponer($event)">
          <!-- Diseño 2026-12 (pedido de Will): fechas con calendario, escritas a mano o elegidas. -->
          <app-campo-fecha
            etiqueta="Desde (AAAA-MM-DD)"
            [(valor)]="desde"
            [error]="errorDesde()"
            [deshabilitado]="congelado()"
          />
          <app-campo-fecha
            etiqueta="Hasta (AAAA-MM-DD)"
            [(valor)]="hasta"
            [error]="errorHasta()"
            [deshabilitado]="congelado()"
          />
          <button uiBoton type="submit" data-proponer [disabled]="ocupado() || congelado()">
            Ver propuesta
          </button>
        </form>
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
        }
        @if (congelado()) {
          <ui-aviso tono="advertencia" titulo="No llegó la respuesta" data-sin-respuesta>
            La global pudo haberse emitido. Repite el mismo envío: no se emite dos veces.
            <button uiBoton type="button" data-repetir [disabled]="ocupado()" (click)="repetir()">
              Repetir el mismo envío
            </button>
          </ui-aviso>
        }
        @if (emision(); as r) {
          <ui-aviso tono="correcto" data-emitida>
            {{ r.yaExistia ? 'La global ya estaba emitida.' : 'La global quedó en cola.' }}
            Se timbrará sola; partes: {{ r.partes.length }}.
          </ui-aviso>
          <ul>
            @for (c of r.partes; track c.id) {
              <li data-parte>
                {{ c.serie }}{{ c.folio }} · {{ importe(c.total) }}
                <ui-insignia [tono]="estados[c.estado].tono" [texto]="estados[c.estado].texto" />
                @if (puedeConsultar()) {
                  <button
                    uiBoton
                    tamano="compacto"
                    type="button"
                    variante="fantasma"
                    (click)="ver(c.id)"
                  >
                    Ver {{ c.serie }}{{ c.folio }}
                  </button>
                }
              </li>
            }
          </ul>
        } @else if (propuesta(); as p) {
          <section aria-labelledby="titulo-propuesta" data-propuesta>
            <h3 id="titulo-propuesta">Propuesta del {{ p.desde }} al {{ p.hasta }}</h3>
            <!-- Diseño 2026-12: las cifras de la propuesta como indicadores del prototipo. -->
            <div class="indicadores" data-indicadores-global>
              <div class="indicador">
                <span class="titulo">Ventas que entran</span>
                <span class="cifra" data-documentos>{{ p.documentos }}</span>
                <span class="nota">Periodicidad: {{ p.periodicidad }}</span>
              </div>
              <div class="indicador">
                <span class="titulo">Total</span>
                <span class="cifra" data-total>{{ importe(p.total) }}</span>
                @if (p.formaPago) {
                  <span class="nota">Forma de pago: {{ p.formaPago }}</span>
                }
              </div>
              <div class="indicador">
                <span class="titulo">Comprobantes</span>
                <span class="cifra" data-partes>{{ p.partes }}</span>
                <span class="nota">Excluidas: {{ p.excluidos.length }}</span>
              </div>
            </div>
            @if (p.excluidos.length) {
              <h4>Ventas excluidas: {{ p.excluidos.length }}</h4>
              <ul>
                @for (x of p.excluidos; track x.documentoId) {
                  <li data-excluida>{{ x.folio }}: {{ motivo(x.motivo) }}</li>
                }
              </ul>
            }
            @if (!p.cerrado) {
              <ui-aviso tono="informacion" data-abierto>
                El periodo aún no termina: todavía no se puede emitir.
              </ui-aviso>
            } @else if (p.documentos === 0) {
              <ui-aviso tono="informacion" data-sin-documentos>No hay nada que facturar.</ui-aviso>
            }
            <button
              uiBoton
              type="button"
              variante="primario"
              data-emitir
              [disabled]="!sePuedeEmitir()"
              (click)="emitir()"
            >
              Emitir factura global
            </button>
          </section>
        }
        <app-lista-inv
          titulo="Globales emitidas"
          etiquetaTabla="Globales emitidas"
          [columnas]="columnas()"
          [claveFila]="claveFila"
          [consulta]="consulta"
          tituloVacio="Sin globales"
          descripcionVacio="Esta sucursal todavía no tiene facturas globales."
          elementos="comprobantes"
          (activar)="puedeConsultar() && ver($event.id)"
        />
      }
    </section>
    <ng-template #celdaEstado let-c>
      <ui-insignia [tono]="estados[comp(c).estado].tono" [texto]="estados[comp(c).estado].texto" />
      @if (comp(c).requiereAtencion) {
        <ui-insignia tono="peligro" texto="Requiere atención" />
      }
    </ng-template>
    <ng-template #celdaAcciones let-c>
      <button
        uiBoton
        tamano="compacto"
        type="button"
        variante="fantasma"
        [attr.aria-label]="'Ver global ' + comp(c).serie + comp(c).folio"
        (click)="ver(comp(c).id)"
      >
        Ver
      </button>
    </ng-template>
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
    '../ventas/indicadores-ventas.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FacturaGlobal {
  private readonly api = inject(FiscalServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  /** El cuerpo y la clave enviados sin respuesta definitiva: es lo único que se puede repetir. */
  private readonly envio = new EnvioCongelado<null, ResultadoApi<EmisionDeGlobal>>();

  private readonly historial = viewChild(ListaInv);
  private readonly celdaEstado = viewChild<TemplateRef<{ $implicit: Comprobante }>>('celdaEstado');
  private readonly celdaAcciones =
    viewChild<TemplateRef<{ $implicit: Comprobante }>>('celdaAcciones');

  protected readonly estados = ESTADOS_DE_COMPROBANTE;
  protected readonly desde = signal('');
  protected readonly hasta = signal('');
  /** Diseño 2026-12: el campo avisa en cuanto la fecha escrita no es AAAA-MM-DD. */
  protected readonly errorDesde = computed(() => errorDeFecha(this.desde()));
  protected readonly errorHasta = computed(() => errorDeFecha(this.hasta()));
  protected readonly preparacion = signal<Preparacion | null>(null);
  protected readonly errorDePreparacion = signal<ErrorDeApi | null>(null);
  protected readonly propuesta = signal<PropuestaDeGlobal | null>(null);
  protected readonly emision = signal<EmisionDeGlobal | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly congelado = this.envio.porConfirmar;

  protected readonly puede = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_FIS.global),
  );
  protected readonly puedeConsultar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_FIS.consultar),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puede());
  /** La propuesta es la del periodo que está escrito. */
  private readonly vigente = computed(() => {
    const p = this.propuesta();
    return !!p && p.desde === this.desde().trim() && p.hasta === this.hasta().trim();
  });
  protected readonly sePuedeEmitir = computed(() => {
    const p = this.propuesta();
    return (
      this.vigente() &&
      !!p?.cerrado &&
      p.documentos > 0 &&
      this.preparacion()?.lista === true &&
      !this.ocupado() &&
      !this.congelado()
    );
  });

  /** El detalle pide `fis.comprobante.consultar`: sin él no hay columna de acciones. */
  protected readonly columnas = computed(() => [
    { clave: 'folio', encabezado: 'Folio', valor: (c: Comprobante) => c.serie + c.folio },
    {
      clave: 'fecha',
      encabezado: 'Expedida',
      valor: (c: Comprobante) => c.fecha.replace('T', ' ').slice(0, 16),
    },
    {
      clave: 'ventas',
      encabezado: 'Ventas',
      tipo: 'cifra' as const,
      valor: (c: Comprobante) => String(c.documentos.length),
    },
    {
      clave: 'total',
      encabezado: 'Total',
      tipo: 'cifra' as const,
      valor: (c: Comprobante) => formatearImporte(c.total, 'MXN'),
    },
    { clave: 'estado', encabezado: 'Estado', peso: 2, plantilla: this.celdaEstado() },
    ...(this.puedeConsultar()
      ? [{ clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaAcciones() }]
      : []),
  ]);
  protected readonly claveFila = (c: Comprobante) => c.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarGlobales(p);

  constructor() {
    effect(() => {
      if (this.puede()) untracked(() => void this.preparar());
    });
  }

  protected readonly motivo = motivoEnPalabras;
  protected readonly tono = tonoDeAviso;

  protected comp(c: Comprobante): Comprobante {
    return c;
  }

  protected importe(v: number): string {
    return formatearImporte(v, 'MXN');
  }

  protected async preparar(): Promise<void> {
    this.errorDePreparacion.set(null);
    const r = await this.api.obtenerPreparacion();
    if (!r.ok) {
      this.errorDePreparacion.set(r.error);
      return;
    }
    this.preparacion.set(r.valor);
    // El periodo propuesto es el pendiente más antiguo que avisa el servidor.
    const a = r.valor.avisos?.find(esAvisoDeGlobal);
    if (a?.desde && a.hasta && !this.desde() && !this.hasta()) {
      await this.usarPeriodo(a.desde, a.hasta);
    }
  }

  protected async usarPeriodo(desde: string, hasta: string): Promise<void> {
    if (this.congelado()) return;
    this.desde.set(desde);
    this.hasta.set(hasta);
    await this.pedirPropuesta();
  }

  protected async proponer(evento: Event): Promise<void> {
    evento.preventDefault();
    await this.pedirPropuesta();
  }

  private async pedirPropuesta(): Promise<void> {
    if (this.ocupado() || this.congelado()) return;
    const desde = this.desde().trim();
    const hasta = this.hasta().trim();
    this.propuesta.set(null);
    this.emision.set(null);
    if (!esFecha(desde) || !esFecha(hasta)) {
      this.error.set({
        clase: 'regla',
        mensaje: 'Escribe las fechas como AAAA-MM-DD.',
        recargar: false,
      });
      return;
    }
    this.error.set(null);
    this.ocupado.set(true);
    const r = await this.api.propuestaDeGlobal(desde, hasta);
    this.ocupado.set(false);
    if (r.ok) this.propuesta.set(r.valor);
    else this.error.set(r.error);
  }

  protected async emitir(): Promise<void> {
    const p = this.propuesta();
    if (!p || !this.sePuedeEmitir()) return;
    const cuerpo: PeticionDeGlobal = {
      globalId: uuidV7(),
      desde: p.desde,
      hasta: p.hasta,
      totalEsperado: p.total,
      documentosEsperados: p.documentos,
    };
    await this.resolver(() => this.envio.enviar(null, (k) => this.api.emitirGlobal(cuerpo, k)));
  }

  protected async repetir(): Promise<void> {
    await this.resolver(() => this.envio.reintentar());
  }

  private async resolver(
    mandar: () => ReturnType<EnvioCongelado<null, ResultadoApi<EmisionDeGlobal>>['enviar']>,
  ): Promise<void> {
    if (this.ocupado()) return;
    this.error.set(null);
    this.ocupado.set(true);
    const envio = await mandar();
    this.ocupado.set(false);
    if (!envio) return;
    const r = envio.resultado;
    if (r.ok) {
      this.emision.set(r.valor);
      this.historial()?.recargar();
      void this.preparar();
      return;
    }
    this.error.set(r.error);
    if (envio.destino === 'por-confirmar') return;
    const nueva = r.error.cuerpo?.['propuesta'] as PropuestaDeGlobal | undefined;
    this.propuesta.set(nueva ?? null);
  }

  protected ver(id: string): void {
    abrirComprobanteFiscal(this.superposicion, id);
  }
}
