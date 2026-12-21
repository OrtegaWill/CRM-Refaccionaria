import {
  ChangeDetectionStrategy,
  DestroyRef,
  InjectionToken,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { DOCUMENT } from '@angular/common';
import { Router } from '@angular/router';
import { IntentoLogico, SesionServicio, tienePermiso } from '@nucleo';
import type { ErrorDeApi, ErrorDeFila, Importacion as DatosDeImportacion } from '@nucleo/catalogo';
import { CatalogoServicio } from '@nucleo/catalogo';
import { Aviso, Boton, EstadoVacio, NotificacionServicio } from '@ui';
import { guardarArchivo } from '../archivos/guardar-archivo';
import { mostrarFecha } from '../ter-cat/comun';
import { PERMISOS_CAT } from '../ter-cat/permisos';

/** Hasta este número de filas la importación se procesa de inmediato; por encima, en segundo plano (DEC-116). */
export const FILAS_INMEDIATAS = 5000;
/** Cada cuánto se consulta el avance de una importación en segundo plano. */
export const INTERVALO_AVANCE_MS = new InjectionToken<number>('INTERVALO_AVANCE_MS', {
  factory: () => 2000,
});

/**
 * Las columnas de la plantilla CSV tal como las lee el servidor (SPEC-CAT-001 §6.2; `LectorDePlantilla.Columnas`). Solo
 * `codigo` es obligatoria en el archivo; lo demás depende de si el concepto es nuevo o ya existe.
 */
export const COLUMNAS_DE_LA_PLANTILLA: readonly { nombre: string; descripcion: string }[] = [
  {
    nombre: 'codigo',
    descripcion: 'Código interno del concepto. Obligatorio; no se repite en el archivo.',
  },
  { nombre: 'nombre', descripcion: 'Nombre. Obligatorio en un concepto nuevo.' },
  {
    nombre: 'tipo',
    descripcion: '«producto» o «servicio». Obligatorio en un concepto nuevo; no cambia después.',
  },
  {
    nombre: 'unidad',
    descripcion:
      'Clave de la unidad de medida, tal como está en Clasificaciones. Obligatoria en un concepto nuevo.',
  },
  { nombre: 'categoria', descripcion: 'Clave de la categoría. Opcional.' },
  { nombre: 'marca', descripcion: 'Clave de la marca. Opcional.' },
  { nombre: 'descripcion', descripcion: 'Texto libre. Opcional.' },
  {
    nombre: 'costo_referencia',
    descripcion:
      'Costo, con cuatro decimales como máximo. Solo si tienes el permiso de consultar costos.',
  },
  { nombre: 'codigo_barras', descripcion: 'Código de barras. Opcional.' },
  { nombre: 'lista', descripcion: 'Clave de la lista de precios. Va junto con «precio».' },
  {
    nombre: 'precio',
    descripcion: 'Precio en esa lista. Solo si tienes el permiso de administrar precios.',
  },
  {
    nombre: 'impuesto',
    descripcion:
      'Claves de impuestos de la empresa separadas por «|» (sin tasas). Con claves, reemplazan los impuestos del concepto; «-» lo deja sin impuestos; vacía: un concepto nuevo recibe el impuesto por omisión de la empresa y uno existente no cambia.',
  },
];

/**
 * Importación de conceptos y precios con plantilla (IT-024; SPEC-CAT-001 §5.1 y §6.2, FR-CAT-013). Siempre se
 * simula primero: una carga se registra aunque sea simulación, se valida completa y se reporta por fila. «Aplicar»
 * solo se habilita tras simular el **mismo archivo** sin errores; aplicar es todo o nada. Las columnas y el
 * formato de la plantilla son del negocio (X-08) y esta pantalla no los inventa: lo que no cumple lo dice el
 * servidor por fila. Si el archivo trae precios, el servidor además exige `cat.precio.administrar`.
 */
@Component({
  selector: 'app-importacion',
  imports: [Aviso, Boton, EstadoVacio],
  template: `
    <section class="pagina" aria-labelledby="titulo-importacion">
      <header class="encabezado">
        <h2 id="titulo-importacion">Importación</h2>
      </header>
      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para importar al catálogo">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        <p class="texto" data-ayuda>
          Elige el archivo de la plantilla y simula la carga: no se cambia nada hasta que aplicas.
          Con más de
          {{ filasInmediatas }} filas la importación se procesa en segundo plano.
        </p>
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            @for (d of detalleDeError(); track d) {
              <span class="ayuda" data-detalle>{{ d }}</span>
            }
          </ui-aviso>
        }
        <section class="seccion" aria-labelledby="titulo-plantilla">
          <h3 id="titulo-plantilla">Plantilla</h3>
          <button
            uiBoton
            type="button"
            data-plantilla
            [disabled]="ocupado()"
            (click)="descargarPlantilla()"
          >
            Descargar plantilla
          </button>
          <p class="texto" data-como-guardar>
            La importación solo acepta archivos <strong>.csv</strong>. Si trabajas en Excel: abre la
            plantilla, llena las filas y elige Archivo, Guardar como, «CSV UTF-8 (delimitado por
            comas)». No la guardes como libro de Excel (.xlsx).
          </p>
          <table class="tabla-simple" aria-label="Columnas de la plantilla" data-columnas>
            <thead>
              <tr>
                <th scope="col">Columna</th>
                <th scope="col">Qué lleva</th>
              </tr>
            </thead>
            <tbody>
              @for (c of columnas; track c.nombre) {
                <tr>
                  <th scope="row">
                    <code>{{ c.nombre }}</code>
                  </th>
                  <td>{{ c.descripcion }}</td>
                </tr>
              }
            </tbody>
          </table>
          <ui-aviso tono="informacion" data-aviso-impuesto>
            Si un concepto nuevo trae la celda impuesto vacía o el archivo no trae esa columna,
            recibe el impuesto por omisión de la empresa (parámetro
            cat.importacion.impuestos_por_omision, en Administración › Parámetros). Sin impuesto por
            omisión y con la columna presente, la fila del concepto nuevo marca error: escriba las
            claves o «-».
          </ui-aviso>
        </section>
        <div class="formulario">
          <label for="archivo-importacion">Archivo de la plantilla (.csv)</label>
          <input
            id="archivo-importacion"
            type="file"
            data-archivo
            accept=".csv,text/csv"
            [disabled]="ocupado()"
            [attr.aria-describedby]="rechazo() ? 'rechazo-archivo' : null"
            [attr.aria-invalid]="rechazo() ? 'true' : null"
            (change)="elegir($any($event.target).files)"
          />
          @if (rechazo(); as r) {
            <p class="ayuda" id="rechazo-archivo" role="alert" data-rechazo>{{ r }}</p>
          }
          <div class="acciones">
            <button
              uiBoton
              type="button"
              data-simular
              [disabled]="!archivo() || ocupado()"
              (click)="enviar(true)"
            >
              Simular
            </button>
            <button
              uiBoton
              type="button"
              variante="primario"
              data-aplicar
              [disabled]="!puedeAplicar() || ocupado()"
              (click)="enviar(false)"
            >
              Aplicar
            </button>
          </div>
          @if (archivo() && !puedeAplicar()) {
            <p class="ayuda" data-ayuda-simulacion>
              Para aplicar, primero simula este archivo sin errores.
            </p>
          }
        </div>

        @if (aplicando()) {
          <ui-aviso tono="informacion" titulo="Aplicando la importación" data-aplicando>
            Se están aplicando {{ aplicando() }} filas. Puede tardar unos segundos: no cierres esta
            pantalla.
          </ui-aviso>
        }

        @if (resultado(); as r) {
          @if (r.estado === 'procesando') {
            <ui-aviso tono="informacion" titulo="Procesando en segundo plano" data-procesando>
              Avance: {{ r.avance ?? 0 }} %.
              @if (errorDeAvance(); as f) {
                <span class="ayuda" role="alert" data-error-avance>
                  No se pudo consultar el avance: {{ f.mensaje }}
                  {{ f.reintenta ? 'Se vuelve a intentar sola.' : '' }}
                </span>
              } @else {
                Puedes quedarte en esta pantalla; se actualiza sola.
              }
              <button uiBoton type="button" data-consultar-avance (click)="vigilar(r.id, true)">
                Consultar avance
              </button>
            </ui-aviso>
          }
          <ui-aviso
            [tono]="
              r.filasConError ? 'advertencia' : r.estado === 'aplicada' ? 'correcto' : 'informacion'
            "
            [titulo]="
              r.estado === 'aplicada' ? 'Importación aplicada' : 'Resultado de la simulación'
            "
            data-resultado
          >
            <p data-resumen>
              {{ r.nombreArchivo }}: {{ r.totalFilas }} filas, {{ r.filasCorrectas }} correctas,
              {{ r.filasConError }} con error. Conceptos creados: {{ r.conceptosCreados }},
              actualizados: {{ r.conceptosActualizados }}; precios creados: {{ r.preciosCreados }}.
            </p>
          </ui-aviso>
          @if (contadoresDeImpuesto(r); as c) {
            <p class="texto" data-impuestos>
              Impuestos asignados: {{ c.asignados }}; nuevos con el impuesto por omisión:
              {{ c.porOmision }}; nuevos sin impuestos: {{ c.sinImpuesto }}.
            </p>
            @if (c.sinImpuesto > 0) {
              <ui-aviso tono="advertencia" data-sin-impuestos>
                {{ c.sinImpuesto }} conceptos nuevos
                {{ r.estado === 'aplicada' ? 'quedaron' : 'quedarán' }} sin impuestos.
              </ui-aviso>
            }
          }
          @if (r.errores.length) {
            <table class="tabla-simple" aria-label="Errores por fila">
              <thead>
                <tr>
                  <th scope="col">Fila</th>
                  <th scope="col">Columna</th>
                  <th scope="col">Error</th>
                </tr>
              </thead>
              <tbody>
                @for (e of r.errores; track $index) {
                  <tr data-fila-error>
                    <td>{{ e.fila }}</td>
                    <td>{{ e.columna ?? '' }}</td>
                    <td>{{ e.mensaje }}</td>
                  </tr>
                }
              </tbody>
            </table>
            @if (r.filasConError > r.errores.length) {
              <p class="ayuda">Se muestran los primeros {{ r.errores.length }} errores.</p>
            }
          }
        }

        <section class="seccion" aria-labelledby="titulo-historial-importaciones">
          <h3 id="titulo-historial-importaciones">Importaciones anteriores</h3>
          @if (anteriores().length === 0) {
            <p class="texto" data-vacio>Todavía no hay importaciones.</p>
          }
          <ul class="lista" aria-label="Importaciones anteriores">
            @for (i of anteriores(); track i.id) {
              <li>
                <span>
                  {{ i.nombreArchivo }} · {{ i.estado === 'aplicada' ? 'Aplicada' : 'Simulada' }} ·
                  {{ fecha(i.creadoEn) }} · {{ i.creadoPor.nombre }} · {{ i.totalFilas }} filas
                </span>
              </li>
            }
          </ul>
        </section>
      }
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Importacion {
  private readonly api = inject(CatalogoServicio);
  private readonly router = inject(Router);
  private readonly sesion = inject(SesionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly intentoSimular = new IntentoLogico();
  private readonly intentoAplicar = new IntentoLogico();

  protected readonly filasInmediatas = FILAS_INMEDIATAS;
  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_CAT.administrarConceptos),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly archivo = signal<File | null>(null);
  protected readonly rechazo = signal<string | null>(null);
  protected readonly columnas = COLUMNAS_DE_LA_PLANTILLA;

  /** Los contadores de impuestos solo se muestran si el servidor los trae (servidor anterior: no aparecen). */
  protected contadoresDeImpuesto(
    r: DatosDeImportacion,
  ): { asignados: number; porOmision: number; sinImpuesto: number } | null {
    if (
      r.impuestosAsignados === undefined ||
      r.impuestosPorOmision === undefined ||
      r.conceptosNuevosSinImpuesto === undefined
    )
      return null;
    return {
      asignados: r.impuestosAsignados,
      porOmision: r.impuestosPorOmision,
      sinImpuesto: r.conceptosNuevosSinImpuesto,
    };
  }
  private readonly documento = inject(DOCUMENT);
  protected readonly ocupado = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly resultado = signal<DatosDeImportacion | null>(null);
  protected readonly errorDeAvance = signal<{ mensaje: string; reintenta: boolean } | null>(null);
  protected readonly anteriores = signal<readonly DatosDeImportacion[]>([]);
  /** El archivo (nombre, tamaño y fecha) que se simuló sin errores. */
  private readonly simulado = signal<string | null>(null);
  /** La huella que el servidor dio al simular; aplicar la devuelve. */
  private huellaServidor: string | null = null;
  private readonly intervalo = inject(INTERVALO_AVANCE_MS);
  private temporizador: ReturnType<typeof setTimeout> | null = null;
  /** Cambia al dejar de seguir una importación: la consulta que ya iba en camino no se aplica. */
  private seguimiento = 0;
  /** Cuántas filas se están aplicando ahora (0 si no se aplica nada): la respuesta llega al terminar (IT-035, H7). */
  protected readonly aplicando = computed(() =>
    this.ocupado() && this.enviandoReal() ? (this.resultado()?.totalFilas ?? 0) : 0,
  );
  private readonly enviandoReal = signal(false);
  protected readonly puedeAplicar = computed(() => {
    const a = this.archivo();
    return !!a && this.simulado() === Importacion.huella(a);
  });
  protected fecha = mostrarFecha;

  constructor() {
    inject(DestroyRef).onDestroy(() => this.detenerAvance());
    effect(() => {
      if (this.puedeVer()) untracked(() => void this.cargarAnteriores());
    });
  }

  private static huella(a: File): string {
    return `${a.name}|${a.size}|${a.lastModified}`;
  }

  protected detalleDeError(): string[] {
    const d = this.error()?.cuerpo?.['detalle'];
    return Array.isArray(d)
      ? d
          .slice(0, 5)
          .map((x: { campo?: string; mensaje?: string }) =>
            [x.campo, x.mensaje].filter(Boolean).join(': '),
          )
      : [];
  }

  /** Descarga la plantilla del servidor (solo con los encabezados) como `plantilla-catalogo.csv`. */
  protected async descargarPlantilla(): Promise<void> {
    this.error.set(null);
    const r = await this.api.descargarPlantilla();
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    guardarArchivo(r.valor, 'plantilla-catalogo.csv', this.documento);
  }

  protected elegir(archivos: FileList | null): void {
    const elegido = archivos?.[0] ?? null;
    const rechazado = elegido !== null && !/\.csv$/i.test(elegido.name);
    this.rechazo.set(
      rechazado
        ? 'Solo se acepta un archivo .csv. En Excel: Archivo, Guardar como, «CSV UTF-8 (delimitado por comas)».'
        : null,
    );
    this.archivo.set(rechazado ? null : elegido);
    this.resultado.set(null);
    this.error.set(null);
    this.simulado.set(null);
    this.huellaServidor = null;
    this.detenerAvance();
  }

  private detenerAvance(): void {
    this.seguimiento++;
    this.errorDeAvance.set(null);
    if (this.temporizador !== null) clearTimeout(this.temporizador);
    this.temporizador = null;
  }

  /** Una importación de más de 5,000 filas responde 202: se consulta su estado hasta que termine. */
  protected vigilar(id: string, ya = false): void {
    if (this.temporizador !== null) clearTimeout(this.temporizador);
    const mio = ++this.seguimiento;
    this.temporizador = setTimeout(
      () => {
        this.temporizador = null;
        void this.consultarAvance(id, mio);
      },
      ya ? 0 : this.intervalo,
    );
  }

  private async consultarAvance(id: string, mio: number): Promise<void> {
    const r = await this.api.obtenerImportacion(id, { pagina: 1, tamano: 100 });
    if (mio !== this.seguimiento) return;
    if (!r.ok) {
      // Un corte no termina la importación: se vuelve a preguntar. Otro error espera a que la persona lo pida.
      const reintenta = r.error.clase === 'sin-red' || r.error.clase === 'servidor';
      this.errorDeAvance.set({ mensaje: r.error.mensaje, reintenta });
      if (reintenta) this.vigilar(id);
      return;
    }
    this.errorDeAvance.set(null);
    this.resultado.set(r.valor);
    if (r.valor.estado === 'procesando') this.vigilar(id);
    else this.terminar(r.valor);
  }

  private terminar(i: DatosDeImportacion): void {
    if (i.estado === 'aplicada') {
      this.notificaciones.mostrar('Importación aplicada');
      void this.cargarAnteriores();
    }
    // IT-321: una simulación que terminó en segundo plano sin errores habilita Aplicar con su huella.
    const a = this.archivo();
    if (i.estado === 'simulada' && i.filasConError === 0 && a) {
      this.simulado.set(Importacion.huella(a));
      this.huellaServidor = i.huella ?? null;
    }
  }

  private async cargarAnteriores(): Promise<void> {
    const r = await this.api.listarImportaciones({ pagina: 1, tamano: 20 });
    if (r.ok) this.anteriores.set(r.valor.datos);
  }

  protected async enviar(simular: boolean): Promise<void> {
    const a = this.archivo();
    if (!a || this.ocupado()) return;
    // La simulación previa es obligatoria: sin ella con este mismo archivo no se aplica nada.
    if (!simular && !this.puedeAplicar()) return;
    this.error.set(null);
    this.enviandoReal.set(!simular);
    this.ocupado.set(true);
    const intento = simular ? this.intentoSimular : this.intentoAplicar;
    const huellaDelArchivo = `${Importacion.huella(a)}|${simular}`;
    const r = await intento.ejecutar(huellaDelArchivo, (k) =>
      this.api.importar(a, simular, k, simular ? undefined : (this.huellaServidor ?? undefined)),
    );
    this.ocupado.set(false);
    this.enviandoReal.set(false);
    // Si mientras tanto se eligió otro archivo, esta respuesta ya no es de lo que se ve.
    if (this.archivo() !== a) return;
    if (!r.ok) {
      this.error.set(r.error);
      // Sin huella o con datos distintos a los simulados: hay que simular otra vez.
      if (/simulacion_(requerida|obsoleta)$/.test(r.error.codigo ?? '')) {
        this.simulado.set(null);
        this.huellaServidor = null;
      }
      return;
    }
    this.resultado.set(r.valor);
    if (simular) {
      this.huellaServidor = r.valor.huella ?? null;
      this.simulado.set(
        r.valor.filasConError === 0 && r.valor.estado !== 'procesando'
          ? Importacion.huella(a)
          : null,
      );
    } else {
      this.simulado.set(null);
      this.huellaServidor = null;
    }
    if (r.valor.estado === 'procesando') this.vigilar(r.valor.id);
    else if (!simular) this.terminar(r.valor);
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}

export type { ErrorDeFila };
