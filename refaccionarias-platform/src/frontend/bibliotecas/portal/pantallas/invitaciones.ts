import { ChangeDetectionStrategy, Component, ElementRef, inject, signal } from '@angular/core';
import { formatearFechaHora } from '@nucleo/formato/formato';
import { Aviso } from '@ui/aviso/aviso';
import { Boton } from '@ui/boton/boton';
import { EstadoVacio } from '@ui/estado-vacio/estado-vacio';
import { Esqueleto } from '@ui/esqueleto/esqueleto';
import { Insignia } from '@ui/insignia/insignia';
import type { TonoInsignia } from '@ui/insignia/insignia';
import { InvitacionesServicio } from '../invitaciones.servicio';
import type { EstadoDeInvitacion, Invitacion } from '../invitaciones.tipos';
import {
  CODIGO_SESION_CONFIRMAR,
  ESTADOS_DE_INVITACION,
  MENSAJE_CANCELAR_INVITACION_CANCELADO,
} from '../portal.mensajes';
import { ESTILOS_PORTAL } from './estilos';

const TAMANO = 25;
const TONOS: Readonly<Record<EstadoDeInvitacion, TonoInsignia>> = {
  pendiente: 'informacion',
  usada: 'correcto',
  vencida: 'neutra',
};

/**
 * Invitaciones de la organización (IT-915; SPEC-SYN-003 §6, contrato de IT-804; `core.usuario.administrar`). La lista nunca
 * trae ni pide el código. Solo las pendientes se pueden cancelar, y siempre tras confirmar en pantalla; el segundo factor lo
 * pide el interceptor (si se cancela, no se cancela la invitación).
 */
@Component({
  selector: 'app-portal-invitaciones',
  imports: [Aviso, Boton, EstadoVacio, Esqueleto, Insignia],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [
    ESTILOS_PORTAL,
    `
      .ancha {
        max-width: 60rem;
      }
      .paginas {
        display: flex;
        align-items: center;
        gap: var(--space-3);
      }
    `,
  ],
  template: `
    <section class="tarjeta ancha" aria-labelledby="portal-invitaciones">
      <h1 id="portal-invitaciones">Invitaciones</h1>
      @if (aviso(); as a) {
        <ui-aviso [tono]="a.tono" data-aviso>{{ a.texto }}</ui-aviso>
      }
      @if (porCancelar(); as i) {
        <div
          role="alertdialog"
          aria-labelledby="portal-cancelar-invitacion"
          class="tarjeta"
          data-confirmar-cancelar
          (keydown.escape)="noCancelar()"
        >
          <h2 id="portal-cancelar-invitacion">¿Cancelar la invitación de {{ i.correo }}?</h2>
          <p>La persona ya no podrá usar el código que recibió.</p>
          <div class="acciones">
            <button uiBoton type="button" variante="destructivo" (click)="cancelar(i)">
              Sí, cancelar
            </button>
            <button uiBoton type="button" data-no-cancelar (click)="noCancelar()">
              No cancelar
            </button>
          </div>
        </div>
      }
      <div class="acciones">
        <label for="portal-filtro-invitacion">Estado</label>
        <select id="portal-filtro-invitacion" (change)="filtrar($event)">
          <option value="" [selected]="!estado()">Todas</option>
          @for (e of estados; track e) {
            <option [value]="e" [selected]="estado() === e">{{ nombres[e] }}</option>
          }
        </select>
      </div>
      @if (cargando()) {
        <ui-esqueleto texto="Cargando invitaciones" />
      } @else if (error(); as texto) {
        <ui-estado-vacio
          variante="error"
          titulo="No se pudieron cargar las invitaciones"
          [descripcion]="texto"
        >
          <button uiBoton accion type="button" (click)="cargar()">Reintentar</button>
        </ui-estado-vacio>
      } @else if (invitaciones().length === 0) {
        <ui-estado-vacio titulo="No hay invitaciones">
          <button uiBoton accion type="button" (click)="cargar()">Actualizar</button>
        </ui-estado-vacio>
      } @else {
        <table aria-label="Invitaciones" data-tabla>
          <thead>
            <tr>
              <th scope="col">Correo</th>
              <th scope="col">Tipo</th>
              <th scope="col">Estado</th>
              <th scope="col">Vence</th>
              <th scope="col">Invitó</th>
              <th scope="col">Acción</th>
            </tr>
          </thead>
          <tbody>
            @for (i of invitaciones(); track i.id) {
              <tr data-invitacion>
                <td>{{ i.correo }}</td>
                <td>{{ i.tipo }}</td>
                <td><ui-insignia [tono]="tono(i.estado)" [texto]="nombre(i.estado)" /></td>
                <td>{{ fecha(i.venceEn) }}</td>
                <td>{{ i.invitadoPor ?? '—' }}</td>
                <td>
                  <button
                    uiBoton
                    type="button"
                    variante="destructivo"
                    data-cancelar
                    [disabled]="i.estado !== 'pendiente' || cancelando() === i.id"
                    [attr.aria-label]="'Cancelar la invitación de ' + i.correo"
                    (click)="pedirCancelar(i, $event)"
                  >
                    Cancelar
                  </button>
                </td>
              </tr>
            }
          </tbody>
        </table>
        <nav class="paginas" aria-label="Páginas de invitaciones">
          <button
            uiBoton
            type="button"
            data-anterior
            [disabled]="pagina() <= 1"
            (click)="irA(pagina() - 1)"
          >
            Anterior
          </button>
          <span>Página {{ pagina() }} de {{ paginas() }}</span>
          <button
            uiBoton
            type="button"
            data-siguiente
            [disabled]="pagina() >= paginas()"
            (click)="irA(pagina() + 1)"
          >
            Siguiente
          </button>
        </nav>
      }
    </section>
  `,
})
export class InvitacionesDelPortal {
  private readonly servicio = inject(InvitacionesServicio);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  private focoPrevio: HTMLElement | null = null;
  protected readonly estados: readonly EstadoDeInvitacion[] = ['pendiente', 'usada', 'vencida'];
  protected readonly nombres = ESTADOS_DE_INVITACION;
  protected readonly fecha = formatearFechaHora;
  protected readonly invitaciones = signal<readonly Invitacion[]>([]);
  protected readonly cargando = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly aviso = signal<{ tono: 'correcto' | 'peligro'; texto: string } | null>(null);
  protected readonly porCancelar = signal<Invitacion | null>(null);
  protected readonly cancelando = signal<string | null>(null);
  protected readonly estado = signal<EstadoDeInvitacion | ''>('');
  protected readonly pagina = signal(1);
  protected readonly paginas = signal(1);

  constructor() {
    void this.cargar();
  }

  protected tono(e: EstadoDeInvitacion): TonoInsignia {
    return TONOS[e] ?? 'neutra';
  }

  protected nombre(e: string): string {
    return ESTADOS_DE_INVITACION[e] ?? e;
  }

  protected async cargar(): Promise<void> {
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.servicio.listar({
      estado: this.estado(),
      pagina: this.pagina(),
      tamano: TAMANO,
    });
    this.cargando.set(false);
    if (r.ok) {
      this.invitaciones.set(r.valor.datos);
      this.paginas.set(Math.max(1, Math.ceil(r.valor.total / (r.valor.tamano || TAMANO))));
    } else {
      this.invitaciones.set([]);
      this.error.set(r.error.mensaje);
    }
  }

  protected filtrar(evento: Event): void {
    this.estado.set((evento.target as HTMLSelectElement).value as EstadoDeInvitacion | '');
    this.pagina.set(1);
    void this.cargar();
  }

  protected irA(pagina: number): void {
    this.pagina.set(Math.max(1, pagina));
    void this.cargar();
  }

  protected pedirCancelar(i: Invitacion, evento: Event): void {
    if (i.estado !== 'pendiente') return;
    this.focoPrevio = evento.currentTarget instanceof HTMLElement ? evento.currentTarget : null;
    this.aviso.set(null);
    this.porCancelar.set(i);
    setTimeout(() =>
      this.anfitrion.nativeElement.querySelector<HTMLElement>('[data-no-cancelar]')?.focus(),
    );
  }

  protected noCancelar(): void {
    this.porCancelar.set(null);
    const previo = this.focoPrevio;
    this.focoPrevio = null;
    if (previo?.isConnected) setTimeout(() => previo.focus());
  }

  /** Solo desde la confirmación en pantalla; el segundo factor lo pide el interceptor. */
  protected async cancelar(i: Invitacion): Promise<void> {
    if (this.porCancelar()?.id !== i.id || this.cancelando()) return;
    this.porCancelar.set(null);
    this.cancelando.set(i.id);
    const r = await this.servicio.cancelar(i.id);
    this.cancelando.set(null);
    if (r.ok)
      this.aviso.set({ tono: 'correcto', texto: `Se canceló la invitación de ${i.correo}.` });
    else
      this.aviso.set({
        tono: 'peligro',
        texto:
          r.error.codigo === CODIGO_SESION_CONFIRMAR
            ? MENSAJE_CANCELAR_INVITACION_CANCELADO
            : r.error.mensaje,
      });
    const previo = this.focoPrevio;
    this.focoPrevio = null;
    if (!r.ok && r.error.codigo === CODIGO_SESION_CONFIRMAR) {
      if (previo?.isConnected) setTimeout(() => previo.focus());
      return;
    }
    // 409 usada, 404 o éxito: la lista cambió; se relee.
    await this.cargar();
    if (previo?.isConnected) setTimeout(() => previo.focus());
  }
}
