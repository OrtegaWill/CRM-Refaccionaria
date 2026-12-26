import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { formatearFechaHora } from '@nucleo/formato/formato';
import { Aviso } from '@ui/aviso/aviso';
import { Boton } from '@ui/boton/boton';
import { Campo } from '@ui/campo/campo';
import { EstadoVacio } from '@ui/estado-vacio/estado-vacio';
import { Esqueleto } from '@ui/esqueleto/esqueleto';
import { Insignia } from '@ui/insignia/insignia';
import { FactoresServicio } from '../factores.servicio';
import type { Factor, FactorNuevo } from '../factores.tipos';
import {
  CODIGO_SESION_CONFIRMAR,
  MENSAJE_CODIGO_FACTOR,
  MENSAJE_FACTOR_CANCELADO,
  MENSAJE_NOMBRE_FACTOR,
} from '../portal.mensajes';
import { ESTILOS_PORTAL } from './estilos';
import { enfocarPrimerError } from './foco';

/**
 * Mis factores (IT-915; SPEC-SYN-003 §6, contrato de IT-805). El secreto y el enlace `otpauth://` de un factor nuevo viven
 * solo en memoria de esta pantalla: se muestran una vez, se borran al confirmar, al descartar o al salir, y nunca van al
 * almacenamiento del navegador ni a la dirección. «Quitar» no se ofrece sobre el último factor confirmado. El segundo
 * factor reciente lo pide el interceptor; si se cancela, el cambio no se hace.
 */
@Component({
  selector: 'app-portal-mis-factores',
  imports: [Aviso, Boton, Campo, EstadoVacio, Esqueleto, Insignia],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: ESTILOS_PORTAL,
  template: `
    <section class="tarjeta" aria-labelledby="portal-factores">
      <h1 id="portal-factores">Mis factores</h1>
      @if (aviso(); as a) {
        <ui-aviso [tono]="a.tono" data-aviso>{{ a.texto }}</ui-aviso>
      }
      @if (nuevo(); as n) {
        <form
          class="tarjeta"
          novalidate
          aria-labelledby="portal-factor-nuevo"
          data-secreto-unico
          (submit)="confirmar($event)"
        >
          <h2 id="portal-factor-nuevo">Confirma el factor «{{ nombreNuevo() }}»</h2>
          <ui-aviso tono="advertencia" titulo="Se muestra una sola vez">
            Agrega este secreto a tu aplicación de códigos ahora. Al confirmar o salir de esta
            pantalla ya no se podrá ver.
          </ui-aviso>
          <p>Secreto:</p>
          <p class="secreto" data-secreto>{{ n.secreto }}</p>
          <a [href]="n.enlace" data-enlace>Abrir en la aplicación de códigos</a>
          @if (errorForm(); as texto) {
            <ui-aviso tono="peligro" data-error-form>{{ texto }}</ui-aviso>
          }
          <ui-campo
            etiqueta="Código de la aplicación"
            tipo="tel"
            [(valor)]="codigo"
            [error]="errorCodigo()"
          />
          <div class="acciones">
            <button uiBoton type="submit" variante="primario" [disabled]="trabajando()">
              {{ trabajando() ? 'Confirmando…' : 'Confirmar factor' }}
            </button>
            <button uiBoton type="button" data-descartar (click)="descartar()">
              Dejar para después
            </button>
          </div>
        </form>
      } @else {
        <form
          class="tarjeta"
          novalidate
          aria-labelledby="portal-factor-agregar"
          (submit)="agregar($event)"
        >
          <h2 id="portal-factor-agregar">Agregar un factor</h2>
          @if (errorForm(); as texto) {
            <ui-aviso tono="peligro" data-error-form>{{ texto }}</ui-aviso>
          }
          <ui-campo etiqueta="Nombre del factor" [(valor)]="nombre" [error]="errorNombre()" />
          <button uiBoton type="submit" variante="primario" [disabled]="trabajando()">
            {{ trabajando() ? 'Agregando…' : 'Agregar factor' }}
          </button>
        </form>
      }
      @if (cargando()) {
        <ui-esqueleto texto="Cargando factores" />
      } @else if (error(); as texto) {
        <ui-estado-vacio
          variante="error"
          titulo="No se pudieron cargar los factores"
          [descripcion]="texto"
        >
          <button uiBoton accion type="button" (click)="cargar()">Reintentar</button>
        </ui-estado-vacio>
      } @else if (factores().length === 0) {
        <ui-estado-vacio titulo="No hay factores">
          <button uiBoton accion type="button" (click)="cargar()">Actualizar</button>
        </ui-estado-vacio>
      } @else {
        <ul class="lista" aria-label="Factores">
          @for (f of factores(); track f.id) {
            <li class="fila" data-factor>
              <div>
                <p>{{ f.nombre }}</p>
                <p>
                  Creado {{ fecha(f.creadoEn) }} · último uso
                  {{ f.ultimoUsoEn ? fecha(f.ultimoUsoEn) : 'nunca' }}
                </p>
              </div>
              @if (f.confirmadoEn) {
                <ui-insignia tono="correcto" texto="Confirmado" />
              } @else {
                <ui-insignia tono="advertencia" texto="Sin confirmar" />
              }
              @if (puedeQuitar(f)) {
                <button
                  uiBoton
                  type="button"
                  variante="destructivo"
                  data-quitar
                  [disabled]="trabajando()"
                  [attr.aria-label]="'Quitar el factor ' + f.nombre"
                  (click)="quitar(f)"
                >
                  Quitar
                </button>
              } @else {
                <p data-ultimo>Es tu último factor confirmado.</p>
              }
            </li>
          }
        </ul>
      }
    </section>
  `,
})
export class MisFactoresDelPortal {
  private readonly servicio = inject(FactoresServicio);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly fecha = formatearFechaHora;
  protected readonly factores = signal<readonly Factor[]>([]);
  protected readonly cargando = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly aviso = signal<{ tono: 'correcto' | 'peligro'; texto: string } | null>(null);
  protected readonly nombre = signal('');
  protected readonly errorNombre = signal<string | null>(null);
  protected readonly errorForm = signal<string | null>(null);
  protected readonly trabajando = signal(false);
  /** Solo en memoria; se borra al confirmar, descartar o destruir la pantalla. */
  protected readonly nuevo = signal<(FactorNuevo & { nombre: string }) | null>(null);
  protected readonly nombreNuevo = computed(() => this.nuevo()?.nombre ?? '');
  protected readonly codigo = signal('');
  protected readonly errorCodigo = signal<string | null>(null);
  private readonly confirmados = computed(() => this.factores().filter((f) => f.confirmadoEn));

  constructor() {
    inject(DestroyRef).onDestroy(() => {
      this.nuevo.set(null);
      this.codigo.set('');
    });
    void this.cargar();
  }

  /** Nunca se ofrece quitar el último factor confirmado (el servidor también lo rechaza). */
  protected puedeQuitar(f: Factor): boolean {
    return !(f.confirmadoEn && this.confirmados().length <= 1);
  }

  protected async cargar(): Promise<void> {
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.servicio.listar();
    this.cargando.set(false);
    if (r.ok) this.factores.set(r.valor);
    else this.error.set(this.texto(r.error));
  }

  protected async agregar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.trabajando()) return;
    this.aviso.set(null);
    this.errorForm.set(null);
    const nombre = this.nombre().trim();
    this.errorNombre.set(nombre && nombre.length <= 80 ? null : MENSAJE_NOMBRE_FACTOR);
    if (this.errorNombre()) {
      enfocarPrimerError(this.anfitrion);
      return;
    }
    this.trabajando.set(true);
    const r = await this.servicio.agregar(nombre);
    this.trabajando.set(false);
    if (r.ok) {
      this.nombre.set('');
      this.codigo.set('');
      this.errorCodigo.set(null);
      this.nuevo.set({ ...r.valor, nombre });
      await this.cargar();
      setTimeout(() =>
        this.anfitrion.nativeElement.querySelector<HTMLInputElement>('form input')?.focus(),
      );
      return;
    }
    this.errorNombre.set(r.error.campos?.['nombre'] ?? null);
    this.errorForm.set(this.texto(r.error));
    enfocarPrimerError(this.anfitrion);
  }

  protected async confirmar(evento: Event): Promise<void> {
    evento.preventDefault();
    const n = this.nuevo();
    if (!n || this.trabajando()) return;
    this.errorForm.set(null);
    const codigo = this.codigo().trim();
    this.errorCodigo.set(codigo ? null : MENSAJE_CODIGO_FACTOR);
    if (!codigo) {
      enfocarPrimerError(this.anfitrion);
      return;
    }
    this.trabajando.set(true);
    const r = await this.servicio.confirmar(n.id, codigo);
    this.trabajando.set(false);
    this.codigo.set('');
    if (!r.ok) {
      this.errorForm.set(this.texto(r.error));
      // Un código incorrecto deja el secreto visible para reintentar; si ya estaba confirmado, no hay nada que mostrar.
      if (r.error.estado === 409 || r.error.estado === 404) this.nuevo.set(null);
      if (r.error.estado === 409 || r.error.estado === 404) await this.cargar();
      return;
    }
    this.nuevo.set(null);
    this.aviso.set({ tono: 'correcto', texto: `Se confirmó el factor «${n.nombre}».` });
    await this.cargar();
    setTimeout(() =>
      this.anfitrion.nativeElement.querySelector<HTMLInputElement>('form input')?.focus(),
    );
  }

  protected descartar(): void {
    this.nuevo.set(null);
    this.codigo.set('');
    this.errorCodigo.set(null);
    this.errorForm.set(null);
    setTimeout(() =>
      this.anfitrion.nativeElement.querySelector<HTMLInputElement>('form input')?.focus(),
    );
  }

  protected async quitar(f: Factor): Promise<void> {
    if (this.trabajando() || !this.puedeQuitar(f)) return;
    this.aviso.set(null);
    this.trabajando.set(true);
    const r = await this.servicio.quitar(f.id);
    this.trabajando.set(false);
    if (r.ok) {
      if (this.nuevo()?.id === f.id) this.nuevo.set(null);
      this.aviso.set({ tono: 'correcto', texto: `Se quitó el factor «${f.nombre}».` });
    } else this.aviso.set({ tono: 'peligro', texto: this.texto(r.error) });
    await this.cargar();
  }

  private texto(e: { codigo?: string; mensaje: string }): string {
    return e.codigo === CODIGO_SESION_CONFIRMAR ? MENSAJE_FACTOR_CANCELADO : e.mensaje;
  }
}
