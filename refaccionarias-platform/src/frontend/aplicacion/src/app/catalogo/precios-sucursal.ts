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
import { IntentoLogico, SesionServicio, formatearMoneda, tienePermiso } from '@nucleo';
import type { ErrorDeApi, ListaDePrecios, PrecioDeSucursal } from '@nucleo/catalogo';
import { CatalogoServicio } from '@nucleo/catalogo';
import {
  Aviso,
  Boton,
  EstadoVacio,
  Insignia,
  NotificacionServicio,
  SuperposicionServicio,
} from '@ui';
import {
  AjusteFilas,
  ColumnaTabla,
  FilasServicio,
  InterruptorFilas,
  OpcionSegmentada,
  OpcionSelector,
  Segmentado,
  Selector,
  Tabla,
  recargarAlCambiarTamano,
} from '@ui/pesados';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { mostrarFecha } from '../ter-cat/comun';
import { pedirMotivo } from '../ter-cat/motivo';
import { PERMISOS_CAT } from '../ter-cat/permisos';
import {
  DatosDeFormularioDePrecioDeSucursal,
  PrecioSucursalFormulario,
} from './precio-sucursal-formulario';
import { FueraDePolitica } from './fuera-de-politica';
import { SelectorConcepto } from './selector-concepto';

type Vista = 'historial' | 'fuera';
const VISTAS: OpcionSegmentada<Vista>[] = [
  { valor: 'historial', etiqueta: 'Historial' },
  { valor: 'fuera', etiqueta: 'Fuera de política' },
];

export type EstadoDePrecioDeSucursal = 'vigente' | 'programado' | 'cerrado' | 'cancelado';

/** El estado en `ahora`: solo el programado (activo y aún no vigente) se cancela; el servidor aplica la misma regla. */
export function estadoDePrecioDeSucursal(
  p: PrecioDeSucursal,
  ahora: Date,
): EstadoDePrecioDeSucursal {
  if (p.cancelado || p.estado === 'cancelado') return 'cancelado';
  if (new Date(p.vigenteDesde) > ahora) return 'programado';
  if (p.vigenteHasta && new Date(p.vigenteHasta) <= ahora) return 'cerrado';
  return 'vigente';
}

const ETIQUETA: Readonly<Record<EstadoDePrecioDeSucursal, string>> = {
  vigente: 'Vigente',
  programado: 'Programado',
  cerrado: 'Cerrado',
  cancelado: 'Cancelado',
};
const TONO = {
  vigente: 'correcto',
  programado: 'informacion',
  cerrado: 'neutra',
  cancelado: 'neutra',
} as const;

/**
 * Precios de sucursal (IT-600; SPEC-CAT-002 §5 y §9): historial de la sucursal de la sesión por lista y concepto, con
 * su estado. Se lee con `cat.precio.consultar`; el alta y la cancelación de uno programado, solo con
 * `cat.precio_sucursal.administrar`. Ningún costo: la tabla no lo muestra ni lo pide. Hasta IT-596 B el precio
 * capturado aún no se usa en ventas.
 */
@Component({
  selector: 'app-precios-sucursal',
  imports: [
    AjusteFilas,
    InterruptorFilas,
    Aviso,
    Boton,
    EstadoVacio,
    FueraDePolitica,
    Insignia,
    PiePaginacion,
    Segmentado,
    SelectorConcepto,
    Selector,
    Tabla,
  ],
  template: `
    <section class="pagina" aria-labelledby="titulo-precios-sucursal">
      <header class="encabezado">
        <h2 id="titulo-precios-sucursal">Precios de sucursal</h2>
        @if (puedeAdministrar()) {
          <span class="acciones">
            <button uiBoton type="button" variante="primario" data-nuevo (click)="nuevo()">
              Nuevo precio de sucursal
            </button>
          </span>
        }
      </header>
      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para consultar los precios">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        @if (puedeAdministrar()) {
          <ui-segmentado
            etiqueta="Vista"
            [opciones]="vistas"
            [valor]="vista()"
            (valorChange)="vista.set($event ?? 'historial')"
          />
        }
      }
      @if (verFuera()) {
        <app-fuera-de-politica [listas]="listas()" />
      } @else if (!sinPermiso()) {
        <div class="rejilla">
          <ui-selector
            etiqueta="Lista de precios"
            marcador="Todas"
            [opciones]="opcionesListas()"
            [buscable]="true"
            [valor]="listaPrecioId()"
            (valorChange)="cambiarLista($event)"
          />
          <app-selector-concepto
            todos="Todos los conceptos"
            [valor]="conceptoId()"
            (valorChange)="cambiarConcepto($event)"
          />
        </div>
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            <button uiBoton type="button" (click)="cargar()">Reintentar</button>
          </ui-aviso>
        }
        @if (error()) {
          <!-- El aviso de arriba ya lo dice: un error no se muestra como «no hay datos». -->
        } @else if (!hayCriterio()) {
          <ui-estado-vacio
            variante="sin-datos"
            titulo="Elige una lista o un concepto"
            descripcion="Los precios de esta sucursal se consultan por lista, por concepto o por ambos."
          >
            @if (puedeAdministrar()) {
              <button uiBoton accion type="button" (click)="nuevo()">
                Nuevo precio de sucursal
              </button>
            } @else {
              <button uiBoton accion type="button" (click)="irAPreciosDeEmpresa()">
                Ver precios de la empresa
              </button>
            }
          </ui-estado-vacio>
        } @else {
          <div class="fila-controles"><ui-interruptor-filas /></div>
          <!-- Diseño 2026-12: la tabla llena el alto libre, se desplaza sola y su encabezado queda fijo. -->
          <div class="contenedor-tabla ajustada" uiAjusteFilas>
            <ui-tabla
              [ajustar]="filas.ajustar()"
              [desplazar]="!filas.ajustar()"
              etiqueta="Precios de sucursal"
              [columnas]="columnas()"
              [filas]="datos()"
              [claveFila]="claveFila"
              [cargando]="cargando()"
              tituloVacio="No hay precios de sucursal con ese criterio"
              descripcionVacio="Sin precio de sucursal se usa el de la empresa."
              varianteVacio="sin-resultados"
              [accionVacio]="puedeAdministrar() ? 'Nuevo precio de sucursal' : 'Quitar filtros'"
              (accionVacioElegida)="puedeAdministrar() ? nuevo() : quitarFiltros()"
            />
          </div>
          <app-pie-paginacion
            [pagina]="pagina()"
            [total]="total()"
            [tamano]="filas.tamano()"
            [cargando]="cargando()"
            elementos="precios"
            (ir)="irA($event)"
          />
        }
      }
      <ng-template #celdaEstado let-p>
        <ui-insignia [tono]="tono[estado(p)]" [texto]="etiqueta[estado(p)]" />
      </ng-template>
      <ng-template #celdaAcciones let-p>
        @if (puedeAdministrar() && estado(p) === 'programado') {
          <button
            uiBoton
            type="button"
            variante="fantasma"
            tamano="compacto"
            data-cancelar
            [attr.aria-label]="'Cancelar el precio de sucursal programado de ' + dinero(p.importe)"
            [disabled]="ocupado()"
            (click)="cancelar(p)"
          >
            Cancelar
          </button>
        }
      </ng-template>
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PreciosDeSucursal {
  private readonly api = inject(CatalogoServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly notificaciones = inject(NotificacionServicio);

  protected readonly filas = inject(FilasServicio);
  protected readonly etiqueta = ETIQUETA;
  protected readonly tono = TONO;
  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_CAT.consultarPrecios),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly puedeAdministrar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_CAT.administrarPrecioSucursal),
  );

  protected readonly vistas = VISTAS;
  protected readonly vista = signal<Vista>('historial');
  /** Solo con `cat.precio_sucursal.administrar` (IT-622). */
  protected readonly verFuera = computed(
    () => this.puedeVer() && this.puedeAdministrar() && this.vista() === 'fuera',
  );
  protected readonly listas = signal<readonly ListaDePrecios[]>([]);
  protected readonly opcionesListas = computed<OpcionSelector<string | null>[]>(() =>
    // Diseño 2026-12 (pedido de Will): «Todas las listas» quita el filtro, como al entrar.
    [
      { valor: null, etiqueta: 'Todas las listas' },
      ...this.listas().map((l) => ({ valor: l.id, etiqueta: l.nombre })),
    ],
  );
  protected readonly listaPrecioId = signal<string | null>(null);
  protected readonly conceptoId = signal<string | null>(null);
  protected readonly hayCriterio = computed(() => !!this.listaPrecioId() || !!this.conceptoId());
  protected readonly datos = signal<readonly PrecioDeSucursal[]>([]);
  protected readonly cargando = signal(false);
  protected readonly ocupado = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  private readonly ahora = signal(new Date());
  /** Un intento por precio cancelado: repetir la misma cancelación reutiliza su clave. */
  private readonly cancelaciones = new Map<string, IntentoLogico>();

  private readonly fuera = viewChild(FueraDePolitica);
  private readonly celdaEstado =
    viewChild<TemplateRef<{ $implicit: PrecioDeSucursal }>>('celdaEstado');
  private readonly celdaAcciones =
    viewChild<TemplateRef<{ $implicit: PrecioDeSucursal }>>('celdaAcciones');
  protected readonly columnas = computed<ColumnaTabla<PrecioDeSucursal>[]>(() => [
    {
      clave: 'codigo',
      encabezado: 'Código',
      tipo: 'codigo',
      peso: 2,
      valor: (p) => p.concepto.codigo,
    },
    { clave: 'producto', encabezado: 'Producto', peso: 3, valor: (p) => p.concepto.nombre },
    {
      clave: 'importe',
      encabezado: 'Importe',
      tipo: 'cifra',
      valor: (p) => formatearMoneda(p.importe),
    },
    {
      clave: 'impuesto',
      encabezado: 'Impuesto',
      valor: (p) => (p.impuestoIncluido ? 'Incluido' : 'Aparte'),
    },
    { clave: 'desde', encabezado: 'Desde', peso: 2, valor: (p) => mostrarFecha(p.vigenteDesde) },
    { clave: 'hasta', encabezado: 'Hasta', peso: 2, valor: (p) => mostrarFecha(p.vigenteHasta) },
    { clave: 'estado', encabezado: 'Estado', peso: 2, minimo: 4, plantilla: this.celdaEstado() },
    { clave: 'motivo', encabezado: 'Motivo', peso: 2, valor: (p) => p.motivo ?? '' },
    { clave: 'por', encabezado: 'Capturó', valor: (p) => p.creadoPor.nombre },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaAcciones() },
  ]);
  protected readonly claveFila = (p: PrecioDeSucursal) => p.id;
  protected dinero = (n: number) => formatearMoneda(n);
  protected estado = (p: PrecioDeSucursal) => estadoDePrecioDeSucursal(p, this.ahora());
  private consulta = 0;

  constructor() {
    recargarAlCambiarTamano(() => {
      if (!this.puedeVer()) return;
      this.pagina.set(1);
      void this.cargar();
    });
    effect(() => {
      if (!this.puedeVer()) return;
      untracked(() => void this.iniciar());
    });
  }

  private async iniciar(): Promise<void> {
    const r = await this.api.listarListas({ pagina: 1, tamano: 200 });
    if (r.ok) this.listas.set(r.valor.datos);
  }

  protected cambiarLista(v: string | null): void {
    this.listaPrecioId.set(v);
    this.pagina.set(1);
    void this.cargar();
  }
  protected cambiarConcepto(v: string | null): void {
    this.conceptoId.set(v);
    this.pagina.set(1);
    void this.cargar();
  }
  protected quitarFiltros(): void {
    this.listaPrecioId.set(null);
    this.conceptoId.set(null);
    void this.cargar();
  }
  protected irA(p: number): void {
    if (p < 1 || p === this.pagina()) return;
    this.pagina.set(p);
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    if (!this.hayCriterio()) {
      this.datos.set([]);
      this.total.set(0);
      return;
    }
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    this.ahora.set(new Date());
    const r = await this.api.listarPreciosDeSucursal({
      pagina: this.pagina(),
      tamano: this.filas.tamano(),
      conceptoId: this.conceptoId(),
      listaPrecioId: this.listaPrecioId(),
    });
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (r.ok) {
      this.datos.set(r.valor.datos);
      this.total.set(r.valor.total);
    } else {
      this.datos.set([]);
      this.error.set(r.error);
    }
  }

  protected nuevo(): void {
    if (!this.puedeAdministrar()) return;
    const datos: DatosDeFormularioDePrecioDeSucursal = {
      listas: this.listas(),
      listaPrecioId: this.listaPrecioId(),
      conceptoId: this.conceptoId(),
    };
    this.superposicion.abrirPanel<boolean, DatosDeFormularioDePrecioDeSucursal>(
      PrecioSucursalFormulario,
      { titulo: 'Nuevo precio de sucursal', datos, releer: () => void this.releer() },
    );
  }

  /** Relee la lista de la vista activa: el historial o la de fuera de política. */
  private releer(): Promise<void> {
    const fuera = this.fuera();
    return this.verFuera() && fuera ? fuera.cargar() : this.cargar();
  }

  /** Cancela un precio programado (aún no vigente); queda en bitácora con el motivo. */
  protected async cancelar(p: PrecioDeSucursal): Promise<void> {
    if (!this.puedeAdministrar() || this.estado(p) !== 'programado') return;
    const motivo = await pedirMotivo(this.superposicion, {
      titulo: 'Cancelar precio de sucursal programado',
      mensaje: `El precio de ${this.dinero(p.importe)} que entraría en vigor el ${mostrarFecha(p.vigenteDesde)} no se aplicará. Queda en bitácora.`,
      textoConfirmar: 'Cancelar precio',
      obligatorio: false,
      destructiva: true,
    });
    if (motivo === null) return;
    this.ocupado.set(true);
    this.error.set(null);
    let intento = this.cancelaciones.get(p.id);
    if (!intento) this.cancelaciones.set(p.id, (intento = new IntentoLogico()));
    const r = await intento.ejecutar({ id: p.id, motivo }, (k) =>
      this.api.cancelarPrecioDeSucursal(p.id, motivo || null, k),
    );
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar('Precio de sucursal programado cancelado');
    void this.cargar();
  }

  protected irAPreciosDeEmpresa(): void {
    void this.router.navigateByUrl('/catalogo/precios');
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
