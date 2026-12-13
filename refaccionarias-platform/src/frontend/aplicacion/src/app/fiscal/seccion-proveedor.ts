import {
  afterEveryRender,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  inject,
  output,
  signal,
  computed,
} from '@angular/core';
import { IntentoLogico } from '@nucleo';
import type {
  AmbienteDeProveedor,
  CredencialConfigurada,
  DatosDeProveedor,
  ErrorDeApi,
  ProveedorConfigurado,
  PruebaDeProveedor,
} from '@nucleo/fiscal';
import { FiscalServicio } from '@nucleo/fiscal';
import { Aviso, Boton, Campo, EstadoVacio, Esqueleto, Insignia, NotificacionServicio } from '@ui';
import { OpcionSegmentada, Segmentado } from '@ui/pesados';
import { mostrarFecha } from '../ter-cat/comun';

const AMBIENTES: OpcionSegmentada<AmbienteDeProveedor>[] = [
  { valor: 'pruebas', etiqueta: 'Pruebas' },
  { valor: 'produccion', etiqueta: 'Producción' },
];

// SPEC-FIS-002 §5.2 (R7): el prefijo de la llave dice el ambiente.
const PREFIJOS: Readonly<Record<AmbienteDeProveedor, string>> = {
  pruebas: 'sk_test_',
  produccion: 'sk_live_',
};

/**
 * IT-594: el id del emisor en el proveedor (`merchantId`, SPEC-FIS-002 §6 y `fis/0009`) viaja en `PUT /emisor/proveedor` como
 * `emisorEnProveedor` y vuelve en `GET /emisor` y en la respuesta. No es secreto. Los tipos de `@nucleo/fiscal` aún no lo
 * declaran (fuera de la reserva de IT-594), así que se amplían aquí.
 */
interface ConEmisorEnProveedor {
  readonly emisorEnProveedor?: string | null;
}
type Credencial = CredencialConfigurada & ConEmisorEnProveedor;

/** Mismo criterio que el servidor (`EmisorEnProveedor.Validar`): 1 a 64 caracteres visibles, sin espacios ni «|». */
const LARGO_EMISOR = 64;
const EMISOR_VALIDO = /^[!-{}~]+$/;

/** Sin respuesta del servidor no se sabe si se guardó: la captura se conserva para repetirla igual. */
const SIN_RESPUESTA = new Set(['sin-red', 'servidor']);

/**
 * Proveedor de timbrado (IT-433; SPEC-FIS-002 §5.2): ambiente, llave de API de solo escritura, «Probar» y estado. La llave
 * nunca se muestra, no se lee del servidor y no queda en la pantalla una vez enviada: el campo se limpia con cualquier
 * respuesta del servidor y solo se conserva si no hubo respuesta, para repetir el envío con la misma clave.
 */
@Component({
  selector: 'app-seccion-proveedor',
  imports: [Aviso, Boton, Campo, EstadoVacio, Esqueleto, Insignia, Segmentado],
  template: `
    @if (cargando()) {
      <ui-esqueleto />
    } @else if (errorDeCarga(); as e) {
      <ui-estado-vacio variante="error" [titulo]="e.mensaje">
        <button uiBoton accion type="button" (click)="cargar()">Reintentar</button>
      </ui-estado-vacio>
    } @else {
      <form class="formulario seccion" novalidate data-proveedor (submit)="guardar($event)">
        <h3>Proveedor de timbrado</h3>
        <p class="ayuda">
          Proveedor: CFDI Express. La llave solo se escribe: no se vuelve a mostrar. Al guardarla,
          CFDI Express queda como el proveedor que timbra y sella las facturas del emisor.
        </p>
        <ui-segmentado
          etiqueta="Ambiente"
          [opciones]="ambientes"
          [valor]="ambiente()"
          (valorChange)="elegirAmbiente($event ?? ambiente())"
        />
        <p data-estado>
          @if (estado(); as c) {
            @if (c.configurada) {
              <ui-insignia
                tono="correcto"
                [texto]="
                  c.actualizadaEn ? 'Llave guardada el ' + fecha(c.actualizadaEn) : 'Llave guardada'
                "
              />
            } @else {
              <ui-insignia tono="advertencia" texto="Sin llave guardada" />
            }
          }
        </p>
        @if (errorGuardar(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            @if (e.recargar) {
              <button uiBoton type="button" (click)="cargar()">Cargar lo vigente</button>
            }
          </ui-aviso>
        }
        <div data-llave>
          <ui-campo
            etiqueta="Llave de API"
            tipo="password"
            [marcador]="'Empieza con ' + prefijo()"
            [(valor)]="llave"
            [error]="errorDeLlave()"
          />
        </div>
        <div data-emisor-proveedor>
          <ui-campo
            etiqueta="Id del emisor en CFDI Express"
            marcador="Como aparece en el tablero del proveedor"
            [(valor)]="emisorEnProveedor"
            [error]="errorDeEmisor()"
          />
        </div>
        <div class="acciones">
          <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
            Guardar llave
          </button>
          <button
            uiBoton
            type="button"
            data-probar
            [disabled]="ocupado() || !estado().configurada"
            (click)="probar()"
          >
            Probar
          </button>
        </div>
        @if (prueba(); as p) {
          <ui-aviso [tono]="tonoDePrueba(p)" data-prueba>{{ p.mensaje }}</ui-aviso>
        }
        @if (errorProbar(); as e) {
          <ui-aviso tono="peligro" data-error-probar>{{ e.mensaje }}</ui-aviso>
        }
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
export class SeccionProveedor {
  private readonly api = inject(FiscalServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly raiz = inject<ElementRef<HTMLElement>>(ElementRef);

  /** Algo se guardó: la lista de preparación cambia. */
  readonly cambio = output<void>();

  protected readonly ambientes = AMBIENTES;
  protected readonly cargando = signal(true);
  protected readonly ocupado = signal(false);
  protected readonly errorDeCarga = signal<ErrorDeApi | null>(null);
  protected readonly errorGuardar = signal<ErrorDeApi | null>(null);
  protected readonly errorProbar = signal<ErrorDeApi | null>(null);
  protected readonly errorDeLlave = signal<string | null>(null);
  protected readonly errorDeEmisor = signal<string | null>(null);
  protected readonly prueba = signal<PruebaDeProveedor | null>(null);

  protected readonly ambiente = signal<AmbienteDeProveedor>('pruebas');
  /** Lo único que vive aquí de la llave: lo que se está escribiendo, hasta que el servidor responde. */
  protected readonly llave = signal('');
  /** Id del emisor en el proveedor del ambiente a la vista; se precarga con el guardado. */
  protected readonly emisorEnProveedor = signal('');
  private readonly credenciales = signal<readonly Credencial[]>([]);
  /** `version` que devolvió el guardado de este ambiente en esta visita (el servidor no la da al leer). */
  private readonly versiones = new Map<AmbienteDeProveedor, number>();
  protected readonly estado = computed<Credencial>(
    () =>
      this.credenciales().find((c) => c.ambiente === this.ambiente()) ?? {
        proveedor: 'cfdiexpress',
        ambiente: this.ambiente(),
        configurada: false,
      },
  );
  protected readonly prefijo = computed(() => PREFIJOS[this.ambiente()]);

  private readonly intento = new IntentoLogico();

  constructor() {
    afterEveryRender(() => this.sinAutocompletar());
    void this.cargar();
  }

  protected fecha(iso: string): string {
    return mostrarFecha(iso);
  }

  protected tonoDePrueba(p: PruebaDeProveedor): 'informacion' | 'peligro' | 'advertencia' {
    if (p.resultado === 'correcta') return 'informacion';
    return p.resultado === 'cuentaDetenida' ? 'peligro' : 'advertencia';
  }

  protected async cargar(): Promise<void> {
    this.cargando.set(true);
    this.errorDeCarga.set(null);
    this.errorGuardar.set(null);
    const r = await this.api.obtenerEmisor();
    this.cargando.set(false);
    // 404: todavía no hay emisor, por lo tanto tampoco llave.
    if (!r.ok && r.error.clase !== 'no-existe') {
      this.errorDeCarga.set(r.error);
      return;
    }
    this.credenciales.set(r.ok ? ((r.valor.credenciales ?? []) as readonly Credencial[]) : []);
    if (r.ok && r.valor.ambiente !== 'simulado') this.ambiente.set(r.valor.ambiente);
    this.versiones.clear();
    this.precargarEmisor();
  }

  private precargarEmisor(): void {
    this.emisorEnProveedor.set(this.estado().emisorEnProveedor ?? '');
    this.errorDeEmisor.set(null);
  }

  protected elegirAmbiente(a: AmbienteDeProveedor): void {
    if (a === this.ambiente()) return;
    // Otra llave es otra captura: lo escrito para el ambiente anterior no se arrastra.
    this.llave.set('');
    this.errorDeLlave.set(null);
    this.errorGuardar.set(null);
    this.prueba.set(null);
    this.errorProbar.set(null);
    this.ambiente.set(a);
    this.precargarEmisor();
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.errorGuardar.set(null);
    this.prueba.set(null);
    const ambiente = this.ambiente();
    const llave = this.llave().trim();
    if (!llave) {
      this.errorDeLlave.set('Escribe la llave de API.');
      return;
    }
    if (!llave.startsWith(PREFIJOS[ambiente]) || llave.length === PREFIJOS[ambiente].length) {
      this.errorDeLlave.set(
        `La llave de ${ambiente === 'pruebas' ? 'pruebas' : 'producción'} empieza con ${PREFIJOS[ambiente]}.`,
      );
      return;
    }
    this.errorDeLlave.set(null);
    // Vacío: el servidor conserva el guardado (nulo conserva).
    const emisor = this.emisorEnProveedor().trim();
    if (emisor && (emisor.length > LARGO_EMISOR || !EMISOR_VALIDO.test(emisor))) {
      this.errorDeEmisor.set(
        `Hasta ${LARGO_EMISOR} caracteres, sin espacios ni «|»: cópielo del tablero del proveedor.`,
      );
      return;
    }
    this.errorDeEmisor.set(null);
    const version = this.versiones.get(ambiente);
    const cuerpo: DatosDeProveedor & ConEmisorEnProveedor = {
      proveedor: 'cfdiexpress' as const,
      ambiente,
      credencial: { llaveApi: llave },
      ...(version !== undefined ? { version } : {}),
      ...(emisor ? { emisorEnProveedor: emisor } : {}),
    };
    this.ocupado.set(true);
    // La huella de idempotencia se calcula sin la llave: ni siquiera un resumen de ella queda en la pantalla.
    const sinLlave = { proveedor: cuerpo.proveedor, ambiente, version, emisor };
    const r = await this.intento.ejecutar(sinLlave, (k) => this.api.guardarProveedor(cuerpo, k));
    this.ocupado.set(false);
    if (!r.ok) {
      this.errorGuardar.set(r.error);
      // Sin respuesta no se sabe si se guardó: se conserva lo escrito para repetirlo igual.
      if (!SIN_RESPUESTA.has(r.error.clase)) this.llave.set('');
      return;
    }
    this.llave.set('');
    const guardado: ProveedorConfigurado & ConEmisorEnProveedor = r.valor;
    this.versiones.set(guardado.ambiente, guardado.version);
    this.credenciales.update((l) => [
      ...l.filter((c) => c.ambiente !== guardado.ambiente),
      {
        proveedor: guardado.proveedor,
        ambiente: guardado.ambiente,
        configurada: guardado.configurada,
        actualizadaEn: guardado.actualizadaEn,
        emisorEnProveedor: guardado.emisorEnProveedor ?? null,
      },
    ]);
    if (guardado.ambiente === this.ambiente()) this.precargarEmisor();
    this.notificaciones.mostrar('Llave del proveedor guardada');
    this.cambio.emit();
  }

  protected async probar(): Promise<void> {
    if (this.ocupado()) return;
    this.ocupado.set(true);
    this.prueba.set(null);
    this.errorProbar.set(null);
    const ambiente = this.ambiente();
    const r = await this.api.probarProveedor(ambiente);
    this.ocupado.set(false);
    // Si cambió de ambiente mientras esperaba, el resultado ya no es de lo que se ve.
    if (ambiente !== this.ambiente()) return;
    if (r.ok) this.prueba.set(r.valor);
    else this.errorProbar.set(r.error);
  }

  /** El Design System no expone `autocomplete`: se fija en el campo para que el navegador no guarde ni sugiera la llave. */
  private sinAutocompletar(): void {
    const campo = this.raiz.nativeElement.querySelector('[data-llave] input');
    campo?.setAttribute('autocomplete', 'new-password');
    campo?.setAttribute('spellcheck', 'false');
    campo?.setAttribute('autocapitalize', 'off');
  }
}
