import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import {
  ENTORNO,
  IntentoLogico,
  LOCALIDAD,
  SesionServicio,
  formatearFechaHora,
  formatearNumero,
  tienePermiso,
} from '@nucleo';
import type { ErrorUi } from '@nucleo/administracion';
import type { Resultado } from '@nucleo/administracion/administracion.servicio';
import {
  LARGO_MAXIMO_DEL_MOTIVO,
  MENSAJE_YA_NO_EN_ESPERA,
  VersionesEnEsperaServicio,
  type VersionEnEspera,
  type VersionesEnEspera as Lista,
} from '@nucleo/sincronizacion/versiones-en-espera.servicio';
import { Aviso, Boton, EstadoVacio, NotificacionServicio, SuperposicionServicio } from '@ui';
import { confirmar } from '../compartido/confirmacion';
import { PERMISO_PARAMETROS } from '../compartido/permisos';

/** Permiso local de IT-704 para confirmar o rechazar una versión en espera. */
export const PERMISO_CONFIRMAR_VERSION = 'syn.version.confirmar';

type Accion = 'confirmar' | 'rechazar';

const NOMBRE_DE_AMBITO: Readonly<Record<string, string>> = {
  empresa: 'Empresa',
  automotriz: 'Automotriz',
};

const PORCENTAJE = new Intl.NumberFormat(LOCALIDAD, { maximumFractionDigits: 2 });

/** Una respuesta que no resuelve la operación: la clave se conserva para que el reintento manual la repita. */
const SIN_RESOLVER: readonly ErrorUi['clase'][] = ['sin-red', 'servidor', 'sesion'];

/**
 * Versiones en espera (IT-709; SPEC-SYN-002 §8.5 «Aplicar o diferir», DEC-284 y DEC-286): las versiones de
 * la política de precios que esperan confirmación en esta sucursal porque cambian más precios que el
 * umbral. Confirmar las aplica ya; rechazar exige motivo y la sucursal sigue con la versión anterior.
 * Un solo envío en vuelo, sin reintentos automáticos; un 409 recarga la lista. El servidor es la autoridad
 * de la regla, del permiso y de la transacción.
 */
@Component({
  selector: 'app-versiones-en-espera',
  imports: [Aviso, Boton, EstadoVacio, RouterLink],
  template: `
    <section class="pagina" aria-labelledby="titulo-versiones">
      <header class="encabezado">
        <h2 id="titulo-versiones" tabindex="-1" data-titulo>Versiones en espera</h2>
        @if (puedeVer()) {
          <button uiBoton type="button" [disabled]="cargando()" (click)="cargar()">
            Actualizar
          </button>
        }
      </header>

      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para confirmar versiones">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        @if (datos(); as d) {
          @if (d.umbralPct === null) {
            <ui-aviso tono="advertencia" data-sin-umbral>
              Umbral sin capturar: las versiones se aplican sin pedir confirmación.
              @if (puedeIrAParametros()) {
                <a routerLink="/administracion/parametros" data-ir-parametros
                  >Capturarlo en Parámetros</a
                >
              }
            </ui-aviso>
          } @else {
            <p class="texto" data-umbral>Umbral de confirmación: {{ porcentaje(d.umbralPct) }}.</p>
          }
        }
        @if (conflicto()) {
          <ui-aviso tono="advertencia" data-conflicto>
            {{ mensajeConflicto }} La lista ya está actualizada.
          </ui-aviso>
        }
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
        }
        @if (cargando() && !datos()) {
          <p class="texto" role="status">Cargando versiones…</p>
        }
        @if (datos(); as d) {
          @if (d.elementos.length === 0) {
            <ui-estado-vacio
              variante="sin-datos"
              titulo="No hay versiones en espera"
              descripcion="Cuando llegue una versión que pida confirmación, aparecerá aquí."
            >
              <button uiBoton accion type="button" (click)="cargar()">Actualizar</button>
            </ui-estado-vacio>
          } @else {
            <ul class="lista" aria-label="Versiones en espera">
              @for (v of d.elementos; track llave(v)) {
                <li tabindex="-1" [attr.data-version]="llave(v)">
                  <span class="fila-datos">
                    <strong>{{ nombre(v) }}</strong>
                    <span data-proporcion>Proporción: {{ porcentaje(v.proporcionPct) }}</span>
                    <span data-precios>{{ precios(v) }}</span>
                    <span data-desde>En espera desde {{ fecha(v.enEsperaDesde) }}</span>
                  </span>
                  <span class="acciones">
                    <button
                      uiBoton
                      type="button"
                      variante="primario"
                      data-confirmar
                      [attr.aria-label]="'Confirmar ' + nombre(v)"
                      [disabled]="enVuelo()"
                      (click)="confirmar(v)"
                    >
                      Confirmar
                    </button>
                    <button
                      uiBoton
                      type="button"
                      data-rechazar
                      [attr.aria-label]="'Rechazar ' + nombre(v)"
                      [attr.aria-expanded]="rechazando() === llave(v)"
                      [disabled]="enVuelo()"
                      (click)="abrirRechazo(v)"
                    >
                      Rechazar
                    </button>
                  </span>
                  @if (rechazando() === llave(v)) {
                    <form
                      class="formulario rechazo"
                      novalidate
                      [attr.aria-label]="'Rechazar ' + nombre(v)"
                      (submit)="enviarRechazo($event, v)"
                    >
                      <div class="campo-nativo">
                        <label for="motivo-rechazo">Motivo del rechazo</label>
                        <textarea
                          id="motivo-rechazo"
                          data-motivo
                          [maxLength]="largoMaximo"
                          [value]="motivo()"
                          [attr.aria-invalid]="faltaMotivo()"
                          aria-describedby="ayuda-rechazo"
                          (input)="alEscribir($event)"
                          (keydown.escape)="cancelarRechazo(v)"
                        ></textarea>
                        <p class="ayuda" id="ayuda-rechazo">
                          Al rechazarla, la sucursal sigue vendiendo con la versión anterior. Máximo
                          {{ largoMaximo }} caracteres.
                        </p>
                        @if (faltaMotivo()) {
                          <p class="error-campo" role="alert" data-falta-motivo>
                            Escribe el motivo del rechazo.
                          </p>
                        }
                      </div>
                      <div class="acciones">
                        <button
                          uiBoton
                          type="button"
                          variante="fantasma"
                          (click)="cancelarRechazo(v)"
                        >
                          Cancelar
                        </button>
                        <button
                          uiBoton
                          type="submit"
                          variante="destructivo"
                          data-enviar-rechazo
                          [disabled]="enVuelo()"
                        >
                          Rechazar versión
                        </button>
                      </div>
                    </form>
                  }
                </li>
              }
            </ul>
          }
        }
      }
    </section>
  `,
  styleUrls: ['../compartido/estilos.css', '../compartido/estilos-control.css'],
  styles: `
    .rechazo {
      flex-basis: 100%;
    }
    .campo-nativo textarea {
      min-height: var(--control-md);
      padding: var(--space-2) var(--space-3);
      border: 1px solid var(--border-strong);
      border-radius: var(--radius-sm);
      background: var(--surface);
      color: var(--text);
      font: var(--text-body);
      resize: vertical;
    }
    .campo-nativo textarea:focus-visible {
      outline: 2px solid var(--focus);
      outline-offset: 1px;
    }
    .error-campo {
      margin: 0;
      color: var(--danger);
      font: var(--text-small);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class VersionesEnEsperaPantalla {
  private readonly api = inject(VersionesEnEsperaServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly banderas = inject(ENTORNO).banderas;
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  /** Un intento por versión y acción: el reintento manual tras una respuesta perdida reutiliza la clave. */
  private readonly intentos = new Map<string, IntentoLogico>();
  private lectura = 0;
  private dialogoAbierto = false;

  protected readonly largoMaximo = LARGO_MAXIMO_DEL_MOTIVO;
  protected readonly mensajeConflicto = MENSAJE_YA_NO_EN_ESPERA;

  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISO_CONFIRMAR_VERSION),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  /** Parámetros solo se ofrece si su ruta existe (bandera `core002`) y la persona tiene su permiso. */
  protected readonly puedeIrAParametros = computed(
    () =>
      this.banderas?.core002 === true && tienePermiso(this.sesion.permisos(), PERMISO_PARAMETROS),
  );

  protected readonly datos = signal<Lista | null>(null);
  protected readonly cargando = signal(false);
  protected readonly enVuelo = signal(false);
  protected readonly error = signal<ErrorUi | null>(null);
  protected readonly conflicto = signal(false);
  protected readonly rechazando = signal<string | null>(null);
  protected readonly motivo = signal('');
  protected readonly faltaMotivo = signal(false);

  constructor() {
    effect(() => {
      if (this.puedeVer()) untracked(() => void this.cargar());
    });
  }

  protected llave(v: VersionEnEspera): string {
    return `${v.ambito}-${v.numero}`;
  }

  protected nombre(v: VersionEnEspera): string {
    return `Versión ${v.numero} de ${NOMBRE_DE_AMBITO[v.ambito] ?? v.ambito}`;
  }

  /** `proporcionPct` ya viene en porcentaje: se muestra tal cual, con hasta dos decimales. */
  protected porcentaje(valor: number | null): string {
    if (valor === null) return 'Sin dato';
    return `${PORCENTAJE.format(valor)} %`;
  }

  protected precios(v: VersionEnEspera): string {
    if (v.preciosQueCambian === null || v.preciosComparados === null) {
      return 'Precios que cambian: sin dato';
    }
    return `${formatearNumero(v.preciosQueCambian)} de ${formatearNumero(v.preciosComparados)} precios cambian`;
  }

  protected fecha(iso: string | null): string {
    return iso ? formatearFechaHora(iso) : 'sin dato';
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.lectura;
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.consultar();
    if (mia !== this.lectura) return;
    this.cargando.set(false);
    if (r.ok) this.datos.set(r.valor);
    else this.error.set(r.error);
  }

  protected async confirmar(v: VersionEnEspera): Promise<void> {
    if (this.enVuelo() || this.dialogoAbierto) return;
    this.dialogoAbierto = true;
    const acepta = await confirmar(this.superposicion, {
      titulo: `Confirmar la ${this.nombre(v).toLowerCase()}`,
      mensaje: `Proporción de precios que cambian: ${this.porcentaje(v.proporcionPct)} (${this.precios(v)}). Al confirmar, los precios cambian ya en esta sucursal.`,
      textoConfirmar: 'Confirmar',
    });
    this.dialogoAbierto = false;
    if (!acepta || this.enVuelo()) return;
    this.enVuelo.set(true);
    this.error.set(null);
    this.conflicto.set(false);
    const r = await this.enviar(v, 'confirmar', {}, (k) =>
      this.api.confirmar(v.ambito, v.numero, k),
    );
    this.enVuelo.set(false);
    await this.alTerminar(v, r, 'confirmada: los precios cambian ya en esta sucursal');
  }

  protected abrirRechazo(v: VersionEnEspera): void {
    if (this.enVuelo()) return;
    this.rechazando.set(this.llave(v));
    this.motivo.set('');
    this.faltaMotivo.set(false);
    this.enfocar('#motivo-rechazo');
  }

  protected cancelarRechazo(v: VersionEnEspera): void {
    if (this.enVuelo()) return;
    this.rechazando.set(null);
    this.faltaMotivo.set(false);
    this.enfocar(`[data-version="${this.llave(v)}"] [data-rechazar]`);
  }

  protected alEscribir(evento: Event): void {
    this.motivo.set((evento.target as HTMLTextAreaElement).value);
    if (this.motivo().trim()) this.faltaMotivo.set(false);
  }

  protected async enviarRechazo(evento: Event, v: VersionEnEspera): Promise<void> {
    evento.preventDefault();
    if (this.enVuelo()) return;
    const motivo = this.motivo().trim();
    if (!motivo || motivo.length > LARGO_MAXIMO_DEL_MOTIVO) {
      this.faltaMotivo.set(true);
      this.enfocar('#motivo-rechazo');
      return;
    }
    this.enVuelo.set(true);
    this.error.set(null);
    this.conflicto.set(false);
    const r = await this.enviar(v, 'rechazar', { motivo }, (k) =>
      this.api.rechazar(v.ambito, v.numero, motivo, k),
    );
    this.enVuelo.set(false);
    if (r.ok) this.rechazando.set(null);
    await this.alTerminar(v, r, 'rechazada: la sucursal sigue vendiendo con la versión anterior');
  }

  private async enviar<T>(
    v: VersionEnEspera,
    accion: Accion,
    cuerpo: object,
    llamada: (clave: string) => Promise<Resultado<T>>,
  ): Promise<Resultado<T>> {
    const llave = `${this.llave(v)}:${accion}`;
    let intento = this.intentos.get(llave);
    if (!intento) {
      intento = new IntentoLogico();
      this.intentos.set(llave, intento);
    }
    const r = await llamada(intento.clavePara(cuerpo));
    if (r.ok || !SIN_RESOLVER.includes(r.error.clase)) intento.terminar();
    return r;
  }

  private async alTerminar<T>(v: VersionEnEspera, r: Resultado<T>, exito: string): Promise<void> {
    if (r.ok) {
      this.notificaciones.mostrar(`${this.nombre(v)} ${exito}.`);
      await this.cargar();
      this.enfocarFila(v);
      return;
    }
    if (r.error.clase === 'conflicto') {
      this.rechazando.set(null);
      this.conflicto.set(true);
      await this.cargar();
      this.enfocarFila(v);
      return;
    }
    this.error.set(r.error);
    this.enfocarFila(v);
  }

  /** El foco regresa a la fila; si ya no está en la lista, al título de la pantalla. */
  private enfocarFila(v: VersionEnEspera): void {
    this.enfocar(`[data-version="${this.llave(v)}"]`, '[data-titulo]');
  }

  private enfocar(selector: string, alterno?: string): void {
    afterNextRender(
      () => {
        const raiz = this.host.nativeElement;
        const el =
          raiz.querySelector<HTMLElement>(selector) ??
          (alterno ? raiz.querySelector<HTMLElement>(alterno) : null);
        el?.focus();
      },
      { injector: this.injector },
    );
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
