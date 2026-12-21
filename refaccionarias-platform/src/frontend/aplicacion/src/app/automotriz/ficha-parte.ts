import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { AutomotrizServicio } from '@nucleo/automotriz';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import type { AlternativaDeFicha, Compatibilidad, ErrorDeApi, Ficha } from '@nucleo/automotriz';
import { Aviso, Boton, DATOS_SUPERPOSICION, Esqueleto, Insignia } from '@ui';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import {
  ETIQUETA_DE_OPCION,
  describirVehiculo,
  etiquetaDeValor,
  importe,
  hayExistencia,
  precioDeFicha,
  precioVisible,
  presentarCompatibilidad,
  textoDeExistencia,
  textoDeLista,
} from './comun-aut';
import { PaseACotizacion } from './pase-a-cotizacion';
import type { VehiculoDeConsulta } from './pase-a-cotizacion';

export interface DatosDeFicha {
  readonly conceptoId: string;
  /** El vehículo en contexto; con él la ficha dice si la parte aplica. */
  readonly configuracionId: string | null;
  /** Solo con permiso de precios y una lista elegida. */
  readonly listaPrecioId: string | null;
  /** El vehículo evaluado, en palabras: la ficha lo nombra para que se sepa contra cuál se evaluó. */
  readonly vehiculo?: string | null;
}

const TAMANO_APLICACIONES = 20;

/**
 * Ficha de una parte (SPEC-AUT-001 §5.1, FR-AUT-010, BR-AUT-006), en un panel lateral: la lista de donde viene no se
 * pierde. Muestra la compatibilidad con el vehículo en contexto, las partes de referencia, los números alternos, las
 * alternativas y sustitutos en el orden del servidor, y las aplicaciones paginadas. Sin existencia **no hay precio ni
 * promesa**: la acción es cotizar. Una pieza reemplazada avisa y ofrece la ficha de su sustituto (DEC-127).
 */
@Component({
  selector: 'app-ficha-parte',
  imports: [Aviso, Boton, Esqueleto, Insignia, PiePaginacion],
  template: `
    @if (cargando()) {
      <ui-esqueleto tipo="lineas" />
    } @else if (error(); as e) {
      <ui-aviso tono="peligro" data-error>
        {{ e.mensaje }}
        <button uiBoton type="button" (click)="cargar()">Reintentar</button>
      </ui-aviso>
    } @else if (ficha(); as f) {
      <div class="formulario" data-ficha>
        <header class="ficha-cabecera">
          <div>
            <p class="texto" data-concepto>
              <strong>{{ f.concepto.codigo }}</strong> · {{ f.concepto.nombre }}
              @if (f.concepto.marca) {
                <span class="ayuda"> · {{ f.concepto.marca }}</span>
              }
            </p>
          </div>
          <span class="insignias">
            @if (f.concepto.estado !== 'activo') {
              <ui-insignia tono="advertencia" [texto]="etiqueta(f.concepto.estado)" />
            }
          </span>
        </header>

        @if (f.sustitutoVigente; as s) {
          <ui-aviso tono="advertencia" titulo="Pieza reemplazada" data-reemplazada>
            Esta pieza fue reemplazada por
            {{ s.codigo ? s.codigo + (s.nombre ? ' · ' + s.nombre : '') : 'otra pieza' }}.
            @if (hayExistencia(f.disponibilidad?.existencia)) {
              Todavía hay disponible de esta.
            }
            <button uiBoton type="button" data-ver-sustituto (click)="irA(s.conceptoId)">
              Ver la ficha del sustituto
            </button>
          </ui-aviso>
        }

        @if (f.compatibilidad; as c) {
          <section class="seccion" aria-labelledby="ficha-compat">
            <h3 id="ficha-compat">Compatibilidad con el vehículo</h3>
            @if (datos.vehiculo; as v) {
              <p class="texto" data-vehiculo-evaluado>Vehículo evaluado: {{ v }}</p>
            }
            @if (presentar(c.estado); as p) {
              <p class="texto" data-compat>
                <ui-insignia [tono]="p.tono" [texto]="p.texto" />
                <span class="ayuda">{{ p.ayuda }}</span>
              </p>
            }
            @if (c.aplicacion; as a) {
              <p class="ayuda">{{ etiqueta(a.posicion) }} · {{ etiqueta(a.lado) }}</p>
            }
          </section>
        }

        <section class="seccion" aria-labelledby="ficha-disp">
          <h3 id="ficha-disp">Disponible y precio</h3>
          @if (f.disponibilidad; as d) {
            <p class="texto" data-disponibilidad>
              @switch (d.estado) {
                @case ('disponible') {
                  {{ texto(d.existencia) }}
                }
                @case ('agotado') {
                  Sin existencia
                }
                @default {
                  No maneja existencias
                }
              }
            </p>
          }
          @if (precio(f); as p) {
            <p class="texto" data-precio>Precio: {{ dinero(p) }}</p>
            @if (textoLista(f.lista); as l) {
              <p class="ayuda" data-lista>{{ l }}</p>
            }
          }
          @if (f.accion === 'vender') {
            <p class="texto" data-accion>
              <ui-insignia tono="correcto" texto="Se puede vender" />
            </p>
          } @else {
            <p class="texto" data-accion>
              <ui-insignia tono="neutra" texto="Cotizar" />
              <span class="ayuda">
                Sin existencia en la sucursal no se promete precio ni entrega: el precio y la
                entrega los fija la cotización.
              </span>
            </p>
          }
          @if (pase.activo()) {
            <button uiBoton type="button" data-agregar-ficha (click)="agregar(f)">
              Agregar a la cotización
            </button>
          }
        </section>

        <section class="seccion" aria-labelledby="ficha-partes">
          <h3 id="ficha-partes">Partes de referencia</h3>
          @if (f.partes.length === 0) {
            <p class="texto" data-sin-partes>
              Esta pieza no está vinculada a ninguna parte de referencia: sin aplicaciones no hay
              compatibilidad.
            </p>
          } @else {
            <table class="tabla-simple" aria-label="Partes de referencia">
              <thead>
                <tr>
                  <th scope="col">Número</th>
                  <th scope="col">Descripción</th>
                  <th scope="col">Tipo de parte</th>
                  <th scope="col">Opción</th>
                </tr>
              </thead>
              <tbody>
                @for (p of f.partes; track p.parteReferenciaId) {
                  <tr>
                    <td>
                      <code>{{ p.numero }}</code>
                    </td>
                    <td>{{ p.descripcion ?? '' }}</td>
                    <td>{{ p.tipoParte ?? '' }}</td>
                    <td>{{ opcion(p.tipoOpcion) }}</td>
                  </tr>
                }
              </tbody>
            </table>
          }
        </section>

        @if (f.numerosAlternos.length > 0) {
          <section class="seccion" aria-labelledby="ficha-alternos">
            <h3 id="ficha-alternos">Números alternos</h3>
            <ul class="lista" aria-label="Números alternos">
              @for (n of f.numerosAlternos; track n.numero) {
                <li>
                  <code>{{ n.numero }}</code>
                </li>
              }
            </ul>
          </section>
        }

        <section class="seccion" aria-labelledby="ficha-alternativas">
          <h3 id="ficha-alternativas">Alternativas y sustitutos</h3>
          @if (f.alternativas.length === 0) {
            <p class="texto" data-sin-alternativas>No hay alternativas registradas.</p>
          } @else {
            <table class="tabla-simple tabla-alternativas" aria-label="Alternativas y sustitutos">
              <thead>
                <tr>
                  <th scope="col">Pieza</th>
                  <th scope="col">Relación</th>
                  <th scope="col">Opción</th>
                  <th scope="col" class="cifra">Disponible</th>
                  @if (conPrecio) {
                    <th scope="col" class="cifra">Precio</th>
                  }
                  <th scope="col">Acciones</th>
                </tr>
              </thead>
              <tbody>
                @for (a of f.alternativas; track a.conceptoId) {
                  <tr data-alternativa (dblclick)="alDobleClicAlternativa($event, a)">
                    <td>{{ a.codigo }} · {{ a.nombre }}</td>
                    <td>{{ relacion(a.relacion) }}</td>
                    <td>{{ opcion(a.tipoOpcion) }}</td>
                    <td class="cifra">{{ texto(a.existencia) }}</td>
                    @if (conPrecio) {
                      <td class="cifra">
                        @if (precioDe(a); as p) {
                          {{ dinero(p) }}
                        }
                      </td>
                    }
                    <td>
                      <div class="acciones-alternativa">
                        <button
                          uiBoton
                          type="button"
                          variante="fantasma"
                          [attr.aria-label]="'Ver la ficha de ' + a.codigo"
                          (click)="irA(a.conceptoId)"
                        >
                          Ficha
                        </button>
                        @if (pase.activo()) {
                          <button
                            uiBoton
                            type="button"
                            variante="fantasma"
                            data-agregar-alternativa
                            [disabled]="agregando()"
                            [attr.aria-label]="'Agregar ' + a.codigo + ' a la cotización'"
                            (click)="agregarAlternativa(a)"
                          >
                            Agregar a la cotización
                          </button>
                        }
                      </div>
                    </td>
                  </tr>
                }
              </tbody>
            </table>
            @if (errorAlAgregar(); as e) {
              <ui-aviso tono="peligro" data-error-al-agregar>
                No se agregó: no se pudo evaluar la compatibilidad. {{ e.mensaje }}
              </ui-aviso>
            }
            @if (conPrecio && textoLista(f.lista); as l) {
              <p class="ayuda" data-lista-alternativas>{{ l }}</p>
            }
          }
        </section>

        <section class="seccion" aria-labelledby="ficha-aplicaciones">
          <h3 id="ficha-aplicaciones">Aplicaciones</h3>
          @if (f.aplicaciones.total === 0) {
            <p class="texto" data-sin-aplicaciones>
              No hay aplicaciones: esta pieza no se presenta como compatible con ningún vehículo.
            </p>
          } @else {
            <table class="tabla-simple" aria-label="Aplicaciones">
              <thead>
                <tr>
                  <th scope="col">Vehículo</th>
                  <th scope="col">Posición</th>
                  <th scope="col">Lado</th>
                  <th scope="col">Nota</th>
                  <th scope="col">Estado</th>
                </tr>
              </thead>
              <tbody>
                @for (a of f.aplicaciones.datos; track a.id) {
                  <tr data-aplicacion>
                    <td>{{ vehiculo(a.configuracion) }}</td>
                    <td>{{ etiqueta(a.posicion) }}</td>
                    <td>{{ etiqueta(a.lado) }}</td>
                    <td>{{ a.nota ?? '' }}</td>
                    <td>
                      @if (a.revisada) {
                        <ui-insignia tono="correcto" texto="Revisada" />
                      } @else {
                        <ui-insignia tono="advertencia" texto="Verificar: sin revisar" />
                      }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
            <app-pie-paginacion
              [pagina]="paginaAplicaciones()"
              [total]="f.aplicaciones.total"
              [tamano]="tamano"
              elementos="aplicaciones"
              (ir)="irAPagina($event)"
            />
          }
        </section>
      </div>
    }
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './ficha-parte.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FichaDeParte {
  private readonly api = inject(AutomotrizServicio);
  private readonly sesion = inject(SesionServicio);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeFicha;
  protected readonly pase = inject(PaseACotizacion);
  protected readonly agregando = signal(false);
  protected readonly errorAlAgregar = signal<ErrorDeApi | null>(null);

  protected readonly cargando = signal(true);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ficha = signal<Ficha | null>(null);
  protected readonly paginaAplicaciones = signal(1);
  protected readonly tamano = TAMANO_APLICACIONES;
  /** La columna del precio existe solo si la lista de precios llegó: sin permiso no hay lista y no hay columna. */
  protected readonly conPrecio = !!this.datos.listaPrecioId;

  private conceptoId = this.datos.conceptoId;
  private consulta = 0;

  protected readonly etiqueta = etiquetaDeValor;
  protected readonly presentar = presentarCompatibilidad;
  protected readonly texto = textoDeExistencia;
  protected readonly textoLista = textoDeLista;
  protected readonly precio = precioDeFicha;
  protected readonly precioDe = precioVisible;
  protected readonly hayExistencia = hayExistencia;
  protected readonly vehiculo = describirVehiculo;
  protected readonly dinero = (n: number) => importe(n);
  protected readonly opcion = (o: string) =>
    (ETIQUETA_DE_OPCION as Record<string, string>)[o] ?? etiquetaDeValor(o);
  protected relacion(r: string): string {
    return r === 'equivalente' ? 'Equivalente' : r === 'sustituye' ? 'Sustituye' : 'Misma parte';
  }

  constructor() {
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.ficha(this.conceptoId, {
      configuracionId: this.datos.configuracionId,
      listaPrecioId: this.datos.listaPrecioId,
      aplicacionesPagina: this.paginaAplicaciones(),
      aplicacionesTamano: TAMANO_APLICACIONES,
    });
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (r.ok) this.ficha.set(r.valor);
    else this.error.set(r.error);
  }

  protected agregar(f: Ficha): void {
    const { id, codigo, nombre } = f.concepto;
    void this.pase.agregar(
      { conceptoId: id, codigo, nombre },
      this.vehiculoDeLaFicha(),
      f.compatibilidad?.estado,
    );
  }

  /**
   * La alternativa no trae su compatibilidad: con vehículo se pide su ficha antes de juntarla, para no meter sin avisar una
   * parte sin aplicación. Si no se puede saber, no se agrega.
   */
  protected async agregarAlternativa(a: AlternativaDeFicha): Promise<void> {
    if (this.agregando()) return;
    this.errorAlAgregar.set(null);
    const vehiculo = this.vehiculoDeLaFicha();
    const pidio = this.sesion.usuario();
    this.agregando.set(true);
    try {
      let compatibilidad: Compatibilidad | undefined;
      if (vehiculo) {
        const r = await this.api.ficha(a.conceptoId, {
          configuracionId: vehiculo.configuracionId,
          listaPrecioId: null,
          aplicacionesPagina: 1,
          aplicacionesTamano: TAMANO_APLICACIONES,
        });
        if (!r.ok) {
          this.errorAlAgregar.set(r.error);
          return;
        }
        compatibilidad = r.valor.compatibilidad?.estado;
      }
      await this.pase.agregar(a, vehiculo, compatibilidad, pidio);
    } finally {
      this.agregando.set(false);
    }
  }

  /** IT-748: doble clic en la fila = el botón «Agregar a la cotización» (mismo método, mismo cerrojo). */
  protected alDobleClicAlternativa(evento: Event, a: AlternativaDeFicha): void {
    const el = evento.target as HTMLElement | null;
    if (el?.closest('button, a, input, select, textarea')) return;
    if (!this.pase.activo() || this.agregando()) return;
    void this.agregarAlternativa(a);
  }

  private vehiculoDeLaFicha(): VehiculoDeConsulta | null {
    const { configuracionId, vehiculo } = this.datos;
    return configuracionId && vehiculo ? { configuracionId, descripcion: vehiculo } : null;
  }

  protected irA(conceptoId: string): void {
    this.errorAlAgregar.set(null);
    this.conceptoId = conceptoId;
    this.paginaAplicaciones.set(1);
    void this.cargar();
  }

  protected irAPagina(p: number): void {
    if (p < 1) return;
    this.paginaAplicaciones.set(p);
    void this.cargar();
  }
}
