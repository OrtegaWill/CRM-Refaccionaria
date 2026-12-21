import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { formatearNumero } from '@nucleo/formato/formato';
import { Aviso } from '@ui/aviso/aviso';
import { Boton } from '@ui/boton/boton';
import { CODIGO_SESION_CONFIRMAR } from '../portal.mensajes';
import { PublicacionServicio } from '../publicacion.servicio';
import {
  CODIGO_BORRADOR_CAMBIO,
  EXPLICACION_RESTAURAR,
  LARGO_MAXIMO_DE_NOTA,
  MENSAJE_CON_FALTANTES,
  MENSAJE_NOTA_LARGA,
  MENSAJE_NOTA_VACIA,
  MENSAJE_PUBLICAR_CANCELADO,
  MENSAJE_RESTAURAR_CANCELADO,
  MENSAJE_SIN_HUELLA,
  MENSAJE_SIN_RESPUESTA,
  textoDePublicada,
  textoDeRestaurada,
  type DetalleDePublicacion,
  type ErrorDePublicacion,
  type PeticionDePublicar,
  type ResultadoDePublicar,
} from '../publicacion.tipos';
import type { FaltanteDelBorrador } from '../versiones.tipos';

interface Aviso_ {
  readonly tono: 'correcto' | 'peligro' | 'advertencia';
  readonly texto: string;
  readonly detalle?: readonly DetalleDePublicacion[];
}

let siguienteId = 0;

/** La nota recortada, o el error de su regla (obligatoria, 500 como máximo). */
function validarNota(nota: string): { nota: string } | { error: string } {
  const recortada = nota.trim();
  if (!recortada) return { error: MENSAJE_NOTA_VACIA };
  if (recortada.length > LARGO_MAXIMO_DE_NOTA) return { error: MENSAJE_NOTA_LARGA };
  return { nota: recortada };
}

/** Qué hacer con un error: el 403 `portal.sesion.confirmar` aquí ya es el segundo factor cancelado (el interceptor lo pidió). */
function avisoDeError(e: ErrorDePublicacion, cancelado: string): Aviso_ {
  if (e.codigo === CODIGO_SESION_CONFIRMAR) return { tono: 'peligro', texto: cancelado };
  return { tono: 'peligro', texto: e.mensaje, ...(e.detalle ? { detalle: e.detalle } : {}) };
}

const ESTILOS = `
  :host { display: flex; flex-direction: column; gap: var(--space-3); }
  h2, h3, p { margin: 0; }
  .campo { display: flex; flex-direction: column; gap: var(--space-1); }
  textarea {
    min-height: 5rem;
    padding: var(--space-2);
    border: 1px solid var(--border);
    border-radius: var(--radius-md);
    background: inherit;
    color: inherit;
    font: inherit;
  }
  .acciones { display: flex; flex-wrap: wrap; gap: var(--space-3); }
  .confirmacion {
    display: flex;
    flex-direction: column;
    gap: var(--space-3);
    padding: var(--space-4);
    border: 1px solid var(--border);
    border-radius: var(--radius-md);
  }
  .error { color: var(--danger, currentColor); }
  [tabindex='-1']:focus-visible { outline: 2px solid var(--focus-ring, currentColor); outline-offset: 2px; }
`;

/**
 * «Publicar» del borrador (enmienda de la política de precios F5b; IT-707; `POST /versiones` de IT-701). Deshabilitado sin
 * huella o con faltantes; nota obligatoria; confirmación con resumen antes de enviar, y el servidor pide repetir el segundo
 * factor (lo resuelve el interceptor). Un solo envío en vuelo. Un 409 avisa y pide recargar: nunca reintenta con otra
 * huella. Sin respuesta, el envío queda congelado y solo se repite igual.
 */
@Component({
  selector: 'app-portal-publicar-version',
  imports: [Aviso, Boton],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [ESTILOS],
  template: `
    <h2 [id]="id + '-titulo'">Publicar el borrador</h2>
    @if (bloqueo(); as motivo) {
      <p [id]="id + '-bloqueo'" data-bloqueo>{{ motivo }}</p>
    }
    <div class="campo">
      <label [for]="id + '-nota'">Nota de la versión (obligatoria)</label>
      <textarea
        [id]="id + '-nota'"
        data-nota
        [value]="nota()"
        [disabled]="paso() === 'confirmar'"
        [attr.aria-invalid]="errorNota() ? 'true' : null"
        [attr.aria-describedby]="errorNota() ? id + '-nota-error' : id + '-nota-cuenta'"
        (input)="escribir($event)"
      ></textarea>
      <span [id]="id + '-nota-cuenta'">{{ nota().trim().length }} de {{ largo }} caracteres</span>
      @if (errorNota(); as t) {
        <p class="error" [id]="id + '-nota-error'" role="alert" data-error-nota>{{ t }}</p>
      }
    </div>
    @if (paso() === 'editar') {
      <div class="acciones">
        <button
          uiBoton
          type="button"
          variante="primario"
          data-publicar
          [disabled]="bloqueo() !== null"
          [attr.aria-describedby]="bloqueo() ? id + '-bloqueo' : null"
          (click)="pedirConfirmacion()"
        >
          Publicar
        </button>
      </div>
    } @else {
      <div
        class="confirmacion"
        role="alertdialog"
        data-confirmacion
        [attr.aria-labelledby]="id + '-confirmar'"
        [attr.aria-describedby]="id + '-resumen'"
        (keydown.escape)="cancelar()"
      >
        <h3 [id]="id + '-confirmar'" tabindex="-1" data-titulo-confirmacion>
          ¿Publicar a todas las sucursales?
        </h3>
        <p [id]="id + '-resumen'" data-resumen-publicar>{{ resumen() }}</p>
        <p>Al confirmar, el portal te pedirá repetir tu segundo factor.</p>
        <div class="acciones">
          <button
            uiBoton
            type="button"
            variante="primario"
            data-confirmar
            [disabled]="enVuelo()"
            (click)="enviar()"
          >
            {{
              enVuelo() ? 'Publicando…' : sinRespuesta() ? 'Repetir el mismo envío' : 'Sí, publicar'
            }}
          </button>
          @if (!sinRespuesta()) {
            <button
              uiBoton
              type="button"
              variante="fantasma"
              data-cancelar
              [disabled]="enVuelo()"
              (click)="cancelar()"
            >
              No publicar
            </button>
          }
        </div>
      </div>
    }
    @if (aviso(); as a) {
      <div tabindex="-1" data-resultado [attr.data-tono]="a.tono">
        <ui-aviso [tono]="a.tono">
          {{ a.texto }}
          @if (a.detalle; as lista) {
            <ul>
              @for (d of lista; track d.campo + d.mensaje) {
                <li data-detalle>{{ d.campo }}: {{ d.mensaje }}</li>
              }
            </ul>
          }
        </ui-aviso>
      </div>
    }
  `,
})
export class PublicarVersion {
  private readonly servicio = inject(PublicacionServicio);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly id = `portal-publicar-${++siguienteId}`;
  protected readonly largo = LARGO_MAXIMO_DE_NOTA;

  /** La empresa que el servidor usó para las diferencias (`DiferenciasDelBorrador.empresaId`): nunca una por omisión. */
  readonly empresaId = input.required<string>();
  readonly ambito = input.required<string>();
  readonly huella = input.required<string | null>();
  readonly base = input.required<{
    readonly numero: number;
    readonly publicadaEn: string;
  } | null>();
  readonly faltantes = input.required<readonly FaltanteDelBorrador[]>();
  /** Fracción de 0 a 1 (`proporcionDePreciosQueCambian`); nula si el ámbito no detalla precios. */
  readonly proporcion = input<number | null>(null);
  /** Cuántos precios cambian (`pagina.totalPrecios`); nulo si el ámbito no detalla precios. */
  readonly precios = input<number | null>(null);

  readonly publicada = output<ResultadoDePublicar>();
  readonly recargar = output<void>();

  protected readonly nota = signal('');
  protected readonly errorNota = signal<string | null>(null);
  protected readonly paso = signal<'editar' | 'confirmar'>('editar');
  protected readonly enVuelo = signal(false);
  protected readonly sinRespuesta = signal(false);
  protected readonly aviso = signal<Aviso_ | null>(null);
  /** El envío congelado al pedir la confirmación: lo que se confirma es lo que se manda, y la repetición es idéntica. */
  private envio: { readonly empresaId: string; readonly peticion: PeticionDePublicar } | null =
    null;
  private vuelo = false;

  protected readonly bloqueo = computed(() => {
    if (!this.empresaId() || !this.ambito() || !this.huella()) return MENSAJE_SIN_HUELLA;
    if (this.faltantes().length > 0) return MENSAJE_CON_FALTANTES;
    return null;
  });

  protected readonly resumen = computed(() => {
    const b = this.base();
    const inicio = b ? `Contra la versión ${b.numero}` : 'Es la primera publicación';
    const x = this.precios();
    const y = this.proporcion();
    if (x === null || y === null) return `${inicio}. Este ámbito no detalla precios.`;
    const pct = formatearNumero(Math.round(y * 10000) / 100, 2);
    return `${inicio}, ${x} ${x === 1 ? 'precio cambia' : 'precios cambian'} (${pct} %).`;
  });

  protected escribir(evento: Event): void {
    this.nota.set((evento.target as HTMLTextAreaElement).value);
    this.errorNota.set(null);
  }

  protected pedirConfirmacion(): void {
    if (this.paso() !== 'editar' || this.vuelo || this.bloqueo() !== null) return;
    const v = validarNota(this.nota());
    if ('error' in v) {
      this.errorNota.set(v.error);
      this.enfocar(`#${this.id}-nota`);
      return;
    }
    this.envio = {
      empresaId: this.empresaId(),
      peticion: { ambito: this.ambito(), nota: v.nota, huellaDelBorrador: this.huella()! },
    };
    this.aviso.set(null);
    this.paso.set('confirmar');
    this.enfocar('[data-titulo-confirmacion]');
  }

  protected cancelar(): void {
    if (this.vuelo || this.sinRespuesta()) return;
    this.envio = null;
    this.paso.set('editar');
    this.enfocar('[data-publicar]');
  }

  protected async enviar(): Promise<void> {
    const envio = this.envio;
    if (this.vuelo || envio === null) return;
    // Lo confirmado ya no es el borrador de la pantalla: se vuelve a ver antes de publicar (la repetición sin respuesta no).
    if (
      !this.sinRespuesta() &&
      (this.bloqueo() !== null || envio.peticion.huellaDelBorrador !== this.huella())
    ) {
      this.terminar({ tono: 'peligro', texto: MENSAJE_SIN_HUELLA });
      return;
    }
    this.vuelo = true;
    this.enVuelo.set(true);
    const r = await this.servicio.publicar(envio.empresaId, envio.peticion);
    this.vuelo = false;
    this.enVuelo.set(false);
    if (r.ok) {
      this.nota.set('');
      this.terminar({ tono: 'correcto', texto: textoDePublicada(r.valor) });
      this.publicada.emit(r.valor);
      return;
    }
    if (r.error.estado === 0) {
      this.sinRespuesta.set(true);
      this.aviso.set({ tono: 'advertencia', texto: MENSAJE_SIN_RESPUESTA });
      this.enfocar('[data-confirmar]');
      return;
    }
    this.terminar(avisoDeError(r.error, MENSAJE_PUBLICAR_CANCELADO));
    if (r.error.codigo === CODIGO_BORRADOR_CAMBIO) this.recargar.emit();
  }

  private terminar(aviso: Aviso_): void {
    this.envio = null;
    this.sinRespuesta.set(false);
    this.paso.set('editar');
    this.aviso.set(aviso);
    this.enfocar('[data-resultado]');
  }

  private enfocar(selector: string): void {
    setTimeout(() => this.anfitrion.nativeElement.querySelector<HTMLElement>(selector)?.focus());
  }
}

/**
 * «Restaurar» una versión (IT-707; `POST /versiones/{numero}/restaurar` de IT-701): publica de nuevo su contenido con un
 * número nuevo. Explica que no cambia el borrador. Nota obligatoria, confirmación explícita, segundo factor por el
 * interceptor y un solo envío en vuelo; sin respuesta, solo se repite igual.
 */
@Component({
  selector: 'app-portal-restaurar-version',
  imports: [Aviso, Boton],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [ESTILOS],
  template: `
    @if (!abierto()) {
      <div class="acciones">
        <button
          uiBoton
          type="button"
          data-restaurar
          [disabled]="!empresaId() || !ambito()"
          [attr.aria-label]="'Restaurar la versión ' + numero()"
          (click)="abrir()"
        >
          Restaurar
        </button>
      </div>
    } @else {
      <div
        class="confirmacion"
        role="alertdialog"
        data-confirmacion-restaurar
        [attr.aria-labelledby]="id + '-titulo'"
        [attr.aria-describedby]="id + '-explicacion'"
        (keydown.escape)="cancelar()"
      >
        <h3 [id]="id + '-titulo'" tabindex="-1" data-titulo-restaurar>
          ¿Restaurar la versión {{ numero() }}?
        </h3>
        <p [id]="id + '-explicacion'" data-explicacion>{{ explicacion }}</p>
        <p>Al confirmar, el portal te pedirá repetir tu segundo factor.</p>
        <div class="campo">
          <label [for]="id + '-nota'">Nota de la restauración (obligatoria)</label>
          <textarea
            [id]="id + '-nota'"
            data-nota-restaurar
            [value]="nota()"
            [disabled]="enVuelo() || sinRespuesta()"
            [attr.aria-invalid]="errorNota() ? 'true' : null"
            [attr.aria-describedby]="errorNota() ? id + '-nota-error' : null"
            (input)="escribir($event)"
          ></textarea>
          @if (errorNota(); as t) {
            <p class="error" [id]="id + '-nota-error'" role="alert" data-error-nota>{{ t }}</p>
          }
        </div>
        @if (avisoEnPanel(); as t) {
          <div tabindex="-1" data-aviso-panel-restaurar>
            <ui-aviso tono="peligro">{{ t }}</ui-aviso>
          </div>
        }
        <div class="acciones">
          <button
            uiBoton
            type="button"
            variante="primario"
            data-confirmar-restaurar
            [disabled]="enVuelo()"
            (click)="enviar()"
          >
            {{
              enVuelo()
                ? 'Restaurando…'
                : sinRespuesta()
                  ? 'Repetir el mismo envío'
                  : 'Sí, restaurar'
            }}
          </button>
          @if (!sinRespuesta()) {
            <button
              uiBoton
              type="button"
              variante="fantasma"
              data-cancelar-restaurar
              [disabled]="enVuelo()"
              (click)="cancelar()"
            >
              No restaurar
            </button>
          }
        </div>
      </div>
    }
    @if (aviso(); as a) {
      <div tabindex="-1" data-resultado-restaurar [attr.data-tono]="a.tono">
        <ui-aviso [tono]="a.tono">
          {{ a.texto }}
          @if (a.detalle; as lista) {
            <ul>
              @for (d of lista; track d.campo + d.mensaje) {
                <li data-detalle>{{ d.campo }}: {{ d.mensaje }}</li>
              }
            </ul>
          }
        </ui-aviso>
      </div>
    }
  `,
})
export class RestaurarVersion {
  private readonly servicio = inject(PublicacionServicio);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly id = `portal-restaurar-${++siguienteId}`;
  protected readonly explicacion = EXPLICACION_RESTAURAR;

  readonly numero = input.required<number>();
  readonly ambito = input.required<string>();
  /** La empresa que el servidor usó para las diferencias: nunca una por omisión. */
  readonly empresaId = input.required<string>();

  readonly restaurada = output<ResultadoDePublicar>();

  protected readonly abierto = signal(false);
  protected readonly nota = signal('');
  protected readonly errorNota = signal<string | null>(null);
  protected readonly enVuelo = signal(false);
  protected readonly sinRespuesta = signal(false);
  protected readonly aviso = signal<Aviso_ | null>(null);
  /** Aviso del 422 sin campo de nota: se muestra dentro del panel, que sigue abierto con la nota escrita. */
  protected readonly avisoEnPanel = signal<string | null>(null);
  private envio: {
    readonly numero: number;
    readonly empresaId: string;
    readonly ambito: string;
    readonly nota: string;
  } | null = null;
  private vuelo = false;

  protected escribir(evento: Event): void {
    this.nota.set((evento.target as HTMLTextAreaElement).value);
    this.errorNota.set(null);
  }

  protected abrir(): void {
    this.aviso.set(null);
    this.abierto.set(true);
    this.enfocar('[data-titulo-restaurar]');
  }

  protected cancelar(): void {
    if (this.vuelo || this.sinRespuesta()) return;
    this.cerrar();
    this.enfocar('[data-restaurar]');
  }

  protected async enviar(): Promise<void> {
    if (this.vuelo) return;
    if (!this.sinRespuesta()) {
      const v = validarNota(this.nota());
      if ('error' in v) {
        this.errorNota.set(v.error);
        this.enfocar(`#${this.id}-nota`);
        return;
      }
      if (!this.empresaId() || !this.ambito()) return;
      this.envio = {
        numero: this.numero(),
        empresaId: this.empresaId(),
        ambito: this.ambito(),
        nota: v.nota,
      };
    }
    const envio = this.envio;
    if (envio === null) return;
    this.vuelo = true;
    this.enVuelo.set(true);
    this.avisoEnPanel.set(null);
    const r = await this.servicio.restaurar(envio.numero, envio.empresaId, envio.ambito, {
      nota: envio.nota,
    });
    this.vuelo = false;
    this.enVuelo.set(false);
    if (r.ok) {
      this.terminar({ tono: 'correcto', texto: textoDeRestaurada(r.valor, envio.numero) });
      this.restaurada.emit(r.valor);
      return;
    }
    if (r.error.estado === 0) {
      this.sinRespuesta.set(true);
      this.aviso.set({ tono: 'advertencia', texto: MENSAJE_SIN_RESPUESTA });
      this.enfocar('[data-confirmar-restaurar]');
      return;
    }
    if (r.error.estado === 422) {
      // El panel sigue abierto con la nota escrita: el servidor rechazó algo, no la operación.
      const porNota = r.error.campos?.['nota'];
      if (porNota) {
        this.errorNota.set(porNota);
        this.enfocar(`#${this.id}-nota`);
      } else {
        this.avisoEnPanel.set(avisoDeError(r.error, MENSAJE_RESTAURAR_CANCELADO).texto);
        this.enfocar('[data-aviso-panel-restaurar]');
      }
      return;
    }
    this.terminar(avisoDeError(r.error, MENSAJE_RESTAURAR_CANCELADO));
  }

  private cerrar(): void {
    this.envio = null;
    this.sinRespuesta.set(false);
    this.nota.set('');
    this.errorNota.set(null);
    this.avisoEnPanel.set(null);
    this.abierto.set(false);
  }

  private terminar(aviso: Aviso_): void {
    this.cerrar();
    this.aviso.set(aviso);
    this.enfocar('[data-resultado-restaurar]');
  }

  private enfocar(selector: string): void {
    setTimeout(() => this.anfitrion.nativeElement.querySelector<HTMLElement>(selector)?.focus());
  }
}
