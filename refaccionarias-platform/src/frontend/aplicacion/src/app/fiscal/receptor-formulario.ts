import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { IntentoLogico } from '@nucleo';
import type { ErrorDeApi, ReceptorFiscal } from '@nucleo/fiscal';
import { FiscalServicio, errorDeCampo } from '@nucleo/fiscal';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  Esqueleto,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { o_null } from '../ter-cat/comun';
import { CampoDeClave } from './campo-de-clave';

export interface DatosDeFormularioDeReceptor {
  readonly terceroId: string;
  /** Nombre del cliente, solo para mostrarlo. No se copia a los datos fiscales. */
  readonly cliente: string;
}

const CAMPOS = ['rfc', 'nombre', 'regimenFiscal', 'codigoPostal', 'usoHabitual', 'correo'] as const;

/**
 * Datos fiscales de un cliente (SPEC-FIS-001 §6.1 punto 6, `PUT /receptores/{terceroId}`). Se cierra con `true` al
 * guardar. Solo el identificador del tercero va en la ruta; ningún dato fiscal va en la dirección ni se guarda en el
 * navegador. Sin permiso `fis.factura.emitir`, quien lo abre no debe ofrecerlo.
 */
@Component({
  selector: 'app-receptor-formulario',
  imports: [Aviso, Boton, Campo, CampoDeClave, Esqueleto],
  template: `
    @if (cargando()) {
      <ui-esqueleto />
    } @else if (errorDeCarga(); as e) {
      <ui-aviso tono="peligro" data-error-carga>
        {{ e.mensaje }}
        <button uiBoton type="button" (click)="cargar()">Reintentar</button>
      </ui-aviso>
    } @else {
      <form class="formulario" novalidate (submit)="guardar($event)">
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            @if (e.recargar) {
              <button uiBoton type="button" (click)="cargar()">Cargar lo vigente</button>
            }
          </ui-aviso>
        }
        <p>{{ datos.cliente }}</p>
        <p class="ayuda">
          Cópialos de la constancia de situación fiscal. Sin datos válidos la venta no se detiene:
          va a la factura global.
        </p>
        <ui-campo etiqueta="RFC" [(valor)]="rfc" [error]="errores()['rfc'] ?? null" />
        <ui-campo
          etiqueta="Nombre o razón social"
          [(valor)]="nombre"
          [error]="errores()['nombre'] ?? null"
        />
        <app-campo-de-clave
          etiqueta="Régimen fiscal"
          catalogo="c_RegimenFiscal"
          [(valor)]="regimen"
          [error]="errores()['regimenFiscal'] ?? null"
        />
        <app-campo-de-clave
          etiqueta="Código postal fiscal"
          catalogo="c_CodigoPostal"
          [(valor)]="codigoPostal"
          [error]="errores()['codigoPostal'] ?? null"
        />
        <app-campo-de-clave
          etiqueta="Uso del CFDI habitual (opcional)"
          catalogo="c_UsoCFDI"
          [(valor)]="uso"
          [error]="errores()['usoHabitual'] ?? null"
        />
        <ui-campo
          etiqueta="Correo (opcional)"
          tipo="email"
          [(valor)]="correo"
          [error]="errores()['correo'] ?? null"
        />
        <div class="acciones">
          <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(false)">
            Cancelar
          </button>
          <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
            Guardar datos fiscales
          </button>
        </div>
      </form>
    }
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FormularioDeReceptor {
  private readonly api = inject(FiscalServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeFormularioDeReceptor;
  private readonly intento = new IntentoLogico();
  private actual: ReceptorFiscal | null = null;

  protected readonly cargando = signal(true);
  protected readonly errorDeCarga = signal<ErrorDeApi | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly errores = signal<Readonly<Record<string, string | null>>>({});
  protected readonly ocupado = signal(false);
  protected readonly rfc = signal('');
  protected readonly nombre = signal('');
  protected readonly regimen = signal('');
  protected readonly codigoPostal = signal('');
  protected readonly uso = signal('');
  protected readonly correo = signal('');

  constructor() {
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    this.cargando.set(true);
    this.errorDeCarga.set(null);
    this.error.set(null);
    this.errores.set({});
    const r = await this.api.obtenerReceptor(this.datos.terceroId);
    this.cargando.set(false);
    if (!r.ok && r.error.clase !== 'no-existe') {
      this.errorDeCarga.set(r.error);
      return;
    }
    const a = r.ok ? r.valor : null;
    this.actual = a;
    this.rfc.set(a?.rfc ?? '');
    this.nombre.set(a?.nombre ?? '');
    this.regimen.set(a?.regimenFiscal ?? '');
    this.codigoPostal.set(a?.codigoPostal ?? '');
    this.uso.set(a?.usoHabitual ?? '');
    this.correo.set(a?.correo ?? '');
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.error.set(null);
    const cuerpo = {
      rfc: this.rfc().trim().toUpperCase(),
      nombre: this.nombre().trim(),
      regimenFiscal: this.regimen().trim(),
      codigoPostal: this.codigoPostal().trim(),
      usoHabitual: o_null(this.uso()),
      correo: o_null(this.correo()),
      ...(this.actual ? { version: this.actual.version } : {}),
    };
    this.errores.set({
      rfc: cuerpo.rfc ? null : 'Escribe el RFC.',
      nombre: cuerpo.nombre ? null : 'Escribe el nombre o la razón social.',
      regimenFiscal: cuerpo.regimenFiscal ? null : 'Elige el régimen fiscal.',
      codigoPostal: cuerpo.codigoPostal ? null : 'Escribe el código postal.',
    });
    if (!cuerpo.rfc || !cuerpo.nombre || !cuerpo.regimenFiscal || !cuerpo.codigoPostal) return;

    this.ocupado.set(true);
    const r = await this.intento.ejecutar(cuerpo, (k) =>
      this.api.guardarReceptor(this.datos.terceroId, cuerpo, k),
    );
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      this.errores.set(Object.fromEntries(CAMPOS.map((c) => [c, errorDeCampo(r.error, c)])));
      return;
    }
    this.notificaciones.mostrar('Datos fiscales guardados');
    this.ref.cerrar(true);
  }
}
