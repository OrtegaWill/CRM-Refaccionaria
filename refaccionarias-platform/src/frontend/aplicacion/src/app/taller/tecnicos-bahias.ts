import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import type { ResultadoApi } from '@nucleo/comun/llamar-api';
import { TercerosServicio } from '@nucleo/terceros/terceros.servicio';
import type { TipoDeUnidad } from '@nucleo/terceros/terceros.tipos';
import { Aviso, Boton, EstadoVacio, Insignia, SuperposicionServicio } from '@ui';
import { confirmar } from '../administracion/compartido/confirmacion';
import { ActividadesServicio } from './actividades.servicio';
import type { Bahia, Referencia, Tecnico } from './actividades.tipos';
import { EnvioDeOrden, MENSAJE_POR_CONFIRMAR, esConflicto } from './envio-tal';
import { SinConexion } from './sin-conexion';

/** `null` es alta; un registro, su edición; `undefined`, el formulario cerrado. */
type Edicion<T> = T | null | undefined;

/**
 * Técnicos y bahías (SPEC-TAL-003 §6.1 puntos 4 y 11; OC-25): alta, cambio y desactivación. Al editar solo se manda
 * lo que cambió y la `version`; si el servidor no deja desactivar, se muestran los folios que lo impiden.
 */
@Component({
  selector: 'app-taller-tecnicos-bahias',
  imports: [SinConexion, Aviso, Boton, EstadoVacio, Insignia],
  template: `
    <section class="pagina" aria-labelledby="titulo-tyb">
      <header class="encabezado">
        <h2 id="titulo-tyb">Técnicos y bahías</h2>
      </header>
      <app-taller-sin-conexion />
      @if (hecho(); as h) {
        <ui-aviso tono="correcto" data-hecho>{{ h }}</ui-aviso>
      }
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e }}
          <button uiBoton type="button" data-reintentar (click)="cargar()">Reintentar</button>
        </ui-aviso>
      }
      @if (errorEnvio(); as e) {
        <ui-aviso tono="peligro" data-error-envio>
          {{ e }}
          @if (folios().length) {
            <span data-folios>Órdenes: {{ folios().join(', ') }}.</span>
          }
        </ui-aviso>
      }
      @if (envio.porConfirmar()) {
        <ui-aviso tono="advertencia" data-por-confirmar>
          {{ mensajePorConfirmar }}
          <button
            uiBoton
            type="button"
            data-repetir-envio
            [disabled]="envio.sinServidor()"
            (click)="envio.reintentar()"
          >
            Repetir envío
          </button>
        </ui-aviso>
      }

      <div class="encabezado">
        <h3>Técnicos</h3>
        <button uiBoton type="button" data-nuevo-tecnico (click)="abrirTecnico(null)">
          Nuevo técnico
        </button>
      </div>
      @if (tecnicoEnEdicion() !== undefined) {
        <form class="tarjeta" data-form-tecnico (submit)="guardarTecnico($event)">
          @if (tecnicoEnEdicion(); as t) {
            <h4>Editar a {{ t.usuario.nombre }}</h4>
          } @else {
            <div class="campo-nativo">
              <label for="tec-usuario">Usuario</label>
              <select
                id="tec-usuario"
                data-usuario
                (change)="usuarioId.set($any($event.target).value)"
              >
                <option value="">Elija</option>
                @for (u of usuariosLibres(); track u.id) {
                  <option [value]="u.id" [selected]="usuarioId() === u.id">
                    {{ u.nombre }}
                  </option>
                }
              </select>
            </div>
          }
          @if (errorUsuarios(); as e) {
            <ui-aviso tono="peligro" data-error-usuarios>{{ e }}</ui-aviso>
          }
          <div class="campo-nativo">
            <label for="tec-especialidades">Especialidades (opcional)</label>
            <input
              id="tec-especialidades"
              data-especialidades
              maxlength="300"
              [value]="especialidades()"
              (input)="especialidades.set($any($event.target).value)"
            />
          </div>
          @if (errorCaptura(); as e) {
            <p class="error-campo" role="alert" data-error-captura>{{ e }}</p>
          }
          <div class="acciones">
            <button
              uiBoton
              type="submit"
              variante="primario"
              data-guardar
              [disabled]="envio.bloqueado()"
            >
              Guardar
            </button>
            <button uiBoton type="button" data-cancelar (click)="tecnicoEnEdicion.set(undefined)">
              Cancelar
            </button>
          </div>
        </form>
      }
      @if (tecnicos(); as ts) {
        @if (!ts.length) {
          <ui-estado-vacio
            variante="sin-datos"
            titulo="Todavía no hay técnicos"
            descripcion="Registre a las personas que trabajan en el taller."
          >
            <button uiBoton accion type="button" data-primer-tecnico (click)="abrirTecnico(null)">
              Nuevo técnico
            </button>
          </ui-estado-vacio>
        } @else {
          <ul class="lista tarjetas" aria-label="Técnicos">
            @for (t of ts; track t.id) {
              <li class="tarjeta" [attr.data-tecnico]="t.id">
                <div class="encabezado">
                  <strong>{{ t.usuario.nombre }}</strong>
                  <ui-insignia tono="neutra" [texto]="t.activo ? 'Activo' : 'Inactivo'" />
                </div>
                @if (t.especialidades) {
                  <p>{{ t.especialidades }}</p>
                }
                <div class="acciones">
                  <button uiBoton type="button" data-editar (click)="abrirTecnico(t)">
                    Editar
                  </button>
                  <button
                    uiBoton
                    type="button"
                    data-alternar
                    [disabled]="envio.bloqueado()"
                    (click)="alternarTecnico(t)"
                  >
                    {{ t.activo ? 'Desactivar' : 'Activar' }}
                  </button>
                </div>
              </li>
            }
          </ul>
        }
      } @else if (!error()) {
        <p data-cargando>Cargando…</p>
      }

      <div class="encabezado">
        <h3>Bahías</h3>
        <button uiBoton type="button" data-nueva-bahia (click)="abrirBahia(null)">
          Nueva bahía
        </button>
      </div>
      @if (bahiaEnEdicion() !== undefined) {
        <form class="tarjeta" data-form-bahia (submit)="guardarBahia($event)">
          <div class="rejilla">
            <div class="campo-nativo">
              <label for="bahia-codigo">Código</label>
              <input
                id="bahia-codigo"
                data-codigo
                maxlength="50"
                [value]="codigo()"
                (input)="codigo.set($any($event.target).value)"
              />
            </div>
            <div class="campo-nativo">
              <label for="bahia-nombre">Nombre</label>
              <input
                id="bahia-nombre"
                data-nombre
                maxlength="200"
                [value]="nombre()"
                (input)="nombre.set($any($event.target).value)"
              />
            </div>
          </div>
          @if (tipos().length) {
            <fieldset>
              <legend>Tipos de unidad que admite (sin marcar: todos)</legend>
              @for (u of tipos(); track u.id) {
                <label class="opcion">
                  <input
                    type="checkbox"
                    [attr.data-tipo]="u.id"
                    [checked]="tiposElegidos().includes(u.id)"
                    (change)="alternarTipo(u.id)"
                  />
                  {{ u.nombre }}
                </label>
              }
            </fieldset>
          }
          @if (errorCaptura(); as e) {
            <p class="error-campo" role="alert" data-error-captura>{{ e }}</p>
          }
          <div class="acciones">
            <button
              uiBoton
              type="submit"
              variante="primario"
              data-guardar
              [disabled]="envio.bloqueado()"
            >
              Guardar
            </button>
            <button uiBoton type="button" data-cancelar (click)="bahiaEnEdicion.set(undefined)">
              Cancelar
            </button>
          </div>
        </form>
      }
      @if (bahias(); as bs) {
        @if (!bs.length) {
          <ui-estado-vacio
            variante="sin-datos"
            titulo="Todavía no hay bahías"
            descripcion="Registre los lugares de trabajo del taller."
          >
            <button uiBoton accion type="button" data-primera-bahia (click)="abrirBahia(null)">
              Nueva bahía
            </button>
          </ui-estado-vacio>
        } @else {
          <ul class="lista tarjetas" aria-label="Bahías">
            @for (b of bs; track b.id) {
              <li class="tarjeta" [attr.data-bahia]="b.id">
                <div class="encabezado">
                  <strong>{{ b.codigo }} · {{ b.nombre }}</strong>
                  <ui-insignia tono="neutra" [texto]="b.activa ? 'Activa' : 'Inactiva'" />
                </div>
                @if (b.ocupadaPor.length) {
                  <p data-ocupada>Ocupada por {{ foliosDe(b) }}</p>
                }
                <div class="acciones">
                  <button uiBoton type="button" data-editar (click)="abrirBahia(b)">Editar</button>
                  <button
                    uiBoton
                    type="button"
                    data-alternar
                    [disabled]="envio.bloqueado()"
                    (click)="alternarBahia(b)"
                  >
                    {{ b.activa ? 'Desactivar' : 'Activar' }}
                  </button>
                </div>
              </li>
            }
          </ul>
        }
      }
    </section>
  `,
  styleUrls: ['./estilos.css', './ficha.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TecnicosBahias {
  private readonly api = inject(ActividadesServicio);
  private readonly terceros = inject(TercerosServicio);
  private readonly superposicion = inject(SuperposicionServicio);

  readonly envio = new EnvioDeOrden();
  protected readonly mensajePorConfirmar = MENSAJE_POR_CONFIRMAR;

  protected readonly tecnicos = signal<readonly Tecnico[] | null>(null);
  protected readonly bahias = signal<readonly Bahia[] | null>(null);
  private readonly usuarios = signal<readonly Referencia[]>([]);
  protected readonly tipos = signal<readonly TipoDeUnidad[]>([]);
  protected readonly error = signal<string | null>(null);
  protected readonly errorEnvio = signal<string | null>(null);
  protected readonly errorUsuarios = signal<string | null>(null);
  protected readonly errorCaptura = signal<string | null>(null);
  protected readonly folios = signal<readonly string[]>([]);
  protected readonly hecho = signal<string | null>(null);
  protected readonly tecnicoEnEdicion = signal<Edicion<Tecnico>>(undefined);
  protected readonly bahiaEnEdicion = signal<Edicion<Bahia>>(undefined);
  protected readonly usuarioId = signal('');
  protected readonly especialidades = signal('');
  protected readonly codigo = signal('');
  protected readonly nombre = signal('');
  protected readonly tiposElegidos = signal<readonly string[]>([]);
  private consulta = 0;

  protected readonly usuariosLibres = computed(() => {
    const ya = new Set((this.tecnicos() ?? []).map((t) => t.usuario.id));
    return this.usuarios().filter((u) => !ya.has(u.id));
  });

  constructor() {
    void this.cargar();
    void this.cargarTipos();
  }

  /** La guardia de la ruta: salir con un envío sin respuesta pierde su clave. */
  async puedeSalir(): Promise<boolean> {
    if (!this.envio.porConfirmar()) return true;
    return confirmar(this.superposicion, {
      titulo: '¿Salir de técnicos y bahías?',
      mensaje:
        'Hay un envío sin respuesta: pudo quedar guardado. Si sale, revise la lista antes de repetirlo.',
      textoConfirmar: 'Salir',
      destructiva: true,
    });
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.error.set(null);
    const [t, b] = await Promise.all([this.api.tecnicos(), this.api.bahias()]);
    if (mia !== this.consulta) return;
    if (t.ok) this.tecnicos.set(t.valor.datos);
    if (b.ok) this.bahias.set(b.valor.datos);
    const falla = !t.ok ? t.error : !b.ok ? b.error : null;
    if (falla) this.error.set(falla.mensaje);
  }

  /** Sin permiso de terceros los tipos no se muestran ni se mandan. */
  private async cargarTipos(): Promise<void> {
    const r = await this.terceros.listarTiposDeUnidad();
    if (r.ok) this.tipos.set(r.valor.datos);
  }

  protected foliosDe(b: Bahia): string {
    return b.ocupadaPor.map((o) => o.folio).join(', ');
  }

  private limpiar(): void {
    this.errorCaptura.set(null);
    this.errorEnvio.set(null);
    this.folios.set([]);
    this.hecho.set(null);
  }

  protected async abrirTecnico(t: Tecnico | null): Promise<void> {
    this.limpiar();
    this.bahiaEnEdicion.set(undefined);
    this.tecnicoEnEdicion.set(t);
    this.usuarioId.set('');
    this.especialidades.set(t?.especialidades ?? '');
    if (t || this.usuarios().length) return;
    this.errorUsuarios.set(null);
    await this.cargarUsuarios();
  }

  /** Lee todas las páginas: un técnico que caiga en la segunda también se debe poder elegir. */
  private async cargarUsuarios(): Promise<void> {
    const todos: Referencia[] = [];
    for (let pagina = 1; ; pagina++) {
      const r = await this.api.usuariosAsignables(pagina);
      if (!r.ok) return this.errorUsuarios.set(r.error.mensaje);
      todos.push(...r.valor.datos);
      if (!r.valor.datos.length || todos.length >= r.valor.total) break;
    }
    this.usuarios.set(todos);
  }

  protected abrirBahia(b: Bahia | null): void {
    this.limpiar();
    this.tecnicoEnEdicion.set(undefined);
    this.bahiaEnEdicion.set(b);
    this.codigo.set(b?.codigo ?? '');
    this.nombre.set(b?.nombre ?? '');
    this.tiposElegidos.set(b?.tiposUnidad ?? []);
  }

  protected alternarTipo(id: string): void {
    this.tiposElegidos.update((l) => (l.includes(id) ? l.filter((x) => x !== id) : [...l, id]));
  }

  protected async guardarTecnico(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.envio.ocupado()) return;
    this.limpiar();
    const t = this.tecnicoEnEdicion();
    const especialidades = this.especialidades().trim();
    if (t === null) {
      const usuarioId = this.usuarioId();
      if (!usuarioId) return this.errorCaptura.set('Elija el usuario.');
      await this.enviar(
        (clave) =>
          this.api.crearTecnico(
            { usuarioId, ...(especialidades ? { especialidades } : {}) },
            clave,
          ),
        'Técnico registrado.',
      );
    } else if (t) {
      if (especialidades === (t.especialidades ?? '')) return this.tecnicoEnEdicion.set(undefined);
      await this.enviar(
        (clave) =>
          this.api.editarTecnico(
            t.id,
            { especialidades: especialidades || null, version: t.version },
            clave,
          ),
        'Cambios guardados.',
      );
    }
  }

  protected async alternarTecnico(t: Tecnico): Promise<void> {
    if (this.envio.ocupado()) return;
    this.limpiar();
    await this.enviar(
      (clave) => this.api.editarTecnico(t.id, { activo: !t.activo, version: t.version }, clave),
      t.activo ? 'Técnico desactivado.' : 'Técnico activado.',
    );
  }

  protected async guardarBahia(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.envio.ocupado()) return;
    this.limpiar();
    const b = this.bahiaEnEdicion();
    const codigo = this.codigo().trim();
    const nombre = this.nombre().trim();
    if (!codigo || !nombre) return this.errorCaptura.set('El código y el nombre son obligatorios.');
    const elegidos = [...this.tiposElegidos()].sort();
    const tiposUnidad = elegidos.length ? elegidos : null;
    if (b === null) {
      await this.enviar(
        (clave) =>
          this.api.crearBahia({ codigo, nombre, ...(tiposUnidad ? { tiposUnidad } : {}) }, clave),
        'Bahía registrada.',
      );
    } else if (b) {
      const antes = [...(b.tiposUnidad ?? [])].sort();
      const cambios = {
        ...(codigo !== b.codigo ? { codigo } : {}),
        ...(nombre !== b.nombre ? { nombre } : {}),
        ...(this.tipos().length && antes.join() !== elegidos.join() ? { tiposUnidad } : {}),
      };
      if (!Object.keys(cambios).length) return this.bahiaEnEdicion.set(undefined);
      await this.enviar(
        (clave) => this.api.editarBahia(b.id, { ...cambios, version: b.version }, clave),
        'Cambios guardados.',
      );
    }
  }

  protected async alternarBahia(b: Bahia): Promise<void> {
    if (this.envio.ocupado()) return;
    this.limpiar();
    await this.enviar(
      (clave) => this.api.editarBahia(b.id, { activa: !b.activa, version: b.version }, clave),
      b.activa ? 'Bahía desactivada.' : 'Bahía activada.',
    );
  }

  private async enviar<T>(
    llamada: (clave: string) => Promise<ResultadoApi<T>>,
    mensaje: string,
  ): Promise<void> {
    await this.envio.enviar(llamada, async (r) => {
      if (r.ok) {
        this.tecnicoEnEdicion.set(undefined);
        this.bahiaEnEdicion.set(undefined);
        this.hecho.set(mensaje);
        await this.cargar();
        return;
      }
      this.errorEnvio.set(r.error.mensaje);
      const folios = r.error.cuerpo?.['folios'];
      this.folios.set(Array.isArray(folios) ? folios.map(String) : []);
      if (esConflicto(r.error)) {
        this.tecnicoEnEdicion.set(undefined);
        this.bahiaEnEdicion.set(undefined);
        await this.cargar();
      }
    });
  }
}
