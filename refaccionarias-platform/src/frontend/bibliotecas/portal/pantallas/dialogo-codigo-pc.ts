import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  computed,
  inject,
  output,
  signal,
} from '@angular/core';
import { Boton } from '@ui/boton/boton';
import { AltaDePcServicio, type ErrorDeAltaDePc } from '../alta-de-pc.servicio';
import {
  ESTADOS_DE_CONEXION,
  avisoDeAltaSegunEstado,
  MENSAJE_ALTA_SIN_SEGUNDO_FACTOR,
  MENSAJE_CODIGO_VENCIDO,
  MENSAJE_SE_MUESTRA_UNA_VEZ,
  horaCorta,
  type CodigoDePcEmitido,
} from '../alta-de-pc.tipos';
import { CODIGO_SESION_CONFIRMAR, MENSAJE_SIN_CONFIRMAR } from '../portal.mensajes';
import { RELOJ_DEL_PORTAL } from '../sesion-del-portal';

/** Lo que la pantalla avisa al cerrar el diálogo o cuando no se pudo generar el código. */
export interface AvisoDeCodigoPc {
  readonly tono: 'advertencia' | 'peligro';
  readonly texto: string;
}

/** La PC a la que se le muestra o genera el código. */
export interface PcDelCodigo {
  readonly dispositivoId: string;
  readonly nombre: string;
  readonly sucursalId: string;
  /** Estado de la PC (`pendiente`, `activa`…). Si no viene se asume `pendiente`: hoy solo llega así (alta y otro código). */
  readonly estado?: string;
}

/** Lo único que guarda el código: la señal privada del diálogo. Se pone en `null` al cerrar. */
interface Vista {
  readonly codigo: string;
  readonly venceEnMs: number;
  readonly nombre: string;
  readonly estado: string;
}

/**
 * Diálogo del código de alta de una PC (IT-697; SPEC-SYN-003 §6 y §8.3). El código se ve una sola vez, en letra
 * monoespaciada grande, con la cuenta atrás hasta `venceEn` y el estado de la sucursal. Esc o «Cerrar» lo borran de la
 * memoria; no hay forma de volver a verlo. Nunca va al almacenamiento, a la dirección ni a la consola. También genera
 * «otro código» (`POST /pcs/{id}/codigo`) para que el código no pase por la pantalla que lo pide.
 */
@Component({
  selector: 'app-portal-dialogo-codigo-pc',
  imports: [Boton],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: `
    :host {
      display: contents;
    }
    .fondo {
      position: fixed;
      inset: 0;
      z-index: 60;
      display: flex;
      align-items: center;
      justify-content: center;
      padding: var(--space-4);
      background: var(--scrim);
    }
    .dialogo {
      display: flex;
      flex-direction: column;
      gap: var(--space-3);
      box-sizing: border-box;
      width: 100%;
      max-width: 30rem;
      max-height: 100%;
      overflow-y: auto;
      padding: var(--space-4);
      border: 2px solid var(--border);
      border-radius: var(--radius-md);
      background: var(--surface);
      color: inherit;
    }
    h2,
    p {
      margin: 0;
    }
    .codigo {
      font-family: var(--font-mono);
      font-size: 2rem;
      font-weight: 700;
      letter-spacing: 0.08em;
      text-align: center;
      overflow-wrap: anywhere;
      padding: var(--space-3);
      border: 1px solid var(--border);
      border-radius: var(--radius-md);
    }
    .acciones {
      display: flex;
      flex-wrap: wrap;
      gap: var(--space-3);
    }
  `,
  template: `
    @if (vista(); as v) {
      <div class="fondo">
        <div
          role="dialog"
          aria-modal="true"
          aria-labelledby="codigo-pc-titulo"
          aria-describedby="codigo-pc-una-vez"
          class="dialogo"
          tabindex="-1"
          data-dialogo-codigo
          (keydown)="tecla($event)"
        >
          <h2 id="codigo-pc-titulo">Código de alta de la PC {{ v.nombre }}</h2>
          <p id="codigo-pc-una-vez" data-una-vez>{{ unaVez }}</p>
          <p class="codigo" data-codigo>{{ v.codigo }}</p>
          @if (vencido()) {
            <p role="alert" data-vencido>{{ mensajeVencido }}</p>
          } @else {
            <p role="timer" data-cuenta>
              Vence en {{ restante() }} (a las {{ hora(v.venceEnMs) }}).
            </p>
          }
          <p data-estado-sucursal>Estado de la sucursal: {{ estadoSucursal() }}.</p>
          <div class="acciones">
            <button uiBoton type="button" variante="primario" data-cerrar (click)="cerrar()">
              Ya lo anoté, cerrar
            </button>
          </div>
        </div>
      </div>
    }
  `,
})
export class DialogoCodigoPc {
  /** Al cerrar: qué avisar (nunca «PC creada»: el 202 solo deja la orden pendiente). */
  readonly cerrado = output<AvisoDeCodigoPc>();

  private readonly servicio = inject(AltaDePcServicio);
  private readonly reloj = inject(RELOJ_DEL_PORTAL);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly unaVez = MENSAJE_SE_MUESTRA_UNA_VEZ;
  protected readonly mensajeVencido = MENSAJE_CODIGO_VENCIDO;
  protected readonly hora = horaCorta;

  protected readonly vista = signal<Vista | null>(null);
  protected readonly estadoSucursal = signal('consultando…');
  private readonly ahora = signal(0);
  private temporizador: ReturnType<typeof setInterval> | null = null;
  private focoPrevio: HTMLElement | null = null;
  private apertura = 0;
  private generando = false;

  /** Milisegundos que faltan, siempre contra `venceEn` del servidor. */
  private readonly faltaMs = computed(() => {
    const v = this.vista();
    return v ? v.venceEnMs - this.ahora() : 0;
  });
  protected readonly vencido = computed(() => this.faltaMs() <= 0);
  protected readonly restante = computed(() => {
    const s = Math.ceil(Math.max(0, this.faltaMs()) / 1000);
    return `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`;
  });

  constructor() {
    inject(DestroyRef).onDestroy(() => this.olvidar());
  }

  /** ¿Hay un código en pantalla? (Para no abrir otro diálogo encima.) */
  abierto(): boolean {
    return this.vista() !== null;
  }

  /** Muestra el código del 202. Quien llama no lo guarda: lo pasa aquí y lo suelta. */
  mostrar(emitido: CodigoDePcEmitido, pc: PcDelCodigo, foco: HTMLElement | null): void {
    const venceEnMs = Date.parse(emitido.venceEn);
    this.focoPrevio = foco;
    this.ahora.set(this.reloj());
    this.vista.set({
      codigo: emitido.codigo,
      venceEnMs,
      nombre: pc.nombre,
      estado: pc.estado ?? 'pendiente',
    });
    this.detenerCuenta();
    this.temporizador = setInterval(() => this.ahora.set(this.reloj()), 1000);
    void this.leerEstado(pc.sucursalId, ++this.apertura);
    setTimeout(() =>
      this.anfitrion.nativeElement.querySelector<HTMLElement>('[data-cerrar]')?.focus(),
    );
  }

  /**
   * «Generar otro código» (PC pendiente, `altaPc` vencida o alta repetida). Pide repetir el segundo factor (el
   * interceptor). Devuelve `null` si se abrió el diálogo o el aviso que hay que mostrar.
   */
  async generarOtro(pc: PcDelCodigo, foco: HTMLElement | null): Promise<AvisoDeCodigoPc | null> {
    if (this.generando || this.abierto()) return null;
    this.generando = true;
    const r = await this.servicio.otroCodigo(pc.dispositivoId);
    this.generando = false;
    if (r.ok) {
      this.mostrar(r.valor, pc, foco);
      return null;
    }
    return { tono: 'peligro', texto: textoDeFalla(r.error) };
  }

  protected cerrar(): void {
    const v = this.vista();
    if (!v) return;
    this.olvidar();
    const aviso = avisoDeAltaSegunEstado(v.estado);
    this.cerrado.emit({
      tono: 'advertencia',
      texto: aviso
        ? `Se generó el código de la PC ${v.nombre}. ${aviso}`
        : `Se generó el código de la PC ${v.nombre}.`,
    });
    const previo = this.focoPrevio;
    this.focoPrevio = null;
    if (previo?.isConnected) setTimeout(() => previo.focus());
  }

  protected tecla(e: KeyboardEvent): void {
    if (e.key === 'Escape') {
      e.preventDefault();
      this.cerrar();
    } else if (e.key === 'Tab') {
      // Un solo botón: el foco no sale del diálogo.
      e.preventDefault();
      this.anfitrion.nativeElement.querySelector<HTMLElement>('[data-cerrar]')?.focus();
    }
  }

  /** Borra el código de la memoria y detiene la cuenta atrás. */
  private olvidar(): void {
    this.vista.set(null);
    this.apertura++;
    this.detenerCuenta();
  }

  private detenerCuenta(): void {
    if (this.temporizador) clearInterval(this.temporizador);
    this.temporizador = null;
  }

  private async leerEstado(sucursalId: string, apertura: number): Promise<void> {
    this.estadoSucursal.set('consultando…');
    const r = await this.servicio.estadoDeSucursal(sucursalId);
    if (apertura !== this.apertura) return;
    this.estadoSucursal.set(
      r.ok && r.valor ? (ESTADOS_DE_CONEXION[r.valor] ?? r.valor) : 'sin dato',
    );
  }
}

/** Segundo factor cancelado: no se generó. Red o 5xx: no se sabe. Lo demás, por su código. */
export function textoDeFalla(e: ErrorDeAltaDePc): string {
  if (e.codigo === CODIGO_SESION_CONFIRMAR) return MENSAJE_ALTA_SIN_SEGUNDO_FACTOR;
  return e.estado <= 0 || e.estado >= 500 ? `${e.mensaje} ${MENSAJE_SIN_CONFIRMAR}` : e.mensaje;
}
