import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { IntentoLogico } from '@nucleo/idempotencia/idempotencia';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { tienePermiso } from '@nucleo/sesion/permisos';
import { TercerosServicio, type TipoDeUnidad } from '@nucleo/terceros';
import {
  TallerServicio,
  type CampoDeRecepcion,
  type DatosDeLista,
  type ErrorDeApi,
  type ListaDeVerificacion,
  type MomentoLista,
  type PuntoDeLista,
  type TipoRespuesta,
} from '@nucleo/taller';
import { Aviso, Boton, Campo, EstadoVacio } from '@ui';
import { CAMPOS_RECEPCION } from './etiquetas';
import { puntosActivos } from './recepcion-datos';
import { PERMISOS_TAL } from './permisos';
import { sinServidor, SinConexion } from './sin-conexion';

const TIPOS: readonly { valor: TipoRespuesta; etiqueta: string }[] = [
  { valor: 'si_no', etiqueta: 'Sí o no' },
  { valor: 'bien_regular_mal', etiqueta: 'Bien, regular o mal' },
  { valor: 'texto', etiqueta: 'Texto libre' },
];
interface Borrador {
  id: string | null;
  version: number | undefined;
  nombre: string;
  momento: MomentoLista;
  tipoUnidadId: string;
  activa: boolean;
  puntos: PuntoDeLista[];
}

/**
 * Configuración del taller (SPEC-TAL-001 §6.1, puntos 3 y 4; permiso `tal.asignacion.administrar`): listas de verificación de
 * ingreso y de calidad, y campos obligatorios de la recepción por tipo de unidad. No se siembra nada: lo da el negocio (N1, N2).
 * Quitar un punto de una lista existente lo deja inactivo en el servidor (el punto ya no viene en el cuerpo).
 */
@Component({
  selector: 'app-taller-configuracion',
  imports: [SinConexion, Aviso, Boton, Campo, EstadoVacio],
  template: `
    <section class="pagina" aria-labelledby="titulo-config">
      <header class="encabezado">
        <h2 id="titulo-config">Configuración del taller</h2>
      </header>
      <app-taller-sin-conexion />
      @if (sinPermiso()) {
        <ui-aviso tono="peligro" data-sin-permiso
          >No tienes permiso para configurar el taller.</ui-aviso
        >
      } @else {
        <section class="paso" aria-labelledby="titulo-listas">
          <h3 id="titulo-listas">Listas de verificación</h3>
          @if (errorListas(); as e) {
            <ui-aviso tono="peligro" data-error>
              {{ e.mensaje }}
              <button uiBoton type="button" data-reintentar (click)="cargarListas()">
                Reintentar
              </button>
            </ui-aviso>
          } @else if (cargando()) {
            <p data-cargando>Cargando las listas…</p>
          } @else {
            <ul class="lista" aria-label="Listas de verificación">
              @for (l of listas(); track l.id) {
                <li>
                  {{ l.nombre }} · {{ l.momento === 'ingreso' ? 'Ingreso' : 'Calidad' }} ·
                  {{ tipoDe(l.tipoUnidadId) }} · {{ l.activa ? 'Activa' : 'Inactiva' }} ·
                  {{ puntosActivos(l).length }} punto(s)
                  <button uiBoton type="button" data-editar-lista (click)="editar(l)">
                    Editar
                  </button>
                </li>
              } @empty {
                <li>
                  <ui-estado-vacio
                    variante="sin-datos"
                    titulo="Todavía no hay listas de verificación"
                    descripcion="Sin una lista vigente, la recepción no muestra el paso de verificación. Cree la primera."
                  >
                    <button uiBoton accion type="button" data-crear-primera (click)="nueva()">
                      Crear la primera lista
                    </button>
                  </ui-estado-vacio>
                </li>
              }
            </ul>
          }
          <button uiBoton type="button" data-nueva-lista (click)="nueva()">Nueva lista</button>

          @if (edicion(); as b) {
            <form
              class="paso"
              (submit)="guardar($event)"
              aria-label="Lista de verificación"
              data-formulario-lista
            >
              @if (errorGuardar(); as e) {
                <ui-aviso tono="peligro" data-error-guardar>{{ e }}</ui-aviso>
              }
              <ui-campo
                etiqueta="Nombre de la lista"
                [valor]="b.nombre"
                (valorChange)="cambiar('nombre', $event)"
                [error]="
                  intentado() && b.nombre.trim() === '' ? 'Escribe el nombre de la lista.' : null
                "
              />
              <div class="rejilla">
                <div class="campo-nativo">
                  <label for="momento-lista">Momento</label>
                  <select
                    id="momento-lista"
                    (change)="cambiar('momento', $any($event.target).value)"
                  >
                    <option value="ingreso" [selected]="b.momento === 'ingreso'">Ingreso</option>
                    <option value="calidad" [selected]="b.momento === 'calidad'">Calidad</option>
                  </select>
                </div>
                <div class="campo-nativo">
                  <label for="tipo-lista">Tipo de unidad</label>
                  <select
                    id="tipo-lista"
                    (change)="cambiar('tipoUnidadId', $any($event.target).value)"
                  >
                    <option value="" [selected]="b.tipoUnidadId === ''">Todos los tipos</option>
                    @for (t of tipos(); track t.id) {
                      <option [value]="t.id" [selected]="b.tipoUnidadId === t.id">
                        {{ t.nombre }}
                      </option>
                    }
                  </select>
                  @if (errorRepetida()) {
                    <p class="error-campo" role="alert" data-error-repetida>
                      {{ errorRepetida() }}
                    </p>
                  }
                </div>
                <label class="campo-nativo">
                  <span>Activa</span>
                  <input
                    type="checkbox"
                    [checked]="b.activa"
                    (change)="cambiar('activa', $any($event.target).checked)"
                  />
                </label>
              </div>
              <h4>Puntos</h4>
              <ul class="lista" aria-label="Puntos de la lista">
                @for (p of b.puntos; track $index; let i = $index) {
                  <li>
                    <ui-campo
                      etiqueta="Texto del punto"
                      [valor]="p.texto"
                      (valorChange)="cambiarPunto(i, { texto: $event })"
                    />
                    <div class="campo-nativo">
                      <label [for]="'tipo-punto-' + i">Respuesta</label>
                      <select
                        [id]="'tipo-punto-' + i"
                        (change)="cambiarPunto(i, { tipoRespuesta: $any($event.target).value })"
                      >
                        @for (t of tiposRespuesta; track t.valor) {
                          <option [value]="t.valor" [selected]="p.tipoRespuesta === t.valor">
                            {{ t.etiqueta }}
                          </option>
                        }
                      </select>
                    </div>
                    <label class="campo-nativo">
                      <span>Obligatorio</span>
                      <input
                        type="checkbox"
                        [checked]="p.obligatorio"
                        (change)="cambiarPunto(i, { obligatorio: $any($event.target).checked })"
                      />
                    </label>
                    <button uiBoton type="button" data-quitar-punto (click)="quitarPunto(i)">
                      Quitar punto
                    </button>
                  </li>
                }
              </ul>
              <div class="acciones">
                <button uiBoton type="button" data-agregar-punto (click)="agregarPunto()">
                  Agregar punto
                </button>
                <button uiBoton type="button" data-cancelar (click)="edicion.set(null)">
                  Cancelar
                </button>
                <button
                  uiBoton
                  type="submit"
                  variante="primario"
                  data-guardar
                  [disabled]="guardando() || sinServidor()"
                >
                  Guardar lista
                </button>
              </div>
            </form>
          }
        </section>

        <section class="paso" aria-labelledby="titulo-campos">
          <h3 id="titulo-campos">Campos obligatorios de la recepción</h3>
          <div class="campo-nativo">
            <label for="tipo-campos">Tipo de unidad</label>
            <select id="tipo-campos" (change)="elegirTipoDeCampos($any($event.target).value)">
              <option value="">Elige un tipo</option>
              @for (t of tipos(); track t.id) {
                <option [value]="t.id">{{ t.nombre }}</option>
              }
            </select>
          </div>
          @if (errorCampos(); as e) {
            <ui-aviso tono="peligro" data-error-campos>{{ e }}</ui-aviso>
          }
          @if (tipoCampos()) {
            <fieldset data-campos>
              <legend>Obligatorios al recibir</legend>
              @for (c of campos; track c.valor) {
                <label class="campo-nativo">
                  <span>{{ c.etiqueta }}</span>
                  <input
                    type="checkbox"
                    [checked]="obligatorios().has(c.valor)"
                    (change)="alternar(c.valor, $any($event.target).checked)"
                  />
                </label>
              }
            </fieldset>
            <button
              uiBoton
              type="button"
              variante="primario"
              data-guardar-campos
              [disabled]="guardandoCampos() || sinServidor()"
              (click)="guardarCampos()"
            >
              Guardar campos
            </button>
          }
        </section>
      }
    </section>
  `,
  styleUrl: './estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Configuracion {
  protected readonly sinServidor = sinServidor();
  private readonly api = inject(TallerServicio);
  private readonly terceros = inject(TercerosServicio);
  private readonly sesion = inject(SesionServicio);

  protected readonly tiposRespuesta = TIPOS;
  protected readonly campos = CAMPOS_RECEPCION;
  protected readonly sinPermiso = computed(
    () =>
      this.sesion.permisosListos() &&
      !tienePermiso(this.sesion.permisos(), PERMISOS_TAL.configurar),
  );
  protected readonly listas = signal<readonly ListaDeVerificacion[]>([]);
  protected readonly tipos = signal<readonly TipoDeUnidad[]>([]);
  protected readonly cargando = signal(true);
  protected readonly errorListas = signal<ErrorDeApi | null>(null);
  protected readonly edicion = signal<Borrador | null>(null);
  protected readonly intentado = signal(false);
  protected readonly guardando = signal(false);
  protected readonly errorGuardar = signal<string | null>(null);
  protected readonly errorRepetida = signal<string | null>(null);
  protected readonly tipoCampos = signal('');
  protected readonly obligatorios = signal<ReadonlySet<string>>(new Set());
  protected readonly errorCampos = signal<string | null>(null);
  protected readonly guardandoCampos = signal(false);

  private intento = new IntentoLogico();
  private intentoCampos = new IntentoLogico();

  constructor() {
    void this.cargarListas();
    void this.terceros.listarTiposDeUnidad().then((r) => r.ok && this.tipos.set(r.valor.datos));
  }

  protected readonly puntosActivos = puntosActivos;

  protected tipoDe(id: string | null): string {
    return id ? (this.tipos().find((t) => t.id === id)?.nombre ?? 'Un tipo') : 'Todos los tipos';
  }

  protected async cargarListas(): Promise<void> {
    this.cargando.set(true);
    this.errorListas.set(null);
    const r = await this.api.listarListas();
    this.cargando.set(false);
    if (r.ok) this.listas.set(r.valor.datos);
    else this.errorListas.set(r.error);
  }

  protected nueva(): void {
    this.abrirEdicion({
      id: null,
      version: undefined,
      nombre: '',
      momento: 'ingreso',
      tipoUnidadId: '',
      activa: true,
      puntos: [],
    });
  }
  protected editar(l: ListaDeVerificacion): void {
    this.abrirEdicion({
      id: l.id,
      version: l.version,
      nombre: l.nombre,
      momento: l.momento,
      tipoUnidadId: l.tipoUnidadId ?? '',
      activa: l.activa,
      puntos: puntosActivos(l).map((p) => ({ ...p })),
    });
  }
  private abrirEdicion(b: Borrador): void {
    this.intento = new IntentoLogico();
    this.intentado.set(false);
    this.errorGuardar.set(null);
    this.errorRepetida.set(null);
    this.edicion.set(b);
  }

  protected cambiar<K extends keyof Borrador>(campo: K, valor: Borrador[K]): void {
    this.edicion.update((b) => (b ? { ...b, [campo]: valor } : b));
    if (campo === 'tipoUnidadId' || campo === 'momento' || campo === 'activa')
      this.errorRepetida.set(null);
  }
  protected cambiarPunto(i: number, cambio: Partial<PuntoDeLista>): void {
    this.edicion.update((b) =>
      b ? { ...b, puntos: b.puntos.map((p, k) => (k === i ? { ...p, ...cambio } : p)) } : b,
    );
  }
  protected agregarPunto(): void {
    this.edicion.update((b) =>
      b
        ? { ...b, puntos: [...b.puntos, { texto: '', tipoRespuesta: 'si_no', obligatorio: false }] }
        : b,
    );
  }
  protected quitarPunto(i: number): void {
    this.edicion.update((b) => (b ? { ...b, puntos: b.puntos.filter((_, k) => k !== i) } : b));
  }

  protected async guardar(e: Event): Promise<void> {
    e.preventDefault();
    const b = this.edicion();
    this.intentado.set(true);
    if (
      !b ||
      this.sinServidor() ||
      this.guardando() ||
      b.nombre.trim() === '' ||
      b.puntos.some((p) => p.texto.trim() === '')
    ) {
      if (b?.puntos.some((p) => p.texto.trim() === ''))
        this.errorGuardar.set('Escribe el texto de cada punto o quítalo.');
      return;
    }
    this.guardando.set(true);
    this.errorGuardar.set(null);
    this.errorRepetida.set(null);
    const cuerpo: DatosDeLista = {
      nombre: b.nombre.trim(),
      momento: b.momento,
      tipoUnidadId: b.tipoUnidadId || null,
      activa: b.activa,
      puntos: b.puntos.map((p) => ({
        ...(p.id ? { id: p.id } : {}),
        texto: p.texto.trim(),
        tipoRespuesta: p.tipoRespuesta,
        obligatorio: p.obligatorio,
      })),
      ...(b.version !== undefined ? { version: b.version } : {}),
    };
    const r = await this.intento.ejecutar(cuerpo, (k) =>
      b.id ? this.api.editarLista(b.id, cuerpo, k) : this.api.crearLista(cuerpo, k),
    );
    this.guardando.set(false);
    if (r.ok) {
      this.edicion.set(null);
      await this.cargarListas();
    } else if (r.error.codigo === 'tal.lista.repetida') this.errorRepetida.set(r.error.mensaje);
    else this.errorGuardar.set(r.error.mensaje);
  }

  // ---- campos obligatorios ----

  protected async elegirTipoDeCampos(id: string): Promise<void> {
    this.tipoCampos.set(id);
    this.errorCampos.set(null);
    this.intentoCampos = new IntentoLogico();
    this.obligatorios.set(new Set());
    if (!id) return;
    const r = await this.api.obtenerCampos(id);
    if (this.tipoCampos() !== id) return;
    if (r.ok)
      this.obligatorios.set(
        new Set(r.valor.campos.filter((c) => c.obligatorio).map((c) => c.campo)),
      );
    else this.errorCampos.set(r.error.mensaje);
  }
  protected alternar(campo: string, marcado: boolean): void {
    const s = new Set(this.obligatorios());
    if (marcado) s.add(campo);
    else s.delete(campo);
    this.obligatorios.set(s);
  }
  protected async guardarCampos(): Promise<void> {
    const id = this.tipoCampos();
    if (!id || this.sinServidor() || this.guardandoCampos()) return;
    this.guardandoCampos.set(true);
    this.errorCampos.set(null);
    const cuerpo = {
      campos: this.campos.map((c) => ({
        campo: c.valor as CampoDeRecepcion,
        obligatorio: this.obligatorios().has(c.valor),
      })),
    };
    const r = await this.intentoCampos.ejecutar(cuerpo, (k) =>
      this.api.guardarCampos(id, cuerpo, k),
    );
    this.guardandoCampos.set(false);
    if (!r.ok) this.errorCampos.set(r.error.mensaje);
  }
}
