import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import {
  AvisosServicio,
  ContadorDeAvisosServicio,
  type Aviso as AvisoDeCore,
  type ErrorDeApi,
} from '@nucleo/avisos';
import { claveNueva } from '@nucleo/idempotencia/idempotencia';
import { Aviso, Boton, Insignia, RefSuperposicion, type TonoInsignia } from '@ui';
import { RUTAS_DE_ENLACE, rutaDeEnlace } from './enlaces';

export const TAMANO_DE_BANDEJA = 20;

const SEVERIDAD: Record<string, { tono: TonoInsignia; texto: string }> = {
  critica: { tono: 'peligro', texto: 'Crítico' },
  advertencia: { tono: 'advertencia', texto: 'Advertencia' },
  informativa: { tono: 'informacion', texto: 'Informativo' },
};

/**
 * Bandeja de avisos (SPEC-CORE-003 §6.2-6.3). Panel lateral: lista paginada (más recientes primero, como la da el
 * servidor), «Marcar leído» por aviso, «Marcar todos como leídos» (el servidor no marca los críticos: aquí tampoco se
 * quitan) y enlace al origen. Abrir un aviso lo marca leído y navega; sin ruta conocida se muestra sin enlace. Todo se
 * hace con teclado: el foco queda dentro del panel, Esc cierra y devuelve el foco a la campana.
 */
@Component({
  selector: 'app-bandeja-de-avisos',
  imports: [Aviso, Boton, Insignia],
  template: `
    <section class="bandeja" aria-label="Avisos">
      <div class="acciones">
        <button
          uiBoton
          type="button"
          data-leer-todos
          [disabled]="enCurso() || sinLeerNoCriticos() === 0"
          (click)="leerTodos()"
        >
          Marcar todos como leídos
        </button>
      </div>
      @if (quedanCriticos()) {
        <ui-aviso tono="advertencia" data-criticos titulo="Quedan avisos críticos">
          Los avisos críticos no se marcan todos a la vez: ábrelos o márcalos uno por uno.
        </ui-aviso>
      }
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          <button uiBoton type="button" data-reintentar (click)="cargar(true)">Reintentar</button>
        </ui-aviso>
      }
      @if (cargando() && avisos().length === 0) {
        <p data-cargando role="status">Cargando avisos…</p>
      } @else if (avisos().length === 0 && !error()) {
        <p data-vacio role="status">No tienes avisos.</p>
      }
      <ul class="lista" aria-label="Lista de avisos">
        @for (a of avisos(); track a.id) {
          <li class="aviso" [attr.data-leido]="a.leido ? '' : null" data-aviso>
            <div class="encabezado">
              <ui-insignia [tono]="severidad(a).tono" [texto]="severidad(a).texto" />
              @if (!a.leido) {
                <strong data-sin-leer>Sin leer</strong>
              }
              <time [attr.datetime]="a.creadoEn">{{ fecha(a.creadoEn) }}</time>
            </div>
            <button type="button" class="abrir" data-abrir (click)="abrir(a)">
              <span class="titulo">{{ a.titulo }}</span>
              <span class="mensaje">{{ a.mensaje }}</span>
              @if (ruta(a)) {
                <span class="enlace">Ir al origen</span>
              }
            </button>
            @if (!a.leido) {
              <button
                uiBoton
                type="button"
                variante="fantasma"
                data-leer
                [disabled]="enCurso()"
                [attr.aria-label]="'Marcar leído: ' + a.titulo"
                (click)="marcar(a)"
              >
                Marcar leído
              </button>
            }
          </li>
        }
      </ul>
      @if (hayMas()) {
        <button uiBoton type="button" data-mas [disabled]="cargando()" (click)="cargar(false)">
          Ver más
        </button>
      }
    </section>
  `,
  styleUrl: './bandeja-de-avisos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class BandejaDeAvisos {
  private readonly api = inject(AvisosServicio);
  private readonly contador = inject(ContadorDeAvisosServicio);
  private readonly router = inject(Router);
  private readonly ref = inject<RefSuperposicion<void>>(RefSuperposicion);
  private readonly mapa = inject(RUTAS_DE_ENLACE);

  protected readonly avisos = signal<readonly AvisoDeCore[]>([]);
  protected readonly cargando = signal(false);
  protected readonly enCurso = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly total = signal(0);
  protected readonly quedanCriticos = signal(false);
  private pagina = 0;
  private lectura = 0;

  protected readonly hayMas = computed(() => this.avisos().length < this.total());
  protected readonly sinLeerNoCriticos = computed(
    () => this.avisos().filter((a) => !a.leido && a.severidad !== 'critica').length,
  );

  constructor() {
    void this.cargar(true);
  }

  protected severidad(a: AvisoDeCore) {
    return SEVERIDAD[a.severidad] ?? { tono: 'neutra' as TonoInsignia, texto: a.severidad };
  }
  protected ruta(a: AvisoDeCore): string | null {
    return rutaDeEnlace(a.enlace, this.mapa);
  }
  protected fecha(iso: string): string {
    const d = new Date(iso);
    return Number.isNaN(d.getTime())
      ? ''
      : d.toLocaleString('es-MX', { dateStyle: 'medium', timeStyle: 'short' });
  }

  /** `desdeCero` relee la primera página (al abrir, tras marcar o reintentar); si no, agrega la siguiente. */
  protected async cargar(desdeCero: boolean): Promise<void> {
    const mia = ++this.lectura;
    const hasta = desdeCero ? 1 : this.pagina + 1;
    this.cargando.set(true);
    const r = await this.api.listar({ pagina: hasta, tamano: TAMANO_DE_BANDEJA });
    if (mia !== this.lectura) return;
    this.cargando.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.error.set(null);
    this.pagina = hasta;
    this.total.set(r.valor.total);
    this.avisos.set(desdeCero ? r.valor.datos : [...this.avisos(), ...r.valor.datos]);
  }

  protected async marcar(a: AvisoDeCore): Promise<boolean> {
    if (this.enCurso()) return false;
    this.enCurso.set(true);
    const r = await this.api.marcarLeido(a.id, claveNueva());
    this.enCurso.set(false);
    // 404: el aviso ya no existe; se relee la lista y se avisa.
    if (!r.ok) {
      this.error.set(r.error);
      if (r.error.codigo === 'core.no_existe') void this.cargar(true);
      return false;
    }
    this.error.set(null);
    this.avisos.update((l) => l.map((x) => (x.id === a.id ? { ...x, leido: true } : x)));
    void this.contador.refrescar();
    return true;
  }

  protected async abrir(a: AvisoDeCore): Promise<void> {
    const destino = this.ruta(a);
    if (!a.leido && !(await this.marcar(a))) return;
    if (destino) {
      this.ref.cerrar();
      await this.router.navigateByUrl(destino);
    }
  }

  protected async leerTodos(): Promise<void> {
    if (this.enCurso()) return;
    this.enCurso.set(true);
    const r = await this.api.leerTodos(claveNueva());
    this.enCurso.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.error.set(null);
    await this.cargar(true);
    this.quedanCriticos.set(this.avisos().some((a) => !a.leido && a.severidad === 'critica'));
    void this.contador.refrescar();
  }
}
