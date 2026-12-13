import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import {
  CrmServicio,
  PendientesCrmServicio,
  type DatosDeTarea,
  type ErrorDeApi,
  type Persona,
  type Relacionado,
  type ResultadoApi,
  type Tarea,
} from '@nucleo/crm';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { confirmar } from '../administracion/compartido/confirmacion';
import { SelectorTercero } from '../compras/selector-tercero';
import { capturaDeLaSesion, PREGUNTA_DE_DESCARTE } from '../inventarios/captura-sesion';
import { esFechaReal } from './fechas';
import { SelectorResponsable } from './selector-responsable';

/** Con qué se cierra un panel del que no se supo el resultado: quien lo abrió vuelve a leer. */
export type CierreSinConfirmar = 'sin-confirmar';

const PREGUNTA_SIN_RESPUESTA = {
  titulo: 'Envío sin respuesta',
  mensaje:
    'Lo que mandó puede haber quedado guardado. Si cierra ahora no sabrá el resultado: revise la lista antes de capturarlo otra vez. ¿Cerrar de todos modos?',
  textoConfirmar: 'Cerrar sin confirmar',
  destructiva: true,
} as const;

/**
 * Cierre de un panel de captura de CRM (IT-335, F1). Con el envío en vuelo o sin respuesta solo se cierra tras confirmar
 * que pudo quedar guardado, y entonces se cierra con «sin-confirmar». Devuelve si la persona ya lo soltó así: la respuesta
 * que llegue después solo se avisa. Debe llamarse en el constructor del panel.
 */
export function guardarCierreConEnvio<R>(
  ref: RefSuperposicion<R | CierreSinConfirmar>,
  sinRespuesta: () => boolean,
  hay: () => boolean,
): () => boolean {
  const superposicion = inject(SuperposicionServicio);
  let destruido = false;
  let soltado = false;
  inject(DestroyRef).onDestroy(() => (destruido = true));
  ref.guardia = async () => {
    if (!sinRespuesta()) return hay() ? confirmar(superposicion, PREGUNTA_DE_DESCARTE) : true;
    // Si la respuesta llegó mientras se preguntaba, el panel ya se cerró con ella.
    if ((await confirmar(superposicion, PREGUNTA_SIN_RESPUESTA)) && !destruido) {
      soltado = true;
      ref.cerrar('sin-confirmar');
    }
    return false;
  };
  return () => soltado;
}

/** Si llega, el cliente y el documento ya van puestos (desde «Por seguir»). Sin datos se busca al cliente. */
export interface DatosDelPanelDeNuevaTarea {
  readonly tercero?: Persona;
  readonly relacionado?: Relacionado;
}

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
      @if (datos.tercero; as t) {
        <p class="texto" data-cliente>
          Cliente: <strong>{{ t.nombre }}</strong>
          @if (datos.relacionado; as r) {
            · Documento <strong>{{ r.folio }}</strong>
          }
        </p>
      } @else {
        <fieldset class="congelable" data-cliente [disabled]="bloqueado()">
          <app-selector-tercero
            etiqueta="Cliente"
            rol="cliente"
            [(valor)]="terceroId"
            [error]="errorCliente()"
          />
        </fieldset>
      }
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
  protected readonly ref = inject<RefSuperposicion<Tarea | CierreSinConfirmar>>(RefSuperposicion);
  private readonly soltado: () => boolean;
  private readonly envio = new EnvioCongelado<DatosDeTarea, ResultadoApi<Tarea>>();

  protected readonly datos = (inject(DATOS_SUPERPOSICION, { optional: true }) ??
    {}) as DatosDelPanelDeNuevaTarea;
  protected readonly terceroId = signal<string | null>(this.datos.tercero?.id ?? null);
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
      this.terceroId() !== (this.datos.tercero?.id ?? null) ||
      this.porConfirmar() ||
      this.ocupado();
    capturaDeLaSesion(hay, () => this.ref.cerrar());
    this.soltado = guardarCierreConEnvio(
      this.ref,
      () => this.ocupado() || this.porConfirmar(),
      hay,
    );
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
    const relacionado = this.datos.relacionado;
    return {
      terceroId,
      ...(relacionado ? { relacionado: { tipo: relacionado.tipo, id: relacionado.id } } : {}),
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
      if (!this.soltado()) this.ref.cerrar(resultado.valor);
      return;
    }
    if (this.soltado())
      this.notificaciones.mostrar(`La tarea no se guardó: ${resultado.error.mensaje}`);
    this.error.set(resultado.error);
  }
}
