import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  InjectionToken,
  afterNextRender,
  computed,
  effect,
  inject,
  output,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { DOCUMENT } from '@angular/common';
import { SesionServicio, claveNueva, tienePermiso } from '@nucleo';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import type {
  ErrorDeApi,
  EstadoDeImportacion,
  ImportacionDeTerceros,
  ResultadoApi,
} from '@nucleo/terceros';
import { TercerosServicio } from '@nucleo/terceros';
import { Aviso, Boton, NotificacionServicio } from '@ui';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { guardarArchivo } from '../archivos/guardar-archivo';
import { mostrarFecha } from '../ter-cat/comun';
import { PERMISOS_TER } from '../ter-cat/permisos';
import { COLUMNAS_DE_TERCEROS } from './columnas-importacion';
import { PERMISO_IMPORTAR_TERCEROS } from './permisos-importacion';

/** Hasta este número de filas se aplica en la petición; con más, en segundo plano (SPEC-TER-001 §14.9). */
export const FILAS_INMEDIATAS_DE_TERCEROS = 5000;
/** Cuántos errores y advertencias trae cada página (el `POST` trae hasta 100). */
export const OBSERVACIONES_POR_PAGINA = 100;
const CARGAS_POR_PAGINA = 20;

/** Cada cuánto se consulta el avance de una carga. */
export const INTERVALO_AVANCE_TER_MS = new InjectionToken<number>('INTERVALO_AVANCE_TER_MS', {
  factory: () => 2000,
});

const ETIQUETA_ESTADO: Readonly<Record<EstadoDeImportacion, string>> = {
  simulada: 'Simulada',
  procesando: 'Procesando',
  aplicada: 'Aplicada',
  fallida: 'Fallida',
};

const TITULO_RESULTADO: Readonly<Record<EstadoDeImportacion, string>> = {
  simulada: 'Resultado de la simulación',
  procesando: 'Carga en proceso',
  aplicada: 'Importación aplicada',
  fallida: 'La carga falló: no se aplicó nada',
};

type Resultado = ResultadoApi<ImportacionDeTerceros>;

/**
 * Importación de clientes y proveedores (IT-203; SPEC-TER-001 §14.10): descargar la plantilla, elegir el archivo,
 * simular, revisar totales, errores y advertencias, aplicar (solo tras simular el mismo archivo sin errores, con la
 * `huella` del servidor), ver el avance y consultar las cargas. Un envío sin respuesta queda congelado y solo se
 * repite igual, con la misma clave (L27).
 */
@Component({
  selector: 'app-importacion-de-terceros',
  imports: [Aviso, Boton, PiePaginacion],
  template: `
    <section class="pagina" aria-labelledby="titulo-importacion-ter">
      <header class="encabezado">
        <h2 #titulo id="titulo-importacion-ter" tabindex="-1">Importar clientes y proveedores</h2>
        <button
          uiBoton
          type="button"
          data-volver
          [disabled]="ocupado() || porConfirmar()"
          (click)="volver.emit()"
        >
          Volver a la lista
        </button>
      </header>
      <p class="texto" data-ayuda>
        Elige el archivo de la plantilla y simula la carga: no se cambia nada hasta que aplicas.
        Aplicar es todo o nada. Una celda vacía no borra datos. Con más de
        {{ filasInmediatas }} filas la importación se procesa en segundo plano.
      </p>
      @if (!puedeEnviar()) {
        <ui-aviso tono="advertencia" data-sin-permisos>
          Para simular o aplicar necesitas además los permisos de crear y de editar terceros.
        </ui-aviso>
      } @else if (!puedeCondiciones()) {
        <ui-aviso tono="informacion" data-sin-condiciones>
          No tienes permiso de condiciones comerciales: el archivo no puede traer valores de
          «lista_precio» a «moneda».
        </ui-aviso>
      }
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          @for (d of detalleDeError(); track $index) {
            <span class="ayuda" data-detalle>{{ d }}</span>
          }
        </ui-aviso>
      }

      <section class="seccion" aria-labelledby="titulo-plantilla-ter">
        <h3 id="titulo-plantilla-ter">Plantilla</h3>
        <button uiBoton type="button" data-plantilla (click)="descargarPlantilla()">
          Descargar plantilla
        </button>
        <p class="texto" data-como-guardar>
          Solo se aceptan archivos <strong>.csv</strong>. En Excel: Archivo, Guardar como, «CSV
          UTF-8 (delimitado por comas)». Máximo 50,000 filas y 5 MB.
        </p>
        <details>
          <summary>Columnas de la plantilla</summary>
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
        </details>
      </section>

      <div class="formulario">
        <label for="archivo-importacion-ter">Archivo de la plantilla (.csv)</label>
        <input
          id="archivo-importacion-ter"
          type="file"
          data-archivo
          accept=".csv,text/csv"
          [disabled]="ocupado() || porConfirmar()"
          [attr.aria-describedby]="rechazo() ? 'rechazo-archivo-ter' : null"
          [attr.aria-invalid]="rechazo() ? 'true' : null"
          (change)="elegir($any($event.target).files)"
        />
        @if (rechazo(); as r) {
          <p class="ayuda" id="rechazo-archivo-ter" role="alert" data-rechazo>{{ r }}</p>
        }
        <div class="acciones">
          <button
            uiBoton
            type="button"
            data-simular
            [disabled]="!archivo() || !puedeEnviar() || ocupado() || porConfirmar()"
            (click)="enviar(true)"
          >
            Simular
          </button>
          <button
            uiBoton
            type="button"
            variante="primario"
            data-aplicar
            [disabled]="!puedeAplicar() || ocupado() || porConfirmar()"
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

      @if (porConfirmar()) {
        <ui-aviso tono="advertencia" titulo="No sabemos si el envío llegó" data-por-confirmar>
          No cambies de archivo ni salgas: reintenta el mismo envío para saber qué pasó. No se
          duplica.
          <button
            uiBoton
            type="button"
            data-reintentar
            [disabled]="ocupado()"
            (click)="reintentar()"
          >
            Reintentar el mismo envío
          </button>
        </ui-aviso>
      }
      @if (aplicando(); as a) {
        <ui-aviso tono="informacion" titulo="Aplicando la importación" data-aplicando>
          Se están aplicando {{ a.filas }} filas. No cierres esta pantalla.
          @if (a.avance !== null) {
            <span data-avance>Avance: {{ a.avance }} %.</span>
          }
        </ui-aviso>
      }

      @if (resultado(); as r) {
        @if (r.estado === 'procesando') {
          <ui-aviso tono="informacion" titulo="Procesando en segundo plano" data-procesando>
            Avance: {{ r.avance }} %. Se actualiza sola; también puedes consultarla después en la
            lista de cargas.
          </ui-aviso>
        }
        <ui-aviso [tono]="tono(r)" [titulo]="tituloDe(r)" data-resultado>
          <p data-resumen>
            {{ r.nombreArchivo }}: {{ r.totalFilas }} filas, {{ r.filasCorrectas }} correctas,
            {{ r.filasConError }} con error, {{ r.filasConAdvertencia }} con advertencia. Terceros
            creados: {{ r.tercerosCreados }}, actualizados: {{ r.tercerosActualizados }}; filas sin
            cambio: {{ r.filasSinCambio }}.
          </p>
        </ui-aviso>
        @for (l of listas(); track l.clave) {
          <table class="tabla-simple" [attr.aria-label]="l.titulo" [attr.data-lista]="l.clave">
            <caption>
              {{
                l.titulo
              }}
            </caption>
            <thead>
              <tr>
                <th scope="col">Fila</th>
                <th scope="col">Columna</th>
                <th scope="col">Detalle</th>
              </tr>
            </thead>
            <tbody>
              @for (o of l.filas; track $index) {
                <tr>
                  <td>{{ o.fila }}</td>
                  <td>{{ o.columna ?? '' }}</td>
                  <td>{{ o.mensaje }}</td>
                </tr>
              }
            </tbody>
          </table>
        }
        @if (paginaDeObservaciones() > 1 || hayMasObservaciones()) {
          <nav class="acciones" aria-label="Páginas de errores y advertencias">
            <button
              uiBoton
              type="button"
              data-observaciones-anterior
              [disabled]="paginaDeObservaciones() === 1 || leyendo()"
              (click)="verObservaciones(paginaDeObservaciones() - 1)"
            >
              Anteriores
            </button>
            <span class="ayuda" data-pagina-observaciones
              >Página {{ paginaDeObservaciones() }}</span
            >
            <button
              uiBoton
              type="button"
              data-observaciones-siguiente
              [disabled]="!hayMasObservaciones() || leyendo()"
              (click)="verObservaciones(paginaDeObservaciones() + 1)"
            >
              Siguientes
            </button>
          </nav>
        }
      }

      <section class="seccion" aria-labelledby="titulo-cargas-ter">
        <h3 id="titulo-cargas-ter">Cargas anteriores</h3>
        @if (errorDeCargas(); as e) {
          <ui-aviso tono="peligro" data-error-cargas>
            {{ e.mensaje }}
            <button uiBoton type="button" (click)="cargarAnteriores()">Reintentar</button>
          </ui-aviso>
        } @else if (cargas() === null) {
          <p class="texto" role="status" data-cargando>Cargando…</p>
        } @else if (cargas()?.length === 0) {
          <p class="texto" data-vacio>Todavía no hay cargas.</p>
        } @else {
          <ul class="lista" aria-label="Cargas anteriores">
            @for (c of cargas(); track c.id) {
              <li data-carga>
                <span>
                  {{ c.nombreArchivo }} · {{ estado(c.estado) }} · {{ fecha(c.creadoEn) }} ·
                  {{ c.creadoPor.nombre }} · {{ c.totalFilas }} filas
                </span>
                <button
                  uiBoton
                  type="button"
                  variante="fantasma"
                  [attr.aria-label]="'Ver la carga de ' + c.nombreArchivo"
                  [disabled]="ocupado() || porConfirmar()"
                  (click)="verCarga(c.id)"
                >
                  Ver
                </button>
              </li>
            }
          </ul>
          <app-pie-paginacion
            [pagina]="paginaDeCargas()"
            [total]="totalDeCargas()"
            [tamano]="cargasPorPagina"
            elementos="cargas"
            (ir)="irACargas($event)"
          />
        }
      </section>
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ImportacionDeTercerosPantalla {
  readonly volver = output();

  private readonly api = inject(TercerosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly documento = inject(DOCUMENT);
  private readonly intervalo = inject(INTERVALO_AVANCE_TER_MS);
  private readonly envio = new EnvioCongelado<{ simular: boolean; id?: string }, Resultado>();
  private readonly titulo = viewChild<ElementRef<HTMLElement>>('titulo');

  protected readonly filasInmediatas = FILAS_INMEDIATAS_DE_TERCEROS;
  protected readonly cargasPorPagina = CARGAS_POR_PAGINA;
  protected readonly columnas = COLUMNAS_DE_TERCEROS;
  protected readonly fecha = mostrarFecha;
  protected readonly porConfirmar = this.envio.porConfirmar;

  private readonly puedeVer = computed(() => this.tiene(PERMISO_IMPORTAR_TERCEROS));
  protected readonly puedeEnviar = computed(
    () => this.puedeVer() && this.tiene(PERMISOS_TER.crear) && this.tiene(PERMISOS_TER.editar),
  );
  protected readonly puedeCondiciones = computed(() => this.tiene(PERMISOS_TER.condiciones));

  protected readonly archivo = signal<File | null>(null);
  protected readonly rechazo = signal<string | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly resultado = signal<ImportacionDeTerceros | null>(null);
  protected readonly aplicando = signal<{ filas: number; avance: number | null } | null>(null);
  protected readonly paginaDeObservaciones = signal(1);
  protected readonly leyendo = signal(false);
  protected readonly cargas = signal<readonly ImportacionDeTerceros[] | null>(null);
  protected readonly errorDeCargas = signal<ErrorDeApi | null>(null);
  protected readonly paginaDeCargas = signal(1);
  protected readonly totalDeCargas = signal(0);

  /** La huella que dio el servidor al simular el archivo elegido sin errores; sin ella no se aplica. */
  private readonly huella = signal<string | null>(null);
  protected readonly puedeAplicar = computed(
    () => this.puedeEnviar() && this.archivo() !== null && this.huella() !== null,
  );

  protected readonly listas = computed(() => {
    const r = this.resultado();
    return [
      { clave: 'errores', titulo: 'Errores por fila', filas: r?.errores ?? [] },
      { clave: 'advertencias', titulo: 'Advertencias por fila', filas: r?.advertencias ?? [] },
    ].filter((l) => l.filas.length > 0);
  });
  protected readonly hayMasObservaciones = computed(() => {
    const r = this.resultado();
    if (!r) return false;
    const errores = r.errores?.length ?? 0;
    const hayErrores =
      r.totalErrores === undefined
        ? errores === OBSERVACIONES_POR_PAGINA
        : this.paginaDeObservaciones() * OBSERVACIONES_POR_PAGINA < r.totalErrores && errores > 0;
    return hayErrores || (r.advertencias?.length ?? 0) === OBSERVACIONES_POR_PAGINA;
  });

  /** Cambia al elegir otro archivo o ver otra carga: una respuesta anterior ya no se aplica. */
  private generacion = 0;
  private vigilancia: ReturnType<typeof setTimeout> | null = null;
  private sondeo: ReturnType<typeof setTimeout> | null = null;
  private destruida = false;

  constructor() {
    inject(DestroyRef).onDestroy(() => {
      this.destruida = true;
      this.detenerVigilancia();
      this.detenerSondeo();
    });
    effect(() => {
      if (this.puedeVer()) untracked(() => void this.cargarAnteriores());
    });
    afterNextRender(() => this.titulo()?.nativeElement.focus());
  }

  private tiene(permiso: string): boolean {
    return tienePermiso(this.sesion.permisos(), permiso);
  }

  protected estado(e: EstadoDeImportacion): string {
    return ETIQUETA_ESTADO[e];
  }

  protected tituloDe(r: ImportacionDeTerceros): string {
    return TITULO_RESULTADO[r.estado];
  }

  protected tono(r: ImportacionDeTerceros): 'peligro' | 'advertencia' | 'correcto' | 'informacion' {
    if (r.estado === 'fallida') return 'peligro';
    if (r.filasConError || r.filasConAdvertencia) return 'advertencia';
    return r.estado === 'aplicada' ? 'correcto' : 'informacion';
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

  protected async descargarPlantilla(): Promise<void> {
    this.error.set(null);
    const r = await this.api.descargarPlantillaDeImportacion();
    if (r.ok) guardarArchivo(r.valor, 'plantilla-terceros.csv', this.documento);
    else this.error.set(r.error);
  }

  protected elegir(archivos: FileList | null): void {
    if (this.ocupado() || this.porConfirmar()) return;
    const elegido = archivos?.[0] ?? null;
    const rechazado = elegido !== null && !/\.csv$/i.test(elegido.name);
    this.rechazo.set(
      rechazado
        ? 'Solo se acepta un archivo .csv. En Excel: Archivo, Guardar como, «CSV UTF-8 (delimitado por comas)».'
        : null,
    );
    this.archivo.set(rechazado ? null : elegido);
    this.limpiarResultado();
  }

  private limpiarResultado(): void {
    this.generacion++;
    this.detenerVigilancia();
    this.huella.set(null);
    this.resultado.set(null);
    this.error.set(null);
    this.paginaDeObservaciones.set(1);
    this.leyendo.set(false);
  }

  protected async enviar(simular: boolean): Promise<void> {
    const archivo = this.archivo();
    if (!archivo || !this.puedeEnviar() || this.ocupado() || this.porConfirmar()) return;
    // La simulación previa es obligatoria: sin su huella no se aplica nada.
    const huella = simular ? undefined : (this.huella() ?? undefined);
    if (!simular && !huella) return;
    const id = simular ? undefined : claveNueva();
    const filas = this.resultado()?.totalFilas ?? 0;
    this.error.set(null);
    this.detenerVigilancia();
    // Una lectura de otra carga o página que siga en camino ya no pisa el resultado de este envío.
    this.generacion++;
    this.leyendo.set(false);
    this.ocupado.set(true);
    if (id) {
      this.aplicando.set({ filas, avance: null });
      this.sondear(id);
    }
    const e = await this.envio.enviar({ simular, id }, (clave) =>
      this.api.importarTerceros({ archivo, simular, huella, id }, clave),
    );
    if (e) await this.resolver(e.destino, e.resultado, e.datos);
  }

  protected async reintentar(): Promise<void> {
    if (this.ocupado()) return;
    this.error.set(null);
    this.ocupado.set(true);
    const e = await this.envio.reintentar();
    if (e) await this.resolver(e.destino, e.resultado, e.datos);
    else this.ocupado.set(false);
  }

  private async resolver(
    destino: 'aplicado' | 'no-aplicado' | 'por-confirmar',
    r: Resultado,
    datos: { simular: boolean },
  ): Promise<void> {
    this.detenerSondeo();
    this.aplicando.set(null);
    this.ocupado.set(false);
    if (this.destruida) return;
    if (!r.ok) {
      this.error.set(r.error);
      if (destino !== 'no-aplicado') return;
      // Sin simulación vigente o con errores al aplicar: hay que simular otra vez.
      if (
        /^ter\.importacion\.(simulacion_requerida|simulacion_obsoleta|con_errores)$/.test(
          r.error.codigo ?? '',
        )
      )
        this.huella.set(null);
      const fallida = r.error.cuerpo?.['importacionId'];
      if (r.error.codigo === 'ter.importacion.con_errores' && typeof fallida === 'string') {
        this.resultado.set(null);
        void this.cargarAnteriores();
        await this.leerCarga(fallida, 1);
      }
      return;
    }
    this.paginaDeObservaciones.set(1);
    this.resultado.set(r.valor);
    const limpia = datos.simular && r.valor.estado === 'simulada' && r.valor.filasConError === 0;
    this.huella.set(limpia ? (r.valor.huella ?? null) : null);
    if (r.valor.estado === 'procesando') this.vigilar(r.valor.id);
    else if (!datos.simular && r.valor.estado === 'aplicada')
      this.notificaciones.mostrar('Importación aplicada');
    void this.cargarAnteriores();
  }

  /** Mientras la petición de aplicar sigue abierta, pregunta el avance con el `id` que eligió la terminal. */
  private sondear(id: string): void {
    this.detenerSondeo();
    const temporizador = setTimeout(async () => {
      const r = await this.api.obtenerImportacion(id, { pagina: 1, tamano: 1 });
      // Detenido o reemplazado mientras se consultaba. Un 404 solo dice que aún no está registrada.
      if (this.sondeo !== temporizador) return;
      if (r.ok) this.aplicando.update((a) => (a ? { ...a, avance: r.valor.avance } : a));
      this.sondear(id);
    }, this.intervalo);
    this.sondeo = temporizador;
  }

  private detenerSondeo(): void {
    if (this.sondeo !== null) clearTimeout(this.sondeo);
    this.sondeo = null;
  }

  /** Una carga en segundo plano (202): se consulta hasta que termine. */
  private vigilar(id: string): void {
    this.detenerVigilancia();
    const generacion = this.generacion;
    this.vigilancia = setTimeout(async () => {
      const pagina = this.paginaDeObservaciones();
      const r = await this.api.obtenerImportacion(id, {
        pagina,
        tamano: OBSERVACIONES_POR_PAGINA,
      });
      if (generacion !== this.generacion || this.destruida) return;
      if (!r.ok) {
        this.error.set(r.error);
        if (r.error.clase === 'sin-red' || r.error.clase === 'servidor') this.vigilar(id);
        return;
      }
      this.error.set(null);
      this.resultado.set(r.valor);
      if (r.valor.estado === 'procesando') this.vigilar(id);
      else {
        if (r.valor.estado === 'aplicada') this.notificaciones.mostrar('Importación aplicada');
        void this.cargarAnteriores();
      }
    }, this.intervalo);
  }

  private detenerVigilancia(): void {
    if (this.vigilancia !== null) clearTimeout(this.vigilancia);
    this.vigilancia = null;
  }

  private async leerCarga(id: string, pagina: number): Promise<void> {
    const generacion = this.generacion;
    this.leyendo.set(true);
    const r = await this.api.obtenerImportacion(id, { pagina, tamano: OBSERVACIONES_POR_PAGINA });
    if (generacion !== this.generacion || this.destruida) return;
    this.leyendo.set(false);
    if (!r.ok) {
      // El error de la carga que se intentaba aplicar no se tapa con el de esta lectura.
      if (!this.error()) this.error.set(r.error);
      return;
    }
    this.paginaDeObservaciones.set(pagina);
    this.resultado.set(r.valor);
    if (r.valor.estado === 'procesando') this.vigilar(id);
  }

  protected verObservaciones(pagina: number): void {
    const r = this.resultado();
    if (!r || pagina < 1) return;
    this.error.set(null);
    this.detenerVigilancia();
    this.generacion++;
    void this.leerCarga(r.id, pagina);
  }

  /** Consultar una carga de la lista deja el archivo elegido sin simulación vigente en pantalla. */
  protected verCarga(id: string): void {
    if (this.ocupado() || this.porConfirmar()) return;
    this.limpiarResultado();
    void this.leerCarga(id, 1);
  }

  protected async cargarAnteriores(): Promise<void> {
    this.errorDeCargas.set(null);
    const pagina = this.paginaDeCargas();
    const r = await this.api.listarImportaciones({ pagina, tamano: CARGAS_POR_PAGINA });
    if (pagina !== this.paginaDeCargas() || this.destruida) return;
    if (!r.ok) {
      this.errorDeCargas.set(r.error);
      return;
    }
    this.cargas.set(r.valor.datos);
    this.totalDeCargas.set(r.valor.total);
  }

  protected irACargas(pagina: number): void {
    if (pagina < 1 || pagina === this.paginaDeCargas()) return;
    this.paginaDeCargas.set(pagina);
    void this.cargarAnteriores();
  }
}
