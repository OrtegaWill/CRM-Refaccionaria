import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { Boton } from '@ui/boton/boton';
import { AdministracionDePcsServicio } from '../administracion-de-pcs.servicio';
import { LARGO_MAXIMO_DE_NOMBRE_DE_PC, type CajaDelPortal } from '../administracion-de-pcs.tipos';
import type { PcDelPortal } from '../pcs-y-ordenes.tipos';
import {
  CODIGO_NOMBRE_REPETIDO,
  CODIGO_SESION_CONFIRMAR,
  CODIGO_SYN_DATOS_INVALIDOS,
  MENSAJE_CAJA_CON_TURNO,
  MENSAJE_CAJAS_NO_DISPONIBLES,
  MENSAJE_NOMBRE_DE_PC,
  MENSAJE_ORDEN_PENDIENTE,
  MENSAJE_REACTIVAR_CANCELADO,
  MENSAJE_SIN_CONFIRMAR,
} from '../portal.mensajes';
import type { ErrorDelPortal } from '../portal.tipos';

/** Lo que la pantalla muestra y relee tras cerrar el diálogo. */
export interface ResultadoDeAccionDePc {
  readonly tono: 'advertencia' | 'peligro';
  readonly texto: string;
}

type Dialogo = 'renombrar' | 'reactivar' | 'asignar';

const ENFOCABLES =
  'button:not([aria-disabled="true"]), input, select, [tabindex]:not([tabindex="-1"])';

/**
 * Acciones de una PC desde el portal, F1 (IT-696; SPEC-SYN-003 §6): renombrar, reactivar y asignar caja. Cada una es una
 * orden que queda pendiente hasta que la sucursal se conecte (202). Decide el servidor: aquí solo se ofrece cada acción
 * en el estado que le toca. «Reactivar» pide confirmación y luego repetir el segundo factor (lo abre el marco); si no se
 * repite, no se reactivó. Esc cierra, el foco queda atrapado en el diálogo y vuelve a quien lo abrió.
 */
@Component({
  selector: 'app-portal-acciones-de-pc',
  imports: [Boton],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: `
    :host {
      display: block;
    }
    .acciones {
      display: flex;
      flex-wrap: wrap;
      gap: var(--space-3);
    }
    .motivo {
      margin: var(--space-1) 0 0;
    }
    .fondo {
      position: fixed;
      inset: 0;
      z-index: 50;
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
      max-width: 28rem;
      max-height: 100%;
      overflow-y: auto;
      padding: var(--space-4);
      border: 2px solid var(--border);
      border-radius: var(--radius-md);
      background: var(--surface);
      color: inherit;
    }
    .dialogo h2,
    .dialogo p,
    .dialogo fieldset {
      margin: 0;
    }
    .campo {
      display: flex;
      flex-direction: column;
      gap: var(--space-2);
    }
    input[type='text'] {
      min-height: 2.75rem;
      padding: var(--space-2);
      border: 1px solid var(--border);
      border-radius: var(--radius-md);
      background: inherit;
      color: inherit;
      font: inherit;
    }
    .opcion {
      display: flex;
      align-items: center;
      gap: var(--space-2);
      min-height: 2.75rem;
    }
    .opcion input {
      width: 1.25rem;
      height: 1.25rem;
    }
    .error {
      margin: 0;
      color: var(--danger);
    }
  `,
  template: `
    <div class="acciones">
      @if (puedeRenombrar()) {
        <button
          uiBoton
          type="button"
          data-renombrar
          [attr.aria-label]="'Renombrar la PC ' + pc().nombre"
          (click)="abrir('renombrar', $event)"
        >
          Renombrar
        </button>
      }
      @if (pc().estado === 'suspendida') {
        <button
          uiBoton
          type="button"
          data-reactivar
          [attr.aria-label]="'Reactivar la PC ' + pc().nombre"
          (click)="abrir('reactivar', $event)"
        >
          Reactivar
        </button>
      }
      @if (pc().estado === 'activa') {
        <button
          uiBoton
          type="button"
          data-asignar
          [attr.aria-label]="'Asignar caja a la PC ' + pc().nombre"
          [attr.aria-disabled]="sinCaja() || null"
          [attr.aria-describedby]="motivoDeBloqueo() ? idMotivo() : null"
          (click)="abrir('asignar', $event)"
        >
          Asignar caja
        </button>
      }
    </div>
    @if (pc().estado === 'activa' && motivoDeBloqueo(); as motivo) {
      <p class="motivo" [id]="idMotivo()" data-motivo-asignar>{{ motivo }}</p>
    }

    @if (dialogo(); as d) {
      <div class="fondo">
        <div
          [attr.role]="d === 'reactivar' ? 'alertdialog' : 'dialog'"
          aria-modal="true"
          aria-labelledby="acciones-pc-titulo"
          class="dialogo"
          tabindex="-1"
          data-dialogo
          (keydown)="tecla($event)"
        >
          @switch (d) {
            @case ('renombrar') {
              <h2 id="acciones-pc-titulo">Renombrar la PC {{ pc().nombre }}</h2>
              <form class="campo" novalidate (submit)="$event.preventDefault(); renombrar()">
                <label for="acciones-pc-nombre"
                  >Nombre nuevo (1 a {{ largoMaximo }} caracteres)</label
                >
                <input
                  type="text"
                  id="acciones-pc-nombre"
                  data-nombre
                  autocomplete="off"
                  [attr.aria-invalid]="errorNombre() ? 'true' : null"
                  [attr.aria-describedby]="errorNombre() ? 'acciones-pc-error' : null"
                  [value]="nombre()"
                  (input)="escribir($event)"
                />
                @if (errorNombre(); as texto) {
                  <p class="error" role="alert" id="acciones-pc-error" data-error-nombre>
                    {{ texto }}
                  </p>
                }
                <div class="acciones">
                  <button
                    uiBoton
                    type="submit"
                    variante="primario"
                    [attr.aria-disabled]="enviando()"
                  >
                    Renombrar
                  </button>
                  <button uiBoton type="button" data-no (click)="cancelar()">Cancelar</button>
                </div>
              </form>
            }
            @case ('reactivar') {
              <h2 id="acciones-pc-titulo">¿Reactivar la PC {{ pc().nombre }}?</h2>
              <p>
                La PC vuelve a operar en cuanto la sucursal se conecte. Se te pedirá repetir el
                segundo factor.
              </p>
              <div class="acciones">
                <button
                  uiBoton
                  type="button"
                  variante="primario"
                  data-confirmar
                  [attr.aria-disabled]="enviando()"
                  (click)="reactivar()"
                >
                  Sí, reactivar
                </button>
                <button uiBoton type="button" data-no (click)="cancelar()">No reactivar</button>
              </div>
            }
            @case ('asignar') {
              <h2 id="acciones-pc-titulo">Asignar caja a la PC {{ pc().nombre }}</h2>
              <form class="campo" novalidate (submit)="$event.preventDefault(); asignar()">
                <fieldset class="campo">
                  <legend>Caja de esta PC</legend>
                  <label class="opcion">
                    <input
                      type="radio"
                      name="caja"
                      data-caja="sin-caja"
                      [checked]="eleccion() === null"
                      (change)="eleccion.set(null)"
                    />
                    Sin caja
                  </label>
                  @for (c of ofrecidas(); track c.id) {
                    <label class="opcion">
                      <input
                        type="radio"
                        name="caja"
                        [attr.data-caja]="c.id"
                        [checked]="eleccion() === c.id"
                        (change)="eleccion.set(c.id)"
                      />
                      {{ c.nombre }} ({{ c.clave }})
                    </label>
                  }
                </fieldset>
                <div class="acciones">
                  <button
                    uiBoton
                    type="submit"
                    variante="primario"
                    [attr.aria-disabled]="enviando()"
                  >
                    Asignar
                  </button>
                  <button uiBoton type="button" data-no (click)="cancelar()">Cancelar</button>
                </div>
              </form>
            }
          }
        </div>
      </div>
    }
  `,
})
export class AccionesDePc {
  readonly pc = input.required<PcDelPortal>();
  /** Cajas de la sucursal; `null` si no se pudieron leer. */
  readonly cajas = input<readonly CajaDelPortal[] | null>(null);
  readonly hecho = output<ResultadoDeAccionDePc>();

  private readonly servicio = inject(AdministracionDePcsServicio);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly largoMaximo = LARGO_MAXIMO_DE_NOMBRE_DE_PC;

  protected readonly dialogo = signal<Dialogo | null>(null);
  protected readonly enviando = signal(false);
  protected readonly nombre = signal('');
  protected readonly errorNombre = signal<string | null>(null);
  protected readonly eleccion = signal<string | null>(null);
  private focoPrevio: HTMLElement | null = null;

  protected readonly puedeRenombrar = computed(() =>
    ['pendiente', 'activa', 'suspendida'].includes(this.pc().estado),
  );
  protected readonly idMotivo = computed(() => `pc-${this.pc().id}-motivo`);

  /** La caja que tiene hoy esta PC, si la hay. */
  private readonly cajaActual = computed(
    () => this.cajas()?.find((c) => c.dispositivoId === this.pc().id) ?? null,
  );
  protected readonly sinCaja = computed(
    () => this.cajas() === null || this.cajaActual()?.turnoAbierto === true,
  );
  protected readonly motivoDeBloqueo = computed(() => {
    if (this.cajas() === null) return MENSAJE_CAJAS_NO_DISPONIBLES;
    return this.cajaActual()?.turnoAbierto ? MENSAJE_CAJA_CON_TURNO : null;
  });
  /** Solo cajas activas, sin turno abierto y libres (o ya de esta PC). */
  protected readonly ofrecidas = computed(() =>
    (this.cajas() ?? []).filter(
      (c) =>
        c.activa &&
        !c.turnoAbierto &&
        (c.dispositivoId === null || c.dispositivoId === this.pc().id),
    ),
  );

  protected abrir(d: Dialogo, evento: Event): void {
    if (this.dialogo() || this.enviando()) return;
    if (d === 'asignar' && this.sinCaja()) return;
    this.focoPrevio = evento.currentTarget instanceof HTMLElement ? evento.currentTarget : null;
    this.nombre.set(this.pc().nombre);
    this.errorNombre.set(null);
    this.eleccion.set(this.cajaActual()?.id ?? null);
    this.dialogo.set(d);
    setTimeout(() => {
      const caja = this.anfitrion.nativeElement.querySelector<HTMLElement>('[data-dialogo]');
      const primero =
        d === 'renombrar'
          ? caja?.querySelector<HTMLElement>('input')
          : d === 'reactivar'
            ? caja?.querySelector<HTMLElement>('[data-no]')
            : caja?.querySelector<HTMLElement>('input:checked, input');
      primero?.focus();
    });
  }

  /** Esc y «No…»: se cierra sin enviar y el foco vuelve a quien abrió el diálogo. */
  protected cancelar(): void {
    if (this.enviando()) return;
    this.dialogo.set(null);
    const previo = this.focoPrevio;
    this.focoPrevio = null;
    if (previo?.isConnected) setTimeout(() => previo.focus());
  }

  protected tecla(e: KeyboardEvent): void {
    if (e.key === 'Escape') {
      e.preventDefault();
      this.cancelar();
      return;
    }
    if (e.key !== 'Tab') return;
    const caja = e.currentTarget as HTMLElement;
    const enfocables = Array.from(caja.querySelectorAll<HTMLElement>(ENFOCABLES));
    const primero = enfocables[0];
    const ultimo = enfocables[enfocables.length - 1];
    if (!primero || !ultimo) return;
    const activo = caja.ownerDocument.activeElement;
    if (e.shiftKey && (activo === primero || !caja.contains(activo))) {
      e.preventDefault();
      ultimo.focus();
    } else if (!e.shiftKey && (activo === ultimo || !caja.contains(activo))) {
      e.preventDefault();
      primero.focus();
    }
  }

  protected escribir(evento: Event): void {
    this.nombre.set((evento.target as HTMLInputElement).value);
    this.errorNombre.set(null);
  }

  /** 1 a 100 caracteres, sin contar los espacios de los extremos; el servidor vuelve a validar. */
  protected async renombrar(): Promise<void> {
    if (this.dialogo() !== 'renombrar' || this.enviando()) return;
    const nombre = this.nombre().trim();
    if (nombre.length < 1 || nombre.length > LARGO_MAXIMO_DE_NOMBRE_DE_PC)
      return this.fallaDeNombre(MENSAJE_NOMBRE_DE_PC);
    this.enviando.set(true);
    const r = await this.servicio.renombrar(this.pc().id, nombre);
    this.enviando.set(false);
    if (
      !r.ok &&
      (r.error.codigo === CODIGO_SYN_DATOS_INVALIDOS || r.error.codigo === CODIGO_NOMBRE_REPETIDO)
    )
      return this.fallaDeNombre(r.error.campos?.['nombre'] ?? r.error.mensaje);
    this.terminar(r, `Se ordenó renombrar la PC ${this.pc().nombre} a «${nombre}».`);
  }

  protected async reactivar(): Promise<void> {
    if (this.dialogo() !== 'reactivar' || this.enviando()) return;
    this.enviando.set(true);
    const r = await this.servicio.reactivar(this.pc().id);
    this.enviando.set(false);
    if (!r.ok && r.error.codigo === CODIGO_SESION_CONFIRMAR) {
      this.cerrar();
      this.hecho.emit({ tono: 'peligro', texto: MENSAJE_REACTIVAR_CANCELADO });
      return;
    }
    this.terminar(r, `Se ordenó reactivar la PC ${this.pc().nombre}.`);
  }

  protected async asignar(): Promise<void> {
    if (this.dialogo() !== 'asignar' || this.enviando()) return;
    const elegida = this.eleccion();
    if (elegida !== null && !this.ofrecidas().some((c) => c.id === elegida)) return;
    this.enviando.set(true);
    const r = await this.servicio.reasignar(this.pc().id, elegida);
    this.enviando.set(false);
    const caja = this.ofrecidas().find((c) => c.id === elegida);
    this.terminar(
      r,
      caja
        ? `Se ordenó asignar la caja ${caja.nombre} a la PC ${this.pc().nombre}.`
        : `Se ordenó quitar la caja a la PC ${this.pc().nombre}.`,
    );
  }

  private fallaDeNombre(texto: string): void {
    this.errorNombre.set(texto);
    setTimeout(() =>
      this.anfitrion.nativeElement.querySelector<HTMLElement>('[data-nombre]')?.focus(),
    );
  }

  private cerrar(): void {
    this.dialogo.set(null);
    this.focoPrevio = null;
  }

  /** Un 202 queda pendiente; red o 5xx no dicen si se hizo; cualquier otro rechazo se dice por su código. */
  private terminar(
    r: { ok: true; valor: unknown } | { ok: false; error: ErrorDelPortal },
    texto: string,
  ): void {
    this.cerrar();
    if (r.ok)
      this.hecho.emit({ tono: 'advertencia', texto: `${texto} ${MENSAJE_ORDEN_PENDIENTE}` });
    else
      this.hecho.emit({
        tono: 'peligro',
        texto:
          r.error.estado <= 0 || r.error.estado >= 500
            ? `${r.error.mensaje} ${MENSAJE_SIN_CONFIRMAR}`
            : r.error.mensaje,
      });
  }
}
