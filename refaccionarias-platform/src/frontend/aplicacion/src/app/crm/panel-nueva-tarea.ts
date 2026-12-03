import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import {
  CrmServicio,
  PendientesCrmServicio,
  type DatosDeTarea,
  type ErrorDeApi,
  type ResultadoApi,
  type Tarea,
} from '@nucleo/crm';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import { Aviso, Boton, Campo, NotificacionServicio, RefSuperposicion } from '@ui';
import { SelectorTercero } from '../compras/selector-tercero';
import { capturaDeLaSesion, guardarCierreDelPanel } from '../inventarios/captura-sesion';
import { esFechaReal } from './fechas';
import { SelectorResponsable } from './selector-responsable';

/**
 * Panel «Nueva tarea» (SPEC-CRM-001 §6.1, punto 10; FR-CRM-002): cliente (buscado en el servidor), asunto, fecha de
 * compromiso y responsable (vacío es quien la crea). Mismas reglas que el registro: el texto vive solo aquí y una
 * respuesta perdida congela el envío con su clave (L27).
 */
@Component({
  selector: 'app-panel-nueva-tarea',
  imports: [Aviso, Boton, Campo, SelectorResponsable, SelectorTercero],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (porConfirmar()) {
        <ui-aviso tono="advertencia" data-por-confirmar>
          No sabemos si la tarea se guardó: no llegó la respuesta. Lo escrito está congelado. Repita
          el mismo envío; no se duplicará.
          <button uiBoton type="button" data-reintentar (click)="reintentar()">
            Repetir el envío
          </button>
        </ui-aviso>
      } @else if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      <fieldset class="congelable" data-cliente [disabled]="bloqueado()">
        <app-selector-tercero
          etiqueta="Cliente"
          rol="cliente"
          [(valor)]="terceroId"
          [error]="errorCliente()"
        />
      </fieldset>
      <ui-campo
        etiqueta="Asunto de la tarea"
        [(valor)]="asunto"
        [error]="errorAsunto()"
        [deshabilitado]="bloqueado()"
      />
      <ui-campo
        etiqueta="Fecha de compromiso (AAAA-MM-DD)"
        [(valor)]="fecha"
        [error]="errorFecha()"
        [deshabilitado]="bloqueado()"
      />
      <app-selector-responsable
        etiqueta="Responsable"
        marcador="Yo"
        [(valor)]="responsableId"
        [deshabilitado]="bloqueado()"
      />
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.intentarCerrar()">
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario" [disabled]="bloqueado()">Guardar</button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PanelDeNuevaTarea {
  private readonly api = inject(CrmServicio);
  private readonly pendientes = inject(PendientesCrmServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<Tarea>>(RefSuperposicion);
  private readonly envio = new EnvioCongelado<DatosDeTarea, ResultadoApi<Tarea>>();

  protected readonly terceroId = signal<string | null>(null);
  protected readonly asunto = signal('');
  protected readonly fecha = signal('');
  protected readonly responsableId = signal<string | null>(null);
  protected readonly errorCliente = signal<string | null>(null);
  protected readonly errorAsunto = signal<string | null>(null);
  protected readonly errorFecha = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly porConfirmar = this.envio.porConfirmar;
  protected readonly bloqueado = computed(() => this.ocupado() || this.porConfirmar());

  constructor() {
    const hay = () =>
      this.asunto().trim() !== '' ||
      this.terceroId() !== null ||
      this.porConfirmar() ||
      this.ocupado();
    capturaDeLaSesion(hay, () => this.ref.cerrar());
    guardarCierreDelPanel(this.ref, hay);
  }

  private validar(): DatosDeTarea | null {
    this.errorCliente.set(null);
    this.errorAsunto.set(null);
    this.errorFecha.set(null);
    const terceroId = this.terceroId();
    if (!terceroId) this.errorCliente.set('Elija al cliente.');
    if (this.asunto().trim() === '') this.errorAsunto.set('Escriba el asunto de la tarea.');
    if (this.fecha().trim() === '') this.errorFecha.set('Escriba la fecha de compromiso.');
    else if (!esFechaReal(this.fecha()))
      this.errorFecha.set('Escriba una fecha válida: AAAA-MM-DD.');
    if (!terceroId || this.errorAsunto() || this.errorFecha()) return null;
    const responsable = this.responsableId();
    return {
      terceroId,
      asunto: this.asunto().trim(),
      ...(responsable ? { responsableId: responsable } : {}),
      fechaCompromiso: this.fecha().trim(),
    };
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.bloqueado()) return;
    this.error.set(null);
    const cuerpo = this.validar();
    if (!cuerpo) return;
    this.ocupado.set(true);
    const r = await this.envio.enviar(cuerpo, (k) => this.api.crearTarea(cuerpo, k));
    this.ocupado.set(false);
    if (r) this.resolver(r.destino, r.resultado);
  }

  protected async reintentar(): Promise<void> {
    if (this.ocupado()) return;
    this.ocupado.set(true);
    const r = await this.envio.reintentar();
    this.ocupado.set(false);
    if (r) this.resolver(r.destino, r.resultado);
  }

  private resolver(
    destino: 'aplicado' | 'no-aplicado' | 'por-confirmar',
    resultado: ResultadoApi<Tarea>,
  ): void {
    if (destino === 'por-confirmar') return;
    if (resultado.ok) {
      this.notificaciones.mostrar('Tarea registrada');
      void this.pendientes.refrescar();
      this.ref.cerrar(resultado.valor);
      return;
    }
    this.error.set(resultado.error);
  }
}
