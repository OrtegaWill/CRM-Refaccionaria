import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { IntentoLogico } from '@nucleo';
import type {
  CambioDeClasificacion,
  Clasificacion,
  Conversion,
  DatosDeClasificacion,
  ErrorDeApi,
  NombreDeClasificacion,
} from '@nucleo/catalogo';
import { CatalogoServicio } from '@nucleo/catalogo';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';
import { aDecimal } from '../ter-cat/comun';

export interface DatosDeFormularioDeClasificacion {
  readonly nombre: NombreDeClasificacion;
  /** Etiqueta en singular: «categoría», «marca» o «unidad de medida». */
  readonly singular: string;
  /** `null`: elemento nuevo. */
  readonly elemento: Clasificacion | null;
  /** Todas, para elegir el padre (categorías) o las unidades de las conversiones. */
  readonly todas: readonly Clasificacion[];
}

interface Renglon {
  readonly clave: number;
  readonly hacia: string | null;
  readonly factor: string;
}

/**
 * Alta y edición de una categoría, una marca o una unidad de medida (IT-024; SPEC-CAT-001 §5.1). Nunca se
 * borra: se desactiva con `activo: false`, y el servidor responde 422 `cat.clasificacion.en_uso` si hay
 * conceptos activos que la usan. La clave no se edita. Las conversiones de una unidad reemplazan el conjunto
 * completo y llevan un factor positivo hacia otra unidad.
 */
@Component({
  selector: 'app-clasificacion-formulario',
  imports: [Aviso, Boton, Campo, Selector],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      <ui-campo
        etiqueta="Clave"
        [(valor)]="clave"
        [error]="errorClave()"
        [deshabilitado]="!!datos.elemento"
      />
      <ui-campo etiqueta="Nombre" [(valor)]="nombre" [error]="errorNombre()" />
      @if (datos.nombre === 'categorias') {
        <ui-selector
          etiqueta="Categoría padre"
          marcador="Sin padre"
          [opciones]="padres"
          [buscable]="true"
          [(valor)]="padreId"
        />
      }
      @if (datos.nombre === 'unidades') {
        <fieldset class="seccion">
          <legend class="titulo-seccion">Conversiones</legend>
          @for (c of conversiones(); track c.clave) {
            <div class="conversion" data-renglon-conversion>
              <ui-selector
                [etiqueta]="'Hacia la unidad ' + (c.clave + 1)"
                [opciones]="otras"
                [valor]="c.hacia"
                (valorChange)="cambiar(c.clave, { hacia: $event })"
              />
              <ui-campo
                [etiqueta]="'Factor ' + (c.clave + 1)"
                [valor]="c.factor"
                (valorChange)="cambiar(c.clave, { factor: $event })"
              />
              <button
                uiBoton
                type="button"
                variante="fantasma"
                [attr.aria-label]="'Quitar la conversión ' + (c.clave + 1)"
                (click)="quitar(c.clave)"
              >
                Quitar
              </button>
            </div>
          }
          @if (errorConversion(); as m) {
            <p class="ayuda" role="alert" data-error-conversion>{{ m }}</p>
          }
          <button
            uiBoton
            type="button"
            variante="fantasma"
            data-agregar-conversion
            (click)="agregar()"
          >
            Agregar conversión
          </button>
        </fieldset>
      }
      @if (datos.elemento) {
        <label class="casilla-fila">
          <input
            class="casilla"
            type="checkbox"
            data-activo
            [checked]="activo()"
            (change)="activo.set($any($event.target).checked)"
          />
          Activo
        </label>
      }
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(false)">
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
          {{ datos.elemento ? 'Guardar cambios' : 'Crear ' + datos.singular }}
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ClasificacionFormulario {
  private readonly api = inject(CatalogoServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeFormularioDeClasificacion;
  private readonly intento = new IntentoLogico();
  private readonly e = this.datos.elemento;
  private siguiente = 0;

  protected readonly padres: OpcionSelector[] = this.datos.todas
    .filter((x) => x.id !== this.e?.id)
    .map((x) => ({ valor: x.id, etiqueta: x.nombre }));
  protected readonly otras = this.padres;
  protected readonly clave = signal(this.e?.clave ?? '');
  protected readonly nombre = signal(this.e?.nombre ?? '');
  protected readonly padreId = signal<string | null>(this.e?.padreId ?? null);
  protected readonly activo = signal(this.e?.activo ?? true);
  protected readonly conversiones = signal<readonly Renglon[]>(
    (this.e?.conversiones ?? []).map((c) => ({
      clave: this.siguiente++,
      hacia: c.haciaUnidadId,
      factor: String(c.factor),
    })),
  );
  protected readonly errorClave = signal<string | null>(null);
  protected readonly errorNombre = signal<string | null>(null);
  protected readonly errorConversion = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);

  protected agregar(): void {
    this.conversiones.update((l) => [...l, { clave: this.siguiente++, hacia: null, factor: '' }]);
  }
  protected quitar(clave: number): void {
    this.conversiones.update((l) => l.filter((x) => x.clave !== clave));
  }
  protected cambiar(clave: number, c: Partial<Pick<Renglon, 'hacia' | 'factor'>>): void {
    this.conversiones.update((l) => l.map((x) => (x.clave === clave ? { ...x, ...c } : x)));
  }

  /** Conversiones válidas (factor positivo, otra unidad, sin repetir) o `null` con el motivo en pantalla. */
  private armarConversiones(): readonly Conversion[] | null {
    const lista: Conversion[] = [];
    for (const r of this.conversiones()) {
      const factor = aDecimal(r.factor);
      if (
        !r.hacia ||
        factor === null ||
        factor <= 0 ||
        lista.some((x) => x.haciaUnidadId === r.hacia)
      ) {
        this.errorConversion.set(
          'Cada conversión necesita otra unidad distinta y un factor positivo, sin repetir.',
        );
        return null;
      }
      lista.push({ haciaUnidadId: r.hacia, factor });
    }
    this.errorConversion.set(null);
    return lista;
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.error.set(null);
    this.errorClave.set(this.e || this.clave().trim() ? null : 'Escribe la clave.');
    this.errorNombre.set(this.nombre().trim() ? null : 'Escribe el nombre.');
    const conv = this.datos.nombre === 'unidades' ? this.armarConversiones() : undefined;
    if (this.errorClave() || this.errorNombre() || conv === null) return;
    const n = this.datos.nombre;
    this.ocupado.set(true);
    let r;
    if (!this.e) {
      const cuerpo: DatosDeClasificacion = {
        clave: this.clave().trim(),
        nombre: this.nombre().trim(),
        ...(n === 'categorias' ? { padreId: this.padreId() } : {}),
        ...(conv ? { conversiones: conv } : {}),
      };
      r = await this.intento.ejecutar(cuerpo, (k) => this.api.crearClasificacion(n, cuerpo, k));
    } else {
      const e = this.e;
      const cuerpo: CambioDeClasificacion = {
        ...(this.nombre().trim() !== e.nombre ? { nombre: this.nombre().trim() } : {}),
        ...(n === 'categorias' && this.padreId() !== (e.padreId ?? null)
          ? { padreId: this.padreId() }
          : {}),
        ...(this.activo() !== e.activo ? { activo: this.activo() } : {}),
        ...(conv ? { conversiones: conv } : {}),
        version: e.version,
      };
      r = await this.intento.ejecutar(cuerpo, (k) =>
        this.api.editarClasificacion(n, e.id, cuerpo, k),
      );
    }
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar(this.e ? 'Cambios guardados' : 'Creada');
    this.ref.cerrar(true);
  }
}
