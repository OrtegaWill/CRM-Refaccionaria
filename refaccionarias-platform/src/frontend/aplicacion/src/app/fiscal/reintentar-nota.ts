import { HttpClient } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  Injectable,
  afterNextRender,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { EnvioCongelado, type EnvioResuelto } from '@nucleo/comun/envio-congelado';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { conClave, llamarApi, parametros } from '@nucleo/comun/llamar-api';
import { ENTORNO } from '@nucleo/configuracion/entorno';
import { MENSAJES_FIS, errorDeCampo } from '@nucleo/fiscal';
import type {
  Comprobante,
  ConsultaDeComprobantes,
  ErrorDeApi,
  PaginaDeComprobantes,
  ResultadoApi,
} from '@nucleo/fiscal';
import { Aviso, Boton, Campo, DATOS_SUPERPOSICION, RefSuperposicion } from '@ui';
import { map } from 'rxjs';
import { capturaDeLaSesion, guardarCierreDelPanel } from '../inventarios/captura-sesion';
import { MOTIVOS_DE_ESPERA } from './comprobante-comun';

export interface PeticionDeReintento {
  readonly comprobanteId: string;
  readonly motivo: string;
  readonly version: number;
}

/** Tope del motivo, el mismo que valida el servidor. */
const MAXIMO = 300;

const MENSAJES: Readonly<Record<string, string>> = {
  ...MENSAJES_FIS,
  'fis.nota_credito.ya_reintentada':
    'Esta nota de crédito ya se volvió a emitir. Se reintenta el último intento.',
  'fis.nota_credito.ya_viva': 'La devolución ya tiene otra nota de crédito vigente.',
  'fis.nota_credito.en_espera': 'Todavía no se puede emitir la nota de crédito. No se guardó nada.',
};

/**
 * El reintento de una nota de crédito (IT-161; SPEC-FIS-001, enmienda de DEC-195): su ruta y la lista de las que están por
 * rehacer. Vive aquí, en código diferido, y usa las mismas piezas que `@nucleo/fiscal`.
 */
@Injectable({ providedIn: 'root' })
export class ReintentoDeNotaServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/fis/comprobantes`;
  }

  /** 201 responde el egreso nuevo; 200, `{ yaExistia: true, comprobante }`. No espera al proveedor. */
  reintentar(
    id: string,
    d: PeticionDeReintento,
    clave: string,
  ): Promise<ResultadoApi<Comprobante>> {
    return llamarApi(
      this.http
        .post<Comprobante | { readonly comprobante: Comprobante }>(
          `${this.base}/${encodeURIComponent(id)}/reintentar`,
          d,
          conClave(clave),
        )
        .pipe(map((r) => ('comprobante' in r ? r.comprobante : r))),
      MENSAJES,
    );
  }

  /** `GET /comprobantes?reintentable=true` con los demás filtros de la lista. */
  listarPorRehacer(c: ConsultaDeComprobantes): Promise<ResultadoApi<PaginaDeComprobantes>> {
    return llamarApi(
      this.http.get<PaginaDeComprobantes>(this.base, {
        params: parametros(c, {
          reintentable: true,
          q: c.q,
          tipo: c.tipo,
          estado: c.estado,
          requiereAtencion: c.requiereAtencion,
          desde: c.desde,
          hasta: c.hasta,
        }),
      }),
      MENSAJES,
    );
  }
}

interface Espera {
  readonly texto: string;
  readonly queHacer: string;
  readonly faltantes: readonly string[];
}

/** El `motivo` y los `faltantes` de `fis.nota_credito.en_espera`, en palabras. */
function esperaDe(e: ErrorDeApi): Espera | null {
  if (e.codigo !== 'fis.nota_credito.en_espera') return null;
  const motivo = e.cuerpo?.['motivo'];
  const conocido = typeof motivo === 'string' ? MOTIVOS_DE_ESPERA[motivo] : undefined;
  const faltantes = e.cuerpo?.['faltantes'];
  return {
    texto: conocido?.texto ?? 'Falta algo para poder emitirla.',
    queHacer: conocido?.queHacer ?? 'Revisa la configuración fiscal.',
    faltantes: Array.isArray(faltantes)
      ? faltantes.map((f: { mensaje?: unknown }) => String(f?.mensaje ?? ''))
      : [],
  };
}

/**
 * Volver a emitir la nota de crédito de un egreso rechazado, descartado o cancelado (IT-161; BR-FIS-003): qué pasó y qué
 * hacer, el motivo y la confirmación. Si el servidor responde que está en espera, dice por qué y no deja confirmar. Con la
 * respuesta perdida el envío queda congelado y solo se repite igual (L27). Nada se repite solo.
 */
@Component({
  selector: 'app-reintentar-nota',
  imports: [Aviso, Boton, Campo],
  template: `
    @let c = comprobante();
    <form class="formulario" novalidate (submit)="enviar($event)">
      <h3>Volver a emitir la nota de crédito</h3>
      <ui-aviso tono="advertencia" titulo="Qué pasó" data-que-paso>
        @switch (c.estado) {
          @case ('rechazado') {
            {{ c.rechazo?.mensaje ?? 'El proveedor rechazó la nota de crédito.' }}
          }
          @case ('descartado') {
            Se retiró de la cola sin timbrarse.
          }
          @default {
            La nota de crédito se canceló.
          }
        }
        <p><strong>Qué hacer:</strong> {{ queHacer() }}</p>
      </ui-aviso>
      <p class="texto">
        Se arma una nota nueva con los datos vigentes y entra a la cola. La anterior no cambia.
      </p>
      <ui-campo
        etiqueta="Qué se corrigió"
        [(valor)]="motivo"
        [error]="errorDeMotivo()"
        [deshabilitado]="bloqueado() || !!espera()"
      />
      @if (espera(); as x) {
        <ui-aviso tono="peligro" titulo="Todavía no se puede emitir" data-en-espera>
          {{ x.texto }} No se guardó nada.
          <p><strong>Qué hacer:</strong> {{ x.queHacer }}</p>
          @if (x.faltantes.length) {
            <ul>
              @for (f of x.faltantes; track f) {
                <li>{{ f }}</li>
              }
            </ul>
          }
        </ui-aviso>
      } @else if (error(); as e) {
        <ui-aviso tono="peligro" data-error-reintento>{{ e.mensaje }}</ui-aviso>
      }
      @if (bloqueado()) {
        <ui-aviso tono="advertencia" titulo="No llegó la respuesta del servidor" data-sin-respuesta>
          No se sabe si la nota quedó registrada. Repite el mismo envío; no se emite dos veces.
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
            variante="primario"
            data-confirmar
            [disabled]="ocupado() || !!espera()"
          >
            Volver a emitir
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
export class ReintentarNota {
  private readonly api = inject(ReintentoDeNotaServicio);
  private readonly congelado = new EnvioCongelado<null, ResultadoApi<Comprobante>>();
  private readonly comprobanteId = uuidV7();
  private terminado = false;

  readonly comprobante = input.required<Comprobante>();
  readonly releer = output<void>();
  readonly reintentado = output<Comprobante>();
  readonly volver = output<void>();

  protected readonly motivo = signal('');
  protected readonly errorDeMotivo = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly espera = signal<Espera | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly bloqueado = this.congelado.porConfirmar;

  protected queHacer(): string {
    return (
      this.comprobante().rechazo?.queHacer ??
      'Corrige lo que motivó el problema y vuelve a emitir la nota de crédito.'
    );
  }

  constructor() {
    const hay = () => !this.terminado && (this.bloqueado() || this.motivo().trim() !== '');
    capturaDeLaSesion(hay, () => {
      this.congelado.descartar();
      this.motivo.set('');
      this.salir();
    });
    if (inject(DATOS_SUPERPOSICION, { optional: true })) {
      guardarCierreDelPanel(inject<RefSuperposicion<void>>(RefSuperposicion), hay);
    }
    const anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
    afterNextRender(() => anfitrion.nativeElement.querySelector<HTMLElement>('input')?.focus());
  }

  protected salir(): void {
    this.terminado = true;
    this.volver.emit();
  }

  protected async enviar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado() || this.bloqueado() || this.espera()) return;
    this.error.set(null);
    this.errorDeMotivo.set(null);
    const motivo = this.motivo().trim();
    if (!motivo || motivo.length > MAXIMO) {
      this.errorDeMotivo.set(`Es obligatorio, hasta ${MAXIMO} caracteres.`);
      return;
    }
    const { id, version } = this.comprobante();
    const cuerpo = { comprobanteId: this.comprobanteId, motivo, version };
    this.ocupado.set(true);
    this.resolver(await this.congelado.enviar(null, (k) => this.api.reintentar(id, cuerpo, k)));
  }

  protected async repetir(): Promise<void> {
    if (this.ocupado()) return;
    this.ocupado.set(true);
    this.error.set(null);
    this.resolver(await this.congelado.reintentar());
  }

  private resolver(envio: EnvioResuelto<null, ResultadoApi<Comprobante>> | null): void {
    this.ocupado.set(false);
    if (!envio) return;
    const r = envio.resultado;
    if (r.ok) {
      this.terminado = true;
      this.reintentado.emit(r.valor);
      return;
    }
    // Sin respuesta definitiva: el aviso de envío congelado ya lo dice.
    if (envio.destino === 'por-confirmar') return;
    const e = r.error;
    this.espera.set(esperaDe(e));
    if (e.clase === 'version') {
      this.error.set({
        ...e,
        mensaje: 'El comprobante cambió. Se volvió a leer: revísalo y envía de nuevo.',
      });
      this.releer.emit();
      return;
    }
    this.error.set(e);
    this.errorDeMotivo.set(errorDeCampo(e, 'motivo'));
    if (e.clase === 'conflicto') this.releer.emit();
  }
}
