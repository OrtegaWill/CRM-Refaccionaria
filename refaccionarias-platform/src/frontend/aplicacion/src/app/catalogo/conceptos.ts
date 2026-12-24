import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  TemplateRef,
  computed,
  effect,
  inject,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import {
  AtajosServicio,
  IntentoLogico,
  SesionServicio,
  formatearMoneda,
  tienePermiso,
} from '@nucleo';
import type {
  Clasificacion,
  Concepto,
  ErrorDeApi,
  EstadoDeConcepto,
  Impuesto,
  TipoDeConcepto,
} from '@nucleo/catalogo';
import { CatalogoServicio } from '@nucleo/catalogo';
import {
  Aviso,
  Boton,
  EstadoVacio,
  Insignia,
  NotificacionServicio,
  SuperposicionServicio,
  Tecla,
} from '@ui';
import {
  AjusteFilas,
  Busqueda,
  ColumnaTabla,
  FilasServicio,
  InterruptorFilas,
  Segmentado,
  Tabla,
  recargarAlCambiarTamano,
} from '@ui/pesados';
import { confirmar } from '../administracion/compartido/confirmacion';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { PERMISOS_CAT } from '../ter-cat/permisos';
import { pedirMotivo } from '../ter-cat/motivo';
import { ConceptoEquivalencias, DatosDeEquivalenciasDeConcepto } from './concepto-equivalencias';
import { ConceptoFormulario, DatosDeFormularioDeConcepto } from './concepto-formulario';
import { ConceptoImagenes, DatosDeImagenesDeConcepto } from './concepto-imagenes';
import { ConceptoHistorial } from './concepto-historial';
import { IndicadoresCatalogo } from './indicadores-catalogo';

type FiltroTipo = 'todos' | TipoDeConcepto;

export const ETIQUETA_ESTADO: Readonly<Record<EstadoDeConcepto, string>> = {
  activo: 'Activo',
  descontinuado: 'Descontinuado',
  sustituido: 'Sustituido',
  inactivo: 'Inactivo',
};
const ETIQUETA_TIPO: Readonly<Record<TipoDeConcepto, string>> = {
  producto: 'Producto',
  servicio: 'Servicio',
  concepto: 'Concepto',
};
const COINCIDENCIA: Readonly<Record<string, string>> = {
  codigoInterno: 'Código interno',
  codigoBarras: 'Código de barras',
  codigoSecundario: 'Código secundario',
  texto: 'Texto',
};

/**
 * Conceptos del catálogo comercial (IT-024; SPEC-CAT-001 §5.1): búsqueda en el servidor con el orden de
 * coincidencia (código interno, barras o secundario, texto), filtros, alta, edición, historial, desactivar con
 * motivo y reactivar. Se lee con `cat.producto.consultar` y se escribe con `cat.producto.administrar`. El costo
 * solo aparece si el servidor lo entrega (`cat.costo.consultar`). Nada automotriz: CAT solo ofrece su punto de
 * extensión, la compatibilidad es de AUT (regla dura 2).
 */

type FiltroDeEstado = 'activos' | 'inactivo' | 'todos';
@Component({
  selector: 'app-conceptos',
  imports: [
    AjusteFilas,
    InterruptorFilas,
    Aviso,
    Boton,
    Busqueda,
    EstadoVacio,
    IndicadoresCatalogo,
    Insignia,
    PiePaginacion,
    Segmentado,
    Tabla,
    Tecla,
  ],
  template: `
    <section class="pagina" aria-labelledby="titulo-conceptos">
      <header class="encabezado">
        <h2 id="titulo-conceptos">Conceptos</h2>
        @if (puedeAdministrar()) {
          <button uiBoton type="button" variante="primario" data-nuevo (click)="abrir(null)">
            Nuevo concepto <kbd uiTecla>Alt N</kbd>
          </button>
        }
      </header>
      <!-- Diseño 2026-12: indicadores del catálogo entre el título y los filtros. -->
      <app-indicadores-catalogo />
      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para consultar el catálogo">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        <div class="herramientas">
          <ui-busqueda
            etiqueta="Buscar concepto"
            marcador="Código, código de barras o nombre"
            tamano="principal"
            atajo="Alt B"
            [(valor)]="texto"
            (buscar)="buscar()"
            (accion)="buscar()"
          />
          <ui-segmentado
            etiqueta="Filtrar por tipo"
            [opciones]="opcionesTipo"
            [valor]="tipo()"
            (valorChange)="cambiarTipo($event)"
          />
          <ui-segmentado
            etiqueta="Estado"
            [opciones]="opcionesEstado"
            [valor]="estado()"
            (valorChange)="cambiarEstado($event)"
          />
          <ui-interruptor-filas />
        </div>
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            <button uiBoton type="button" (click)="cargar()">Reintentar</button>
          </ui-aviso>
        } @else {
          <!-- Diseño 2026-12: la tabla llena el alto libre, se desplaza sola y su encabezado queda fijo. -->
          <div class="contenedor-tabla ajustada" uiAjusteFilas>
            <ui-tabla
              [ajustar]="filas.ajustar()"
              [desplazar]="!filas.ajustar()"
              etiqueta="Conceptos"
              [columnas]="columnas()"
              [filas]="datos()"
              [claveFila]="claveFila"
              [cargando]="cargando()"
              [tituloVacio]="hayFiltro() ? 'Ningún concepto coincide' : 'Todavía no hay conceptos'"
              [descripcionVacio]="
                hayFiltro()
                  ? 'Cambia la búsqueda o el filtro.'
                  : 'Crea el primero o importa la plantilla.'
              "
              [varianteVacio]="hayFiltro() ? 'sin-resultados' : 'sin-datos'"
              [accionVacio]="hayFiltro() ? 'Quitar filtros' : 'Nuevo concepto'"
              (accionVacioElegida)="accionVacia()"
              (activar)="abrir($event)"
            />
          </div>
          <app-pie-paginacion
            [pagina]="pagina()"
            [total]="total()"
            [tamano]="filas.tamano()"
            [cargando]="cargando()"
            elementos="conceptos"
            (ir)="irA($event)"
          />
        }
      }
      <ng-template #celdaEstado let-c>
        <ui-insignia [tono]="tonoEstado(c)" [texto]="textoEstado(c)" />
        @if (porRevisar(c)) {
          <ui-insignia tono="advertencia" texto="Por revisar" />
        }
        @if (c.sustituto) {
          <span class="ayuda"> → {{ c.sustituto.codigo }}</span>
        }
      </ng-template>
      <ng-template #celdaAcciones let-c>
        <span class="acciones-fila">
          <button
            uiBoton
            type="button"
            variante="fantasma"
            tamano="compacto"
            [attr.aria-label]="'Historial de ' + c.codigo"
            (click)="historial(c)"
          >
            Historial
          </button>
          <button
            uiBoton
            type="button"
            variante="fantasma"
            tamano="compacto"
            data-imagenes
            [attr.aria-label]="'Imágenes de ' + c.codigo"
            (click)="imagenes(c)"
          >
            Imágenes
          </button>
          <button
            uiBoton
            type="button"
            variante="fantasma"
            tamano="compacto"
            data-equivalencias
            [attr.aria-label]="'Equivalencias de ' + c.codigo"
            (click)="equivalencias(c)"
          >
            Equivalencias
          </button>
          @if (puedeAdministrar() && !porRevisar(c)) {
            <button
              uiBoton
              type="button"
              variante="fantasma"
              tamano="compacto"
              [attr.aria-label]="'Editar ' + c.codigo"
              (click)="abrir(c)"
            >
              Editar
            </button>
            @if (c.estado === 'inactivo') {
              <button
                uiBoton
                type="button"
                variante="fantasma"
                tamano="compacto"
                data-reactivar
                [attr.aria-label]="'Reactivar ' + c.codigo"
                (click)="reactivar(c)"
              >
                Reactivar
              </button>
            } @else {
              <button
                uiBoton
                type="button"
                variante="fantasma"
                tamano="compacto"
                data-desactivar
                [attr.aria-label]="'Desactivar ' + c.codigo"
                (click)="desactivar(c)"
              >
                Desactivar
              </button>
            }
          }
        </span>
      </ng-template>
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Conceptos {
  private readonly api = inject(CatalogoServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly busqueda = viewChild(Busqueda);

  protected readonly filas = inject(FilasServicio);
  protected textoEstado = (c: Concepto) => ETIQUETA_ESTADO[c.estado];
  protected tonoEstado = (c: Concepto) =>
    c.estado === 'activo' ? 'correcto' : c.estado === 'inactivo' ? 'neutra' : 'advertencia';
  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_CAT.consultarConceptos),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly puedeAdministrar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_CAT.administrarConceptos),
  );

  protected readonly datos = signal<readonly Concepto[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  /** `?q=` trae el código de un producto desde otra pantalla (la equivalencia inversa lo usa). */
  protected readonly texto = signal(inject(ActivatedRoute).snapshot.queryParamMap.get('q') ?? '');
  protected readonly tipo = signal<FiltroTipo>('todos');
  /** «Activos» no envía estado (el servidor da los no inactivos); «Inactivos» envía `inactivo`; «Todos», `todos`. */
  protected readonly estado = signal<FiltroDeEstado>('activos');
  protected readonly opcionesEstado = [
    { valor: 'activos' as FiltroDeEstado, etiqueta: 'Activos' },
    { valor: 'inactivo' as FiltroDeEstado, etiqueta: 'Inactivos' },
    { valor: 'todos' as FiltroDeEstado, etiqueta: 'Todos' },
  ];
  protected readonly hayFiltro = computed(
    () => this.tipo() !== 'todos' || this.texto().trim() !== '' || this.estado() !== 'activos',
  );
  private clasificaciones: {
    categorias: readonly Clasificacion[];
    marcas: readonly Clasificacion[];
    unidades: readonly Clasificacion[];
    impuestos: readonly Impuesto[];
  } | null = null;

  protected readonly opcionesTipo = [
    { valor: 'todos' as FiltroTipo, etiqueta: 'Todos' },
    { valor: 'producto' as FiltroTipo, etiqueta: 'Productos' },
    { valor: 'servicio' as FiltroTipo, etiqueta: 'Servicios' },
    { valor: 'concepto' as FiltroTipo, etiqueta: 'Conceptos' },
  ];
  private readonly celdaEstado = viewChild<TemplateRef<{ $implicit: Concepto }>>('celdaEstado');
  private readonly celdaAcciones = viewChild<TemplateRef<{ $implicit: Concepto }>>('celdaAcciones');
  protected readonly columnas = computed<ColumnaTabla<Concepto>[]>(() => {
    const hayCosto = this.datos().some(
      (c) => c.costoReferencia !== undefined && c.costoReferencia !== null,
    );
    return [
      { clave: 'codigo', encabezado: 'Código', tipo: 'codigo', peso: 2 },
      { clave: 'nombre', encabezado: 'Nombre', peso: 6, minimo: 4 },
      { clave: 'tipo', encabezado: 'Tipo', valor: (c) => ETIQUETA_TIPO[c.tipo] },
      ...(hayCosto
        ? [
            {
              clave: 'costo',
              encabezado: 'Costo',
              tipo: 'cifra' as const,
              valor: (c: Concepto) =>
                c.costoReferencia == null ? '' : formatearMoneda(c.costoReferencia),
            },
          ]
        : []),
      {
        clave: 'coincidencia',
        encabezado: 'Coincidencia',
        valor: (c) => (c.coincidencia ? (COINCIDENCIA[c.coincidencia] ?? c.coincidencia) : ''),
      },
      { clave: 'estado', encabezado: 'Estado', peso: 1, minimo: 3, plantilla: this.celdaEstado() },
      {
        clave: 'acciones',
        encabezado: 'Acciones',
        peso: 7,
        minimo: 10,
        plantilla: this.celdaAcciones(),
      },
    ];
  });
  protected readonly claveFila = (c: Concepto) => c.id;
  private consulta = 0;

  constructor() {
    recargarAlCambiarTamano(() => {
      if (!this.puedeVer()) return;
      this.pagina.set(1);
      void this.cargar();
    });
    const atajos = inject(AtajosServicio);
    const destino = inject(DestroyRef);
    destino.onDestroy(
      atajos.registrar({
        tecla: 'Alt+N',
        alcance: 'pantalla',
        descripcion: 'Nuevo concepto',
        accion: () => void this.abrir(null),
      }),
    );
    destino.onDestroy(
      atajos.registrar({
        tecla: 'Alt+B',
        alcance: 'pantalla',
        descripcion: 'Buscar concepto',
        accion: () => this.busqueda()?.enfocar(),
      }),
    );
    effect(() => {
      if (this.puedeVer()) untracked(() => void this.cargar());
    });
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const estado = this.estado();
    const r = await this.api.listarConceptos({
      pagina: this.pagina(),
      tamano: this.filas.tamano(),
      q: this.texto().trim() || undefined,
      tipo: this.tipo() === 'todos' ? null : (this.tipo() as TipoDeConcepto),
      estado: estado === 'activos' ? null : estado,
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

  protected buscar(): void {
    this.pagina.set(1);
    void this.cargar();
  }
  protected cambiarTipo(v: FiltroTipo | null): void {
    if (!v || v === this.tipo()) return;
    this.tipo.set(v);
    this.buscar();
  }
  protected cambiarEstado(v: FiltroDeEstado | null): void {
    if (!v || v === this.estado()) return;
    this.estado.set(v);
    this.buscar();
  }
  protected irA(p: number): void {
    if (p < 1 || p === this.pagina()) return;
    this.pagina.set(p);
    void this.cargar();
  }
  protected accionVacia(): void {
    if (!this.hayFiltro()) {
      void this.abrir(null);
      return;
    }
    this.texto.set('');
    this.tipo.set('todos');
    this.estado.set('activos');
    this.buscar();
  }

  private async leerClasificaciones() {
    if (this.clasificaciones) return this.clasificaciones;
    const p = { pagina: 1, tamano: 200 };
    const [c, m, u, i] = await Promise.all([
      this.api.listarClasificacion('categorias', p),
      this.api.listarClasificacion('marcas', p),
      this.api.listarClasificacion('unidades', p),
      this.api.listarImpuestos(p),
    ]);
    this.clasificaciones = {
      categorias: c.ok ? c.valor.datos : [],
      marcas: m.ok ? m.valor.datos : [],
      unidades: u.ok ? u.valor.datos : [],
      impuestos: i.ok ? i.valor.datos : [],
    };
    return this.clasificaciones;
  }

  /** El alta urgente la corrige la oficina al revisarla: en la sucursal no se edita (SPEC-CAT-003 §5, DEC-264). */
  protected porRevisar(c: Concepto): boolean {
    return c.revisionEstado === 'por_revisar';
  }

  protected async abrir(concepto: Concepto | null): Promise<void> {
    if (!this.puedeAdministrar() || (concepto && this.porRevisar(concepto))) return;
    const cl = await this.leerClasificaciones();
    const ref = this.superposicion.abrirPanel<boolean, DatosDeFormularioDeConcepto>(
      ConceptoFormulario,
      {
        titulo: concepto ? `Concepto ${concepto.codigo}` : 'Nuevo concepto',
        datos: { concepto, ...cl },
        ancho: 'amplio',
      },
    );
    if ((await firstValueFrom(ref.cerrado)) === true) void this.cargar();
  }

  /** Las imágenes del producto: se ven con `cat.producto.consultar` y se suben con `cat.producto.administrar`. */
  protected imagenes(c: Concepto): void {
    this.superposicion.abrirPanel<void, DatosDeImagenesDeConcepto>(ConceptoImagenes, {
      titulo: `Imágenes de ${c.codigo}`,
      datos: { conceptoId: c.id, puedeSubir: this.puedeAdministrar() && !this.porRevisar(c) },
      ancho: 'amplio',
    });
  }

  protected equivalencias(c: Concepto): void {
    this.superposicion.abrirPanel<void, DatosDeEquivalenciasDeConcepto>(ConceptoEquivalencias, {
      titulo: `Equivalencias de ${c.codigo}`,
      datos: {
        conceptoId: c.id,
        codigo: c.codigo,
        puedeEscribir: this.puedeAdministrar() && !this.porRevisar(c),
      },
      ancho: 'amplio',
    });
  }

  protected historial(c: Concepto): void {
    this.superposicion.abrirPanel(ConceptoHistorial, {
      titulo: `Historial de ${c.codigo}`,
      datos: c.id,
      ancho: 'amplio',
    });
  }

  protected async desactivar(c: Concepto): Promise<void> {
    const motivo = await pedirMotivo(this.superposicion, {
      titulo: 'Desactivar concepto',
      mensaje: `${c.codigo} · ${c.nombre} deja de usarse. No se borra: se conserva su historial.`,
      textoConfirmar: 'Desactivar',
      obligatorio: true,
      destructiva: true,
    });
    if (motivo === null) return;
    this.error.set(null);
    const r = await new IntentoLogico().ejecutar({ motivo, version: c.version }, (k) =>
      this.api.desactivarConcepto(c.id, motivo, c.version, k),
    );
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar('Concepto desactivado');
    void this.cargar();
  }

  protected async reactivar(c: Concepto): Promise<void> {
    const si = await confirmar(this.superposicion, {
      titulo: 'Reactivar concepto',
      mensaje: `¿Reactivar ${c.codigo} · ${c.nombre}? Queda en bitácora.`,
      textoConfirmar: 'Reactivar',
    });
    if (!si) return;
    this.error.set(null);
    const r = await new IntentoLogico().ejecutar({ version: c.version }, (k) =>
      this.api.reactivarConcepto(c.id, c.version, k),
    );
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar('Concepto reactivado');
    void this.cargar();
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
