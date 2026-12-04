import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { SesionServicio, tienePermiso } from '@nucleo';
import { formatearImporte } from '@nucleo/comun/importe';
import { FiscalServicio } from '@nucleo/fiscal';
import type {
  EmisionDeGlobal,
  ErrorDeApi,
  PeticionDeGlobal,
  Preparacion,
  PropuestaDeGlobal,
} from '@nucleo/fiscal';
import { claveNueva } from '@nucleo/idempotencia/idempotencia';
import { Aviso, Boton, Campo, EstadoVacio, Insignia, SuperposicionServicio } from '@ui';
import { esFecha } from '../inventarios/comun-inv';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { ESTADOS_DE_COMPROBANTE } from './comprobante-comun';
import { abrirComprobanteFiscal } from './comprobante-panel';
import { esAvisoDeGlobal, motivoEnPalabras, tonoDeAviso } from './global-comun';
import { PERMISOS_FIS } from './permisos';

/**
 * Factura global (IT-118; SPEC-FIS-001 §6.1 puntos 6, 12 y 17): preparación con faltantes y avisos, propuesta del periodo
 * con sus excluidas y emisión. El total y el conteo que se confirman son los de la propuesta, sin recalcular. Si la
 * respuesta se pierde, el envío queda congelado y solo se repite igual, con la misma clave y el mismo `globalId`.
 */
@Component({
  selector: 'app-factura-global',
  imports: [Aviso, Boton, Campo, EstadoVacio, Insignia, RouterLink],
  template: `
    <section class="pagina" aria-labelledby="titulo-global">
      <header class="encabezado">
        <h2 id="titulo-global">Factura global</h2>
        <a routerLink="/administracion/cola-fiscal">Cola y pendientes</a>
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
          <ui-campo etiqueta="Desde (AAAA-MM-DD)" [(valor)]="desde" [deshabilitado]="congelado()" />
          <ui-campo etiqueta="Hasta (AAAA-MM-DD)" [(valor)]="hasta" [deshabilitado]="congelado()" />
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
            <button uiBoton type="button" data-repetir [disabled]="ocupado()" (click)="enviar()">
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
                  <button uiBoton type="button" variante="fantasma" (click)="ver(c.id)">
                    Ver {{ c.serie }}{{ c.folio }}
                  </button>
                }
              </li>
            }
          </ul>
        } @else if (propuesta(); as p) {
          <section aria-labelledby="titulo-propuesta" data-propuesta>
            <h3 id="titulo-propuesta">Propuesta del {{ p.desde }} al {{ p.hasta }}</h3>
            <dl>
              <dt>Periodicidad</dt>
              <dd>{{ p.periodicidad }}</dd>
              <dt>Ventas que entran</dt>
              <dd data-documentos>{{ p.documentos }}</dd>
              <dt>Total</dt>
              <dd data-total>{{ importe(p.total) }}</dd>
              <dt>Comprobantes</dt>
              <dd data-partes>{{ p.partes }}</dd>
              @if (p.formaPago) {
                <dt>Forma de pago</dt>
                <dd>{{ p.formaPago }}</dd>
              }
            </dl>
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
      }
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FacturaGlobal {
  private readonly api = inject(FiscalServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  /** El cuerpo y la clave enviados sin respuesta definitiva: es lo único que se puede repetir. */
  private enviado: { cuerpo: PeticionDeGlobal; clave: string } | null = null;

  protected readonly estados = ESTADOS_DE_COMPROBANTE;
  protected readonly desde = signal('');
  protected readonly hasta = signal('');
  protected readonly preparacion = signal<Preparacion | null>(null);
  protected readonly errorDePreparacion = signal<ErrorDeApi | null>(null);
  protected readonly propuesta = signal<PropuestaDeGlobal | null>(null);
  protected readonly emision = signal<EmisionDeGlobal | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly congelado = signal(false);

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

  constructor() {
    effect(() => {
      if (this.puede()) untracked(() => void this.preparar());
    });
  }

  protected readonly motivo = motivoEnPalabras;
  protected readonly tono = tonoDeAviso;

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
    this.enviado = {
      cuerpo: {
        globalId: uuidV7(),
        desde: p.desde,
        hasta: p.hasta,
        totalEsperado: p.total,
        documentosEsperados: p.documentos,
      },
      clave: claveNueva(),
    };
    await this.enviar();
  }

  protected async enviar(): Promise<void> {
    const e = this.enviado;
    if (!e || this.ocupado()) return;
    this.error.set(null);
    this.ocupado.set(true);
    const r = await this.api.emitirGlobal(e.cuerpo, e.clave);
    this.ocupado.set(false);
    if (r.ok) {
      this.soltar();
      this.emision.set(r.valor);
      void this.preparar();
      return;
    }
    this.error.set(r.error);
    // Solo un 409 o un 422 dicen que no se emitió; todo lo demás deja el envío congelado.
    const definitivo =
      (r.error.clase === 'regla' || r.error.clase === 'conflicto') &&
      r.error.codigo !== 'core.idempotencia.en_proceso';
    if (!definitivo) {
      this.congelado.set(true);
      return;
    }
    this.soltar();
    const nueva = r.error.cuerpo?.['propuesta'] as PropuestaDeGlobal | undefined;
    this.propuesta.set(nueva ?? null);
  }

  private soltar(): void {
    this.enviado = null;
    this.congelado.set(false);
  }

  protected ver(id: string): void {
    abrirComprobanteFiscal(this.superposicion, id);
  }
}
