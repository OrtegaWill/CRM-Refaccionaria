import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  signal,
  untracked,
} from '@angular/core';
import { formatearCantidad } from '@nucleo/comun/decimal';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { tienePermiso } from '@nucleo/sesion/permisos';
import { Aviso, Boton } from '@ui';
import { fechaCorta } from './etiquetas';
import { GarantiasServicio } from './garantias.servicio';
import type { GarantiaConsultada, PaginaDeGarantias } from './garantias.tipos';
import { PERMISOS_TAL } from './permisos';

/** Primero la que vence antes; las que solo vencen por uso, al final. */
export const porVencimiento = (a: GarantiaConsultada, b: GarantiaConsultada): number =>
  (a.vigenteHastaFecha ?? '9999').localeCompare(b.vigenteHastaFecha ?? '9999') ||
  (a.vigenteHastaUso ?? Infinity) - (b.vigenteHastaUso ?? Infinity);

/**
 * Garantías activas de la unidad, en la recepción y en la ficha (SPEC-TAL-004 §6.1 punto 10). Sin
 * `tal.orden.consultar_todas` no se muestra ni se pide.
 */
@Component({
  selector: 'app-taller-garantias-activas',
  imports: [Aviso, Boton],
  template: `
    @if (puede()) {
      <section aria-label="Garantías activas de la unidad" data-garantias-activas>
        <h3>Garantías activas</h3>
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error-garantias>
            {{ e }}
            <button uiBoton type="button" data-reintentar-garantias (click)="cargar()">
              Reintentar
            </button>
          </ui-aviso>
        } @else if (datos(); as d) {
          @if (lista().length) {
            <ul class="lista">
              @for (g of lista(); track g.id) {
                <li data-garantia-activa>
                  <strong>{{ g.descripcion }}</strong>
                  · {{ g.tipo === 'manoObra' ? 'Mano de obra' : 'Refacción' }} · Orden
                  {{ g.folio }}
                  @if (g.vigenteHastaFecha) {
                    · hasta el {{ fecha(g.vigenteHastaFecha) }}
                  }
                  @if (g.vigenteHastaUso !== undefined) {
                    · hasta {{ numero(g.vigenteHastaUso) }} de uso
                  }
                  @if (g.condiciones) {
                    · {{ g.condiciones }}
                  }
                </li>
              }
            </ul>
            @if (d.total > lista().length) {
              <p data-hay-mas>Hay {{ d.total - lista().length }} más sin mostrar.</p>
            }
          } @else {
            <p data-sin-garantias-activas>La unidad no tiene garantías activas.</p>
          }
        } @else {
          <p data-cargando-garantias>Cargando las garantías…</p>
        }
      </section>
    }
  `,
  styleUrls: ['./estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class GarantiasActivas {
  readonly unidadId = input.required<string>();
  /** Cambia cuando la orden cambia de estado: al entregar nacen garantías. */
  readonly recarga = input<string>('');

  private readonly api = inject(GarantiasServicio);
  private readonly sesion = inject(SesionServicio);
  protected readonly puede = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_TAL.consultarTodas),
  );
  protected readonly datos = signal<PaginaDeGarantias | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly lista = computed(() => [...(this.datos()?.datos ?? [])].sort(porVencimiento));
  protected readonly fecha = fechaCorta;
  protected readonly numero = formatearCantidad;
  private consulta = 0;

  constructor() {
    effect(() => {
      this.unidadId();
      this.recarga();
      if (this.puede()) untracked(() => void this.cargar());
    });
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.datos.set(null);
    this.error.set(null);
    const r = await this.api.activas(this.unidadId());
    if (mia !== this.consulta) return;
    if (r.ok) this.datos.set(r.valor);
    else this.error.set(r.error.mensaje);
  }
}
