import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  inject,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { Boton } from '@ui/boton/boton';
import { AltaDePcServicio } from '../alta-de-pc.servicio';
import {
  CODIGO_ALTA_REPETIDA,
  CODIGO_DATOS_INVALIDOS,
  CODIGO_NOMBRE_REPETIDO,
  CODIGO_TIPO_NO_VALIDO,
  ESTADO_SIN_CONEXION,
  LARGO_MAXIMO_DEL_NOMBRE,
  MENSAJE_NOMBRE_DE_LA_PC,
  MENSAJE_SIN_ESTADO,
  MENSAJE_TIPO_DE_LA_PC,
  MINUTOS_DE_VIGENCIA_DEL_CODIGO,
  TIPOS_DE_PC,
  avisoSinConexion,
  horaCorta,
} from '../alta-de-pc.tipos';
import { RELOJ_DEL_PORTAL } from '../sesion-del-portal';
import { DialogoCodigoPc, textoDeFalla, type AvisoDeCodigoPc } from './dialogo-codigo-pc';

const ENFOCABLES =
  'button:not([aria-disabled="true"]), input, select, [tabindex]:not([tabindex="-1"])';

/** `consultando` mientras llega `GET /sucursales/estado`; `desconocida` si no se pudo saber. */
type Conexion = 'consultando' | 'conectada' | 'sinConexion' | 'desconocida';

/**
 * «Alta de PC» desde el portal (IT-697; SPEC-SYN-003 §6 y §8.3; DEC-283 O5). Nombre (1 a 100) y tipo fijo. Si la sucursal
 * está «Sin conexión» (o no se sabe), avisa **antes** de generar a qué hora vencería el código. Cada apertura usa una
 * `Idempotency-Key` propia, la misma en cada reintento de esa captura (también tras repetir el segundo factor). El 202
 * pasa directo al diálogo del código, que es lo único que lo guarda. Un 409 `syn.pc.alta_repetida` ofrece «Generar otro
 * código» con el `dispositivoId`.
 */
@Component({
  selector: 'app-portal-dialogo-alta-pc',
  imports: [Boton, DialogoCodigoPc],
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
    h2,
    p {
      margin: 0;
    }
    form,
    .campo {
      display: flex;
      flex-direction: column;
      gap: var(--space-2);
    }
    form {
      gap: var(--space-3);
    }
    input,
    select {
      min-height: 2.75rem;
      padding: var(--space-2);
      border: 1px solid var(--border);
      border-radius: var(--radius-md);
      background: inherit;
      color: inherit;
      font: inherit;
    }
    .error {
      color: var(--danger);
    }
  `,
  template: `
    <div class="acciones">
      <button uiBoton type="button" variante="primario" data-alta-pc (click)="abrir($event)">
        Alta de PC
      </button>
    </div>

    @if (abierto()) {
      <div class="fondo">
        <div
          role="dialog"
          aria-modal="true"
          aria-labelledby="alta-pc-titulo"
          class="dialogo"
          tabindex="-1"
          data-dialogo-alta
          (keydown)="tecla($event)"
        >
          <h2 id="alta-pc-titulo">Alta de PC</h2>
          @if (conexion() === 'consultando') {
            <p data-consultando>Consultando si la sucursal está conectada…</p>
          } @else if (conexion() !== 'conectada') {
            <p role="alert" data-aviso-sin-conexion>{{ avisoPrevio() }}</p>
          }
          <form novalidate (submit)="$event.preventDefault(); generar()">
            <div class="campo">
              <label for="alta-pc-nombre">Nombre (1 a {{ largoMaximo }} caracteres)</label>
              <input
                type="text"
                id="alta-pc-nombre"
                data-nombre
                autocomplete="off"
                [attr.aria-invalid]="errorNombre() ? 'true' : null"
                [attr.aria-describedby]="errorNombre() ? 'alta-pc-error-nombre' : null"
                [value]="nombre()"
                (input)="escribir($event)"
              />
              @if (errorNombre(); as texto) {
                <p class="error" role="alert" id="alta-pc-error-nombre" data-error-nombre>
                  {{ texto }}
                </p>
              }
            </div>
            <div class="campo">
              <label for="alta-pc-tipo">Tipo</label>
              <select
                id="alta-pc-tipo"
                data-tipo
                [attr.aria-invalid]="errorTipo() ? 'true' : null"
                [attr.aria-describedby]="errorTipo() ? 'alta-pc-error-tipo' : null"
                (change)="elegirTipo($event)"
              >
                <option value="" [selected]="!tipo()">Elige el tipo</option>
                @for (t of tipos; track t[0]) {
                  <option [value]="t[0]" [selected]="t[0] === tipo()">{{ t[1] }}</option>
                }
              </select>
              @if (errorTipo(); as texto) {
                <p class="error" role="alert" id="alta-pc-error-tipo" data-error-tipo>
                  {{ texto }}
                </p>
              }
            </div>
            @if (error(); as texto) {
              <p class="error" role="alert" tabindex="-1" data-error-alta>{{ texto }}</p>
            }
            <div class="acciones">
              @if (repetida()) {
                <button
                  uiBoton
                  type="button"
                  variante="primario"
                  data-otro-codigo
                  [attr.aria-disabled]="enviando()"
                  (click)="otroCodigo()"
                >
                  Generar otro código
                </button>
              } @else {
                <button
                  uiBoton
                  type="submit"
                  variante="primario"
                  data-generar
                  [attr.aria-disabled]="enviando() || conexion() === 'consultando'"
                >
                  Generar código
                </button>
              }
              <button uiBoton type="button" data-cancelar-alta (click)="cancelar()">
                Cancelar
              </button>
            </div>
          </form>
        </div>
      </div>
    }

    <app-portal-dialogo-codigo-pc (cerrado)="hecho.emit($event)" />
  `,
})
export class DialogoAltaPc {
  readonly sucursalId = input.required<string>();
  /** Al cerrar el código (o si el alta terminó sin código): qué avisar; la pantalla relee. */
  readonly hecho = output<AvisoDeCodigoPc>();

  private readonly servicio = inject(AltaDePcServicio);
  private readonly reloj = inject(RELOJ_DEL_PORTAL);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly dialogoCodigo = viewChild.required(DialogoCodigoPc);
  protected readonly largoMaximo = LARGO_MAXIMO_DEL_NOMBRE;
  protected readonly tipos = Object.entries(TIPOS_DE_PC);

  protected readonly abierto = signal(false);
  protected readonly enviando = signal(false);
  protected readonly nombre = signal('');
  protected readonly tipo = signal('');
  protected readonly errorNombre = signal<string | null>(null);
  protected readonly errorTipo = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly conexion = signal<Conexion>('consultando');
  /** `dispositivoId` del 409 `syn.pc.alta_repetida` (nunca un código). */
  protected readonly repetida = signal<string | null>(null);
  private readonly leidoEn = signal(0);

  /** Hora a la que vencería un código generado ahora (15 minutos, SPEC-SYN-003 §6). */
  protected readonly avisoPrevio = computed(() => {
    const hora = horaCorta(this.leidoEn() + MINUTOS_DE_VIGENCIA_DEL_CODIGO * 60_000);
    const texto = avisoSinConexion(hora);
    return this.conexion() === 'desconocida' ? `${MENSAJE_SIN_ESTADO} ${texto}` : texto;
  });

  /** Una por apertura del diálogo; se conserva en cada reintento de la misma captura. */
  private clave = '';
  private apertura = 0;
  private focoPrevio: HTMLElement | null = null;

  protected abrir(evento: Event): void {
    if (this.abierto() || this.enviando() || this.dialogoCodigo().abierto()) return;
    this.focoPrevio = evento.currentTarget instanceof HTMLElement ? evento.currentTarget : null;
    this.clave = crypto.randomUUID();
    this.nombre.set('');
    this.tipo.set('');
    this.errorNombre.set(null);
    this.errorTipo.set(null);
    this.error.set(null);
    this.repetida.set(null);
    this.abierto.set(true);
    void this.leerConexion(++this.apertura);
    setTimeout(() => this.enfocar('[data-nombre]'));
  }

  private async leerConexion(apertura: number): Promise<void> {
    this.conexion.set('consultando');
    const r = await this.servicio.estadoDeSucursal(this.sucursalId());
    if (apertura !== this.apertura) return;
    this.leidoEn.set(this.reloj());
    if (!r.ok || r.valor === null) this.conexion.set('desconocida');
    else this.conexion.set(r.valor === ESTADO_SIN_CONEXION ? 'sinConexion' : 'conectada');
  }

  protected escribir(evento: Event): void {
    this.nombre.set((evento.target as HTMLInputElement).value);
    this.errorNombre.set(null);
  }

  protected elegirTipo(evento: Event): void {
    this.tipo.set((evento.target as HTMLSelectElement).value);
    this.errorTipo.set(null);
  }

  protected async generar(): Promise<void> {
    if (!this.abierto() || this.enviando() || this.repetida()) return;
    if (this.conexion() === 'consultando') return;
    const nombre = this.nombre().trim();
    const tipo = this.tipo();
    const nombreMal = nombre.length < 1 || nombre.length > LARGO_MAXIMO_DEL_NOMBRE;
    const tipoMal = !(tipo in TIPOS_DE_PC);
    this.errorNombre.set(nombreMal ? MENSAJE_NOMBRE_DE_LA_PC : null);
    this.errorTipo.set(tipoMal ? MENSAJE_TIPO_DE_LA_PC : null);
    if (nombreMal || tipoMal) return this.enfocar(nombreMal ? '[data-nombre]' : '[data-tipo]');
    this.error.set(null);
    this.enviando.set(true);
    const apertura = this.apertura;
    const r = await this.servicio.alta(this.sucursalId(), { nombre, tipo }, this.clave);
    this.enviando.set(false);
    if (apertura !== this.apertura || !this.abierto()) return;
    if (r.ok) {
      const foco = this.focoPrevio;
      this.cerrarFormulario();
      this.dialogoCodigo().mostrar(
        r.valor,
        { dispositivoId: r.valor.dispositivoId, nombre, sucursalId: this.sucursalId() },
        foco,
      );
      return;
    }
    const e = r.error;
    if (e.codigo === CODIGO_ALTA_REPETIDA && e.dispositivoId) {
      this.repetida.set(e.dispositivoId);
      return this.fallar(e.mensaje);
    }
    if (e.codigo === CODIGO_NOMBRE_REPETIDO || e.codigo === CODIGO_DATOS_INVALIDOS) {
      this.errorNombre.set(e.campos?.['nombre'] ?? e.mensaje);
      if (e.campos?.['tipo']) this.errorTipo.set(e.campos['tipo']);
      return this.enfocar('[data-nombre]');
    }
    if (e.codigo === CODIGO_TIPO_NO_VALIDO) {
      this.errorTipo.set(e.campos?.['tipo'] ?? e.mensaje);
      return this.enfocar('[data-tipo]');
    }
    this.fallar(textoDeFalla(e));
  }

  /** Tras el 409: «Generar otro código» para la PC que ya se había dado de alta. */
  protected async otroCodigo(): Promise<void> {
    const dispositivoId = this.repetida();
    if (!dispositivoId || this.enviando()) return;
    this.enviando.set(true);
    this.error.set(null);
    const apertura = this.apertura;
    const foco = this.focoPrevio;
    const aviso = await this.dialogoCodigo().generarOtro(
      { dispositivoId, nombre: this.nombre().trim(), sucursalId: this.sucursalId() },
      foco,
    );
    this.enviando.set(false);
    if (apertura !== this.apertura || !this.abierto()) return;
    if (aviso) this.fallar(aviso.texto);
    else this.cerrarFormulario();
  }

  /** Esc, la X o «Cancelar»: se cierra sin enviar; la clave se descarta y el foco vuelve. */
  protected cancelar(): void {
    if (this.enviando()) return;
    this.cerrarFormulario();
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

  private cerrarFormulario(): void {
    this.abierto.set(false);
    this.apertura++;
    this.clave = '';
  }

  private fallar(texto: string): void {
    this.error.set(texto);
    this.enfocar('[data-error-alta]');
  }

  private enfocar(selector: string): void {
    setTimeout(() => this.anfitrion.nativeElement.querySelector<HTMLElement>(selector)?.focus());
  }
}
