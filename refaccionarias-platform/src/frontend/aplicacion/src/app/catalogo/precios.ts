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
import { firstValueFrom } from 'rxjs';
import { IntentoLogico, SesionServicio, formatearMoneda, tienePermiso } from '@nucleo';
import type { Clasificacion, ErrorDeApi, ListaDePrecios, Precio } from '@nucleo/catalogo';
import { CatalogoServicio } from '@nucleo/catalogo';
import {
  Aviso,
  Boton,
  EstadoVacio,
  Insignia,
  NotificacionServicio,
  SuperposicionServicio,
} from '@ui';
import { ColumnaTabla, OpcionSelector, Selector, Tabla } from '@ui/pesados';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { mostrarFecha } from '../ter-cat/comun';
import { pedirMotivo } from '../ter-cat/motivo';
import { PERMISOS_CAT } from '../ter-cat/permisos';
import { CambioMasivoPanel, DatosDeCambioMasivo } from './cambio-masivo';
import { DatosDeFormularioDePrecio, PrecioFormulario } from './precio-formulario';
import { SelectorConcepto } from './selector-concepto';

export const TAMANO_DE_PAGINA = 50;
export type EstadoDePrecio = 'vigente' | 'programado' | 'cerrado' | 'cancelado';

/** El estado de un precio en `ahora`: un precio programado todavía no entró en vigor y es el único que se cancela. */
export function estadoDePrecio(p: Precio, ahora: Date): EstadoDePrecio {
  if (p.cancelado) return 'cancelado';
  if (new Date(p.vigenteDesde) > ahora) return 'programado';
  if (p.vigenteHasta && new Date(p.vigenteHasta) <= ahora) return 'cerrado';
  return 'vigente';
}

const ETIQUETA: Readonly<Record<EstadoDePrecio, string>> = {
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
 * Precios (IT-024; SPEC-CAT-001 §5.1 y §6.1): el historial de precios de un concepto en una lista (o de toda una
 * lista), el precio nuevo, el cambio masivo y la cancelación de un precio programado. Un precio no se edita ni se
 * borra: los pasados quedan y uno programado equivocado se cancela antes de entrar en vigor (DEC-116 CAT,
 * decisión 4). Se lee con `cat.precio.consultar` y se escribe con `cat.precio.administrar`.
 */
@Component({
  selector: 'app-precios',
  imports: [Aviso, Boton, EstadoVacio, Insignia, PiePaginacion, SelectorConcepto, Selector, Tabla],
  template: `
    <section class="pagina" aria-labelledby="titulo-precios">
      <header class="encabezado">
        <h2 id="titulo-precios">Precios</h2>
        @if (puedeAdministrar()) {
          <span class="acciones">
            <button uiBoton type="button" variante="primario" data-nuevo (click)="nuevo()">
              Nuevo precio
            </button>
            <button uiBoton type="button" data-masivo (click)="masivo()">Cambio masivo</button>
          </span>
        }
      </header>
      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para consultar los precios">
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
          <app-selector-concepto [valor]="conceptoId()" (valorChange)="cambiarConcepto($event)" />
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
            descripcion="Los precios se consultan por lista, por concepto o por ambos."
          >
            <button uiBoton accion type="button" [disabled]="!puedeAdministrar()" (click)="nuevo()">
              Nuevo precio
            </button>
          </ui-estado-vacio>
        } @else {
          <div class="contenedor-tabla">
            <ui-tabla
              etiqueta="Precios"
              [columnas]="columnas()"
              [filas]="datos()"
              [claveFila]="claveFila"
              [cargando]="cargando()"
              tituloVacio="No hay precios con ese criterio"
              descripcionVacio="Crea el primero con «Nuevo precio»."
              varianteVacio="sin-resultados"
              accionVacio="Nuevo precio"
              (accionVacioElegida)="nuevo()"
            />
          </div>
          <app-pie-paginacion
            [pagina]="pagina()"
            [total]="total()"
            [tamano]="tamano"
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
            data-cancelar
            [attr.aria-label]="'Cancelar el precio programado de ' + dinero(p.importe)"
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
export class Precios {
  private readonly api = inject(CatalogoServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly notificaciones = inject(NotificacionServicio);

  protected readonly tamano = TAMANO_DE_PAGINA;
  protected readonly etiqueta = ETIQUETA;
  protected readonly tono = TONO;
  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_CAT.consultarPrecios),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly puedeAdministrar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_CAT.administrarPrecios),
  );

  private readonly listas = signal<readonly ListaDePrecios[]>([]);
  protected readonly opcionesListas = computed<OpcionSelector[]>(() =>
    this.listas().map((l) => ({ valor: l.id, etiqueta: l.nombre })),
  );
  protected readonly listaPrecioId = signal<string | null>(null);
  protected readonly conceptoId = signal<string | null>(null);
  protected readonly hayCriterio = computed(() => !!this.listaPrecioId() || !!this.conceptoId());
  protected readonly datos = signal<readonly Precio[]>([]);
  protected readonly cargando = signal(false);
  protected readonly ocupado = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  private readonly ahora = signal(new Date());

  private readonly celdaEstado = viewChild<TemplateRef<{ $implicit: Precio }>>('celdaEstado');
  private readonly celdaAcciones = viewChild<TemplateRef<{ $implicit: Precio }>>('celdaAcciones');
  /** Código y nombre de cada concepto de la página: el precio solo trae `conceptoId` (IT-029, C3). */
  private readonly conceptos = signal<ReadonlyMap<string, { codigo: string; nombre: string }>>(
    new Map(),
  );
  protected readonly columnas = computed<ColumnaTabla<Precio>[]>(() => {
    const c = this.conceptos();
    return [
      {
        clave: 'codigo',
        encabezado: 'Código',
        tipo: 'codigo',
        peso: 2,
        valor: (p) => c.get(p.conceptoId)?.codigo ?? p.concepto?.codigo ?? 'Cargando…',
      },
      {
        clave: 'producto',
        encabezado: 'Producto',
        peso: 3,
        valor: (p) => c.get(p.conceptoId)?.nombre ?? p.concepto?.nombre ?? 'Cargando…',
      },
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
      { clave: 'estado', encabezado: 'Estado', plantilla: this.celdaEstado() },
      { clave: 'motivo', encabezado: 'Motivo', peso: 2, valor: (p) => p.motivo ?? '' },
      { clave: 'por', encabezado: 'Capturó', valor: (p) => p.creadoPor.nombre },
      { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaAcciones() },
    ];
  });
  protected readonly claveFila = (p: Precio) => p.id;
  protected dinero = (n: number) => formatearMoneda(n);
  protected estado = (p: Precio) => estadoDePrecio(p, this.ahora());
  private consulta = 0;

  constructor() {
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
    const r = await this.api.listarPrecios({
      pagina: this.pagina(),
      tamano: TAMANO_DE_PAGINA,
      conceptoId: this.conceptoId(),
      listaPrecioId: this.listaPrecioId(),
    });
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (r.ok) {
      this.datos.set(r.valor.datos);
      this.total.set(r.valor.total);
      void this.resolverConceptos(r.valor.datos, mia);
    } else {
      this.datos.set([]);
      this.error.set(r.error);
    }
  }

  /** Pide el código y el nombre de los conceptos que la página trae y aún no se conocen (de seis en seis). */
  private async resolverConceptos(precios: readonly Precio[], consulta: number): Promise<void> {
    const faltan = [...new Set(precios.map((p) => p.conceptoId))].filter(
      (id) => !this.conceptos().has(id) && !precios.find((p) => p.conceptoId === id)?.concepto,
    );
    for (let i = 0; i < faltan.length; i += 6) {
      const lote = await Promise.all(
        faltan.slice(i, i + 6).map((id) => this.api.obtenerConcepto(id)),
      );
      if (consulta !== this.consulta) return;
      this.conceptos.update((m) => {
        const nuevo = new Map(m);
        lote.forEach((r, j) => {
          if (r.ok) nuevo.set(faltan[i + j], { codigo: r.valor.codigo, nombre: r.valor.nombre });
          else
            nuevo.set(faltan[i + j], {
              codigo: faltan[i + j],
              nombre: 'No se pudo leer el producto',
            });
        });
        return nuevo;
      });
    }
  }

  protected async nuevo(): Promise<void> {
    const datos: DatosDeFormularioDePrecio = {
      listas: this.listas(),
      listaPrecioId: this.listaPrecioId(),
      conceptoId: this.conceptoId(),
      semillaConcepto: null,
    };
    const ref = this.superposicion.abrirPanel<boolean, DatosDeFormularioDePrecio>(
      PrecioFormulario,
      { titulo: 'Nuevo precio', datos },
    );
    if ((await firstValueFrom(ref.cerrado)) === true) void this.cargar();
  }

  protected async masivo(): Promise<void> {
    const p = { pagina: 1, tamano: 200 };
    const [c, m] = await Promise.all([
      this.api.listarClasificacion('categorias', p),
      this.api.listarClasificacion('marcas', p),
    ]);
    const datos: DatosDeCambioMasivo = {
      listas: this.listas(),
      categorias: c.ok ? c.valor.datos : ([] as Clasificacion[]),
      marcas: m.ok ? m.valor.datos : ([] as Clasificacion[]),
      listaPrecioId: this.listaPrecioId(),
    };
    const ref = this.superposicion.abrirPanel<boolean, DatosDeCambioMasivo>(CambioMasivoPanel, {
      titulo: 'Cambio masivo de precios',
      datos,
      ancho: 'amplio',
      cerrarConFondo: false,
    });
    if ((await firstValueFrom(ref.cerrado)) === true) void this.cargar();
  }

  /** Cancela un precio programado (aún no vigente); queda en bitácora con el motivo. */
  protected async cancelar(p: Precio): Promise<void> {
    if (this.estado(p) !== 'programado') return;
    const motivo = await pedirMotivo(this.superposicion, {
      titulo: 'Cancelar precio programado',
      mensaje: `El precio de ${this.dinero(p.importe)} que entraría en vigor el ${mostrarFecha(p.vigenteDesde)} no se aplicará. Queda en bitácora.`,
      textoConfirmar: 'Cancelar precio',
      obligatorio: false,
      destructiva: true,
    });
    if (motivo === null) return;
    this.ocupado.set(true);
    this.error.set(null);
    const r = await new IntentoLogico().ejecutar({ id: p.id, motivo }, (k) =>
      this.api.cancelarPrecio(p.id, motivo || null, k),
    );
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar('Precio programado cancelado');
    void this.cargar();
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
