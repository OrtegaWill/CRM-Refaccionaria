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
import { RouterLink } from '@angular/router';
import { formatearCantidad } from '@nucleo/comun/decimal';
import { formatearImporte } from '@nucleo/comun/importe';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { tienePermiso } from '@nucleo/sesion/permisos';
import type { ErrorDeApi } from '@nucleo/taller';
import { Aviso, Boton, Insignia } from '@ui';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { GRAVEDAD_TEXTO, estadoLegible, fechaCorta, fechaHora, tonoDeEstado } from './etiquetas';
import { porVencimiento } from './garantias-activas';
import { PERMISOS_TAL } from './permisos';
import { TAMANO_DE_EXPEDIENTE, TableroServicio } from './tablero.servicio';
import type { Expediente } from './tablero.tipos';

/**
 * Expediente de la unidad (SPEC-TAL-001 §6.1 punto 8): garantías (activas primero), recomendaciones pendientes y línea de
 * tiempo, en el orden del servidor. Sin `tal.orden.consultar_todas` no se pide. Con `enlaces` en falso (dentro de la
 * recepción) no ofrece navegar, para no perder lo capturado.
 */
@Component({
  selector: 'app-taller-expediente-contenido',
  imports: [Aviso, Boton, Insignia, PiePaginacion, RouterLink],
  template: `
    @if (!puede()) {
      <ui-aviso tono="peligro" data-sin-permiso>No tienes permiso para ver el expediente.</ui-aviso>
    } @else if (error(); as e) {
      <ui-aviso tono="peligro" data-error-expediente>
        {{ e.clase === 'no-existe' ? 'La unidad no existe en su empresa.' : e.mensaje }}
        <button uiBoton type="button" data-reintentar-expediente (click)="cargar()">
          Reintentar
        </button>
      </ui-aviso>
    } @else if (datos(); as d) {
      <div class="paso">
        <p data-unidad>
          <strong>{{ d.unidad.identificador }}</strong>
          @if (d.unidad.descripcion) {
            · {{ d.unidad.descripcion }}
          }
          · Propietario actual: {{ d.propietarioActual.nombre }}
          @if (d.unidad.lecturaUso !== null && d.unidad.lecturaUso !== undefined) {
            · Última lectura: {{ numero(d.unidad.lecturaUso) }} {{ d.unidad.medidaUso }}
          }
        </p>

        <section aria-label="Garantías" data-garantias>
          <h3>Garantías</h3>
          <ul class="lista">
            @for (g of garantias(); track g.id) {
              <li data-garantia>
                <strong>{{ g.descripcion }}</strong>
                <ui-insignia tono="neutra" [texto]="g.activa ? 'Activa' : 'No activa'" />
                · {{ g.tipo === 'manoObra' ? 'Mano de obra' : 'Refacción' }} · Orden {{ g.folio }}
                @if (g.vigenteHastaFecha) {
                  · hasta el {{ corta(g.vigenteHastaFecha) }}
                }
                @if (g.vigenteHastaUso !== undefined && g.vigenteHastaUso !== null) {
                  · hasta {{ numero(g.vigenteHastaUso) }} de uso
                }
                @if (g.condiciones) {
                  · {{ g.condiciones }}
                }
              </li>
            } @empty {
              <li data-sin-garantias>La unidad no tiene garantías activas.</li>
            }
          </ul>
        </section>

        <section aria-label="Recomendaciones pendientes" data-recomendaciones>
          <h3>Recomendaciones pendientes</h3>
          <ul class="lista">
            @for (r of d.recomendaciones; track r.hallazgoId) {
              <li data-recomendacion>
                <strong>{{ r.descripcion }}</strong>
                @if (r.gravedad) {
                  <ui-insignia tono="advertencia" [texto]="gravedad(r.gravedad)" />
                }
                · {{ fecha(r.fecha) }} · Orden
                @if (enlaces()) {
                  <a class="enlace-accion" [routerLink]="['/taller/ordenes', r.ordenId]">
                    {{ r.folio }}
                  </a>
                } @else {
                  {{ r.folio }}
                }
              </li>
            } @empty {
              <li data-sin-recomendaciones>No hay recomendaciones pendientes.</li>
            }
          </ul>
        </section>

        <section aria-label="Historial de órdenes" data-historial>
          <h3>Historial de órdenes</h3>
          <ol class="lista tarjetas">
            @for (o of d.ordenes.datos; track o.id) {
              <li class="tarjeta" data-orden>
                <p class="acciones">
                  @if (enlaces()) {
                    <a class="enlace-accion" [routerLink]="['/taller/ordenes', o.id]">
                      {{ o.folio }}
                    </a>
                  } @else {
                    <strong>{{ o.folio }}</strong>
                  }
                  <span>{{ fecha(o.fecha) }}</span>
                  <ui-insignia [tono]="tono(o.estado)" [texto]="estado(o.estado)" />
                </p>
                @if (o.estado === 'cancelada') {
                  <p data-motivo-cancelacion>Motivo de cancelación: {{ o.motivo }}</p>
                } @else {
                  @if (o.cliente) {
                    <p>{{ o.cliente.nombre }}</p>
                  }
                  @if (o.motivoIngreso) {
                    <p>Ingresó por: {{ o.motivoIngreso }}</p>
                  }
                  @if (o.lecturaUso !== undefined && o.lecturaUso !== null) {
                    <p>Lectura: {{ numero(o.lecturaUso) }} {{ d.unidad.medidaUso }}</p>
                  }
                  @if (o.trabajos?.length) {
                    <p>Trabajos:</p>
                    <ul>
                      @for (t of o.trabajos; track $index) {
                        <li>
                          {{ t.codigo }} · {{ t.descripcion }} · {{ numero(t.cantidad) }} ·
                          {{ estado(t.estado) }}
                        </li>
                      }
                    </ul>
                  }
                  @if (o.refacciones?.length) {
                    <p>Refacciones usadas:</p>
                    <ul>
                      @for (r of o.refacciones; track $index) {
                        <li>{{ r.codigo }} · {{ r.descripcion }} · {{ numero(r.cantidad) }}</li>
                      }
                    </ul>
                  }
                  @if (importes() && o.totalAutorizado !== undefined) {
                    <p data-total-autorizado>
                      Total autorizado:
                      <span class="importe">{{ importe(o.totalAutorizado) }}</span>
                    </p>
                  }
                }
              </li>
            } @empty {
              <li data-sin-ordenes>La unidad no tiene órdenes.</li>
            }
          </ol>
          <app-pie-paginacion
            [pagina]="pagina()"
            [total]="d.ordenes.total"
            [tamano]="tamano"
            [cargando]="cargando()"
            elementos="órdenes"
            (ir)="irA($event)"
          />
        </section>
      </div>
    } @else {
      <p data-cargando-expediente>Cargando el expediente…</p>
    }
  `,
  styleUrls: ['./estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ExpedienteContenido {
  readonly unidadId = input.required<string>();
  readonly enlaces = input(true);

  private readonly api = inject(TableroServicio);
  private readonly sesion = inject(SesionServicio);

  protected readonly puede = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_TAL.consultarTodas),
  );
  protected readonly importes = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_TAL.importes),
  );
  protected readonly datos = signal<Expediente | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly cargando = signal(false);
  protected readonly pagina = signal(1);
  protected readonly tamano = TAMANO_DE_EXPEDIENTE;
  protected readonly garantias = computed(() =>
    [...(this.datos()?.garantias ?? [])].sort(
      (a, b) => Number(b.activa) - Number(a.activa) || porVencimiento(a, b),
    ),
  );
  protected readonly estado = estadoLegible;
  protected readonly tono = tonoDeEstado;
  protected readonly fecha = fechaHora;
  protected readonly corta = fechaCorta;
  protected readonly numero = formatearCantidad;
  protected readonly importe = formatearImporte;
  protected readonly gravedad = (g: string) => GRAVEDAD_TEXTO[g] ?? g;

  private consulta = 0;

  constructor() {
    effect(() => {
      this.unidadId();
      if (this.puede())
        untracked(() => {
          this.datos.set(null);
          this.pagina.set(1);
          void this.cargar();
        });
    });
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.expediente(this.unidadId(), this.pagina());
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (r.ok) this.datos.set(r.valor);
    else this.error.set(r.error);
  }

  protected irA(p: number): void {
    this.pagina.set(p);
    void this.cargar();
  }
}
