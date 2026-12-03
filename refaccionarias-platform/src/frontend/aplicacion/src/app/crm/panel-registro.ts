import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import {
  CrmServicio,
  PendientesCrmServicio,
  type DatosDeInteraccion,
  type Persona,
  type Relacionado,
  type RespuestaDeInteraccion,
  type ResultadoApi,
  type TipoDeInteraccion,
  type ErrorDeApi,
} from '@nucleo/crm';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import { TercerosServicio } from '@nucleo/terceros';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { Selector } from '@ui/pesados';
import { aFechaIso } from '../ter-cat/comun';
import { capturaDeLaSesion, guardarCierreDelPanel } from '../inventarios/captura-sesion';
import { AreaDeTexto } from './area-de-texto';
import { AYUDA_DE_TEXTO, ETIQUETA_TIPO, TIPOS_DE_INTERACCION } from './etiquetas';
import { esFechaReal } from './fechas';

/** Lo que recibe el panel: el cliente (y el documento) ya puestos. Un solo panel para ficha, cotizaciones y tarea. */
export interface DatosDelPanelDeRegistro {
  readonly tercero: Persona;
  readonly relacionado?: Relacionado | null;
}

/**
 * Panel de registro (SPEC-CRM-001 §6.1, punto 10): tipo, contacto, cuándo, qué se habló y «Dejar una tarea».
 * Reglas de la pantalla:
 * - El texto vive solo aquí. Un error lo deja donde está; no se guarda en el navegador ni en la dirección.
 * - Respuesta perdida no es «no se guardó» (L27): el envío se congela con su clave y solo se repite igual.
 * - Esc o «Cancelar» con texto sin guardar pregunta antes de cerrar.
 * - `momento` vacío es «ahora» y lo pone el servidor; la fecha del compromiso la valida el servidor.
 */
@Component({
  selector: 'app-panel-registro',
  imports: [Aviso, AreaDeTexto, Boton, Campo, Selector],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      <p class="texto" data-cliente>
        Cliente: <strong>{{ datos.tercero.nombre }}</strong>
        @if (datos.relacionado; as r) {
          · Documento <strong>{{ r.folio }}</strong>
        }
      </p>
      @if (porConfirmar()) {
        <ui-aviso tono="advertencia" data-por-confirmar>
          No sabemos si el registro se guardó: no llegó la respuesta. Lo escrito está congelado.
          Repita el mismo envío; no se duplicará.
          <button uiBoton type="button" data-reintentar (click)="reintentar()">
            Repetir el envío
          </button>
        </ui-aviso>
      } @else if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      <ui-selector
        etiqueta="Tipo"
        [opciones]="opcionesDeTipo"
        [(valor)]="tipo"
        [deshabilitado]="bloqueado()"
      />
      @if (contactos().length > 0) {
        <ui-selector
          etiqueta="Contacto"
          marcador="Sin contacto"
          [opciones]="contactos()"
          [(valor)]="contactoId"
          [deshabilitado]="bloqueado()"
        />
      }
      <ui-campo
        etiqueta="Cuándo (AAAA-MM-DD HH:mm; vacío es ahora)"
        [(valor)]="momento"
        [error]="errorMomento()"
        [deshabilitado]="bloqueado()"
      />
      <app-area-de-texto
        etiqueta="Qué se habló"
        [(valor)]="resumen"
        [ayuda]="ayuda"
        [error]="errorResumen()"
        [deshabilitado]="bloqueado()"
      />
      <label class="casilla-fila">
        <input
          class="casilla"
          type="checkbox"
          data-dejar-tarea
          [checked]="conTarea()"
          [disabled]="bloqueado()"
          (change)="conTarea.set($any($event.target).checked)"
        />
        Dejar una tarea
      </label>
      @if (conTarea()) {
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
        <ui-selector
          etiqueta="Responsable"
          marcador="Yo"
          [buscable]="true"
          [opciones]="responsables()"
          [(valor)]="responsableId"
          [deshabilitado]="bloqueado()"
        />
        @if (avisoDeResponsables()) {
          <ui-aviso tono="advertencia" data-sin-responsables>
            No se pudo cargar la lista de responsables. La tarea quedará a su cargo.
          </ui-aviso>
        }
      }
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.intentarCerrar()">
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario" [disabled]="bloqueado()">
          Guardar
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PanelDeRegistro {
  private readonly api = inject(CrmServicio);
  private readonly ter = inject(TercerosServicio);
  private readonly pendientes = inject(PendientesCrmServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<RespuestaDeInteraccion>>(RefSuperposicion);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDelPanelDeRegistro;
  private readonly envio = new EnvioCongelado<
    DatosDeInteraccion,
    ResultadoApi<RespuestaDeInteraccion>
  >();

  protected readonly ayuda = AYUDA_DE_TEXTO;
  protected readonly opcionesDeTipo = TIPOS_DE_INTERACCION.map((valor) => ({
    valor,
    etiqueta: ETIQUETA_TIPO[valor],
  }));

  protected readonly tipo = signal<TipoDeInteraccion | null>('llamada');
  protected readonly contactoId = signal<string | null>(null);
  protected readonly momento = signal('');
  protected readonly resumen = signal('');
  protected readonly conTarea = signal(false);
  protected readonly asunto = signal('');
  protected readonly fecha = signal('');
  protected readonly responsableId = signal<string | null>(null);

  protected readonly contactos = signal<readonly { valor: string; etiqueta: string }[]>([]);
  protected readonly responsables = signal<readonly { valor: string; etiqueta: string }[]>([]);
  protected readonly avisoDeResponsables = signal(false);

  protected readonly errorMomento = signal<string | null>(null);
  protected readonly errorResumen = signal<string | null>(null);
  protected readonly errorAsunto = signal<string | null>(null);
  protected readonly errorFecha = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly porConfirmar = this.envio.porConfirmar;
  /** Mientras se envía o hay un envío por confirmar, nada se edita: lo escrito está congelado. */
  protected readonly bloqueado = computed(() => this.ocupado() || this.porConfirmar());

  private cargaDeResponsables = false;

  constructor() {
    const hay = () =>
      this.resumen().trim() !== '' ||
      this.asunto().trim() !== '' ||
      this.porConfirmar() ||
      this.ocupado();
    capturaDeLaSesion(hay, () => this.ref.cerrar());
    guardarCierreDelPanel(this.ref, hay);
    void this.cargarContactos();
    // Los responsables se piden la primera vez que se abre «Dejar una tarea».
    effect(() => {
      if (this.conTarea()) untracked(() => void this.cargarResponsables());
    });
  }

  private async cargarContactos(): Promise<void> {
    // Los contactos son de TER: si no llegan, se registra sin contacto.
    const r = await this.ter.listarContactos(this.datos.tercero.id, true);
    if (r.ok)
      this.contactos.set(r.valor.datos.map((c) => ({ valor: c.id, etiqueta: c.nombre })));
  }

  private async cargarResponsables(): Promise<void> {
    if (this.cargaDeResponsables) return;
    this.cargaDeResponsables = true;
    const r = await this.api.listarResponsables({ pagina: 1, tamano: 100 });
    if (r.ok) this.responsables.set(r.valor.datos.map((p) => ({ valor: p.id, etiqueta: p.nombre })));
    else this.avisoDeResponsables.set(true);
  }

  private validar(): DatosDeInteraccion | null {
    this.errorMomento.set(null);
    this.errorResumen.set(null);
    this.errorAsunto.set(null);
    this.errorFecha.set(null);
    let momento: string | undefined;
    if (this.momento().trim() !== '') {
      const iso = aFechaIso(this.momento());
      if (iso === null) this.errorMomento.set('Escriba una fecha y hora válidas: AAAA-MM-DD HH:mm.');
      else momento = iso;
    }
    if (this.resumen().trim() === '') this.errorResumen.set('Escriba qué se habló.');
    if (this.conTarea()) {
      if (this.asunto().trim() === '') this.errorAsunto.set('Escriba el asunto de la tarea.');
      if (this.fecha().trim() === '') this.errorFecha.set('Escriba la fecha de compromiso.');
      else if (!esFechaReal(this.fecha())) this.errorFecha.set('Escriba una fecha válida: AAAA-MM-DD.');
    }
    if (this.errorMomento() || this.errorResumen() || this.errorAsunto() || this.errorFecha())
      return null;
    const relacionado = this.datos.relacionado;
    const contacto = this.contactoId();
    const responsable = this.responsableId();
    return {
      terceroId: this.datos.tercero.id,
      ...(contacto ? { contactoId: contacto } : {}),
      tipo: this.tipo() ?? 'llamada',
      ...(momento ? { momento } : {}),
      resumen: this.resumen().trim(),
      ...(relacionado ? { relacionado: { tipo: relacionado.tipo, id: relacionado.id } } : {}),
      ...(this.conTarea()
        ? {
            tarea: {
              asunto: this.asunto().trim(),
              ...(responsable ? { responsableId: responsable } : {}),
              fechaCompromiso: this.fecha().trim(),
            },
          }
        : {}),
    };
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.bloqueado()) return;
    this.error.set(null);
    const cuerpo = this.validar();
    if (!cuerpo) return;
    this.ocupado.set(true);
    const r = await this.envio.enviar(cuerpo, (k) => this.api.registrarInteraccion(cuerpo, k));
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
    resultado: ResultadoApi<RespuestaDeInteraccion>,
  ): void {
    if (destino === 'por-confirmar') return;
    if (resultado.ok) {
      this.notificaciones.mostrar(
        resultado.valor.tarea ? 'Seguimiento y tarea registrados' : 'Seguimiento registrado',
      );
      void this.pendientes.refrescar();
      this.ref.cerrar(resultado.valor);
      return;
    }
    // Una respuesta definitiva de rechazo: lo escrito se queda para corregirlo.
    this.error.set(resultado.error);
  }
}
