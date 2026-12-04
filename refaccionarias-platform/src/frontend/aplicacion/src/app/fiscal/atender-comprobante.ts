import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  afterNextRender,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { EnvioCongelado, type EnvioResuelto } from '@nucleo/comun/envio-congelado';
import { FiscalServicio, errorDeCampo } from '@nucleo/fiscal';
import type { Comprobante, ErrorDeApi, ResultadoApi } from '@nucleo/fiscal';
import { Aviso, Boton, Campo, DATOS_SUPERPOSICION, RefSuperposicion } from '@ui';
import { capturaDeLaSesion, guardarCierreDelPanel } from '../inventarios/captura-sesion';

export type ModoDeAtencion = 'descartar' | 'verificar' | 'resolver';

export interface Atendido {
  readonly modo: ModoDeAtencion;
  readonly comprobante: Comprobante;
}

type Resultado = 'timbrado' | 'noTimbrado';

/** Tope del motivo y de las observaciones, el mismo que valida el servidor. */
const MAXIMO = 500;
const FOLIO_FISCAL = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/** En estos rechazos la razón exacta la da el servidor. */
const CON_MENSAJE_DEL_SERVIDOR = new Set([
  'fis.comprobante.ya_enviado',
  'fis.comprobante.transicion_no_valida',
  'fis.comprobante.no_descargado',
]);

const TEXTOS: Readonly<Record<ModoDeAtencion, { titulo: string; boton: string }>> = {
  descartar: { titulo: 'Descartar comprobante', boton: 'Descartar' },
  verificar: { titulo: 'Verificar con el proveedor', boton: 'Consultar al proveedor' },
  resolver: { titulo: 'Resolver a mano', boton: 'Guardar la resolución' },
};

const RESULTADOS: readonly { readonly clave: Resultado; readonly texto: string }[] = [
  { clave: 'timbrado', texto: 'Sí se timbró: tengo el folio fiscal' },
  { clave: 'noTimbrado', texto: 'No se timbró: comprobé en el portal que no existe' },
];

/**
 * Descartar de la cola, verificar y resolver a mano un comprobante (IT-139; SPEC-FIS-001 §6.1 puntos 6 y 8). Cada acción
 * se confirma aquí; las reglas las decide el servidor. Con la respuesta perdida el envío queda congelado y solo se repite
 * igual (L27). Un 409 no se reenvía: se vuelve a leer el comprobante.
 */
@Component({
  selector: 'app-atender-comprobante',
  imports: [Aviso, Boton, Campo],
  template: `
    <form class="formulario" novalidate (submit)="enviar($event)">
      <h3>{{ textos[modo()].titulo }}</h3>
      @switch (modo()) {
        @case ('descartar') {
          <p class="texto">
            Sale de la cola sin timbrarse y libera la venta, que puede facturarse de nuevo. No se
            puede deshacer.
          </p>
        }
        @case ('verificar') {
          <p class="texto">
            Se consulta al proveedor qué pasó con el envío. No vuelve a enviarlo a timbrar.
          </p>
        }
        @case ('resolver') {
          <p class="texto">
            Úsalo solo después de comprobar en el portal del proveedor o del SAT. Si se declara que
            no se timbró y sí existe, podría timbrarse dos veces.
          </p>
          <fieldset class="seccion" data-resultados [disabled]="bloqueado()">
            <legend>Qué se comprobó</legend>
            @for (r of resultados; track r.clave) {
              <label class="casilla-fila">
                <input
                  type="radio"
                  name="resultado-de-la-resolucion"
                  [value]="r.clave"
                  [checked]="resultado() === r.clave"
                  (change)="resultado.set(r.clave)"
                />
                {{ r.texto }}
              </label>
            }
          </fieldset>
          @if (errorDeResultado(); as e) {
            <p class="ayuda" role="alert" data-error-resultado>{{ e }}</p>
          }
          @if (resultado() === 'timbrado') {
            <ui-campo
              etiqueta="Folio fiscal"
              [(valor)]="uuid"
              [error]="errorDeUuid()"
              [deshabilitado]="bloqueado()"
            />
          }
        }
      }
      @if (modo() !== 'verificar') {
        <ui-campo
          [etiqueta]="modo() === 'descartar' ? 'Por qué se descarta' : 'Qué se comprobó y dónde'"
          [(valor)]="nota"
          [error]="errorDeNota()"
          [deshabilitado]="bloqueado()"
        />
      }
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-atencion>{{ e.mensaje }}</ui-aviso>
      }
      @if (bloqueado()) {
        <ui-aviso tono="advertencia" titulo="No llegó la respuesta del servidor" data-sin-respuesta>
          No se sabe si la solicitud quedó registrada. Repite el mismo envío; no se aplica dos
          veces.
        </ui-aviso>
        <div class="acciones">
          <button
            uiBoton
            type="button"
            variante="primario"
            data-repetir
            [disabled]="ocupado()"
            (click)="repetir()"
          >
            Repetir el mismo envío
          </button>
        </div>
      } @else {
        <div class="acciones">
          <button
            uiBoton
            type="button"
            variante="fantasma"
            data-volver
            [disabled]="ocupado()"
            (click)="salir()"
          >
            Volver
          </button>
          <button
            uiBoton
            type="submit"
            data-confirmar
            [variante]="modo() === 'descartar' ? 'destructivo' : 'primario'"
            [disabled]="ocupado()"
          >
            {{ textos[modo()].boton }}
          </button>
        </div>
      }
    </form>
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AtenderComprobante {
  private readonly api = inject(FiscalServicio);
  private readonly congelado = new EnvioCongelado<ModoDeAtencion, ResultadoApi<Comprobante>>();
  private terminado = false;

  readonly comprobante = input.required<Comprobante>();
  readonly modo = input.required<ModoDeAtencion>();
  readonly releer = output<void>();
  readonly atendido = output<Atendido>();
  readonly volver = output<void>();

  protected readonly textos = TEXTOS;
  protected readonly resultados = RESULTADOS;
  protected readonly resultado = signal<Resultado | null>(null);
  protected readonly uuid = signal('');
  protected readonly nota = signal('');
  protected readonly errorDeResultado = signal<string | null>(null);
  protected readonly errorDeUuid = signal<string | null>(null);
  protected readonly errorDeNota = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly bloqueado = this.congelado.porConfirmar;

  constructor() {
    const hay = () =>
      !this.terminado &&
      (this.bloqueado() || this.nota().trim() !== '' || this.uuid().trim() !== '');
    capturaDeLaSesion(hay, () => {
      this.congelado.descartar();
      this.nota.set('');
      this.uuid.set('');
      this.salir();
    });
    if (inject(DATOS_SUPERPOSICION, { optional: true })) {
      guardarCierreDelPanel(inject<RefSuperposicion<void>>(RefSuperposicion), hay);
    }
    const anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
    afterNextRender(() =>
      anfitrion.nativeElement.querySelector<HTMLElement>('input, [data-confirmar]')?.focus(),
    );
  }

  protected salir(): void {
    this.terminado = true;
    this.volver.emit();
  }

  protected async enviar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado() || this.bloqueado()) return;
    this.limpiarErrores();
    const modo = this.modo();
    const { id, version } = this.comprobante();
    const nota = this.nota().trim();
    if (modo !== 'verificar' && (!nota || nota.length > MAXIMO)) {
      this.errorDeNota.set(`Es obligatorio, hasta ${MAXIMO} caracteres.`);
    }
    const resultado = this.resultado();
    const uuid = this.uuid().trim();
    if (modo === 'resolver' && !resultado) this.errorDeResultado.set('Elige qué se comprobó.');
    if (modo === 'resolver' && resultado === 'timbrado' && !FOLIO_FISCAL.test(uuid)) {
      this.errorDeUuid.set('Captura el folio fiscal completo, de 36 caracteres.');
    }
    if (this.errorDeNota() || this.errorDeResultado() || this.errorDeUuid()) return;
    let llamada: (clave: string) => Promise<ResultadoApi<Comprobante>>;
    if (modo === 'verificar') {
      llamada = (k) => this.api.verificar(id, version, k);
    } else if (modo === 'descartar') {
      const cuerpo = { motivo: nota, version };
      llamada = (k) => this.api.descartar(id, cuerpo, k);
    } else {
      const cuerpo = {
        resultado: resultado!,
        ...(resultado === 'timbrado' ? { uuid } : {}),
        observaciones: nota,
        version,
      };
      llamada = (k) => this.api.resolver(id, cuerpo, k);
    }
    this.ocupado.set(true);
    this.resolverEnvio(await this.congelado.enviar(modo, llamada));
  }

  protected async repetir(): Promise<void> {
    if (this.ocupado()) return;
    this.ocupado.set(true);
    this.error.set(null);
    this.resolverEnvio(await this.congelado.reintentar());
  }

  private resolverEnvio(
    envio: EnvioResuelto<ModoDeAtencion, ResultadoApi<Comprobante>> | null,
  ): void {
    this.ocupado.set(false);
    if (!envio) return;
    const r = envio.resultado;
    if (r.ok) {
      this.terminado = true;
      this.atendido.emit({ modo: envio.datos, comprobante: r.valor });
      return;
    }
    // Sin respuesta definitiva: el aviso de envío congelado ya lo dice.
    if (envio.destino === 'por-confirmar') return;
    this.explicar(r.error);
  }

  private explicar(e: ErrorDeApi): void {
    if (e.clase === 'version') {
      this.error.set({
        ...e,
        mensaje: 'El comprobante cambió. Se volvió a leer: revísalo y envía de nuevo.',
      });
      this.releer.emit();
      return;
    }
    const delServidor = e.cuerpo?.['mensaje'];
    this.error.set(
      e.codigo && CON_MENSAJE_DEL_SERVIDOR.has(e.codigo) && typeof delServidor === 'string'
        ? { ...e, mensaje: delServidor }
        : e,
    );
    this.errorDeUuid.set(errorDeCampo(e, 'uuid'));
    this.errorDeNota.set(errorDeCampo(e, this.modo() === 'descartar' ? 'motivo' : 'observaciones'));
    if (e.clase === 'conflicto') this.releer.emit();
  }

  private limpiarErrores(): void {
    this.error.set(null);
    this.errorDeResultado.set(null);
    this.errorDeUuid.set(null);
    this.errorDeNota.set(null);
  }
}
