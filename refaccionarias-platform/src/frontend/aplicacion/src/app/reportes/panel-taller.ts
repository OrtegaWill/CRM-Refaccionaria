import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { ATAJOS, ReportesServicio, periodoDe } from '@nucleo/reportes';
import type { AtajoDePeriodo, IndicadoresDelTaller } from '@nucleo/reportes';
import { Aviso, Boton, Campo, EstadoVacio, Esqueleto } from '@ui';
import { estadoLegible } from '../taller/etiquetas';
import { fechaCorta, formatearValor } from './formato';

const FECHA = /^\d{4}-\d{2}-\d{2}$/;

/**
 * Indicadores del taller en `/reportes` (IT-581; SPEC-TAL-005 §5.2 y §7, US-REP-005, CP-REP-54). Solo lectura: no suma ni
 * calcula nada de lo que manda el servidor. «Hoy» y los atajos salen del `hoy` del servidor. Sin el módulo `tal`
 * (403 `core.modulo.deshabilitado`) no se muestra.
 */
@Component({
  selector: 'app-panel-taller',
  imports: [Aviso, Boton, Campo, EstadoVacio, Esqueleto],
  template: `
    @if (!oculto()) {
      <section class="grupo" aria-labelledby="titulo-taller" data-panel-taller>
        <h3 id="titulo-taller">Indicadores del taller</h3>
        @if (datos(); as d) {
          <form class="filtros" (submit)="alEnviar($event)">
            <ui-campo
              etiqueta="Desde"
              marcador="AAAA-MM-DD"
              [valor]="desde()"
              (valorChange)="desde.set($event)"
            />
            <ui-campo
              etiqueta="Hasta"
              marcador="AAAA-MM-DD"
              [valor]="hasta()"
              (valorChange)="hasta.set($event)"
            />
            <span class="atajos" role="group" aria-label="Periodos rápidos del taller">
              @for (a of atajos; track a.valor) {
                <button uiBoton type="button" [attr.data-atajo]="a.valor" (click)="atajo(a.valor)">
                  {{ a.etiqueta }}
                </button>
              }
            </span>
            <button uiBoton type="submit" data-consultar-taller [disabled]="cargando()">
              Consultar
            </button>
          </form>
        }
        @if (errorDeFiltros(); as e) {
          <ui-aviso tono="advertencia" data-error-filtros>{{ e }}</ui-aviso>
        }
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error-taller>
            {{ e }}
            @if (!sinPermiso()) {
              <button uiBoton type="button" (click)="cargar()">Reintentar</button>
            }
          </ui-aviso>
        }
        <p class="estado-filtros" role="status" aria-live="polite">
          @if (cargando()) {
            Consultando…
          } @else if (datos(); as d) {
            Del {{ corta(d.periodo.desde) }} al {{ corta(d.periodo.hasta) }}
          }
        </p>
        @if (cargando() && !datos()) {
          <ui-esqueleto tipo="lineas" [cantidad]="4" texto="Cargando indicadores del taller" />
        } @else if (datos(); as d) {
          @for (a of d.avisos; track a.codigo) {
            <ui-aviso tono="advertencia" data-aviso>{{ a.mensaje }}</ui-aviso>
          }
          @if (vacio()) {
            <ui-estado-vacio
              titulo="Sin datos del taller"
              descripcion="No hay órdenes abiertas ni actividad en el periodo."
              data-taller-vacio
            >
              <button uiBoton accion type="button" (click)="cargar()">Actualizar</button>
            </ui-estado-vacio>
          } @else {
            <div class="tarjetas" [class.atenuada]="cargando()">
              <article class="tarjeta" data-indicador="abiertas">
                <strong>Órdenes abiertas</strong>
                <span>Al momento</span>
                <ul class="lista">
                  @for (o of d.abiertas; track o.estado) {
                    <li>{{ estado(o.estado) }}: {{ entero(o.total) }}</li>
                  } @empty {
                    <li>Ninguna</li>
                  }
                </ul>
              </article>
              <article class="tarjeta" data-indicador="terminadas">
                <strong>Órdenes terminadas</strong>
                <span>En el periodo</span>
                <p class="cifra">{{ entero(d.terminadas) }}</p>
              </article>
              <article class="tarjeta" data-indicador="cumplimiento">
                <strong>Cumplimiento de fecha prometida</strong>
                <span>En el periodo</span>
                <p class="cifra">{{ razon() }}</p>
                @if (d.cumplimiento.razon !== null) {
                  <p>{{ d.cumplimiento.numerador }} de {{ d.cumplimiento.denominador }} a tiempo</p>
                }
              </article>
              <article class="tarjeta" data-indicador="pendientes">
                <strong>Presupuestos sin respuesta</strong>
                <span>Al momento</span>
                <p class="cifra">{{ entero(d.pendientes.numero) }}</p>
                @if (d.pendientes.importe !== undefined) {
                  <p>{{ importe(d.pendientes.importe) }} {{ d.moneda }}</p>
                }
                <ul class="lista">
                  @for (p of d.pendientes.elementos; track p.presupuestoId) {
                    <li>
                      {{ p.folio }} · {{ p.cliente }} · {{ p.dias }}
                      {{ p.dias === 1 ? 'día' : 'días' }}
                      @if (p.importe !== undefined) {
                        · {{ importe(p.importe) }} {{ p.moneda }}
                      }
                    </li>
                  }
                </ul>
              </article>
            </div>
          }
        }
      </section>
    }
  `,
  styleUrls: ['./estilos.css', './panel-taller.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PanelTaller {
  private readonly api = inject(ReportesServicio);
  private numero = 0;

  protected readonly atajos = ATAJOS;
  protected readonly corta = fechaCorta;
  protected readonly estado = estadoLegible;
  protected readonly datos = signal<IndicadoresDelTaller | null>(null);
  protected readonly cargando = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly sinPermiso = signal(false);
  protected readonly oculto = signal(false);
  protected readonly desde = signal('');
  protected readonly hasta = signal('');
  protected readonly errorDeFiltros = signal<string | null>(null);

  protected readonly vacio = computed(() => {
    const d = this.datos();
    return (
      d !== null &&
      d.abiertas.length === 0 &&
      d.terminadas === 0 &&
      d.pendientes.numero === 0 &&
      d.cumplimiento.denominador === 0
    );
  });

  /** Sin denominador no hay razón: «Sin datos», nunca 0 %. */
  protected readonly razon = computed(() => {
    const r = this.datos()?.cumplimiento.razon;
    return r === null || r === undefined ? 'Sin datos' : formatearValor('porcentaje', r * 100);
  });

  constructor() {
    void this.cargar();
  }

  protected entero(n: number): string {
    return formatearValor('entero', n);
  }

  protected importe(n: number): string {
    return formatearValor('importe', n);
  }

  protected atajo(a: AtajoDePeriodo): void {
    const hoy = this.datos()?.hoy;
    if (!hoy) return;
    const p = periodoDe(a, hoy);
    this.desde.set(p.desde);
    this.hasta.set(p.hasta);
  }

  protected alEnviar(e: Event): void {
    e.preventDefault();
    if (!FECHA.test(this.desde()) || !FECHA.test(this.hasta())) {
      this.errorDeFiltros.set('Escriba las dos fechas como AAAA-MM-DD.');
      return;
    }
    this.errorDeFiltros.set(null);
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    const numero = ++this.numero;
    this.cargando.set(true);
    this.error.set(null);
    const periodo =
      this.datos() === null ? undefined : { desde: this.desde(), hasta: this.hasta() };
    const r = await this.api.taller(periodo);
    if (numero !== this.numero) return;
    this.cargando.set(false);
    if (r.ok) {
      this.datos.set(r.valor);
      this.desde.set(r.valor.periodo.desde);
      this.hasta.set(r.valor.periodo.hasta);
      return;
    }
    if (r.error.codigo === 'core.modulo.deshabilitado') {
      this.oculto.set(true);
      return;
    }
    this.sinPermiso.set(r.error.codigo === 'core.permiso.denegado');
    this.error.set(r.error.mensaje);
  }
}
