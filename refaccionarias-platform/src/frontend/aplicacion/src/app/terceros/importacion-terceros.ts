import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  afterNextRender,
  computed,
  effect,
  inject,
  untracked,
  viewChild,
} from '@angular/core';
import { Router } from '@angular/router';
import { SesionServicio, tienePermiso } from '@nucleo';
import type { EstadoDeImportacion, ImportacionDeTerceros } from '@nucleo/terceros';
import { Aviso, Boton } from '@ui';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { mostrarFecha } from '../ter-cat/comun';
import { PERMISOS_TER } from '../ter-cat/permisos';
import { COLUMNAS_DE_TERCEROS } from './columnas-importacion';
import { CARGAS_POR_PAGINA, ImportacionDeTercerosEstado } from './importacion-terceros.estado';

export { INTERVALO_AVANCE_TER_MS, OBSERVACIONES_POR_PAGINA } from './importacion-terceros.estado';

/** Hasta este número de filas se aplica en la petición; con más, en segundo plano (SPEC-TER-001 §14.9). */
export const FILAS_INMEDIATAS_DE_TERCEROS = 5000;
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

/**
 * Importación de clientes y proveedores (IT-203, IT-228; SPEC-TER-001 §14.10), en `/clientes/importacion`: descargar la plantilla, elegir el archivo,
 * simular, revisar totales, errores y advertencias, aplicar (solo tras simular el mismo archivo sin errores, con la
 * `huella` del servidor), ver el avance y consultar las cargas. Un envío sin respuesta queda congelado y solo se
 * repite igual, con la misma clave (L27). El estado vive en `ImportacionDeTercerosEstado`: cambiar de sección no lo pierde.
 */
@Component({
  selector: 'app-importacion-de-terceros',
  imports: [Aviso, Boton, PiePaginacion],
  template: `
    <section class="pagina" aria-labelledby="titulo-importacion-ter">
      <header class="encabezado">
        <h2 #titulo id="titulo-importacion-ter" tabindex="-1">Importar clientes y proveedores</h2>
        @if (puedeConsultar()) {
          <button uiBoton type="button" data-volver (click)="volver()">Volver a la lista</button>
        }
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
        @if (archivo(); as a) {
          <p class="ayuda" data-elegido>Archivo elegido: {{ a.name }}</p>
        }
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
          Reintenta el mismo envío para saber qué pasó: no se duplica. Puedes ir a otra sección y
          volver; si recargas o cierras la sesión, revísalo en las cargas anteriores.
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
          Se están aplicando {{ a.filas }} filas. No recargues ni cierres la sesión.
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
  private readonly datos = inject(ImportacionDeTercerosEstado);
  private readonly sesion = inject(SesionServicio);
  private readonly router = inject(Router);
  private readonly titulo = viewChild<ElementRef<HTMLElement>>('titulo');

  protected readonly filasInmediatas = FILAS_INMEDIATAS_DE_TERCEROS;
  protected readonly cargasPorPagina = CARGAS_POR_PAGINA;
  protected readonly columnas = COLUMNAS_DE_TERCEROS;
  protected readonly fecha = mostrarFecha;
  protected readonly puedeConsultar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_TER.consultar),
  );

  protected readonly porConfirmar = this.datos.porConfirmar;
  protected readonly puedeEnviar = this.datos.puedeEnviar;
  protected readonly puedeCondiciones = this.datos.puedeCondiciones;
  protected readonly archivo = this.datos.archivo;
  protected readonly rechazo = this.datos.rechazo;
  protected readonly ocupado = this.datos.ocupado;
  protected readonly error = this.datos.error;
  protected readonly resultado = this.datos.resultado;
  protected readonly aplicando = this.datos.aplicando;
  protected readonly paginaDeObservaciones = this.datos.paginaDeObservaciones;
  protected readonly leyendo = this.datos.leyendo;
  protected readonly cargas = this.datos.cargas;
  protected readonly errorDeCargas = this.datos.errorDeCargas;
  protected readonly paginaDeCargas = this.datos.paginaDeCargas;
  protected readonly totalDeCargas = this.datos.totalDeCargas;
  protected readonly puedeAplicar = this.datos.puedeAplicar;
  protected readonly listas = this.datos.listas;
  protected readonly hayMasObservaciones = this.datos.hayMasObservaciones;

  constructor() {
    this.datos.entrar();
    inject(DestroyRef).onDestroy(() => this.datos.salir());
    effect(() => {
      if (this.datos.puedeVer()) untracked(() => void this.datos.cargarAnteriores());
    });
    afterNextRender(() => this.titulo()?.nativeElement.focus());
  }

  /** Vuelve a la lista de terceros y le pide devolver el foco a la entrada. */
  protected volver(): void {
    void this.router.navigate(['/clientes/terceros'], { state: { foco: 'importar' } });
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

  protected descargarPlantilla(): Promise<void> {
    return this.datos.descargarPlantilla();
  }

  protected elegir(archivos: FileList | null): void {
    return this.datos.elegir(archivos);
  }

  protected enviar(simular: boolean): Promise<void> {
    return this.datos.enviar(simular);
  }

  protected reintentar(): Promise<void> {
    return this.datos.reintentar();
  }

  protected verObservaciones(pagina: number): void {
    return this.datos.verObservaciones(pagina);
  }

  protected verCarga(id: string): void {
    return this.datos.verCarga(id);
  }

  protected cargarAnteriores(): Promise<void> {
    return this.datos.cargarAnteriores();
  }

  protected irACargas(pagina: number): void {
    return this.datos.irACargas(pagina);
  }
}
