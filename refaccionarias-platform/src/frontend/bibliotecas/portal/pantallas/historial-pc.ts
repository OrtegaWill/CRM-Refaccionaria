import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  effect,
  inject,
  input,
  output,
  signal,
  untracked,
} from '@angular/core';
import { formatearFechaHora } from '@nucleo/formato/formato';
import { Aviso } from '@ui/aviso/aviso';
import { Boton } from '@ui/boton/boton';
import { Esqueleto } from '@ui/esqueleto/esqueleto';
import { HistorialPcServicio } from '../historial-pc.servicio';
import { textoDeEvento, type EventoDeHistorial } from '../historial-pc.tipos';
import { ESTILOS_PORTAL } from './estilos';

/**
 * Historial de accesos de una PC (IT-698; SPEC-SYN-003 §6, F3): línea de tiempo, lo más reciente arriba, en un panel de
 * la misma pantalla. «Cargar más» mientras el servidor dé `siguiente`. Cambiar de PC descarta lo cargado y una respuesta
 * vieja no se pinta (solo vale la última lectura). Un error se dice por sección; nunca se muestra como historial vacío.
 * Al abrir, el foco va al panel; al cerrar, vuelve al elemento que lo tenía antes.
 */
@Component({
  selector: 'app-portal-historial-pc',
  imports: [Aviso, Boton, Esqueleto],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [
    ESTILOS_PORTAL,
    `
      .panel {
        display: flex;
        flex-direction: column;
        gap: var(--space-3);
        padding: var(--space-4);
        border: 1px solid var(--border);
        border-radius: var(--radius-md);
      }
      h2,
      p {
        margin: 0;
      }
      ol {
        list-style: none;
        margin: 0;
        padding: 0;
        display: flex;
        flex-direction: column;
        gap: var(--space-2);
      }
      li {
        display: flex;
        flex-wrap: wrap;
        gap: var(--space-1) var(--space-3);
        padding-bottom: var(--space-2);
        border-bottom: 1px solid var(--border);
        overflow-wrap: anywhere;
      }
      time {
        font-family: var(--font-mono);
      }
    `,
  ],
  template: `
    <section class="panel" aria-labelledby="portal-historial-titulo" data-historial>
      <h2 id="portal-historial-titulo" tabindex="-1" data-titulo>
        Historial de la PC {{ pcNombre() }}
      </h2>
      <p aria-live="polite" data-conteo>{{ conteo() }}</p>
      @if (error(); as texto) {
        <ui-aviso tono="peligro" data-error-historial>{{ texto }}</ui-aviso>
      }
      @if (cargando() && eventos().length === 0) {
        <ui-esqueleto texto="Cargando el historial" />
      } @else if (!error() && eventos().length === 0) {
        <p data-sin-historial>La PC no tiene accesos registrados.</p>
      } @else if (eventos().length > 0) {
        <ol aria-labelledby="portal-historial-titulo">
          @for (e of eventos(); track e.id) {
            <li data-evento>
              <time [attr.datetime]="e.ocurrio">{{ fecha(e.ocurrio) }}</time>
              <span>{{ texto(e) }}</span>
            </li>
          }
        </ol>
      }
      <div class="acciones">
        @if (siguiente()) {
          <button
            uiBoton
            type="button"
            data-cargar-mas
            [attr.aria-disabled]="cargando()"
            (click)="cargarMas()"
          >
            Cargar más
          </button>
        }
        <button uiBoton type="button" data-cerrar-historial (click)="cerrar()">
          Cerrar historial
        </button>
      </div>
    </section>
  `,
})
export class HistorialPc {
  readonly pcId = input.required<string>();
  readonly pcNombre = input.required<string>();
  readonly cerrado = output<void>();

  private readonly servicio = inject(HistorialPcServicio);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly fecha = formatearFechaHora;
  protected readonly texto = textoDeEvento;

  protected readonly eventos = signal<readonly EventoDeHistorial[]>([]);
  protected readonly siguiente = signal<string | null>(null);
  protected readonly cargando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly conteo = signal('');

  /** Solo la respuesta de la última lectura pedida se aplica. */
  private lectura = 0;
  private readonly focoPrevio: HTMLElement | null =
    this.anfitrion.nativeElement.ownerDocument.activeElement instanceof HTMLElement
      ? this.anfitrion.nativeElement.ownerDocument.activeElement
      : null;

  constructor() {
    let primera = true;
    effect(() => {
      const id = this.pcId();
      untracked(() => {
        this.eventos.set([]);
        this.siguiente.set(null);
        this.error.set(null);
        this.conteo.set('');
        void this.leer(id, null);
        if (primera) {
          primera = false;
          setTimeout(() =>
            this.anfitrion.nativeElement.querySelector<HTMLElement>('[data-titulo]')?.focus(),
          );
        }
      });
    });
    inject(DestroyRef).onDestroy(() => this.lectura++);
  }

  protected cargarMas(): void {
    const cursor = this.siguiente();
    if (this.cargando() || !cursor) return;
    void this.leer(this.pcId(), cursor);
  }

  protected cerrar(): void {
    this.cerrado.emit();
    const previo = this.focoPrevio;
    if (previo?.isConnected) setTimeout(() => previo.focus());
  }

  private async leer(pcId: string, cursor: string | null): Promise<void> {
    const lectura = ++this.lectura;
    this.cargando.set(true);
    const r = await this.servicio.pagina(pcId, cursor);
    if (lectura !== this.lectura) return;
    this.cargando.set(false);
    if (r.ok) {
      this.error.set(null);
      const todos = cursor ? [...this.eventos(), ...r.valor.elementos] : r.valor.elementos;
      this.eventos.set(todos);
      this.siguiente.set(r.valor.siguiente);
      this.conteo.set(
        todos.length === 0
          ? 'Sin eventos.'
          : `${todos.length} ${todos.length === 1 ? 'evento' : 'eventos'}${r.valor.siguiente ? ', hay más' : ''}.`,
      );
    } else {
      this.error.set(r.error.mensaje);
      this.conteo.set('');
    }
  }
}
