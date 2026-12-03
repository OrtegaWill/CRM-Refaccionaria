import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import type { ErrorUi } from '@nucleo/administracion';
import {
  ControlServicio,
  ElementoDeCatalogo,
  IntentoLogico,
  NombreDeCatalogo,
} from '@nucleo/control';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { confirmar } from '../compartido/confirmacion';
import { ReferenciasServicio, TipoDeMotivo } from '../compartido/referencias.servicio';

/** Los tipos de forma de pago que admite el servidor y cómo se llaman (IT-062, punto 3). */
export const TIPOS_DE_FORMA_DE_PAGO: readonly { clave: string; nombre: string }[] = [
  { clave: 'efectivo', nombre: 'Efectivo' },
  { clave: 'electronico', nombre: 'Electrónico (tarjeta, transferencia)' },
  { clave: 'otro', nombre: 'Otro' },
];

/** El mismo código cubre desactivar el efectivo (DEC-173) y cambiar cuál es el vigente (DEC-175): el texto vale para ambos. */
const MENSAJE_EFECTIVO_CON_TURNOS =
  'No se puede hacer este cambio mientras haya turnos de caja abiertos: desactiva el efectivo o cambia cuál forma de pago en efectivo usa la caja. Haz el corte de esos turnos y vuelve a intentarlo.';

function conMensajeDeCatalogo(error: ErrorUi): ErrorUi {
  return error.codigo === 'core.catalogo.efectivo_con_turnos_abiertos'
    ? { ...error, mensaje: MENSAJE_EFECTIVO_CON_TURNOS }
    : error;
}

export const ETIQUETA_CATALOGO: Readonly<Record<NombreDeCatalogo, string>> = {
  monedas: 'Monedas',
  'formas-pago': 'Formas de pago',
  motivos: 'Motivos',
  'divisiones-territoriales': 'Divisiones territoriales',
};

export interface DatosDeElemento {
  readonly catalogo: NombreDeCatalogo;
  /** `null`: elemento nuevo. */
  readonly elemento: ElementoDeCatalogo | null;
}

/**
 * Alta, edición y desactivación de un elemento de catálogo (IT-020, alcance 6; SPEC-CORE-002 §5.1).
 * Nunca se borra: desactivar es `activo: false` con `version` y pide confirmación. La clave repetida y el
 * 422 `en_uso` (algo en uso no se puede desactivar) se muestran con su mensaje. Se cierra con `true` si algo cambió.
 */
@Component({
  selector: 'app-catalogo-elemento',
  imports: [Aviso, Boton, Campo],
  template: `
    <div class="formulario">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          @if (e.recargar) {
            <button uiBoton type="button" data-recargar [disabled]="ocupado()" (click)="recargar()">
              Recargar
            </button>
          }
        </ui-aviso>
      }
      @if (inactivo()) {
        <ui-aviso tono="informacion" data-inactivo>
          Este elemento está inactivo: no se ofrece en las pantallas nuevas, pero se conserva su
          historia.
        </ui-aviso>
      }
      <form class="formulario" novalidate (submit)="guardar($event)">
        <ui-campo etiqueta="Clave" [(valor)]="clave" [error]="errorClave()" />
        <ui-campo etiqueta="Descripción" [(valor)]="descripcion" [error]="errorDescripcion()" />
        @if (datos.catalogo === 'motivos') {
          <div class="campo-nativo">
            <label for="tipo-motivo">Tipo de motivo</label>
            <select id="tipo-motivo" data-tipo (change)="tipo.set($any($event.target).value)">
              <option value="" [selected]="tipo() === ''">Elige…</option>
              @for (t of tiposDeMotivo(); track t.clave) {
                <option [value]="t.clave" [selected]="tipo() === t.clave">{{ t.nombre }}</option>
              }
              @if (tipo() !== '' && !conocido(tipo())) {
                <option [value]="tipo()" selected>{{ tipo() }} (ningún módulo lo usa hoy)</option>
              }
            </select>
            @if (errorTipo(); as e) {
              <p class="ayuda" role="alert" data-error-tipo>{{ e }}</p>
            }
          </div>
        }
        @if (datos.catalogo === 'formas-pago') {
          <div class="campo-nativo">
            <label for="tipo-forma">Tipo de forma de pago</label>
            <select id="tipo-forma" data-tipo (change)="tipo.set($any($event.target).value)">
              <option value="" [selected]="tipo() === ''">Elige…</option>
              @for (t of tiposDeForma; track t.clave) {
                <option [value]="t.clave" [selected]="tipo() === t.clave">{{ t.nombre }}</option>
              }
            </select>
            @if (errorTipo(); as e) {
              <p class="ayuda" role="alert" data-error-tipo>{{ e }}</p>
            }
          </div>
          <label class="casilla-fila">
            <input
              type="checkbox"
              data-requiere-referencia
              [checked]="requiereReferencia()"
              (change)="requiereReferencia.set($any($event.target).checked)"
            />
            Pide el folio de aprobación de la terminal
          </label>
        }
        @if (datos.catalogo === 'divisiones-territoriales') {
          <ui-campo etiqueta="Nivel" [(valor)]="nivel" />
          <ui-campo
            etiqueta="Identificador de la división superior (opcional)"
            [(valor)]="padreId"
          />
        }
        <div class="acciones">
          <button uiBoton type="button" variante="fantasma" (click)="cerrar()">Cancelar</button>
          <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
            {{ nuevo ? 'Crear elemento' : 'Guardar cambios' }}
          </button>
        </div>
      </form>
      @if (actual(); as e) {
        <section class="seccion" aria-labelledby="catalogo-estado">
          <h3 id="catalogo-estado">Estado</h3>
          <div class="acciones">
            @if (e.activo) {
              <button
                uiBoton
                type="button"
                variante="destructivo"
                data-desactivar
                [disabled]="ocupado()"
                (click)="cambiarActivo(false)"
              >
                Desactivar
              </button>
            } @else {
              <button
                uiBoton
                type="button"
                data-activar
                [disabled]="ocupado()"
                (click)="cambiarActivo(true)"
              >
                Reactivar
              </button>
            }
          </div>
        </section>
      }
    </div>
  `,
  styleUrls: ['../compartido/estilos.css', '../compartido/estilos-control.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CatalogoElemento {
  private readonly api = inject(ControlServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly referencias = inject(ReferenciasServicio);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeElemento;
  private readonly intento = new IntentoLogico();
  private cambio = false;

  protected readonly nuevo = this.datos.elemento === null;
  protected readonly actual = signal<ElementoDeCatalogo | null>(this.datos.elemento);
  protected readonly clave = signal(this.datos.elemento?.clave ?? '');
  protected readonly descripcion = signal(this.datos.elemento?.descripcion ?? '');
  protected readonly tipo = signal(this.datos.elemento?.tipo ?? '');
  protected readonly requiereReferencia = signal(this.datos.elemento?.requiereReferencia === true);
  protected readonly tiposDeForma = TIPOS_DE_FORMA_DE_PAGO;
  protected readonly tiposDeMotivo = signal<readonly TipoDeMotivo[]>([]);
  protected readonly errorTipo = signal<string | null>(null);
  protected readonly nivel = signal(this.datos.elemento?.nivel ?? '');
  protected readonly padreId = signal(this.datos.elemento?.padreId ?? '');
  protected readonly errorClave = signal<string | null>(null);
  protected readonly errorDescripcion = signal<string | null>(null);
  protected readonly error = signal<ErrorUi | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly inactivo = computed(() => this.actual()?.activo === false);

  constructor() {
    if (this.datos.catalogo === 'motivos')
      void this.referencias.tiposDeMotivo().then((r) => {
        if (r.ok) this.tiposDeMotivo.set(r.valor.datos);
      });
  }

  protected conocido(clave: string): boolean {
    return this.tiposDeMotivo().some((t) => t.clave === clave);
  }

  protected cerrar(): void {
    this.ref.cerrar(this.cambio);
  }

  /** Los campos propios del catálogo, solo los que aplican a este. */
  private propios() {
    const c = this.datos.catalogo;
    return {
      ...((c === 'motivos' || c === 'formas-pago') && this.tipo().trim()
        ? { tipo: this.tipo().trim() }
        : {}),
      ...(c === 'formas-pago' ? { requiereReferencia: this.requiereReferencia() } : {}),
      ...(c === 'divisiones-territoriales'
        ? {
            ...(this.nivel().trim() ? { nivel: this.nivel().trim() } : {}),
            ...(this.padreId().trim() ? { padreId: this.padreId().trim() } : {}),
          }
        : {}),
    };
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.error.set(null);
    this.errorClave.set(this.clave().trim() ? null : 'Escribe la clave.');
    this.errorDescripcion.set(this.descripcion().trim() ? null : 'Escribe la descripción.');
    const pideTipo = this.datos.catalogo === 'motivos' || this.datos.catalogo === 'formas-pago';
    this.errorTipo.set(pideTipo && !this.tipo().trim() ? 'Elige el tipo de la lista.' : null);
    if (this.errorClave() || this.errorDescripcion() || this.errorTipo()) return;
    const base = {
      clave: this.clave().trim(),
      descripcion: this.descripcion().trim(),
      ...this.propios(),
    };
    const actual = this.actual();
    this.ocupado.set(true);
    const edicion = actual ? { ...base, activo: actual.activo, version: actual.version } : null;
    const r = await this.intento.ejecutar(edicion ?? base, (k) =>
      actual && edicion
        ? this.api.editarElementoDeCatalogo(this.datos.catalogo, actual.id, edicion, k)
        : this.api.crearElementoDeCatalogo(this.datos.catalogo, base, k),
    );
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(conMensajeDeCatalogo(r.error));
      return;
    }
    this.notificaciones.mostrar(actual ? 'Elemento guardado' : 'Elemento creado');
    if (!actual) this.ref.cerrar(true);
    else {
      this.cambio = true;
      this.actual.set(r.valor);
    }
  }

  protected async cambiarActivo(activo: boolean): Promise<void> {
    const actual = this.actual();
    if (this.ocupado() || !actual) return;
    if (!activo) {
      const acepta = await confirmar(this.superposicion, {
        titulo: 'Desactivar elemento',
        mensaje: `${actual.clave} dejará de ofrecerse en las pantallas nuevas. Nunca se borra: se conserva su historia y puedes reactivarlo.`,
        textoConfirmar: 'Desactivar',
        destructiva: true,
      });
      if (!acepta) return;
    }
    this.error.set(null);
    this.ocupado.set(true);
    const cambio = {
      clave: actual.clave,
      descripcion: actual.descripcion,
      ...(actual.tipo ? { tipo: actual.tipo } : {}),
      ...(this.datos.catalogo === 'formas-pago'
        ? { requiereReferencia: actual.requiereReferencia === true }
        : {}),
      ...(actual.nivel ? { nivel: actual.nivel } : {}),
      ...(actual.padreId ? { padreId: actual.padreId } : {}),
      activo,
      version: actual.version,
    };
    const r = await this.intento.ejecutar(cambio, (k) =>
      this.api.editarElementoDeCatalogo(this.datos.catalogo, actual.id, cambio, k),
    );
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(conMensajeDeCatalogo(r.error));
      return;
    }
    this.cambio = true;
    this.actual.set(r.valor);
    this.notificaciones.mostrar(activo ? 'Elemento reactivado' : 'Elemento desactivado');
  }

  /** Tras un 409 de versión: vuelve a leer el elemento y descarta lo escrito. */
  protected async recargar(): Promise<void> {
    const actual = this.actual();
    if (!actual) return;
    this.ocupado.set(true);
    const r = await this.api.listarCatalogo(this.datos.catalogo, { pagina: 1, tamano: 200 });
    this.ocupado.set(false);
    const fresco = r.ok ? r.valor.datos.find((x) => x.id === actual.id) : undefined;
    if (r.ok && fresco) {
      this.actual.set(fresco);
      this.clave.set(fresco.clave);
      this.descripcion.set(fresco.descripcion);
      this.tipo.set(fresco.tipo ?? '');
      this.requiereReferencia.set(fresco.requiereReferencia === true);
      this.nivel.set(fresco.nivel ?? '');
      this.padreId.set(fresco.padreId ?? '');
      this.error.set(null);
      this.cambio = true;
    } else {
      this.error.set(
        r.ok
          ? { clase: 'no-existe', mensaje: 'No existe o no tienes acceso.', recargar: false }
          : r.error,
      );
    }
  }
}
