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
import { OrganizacionServicio } from '../organizacion.servicio';
import type {
  CodigoDeEnlace,
  Empresa,
  ModoDeEnlace,
  Sucursal,
  SucursalAdoptada,
} from '../organizacion.tipos';
import {
  CODIGO_PERMISO_DENEGADO,
  CODIGO_SESION_CONFIRMAR,
  CODIGO_VERSION_OBSOLETA,
  MENSAJE_REVOCAR_CANCELADO,
  MENSAJE_SIN_PERMISO_LISTA,
  MENSAJE_SOLO_LECTURA_SUCURSALES,
} from '../portal.mensajes';
import { AdoptarSucursalDelPortal } from './adoptar-sucursal';
import { enfocarFormulario } from './empresas';
import { ESTILOS_PORTAL } from './estilos';
import { enfocarPrimerError } from './foco';

const ESTADOS: Readonly<Record<string, string>> = {
  activa: 'Activa',
  suspendida: 'Suspendida',
  baja: 'De baja',
};

/**
 * Sucursales (SPEC-SYN-003 §6 y §7.1): listar con filtro de empresa, crear y editar (`core.sucursal.administrar`), y su
 * enlace con el central (`syn.enlace.administrar`): código `{ modo }` que se muestra una vez, suspender y revocar. Revocar
 * pide confirmación en pantalla y luego el servidor pide repetir el segundo factor (§8.3); si se cancela, no se revoca ni
 * se reintenta. D2: no hay estado del enlace en `main`, así que se ofrecen las tres acciones y se muestra el error.
 * IT-727c: «Adoptar sucursal existente»; la adoptada sin línea base aceptada (`lineaBasePendiente`) no se edita, no admite
 * código de sucursal nueva y su empresa no admite otra sucursal.
 */
@Component({
  selector: 'app-portal-sucursales',
  imports: [AdoptarSucursalDelPortal, Aviso, Boton, Campo, EstadoVacio, Esqueleto, Insignia],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [
    ESTILOS_PORTAL,
    `
      .tarjeta {
        max-width: 48rem;
      }
      .seleccion {
        display: flex;
        flex-direction: column;
        gap: var(--space-1);
      }
      select {
        min-height: 2.75rem;
        padding: var(--space-2);
        border: 1px solid var(--border);
        border-radius: var(--radius-md);
        background: inherit;
        color: inherit;
        font: inherit;
      }
      .error {
        color: var(--danger, inherit);
        margin: 0;
      }
    `,
  ],
  template: `
    <section class="tarjeta" aria-labelledby="portal-sucursales">
      <h1 id="portal-sucursales">Sucursales</h1>
      @if (codigo(); as c) {
        <ui-aviso tono="advertencia" titulo="Se muestra una sola vez" data-codigo-enlace>
          <p>
            Código de enlace de {{ c.sucursal }} ({{
              c.enlace.modo === 'adoptar' ? 'adoptar la sucursal que ya opera' : 'sucursal nueva'
            }}). Entréguelo al instalador ahora; al salir de esta pantalla ya no se podrá ver.
          </p>
          <p class="secreto" data-codigo>{{ c.enlace.codigo }}</p>
          <p>Vence {{ fecha(c.enlace.venceEn) }}.</p>
          <button uiBoton type="button" (click)="codigo.set(null)">Ya lo entregué</button>
        </ui-aviso>
      }
      @if (avisoEnlace(); as a) {
        <ui-aviso [tono]="a.tono" data-aviso-enlace>{{ a.texto }}</ui-aviso>
      }
      @if (porRevocar(); as s) {
        <div
          role="alertdialog"
          aria-labelledby="portal-revocar"
          class="tarjeta"
          data-confirmar-revocar
          (keydown.escape)="noRevocar()"
        >
          <h2 id="portal-revocar">¿Revocar el enlace de {{ s.nombre }}?</h2>
          <p>
            La sucursal deja de sincronizar con el central. Para volver a enlazarla hará falta un
            código nuevo.
          </p>
          <div class="acciones">
            <button uiBoton type="button" variante="destructivo" (click)="revocar(s)">
              Sí, revocar
            </button>
            <button uiBoton type="button" data-no-revocar (click)="noRevocar()">No revocar</button>
          </div>
        </div>
      }
      <div class="seleccion">
        <label for="portal-filtro-empresa">Empresa</label>
        <select id="portal-filtro-empresa" (change)="filtrar($event)">
          <option value="" [selected]="!filtro()">Todas las empresas</option>
          @for (e of empresas(); track e.id) {
            <option [value]="e.id" [selected]="e.id === filtro()">{{ e.razonSocial }}</option>
          }
        </select>
      </div>
      @if (pendientes().size) {
        <ui-aviso tono="advertencia" data-solo-lectura>{{ textoSoloLectura }}</ui-aviso>
      }
      @if (avisoAdopcion(); as texto) {
        <ui-aviso tono="correcto" data-aviso-adopcion>{{ texto }}</ui-aviso>
      }
      <div class="acciones">
        @if (puedeDarDeAlta()) {
          <button uiBoton type="button" variante="primario" (click)="abrir(null, $event)">
            Nueva sucursal
          </button>
        }
        <button uiBoton type="button" data-adoptar (click)="abrirAdopcion()">
          Adoptar sucursal existente
        </button>
      </div>
      @if (adoptando()) {
        <app-portal-adoptar-sucursal
          (adoptada)="alAdoptar($event)"
          (cerrada)="cerrarAdopcion($event)"
        />
      }
      @if (editando() !== null) {
        <form
          novalidate
          class="tarjeta"
          aria-labelledby="portal-sucursal-form"
          (submit)="guardar($event)"
          (keydown.escape)="cancelar()"
        >
          <h2 id="portal-sucursal-form">
            {{ editando() === 'nueva' ? 'Nueva sucursal' : 'Editar sucursal' }}
          </h2>
          @if (errorForm(); as texto) {
            <ui-aviso tono="peligro" data-error-form>{{ texto }}</ui-aviso>
          }
          @if (editando() === 'nueva') {
            <div class="seleccion">
              <label for="portal-empresa-sucursal">Empresa de la sucursal</label>
              <select
                id="portal-empresa-sucursal"
                [attr.aria-invalid]="err('empresaId') ? 'true' : null"
                [attr.aria-describedby]="err('empresaId') ? 'portal-empresa-error' : null"
                (change)="empresaId.set($any($event.target).value)"
              >
                <option value="" [selected]="!empresaId()">Elija una empresa</option>
                @for (e of empresasParaAlta(); track e.id) {
                  <option [value]="e.id" [selected]="e.id === empresaId()">
                    {{ e.razonSocial }}
                  </option>
                }
              </select>
              @if (err('empresaId'); as t) {
                <p class="error" id="portal-empresa-error" role="alert">{{ t }}</p>
              }
            </div>
            <ui-campo etiqueta="Código" [(valor)]="codigoSucursal" [error]="err('codigo')" />
          }
          <ui-campo etiqueta="Nombre" [(valor)]="nombre" [error]="err('nombre')" />
          <ui-campo
            etiqueta="Zona horaria (vacía: la de la empresa)"
            marcador="Región/Ciudad"
            [(valor)]="zonaHoraria"
            [error]="err('zonaHoraria')"
          />
          <div class="acciones">
            <button uiBoton type="submit" variante="primario" [disabled]="guardando()">
              {{ guardando() ? 'Guardando…' : 'Guardar' }}
            </button>
            <button uiBoton type="button" variante="fantasma" (click)="cancelar()">Cancelar</button>
          </div>
        </form>
      }
      @if (cargando()) {
        <ui-esqueleto texto="Cargando sucursales" />
      } @else if (error(); as texto) {
        <ui-estado-vacio
          variante="error"
          titulo="No se pudieron cargar las sucursales"
          [descripcion]="texto"
        >
          <button uiBoton accion type="button" (click)="cargar()">Reintentar</button>
        </ui-estado-vacio>
      } @else if (sucursales().length === 0) {
        <ui-estado-vacio titulo="No hay sucursales a su alcance">
          <button uiBoton accion type="button" (click)="cargar()">Actualizar</button>
        </ui-estado-vacio>
      } @else {
        <ul class="lista" aria-label="Sucursales">
          @for (s of sucursales(); track s.id) {
            <li class="fila" data-sucursal>
              <div>
                <p>{{ s.codigo }} · {{ s.nombre }}</p>
                <p>{{ nombreDeEmpresa(s.empresaId) }} · {{ s.zonaEfectiva }}</p>
              </div>
              <ui-insignia
                [tono]="s.estado === 'activa' ? 'correcto' : 'neutra'"
                [texto]="estado(s.estado)"
              />
              @if (s.lineaBasePendiente) {
                <ui-insignia tono="neutra" texto="Solo lectura" />
              }
              <div class="acciones">
                @if (!s.lineaBasePendiente) {
                  <button
                    uiBoton
                    type="button"
                    [attr.aria-label]="'Editar ' + s.nombre"
                    (click)="abrir(s, $event)"
                  >
                    Editar
                  </button>
                }
                <button
                  uiBoton
                  type="button"
                  [disabled]="enlazando() === s.id"
                  [attr.aria-label]="'Código para adoptar ' + s.nombre"
                  (click)="generar(s, 'adoptar')"
                >
                  Código: adoptar
                </button>
                @if (!s.lineaBasePendiente) {
                  <button
                    uiBoton
                    type="button"
                    [disabled]="enlazando() === s.id"
                    [attr.aria-label]="'Código de sucursal nueva para ' + s.nombre"
                    (click)="generar(s, 'nueva')"
                  >
                    Código: nueva
                  </button>
                }
                <button
                  uiBoton
                  type="button"
                  [disabled]="enlazando() === s.id"
                  [attr.aria-label]="'Suspender el enlace de ' + s.nombre"
                  (click)="suspender(s)"
                >
                  Suspender enlace
                </button>
                <button
                  uiBoton
                  type="button"
                  variante="destructivo"
                  [disabled]="enlazando() === s.id"
                  [attr.aria-label]="'Revocar el enlace de ' + s.nombre"
                  (click)="pedirRevocar(s, $event)"
                >
                  Revocar enlace
                </button>
              </div>
            </li>
          }
        </ul>
      }
    </section>
  `,
})
export class SucursalesDelPortal {
  private readonly org = inject(OrganizacionServicio);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly fecha = formatearFechaHora;
  protected readonly empresas = signal<readonly Empresa[]>([]);
  protected readonly sucursales = signal<readonly Sucursal[]>([]);
  protected readonly filtro = signal('');
  protected readonly cargando = signal(true);
  protected readonly error = signal<string | null>(null);
  private readonly nombres = computed(
    () => new Map(this.empresas().map((e) => [e.id, e.razonSocial])),
  );

  protected readonly textoSoloLectura = MENSAJE_SOLO_LECTURA_SUCURSALES;
  /** Las empresas con una adoptada sin línea base aceptada, según cualquiera de las dos listas. */
  protected readonly pendientes = computed(
    () =>
      new Set([
        ...this.empresas()
          .filter((e) => e.lineaBasePendiente)
          .map((e) => e.id),
        ...this.sucursales()
          .filter((s) => s.lineaBasePendiente)
          .map((s) => s.empresaId),
      ]),
  );
  protected readonly empresasParaAlta = computed(() =>
    this.empresas().filter((e) => !this.pendientes().has(e.id)),
  );
  protected readonly puedeDarDeAlta = computed(() => {
    const filtro = this.filtro();
    if (filtro) return !this.pendientes().has(filtro);
    return !this.pendientes().size || this.empresasParaAlta().length > 0;
  });
  protected readonly adoptando = signal(false);
  protected readonly avisoAdopcion = signal<string | null>(null);

  protected readonly editando = signal<string | null>(null);
  private version = 0;
  protected readonly empresaId = signal('');
  protected readonly codigoSucursal = signal('');
  protected readonly nombre = signal('');
  protected readonly zonaHoraria = signal('');
  protected readonly guardando = signal(false);
  protected readonly errorForm = signal<string | null>(null);
  protected readonly errores = signal<Readonly<Record<string, string>>>({});
  private focoPrevio: HTMLElement | null = null;

  /** El código de enlace vive solo aquí: se olvida al salir de la pantalla. */
  protected readonly codigo = signal<{ sucursal: string; enlace: CodigoDeEnlace } | null>(null);
  protected readonly enlazando = signal<string | null>(null);
  protected readonly avisoEnlace = signal<{
    tono: 'correcto' | 'peligro';
    texto: string;
  } | null>(null);
  protected readonly porRevocar = signal<Sucursal | null>(null);

  constructor() {
    inject(DestroyRef).onDestroy(() => this.codigo.set(null));
    void this.cargarEmpresas();
    void this.cargar();
  }

  protected err(campo: string): string | null {
    return this.errores()[campo] ?? null;
  }

  protected estado(e: string): string {
    return ESTADOS[e] ?? e;
  }

  protected nombreDeEmpresa(id: string): string {
    return this.nombres().get(id) ?? 'Empresa';
  }

  /** Las empresas solo nombran y filtran: si no se pueden leer, la lista de sucursales sigue. */
  private async cargarEmpresas(): Promise<void> {
    const r = await this.org.empresas();
    if (r.ok) this.empresas.set(r.valor);
  }

  protected async cargar(): Promise<void> {
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.org.sucursales(this.filtro() || null);
    this.cargando.set(false);
    if (r.ok) this.sucursales.set(r.valor);
    else
      this.error.set(
        r.error.codigo === CODIGO_PERMISO_DENEGADO ? MENSAJE_SIN_PERMISO_LISTA : r.error.mensaje,
      );
  }

  protected filtrar(evento: Event): void {
    this.filtro.set((evento.target as HTMLSelectElement).value);
    void this.cargar();
  }

  protected abrir(s: Sucursal | null, evento: Event): void {
    this.focoPrevio = evento.currentTarget instanceof HTMLElement ? evento.currentTarget : null;
    this.editando.set(s ? s.id : 'nueva');
    this.version = s?.version ?? 0;
    this.empresaId.set(s?.empresaId ?? this.filtro());
    this.avisoAdopcion.set(null);
    this.codigoSucursal.set(s?.codigo ?? '');
    this.nombre.set(s?.nombre ?? '');
    this.zonaHoraria.set(s?.zonaHoraria ?? '');
    this.errorForm.set(null);
    this.errores.set({});
    enfocarFormulario(this.anfitrion);
  }

  protected abrirAdopcion(): void {
    if (this.guardando()) return;
    this.editando.set(null);
    this.avisoAdopcion.set(null);
    this.adoptando.set(true);
  }

  protected cerrarAdopcion(releer: boolean): void {
    this.adoptando.set(false);
    this.enfocarAdoptar();
    if (releer) this.releer();
  }

  /** La nueva queda a la vista: se quita el filtro y se releen las dos listas. */
  protected alAdoptar(r: SucursalAdoptada): void {
    this.adoptando.set(false);
    this.avisoAdopcion.set(
      r.creada
        ? `Se adoptó la sucursal ${r.sucursal.nombre}. Genere ahora su código para adoptar.`
        : `La sucursal ${r.sucursal.nombre} ya estaba adoptada con esa ficha: no se cambió nada.`,
    );
    this.filtro.set('');
    this.enfocarAdoptar();
    this.releer();
  }

  private releer(): void {
    void this.cargarEmpresas();
    void this.cargar();
  }

  private enfocarAdoptar(): void {
    setTimeout(() =>
      this.anfitrion.nativeElement.querySelector<HTMLElement>('[data-adoptar]')?.focus(),
    );
  }

  protected cancelar(): void {
    if (this.guardando()) return;
    this.editando.set(null);
    const previo = this.focoPrevio;
    this.focoPrevio = null;
    if (previo?.isConnected) setTimeout(() => previo.focus());
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    const id = this.editando();
    if (id === null || this.guardando()) return;
    const nueva = id === 'nueva';
    const nombre = this.nombre().trim();
    const zona = this.zonaHoraria().trim() || null;
    const faltan: Record<string, string> = {};
    if (nueva && !this.empresaId()) faltan['empresaId'] = 'Elija la empresa de la sucursal.';
    if (nueva && !this.codigoSucursal().trim())
      faltan['codigo'] = 'Escriba el código de la sucursal.';
    if (!nombre) faltan['nombre'] = 'Escriba el nombre de la sucursal.';
    this.errores.set(faltan);
    this.errorForm.set(null);
    if (Object.keys(faltan).length) {
      enfocarPrimerError(this.anfitrion);
      return;
    }
    this.guardando.set(true);
    const r = nueva
      ? await this.org.crearSucursal({
          empresaId: this.empresaId(),
          codigo: this.codigoSucursal().trim(),
          nombre,
          zonaHoraria: zona,
        })
      : await this.org.editarSucursal(id, this.version, { nombre, zonaHoraria: zona });
    this.guardando.set(false);
    if (r.ok) {
      this.cancelar();
      await this.cargar();
      return;
    }
    this.errores.set(r.error.campos ?? {});
    this.errorForm.set(r.error.mensaje);
    enfocarPrimerError(this.anfitrion);
    if (r.error.codigo === CODIGO_VERSION_OBSOLETA) {
      await this.cargar();
      const actual = this.sucursales().find((s) => s.id === id);
      if (actual) this.version = actual.version;
    }
  }

  protected async generar(s: Sucursal, modo: ModoDeEnlace): Promise<void> {
    if (this.enlazando()) return;
    this.enlazando.set(s.id);
    this.avisoEnlace.set(null);
    this.codigo.set(null);
    const r = await this.org.codigoDeEnlace(s.id, modo);
    this.enlazando.set(null);
    if (r.ok) this.codigo.set({ sucursal: s.nombre, enlace: r.valor });
    else this.avisoEnlace.set({ tono: 'peligro', texto: r.error.mensaje });
  }

  protected async suspender(s: Sucursal): Promise<void> {
    if (this.enlazando()) return;
    this.enlazando.set(s.id);
    this.avisoEnlace.set(null);
    const r = await this.org.suspenderEnlace(s.id);
    this.enlazando.set(null);
    this.avisoEnlace.set(
      r.ok
        ? { tono: 'correcto', texto: `Se suspendió el enlace de ${s.nombre}.` }
        : { tono: 'peligro', texto: r.error.mensaje },
    );
  }

  protected pedirRevocar(s: Sucursal, evento: Event): void {
    this.focoPrevio = evento.currentTarget instanceof HTMLElement ? evento.currentTarget : null;
    this.avisoEnlace.set(null);
    this.porRevocar.set(s);
    setTimeout(() =>
      this.anfitrion.nativeElement.querySelector<HTMLElement>('[data-no-revocar]')?.focus(),
    );
  }

  protected noRevocar(): void {
    this.porRevocar.set(null);
    const previo = this.focoPrevio;
    this.focoPrevio = null;
    if (previo?.isConnected) setTimeout(() => previo.focus());
  }

  /** Solo desde la confirmación en pantalla. El segundo factor lo pide el interceptor; cancelado, no se revoca. */
  protected async revocar(s: Sucursal): Promise<void> {
    if (this.porRevocar()?.id !== s.id || this.enlazando()) return;
    this.porRevocar.set(null);
    this.enlazando.set(s.id);
    const r = await this.org.revocarEnlace(s.id);
    this.enlazando.set(null);
    if (r.ok)
      this.avisoEnlace.set({ tono: 'correcto', texto: `Se revocó el enlace de ${s.nombre}.` });
    else
      this.avisoEnlace.set({
        tono: 'peligro',
        texto:
          r.error.codigo === CODIGO_SESION_CONFIRMAR ? MENSAJE_REVOCAR_CANCELADO : r.error.mensaje,
      });
    const previo = this.focoPrevio;
    this.focoPrevio = null;
    if (previo?.isConnected) setTimeout(() => previo.focus());
  }
}
