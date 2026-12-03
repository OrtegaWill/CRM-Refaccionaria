import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { IntentoLogico } from '@nucleo';
import { AutomotrizServicio } from '@nucleo/automotriz';
import type { ErrorDeApi, VehiculoDeUnidad } from '@nucleo/automotriz';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  Esqueleto,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import type { UnidadResumen } from '../terceros/secciones-de-unidad';
import { soloCambios } from '../ter-cat/comun';
import { capturaDeLaSesion } from '../inventarios/captura-sesion';
import { describirVehiculo } from './comun-aut';
import { PasosDeVehiculo, VehiculoElegido } from './pasos-de-vehiculo';
import { detalleDeError } from './valores';

/** Una serie con el formato de 17 caracteres sin I, O ni Q solo se anota; si no lo tiene se guarda igual (duda 3). */
const SERIE_ESTANDAR = /^[A-HJ-NPR-Z0-9]{17}$/;

/** Mayúsculas y sin espacios, como las guarda el servidor. */
const compactar = (t: string): string => t.replace(/\s+/g, '').toUpperCase();

/**
 * Vehículo de la unidad del cliente (SPEC-AUT-001 §5.1, FR-AUT-011 y 012; DEC-054), con `ter.unidad.administrar`. La
 * unidad es la de TER; AUT solo agrega el vehículo, la placa y el número de serie. **Placa y serie son opcionales**: una
 * unidad sin ellos se admite y el mostrador atiende a quien no trae el dato (DEC-127, punto 9). Una serie con formato
 * extraño avisa y no bloquea; no se decodifica. Una serie repetida la rechaza el servidor y lo dice.
 */
@Component({
  selector: 'app-vehiculo-de-unidad',
  imports: [Aviso, Boton, Campo, Esqueleto, PasosDeVehiculo],
  template: `
    @if (cargando()) {
      <ui-esqueleto tipo="lineas" />
    } @else if (errorCarga(); as e) {
      <ui-aviso tono="peligro" data-error>
        {{ e.mensaje }}
        <button uiBoton type="button" (click)="cargar()">Reintentar</button>
      </ui-aviso>
    } @else {
      <form class="formulario" novalidate (submit)="guardar($event)">
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            @for (d of detalle(); track d) {
              <span class="ayuda" data-detalle>{{ d }}</span>
            }
          </ui-aviso>
        }
        @if (advertencias().length > 0) {
          <ui-aviso tono="advertencia" data-advertencia-servidor>
            El número de serie no tiene el formato estándar de 17 caracteres; se guardó igual.
          </ui-aviso>
        }
        <p class="texto" data-actual>
          Vehículo actual: <strong>{{ textoVehiculo() }}</strong>
        </p>
        @if (cambiandoVehiculo()) {
          <app-pasos-de-vehiculo (elegida)="elegir($event)" />
        } @else {
          <div class="acciones">
            <button
              uiBoton
              type="button"
              data-cambiar-vehiculo
              (click)="cambiandoVehiculo.set(true)"
            >
              {{ configuracionId() ? 'Cambiar vehículo' : 'Elegir vehículo' }}
            </button>
            @if (configuracionId()) {
              <button
                uiBoton
                type="button"
                variante="fantasma"
                data-quitar-vehiculo
                (click)="quitar()"
              >
                Quitar vehículo
              </button>
            }
          </div>
        }
        <ui-campo etiqueta="Placa (opcional)" [(valor)]="placa" />
        <ui-campo etiqueta="Número de serie (opcional)" [(valor)]="serie" />
        @if (serieExtrana() && advertencias().length === 0) {
          <ui-aviso tono="advertencia" data-aviso-serie>
            Este número de serie no tiene el formato estándar (17 caracteres, sin I, O ni Q). Puedes
            guardarlo igual.
          </ui-aviso>
        }
        <p class="ayuda">La placa y el número de serie no son obligatorios.</p>
        <div class="acciones">
          <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(false)">
            Cancelar
          </button>
          <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
            Guardar vehículo
          </button>
        </div>
      </form>
    }
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class VehiculoDeUnidadPanel {
  private readonly api = inject(AutomotrizServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly unidad = (inject(DATOS_SUPERPOSICION) as { unidad: UnidadResumen }).unidad;
  private readonly intento = new IntentoLogico();

  protected readonly cargando = signal(true);
  protected readonly errorCarga = signal<ErrorDeApi | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly detalle = signal<string[]>([]);
  protected readonly ocupado = signal(false);
  protected readonly advertencias = signal<readonly { codigo: string }[]>([]);
  protected readonly cambiandoVehiculo = signal(false);

  private actual: VehiculoDeUnidad | null = null;
  protected readonly configuracionId = signal<string | null>(null);
  private readonly elegido = signal<VehiculoElegido | null>(null);
  protected readonly placa = signal('');
  protected readonly serie = signal('');
  protected readonly textoVehiculo = computed(() => {
    const e = this.elegido();
    if (e) return describirVehiculo(e);
    const c = this.actual?.configuracion;
    return this.configuracionId() && c ? describirVehiculo(c) : 'Sin vehículo registrado';
  });
  protected readonly serieExtrana = computed(() => {
    const s = compactar(this.serie());
    return s !== '' && !SERIE_ESTANDAR.test(s);
  });

  constructor() {
    // El vehículo y los datos capturados no pasan a la siguiente persona: se borran y se cierra el panel.
    capturaDeLaSesion(
      () => false,
      () => {
        this.actual = null;
        this.configuracionId.set(null);
        this.elegido.set(null);
        this.placa.set('');
        this.serie.set('');
        this.advertencias.set([]);
        this.ref.cerrar(false);
      },
    );
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    this.cargando.set(true);
    this.errorCarga.set(null);
    const r = await this.api.obtenerVehiculoDeUnidad(this.unidad.id);
    this.cargando.set(false);
    if (!r.ok) return this.errorCarga.set(r.error);
    this.actual = r.valor;
    this.configuracionId.set(r.valor.configuracionId);
    this.placa.set(r.valor.placa ?? '');
    this.serie.set(r.valor.numeroSerie ?? '');
  }

  protected elegir(v: VehiculoElegido): void {
    this.elegido.set(v);
    this.configuracionId.set(v.configuracionId);
    this.cambiandoVehiculo.set(false);
  }

  protected quitar(): void {
    this.elegido.set(null);
    this.configuracionId.set(null);
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado() || !this.actual) return;
    this.error.set(null);
    this.detalle.set([]);
    this.advertencias.set([]);
    const nuevo = {
      configuracionId: this.configuracionId(),
      numeroSerie: compactar(this.serie()) || null,
      placa: compactar(this.placa()) || null,
    };
    // Sin datos de vehículo (versión 0) se crea con lo que haya; con versión, solo lo que cambió.
    const previo = this.actual;
    const base = previo.version > 0 ? soloCambios(nuevo, previo) : sinNulos(nuevo);
    const cuerpo = previo.version > 0 ? { ...base, version: previo.version } : base;
    this.ocupado.set(true);
    const r = await this.intento.ejecutar(cuerpo, (k) =>
      this.api.guardarVehiculoDeUnidad(this.unidad.id, cuerpo, k),
    );
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      this.detalle.set(detalleDeError(r.error.cuerpo));
      return;
    }
    this.notificaciones.mostrar('Vehículo guardado');
    if ((r.valor.advertencias ?? []).some((a) => a.codigo === 'aut.unidad.serie_no_estandar')) {
      // Se guardó igual: se queda el panel abierto para que se lea el aviso.
      this.actual = r.valor;
      this.advertencias.set(r.valor.advertencias ?? []);
      return;
    }
    this.ref.cerrar(true);
  }
}

/** Al crear no se mandan campos vacíos. */
function sinNulos<T extends object>(o: T): Partial<T> {
  return Object.fromEntries(Object.entries(o).filter(([, v]) => v !== null)) as Partial<T>;
}
