import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { FiscalServicio } from '@nucleo/fiscal';
import type { Comprobante, ErrorDeApi, ResultadoDeFacturar } from '@nucleo/fiscal';
import { Aviso, Boton, DATOS_SUPERPOSICION, Esqueleto, SuperposicionServicio } from '@ui';
import { INTERVALOS_FISCALES, repetir, sigueEnMovimiento } from './comprobante-comun';
import { CancelarSustituir, type ModoDeCambio } from './cancelar-sustituir';
import { ComprobanteVista } from './comprobante-vista';
import { PERMISOS_FIS } from './permisos';

export interface DatosDeComprobantePanel {
  readonly id: string;
}

/** El detalle de un comprobante. Mientras pueda cambiar solo, se vuelve a leer cada 5 segundos (punto 17). */
@Component({
  selector: 'app-comprobante-panel',
  imports: [Aviso, Boton, CancelarSustituir, ComprobanteVista, Esqueleto],
  template: `
    @if (error(); as e) {
      <ui-aviso tono="peligro" data-error-comprobante>
        {{ e.mensaje }}
        <button uiBoton type="button" (click)="cargar()">Reintentar</button>
      </ui-aviso>
    }
    @if (comprobante(); as c) {
      <app-comprobante-vista [comprobante]="c" />
      @if (aviso(); as a) {
        <ui-aviso tono="informacion" data-hecho>{{ a }}</ui-aviso>
      }
      @if (sustitutoId(); as s) {
        <button uiBoton type="button" data-ver-sustituto (click)="ver(s)">Ver el sustituto</button>
      }
      @if (modo(); as m) {
        <app-cancelar-sustituir
          [comprobante]="c"
          [modo]="m"
          (releer)="cargar()"
          (cancelado)="alCancelar($event)"
          (sustituido)="alSustituir($event)"
          (volver)="modo.set(null)"
        />
      } @else if (puedeCambiar() && c.estado === 'timbrado') {
        <div class="acciones">
          @if (c.tipo === 'ingreso') {
            <button uiBoton type="button" data-abrir-sustituir (click)="abrir('sustituir')">
              Corregir y sustituir
            </button>
          }
          <button
            uiBoton
            type="button"
            variante="destructivo"
            data-abrir-cancelar
            (click)="abrir('cancelar')"
          >
            Cancelar comprobante
          </button>
        </div>
      }
    } @else if (!error()) {
      <ui-esqueleto tipo="lineas" [cantidad]="6" texto="Cargando el comprobante" />
    }
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ComprobantePanel {
  private readonly api = inject(FiscalServicio);
  private readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeComprobantePanel;
  protected readonly comprobante = signal<Comprobante | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  private readonly sesion = inject(SesionServicio);
  private readonly id = signal(this.datos.id);
  protected readonly modo = signal<ModoDeCambio | null>(null);
  protected readonly aviso = signal<string | null>(null);
  protected readonly sustitutoId = signal<string | null>(null);
  /** `acciones` llega vacía: se decide con el permiso de la sesión y el estado; el servidor es la autoridad. */
  protected readonly puedeCambiar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_FIS.cancelar),
  );

  constructor() {
    void this.cargar();
    const detener = repetir(
      inject(INTERVALOS_FISCALES).dialogo,
      () => {
        const c = this.comprobante();
        return c !== null && sigueEnMovimiento(c.estado);
      },
      () => this.cargar(),
    );
    inject(DestroyRef).onDestroy(detener);
  }

  protected abrir(modo: ModoDeCambio): void {
    this.aviso.set(null);
    this.sustitutoId.set(null);
    this.modo.set(modo);
  }

  protected alCancelar(c: Comprobante): void {
    this.modo.set(null);
    this.comprobante.set(c);
    this.aviso.set('La cancelación quedó pedida.');
  }

  protected alSustituir(r: ResultadoDeFacturar): void {
    this.modo.set(null);
    const s = r.comprobante;
    this.sustitutoId.set(s.id);
    this.aviso.set(
      r.yaExistia && s.estado === 'timbrado'
        ? `El sustituto ${s.serie}${s.folio} ya estaba timbrado: se volvió a pedir la cancelación de este comprobante.`
        : `Sustituto ${s.serie}${s.folio} registrado. Este comprobante sigue vigente hasta que el sustituto se timbre; entonces se pide su cancelación.`,
    );
    void this.cargar();
  }

  protected ver(id: string): void {
    this.id.set(id);
    this.aviso.set(null);
    this.sustitutoId.set(null);
    this.comprobante.set(null);
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    const id = this.id();
    const r = await this.api.obtenerComprobante(id);
    if (id !== this.id()) return;
    if (r.ok) {
      this.comprobante.set(r.valor);
      this.error.set(null);
    } else this.error.set(r.error);
  }
}

export function abrirComprobanteFiscal(superposicion: SuperposicionServicio, id: string) {
  return superposicion.abrirPanel<void, DatosDeComprobantePanel>(ComprobantePanel, {
    titulo: 'Comprobante fiscal',
    datos: { id },
  });
}
