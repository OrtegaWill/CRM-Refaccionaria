import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { formatearFechaHora } from '@nucleo';
import type { ErrorUi } from '@nucleo/administracion';
import { Autorizacion, AutorizacionesServicio, IntentoLogico } from '@nucleo/control';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  Insignia,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { textoDeSolicitud } from '../compartido/acciones';
import {
  ETIQUETA_ESTADO_AUTORIZACION,
  TONO_ESTADO_AUTORIZACION,
  textoDeValorConUnidad,
} from '../compartido/etiquetas';

/**
 * Detalle de una solicitud de autorización (IT-020, alcance 2): sus datos y, si está pendiente,
 * aprobar o rechazar con la sesión de quien la abre (sin credenciales, SPEC-CORE-002 §5.1). Rechazar
 * exige motivo; aprobar lo pide si la solicitud ya trae uno que confirmar. Un 409 (ya resuelta,
 * vencida o usada) dice qué pasó y se recarga la solicitud. El panel se cierra con `true` si algo cambió.
 */
@Component({
  selector: 'app-autorizacion-detalle',
  imports: [Aviso, Boton, Campo, Insignia],
  template: `
    <div class="formulario">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          @if (e.clase === 'conflicto' || e.clase === 'no-existe') {
            <button uiBoton type="button" data-recargar [disabled]="ocupado()" (click)="recargar()">
              Actualizar
            </button>
          }
        </ui-aviso>
      }
      <div class="fila-datos">
        <ui-insignia [tono]="tono()" [texto]="etiquetaEstado()" />
        @if (a().autoautorizada) {
          <ui-insignia tono="advertencia" texto="Autoautorizada" />
        }
      </div>
      <dl class="datos" data-datos>
        <div>
          <dt>Acción</dt>
          <dd data-accion>{{ accionEnPalabras() }}</dd>
        </div>
        @for (d of a().detalles ?? []; track $index) {
          <div data-detalle>
            <dt>{{ d.etiqueta }}</dt>
            <dd>{{ d.valor }}</dd>
          </div>
        }
        <div>
          <dt>Valor solicitado</dt>
          <dd>{{ valor() }}</dd>
        </div>
        <div>
          <dt>Solicitante</dt>
          <dd>{{ a().solicitante.nombre }}</dd>
        </div>
        <div>
          <dt>Solicitada</dt>
          <dd>{{ solicitada() }}</dd>
        </div>
        <div>
          <dt>Vence</dt>
          <dd>{{ vence() }}</dd>
        </div>
        @if (a().motivo) {
          <div>
            <dt>Motivo</dt>
            <dd>{{ a().motivo }}</dd>
          </div>
        }
        @if (a().autorizador; as persona) {
          <div>
            <dt>Resuelta por</dt>
            <dd>{{ persona.nombre }}</dd>
          </div>
        }
        @if (a().resueltaEn) {
          <div>
            <dt>Resuelta</dt>
            <dd>{{ resuelta() }}</dd>
          </div>
        }
      </dl>

      @if (pendiente()) {
        <form class="formulario" novalidate (submit)="$event.preventDefault()">
          <ui-campo [etiqueta]="etiquetaMotivo()" [(valor)]="motivo" [error]="errorMotivo()" />
          <div class="acciones">
            <button uiBoton type="button" variante="fantasma" (click)="cerrar()">Cerrar</button>
            <button
              uiBoton
              type="button"
              variante="destructivo"
              data-rechazar
              [disabled]="ocupado()"
              (click)="resolver('rechazar')"
            >
              Rechazar
            </button>
            <button
              uiBoton
              type="button"
              variante="primario"
              data-aprobar
              [disabled]="ocupado()"
              (click)="resolver('aprobar')"
            >
              Aprobar
            </button>
          </div>
        </form>
      } @else {
        <div class="acciones">
          <button uiBoton type="button" (click)="cerrar()">Cerrar</button>
        </div>
      }
    </div>
  `,
  styleUrls: ['../compartido/estilos.css', '../compartido/estilos-control.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AutorizacionDetalle {
  private readonly api = inject(AutorizacionesServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  protected readonly a = signal<Autorizacion>(inject(DATOS_SUPERPOSICION) as Autorizacion);
  private readonly intento = new IntentoLogico();
  private cambio = false;

  protected readonly motivo = signal('');
  protected readonly errorMotivo = signal<string | null>(null);
  protected readonly error = signal<ErrorUi | null>(null);
  protected readonly ocupado = signal(false);

  protected readonly accionEnPalabras = computed(() => textoDeSolicitud(this.a()));
  protected readonly etiquetaMotivo = computed(() =>
    this.a().motivoRequerido ? 'Motivo (obligatorio)' : 'Motivo',
  );
  protected readonly pendiente = computed(() => this.a().estado === 'pendiente');
  protected readonly etiquetaEstado = computed(() => ETIQUETA_ESTADO_AUTORIZACION[this.a().estado]);
  protected readonly tono = computed(() => TONO_ESTADO_AUTORIZACION[this.a().estado]);
  protected readonly valor = computed(() =>
    textoDeValorConUnidad(this.a().valorSolicitado, this.a().unidad),
  );
  protected readonly solicitada = computed(() => formatearFechaHora(this.a().solicitadaEn));
  protected readonly vence = computed(() => formatearFechaHora(this.a().venceEn));
  protected readonly resuelta = computed(() => {
    const t = this.a().resueltaEn;
    return t ? formatearFechaHora(t) : '';
  });

  protected cerrar(): void {
    this.ref.cerrar(this.cambio);
  }

  protected async resolver(accion: 'aprobar' | 'rechazar'): Promise<void> {
    if (this.ocupado() || !this.pendiente()) return;
    const motivo = this.motivo().trim();
    this.error.set(null);
    if (accion === 'rechazar' && !motivo) {
      this.errorMotivo.set('Escribe el motivo del rechazo.');
      return;
    }
    if (accion === 'aprobar' && this.a().motivoRequerido && !motivo) {
      this.errorMotivo.set('Escribe el motivo de la autorización.');
      return;
    }
    this.errorMotivo.set(null);
    const cuerpo = motivo ? { motivo } : {};
    this.ocupado.set(true);
    const r = await this.intento.ejecutar({ accion, ...cuerpo }, (clave) =>
      accion === 'aprobar'
        ? this.api.aprobar(this.a().id, cuerpo, clave)
        : this.api.rechazar(this.a().id, cuerpo, clave),
    );
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.cambio = true;
    this.a.set(r.valor);
    this.notificaciones.mostrar(
      accion === 'aprobar' ? 'Solicitud aprobada' : 'Solicitud rechazada',
    );
  }

  /** Tras un 409: vuelve a leer la solicitud y muestra su estado vigente. */
  protected async recargar(): Promise<void> {
    this.ocupado.set(true);
    const r = await this.api.obtener(this.a().id);
    this.ocupado.set(false);
    if (r.ok) {
      this.a.set(r.valor);
      this.error.set(null);
      this.cambio = true;
    } else this.error.set(r.error);
  }
}
