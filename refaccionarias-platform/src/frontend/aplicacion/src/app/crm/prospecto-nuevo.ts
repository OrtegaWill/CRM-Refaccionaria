import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import {
  CrmServicio,
  type DatosDeProspecto,
  type ErrorDeApi,
  type Prospecto,
  type ResultadoApi,
} from '@nucleo/crm';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import { Aviso, Boton, Campo, NotificacionServicio, RefSuperposicion } from '@ui';
import { capturaDeLaSesion } from '../inventarios/captura-sesion';
import { AreaDeTexto } from './area-de-texto';
import { AYUDA_DE_TEXTO } from './etiquetas';
import { guardarCierreConEnvio, type CierreSinConfirmar } from './panel-nueva-tarea';

export const CODIGO_POSIBLE_DUPLICADO = 'crm.prospecto.posible_duplicado';

/** Con qué se cierra el alta cuando ya había un tercero con ese teléfono y se elige abrirlo. */
export interface UsarExistente {
  readonly existente: string;
}

/**
 * Alta de un prospecto (SPEC-CRM-002 §6.1; BR-TER-001). Nombre y un medio de contacto; origen, interés y calificación son
 * texto libre (su lista y escala son pendientes de dato). Un 409 de duplicado no crea nada: se avisa y se ofrece abrir al
 * existente. Respuesta perdida: el envío queda congelado y se repite con la misma clave (L27).
 */
@Component({
  selector: 'app-prospecto-nuevo',
  imports: [Aviso, AreaDeTexto, Boton, Campo],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (porConfirmar()) {
        <ui-aviso tono="advertencia" data-por-confirmar>
          No sabemos si el prospecto se guardó: no llegó la respuesta. Repita el mismo envío; no se
          duplicará.
          <button uiBoton type="button" data-reintentar (click)="reintentar()">
            Repetir el envío
          </button>
        </ui-aviso>
      } @else if (existente(); as id) {
        <ui-aviso tono="advertencia" data-duplicado titulo="Posible duplicado">
          Ya existe un tercero con ese teléfono. No se creó nada: úselo en lugar de duplicarlo.
          <button uiBoton type="button" data-usar-existente (click)="usar(id)">
            Abrir el existente
          </button>
        </ui-aviso>
      } @else if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      <ui-campo
        etiqueta="Nombre"
        [(valor)]="nombre"
        [error]="errorNombre()"
        [deshabilitado]="bloqueado()"
      />
      <ui-campo
        etiqueta="Teléfono"
        [(valor)]="telefono"
        [error]="errorContacto()"
        [deshabilitado]="bloqueado()"
      />
      <ui-campo etiqueta="Correo" [(valor)]="correo" [deshabilitado]="bloqueado()" />
      <ui-campo
        etiqueta="Origen"
        [(valor)]="origen"
        [error]="errorOrigen()"
        [deshabilitado]="bloqueado()"
      />
      <ui-campo
        etiqueta="Calificación"
        [(valor)]="calificacion"
        [error]="errorCalificacion()"
        [deshabilitado]="bloqueado()"
      />
      <app-area-de-texto
        etiqueta="Interés"
        [(valor)]="interes"
        [ayuda]="ayuda"
        [error]="errorInteres()"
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
export class ProspectoNuevo {
  private readonly api = inject(CrmServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref =
    inject<RefSuperposicion<Prospecto | UsarExistente | CierreSinConfirmar>>(RefSuperposicion);
  private readonly soltado: () => boolean;
  private readonly envio = new EnvioCongelado<DatosDeProspecto, ResultadoApi<Prospecto>>();
  protected readonly ayuda = AYUDA_DE_TEXTO;

  protected readonly nombre = signal('');
  protected readonly telefono = signal('');
  protected readonly correo = signal('');
  protected readonly origen = signal('');
  protected readonly calificacion = signal('');
  protected readonly interes = signal('');
  protected readonly errorNombre = signal<string | null>(null);
  protected readonly errorContacto = signal<string | null>(null);
  protected readonly errorOrigen = signal<string | null>(null);
  protected readonly errorCalificacion = signal<string | null>(null);
  protected readonly errorInteres = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly existente = signal<string | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly porConfirmar = this.envio.porConfirmar;
  protected readonly bloqueado = computed(() => this.ocupado() || this.porConfirmar());

  constructor() {
    const hay = () =>
      this.nombre().trim() !== '' ||
      this.telefono().trim() !== '' ||
      this.correo().trim() !== '' ||
      this.interes().trim() !== '' ||
      this.porConfirmar() ||
      this.ocupado();
    capturaDeLaSesion(hay, () => this.ref.cerrar());
    this.soltado = guardarCierreConEnvio(
      this.ref,
      () => this.ocupado() || this.porConfirmar(),
      hay,
    );
  }

  private validar(): DatosDeProspecto | null {
    for (const e of [
      this.errorNombre,
      this.errorContacto,
      this.errorOrigen,
      this.errorCalificacion,
      this.errorInteres,
    ])
      e.set(null);
    const t = (s: () => string) => s().trim();
    if (t(this.nombre) === '') this.errorNombre.set('Escriba el nombre.');
    if (t(this.telefono) === '' && t(this.correo) === '')
      this.errorContacto.set('Escriba un teléfono o un correo.');
    // Los largos son los de `ReglasDeProspectos`: 80, 40 y 500.
    if (t(this.origen).length > 80) this.errorOrigen.set('Admite hasta 80 caracteres.');
    if (t(this.calificacion).length > 40) this.errorCalificacion.set('Admite hasta 40 caracteres.');
    if (t(this.interes).length > 500) this.errorInteres.set('Admite hasta 500 caracteres.');
    if (
      this.errorNombre() ||
      this.errorContacto() ||
      this.errorOrigen() ||
      this.errorCalificacion() ||
      this.errorInteres()
    )
      return null;
    const opcional = (clave: string, v: string) => (v.trim() === '' ? {} : { [clave]: v.trim() });
    return {
      nombre: t(this.nombre),
      ...opcional('telefono', this.telefono()),
      ...opcional('correo', this.correo()),
      ...opcional('origen', this.origen()),
      ...opcional('interes', this.interes()),
      ...opcional('calificacion', this.calificacion()),
    } as DatosDeProspecto;
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.bloqueado()) return;
    this.error.set(null);
    this.existente.set(null);
    const cuerpo = this.validar();
    if (!cuerpo) return;
    this.ocupado.set(true);
    const r = await this.envio.enviar(cuerpo, (k) => this.api.crearProspecto(cuerpo, k));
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

  protected usar(existente: string): void {
    this.ref.cerrar({ existente });
  }

  private resolver(
    destino: 'aplicado' | 'no-aplicado' | 'por-confirmar',
    resultado: ResultadoApi<Prospecto>,
  ): void {
    if (destino === 'por-confirmar') return;
    if (resultado.ok) {
      this.notificaciones.mostrar('Prospecto registrado');
      if (!this.soltado()) this.ref.cerrar(resultado.valor);
      return;
    }
    if (this.soltado())
      this.notificaciones.mostrar(`El prospecto no se guardó: ${resultado.error.mensaje}`);
    const e = resultado.error;
    const id = e.codigo === CODIGO_POSIBLE_DUPLICADO ? e.cuerpo?.['existente'] : null;
    if (typeof id === 'string') this.existente.set(id);
    else this.error.set(e);
  }
}
