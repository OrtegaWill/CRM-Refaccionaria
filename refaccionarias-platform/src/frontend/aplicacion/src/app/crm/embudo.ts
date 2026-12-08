import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { Router } from '@angular/router';
import { CrmServicio, type Embudo, type ErrorDeApi, type TotalDeEmbudo } from '@nucleo/crm';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { tienePermiso } from '@nucleo/sesion/permisos';
import { Aviso, Boton, EstadoVacio } from '@ui';
import { PERMISOS_CRM, puedeVerElEmbudo } from './permisos';

/** Importes del embudo: exactos hasta cuatro decimales (el redondeo del ponderado está pendiente de dato). */
export const importeDeEmbudo = (monto: number, moneda: string): string =>
  `${new Intl.NumberFormat('es-MX', { minimumFractionDigits: 2, maximumFractionDigits: 4 }).format(monto)} ${moneda}`;

/**
 * Embudo (SPEC-CRM-002 §6 punto 5; FR-CRM-011; AC-CRM-06; US-CRM-011): una tarjeta por etapa abierta y, dentro, una línea por
 * moneda. Las monedas no se suman ni se convierten: no hay total general. El valor ponderado es una estimación y va
 * rotulado con el texto que da el servidor. El servidor decide lo que se ve (lo propio; con `consultar_todas`, la sucursal).
 */
@Component({
  selector: 'app-crm-embudo',
  imports: [Aviso, Boton, EstadoVacio],
  template: `
    <section class="pagina" aria-labelledby="titulo-embudo">
      <header class="encabezado">
        <h2 id="titulo-embudo">Embudo</h2>
      </header>

      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para ver el embudo">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          <button uiBoton type="button" data-reintentar (click)="cargar()">Reintentar</button>
        </ui-aviso>
      } @else if (cargando() && !datos()) {
        <p class="texto" role="status" data-cargando>Cargando el embudo…</p>
      } @else if (datos(); as d) {
        @if (d.etapas.length === 0) {
          @if (puedeConfigurar()) {
            <ui-estado-vacio titulo="Aún no hay etapas en el embudo">
              <button uiBoton accion type="button" data-configurar (click)="irAEtapas()">
                Configurar las etapas
              </button>
            </ui-estado-vacio>
          } @else {
            <p class="texto" data-sin-etapas>
              Aún no hay etapas en el embudo. Pide a quien administra la empresa que las configure.
            </p>
          }
        } @else {
          <p class="texto" data-rotulo>{{ d.rotuloDelPonderado }}</p>
          <div class="tarjetas">
            @for (e of d.etapas; track e.etapa.id) {
              <article class="tarjeta" [attr.aria-labelledby]="'etapa-' + e.etapa.id" data-etapa>
                <h3 [id]="'etapa-' + e.etapa.id">{{ e.etapa.nombre }}</h3>
                @if (e.totales.length === 0) {
                  <span class="texto" data-sin-oportunidades>Sin oportunidades abiertas.</span>
                } @else {
                  <ul class="linea">
                    @for (t of e.totales; track t.moneda) {
                      <li data-moneda>
                        <strong>{{ t.moneda }}</strong>
                        <span>{{ cuenta(t) }}</span>
                        <span>Monto estimado: {{ importe(t.montoEstimado, t.moneda) }}</span>
                        <span> Ponderado (estimación): {{ importe(t.ponderado, t.moneda) }} </span>
                      </li>
                    }
                  </ul>
                }
              </article>
            }
          </div>
        }
      }
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', './estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class EmbudoDeOportunidades {
  private readonly api = inject(CrmServicio);
  private readonly router = inject(Router);
  private readonly sesion = inject(SesionServicio);

  protected readonly importe = importeDeEmbudo;
  protected readonly sinPermiso = computed(
    () => this.sesion.permisosListos() && !puedeVerElEmbudo(this.sesion.permisos()),
  );
  private readonly puedeVer = computed(
    () => this.sesion.permisosListos() && puedeVerElEmbudo(this.sesion.permisos()),
  );
  protected readonly puedeConfigurar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_CRM.administrarEtapas),
  );
  protected readonly datos = signal<Embudo | null>(null);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  private consulta = 0;

  constructor() {
    effect(() => {
      // Con el cambio de contraseña obligatorio pendiente el servidor niega las consultas: se espera.
      if (this.puedeVer() && !this.sesion.debeCambiarContrasena())
        untracked(() => void this.cargar());
    });
  }

  protected cuenta(t: TotalDeEmbudo): string {
    return t.oportunidades === 1 ? '1 oportunidad' : `${t.oportunidades} oportunidades`;
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.obtenerEmbudo();
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (r.ok) this.datos.set(r.valor);
    else {
      // Un error nunca se pinta como embudo vacío.
      this.datos.set(null);
      this.error.set(r.error);
    }
  }

  protected irAEtapas(): void {
    void this.router.navigateByUrl('/seguimiento/etapas');
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
