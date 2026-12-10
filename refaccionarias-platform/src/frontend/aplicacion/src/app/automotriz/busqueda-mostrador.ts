import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { AtajosServicio, SesionServicio, tienePermiso } from '@nucleo';
import { AutomotrizServicio } from '@nucleo/automotriz';
import type { ErrorDeApi, MotorOfrecido, RespuestaDeBusqueda, Resultado } from '@nucleo/automotriz';
import { CatalogoServicio } from '@nucleo/catalogo';
import { Aviso, Boton, EstadoVacio, Insignia, SuperposicionServicio, Tecla } from '@ui';
import { Busqueda, OpcionSelector, Selector } from '@ui/pesados';
import { firstValueFrom } from 'rxjs';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { capturaDeLaSesion } from '../inventarios/captura-sesion';
import { describirVehiculo, textoDeLista } from './comun-aut';
import { DialogoDeVehiculo } from './dialogo-de-vehiculo';
import { DatosDeFicha, FichaDeParte } from './ficha-parte';
import { BarraDePase, PaseACotizacion } from './pase-a-cotizacion';
import { VehiculoElegido } from './pasos-de-vehiculo';
import { PERMISOS_AUT } from './permisos';
import { ResultadosDePartes, tamanoDePartes } from './resultados-de-partes';

/** Largo mínimo de la búsqueda amplia: 4 caracteres normalizados (DEC-123, punto 7). */
export const LARGO_BUSQUEDA_AMPLIA = 4;

interface Criterio {
  readonly q: string;
  readonly vehiculo: VehiculoElegido | null;
  readonly marcaId: string | null;
  readonly listaPrecioId: string | null;
  readonly amplia: boolean;
  readonly pagina: number;
}

/**
 * Búsqueda de mostrador (SPEC-AUT-001 §5.1, FR-AUT-008; diseno-interfaz §5 y §7): la pantalla más usada. Un solo campo
 * para número, código de barras o texto, con un vehículo en contexto opcional. Se opera entera con teclado y lector:
 * `F2` enfoca la búsqueda, `Alt V` elige el vehículo, Enter busca al instante y abre la ficha del primer resultado, y el
 * lector de código de barras termina con Enter.
 *
 * - **No pierde teclas:** el campo nunca se deshabilita ni se vuelve a crear mientras se busca.
 * - **Una respuesta vieja no pisa a la nueva** (criterio 6): cada petición lleva su número y solo la última se pinta.
 * - **No calcula ni reordena** (criterio 4): el servidor decide el orden y la compatibilidad.
 * - Con motor faltante el servidor responde 422 `aut.configuracion.motor_requerido`: se pide el motor y no se rellena
 *   con otro (criterio 2; BR-AUT-002).
 * - Sin resultados nunca es un callejón (criterio 7): quitar el vehículo o la marca, búsqueda más amplia, navegar por
 *   vehículo o cotizar.
 * - Nada de lo mostrado (precio, existencia, vehículo) pasa a la siguiente persona de la sesión.
 */
@Component({
  selector: 'app-busqueda-mostrador',
  imports: [
    Aviso,
    BarraDePase,
    Boton,
    Busqueda,
    EstadoVacio,
    Insignia,
    PiePaginacion,
    ResultadosDePartes,
    RouterLink,
    Selector,
    Tecla,
  ],
  template: `
    <section class="pagina" aria-labelledby="titulo-busqueda-aut">
      <header class="encabezado">
        <h2 id="titulo-busqueda-aut">Buscar partes</h2>
      </header>
      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para consultar partes">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        <div class="herramientas">
          <ui-busqueda
            etiqueta="Buscar parte"
            marcador="Número de parte, código de barras o texto"
            tamano="principal"
            atajo="F2"
            [retardo]="250"
            [(valor)]="texto"
            (buscar)="alEscribir($event)"
            (accion)="alPulsarEnter($event)"
          />
        </div>
        <app-barra-de-pase />
        <div class="herramientas" data-contexto>
          @if (vehiculo(); as v) {
            <ui-insignia tono="informacion" [texto]="'Vehículo: ' + describir(v)" />
            <button uiBoton type="button" data-cambiar-vehiculo (click)="elegirVehiculo()">
              Cambiar vehículo <kbd uiTecla>Alt V</kbd>
            </button>
            <button
              uiBoton
              type="button"
              variante="fantasma"
              data-quitar-vehiculo
              (click)="quitarVehiculo()"
            >
              Quitar vehículo
            </button>
          } @else {
            <button uiBoton type="button" data-elegir-vehiculo (click)="elegirVehiculo()">
              Elegir vehículo <kbd uiTecla>Alt V</kbd>
            </button>
          }
          @if (marcaFiltro(); as m) {
            <ui-insignia tono="neutra" [texto]="'Marca: ' + m.nombre" />
            <button
              uiBoton
              type="button"
              variante="fantasma"
              data-quitar-marca
              (click)="filtrarMarca(null)"
            >
              Quitar marca
            </button>
          }
          @if (puedePrecio() && listas().length > 0) {
            <ui-selector
              etiqueta="Lista de precios"
              marcador="Sin lista: no se muestra precio"
              [opciones]="listas()"
              [valor]="lista()"
              (valorChange)="cambiarLista($event)"
            />
          }
        </div>

        @if (motoresOfrecidos().length > 0) {
          <ui-aviso tono="advertencia" titulo="Falta el motor" data-motor-requerido>
            Este tipo de parte depende del motor y el vehículo elegido no lo tiene. Elige el motor
            para ver las partes; no se rellena con otro.
            <ui-selector
              etiqueta="Motor del vehículo"
              marcador="Elige el motor"
              [opciones]="opcionesDeMotor()"
              (valorChange)="elegirMotor($event)"
            />
          </ui-aviso>
        } @else if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            <button uiBoton type="button" (click)="repetir()">Reintentar</button>
          </ui-aviso>
        }

        @if (avisoDeMotor()) {
          <ui-aviso tono="informacion" data-aviso-motor>
            Hay tipos de parte que dependen del motor y no se muestran porque el vehículo no trae
            motor. Elige un vehículo con motor para verlos.
          </ui-aviso>
        }

        @if (respuesta()?.desambiguar; as d) {
          <ui-aviso tono="informacion" titulo="Ese número existe en varias marcas" data-desambiguar>
            @for (m of d.marcas; track m.id) {
              <button
                uiBoton
                type="button"
                data-marca
                [attr.data-marca-id]="m.id"
                (click)="filtrarMarca(m)"
              >
                {{ m.nombre }} ({{ m.coincidencias }})
              </button>
            }
          </ui-aviso>
        }

        @if (!hayCriterio()) {
          <ui-estado-vacio
            variante="sin-datos"
            titulo="Busca una parte"
            descripcion="Escribe un número de parte, un código de barras o el nombre de la pieza, o elige un vehículo."
            data-inicio
          >
            <button uiBoton accion type="button" (click)="elegirVehiculo()">Elegir vehículo</button>
          </ui-estado-vacio>
        } @else if (sinResultados()) {
          <ui-estado-vacio
            variante="sin-resultados"
            titulo="Sin resultados"
            descripcion="Prueba una de estas salidas. Si la pieza no está, cotízala: sin existencia no se promete precio ni entrega."
            data-sin-resultados
          >
            @if (vehiculo()) {
              <button
                uiBoton
                accion
                type="button"
                data-quitar-vehiculo-vacio
                (click)="quitarVehiculo()"
              >
                Quitar el vehículo
              </button>
            }
            @if (marcaFiltro()) {
              <button uiBoton accion type="button" (click)="filtrarMarca(null)">
                Quitar la marca
              </button>
            }
            @if (puedeAmpliar()) {
              <button uiBoton accion type="button" data-ampliar (click)="ampliar()">
                Buscar más amplio
              </button>
            }
            <a uiBoton accion routerLink="/catalogo/vehiculos" data-navegar>Navegar por vehículo</a>
          </ui-estado-vacio>
        } @else {
          <app-resultados-de-partes
            etiqueta="Resultados de la búsqueda"
            [filas]="datos()"
            [cargando]="cargando()"
            [conVehiculo]="vehiculo() !== null"
            [conPrecio]="puedePrecio()"
            [conPase]="pase.activo()"
            (agregar)="agregarACotizacion($event)"
            (abrir)="abrirFicha($event.conceptoId)"
            (abrirConcepto)="abrirFicha($event)"
            (actualizar)="repetir()"
          />
          @if (puedePrecio() && textoLista(respuesta()?.lista); as l) {
            <p class="ayuda" data-lista>{{ l }}</p>
          }
          <app-pie-paginacion
            [pagina]="pagina()"
            [total]="total()"
            [tamano]="tamano()"
            [cargando]="cargando()"
            elementos="partes"
            (ir)="irA($event)"
          />
        }
      }
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class BusquedaMostrador {
  private readonly api = inject(AutomotrizServicio);
  private readonly catalogo = inject(CatalogoServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly busqueda = viewChild(Busqueda);
  protected readonly pase = inject(PaseACotizacion);

  protected readonly tamano = tamanoDePartes(() => {
    this.pagina.set(1);
    void this.consultar(false);
  });
  protected readonly describir = (v: VehiculoElegido) => describirVehiculo(v);
  protected readonly textoLista = textoDeLista;

  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_AUT.consultar),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  /** Sin el permiso de precios no hay columna de precio ni lista que elegir. */
  protected readonly puedePrecio = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_AUT.precio),
  );

  /** Lo que hay escrito en el campo. */
  protected readonly texto = signal('');
  private readonly q = signal('');
  protected readonly vehiculo = signal<VehiculoElegido | null>(null);
  protected readonly marcaFiltro = signal<{ id: string; nombre: string } | null>(null);
  protected readonly lista = signal<string | null>(null);
  protected readonly listas = signal<OpcionSelector[]>([]);
  private readonly amplia = signal(false);
  protected readonly pagina = signal(1);

  protected readonly respuesta = signal<RespuestaDeBusqueda | null>(null);
  /** El vehículo de la consulta que trajo lo que se ve: mientras llega otra respuesta, la pantalla ya puede tener otro. */
  private vehiculoDeResultados: VehiculoElegido | null = null;
  protected readonly datos = computed<readonly Resultado[]>(() => this.respuesta()?.datos ?? []);
  protected readonly total = computed(() => this.respuesta()?.total ?? 0);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly motoresOfrecidos = signal<readonly MotorOfrecido[]>([]);

  protected readonly hayCriterio = computed(() => this.q() !== '' || this.vehiculo() !== null);
  protected readonly avisoDeMotor = computed(
    () => this.respuesta()?.avisos?.some((a) => a.codigo === 'aut.motor_requerido') ?? false,
  );
  protected readonly sinResultados = computed(
    () =>
      this.respuesta() !== null &&
      !this.cargando() &&
      this.error() === null &&
      this.motoresOfrecidos().length === 0 &&
      this.datos().length === 0,
  );
  protected readonly puedeAmpliar = computed(
    () => !this.amplia() && this.q().replace(/[^A-Za-z0-9]/g, '').length >= LARGO_BUSQUEDA_AMPLIA,
  );
  protected readonly opcionesDeMotor = computed<OpcionSelector[]>(() =>
    this.motoresOfrecidos().map((m) => ({
      valor: m.configuracionId,
      etiqueta: m.motor ?? 'Sin motor registrado',
    })),
  );

  /** Cada petición lleva su número: una respuesta vieja se descarta (criterio 6). */
  private numero = 0;

  constructor() {
    const atajos = inject(AtajosServicio);
    const destino = inject(DestroyRef);
    destino.onDestroy(
      atajos.registrar({
        tecla: 'F2',
        alcance: 'pantalla',
        descripcion: 'Buscar parte',
        accion: () => this.busqueda()?.enfocar(),
      }),
    );
    destino.onDestroy(
      atajos.registrar({
        tecla: 'Alt+V',
        alcance: 'pantalla',
        descripcion: 'Elegir vehículo',
        accion: () => void this.elegirVehiculo(),
      }),
    );
    // Precios, existencias y el vehículo no pasan a la siguiente persona de la sesión.
    capturaDeLaSesion(
      () => false,
      () => this.limpiarTodo(),
    );
    effect(() => {
      if (this.puedeVer() && this.puedePrecio()) untracked(() => void this.cargarListas());
    });
  }

  private limpiarTodo(): void {
    this.numero++;
    this.texto.set('');
    this.q.set('');
    this.vehiculo.set(null);
    this.marcaFiltro.set(null);
    this.lista.set(null);
    this.listas.set([]);
    this.amplia.set(false);
    this.pagina.set(1);
    this.respuesta.set(null);
    this.vehiculoDeResultados = null;
    this.error.set(null);
    this.motoresOfrecidos.set([]);
    this.cargando.set(false);
  }

  private async cargarListas(): Promise<void> {
    const r = await this.catalogo.listarListas({ pagina: 1, tamano: 200, activa: true });
    if (r.ok) this.listas.set(r.valor.datos.map((l) => ({ valor: l.id, etiqueta: l.nombre })));
  }

  // ---- entradas ----

  /** Lo que se escribe busca tras una pausa. El campo no se toca: no se pierde ninguna tecla. */
  protected alEscribir(texto: string): void {
    this.cambiarTexto(texto);
  }

  /**
   * Enter, o el fin de una lectura de código de barras: busca al instante y abre la ficha del primer resultado. Si ya
   * está en pantalla lo buscado, abre el primero sin volver a pedir (diseno-interfaz §5 y §7).
   */
  protected alPulsarEnter(texto: string): void {
    const t = texto.trim();
    const r = this.respuesta();
    if (t === this.q() && r && !this.cargando() && !this.error() && !r.desambiguar && r.datos[0]) {
      this.abrirFicha(r.datos[0].conceptoId);
      return;
    }
    this.cambiarTexto(texto, true);
  }

  private cambiarTexto(texto: string, abrirPrimero = false): void {
    this.q.set(texto.trim());
    this.amplia.set(false);
    this.marcaFiltro.set(null);
    this.pagina.set(1);
    void this.consultar(abrirPrimero);
  }

  protected async elegirVehiculo(): Promise<void> {
    const ref = this.superposicion.abrirDialogo<VehiculoElegido, unknown>(DialogoDeVehiculo, {
      titulo: 'Elegir vehículo',
    });
    const v = await firstValueFrom(ref.cerrado);
    if (!v) {
      this.busqueda()?.enfocar();
      return;
    }
    this.vehiculo.set(v);
    this.pagina.set(1);
    void this.consultar(false);
    this.busqueda()?.enfocar();
  }

  protected quitarVehiculo(): void {
    this.vehiculo.set(null);
    this.pagina.set(1);
    void this.consultar(false);
  }

  protected filtrarMarca(m: { id: string; nombre: string } | null): void {
    this.marcaFiltro.set(m ? { id: m.id, nombre: m.nombre } : null);
    this.pagina.set(1);
    void this.consultar(false);
  }

  protected cambiarLista(id: string | null): void {
    this.lista.set(id);
    void this.consultar(false);
  }

  protected ampliar(): void {
    this.amplia.set(true);
    this.pagina.set(1);
    void this.consultar(false);
  }

  protected irA(p: number): void {
    if (p < 1 || p === this.pagina()) return;
    this.pagina.set(p);
    void this.consultar(false);
  }

  protected repetir(): void {
    void this.consultar(false);
  }

  /** El motor ofrecido por el servidor: el vehículo en contexto pasa a esa configuración y se repite la búsqueda. */
  protected elegirMotor(configuracionId: string | null): void {
    const m = this.motoresOfrecidos().find((x) => x.configuracionId === configuracionId);
    const v = this.vehiculo();
    if (!m || !v) return;
    this.vehiculo.set({ ...v, configuracionId: m.configuracionId, motor: m.motor });
    void this.consultar(false);
  }

  protected agregarACotizacion(r: Resultado): void {
    const v = this.vehiculoDeResultados;
    void this.pase.agregar(
      r,
      v ? { configuracionId: v.configuracionId, descripcion: describirVehiculo(v) } : null,
      r.compatibilidad,
    );
  }

  /** La ficha se abre con el vehículo de los resultados de donde sale. */
  protected abrirFicha(conceptoId: string): void {
    const v = this.vehiculoDeResultados;
    const datos: DatosDeFicha = {
      conceptoId,
      configuracionId: v?.configuracionId ?? null,
      listaPrecioId: this.puedePrecio() ? this.lista() : null,
      vehiculo: v ? describirVehiculo(v) : null,
    };
    this.superposicion.abrirPanel<void, DatosDeFicha>(FichaDeParte, {
      titulo: 'Ficha de la parte',
      datos,
      ancho: 'amplio',
    });
  }

  // ---- la consulta ----

  private criterio(): Criterio {
    return {
      q: this.q(),
      vehiculo: this.vehiculo(),
      marcaId: this.marcaFiltro()?.id ?? null,
      listaPrecioId: this.puedePrecio() ? this.lista() : null,
      amplia: this.amplia(),
      pagina: this.pagina(),
    };
  }

  private async consultar(abrirPrimero: boolean): Promise<void> {
    const c = this.criterio();
    const mia = ++this.numero;
    this.error.set(null);
    this.motoresOfrecidos.set([]);
    // Sin criterio no hay nada que pedir (el servidor respondería 422 `aut.busqueda.sin_criterio`).
    if (c.q === '' && c.vehiculo === null) {
      this.respuesta.set(null);
      this.cargando.set(false);
      return;
    }
    this.cargando.set(true);
    const r = await this.api.buscar({
      pagina: c.pagina,
      tamano: this.tamano(),
      q: c.q || undefined,
      configuracionId: c.vehiculo?.configuracionId,
      marcaId: c.marcaId,
      listaPrecioId: c.listaPrecioId,
      amplia: c.amplia,
    });
    // Una respuesta que llega tarde no pisa a la nueva.
    if (mia !== this.numero) return;
    this.cargando.set(false);
    if (!r.ok) {
      const motores = r.error.cuerpo?.['motores'];
      if (r.error.codigo === 'aut.configuracion.motor_requerido' && Array.isArray(motores)) {
        this.respuesta.set(null);
        this.motoresOfrecidos.set(motores as MotorOfrecido[]);
        return;
      }
      this.respuesta.set(null);
      this.error.set(r.error);
      return;
    }
    this.vehiculoDeResultados = c.vehiculo;
    this.respuesta.set(r.valor);
    const primero = r.valor.datos[0];
    if (abrirPrimero && primero && !r.valor.desambiguar) this.abrirFicha(primero.conceptoId);
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
