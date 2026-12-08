import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import {
  CrmServicio,
  type DatosDeOportunidad,
  type ErrorDeApi,
  type Oportunidad,
  type ResultadoApi,
} from '@nucleo/crm';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import { Aviso, Boton, Campo, NotificacionServicio, RefSuperposicion } from '@ui';
import { SelectorTercero } from '../compras/selector-tercero';
import { capturaDeLaSesion } from '../inventarios/captura-sesion';
import { aDecimal } from '../ter-cat/comun';
import { esFechaReal } from './fechas';
import { guardarCierreConEnvio, type CierreSinConfirmar } from './panel-nueva-tarea';

/**
 * Alta de una oportunidad (SPEC-CRM-002 §6; FR-CRM-010; US-CRM-011). Cliente (buscado en el servidor), título, monto con su
 * moneda (tres letras; no hay tipo de cambio), fecha esperada y probabilidad opcionales. La etapa y el responsable los pone
 * el servidor. Respuesta perdida: el envío queda congelado y se repite con la misma clave (L27).
 */
@Component({
  selector: 'app-oportunidad-nueva',
  imports: [Aviso, Boton, Campo, SelectorTercero],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (porConfirmar()) {
        <ui-aviso tono="advertencia" data-por-confirmar>
          No sabemos si la oportunidad se guardó: no llegó la respuesta. Repita el mismo envío; no
          se duplicará.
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
        etiqueta="Título"
        [(valor)]="titulo"
        [error]="errorTitulo()"
        [deshabilitado]="bloqueado()"
      />
      <ui-campo
        etiqueta="Monto estimado"
        [(valor)]="monto"
        [error]="errorMonto()"
        [deshabilitado]="bloqueado()"
      />
      <ui-campo
        etiqueta="Moneda (tres letras)"
        [(valor)]="moneda"
        [error]="errorMoneda()"
        [deshabilitado]="bloqueado()"
      />
      <ui-campo
        etiqueta="Fecha esperada (AAAA-MM-DD, opcional)"
        [(valor)]="fecha"
        [error]="errorFecha()"
        [deshabilitado]="bloqueado()"
      />
      <ui-campo
        etiqueta="Probabilidad (0 a 100, vacía: la de la etapa)"
        [(valor)]="probabilidad"
        [error]="errorProbabilidad()"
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
export class OportunidadNueva {
  private readonly api = inject(CrmServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref =
    inject<RefSuperposicion<Oportunidad | CierreSinConfirmar>>(RefSuperposicion);
  private readonly soltado: () => boolean;
  private readonly envio = new EnvioCongelado<DatosDeOportunidad, ResultadoApi<Oportunidad>>();

  protected readonly terceroId = signal<string | null>(null);
  protected readonly titulo = signal('');
  protected readonly monto = signal('');
  protected readonly moneda = signal('');
  protected readonly fecha = signal('');
  protected readonly probabilidad = signal('');
  protected readonly errorCliente = signal<string | null>(null);
  protected readonly errorTitulo = signal<string | null>(null);
  protected readonly errorMonto = signal<string | null>(null);
  protected readonly errorMoneda = signal<string | null>(null);
  protected readonly errorFecha = signal<string | null>(null);
  protected readonly errorProbabilidad = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly porConfirmar = this.envio.porConfirmar;
  protected readonly bloqueado = computed(() => this.ocupado() || this.porConfirmar());

  constructor() {
    const hay = () =>
      this.terceroId() !== null ||
      this.titulo().trim() !== '' ||
      this.monto().trim() !== '' ||
      this.moneda().trim() !== '' ||
      this.porConfirmar() ||
      this.ocupado();
    capturaDeLaSesion(hay, () => this.ref.cerrar());
    this.soltado = guardarCierreConEnvio(
      this.ref,
      () => this.ocupado() || this.porConfirmar(),
      hay,
    );
  }

  private validar(): DatosDeOportunidad | null {
    for (const e of [
      this.errorCliente,
      this.errorTitulo,
      this.errorMonto,
      this.errorMoneda,
      this.errorFecha,
      this.errorProbabilidad,
    ])
      e.set(null);
    const terceroId = this.terceroId();
    if (!terceroId) this.errorCliente.set('Elija al cliente.');
    const titulo = this.titulo().trim();
    // Los largos y rangos son los de `ReglasDeOportunidades`: título 200, monto 0 a 999999999999.99 con dos decimales.
    if (titulo === '') this.errorTitulo.set('Escriba el título.');
    else if (titulo.length > 200) this.errorTitulo.set('Admite hasta 200 caracteres.');
    const monto = aDecimal(this.monto());
    if (this.monto().trim() === '') this.errorMonto.set('Escriba el monto estimado.');
    else if (monto === null || !/^\d+(\.\d{1,2})?$/.test(this.monto().trim()))
      this.errorMonto.set('Escriba un número con punto decimal y dos decimales como máximo.');
    else if (monto > 999_999_999_999.99) this.errorMonto.set('El monto es demasiado grande.');
    const moneda = this.moneda().trim();
    if (!/^[A-Z]{3}$/.test(moneda))
      this.errorMoneda.set('Escriba tres letras mayúsculas, como MXN.');
    const fecha = this.fecha().trim();
    if (fecha !== '' && !esFechaReal(fecha))
      this.errorFecha.set('Escriba una fecha válida: AAAA-MM-DD.');
    const texto = this.probabilidad().trim();
    let probabilidad: number | undefined;
    if (texto !== '') {
      if (!/^\d{1,3}$/.test(texto) || Number(texto) > 100)
        this.errorProbabilidad.set('Escriba un entero de 0 a 100.');
      else probabilidad = Number(texto);
    }
    if (
      !terceroId ||
      monto === null ||
      this.errorTitulo() ||
      this.errorMonto() ||
      this.errorMoneda() ||
      this.errorFecha() ||
      this.errorProbabilidad()
    )
      return null;
    return {
      terceroId,
      titulo,
      montoEstimado: monto,
      moneda,
      ...(fecha === '' ? {} : { fechaEsperada: fecha }),
      ...(probabilidad === undefined ? {} : { probabilidad }),
    };
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.bloqueado()) return;
    this.error.set(null);
    const cuerpo = this.validar();
    if (!cuerpo) return;
    this.ocupado.set(true);
    const r = await this.envio.enviar(cuerpo, (k) => this.api.crearOportunidad(cuerpo, k));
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
    resultado: ResultadoApi<Oportunidad>,
  ): void {
    if (destino === 'por-confirmar') return;
    if (resultado.ok) {
      this.notificaciones.mostrar('Oportunidad registrada');
      if (!this.soltado()) this.ref.cerrar(resultado.valor);
      return;
    }
    if (this.soltado())
      this.notificaciones.mostrar(`La oportunidad no se guardó: ${resultado.error.mensaje}`);
    this.error.set(resultado.error);
  }
}
