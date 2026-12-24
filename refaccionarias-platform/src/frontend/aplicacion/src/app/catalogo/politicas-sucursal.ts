import {
  ChangeDetectionStrategy,
  Component,
  TemplateRef,
  computed,
  effect,
  inject,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { Router } from '@angular/router';
import { SesionServicio, tienePermiso } from '@nucleo';
import type {
  Clasificacion,
  ErrorDeApi,
  ListaDePrecios,
  PoliticaDePrecioSucursal,
} from '@nucleo/catalogo';
import { CatalogoServicio } from '@nucleo/catalogo';
import { Aviso, Boton, EstadoVacio, Insignia, SuperposicionServicio } from '@ui';
import {
  AjusteFilas,
  ColumnaTabla,
  FilasServicio,
  InterruptorFilas,
  OpcionSelector,
  Selector,
  Tabla,
  recargarAlCambiarTamano,
} from '@ui/pesados';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { mostrarFecha } from '../ter-cat/comun';
import { PERMISOS_CAT } from '../ter-cat/permisos';
import {
  DatosDeFormularioDePolitica,
  PoliticaSucursalFormulario,
  conMensajeDeAlcance,
} from './politica-sucursal-formulario';

/**
 * Política de precio de sucursal (IT-600; SPEC-CAT-002 §5 y §9; US-CAT-011a): los límites, sobre el precio de la
 * empresa, dentro de los que cada sucursal puede poner su precio, por lista y, si se quiere, por categoría. Solo con
 * `cat.precio.administrar`; el servidor exige además el alcance de empresa (un 403 lo dice, D3).
 */
@Component({
  selector: 'app-politicas-sucursal',
  imports: [
    AjusteFilas,
    InterruptorFilas,
    Aviso,
    Boton,
    EstadoVacio,
    Insignia,
    PiePaginacion,
    Selector,
    Tabla,
  ],
  template: `
    <section class="pagina" aria-labelledby="titulo-politicas-sucursal">
      <header class="encabezado">
        <h2 id="titulo-politicas-sucursal">Política por sucursal</h2>
        @if (puedeAdministrar()) {
          <span class="acciones">
            <button uiBoton type="button" variante="primario" data-nueva (click)="nueva()">
              Nueva política
            </button>
          </span>
        }
      </header>
      @if (sinPermiso()) {
        <ui-estado-vacio
          variante="error"
          titulo="No tienes permiso para administrar la política de precios"
        >
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        <div class="rejilla">
          <ui-selector
            etiqueta="Lista de precios"
            marcador="Todas"
            [opciones]="opcionesListas()"
            [buscable]="true"
            [valor]="listaPrecioId()"
            (valorChange)="cambiarLista($event)"
          />
        </div>
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            <button uiBoton type="button" (click)="cargar()">Reintentar</button>
          </ui-aviso>
        } @else {
          <div class="fila-controles"><ui-interruptor-filas /></div>
          <!-- Diseño 2026-12: la tabla llena el alto libre, se desplaza sola y su encabezado queda fijo. -->
          <div class="contenedor-tabla ajustada" uiAjusteFilas>
            <ui-tabla
              [ajustar]="filas.ajustar()"
              [desplazar]="!filas.ajustar()"
              etiqueta="Políticas de precio de sucursal"
              [columnas]="columnas()"
              [filas]="datos()"
              [claveFila]="claveFila"
              [cargando]="cargando()"
              [conservarFilas]="conservarFilas()"
              tituloVacio="No hay políticas"
              descripcionVacio="Sin política, ninguna sucursal puede poner su propio precio en esa lista."
              varianteVacio="sin-datos"
              accionVacio="Nueva política"
              (accionVacioElegida)="nueva()"
            />
          </div>
          <app-pie-paginacion
            [pagina]="pagina()"
            [total]="total()"
            [tamano]="filas.tamano()"
            [cargando]="cargando()"
            elementos="políticas"
            (ir)="irA($event)"
          />
        }
      }
      <ng-template #celdaEstado let-p>
        <ui-insignia
          [tono]="p.activa ? 'correcto' : 'neutra'"
          [texto]="p.activa ? 'Activa' : 'Inactiva'"
        />
      </ng-template>
      <ng-template #celdaAcciones let-p>
        <button
          uiBoton
          type="button"
          variante="fantasma"
          tamano="compacto"
          data-editar
          [attr.aria-label]="'Editar la política de ' + destino(p)"
          (click)="editar(p)"
        >
          Editar
        </button>
      </ng-template>
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PoliticasDeSucursal {
  private readonly api = inject(CatalogoServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly sesion = inject(SesionServicio);

  protected readonly filas = inject(FilasServicio);
  protected readonly puedeAdministrar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_CAT.administrarPrecios),
  );
  protected readonly sinPermiso = computed(
    () => this.sesion.permisosListos() && !this.puedeAdministrar(),
  );

  private readonly listas = signal<readonly ListaDePrecios[]>([]);
  private readonly categorias = signal<readonly Clasificacion[]>([]);
  protected readonly opcionesListas = computed<OpcionSelector<string | null>[]>(() =>
    // Diseño 2026-12 (pedido de Will): «Todas las listas» quita el filtro, como al entrar.
    [
      { valor: null, etiqueta: 'Todas las listas' },
      ...this.listas().map((l) => ({ valor: l.id, etiqueta: l.nombre })),
    ],
  );
  protected readonly listaPrecioId = signal<string | null>(null);
  protected readonly datos = signal<readonly PoliticaDePrecioSucursal[]>([]);
  /** Consulta (página, tamaño y lista) de las filas que hay en `datos` (IT-810). */
  private readonly consultaMostrada = signal<string | null>(null);
  /** Releer la misma consulta conserva las filas y el foco (IT-810); cambiar lista, página o tamaño las quita. */
  protected readonly conservarFilas = computed(
    () =>
      this.consultaMostrada() !== null &&
      this.consultaMostrada() === `${this.pagina()}|${this.filas.tamano()}|${this.listaPrecioId()}`,
  );
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);

  private readonly celdaEstado =
    viewChild<TemplateRef<{ $implicit: PoliticaDePrecioSucursal }>>('celdaEstado');
  private readonly celdaAcciones =
    viewChild<TemplateRef<{ $implicit: PoliticaDePrecioSucursal }>>('celdaAcciones');
  protected readonly columnas = computed<ColumnaTabla<PoliticaDePrecioSucursal>[]>(() => [
    {
      clave: 'lista',
      encabezado: 'Lista',
      peso: 2,
      valor: (p) => this.nombreLista(p.listaPrecioId),
    },
    { clave: 'categoria', encabezado: 'Categoría', peso: 2, valor: (p) => this.nombreCategoria(p) },
    {
      clave: 'minimo',
      encabezado: 'Mínimo',
      tipo: 'cifra',
      valor: (p) => `${p.variacionMinPct} %`,
    },
    {
      clave: 'maximo',
      encabezado: 'Máximo',
      tipo: 'cifra',
      valor: (p) => `${p.variacionMaxPct} %`,
    },
    { clave: 'desde', encabezado: 'Desde', peso: 2, valor: (p) => mostrarFecha(p.vigenteDesde) },
    { clave: 'estado', encabezado: 'Estado', peso: 2, minimo: 4, plantilla: this.celdaEstado() },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaAcciones() },
  ]);
  protected readonly claveFila = (p: PoliticaDePrecioSucursal) => p.id;
  private consulta = 0;

  constructor() {
    recargarAlCambiarTamano(() => {
      if (!this.puedeAdministrar()) return;
      this.pagina.set(1);
      void this.cargar();
    });
    effect(() => {
      if (!this.puedeAdministrar()) return;
      untracked(() => void this.iniciar());
    });
  }

  private async iniciar(): Promise<void> {
    const p = { pagina: 1, tamano: 200 };
    const [l, c] = await Promise.all([
      this.api.listarListas(p),
      this.api.listarClasificacion('categorias', p),
    ]);
    if (l.ok) this.listas.set(l.valor.datos);
    if (c.ok) this.categorias.set(c.valor.datos);
    void this.cargar();
  }

  private nombreLista(id: string): string {
    return this.listas().find((l) => l.id === id)?.nombre ?? '';
  }
  private nombreCategoria(p: PoliticaDePrecioSucursal): string {
    if (!p.categoriaId) return 'Toda la lista';
    return this.categorias().find((c) => c.id === p.categoriaId)?.nombre ?? '';
  }
  protected destino(p: PoliticaDePrecioSucursal): string {
    return `${this.nombreLista(p.listaPrecioId)} · ${this.nombreCategoria(p)}`;
  }

  protected cambiarLista(v: string | null): void {
    this.listaPrecioId.set(v);
    this.pagina.set(1);
    void this.cargar();
  }
  protected irA(p: number): void {
    if (p < 1 || p === this.pagina()) return;
    this.pagina.set(p);
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    const clave = `${this.pagina()}|${this.filas.tamano()}|${this.listaPrecioId()}`;
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.listarPoliticasDeSucursal({
      pagina: this.pagina(),
      tamano: this.filas.tamano(),
      listaPrecioId: this.listaPrecioId(),
    });
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (r.ok) {
      this.datos.set(r.valor.datos);
      this.total.set(r.valor.total);
      this.consultaMostrada.set(clave);
    } else {
      this.datos.set([]);
      this.consultaMostrada.set(null);
      this.error.set(conMensajeDeAlcance(r.error));
    }
  }

  private abrir(politica: PoliticaDePrecioSucursal | null): void {
    const datos: DatosDeFormularioDePolitica = {
      politica,
      listas: this.listas(),
      categorias: this.categorias(),
      listaPrecioId: politica?.listaPrecioId ?? this.listaPrecioId(),
    };
    this.superposicion.abrirPanel<boolean, DatosDeFormularioDePolitica>(
      PoliticaSucursalFormulario,
      {
        titulo: politica ? 'Cambiar política' : 'Nueva política',
        datos,
        releer: () => void this.cargar(),
      },
    );
  }

  protected nueva(): void {
    this.abrir(null);
  }
  protected editar(p: PoliticaDePrecioSucursal): void {
    this.abrir(p);
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
