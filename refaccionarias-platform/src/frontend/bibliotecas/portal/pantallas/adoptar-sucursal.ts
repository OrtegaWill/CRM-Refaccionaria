import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  afterNextRender,
  inject,
  output,
  signal,
} from '@angular/core';
import { Aviso } from '@ui/aviso/aviso';
import { Boton } from '@ui/boton/boton';
import { OrganizacionServicio } from '../organizacion.servicio';
import type { FichaDeAdopcion, SucursalAdoptada } from '../organizacion.tipos';
import {
  CODIGO_DATOS_INVALIDOS,
  CODIGO_NO_EXISTE,
  MENSAJE_ADOPCION_SIN_CONFIRMAR,
  MENSAJE_FICHA_ALTERADA,
  MENSAJE_FICHA_DEMASIADO_LARGA,
  MENSAJE_FICHA_DE_OTRA_ORGANIZACION,
  MENSAJE_FICHA_NO_LEGIBLE,
  MENSAJE_FICHA_OTRO_FORMATO,
  MENSAJE_FICHA_VACIA,
  mensajeDeFichaConDatosNoValidos,
} from '../portal.mensajes';
import type { ErrorDelPortal } from '../portal.tipos';
import { ESTILOS_PORTAL } from './estilos';

/** El límite de cuerpo de `POST /sucursales/adoptar` en el servidor. */
const LIMITE_DE_CUERPO = 8 * 1024;
const FORMATO = 1;

type Lectura = { readonly ficha: FichaDeAdopcion } | { readonly error: string };

const esObjeto = (v: unknown): v is Record<string, unknown> =>
  typeof v === 'object' && v !== null && !Array.isArray(v);
const conTextos = (v: unknown, ...nombres: string[]): v is Record<string, unknown> =>
  esObjeto(v) && nombres.every((n) => typeof v[n] === 'string');

/**
 * Lee lo pegado lo suficiente para enseñarlo. No comprueba el resumen ni la validez de los datos: eso lo decide el
 * servidor, y el objeto se le manda como se leyó.
 */
export function leerFicha(texto: string): Lectura {
  const limpio = texto.trim();
  if (!limpio) return { error: MENSAJE_FICHA_VACIA };
  let f: unknown;
  try {
    f = JSON.parse(limpio);
  } catch {
    return { error: MENSAJE_FICHA_NO_LEGIBLE };
  }
  if (!esObjeto(f) || typeof f['formato'] !== 'number') return { error: MENSAJE_FICHA_NO_LEGIBLE };
  if (f['formato'] !== FORMATO) return { error: MENSAJE_FICHA_OTRO_FORMATO };
  const { organizacion, empresa, sucursal } = f;
  if (
    !conTextos(organizacion, 'id', 'nombre') ||
    !conTextos(empresa, 'id', 'razonSocial', 'identificadorFiscal', 'moneda', 'zonaHoraria') ||
    typeof empresa['preciosConImpuesto'] !== 'boolean' ||
    !conTextos(sucursal, 'id', 'codigo', 'nombre') ||
    !(sucursal['zonaHoraria'] === null || typeof sucursal['zonaHoraria'] === 'string') ||
    typeof f['resumen'] !== 'string'
  )
    return { error: MENSAJE_FICHA_NO_LEGIBLE };
  if (new TextEncoder().encode(JSON.stringify({ ficha: f })).length > LIMITE_DE_CUERPO)
    return { error: MENSAJE_FICHA_DEMASIADO_LARGA };
  return { ficha: f as unknown as FichaDeAdopcion };
}

/** El texto de cada rechazo del servidor en esta pantalla; los `core.adopcion.*` ya vienen traducidos del servicio. */
function mensajeDelRechazo(error: ErrorDelPortal): string {
  if (error.codigo === CODIGO_NO_EXISTE) return MENSAJE_FICHA_DE_OTRA_ORGANIZACION;
  if (error.codigo === CODIGO_DATOS_INVALIDOS && error.campos) {
    if (error.campos['ficha']) return MENSAJE_FICHA_ALTERADA;
    return mensajeDeFichaConDatosNoValidos(Object.values(error.campos).join(' '));
  }
  return error.mensaje;
}

/**
 * «Adoptar sucursal existente» (SPEC-SYN-003 §7.1; IT-727c): pegar la ficha, revisar los datos y confirmar. Nada se envía
 * antes de confirmar. Sin respuesta (red o error del servidor) no se sabe si se adoptó: la ficha queda fija y confirmar
 * otra vez no duplica nada.
 */
@Component({
  selector: 'app-portal-adoptar-sucursal',
  imports: [Aviso, Boton],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [
    ESTILOS_PORTAL,
    `
      .tarjeta {
        max-width: 48rem;
      }
      .pegado {
        display: flex;
        flex-direction: column;
        gap: var(--space-1);
      }
      textarea {
        min-height: 10rem;
        padding: var(--space-2);
        border: 1px solid var(--border);
        border-radius: var(--radius-md);
        background: inherit;
        color: inherit;
        font-family: var(--font-mono);
      }
      dl {
        display: grid;
        grid-template-columns: max-content 1fr;
        gap: var(--space-1) var(--space-3);
        margin: 0;
      }
      dd {
        margin: 0;
        overflow-wrap: anywhere;
      }
      .error {
        color: var(--danger, inherit);
        margin: 0;
      }
    `,
  ],
  template: `
    <form
      novalidate
      class="tarjeta"
      aria-labelledby="portal-adoptar"
      (submit)="enviar($event)"
      (keydown.escape)="cancelar()"
    >
      <h2 id="portal-adoptar">Adoptar sucursal existente</h2>
      @if (ficha(); as f) {
        <h3 id="portal-adoptar-revision" tabindex="-1">Revise los datos antes de confirmar</h3>
        <dl data-revision aria-labelledby="portal-adoptar-revision">
          <dt>Organización</dt>
          <dd>{{ f.organizacion.nombre }}</dd>
          <dt>Razón social</dt>
          <dd>{{ f.empresa.razonSocial }}</dd>
          <dt>Identificador fiscal</dt>
          <dd>{{ f.empresa.identificadorFiscal }}</dd>
          <dt>Moneda</dt>
          <dd>{{ f.empresa.moneda }}</dd>
          <dt>Zona horaria de la empresa</dt>
          <dd>{{ f.empresa.zonaHoraria }}</dd>
          <dt>Precios con impuesto</dt>
          <dd>{{ f.empresa.preciosConImpuesto ? 'Sí' : 'No' }}</dd>
          <dt>Código de la sucursal</dt>
          <dd>{{ f.sucursal.codigo }}</dd>
          <dt>Nombre de la sucursal</dt>
          <dd>{{ f.sucursal.nombre }}</dd>
          <dt>Zona horaria de la sucursal</dt>
          <dd>{{ f.sucursal.zonaHoraria ?? 'La de la empresa' }}</dd>
        </dl>
        <p>
          La empresa y la sucursal se crearán con estos datos y quedarán en solo lectura hasta que
          se acepte la línea base. Si algo no es correcto, corríjalo en la sucursal y genere la
          ficha otra vez.
        </p>
      } @else {
        <div class="pegado">
          <label for="portal-ficha">Ficha de adopción</label>
          <p id="portal-ficha-ayuda">
            Pegue el contenido completo del archivo que emitió la sucursal (ficha.json).
          </p>
          <textarea
            id="portal-ficha"
            spellcheck="false"
            autocomplete="off"
            [value]="texto()"
            [attr.aria-invalid]="errorDeFicha() ? 'true' : null"
            [attr.aria-describedby]="
              errorDeFicha() ? 'portal-ficha-ayuda portal-ficha-error' : 'portal-ficha-ayuda'
            "
            (input)="texto.set($any($event.target).value)"
          ></textarea>
          @if (errorDeFicha(); as t) {
            <p class="error" id="portal-ficha-error" role="alert">{{ t }}</p>
          }
        </div>
      }
      @if (error(); as t) {
        <ui-aviso tono="peligro" data-error-adopcion>{{ t }}</ui-aviso>
      }
      <div class="acciones">
        <button uiBoton type="submit" variante="primario" [disabled]="enviando()">
          @if (!ficha()) {
            Revisar ficha
          } @else if (enviando()) {
            Adoptando…
          } @else if (sinConfirmar()) {
            Confirmar otra vez
          } @else {
            Confirmar y adoptar
          }
        </button>
        @if (ficha() && !sinConfirmar()) {
          <button uiBoton type="button" [disabled]="enviando()" (click)="cambiar()">
            Cambiar la ficha
          </button>
        }
        <button
          uiBoton
          type="button"
          variante="fantasma"
          [disabled]="enviando()"
          (click)="cancelar()"
        >
          Cancelar
        </button>
      </div>
    </form>
  `,
})
export class AdoptarSucursalDelPortal {
  private readonly org = inject(OrganizacionServicio);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);

  /** Se cerró sin adoptar; verdadero si algo se envió y conviene releer las listas. */
  readonly cerrada = output<boolean>();
  readonly adoptada = output<SucursalAdoptada>();

  protected readonly texto = signal('');
  protected readonly ficha = signal<FichaDeAdopcion | null>(null);
  protected readonly errorDeFicha = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly enviando = signal(false);
  protected readonly sinConfirmar = signal(false);
  private enviada = false;
  private destruida = false;

  constructor() {
    inject(DestroyRef).onDestroy(() => (this.destruida = true));
    afterNextRender(() => this.enfocar('textarea'));
  }

  protected enviar(evento: Event): void {
    evento.preventDefault();
    if (this.ficha()) void this.confirmar();
    else this.revisar();
  }

  private revisar(): void {
    const lectura = leerFicha(this.texto());
    if ('error' in lectura) {
      this.errorDeFicha.set(lectura.error);
      this.enfocar('textarea');
      return;
    }
    this.errorDeFicha.set(null);
    this.ficha.set(lectura.ficha);
    // El foco va al título de la revisión, no al botón: una tecla repetida no confirma sin leer.
    this.enfocar('#portal-adoptar-revision');
  }

  protected cambiar(): void {
    this.ficha.set(null);
    this.error.set(null);
    this.enfocar('textarea');
  }

  protected cancelar(): void {
    if (this.enviando()) return;
    this.cerrada.emit(this.enviada);
  }

  private async confirmar(): Promise<void> {
    const ficha = this.ficha();
    if (!ficha || this.enviando()) return;
    this.enviando.set(true);
    this.enviada = true;
    this.error.set(null);
    const r = await this.org.adoptarSucursal(ficha);
    // Sin pantalla no hay a quién avisar (IT-029).
    if (this.destruida) return;
    this.enviando.set(false);
    if (r.ok) {
      this.adoptada.emit(r.valor);
      return;
    }
    const perdida = r.error.estado <= 0 || r.error.estado >= 500;
    this.sinConfirmar.set(perdida);
    this.error.set(perdida ? MENSAJE_ADOPCION_SIN_CONFIRMAR : mensajeDelRechazo(r.error));
    this.enfocar('button[type="submit"]');
  }

  /** Se difiere un turno: el elemento aún no está (o sigue deshabilitado) al cambiar de paso. */
  private enfocar(selector: string): void {
    setTimeout(() => this.anfitrion.nativeElement.querySelector<HTMLElement>(selector)?.focus());
  }
}
