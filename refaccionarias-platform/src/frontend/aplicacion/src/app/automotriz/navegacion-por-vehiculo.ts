import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { SesionServicio, tienePermiso } from '@nucleo';
import { AutomotrizServicio } from '@nucleo/automotriz';
import type {
  ErrorDeApi,
  MotorOfrecido,
  RespuestaDeBusqueda,
  Resultado,
  TipoDeParte,
} from '@nucleo/automotriz';
import { Aviso, Boton, EstadoVacio, Insignia, SuperposicionServicio } from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { capturaDeLaSesion } from '../inventarios/captura-sesion';
import { describirVehiculo } from './comun-aut';
import { DatosDeFicha, FichaDeParte } from './ficha-parte';
import { BarraDePase, PaseACotizacion } from './pase-a-cotizacion';
import { PasosDeVehiculo, VehiculoElegido } from './pasos-de-vehiculo';
import { PERMISOS_AUT } from './permisos';
import { ResultadosDePartes, tamanoDePartes } from './resultados-de-partes';

/**
 * Navegación por vehículo (SPEC-AUT-001 §5.1, FR-AUT-009; UC-AUT-01): marca, modelo, año y motor; después, el tipo de
 * parte y las partes. Con migas para regresar un nivel. El motor es obligatorio antes de listar partes que dependen de
 * él (BR-AUT-002, criterio 2): si el tipo depende del motor y el vehículo no lo trae, **no se pide la lista** y se dice;
 * si lo pide el servidor (422 `aut.configuracion.motor_requerido`) se ofrecen sus motores. Nunca se rellena con otro.
 * Solo salen partes con aplicación al vehículo, en el orden del servidor (criterio 4).
 */
@Component({
  selector: 'app-navegacion-por-vehiculo',
  imports: [
    Aviso,
    BarraDePase,
    Boton,
    EstadoVacio,
    Insignia,
    PasosDeVehiculo,
    PiePaginacion,
    ResultadosDePartes,
    Selector,
  ],
  template: `
    <section class="pagina" aria-labelledby="titulo-navegacion-aut">
      <header class="encabezado">
        <h2 id="titulo-navegacion-aut">Partes por vehículo</h2>
      </header>
      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para consultar partes">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        <app-barra-de-pase />
        <nav class="migas" aria-label="Dónde estás">
          <ol>
            <li>
              @if (vehiculo()) {
                <button
                  uiBoton
                  type="button"
                  variante="fantasma"
                  data-miga-vehiculo
                  (click)="cambiarVehiculo()"
                >
                  Vehículo
                </button>
              } @else {
                <span aria-current="step">Vehículo</span>
              }
            </li>
            @if (vehiculo()) {
              <li>
                @if (hayTipo() || camino().length > 0) {
                  <button
                    uiBoton
                    type="button"
                    variante="fantasma"
                    data-miga-tipos
                    (click)="raiz()"
                  >
                    Tipo de parte
                  </button>
                } @else {
                  <span aria-current="step">Tipo de parte</span>
                }
              </li>
            }
            @for (n of camino(); track n.id; let ultimo = $last) {
              <li>
                @if (!ultimo || hayTipo()) {
                  <button
                    uiBoton
                    type="button"
                    variante="fantasma"
                    data-miga-nivel
                    (click)="subirA(n.id)"
                  >
                    {{ n.nombre }}
                  </button>
                } @else {
                  <span aria-current="step">{{ n.nombre }}</span>
                }
              </li>
            }
            @if (hayTipo()) {
              <li><span aria-current="step">Partes</span></li>
            }
          </ol>
        </nav>

        @if (!vehiculo()) {
          <app-pasos-de-vehiculo (elegida)="elegirVehiculo($event)" />
        } @else {
          <p class="texto" data-vehiculo>
            <ui-insignia tono="informacion" [texto]="'Vehículo: ' + describir(vehiculo()!)" />
          </p>
          @if (!hayTipo()) {
            @if (errorTipos(); as e) {
              <ui-aviso tono="peligro" data-error>
                {{ e.mensaje }}
                <button uiBoton type="button" (click)="cargarTipos()">Reintentar</button>
              </ui-aviso>
            }
            <ul class="lista" aria-label="Tipos de parte" data-tipos>
              @for (t of tipos(); track t.id) {
                <li>
                  <span>
                    {{ t.nombre }}
                    @if (t.dependeDeMotor) {
                      <ui-insignia tono="neutra" texto="Depende del motor" />
                    }
                  </span>
                  <button
                    uiBoton
                    type="button"
                    data-tipo
                    [attr.aria-label]="'Elegir ' + t.nombre"
                    (click)="elegirTipo(t)"
                  >
                    {{ t.nivel === 'tipo' ? 'Ver partes' : 'Abrir' }}
                  </button>
                </li>
              } @empty {
                @if (!cargandoTipos() && !errorTipos()) {
                  <li data-sin-tipos>No hay tipos de parte con aplicación a este vehículo.</li>
                }
              }
            </ul>
            <button uiBoton type="button" data-todas (click)="verTodas()">
              Ver las partes que no dependen del motor
            </button>
          } @else {
            @if (motorFaltante()) {
              <ui-aviso tono="advertencia" titulo="Falta el motor" data-motor-requerido>
                «{{ tipoElegido()?.nombre }}» depende del motor y este vehículo no lo tiene
                registrado. No se rellena con otro motor: cambia de vehículo y elige el motor.
                <button uiBoton type="button" data-cambiar-vehiculo (click)="cambiarVehiculo()">
                  Cambiar vehículo
                </button>
              </ui-aviso>
            } @else if (motoresOfrecidos().length > 0) {
              <ui-aviso tono="advertencia" titulo="Falta el motor" data-motor-requerido>
                Elige el motor para ver las partes.
                <ui-selector
                  etiqueta="Motor del vehículo"
                  marcador="Elige el motor"
                  [opciones]="opcionesDeMotor()"
                  (valorChange)="elegirMotor($event)"
                />
              </ui-aviso>
            } @else {
              @if (error(); as e) {
                <ui-aviso tono="peligro" data-error>
                  {{ e.mensaje }}
                  <button uiBoton type="button" (click)="cargarPartes()">Reintentar</button>
                </ui-aviso>
              } @else {
                @if (avisoDeMotor()) {
                  <ui-aviso tono="informacion" data-aviso-motor>
                    Hay tipos de parte que dependen del motor y no se muestran: el vehículo no trae
                    motor.
                  </ui-aviso>
                }
                <app-resultados-de-partes
                  etiqueta="Partes del vehículo"
                  [filas]="respuesta()?.datos ?? []"
                  [cargando]="cargando()"
                  [conVehiculo]="true"
                  [conPase]="pase.activo()"
                  (agregar)="agregarACotizacion($event)"
                  tituloVacio="Ninguna parte aplica a este vehículo"
                  descripcionVacio="Prueba otro tipo de parte o busca por número."
                  (abrir)="abrirFicha($event.conceptoId)"
                  (abrirConcepto)="abrirFicha($event)"
                  (actualizar)="cargarPartes()"
                />
                <app-pie-paginacion
                  [pagina]="pagina()"
                  [total]="respuesta()?.total ?? 0"
                  [tamano]="tamano()"
                  [cargando]="cargando()"
                  elementos="partes"
                  (ir)="irA($event)"
                />
              }
            }
          }
        }
      }
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  styles: `
    .migas ol {
      display: flex;
      flex-wrap: wrap;
      gap: var(--space-2);
      align-items: center;
      margin: 0;
      padding: 0;
      list-style: none;
    }
    .migas li + li::before {
      content: '›';
      margin-right: var(--space-2);
      color: var(--text-2);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class NavegacionPorVehiculo {
  private readonly api = inject(AutomotrizServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  protected readonly pase = inject(PaseACotizacion);
  /** El vehículo de la consulta que trajo las partes que se ven. */
  private vehiculoDeResultados: VehiculoElegido | null = null;

  protected readonly tamano = tamanoDePartes(() => {
    this.pagina.set(1);
    void this.cargarPartes();
  });
  protected readonly describir = describirVehiculo;
  protected readonly sinPermiso = computed(
    () =>
      this.sesion.permisosListos() && !tienePermiso(this.sesion.permisos(), PERMISOS_AUT.consultar),
  );

  protected readonly vehiculo = signal<VehiculoElegido | null>(null);
  protected readonly tipos = signal<readonly TipoDeParte[]>([]);
  protected readonly camino = signal<readonly TipoDeParte[]>([]);
  protected readonly cargandoTipos = signal(false);
  protected readonly errorTipos = signal<ErrorDeApi | null>(null);
  /** El tipo cuyas partes se ven; `null` y `hayTipo`: «todas las que no dependen del motor». */
  protected readonly tipoElegido = signal<TipoDeParte | null>(null);
  protected readonly hayTipo = signal(false);
  protected readonly respuesta = signal<RespuestaDeBusqueda | null>(null);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly pagina = signal(1);
  protected readonly motoresOfrecidos = signal<readonly MotorOfrecido[]>([]);

  /** BR-AUT-002: el tipo depende del motor y el vehículo no lo trae. No se pide la lista. */
  protected readonly motorFaltante = computed(
    () => !!this.tipoElegido()?.dependeDeMotor && !this.vehiculo()?.motor,
  );
  protected readonly avisoDeMotor = computed(
    () => this.respuesta()?.avisos?.some((a) => a.codigo === 'aut.motor_requerido') ?? false,
  );
  protected readonly opcionesDeMotor = computed<OpcionSelector[]>(() =>
    this.motoresOfrecidos().map((m) => ({
      valor: m.configuracionId,
      etiqueta: m.motor ?? 'Sin motor registrado',
    })),
  );

  private numeroTipos = 0;
  private numeroPartes = 0;

  constructor() {
    // Lo que se navegó no pasa a la siguiente persona de la sesión.
    capturaDeLaSesion(
      () => false,
      () => this.cambiarVehiculo(),
    );
  }

  protected elegirVehiculo(v: VehiculoElegido): void {
    this.vehiculo.set(v);
    this.reiniciarPartes();
    this.camino.set([]);
    void this.cargarTipos();
  }

  protected cambiarVehiculo(): void {
    this.numeroTipos++;
    this.numeroPartes++;
    this.vehiculo.set(null);
    this.tipos.set([]);
    this.camino.set([]);
    this.reiniciarPartes();
  }

  private reiniciarPartes(): void {
    this.numeroPartes++;
    this.hayTipo.set(false);
    this.tipoElegido.set(null);
    this.respuesta.set(null);
    this.error.set(null);
    this.motoresOfrecidos.set([]);
    this.pagina.set(1);
    this.cargando.set(false);
  }

  /** La miga «Tipo de parte»: vuelve al primer nivel. */
  protected raiz(): void {
    this.camino.set([]);
    this.reiniciarPartes();
    void this.cargarTipos();
  }

  /** Una miga de nivel: vuelve a los hijos de ese nivel. */
  protected subirA(id: string): void {
    const i = this.camino().findIndex((n) => n.id === id);
    this.camino.set(this.camino().slice(0, i + 1));
    this.reiniciarPartes();
    void this.cargarTipos();
  }

  protected async cargarTipos(): Promise<void> {
    const v = this.vehiculo();
    if (!v) return;
    const mia = ++this.numeroTipos;
    this.cargandoTipos.set(true);
    this.errorTipos.set(null);
    const padre = this.camino().at(-1)?.id ?? null;
    const r = await this.api.listarTiposDeParte({
      pagina: 1,
      tamano: 200,
      configuracionId: v.configuracionId,
      padreId: padre,
    });
    if (mia !== this.numeroTipos) return;
    this.cargandoTipos.set(false);
    if (r.ok) this.tipos.set(r.valor.datos);
    else {
      this.tipos.set([]);
      this.errorTipos.set(r.error);
    }
  }

  protected elegirTipo(t: TipoDeParte): void {
    if (t.nivel !== 'tipo') {
      this.camino.set([...this.camino(), t]);
      void this.cargarTipos();
      return;
    }
    this.tipoElegido.set(t);
    this.hayTipo.set(true);
    this.pagina.set(1);
    void this.cargarPartes();
  }

  protected verTodas(): void {
    this.tipoElegido.set(null);
    this.hayTipo.set(true);
    this.pagina.set(1);
    void this.cargarPartes();
  }

  protected async cargarPartes(): Promise<void> {
    const v = this.vehiculo();
    if (!v) return;
    const mia = ++this.numeroPartes;
    this.error.set(null);
    this.motoresOfrecidos.set([]);
    // BR-AUT-002: sin motor no se pide una lista que depende de él.
    if (this.motorFaltante()) {
      this.respuesta.set(null);
      this.cargando.set(false);
      return;
    }
    this.cargando.set(true);
    const r = await this.api.partesDeConfiguracion(v.configuracionId, {
      pagina: this.pagina(),
      tamano: this.tamano(),
      tipoParteId: this.tipoElegido()?.id,
    });
    if (mia !== this.numeroPartes) return;
    this.cargando.set(false);
    if (r.ok) {
      this.vehiculoDeResultados = v;
      this.respuesta.set(r.valor);
      return;
    }
    this.respuesta.set(null);
    const motores = r.error.cuerpo?.['motores'];
    if (r.error.codigo === 'aut.configuracion.motor_requerido' && Array.isArray(motores))
      this.motoresOfrecidos.set(motores as MotorOfrecido[]);
    else this.error.set(r.error);
  }

  protected elegirMotor(configuracionId: string | null): void {
    const m = this.motoresOfrecidos().find((x) => x.configuracionId === configuracionId);
    const v = this.vehiculo();
    if (!m || !v) return;
    this.vehiculo.set({ ...v, configuracionId: m.configuracionId, motor: m.motor });
    void this.cargarPartes();
  }

  protected irA(p: number): void {
    if (p < 1 || p === this.pagina()) return;
    this.pagina.set(p);
    void this.cargarPartes();
  }

  protected agregarACotizacion(r: Resultado): void {
    const v = this.vehiculoDeResultados;
    if (!v) return;
    void this.pase.agregar(
      r,
      { configuracionId: v.configuracionId, descripcion: describirVehiculo(v) },
      r.compatibilidad,
    );
  }

  protected abrirFicha(conceptoId: string): void {
    const v = this.vehiculoDeResultados;
    this.superposicion.abrirPanel<void, DatosDeFicha>(FichaDeParte, {
      titulo: 'Ficha de la parte',
      datos: {
        conceptoId,
        configuracionId: v?.configuracionId ?? null,
        listaPrecioId: null,
        vehiculo: v ? describirVehiculo(v) : null,
      },
      ancho: 'amplio',
    });
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
