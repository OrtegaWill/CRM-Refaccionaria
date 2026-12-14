import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  inject,
  signal,
} from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { FiscalServicio } from '@nucleo/fiscal';
import type { Comprobante, ErrorDeApi, ResultadoDeFacturar } from '@nucleo/fiscal';
import { Aviso, Boton, DATOS_SUPERPOSICION, Esqueleto, SuperposicionServicio } from '@ui';
import { AtenderComprobante, type Atendido, type ModoDeAtencion } from './atender-comprobante';
import {
  INTERVALOS_FISCALES,
  ESTADOS_DE_COMPROBANTE,
  repetir,
  sigueEnMovimiento,
} from './comprobante-comun';
import { CancelarSustituir, type ModoDeCambio } from './cancelar-sustituir';
import { ComprobanteVista } from './comprobante-vista';
import { PERMISOS_FIS } from './permisos';
import { ReintentarNota } from './reintentar-nota';

/** El detalle trae además los intentos anterior y siguiente de una nota de crédito (enmienda de DEC-195). */
type ComprobanteConIntentos = Comprobante & {
  readonly reintentoDe?: IntentoRelacionado | null;
  readonly reintentadoPor?: IntentoRelacionado | null;
};

interface IntentoRelacionado {
  readonly id: string;
  readonly folio: string;
  readonly estado: string;
}

export interface DatosDeComprobantePanel {
  readonly id: string;
}

/** El detalle de un comprobante. Mientras pueda cambiar solo, se vuelve a leer cada 5 segundos (punto 17). */
@Component({
  selector: 'app-comprobante-panel',
  imports: [
    AtenderComprobante,
    Aviso,
    Boton,
    CancelarSustituir,
    ComprobanteVista,
    Esqueleto,
    ReintentarNota,
  ],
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
      @if (c.reintentoDe; as r) {
        <button uiBoton type="button" data-ver-anterior (click)="ver(r.id)">
          Ver el intento anterior {{ r.folio }}
        </button>
      }
      @if (c.reintentadoPor; as r) {
        <button uiBoton type="button" data-ver-reintento (click)="ver(r.id)">
          Ver el nuevo intento {{ r.folio }}
        </button>
      }
      @if (reintentando()) {
        <app-reintentar-nota
          [comprobante]="c"
          (releer)="cargar()"
          (reintentado)="alReintentar($event)"
          (volver)="dejarDeReintentar()"
        />
      } @else if (c.acciones.includes('reintentar')) {
        <div class="acciones">
          <button
            uiBoton
            type="button"
            variante="primario"
            data-abrir-reintentar
            (click)="reintentar()"
          >
            Volver a emitir la nota de crédito
          </button>
        </div>
      }
      @if (atencion(); as a) {
        <app-atender-comprobante
          [comprobante]="c"
          [modo]="a"
          (releer)="cargar()"
          (atendido)="alAtender($event)"
          (volver)="dejarDeAtender(a)"
        />
      } @else if (atenciones().length) {
        <div class="acciones">
          @for (a of atenciones(); track a) {
            <button
              uiBoton
              type="button"
              [variante]="a === 'descartar' ? 'destructivo' : 'secundario'"
              [attr.data-abrir]="a"
              (click)="atender(a)"
            >
              {{ rotulos[a] }}
            </button>
          }
        </div>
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
          @if (c.tipo === 'ingreso' && !amparaVarias()) {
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
        @if (c.tipo === 'ingreso' && amparaVarias()) {
          <p class="ayuda" data-consolidado-sin-sustituir>
            Este comprobante ampara varias ventas y no se corrige con un sustituto: cancélalo y
            vuelve a facturar.
          </p>
        }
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
  protected readonly comprobante = signal<ComprobanteConIntentos | null>(null);
  protected readonly reintentando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  private readonly sesion = inject(SesionServicio);
  private readonly id = signal(this.datos.id);
  protected readonly modo = signal<ModoDeCambio | null>(null);
  protected readonly aviso = signal<string | null>(null);
  protected readonly sustitutoId = signal<string | null>(null);
  /** Cancelar y sustituir se deciden con el permiso de la sesión y el estado; el servidor es la autoridad. */
  protected readonly puedeCambiar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_FIS.cancelar),
  );

  /** IT-624: un consolidado que ampara activamente más de una venta no se sustituye (SPEC-VEN-004 §5); solo cuentan las filas `ampara` activas. */
  protected readonly amparaVarias = computed(
    () =>
      (this.comprobante()?.documentos ?? []).filter((d) => d.papel === 'ampara' && d.activo)
        .length > 1,
  );

  protected readonly atencion = signal<ModoDeAtencion | null>(null);
  protected readonly rotulos: Readonly<Record<ModoDeAtencion, string>> = {
    descartar: 'Descartar de la cola',
    verificar: 'Verificar con el proveedor',
    resolver: 'Resolver a mano',
  };
  /**
   * `acciones` dice si se puede descartar o verificar. Resolver no viene en la lista: es el comprobante que se está
   * confirmando (`verificar`) y además pide atención (punto 8, caso 4).
   */
  protected readonly atenciones = computed<readonly ModoDeAtencion[]>(() => {
    const c = this.comprobante();
    if (!c) return [];
    const lista: ModoDeAtencion[] = [];
    if (c.acciones.includes('descartar')) lista.push('descartar');
    if (c.acciones.includes('verificar')) {
      lista.push('verificar');
      if (c.estado === 'porConfirmar' && c.requiereAtencion) lista.push('resolver');
    }
    return lista;
  });
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly inyector = inject(Injector);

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

  protected atender(a: ModoDeAtencion): void {
    this.aviso.set(null);
    this.sustitutoId.set(null);
    this.modo.set(null);
    this.atencion.set(a);
  }

  /** El foco regresa al botón que abrió la acción. */
  protected dejarDeAtender(a: ModoDeAtencion): void {
    this.atencion.set(null);
    afterNextRender(
      () => this.anfitrion.nativeElement.querySelector<HTMLElement>(`[data-abrir="${a}"]`)?.focus(),
      { injector: this.inyector },
    );
  }

  protected alAtender({ modo, comprobante }: Atendido): void {
    this.atencion.set(null);
    this.comprobante.set(comprobante);
    const quedo = `El comprobante quedó: ${ESTADOS_DE_COMPROBANTE[comprobante.estado].texto}.`;
    this.aviso.set(
      modo === 'descartar'
        ? 'El comprobante se descartó y la venta quedó libre.'
        : modo === 'verificar'
          ? `Se consultó al proveedor. ${quedo}`
          : `La resolución quedó registrada. ${quedo}`,
    );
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

  protected reintentar(): void {
    this.aviso.set(null);
    this.sustitutoId.set(null);
    this.reintentando.set(true);
  }

  /** El foco regresa al botón que abrió el reintento. */
  protected dejarDeReintentar(): void {
    this.reintentando.set(false);
    afterNextRender(
      () =>
        this.anfitrion.nativeElement.querySelector<HTMLElement>('[data-abrir-reintentar]')?.focus(),
      { injector: this.inyector },
    );
  }

  protected alReintentar(c: Comprobante): void {
    this.ver(c.id);
    this.aviso.set(`Nota de crédito ${c.serie}${c.folio} registrada. Se timbrará sola.`);
  }

  protected ver(id: string): void {
    this.reintentando.set(false);
    this.id.set(id);
    this.atencion.set(null);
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
