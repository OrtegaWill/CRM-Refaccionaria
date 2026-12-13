import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { IntentoLogico, SesionServicio, tienePermiso } from '@nucleo';
import type {
  CambioDeConcepto,
  Clasificacion,
  CodigoDeConcepto,
  Concepto,
  DatosDeConceptoNuevo,
  ErrorDeApi,
  Impuesto,
  TipoDeCodigo,
  TipoDeConcepto,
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
import { aEntero, aImporte, sinVacio } from '../ter-cat/comun';
import { PERMISOS_CAT } from '../ter-cat/permisos';
import { SelectorConcepto } from './selector-concepto';

export interface DatosDeFormularioDeConcepto {
  /** `null`: concepto nuevo. */
  readonly concepto: Concepto | null;
  readonly categorias: readonly Clasificacion[];
  readonly marcas: readonly Clasificacion[];
  readonly unidades: readonly Clasificacion[];
  /** Los impuestos del catálogo, para asignarlos al concepto (FR-CAT-008). */
  readonly impuestos: readonly Impuesto[];
  /** Lo ya capturado en otra pantalla, para no escribirlo dos veces (solo en un concepto nuevo). */
  readonly inicial?: {
    readonly codigo: string;
    readonly nombre: string;
    readonly categoriaId: string | null;
    readonly marcaId: string | null;
    readonly unidadMedidaId: string | null;
    readonly impuestoIds: readonly string[];
    readonly codigoBarras: string;
    readonly costo: string;
    /** No son del concepto: solo se enseñan para copiarlos. */
    readonly precio: string;
    readonly nota: string;
  };
}

export const TIPOS_DE_CONCEPTO: OpcionSelector<TipoDeConcepto>[] = [
  { valor: 'producto', etiqueta: 'Producto' },
  { valor: 'servicio', etiqueta: 'Servicio' },
  { valor: 'concepto', etiqueta: 'Concepto' },
];
const ESTADOS: OpcionSelector<'activo' | 'descontinuado' | 'sustituido'>[] = [
  { valor: 'activo', etiqueta: 'Activo' },
  { valor: 'descontinuado', etiqueta: 'Descontinuado' },
  { valor: 'sustituido', etiqueta: 'Sustituido' },
];
const TIPOS_DE_CODIGO: OpcionSelector<TipoDeCodigo>[] = [
  { valor: 'barras', etiqueta: 'Código de barras' },
  { valor: 'secundario', etiqueta: 'Código secundario' },
];

/** ¿Los dos conjuntos tienen los mismos identificadores, sin importar el orden? */
const mismosIds = (a: readonly string[], b: readonly string[]): boolean =>
  a.length === b.length && a.every((x) => b.includes(x));

interface RenglonDeCodigo {
  readonly clave: number;
  readonly codigo: string;
  readonly tipo: TipoDeCodigo;
}

/**
 * Alta y edición de un concepto (IT-024; SPEC-CAT-001 §5.1). El código interno y el tipo no se editan
 * (DEC-115, punto 4). El costo de referencia solo lo ve y lo escribe quien tiene `cat.costo.consultar`: sin ese
 * permiso el campo ni aparece. La duración del servicio se captura en minutos (DEC-116, decisión 8). Los
 * impuestos se eligen del catálogo de impuestos (IT-029, C6) y, igual que los códigos, reemplazar manda el
 * conjunto completo; solo viajan si cambiaron.
 */
@Component({
  selector: 'app-concepto-formulario',
  imports: [Aviso, Boton, Campo, SelectorConcepto, Selector],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          @if (e.recargar) {
            <span>Cierra y vuelve a abrir el concepto.</span>
          }
        </ui-aviso>
      }
      @if (datos.inicial; as i) {
        @if (i.precio || i.nota) {
          <ui-aviso tono="advertencia" data-por-copiar>
            Aquí no se guardan; cópialos antes de cerrar.
            @if (i.precio) {
              <span>Precio de venta: {{ i.precio }}.</span>
            }
            @if (i.nota) {
              <span>Nota: {{ i.nota }}</span>
            }
          </ui-aviso>
        }
      }
      <ui-selector
        etiqueta="Tipo"
        [opciones]="tipos"
        [(valor)]="tipo"
        [deshabilitado]="!!datos.concepto"
      />
      <ui-campo
        etiqueta="Código interno"
        [(valor)]="codigo"
        [error]="errorCodigo()"
        [deshabilitado]="!!datos.concepto"
      />
      <ui-campo etiqueta="Nombre" [(valor)]="nombre" [error]="errorNombre()" />
      <ui-campo etiqueta="Descripción" [(valor)]="descripcion" />
      <ui-selector
        etiqueta="Categoría"
        marcador="Sin categoría"
        [opciones]="categorias"
        [buscable]="true"
        [(valor)]="categoriaId"
      />
      <ui-selector
        etiqueta="Marca"
        marcador="Sin marca"
        [opciones]="marcas"
        [buscable]="true"
        [(valor)]="marcaId"
      />
      <ui-selector
        etiqueta="Unidad de medida"
        marcador="Elige la unidad"
        [opciones]="unidades"
        [error]="errorUnidad()"
        [(valor)]="unidadMedidaId"
      />
      <p class="ayuda" data-crear-unidades>
        @if (unidades.length === 0) {
          Todavía no hay unidades de medida: sin una no se puede guardar el producto.
        } @else {
          ¿No está la unidad que necesitas?
        }
        Se crean en Catálogo, Clasificaciones, Unidades de medida:
        <a href="/catalogo/clasificaciones?clasificacion=unidades" (click)="irAUnidades($event)"
          >crear una unidad de medida</a
        >.
      </p>
      @if (tipo() === 'producto') {
        <label class="casilla-fila">
          <input
            class="casilla"
            type="checkbox"
            data-existencias
            [checked]="manejaExistencias()"
            (change)="manejaExistencias.set($any($event.target).checked)"
          />
          Maneja existencias
        </label>
      }
      @if (puedeVerCosto()) {
        <ui-campo etiqueta="Costo de referencia" [(valor)]="costo" [error]="errorCosto()" />
      }
      @if (tipo() === 'servicio') {
        <ui-campo etiqueta="Precio mínimo" [(valor)]="precioMinimo" [error]="errorPrecioMinimo()" />
        <ui-campo
          etiqueta="Duración estimada (minutos)"
          [(valor)]="duracion"
          [error]="errorDuracion()"
        />
      }

      <fieldset class="seccion" data-impuestos>
        <legend class="titulo-seccion">Impuestos</legend>
        @for (i of impuestosOfrecidos; track i.id) {
          <label class="casilla-fila">
            <input
              class="casilla"
              type="checkbox"
              [attr.data-impuesto]="i.clave"
              [checked]="impuestoIds().includes(i.id)"
              (change)="alternarImpuesto(i.id, $any($event.target).checked)"
            />
            {{ i.nombre }} ({{ i.tasa }} %){{ i.activo ? '' : ' · inactivo' }}
          </label>
        } @empty {
          <p class="ayuda" data-sin-impuestos>
            Todavía no hay impuestos. Créalos en Catálogo, Impuestos.
          </p>
        }
      </fieldset>

      <fieldset class="seccion">
        <legend class="titulo-seccion">Códigos de barras y secundarios</legend>
        @for (c of codigos(); track c.clave) {
          <div class="conversion" data-renglon-codigo>
            <ui-campo
              [etiqueta]="'Código ' + (c.clave + 1)"
              [valor]="c.codigo"
              (valorChange)="cambiarCodigo(c.clave, { codigo: $event })"
            />
            <ui-selector
              [etiqueta]="'Tipo del código ' + (c.clave + 1)"
              [opciones]="tiposDeCodigo"
              [valor]="c.tipo"
              (valorChange)="cambiarCodigo(c.clave, { tipo: $event ?? 'barras' })"
            />
            <button
              uiBoton
              type="button"
              variante="fantasma"
              [attr.aria-label]="'Quitar el código ' + (c.clave + 1)"
              (click)="quitarCodigo(c.clave)"
            >
              Quitar
            </button>
          </div>
        }
        <button
          uiBoton
          type="button"
          variante="fantasma"
          data-agregar-codigo
          (click)="agregarCodigo()"
        >
          Agregar código
        </button>
      </fieldset>

      @if (datos.concepto) {
        <ui-selector etiqueta="Estado" [opciones]="estados" [(valor)]="estado" />
        @if (estado() === 'sustituido') {
          <app-selector-concepto
            etiqueta="Sustituto"
            [semilla]="semillaSustituto"
            [error]="errorSustituto()"
            [(valor)]="sustitutoId"
          />
        }
      }

      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(false)">
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
          {{ datos.concepto ? 'Guardar cambios' : 'Crear concepto' }}
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ConceptoFormulario {
  private readonly api = inject(CatalogoServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly sesion = inject(SesionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeFormularioDeConcepto;
  private readonly intento = new IntentoLogico();
  private readonly c = this.datos.concepto;
  private siguienteCodigo = 0;

  protected readonly tipos = TIPOS_DE_CONCEPTO;
  protected readonly estados = ESTADOS;
  protected readonly tiposDeCodigo = TIPOS_DE_CODIGO;
  protected readonly categorias = this.opciones(this.datos.categorias);
  protected readonly marcas = this.opciones(this.datos.marcas);
  protected readonly unidades = this.opciones(this.datos.unidades);
  private readonly router = inject(Router);
  protected readonly semillaSustituto: OpcionSelector | null = this.c?.sustituto
    ? {
        valor: this.c.sustituto.id,
        etiqueta: `${this.c.sustituto.codigo} · ${this.c.sustituto.nombre}`,
      }
    : null;

  protected readonly puedeVerCosto = computed(
    () =>
      tienePermiso(this.sesion.permisos(), PERMISOS_CAT.consultarCosto) ||
      // Un concepto que ya trae el costo es de quien puede verlo.
      (this.c !== null && this.c.costoReferencia !== undefined),
  );
  protected readonly tipo = signal<TipoDeConcepto | null>(this.c?.tipo ?? 'producto');
  protected readonly codigo = signal(this.c?.codigo ?? this.datos.inicial?.codigo ?? '');
  protected readonly nombre = signal(this.c?.nombre ?? this.datos.inicial?.nombre ?? '');
  protected readonly descripcion = signal(this.c?.descripcion ?? '');
  protected readonly categoriaId = signal<string | null>(
    this.c?.categoriaId ?? this.datos.inicial?.categoriaId ?? null,
  );
  protected readonly marcaId = signal<string | null>(
    this.c?.marcaId ?? this.datos.inicial?.marcaId ?? null,
  );
  protected readonly unidadMedidaId = signal<string | null>(
    this.c?.unidadMedidaId ?? this.datos.inicial?.unidadMedidaId ?? null,
  );
  protected readonly manejaExistencias = signal(this.c?.manejaExistencias ?? true);
  protected readonly costo = signal(
    this.c?.costoReferencia == null
      ? (this.datos.inicial?.costo ?? '')
      : String(this.c.costoReferencia),
  );
  protected readonly precioMinimo = signal(
    this.c?.servicio?.precioMinimo == null ? '' : String(this.c.servicio.precioMinimo),
  );
  protected readonly duracion = signal(
    this.c?.servicio?.duracionEstimada == null ? '' : String(this.c.servicio.duracionEstimada),
  );
  protected readonly estado = signal<'activo' | 'descontinuado' | 'sustituido' | null>(
    this.c && this.c.estado !== 'inactivo' ? this.c.estado : 'activo',
  );
  protected readonly sustitutoId = signal<string | null>(this.c?.sustitutoId ?? null);
  /** Los activos y, de los inactivos, solo los que el concepto ya tiene (para poder quitarlos). */
  protected readonly impuestosOfrecidos = this.datos.impuestos.filter(
    (i) => i.activo || (this.c?.impuestoIds ?? []).includes(i.id),
  );
  protected readonly impuestoIds = signal<readonly string[]>(
    this.c?.impuestoIds ?? this.datos.inicial?.impuestoIds ?? [],
  );
  protected readonly codigos = signal<readonly RenglonDeCodigo[]>(
    (
      this.c?.codigos ??
      (this.datos.inicial?.codigoBarras
        ? [{ codigo: this.datos.inicial.codigoBarras, tipo: 'barras' as const }]
        : [])
    ).map((x: Pick<CodigoDeConcepto, 'codigo' | 'tipo'>) => ({
      clave: this.siguienteCodigo++,
      codigo: x.codigo,
      tipo: x.tipo,
    })),
  );

  protected readonly errorCodigo = signal<string | null>(null);
  protected readonly errorNombre = signal<string | null>(null);
  protected readonly errorUnidad = signal<string | null>(null);
  protected readonly errorCosto = signal<string | null>(null);
  protected readonly errorPrecioMinimo = signal<string | null>(null);
  protected readonly errorDuracion = signal<string | null>(null);
  protected readonly errorSustituto = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);

  private opciones(l: readonly Clasificacion[]): OpcionSelector[] {
    return l.filter((x) => x.activo).map((x) => ({ valor: x.id, etiqueta: x.nombre }));
  }

  protected alternarImpuesto(id: string, marcado: boolean): void {
    this.impuestoIds.update((l) =>
      marcado ? (l.includes(id) ? l : [...l, id]) : l.filter((x) => x !== id),
    );
  }

  protected agregarCodigo(): void {
    this.codigos.update((l) => [
      ...l,
      { clave: this.siguienteCodigo++, codigo: '', tipo: 'barras' },
    ]);
  }

  protected quitarCodigo(clave: number): void {
    this.codigos.update((l) => l.filter((x) => x.clave !== clave));
  }

  protected cambiarCodigo(
    clave: number,
    cambio: Partial<Pick<RenglonDeCodigo, 'codigo' | 'tipo'>>,
  ): void {
    this.codigos.update((l) => l.map((x) => (x.clave === clave ? { ...x, ...cambio } : x)));
  }

  private opcional(
    texto: string,
    convertir: (t: string) => number | null,
    mensaje: string,
    error: (m: string | null) => void,
  ): number | undefined | 'mal' {
    if (texto.trim() === '') {
      error(null);
      return undefined;
    }
    const v = convertir(texto);
    error(v === null ? mensaje : null);
    return v === null ? 'mal' : v;
  }

  /** Va a crear las unidades de medida; cierra este panel antes de salir (IT-035, H7). */
  protected irAUnidades(evento: Event): void {
    evento.preventDefault();
    this.ref.cerrar(false);
    void this.router.navigate(['/catalogo/clasificaciones'], {
      queryParams: { clasificacion: 'unidades' },
    });
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.error.set(null);
    this.errorCodigo.set(this.c || this.codigo().trim() ? null : 'Escribe el código interno.');
    this.errorNombre.set(this.nombre().trim() ? null : 'Escribe el nombre.');
    this.errorUnidad.set(this.unidadMedidaId() ? null : 'Elige la unidad de medida.');
    this.errorSustituto.set(
      this.c && this.estado() === 'sustituido' && !this.sustitutoId()
        ? 'Elige el sustituto.'
        : null,
    );
    const costo = this.puedeVerCosto()
      ? this.opcional(this.costo(), aImporte, 'Escribe un importe con hasta dos decimales.', (m) =>
          this.errorCosto.set(m),
        )
      : undefined;
    const esServicio = this.tipo() === 'servicio';
    const minimo = esServicio
      ? this.opcional(
          this.precioMinimo(),
          aImporte,
          'Escribe un importe con hasta dos decimales.',
          (m) => this.errorPrecioMinimo.set(m),
        )
      : undefined;
    const duracion = esServicio
      ? this.opcional(this.duracion(), aEntero, 'Escribe los minutos como un número entero.', (m) =>
          this.errorDuracion.set(m),
        )
      : undefined;
    if (
      this.errorCodigo() ||
      this.errorNombre() ||
      this.errorUnidad() ||
      this.errorSustituto() ||
      costo === 'mal' ||
      minimo === 'mal' ||
      duracion === 'mal'
    )
      return;
    const codigos = this.codigos()
      .filter((x) => x.codigo.trim())
      .map((x) => ({ codigo: x.codigo.trim(), tipo: x.tipo }));
    const servicio = esServicio
      ? {
          ...(minimo !== undefined ? { precioMinimo: minimo as number } : {}),
          ...(duracion !== undefined ? { duracionEstimada: duracion as number } : {}),
        }
      : undefined;

    this.ocupado.set(true);
    let r;
    if (!this.c) {
      const cuerpo: DatosDeConceptoNuevo = {
        tipo: this.tipo() as TipoDeConcepto,
        codigo: this.codigo().trim(),
        nombre: this.nombre().trim(),
        descripcion: sinVacio(this.descripcion()),
        categoriaId: this.categoriaId() ?? undefined,
        marcaId: this.marcaId() ?? undefined,
        unidadMedidaId: this.unidadMedidaId() as string,
        ...(this.tipo() === 'producto' ? { manejaExistencias: this.manejaExistencias() } : {}),
        ...(costo !== undefined ? { costoReferencia: costo as number } : {}),
        ...(codigos.length ? { codigos } : {}),
        ...(servicio ? { servicio } : {}),
        ...(this.impuestoIds().length ? { impuestoIds: this.impuestoIds() } : {}),
      };
      r = await this.intento.ejecutar(cuerpo, (k) => this.api.crearConcepto(cuerpo, k));
    } else {
      const c = this.c;
      const estado = this.estado();
      const servicioCambiado: { precioMinimo?: number | null; duracionEstimada?: number | null } = {
        ...(((minimo as number | undefined) ?? null) !== (c.servicio?.precioMinimo ?? null)
          ? { precioMinimo: (minimo as number | undefined) ?? null }
          : {}),
        ...(((duracion as number | undefined) ?? null) !== (c.servicio?.duracionEstimada ?? null)
          ? { duracionEstimada: (duracion as number | undefined) ?? null }
          : {}),
      };
      const cuerpo: CambioDeConcepto = {
        ...(this.nombre().trim() !== c.nombre ? { nombre: this.nombre().trim() } : {}),
        ...(this.descripcion().trim() !== (c.descripcion ?? '')
          ? { descripcion: sinVacio(this.descripcion()) ?? null }
          : {}),
        ...(this.categoriaId() !== c.categoriaId ? { categoriaId: this.categoriaId() } : {}),
        ...(this.marcaId() !== c.marcaId ? { marcaId: this.marcaId() } : {}),
        ...(this.unidadMedidaId() !== c.unidadMedidaId
          ? { unidadMedidaId: this.unidadMedidaId() as string }
          : {}),
        ...(c.tipo === 'producto' && this.manejaExistencias() !== c.manejaExistencias
          ? { manejaExistencias: this.manejaExistencias() }
          : {}),
        // Costo: solo si la persona lo puede ver; vaciado va como `null` explícito y sin editar no viaja.
        ...(this.puedeVerCosto() && (costo ?? null) !== (c.costoReferencia ?? null)
          ? { costoReferencia: (costo as number | undefined) ?? null }
          : {}),
        ...(estado && estado !== c.estado ? { estado } : {}),
        ...(estado === 'sustituido' ? { sustitutoId: this.sustitutoId() } : {}),
        // Los códigos, si viajan, reemplazan el conjunto completo.
        ...(JSON.stringify(codigos) !==
        JSON.stringify(c.codigos.map((x) => ({ codigo: x.codigo, tipo: x.tipo })))
          ? { codigos }
          : {}),
        // Los impuestos, si viajan, reemplazan el conjunto completo.
        ...(!mismosIds(this.impuestoIds(), c.impuestoIds)
          ? { impuestoIds: this.impuestoIds() }
          : {}),
        ...(esServicio && Object.keys(servicioCambiado).length
          ? { servicio: servicioCambiado }
          : {}),
        version: c.version,
      };
      r = await this.intento.ejecutar(cuerpo, (k) => this.api.editarConcepto(c.id, cuerpo, k));
    }
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar(this.c ? 'Concepto guardado' : 'Concepto creado');
    this.ref.cerrar(true);
  }
}
