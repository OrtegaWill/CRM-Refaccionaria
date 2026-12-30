import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  output,
  signal,
  untracked,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { PendientesCrmServicio, type ErrorDeApi, type Tarea } from '@nucleo/crm';
import { moduloAdmitido } from '@nucleo/sesion/permisos';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { Aviso, Boton, Insignia } from '@ui';
import { SITUACION, fechaCorta } from './etiquetas';
import { puedeLeerCrm } from './permisos';

/**
 * «Mis pendientes» del inicio (SPEC-CRM-001 §6.1, punto 10), como componente independiente: los tres números, las
 * primeras cinco tareas y las cotizaciones por vencer; con `equipo`, «El equipo tiene N vencidas». Todo lo calcula el
 * servidor. Salida: `abrirTarea` para que el inicio abra el panel de la tarea (o navegue). Si falla, avisa y
 * «Reintentar»; nunca pinta ceros por un error. Sin permiso no se pinta nada.
 */
@Component({
  selector: 'app-mis-pendientes',
  imports: [Aviso, Boton, Insignia, RouterLink],
  template: `
    @if (puedeVer()) {
      <section class="tarjeta" aria-labelledby="titulo-pendientes">
        <h2 id="titulo-pendientes">Mis pendientes</h2>
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            <button uiBoton type="button" data-reintentar (click)="cargar()">Reintentar</button>
          </ui-aviso>
        } @else if (datos(); as d) {
          <dl class="resumen-lista" data-numeros>
            <div>
              <dt>Vencidas</dt>
              <dd data-vencidas>{{ d.vencidas }}</dd>
            </div>
            <div>
              <dt>Para hoy</dt>
              <dd data-hoy>{{ d.paraHoy }}</dd>
            </div>
            <div>
              <dt>Por vencer</dt>
              <dd data-por-vencer>{{ d.porVencer }}</dd>
            </div>
          </dl>
          @if (d.primeras.length === 0) {
            <p class="texto" data-vacio>No tiene tareas pendientes.</p>
          } @else {
            <ul class="lista" aria-label="Primeras tareas">
              @for (t of d.primeras; track t.id) {
                <li>
                  <button
                    uiBoton
                    type="button"
                    variante="fantasma"
                    data-tarea
                    (click)="abrirTarea.emit(t)"
                  >
                    {{ fechaCorta(t.fechaCompromiso) }} · {{ t.asunto }} · {{ t.tercero.nombre }}
                  </button>
                  @if (t.vencimiento; as v) {
                    <ui-insignia [tono]="situacion[v].tono" [texto]="situacion[v].texto" />
                  }
                </li>
              }
            </ul>
          }
          @for (doc of d.documentos; track doc.tipo) {
            @if (doc.porVencer > 0) {
              <p class="texto" data-documento>
                {{ doc.titulo }} por vencer: {{ doc.porVencer }}.
                <a routerLink="/seguimiento/cotizaciones" [queryParams]="{ tipo: doc.tipo }">Ver</a>
              </p>
            }
          }
          @if (d.equipo; as eq) {
            <p class="texto" data-equipo>El equipo tiene {{ eq.vencidas }} vencidas.</p>
          }
        } @else {
          <p class="texto" role="status" data-cargando>Cargando pendientes…</p>
        }
      </section>
    }
  `,
  styleUrls: ['../administracion/compartido/estilos.css', './estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MisPendientes {
  readonly abrirTarea = output<Tarea>();

  private readonly pendientes = inject(PendientesCrmServicio);
  private readonly sesion = inject(SesionServicio);
  protected readonly fechaCorta = fechaCorta;
  protected readonly situacion = SITUACION;
  // IT-1336, punto 2: con el cambio de contraseña obligatorio pendiente no se pinta (no dice «Cargando» sin cargar).
  protected readonly puedeVer = computed(
    () =>
      !this.sesion.debeCambiarContrasena() &&
      this.sesion.permisosListos() &&
      puedeLeerCrm(this.sesion.permisos()) &&
      moduloAdmitido(this.sesion.modulosDeLaPc(), 'crm'),
  );
  protected readonly datos = this.pendientes.datos;
  protected readonly error = signal<ErrorDeApi | null>(null);

  constructor() {
    effect(() => {
      // Con el cambio de contraseña obligatorio pendiente el servidor niega la consulta (IT-319): se espera a que termine.
      if (this.puedeVer() && !this.sesion.debeCambiarContrasena())
        untracked(() => void this.cargar());
    });
  }

  protected async cargar(): Promise<void> {
    this.error.set(null);
    const e = await this.pendientes.refrescar();
    // Con un dato viejo se sigue mostrando; sin ninguno, el error (nunca ceros).
    this.error.set(this.pendientes.datos() ? null : e);
  }
}
