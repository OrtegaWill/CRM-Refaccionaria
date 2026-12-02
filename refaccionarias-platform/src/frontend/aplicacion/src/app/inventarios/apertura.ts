import { DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { IntentoLogico, SesionServicio, tienePermiso } from '@nucleo';
import { InventariosServicio } from '@nucleo/inventarios';
import type { Apertura as DatosDeApertura, ErrorDeApi } from '@nucleo/inventarios';
import { Aviso, Boton, EstadoVacio, NotificacionServicio } from '@ui';
import { guardarArchivo } from '../archivos/guardar-archivo';
import { mostrarFecha } from '../ter-cat/comun';
import { persona } from './comun-inv';
import { PERMISOS_INV } from './permisos';
import { SelectorAlmacen } from './selector-almacen';

/**
 * Las columnas de la plantilla de existencia inicial (DEC-127, punto 4; DEC-129, punto 5). La plantilla la da el servidor
 * (`GET /inv/aperturas/plantilla`); aquí solo se explican. Acepta UTF-8 y Windows-1252, con 5,000 filas por archivo como
 * máximo; lo que no cumple lo dice el servidor por fila.
 */
export const COLUMNAS_DE_APERTURA: readonly { nombre: string; descripcion: string }[] = [
  { nombre: 'codigo', descripcion: 'Código interno del producto, tal como está en el catálogo.' },
  { nombre: 'cantidad', descripcion: 'Cantidad inicial, mayor que cero.' },
  {
    nombre: 'costo_unitario',
    descripcion: 'Costo unitario de cada pieza, con cuatro decimales como máximo.',
  },
];

/**
 * Existencia inicial con plantilla (IT-030; SPEC-INV-001 §5.1, FR-INV-014; DEC-122, punto 2; DEC-127, punto 4). Siempre
 * se simula primero: el servidor valida el archivo completo y reporta por fila; «Aplicar» solo se habilita tras simular el
 * **mismo archivo y almacén** sin errores, y aplicar es todo o nada, con una entrada por línea. Una apertura solo entra a
 * un producto sin movimientos en ese almacén. Cada entrada lleva su costo y escribirlo exige `cat.costo.consultar`: sin
 * ese permiso la pantalla no se ofrece. La existencia nunca se escribe: nace de movimientos de entrada.
 */
@Component({
  selector: 'app-apertura',
  imports: [Aviso, Boton, EstadoVacio, SelectorAlmacen],
  template: `
    <section class="pagina" aria-labelledby="titulo-apertura">
      <header class="encabezado">
        <h2 id="titulo-apertura">Existencia inicial</h2>
      </header>
      @if (sinPermiso()) {
        <ui-estado-vacio
          variante="error"
          titulo="No tienes permiso para cargar la existencia inicial"
        >
          <p>Se necesita registrar movimientos y consultar costos.</p>
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        <p class="texto" data-ayuda>
          Elige el almacén y el archivo de la plantilla y simula la carga: no se cambia nada hasta
          que aplicas. Solo entra a productos sin movimientos en ese almacén.
        </p>
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            @for (d of detalleDeError(); track d) {
              <span class="ayuda" data-detalle>{{ d }}</span>
            }
          </ui-aviso>
        }
        <section class="seccion" aria-labelledby="titulo-plantilla-apertura">
          <h3 id="titulo-plantilla-apertura">Plantilla</h3>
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
            Solo se acepta un archivo <strong>.csv</strong> (UTF-8 o Windows-1252, hasta 5,000
            filas). En Excel: Archivo, Guardar como, «CSV UTF-8 (delimitado por comas)». No lo
            guardes como libro de Excel (.xlsx).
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
        </section>
        <div class="formulario">
          <app-selector-almacen
            etiqueta="Almacén de la existencia inicial"
            [error]="errorAlmacen()"
            [(valor)]="almacen"
          />
          <label for="archivo-apertura">Archivo de la plantilla (.csv)</label>
          <input
            id="archivo-apertura"
            type="file"
            data-archivo
            accept=".csv,text/csv"
            [attr.aria-describedby]="rechazo() ? 'rechazo-apertura' : null"
            [attr.aria-invalid]="rechazo() ? 'true' : null"
            (change)="elegir($any($event.target).files)"
          />
          @if (rechazo(); as r) {
            <p class="ayuda" id="rechazo-apertura" role="alert" data-rechazo>{{ r }}</p>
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
              Para aplicar, primero simula este archivo y este almacén sin errores.
            </p>
          }
        </div>
        @if (resultado(); as r) {
          <ui-aviso
            [tono]="
              r.filasConError ? 'advertencia' : r.estado === 'aplicada' ? 'correcto' : 'informacion'
            "
            [titulo]="
              r.estado === 'aplicada' ? 'Existencia inicial aplicada' : 'Resultado de la simulación'
            "
            data-resultado
          >
            <p data-resumen>
              {{ r.totalFilas }} filas, {{ r.filasCorrectas }} correctas, {{ r.filasConError }} con
              error. Movimientos creados: {{ r.movimientosCreados }}. {{ persona(r.creadoPor) }},
              {{ fecha(r.creadoEn) }}.
            </p>
          </ui-aviso>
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
      }
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Apertura {
  private readonly api = inject(InventariosServicio);
  private readonly router = inject(Router);
  private readonly sesion = inject(SesionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly documento = inject(DOCUMENT);
  private readonly intentoSimular = new IntentoLogico();
  private readonly intentoAplicar = new IntentoLogico();

  protected readonly columnas = COLUMNAS_DE_APERTURA;
  protected readonly puedeVer = computed(
    () =>
      tienePermiso(this.sesion.permisos(), PERMISOS_INV.registrar) &&
      tienePermiso(this.sesion.permisos(), PERMISOS_INV.costo),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly almacen = signal<string | null>(null);
  protected readonly errorAlmacen = signal<string | null>(null);
  protected readonly archivo = signal<File | null>(null);
  protected readonly rechazo = signal<string | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly resultado = signal<DatosDeApertura | null>(null);
  /** El archivo y el almacén que se simularon sin errores. */
  private readonly simulado = signal<string | null>(null);
  /** La huella de la simulación: aplicar la exige (DEC-129, punto 5). */
  private readonly huellaServidor = signal<string | null>(null);
  protected readonly puedeAplicar = computed(() => {
    const a = this.archivo();
    return (
      !!a &&
      !!this.almacen() &&
      this.huellaServidor() !== null &&
      this.simulado() === Apertura.huella(a, this.almacen())
    );
  });
  protected persona = persona;
  protected fecha = mostrarFecha;

  private static huella(a: File, almacen: string | null): string {
    return `${a.name}|${a.size}|${a.lastModified}|${almacen ?? ''}`;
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

  /** La plantilla es del servidor: CSV con BOM y solo los encabezados (DEC-129, punto 5). */
  protected async descargarPlantilla(): Promise<void> {
    this.error.set(null);
    const r = await this.api.descargarPlantillaDeApertura();
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    guardarArchivo(r.valor, 'plantilla-existencia-inicial.csv', this.documento);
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
    this.reiniciar();
  }

  private reiniciar(): void {
    this.resultado.set(null);
    this.error.set(null);
    this.simulado.set(null);
    this.huellaServidor.set(null);
  }

  protected async enviar(simular: boolean): Promise<void> {
    const a = this.archivo();
    const almacen = this.almacen();
    if (!a || this.ocupado()) return;
    this.errorAlmacen.set(almacen ? null : 'Elige el almacén.');
    if (!almacen) return;
    // La simulación previa es obligatoria: sin ella con este mismo archivo y almacén no se aplica nada.
    if (!simular && !this.puedeAplicar()) return;
    this.error.set(null);
    this.ocupado.set(true);
    const intento = simular ? this.intentoSimular : this.intentoAplicar;
    const huellaDelArchivo = `${Apertura.huella(a, almacen)}|${simular}`;
    const r = await intento.ejecutar(huellaDelArchivo, (k) =>
      this.api.cargarApertura(
        a,
        almacen,
        simular,
        k,
        simular ? undefined : (this.huellaServidor() ?? undefined),
      ),
    );
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      // Sin huella o con datos distintos a los simulados: hay que simular otra vez.
      if (/simulacion_(requerida|obsoleta)$/.test(r.error.codigo ?? '')) {
        this.simulado.set(null);
        this.huellaServidor.set(null);
      }
      return;
    }
    this.resultado.set(r.valor);
    if (simular) {
      this.huellaServidor.set(r.valor.huella ?? null);
      this.simulado.set(
        r.valor.filasConError === 0 && r.valor.huella ? Apertura.huella(a, almacen) : null,
      );
    } else {
      this.simulado.set(null);
      this.huellaServidor.set(null);
      this.notificaciones.mostrar('Existencia inicial aplicada');
    }
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
