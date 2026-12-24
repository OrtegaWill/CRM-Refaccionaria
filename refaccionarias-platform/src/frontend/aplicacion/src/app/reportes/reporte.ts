import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { SesionServicio, tienePermiso } from '@nucleo';
import {
  ATAJOS,
  PERMISO_DE_COSTO,
  PERMISO_DE_MARGEN,
  REPORTES_DE_MARGEN,
  ReportesServicio,
  claveDeOrden,
  periodoDe,
  periodoEnPalabras,
} from '@nucleo/reportes';
import type {
  AtajoDePeriodo,
  DefinicionDeReporte,
  FilaDeReporte,
  FiltroDeDefinicion,
  FormatoDeExportacion,
  RespuestaDeReporte,
} from '@nucleo/reportes';
import type { ErrorDeApi } from '@nucleo/comun/llamar-api';
import {
  Aviso,
  Boton,
  Campo,
  EstadoVacio,
  Esqueleto,
  NotificacionServicio,
  SuperposicionServicio,
} from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';
import { claveVisibleEn, REPORTES_DE_TRASPASOS } from './costos-compras';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { aFechaIso } from '../ter-cat/comun';
import { descargarArchivo } from './descargar';
import { ExportacionesPanel } from './exportaciones-panel';
import { formatearValor, legible } from './formato';
import { filtrosDePersonaVedados, puedeAbrirDocumento, puedeVerCobrar } from './permisos';
import { CampoFecha } from '../administracion/compartido/campo-fecha';
import { SelectorDeFiltro } from './selector-de-filtro';
import { TablaReporte } from './tabla-reporte';

export const POR_PAGINA = 50;

type Filtros = Record<string, string>;

const ETIQUETAS: Readonly<Record<string, string>> = {
  dia: 'Día',
  caja: 'Caja',
  vendedor: 'Vendedor',
  cajero: 'Cajero',
  producto: 'Producto',
  marca: 'Marca',
  categoria: 'Categoría',
  formaPago: 'Forma de pago',
  turno: 'Turno',
  descuento: 'Descuento',
  precio: 'Precio',
  cancelacion: 'Cancelación',
  devolucion: 'Devolución',
  importe: 'Importe',
  cantidad: 'Cantidad',
  vendible: 'Vendible',
  noVendible: 'No vendible',
  pagar: 'Por pagar',
  cobrar: 'Por cobrar',
  true: 'Sí',
  false: 'No',
};
const etiquetaDe = (v: string) => ETIQUETAS[v] ?? legible(v);

/**
 * Pantalla común de un reporte (`/reportes/:reporte`; SPEC-REP-001 §6.1 punto 6; IT-057). Se arma con la definición de
 * `GET /rep` (filtros, agrupaciones) y con `columnas` de la respuesta: los 17 reportes salen de esta pantalla.
 *
 * - **No suma nada:** filas, totales y «N registros» son del servidor (criterio 1).
 * - **Sin costo no hay costo:** sin `cat.costo.consultar` no hay columna, total, orden ni filtro de costo o margen (criterio 2).
 * - **Solo lo propio:** quien tiene el permiso de alcance propio no ve ni manda el filtro de otra persona (criterio 3).
 * - **Un resultado, un filtro:** cada consulta lleva un número; cambiar un filtro invalida la que va en camino, y lo que ya
 *   se muestra queda atenuado hasta consultar de nuevo (criterio 4).
 */
@Component({
  selector: 'app-reporte',
  imports: [
    Aviso,
    Boton,
    Campo,
    EstadoVacio,
    Esqueleto,
    CampoFecha,
    PiePaginacion,
    Selector,
    SelectorDeFiltro,
    TablaReporte,
  ],
  template: `
    <section class="pagina" aria-labelledby="titulo-reporte">
      <header class="encabezado">
        <h2 id="titulo-reporte">{{ definicion()?.titulo ?? 'Reporte' }}</h2>
        <span class="acciones">
          <button uiBoton type="button" variante="fantasma" data-todos (click)="irALista()">
            Todos los reportes
          </button>
          @if (definicion()) {
            <span class="exportar" role="group" aria-label="Exportar">
              @for (f of formatos(); track f.valor) {
                <button
                  uiBoton
                  type="button"
                  [attr.data-exportar]="f.valor"
                  [disabled]="exportando()"
                  (click)="exportar(f.valor)"
                >
                  Exportar: {{ f.etiqueta }}
                </button>
              }
            </span>
            <button uiBoton type="button" data-mis-exportaciones (click)="verExportaciones()">
              Mis exportaciones
            </button>
          }
        </span>
      </header>

      @switch (estado()) {
        @case ('cargando') {
          <ui-esqueleto tipo="lineas" [cantidad]="4" texto="Cargando el reporte" />
        }
        @case ('no-disponible') {
          <ui-estado-vacio
            variante="error"
            titulo="Este reporte no está disponible"
            descripcion="No tienes permiso para verlo o su módulo está deshabilitado."
            data-no-disponible
          >
            <button uiBoton accion type="button" (click)="irALista()">Ver mis reportes</button>
          </ui-estado-vacio>
        }
        @case ('error') {
          <ui-aviso tono="peligro" data-error-lista>
            {{ errorLista() }}
            <button uiBoton type="button" (click)="cargarDefinicion()">Reintentar</button>
          </ui-aviso>
        }
        @default {
          <form class="filtros" (submit)="alEnviar($event)" aria-label="Filtros del reporte">
            @for (f of filtros(); track f.clave) {
              @switch (tipoDeControl(f)) {
                @case ('opciones') {
                  <app-selector-de-filtro
                    [reporte]="clave"
                    [filtro]="f.clave"
                    [etiqueta]="f.titulo"
                    [desde]="valorDe('desde')"
                    [hasta]="valorDe('hasta')"
                    [valor]="valorDe(f.clave)"
                    (valorChange)="poner(f.clave, $event)"
                  />
                }
                @case ('lista') {
                  <ui-selector
                    [etiqueta]="f.titulo"
                    [opciones]="opciones(f)"
                    [valor]="valorDe(f.clave)"
                    (valorChange)="poner(f.clave, $event ?? '')"
                  />
                }
                @case ('logico') {
                  <ui-selector
                    [etiqueta]="f.titulo"
                    [opciones]="opcionesLogicas"
                    [valor]="valorDe(f.clave)"
                    (valorChange)="poner(f.clave, $event ?? '')"
                  />
                }
                @case ('fecha') {
                  <!-- Diseño 2026-12 (pedido de Will): calendario y escritura; validar() revisa la fecha. -->
                  <app-campo-fecha
                    [etiqueta]="f.titulo + (f.obligatorio ? ' *' : '')"
                    [valor]="valorDe(f.clave)"
                    (valorChange)="poner(f.clave, $event)"
                  />
                }
                @default {
                  <ui-campo
                    [etiqueta]="f.titulo + (f.obligatorio ? ' *' : '')"
                    [marcador]="marcador(f)"
                    [valor]="valorDe(f.clave)"
                    (valorChange)="poner(f.clave, $event)"
                  />
                }
              }
            }
            @if (conPeriodo()) {
              <span class="atajos" role="group" aria-label="Periodos rápidos">
                @for (a of atajos; track a.valor) {
                  <button
                    uiBoton
                    type="button"
                    [attr.data-atajo]="a.valor"
                    (click)="atajo(a.valor)"
                  >
                    {{ a.etiqueta }}
                  </button>
                }
              </span>
            }
            @if (conFiltros()) {
              <!-- Diseño 2026-12 (pedido de Will): volver a «Todos» de un golpe; el periodo se queda. -->
              <button uiBoton type="button" data-quitar-filtros (click)="quitarFiltros()">
                Quitar filtros
              </button>
            }
            <button
              uiBoton
              type="submit"
              variante="primario"
              data-consultar
              [disabled]="cargando()"
            >
              Consultar
            </button>
          </form>

          @if (errorDeFiltros(); as e) {
            <ui-aviso tono="advertencia" data-error-filtros>{{ e }}</ui-aviso>
          }
          <p
            class="estado-filtros"
            role="status"
            aria-live="polite"
            [attr.data-vencido]="desactualizado() ? '' : null"
          >
            @if (desactualizado()) {
              Cambió un filtro: los datos de abajo son del filtro anterior. Pulse «Consultar».
            } @else if (cargando()) {
              Consultando…
            } @else if (respuesta(); as r) {
              Importes en {{ r.moneda }} · generado {{ generado(r) }}
            }
          </p>

          @if (error(); as e) {
            <ui-aviso tono="peligro" data-error>
              {{ e.mensaje }}
              @if (e.codigo === 'rep.periodo.excede_maximo' && e.cuerpo?.['exportable']) {
                <button uiBoton type="button" data-exportar-excedido (click)="exportar('xlsx')">
                  Exportar
                </button>
              }
              @if (e.clase !== 'permiso') {
                <button uiBoton type="button" data-reintentar (click)="reintentar()">
                  Reintentar
                </button>
              }
            </ui-aviso>
          }

          @if (cargando() && !respuesta()) {
            <ui-esqueleto tipo="filas" [cantidad]="6" texto="Consultando el reporte" />
          }

          @if (respuesta(); as r) {
            @for (a of r.avisos; track a.codigo) {
              <ui-aviso tono="informacion" data-aviso-servidor>{{ a.mensaje }}</ui-aviso>
            }
            @if (r.datos.length === 0) {
              <ui-estado-vacio
                variante="sin-resultados"
                [titulo]="vacio(r)"
                descripcion="Cambie el periodo o quite filtros."
                data-vacio
              >
                <button uiBoton accion type="button" (click)="alEnviar($event)">
                  Consultar de nuevo
                </button>
              </ui-estado-vacio>
            } @else {
              <app-tabla-reporte
                [etiqueta]="definicion()?.titulo ?? 'Reporte'"
                [columnas]="columnas()"
                [filas]="r.datos"
                [totales]="totales()"
                [total]="r.total"
                [paginaActual]="r.pagina"
                [tamano]="r.tamano"
                [orden]="orden()"
                [cargando]="cargando()"
                [atenuada]="desactualizado() || cargando()"
                [puedeAbrir]="puedeAbrir()"
                (ordenar)="ordenar($event)"
                (abrir)="abrirDocumento($event)"
                (pagina)="cambiarPagina($event)"
              />
              @if (otrosTotales().length > 0) {
                <dl class="otros-totales" data-otros-totales>
                  @for (t of otrosTotales(); track t.clave) {
                    <div>
                      <dt>{{ t.titulo }}</dt>
                      <dd>{{ t.valor }}</dd>
                    </div>
                  }
                </dl>
              }
              <app-pie-paginacion
                [pagina]="r.pagina"
                [total]="r.total"
                [tamano]="r.tamano"
                [cargando]="cargando()"
                elementos="registros"
                (ir)="irA($event)"
              />
            }
          }
        }
      }
    </section>
  `,
  styleUrl: './estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Reporte {
  private readonly api = inject(ReportesServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly ruta = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);

  protected clave = '';
  protected readonly atajos = ATAJOS;
  protected readonly opcionesLogicas: OpcionSelector[] = [
    { valor: '', etiqueta: 'Todos' },
    { valor: 'true', etiqueta: 'Sí' },
    { valor: 'false', etiqueta: 'No' },
  ];

  protected readonly estado = signal<'cargando' | 'listo' | 'no-disponible' | 'error'>('cargando');
  protected readonly errorLista = signal('');
  protected readonly definicion = signal<DefinicionDeReporte | null>(null);
  protected readonly borrador = signal<Filtros>({});
  protected readonly respuesta = signal<RespuestaDeReporte | null>(null);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly errorDeFiltros = signal<string | null>(null);
  protected readonly desactualizado = signal(false);
  protected readonly orden = signal<string | null>(null);
  protected readonly exportando = signal(false);

  /** Cada consulta lleva un número: solo la última puede mostrarse (criterio 4). */
  private numero = 0;
  /** Cambia con cada reporte y al salir: una exportación que llega después ya no es de lo que se ve. */
  private vista = 0;
  /** Los filtros con los que se pidió lo que se ve. Cambiar de página u orden usa estos, no el borrador. */
  private aplicado: Filtros = {};

  private readonly permisos = computed(() => this.sesion.permisos());
  private readonly conCosto = computed(() => tienePermiso(this.permisos(), PERMISO_DE_COSTO));
  protected readonly puedeAbrir = computed(() => puedeAbrirDocumento(this.permisos()));

  protected readonly filtros = computed<readonly FiltroDeDefinicion[]>(() => {
    const d = this.definicion();
    if (!d) return [];
    const vedados = filtrosDePersonaVedados(this.permisos());
    // Un identificador sin lista de opciones no se muestra: nadie lo escribe.
    const lista = d.filtros.filter(
      (f) => !vedados.has(f.clave) && (f.tipo !== 'id' || f.conOpciones === true),
    );
    return d.agrupaciones?.length && !lista.some((f) => f.clave === 'agrupar')
      ? [
          ...lista,
          {
            clave: 'agrupar',
            titulo: 'Agrupar por',
            tipo: 'lista',
            obligatorio: false,
            opciones: d.agrupaciones,
          },
        ]
      : lista;
  });
  protected readonly conPeriodo = computed(
    () =>
      this.filtros().some((f) => f.clave === 'desde') &&
      this.filtros().some((f) => f.clave === 'hasta'),
  );
  protected readonly formatos = computed(() =>
    // Solo los dos formatos que la pantalla sabe pedir: otro valor de `formatos` no ofrece un botón que diría «Hoja de cálculo» y pediría otra cosa.
    (this.definicion()?.formatos ?? [])
      .filter((v) => v === 'xlsx' || v === 'pdf')
      .map((v) => ({
        valor: v,
        etiqueta: v === 'pdf' ? 'PDF' : 'Hoja de cálculo',
      })),
  );

  /** Las columnas del servidor, sin las de costo ni margen si no hay permiso (criterio 2). */
  protected readonly columnas = computed(() =>
    (this.respuesta()?.columnas ?? []).filter((c) =>
      claveVisibleEn(this.clave, c.clave, this.conCosto()),
    ),
  );
  protected readonly totales = computed(() =>
    Object.fromEntries(
      Object.entries(this.respuesta()?.totales ?? {}).filter(([k]) =>
        claveVisibleEn(this.clave, k, this.conCosto()),
      ),
    ),
  );
  /** Totales que no son columna: su título y tipo vienen de la definición, sin deducirlos; el valor, del servidor. */
  protected readonly otrosTotales = computed(() => {
    const claves = new Set(this.columnas().map((c) => c.clave));
    const t = this.totales();
    return (this.definicion()?.totales ?? [])
      .filter((d) => d.clave !== 'redondeo' && !claves.has(d.clave) && d.clave in t)
      .filter((d) => claveVisibleEn(this.clave, d.clave, this.conCosto()))
      .map((d) => ({
        clave: d.clave,
        titulo: d.titulo,
        valor: formatearValor(d.tipo, t[d.clave]),
      }));
  });

  /** «Hoy» en la sucursal, como lo mandó `GET /rep` al abrir el reporte. */
  private hoy = '';

  constructor() {
    inject(DestroyRef).onDestroy(() => this.vista++);
    // Ir de un reporte a otro reutiliza esta pantalla: el cambio de `:reporte` la reinicia por completo.
    this.ruta.paramMap.pipe(takeUntilDestroyed()).subscribe((m) => {
      this.clave = m.get('reporte') ?? '';
      this.reiniciar();
    });
  }

  private reiniciar(): void {
    this.numero++;
    this.vista++;
    this.exportando.set(false);
    this.definicion.set(null);
    this.respuesta.set(null);
    this.error.set(null);
    this.errorDeFiltros.set(null);
    this.desactualizado.set(false);
    this.cargando.set(false);
    this.orden.set(null);
    this.borrador.set({});
    this.aplicado = {};
    void this.cargarDefinicion();
  }

  protected async cargarDefinicion(): Promise<void> {
    this.estado.set('cargando');
    const r = await this.api.listar();
    if (!r.ok) {
      this.errorLista.set(r.error.mensaje);
      this.estado.set('error');
      return;
    }
    const d = r.valor.datos.find((x) => x.reporte === this.clave);
    const sinMargen =
      REPORTES_DE_MARGEN.has(this.clave) && !tienePermiso(this.permisos(), PERMISO_DE_MARGEN);
    if (!d || sinMargen) {
      this.estado.set('no-disponible');
      return;
    }
    this.hoy = r.valor.hoy;
    this.definicion.set(d);
    this.estado.set('listo');
    this.iniciar();
  }

  /** Los filtros salen de la dirección (sin nombres de personas) y de los valores por omisión; con lo obligatorio, consulta. */
  private iniciar(): void {
    const q = this.ruta.snapshot.queryParamMap;
    const b: Filtros = {};
    for (const f of this.filtros()) b[f.clave] = q.get(f.clave) ?? '';
    if (this.conPeriodo() && !b['desde'] && !b['hasta'])
      Object.assign(b, periodoDe('hoy', this.hoy));
    // Antigüedad siempre lleva un tipo: `pagar` salvo que se pida `cobrar` y se pueda.
    if (
      this.clave === 'antiguedad' &&
      'tipo' in b &&
      !(b['tipo'] === 'cobrar' && this.puedeCobrar())
    )
      b['tipo'] = 'pagar';
    const agrupar = this.filtros().find((f) => f.clave === 'agrupar');
    if (agrupar && !b['agrupar']) b['agrupar'] = agrupar.opciones?.[0] ?? '';
    this.borrador.set(b);
    const orden = q.get('orden');
    if (orden && claveVisibleEn(this.clave, claveDeOrden(orden), this.conCosto()))
      this.orden.set(orden);
    const mal = this.validar();
    if (mal === null) void this.consultar();
    // Una dirección con filtros mal puestos lo dice; abrir en blanco no regaña por lo que falta.
    else if (q.keys.length > 0) this.errorDeFiltros.set(mal);
  }

  protected tipoDeControl(f: FiltroDeDefinicion): string {
    return f.conOpciones ? 'opciones' : f.tipo;
  }

  protected valorDe = (clave: string): string => this.borrador()[clave] ?? '';

  protected opciones(f: FiltroDeDefinicion): OpcionSelector[] {
    const propias = (f.opciones ?? [])
      // Antigüedad por cobrar exige `rep.caja.consultar`: sin él la opción no se ofrece (IT-473).
      .filter((v) => !(this.esTipoDeAntiguedad(f.clave) && v === 'cobrar' && !this.puedeCobrar()))
      .map((v) => ({ valor: v, etiqueta: etiquetaDe(v) }));
    return f.clave === 'agrupar' || this.esTipoDeAntiguedad(f.clave)
      ? propias
      : [{ valor: '', etiqueta: 'Todos' }, ...propias];
  }

  private esTipoDeAntiguedad(clave: string): boolean {
    return this.clave === 'antiguedad' && clave === 'tipo';
  }

  private puedeCobrar(): boolean {
    return puedeVerCobrar(this.permisos());
  }

  protected marcador(f: FiltroDeDefinicion): string {
    return f.tipo === 'fecha' ? 'AAAA-MM-DD' : '';
  }

  /** Cambiar un filtro invalida la consulta que va en camino y atenúa lo que se ve (criterio 4). */
  protected poner(clave: string, valor: string): void {
    if (this.borrador()[clave] === valor) return;
    this.borrador.update((b) => ({ ...b, [clave]: valor }));
    // H-1: una agrupación nueva puede no tener la columna ordenada; el orden se quita, no se manda (422).
    if (clave === 'agrupar') this.orden.set(null);
    this.errorDeFiltros.set(null);
    this.numero++;
    this.cargando.set(false);
    if (this.respuesta()) this.desactualizado.set(true);
  }

  /** Lo que no es filtro: el periodo, la fecha de corte y cómo se agrupa o de qué tipo es (siempre llevan valor). */
  private esFijo(clave: string): boolean {
    return (
      clave === 'desde' ||
      clave === 'hasta' ||
      clave === 'corte' ||
      clave === 'agrupar' ||
      this.esTipoDeAntiguedad(clave)
    );
  }

  /** Hay algún filtro con valor (sin contar periodo, corte, agrupación ni tipo). */
  protected readonly conFiltros = computed(() => {
    const b = this.borrador();
    return this.filtros().some((f) => !this.esFijo(f.clave) && (b[f.clave] ?? '').trim() !== '');
  });

  /** Diseño 2026-12: todos los filtros a «Todos» y consulta de nuevo con el mismo periodo. */
  protected quitarFiltros(): void {
    for (const f of this.filtros()) if (!this.esFijo(f.clave)) this.poner(f.clave, '');
    void this.consultar();
  }

  protected atajo(a: AtajoDePeriodo): void {
    const p = periodoDe(a, this.hoy);
    this.poner('desde', p.desde);
    this.poner('hasta', p.hasta);
  }

  protected alEnviar(e: Event): void {
    e.preventDefault();
    void this.consultar();
  }

  /** Lo que falta o está mal en los filtros, en palabras; `null` si se puede consultar. */
  private validar(): string | null {
    const b = this.borrador();
    const faltan = this.filtros().filter((f) => f.obligatorio && !(b[f.clave] ?? '').trim());
    if (faltan.length) return `Falta: ${faltan.map((f) => f.titulo).join(', ')}.`;
    for (const f of this.filtros()) {
      const v = (b[f.clave] ?? '').trim();
      if (!v) continue;
      if (f.tipo === 'fecha' && aFechaIso(v) === null)
        return `«${f.titulo}» debe ser una fecha AAAA-MM-DD.`;
      if (f.tipo === 'entero' && !/^\d+$/.test(v))
        return `«${f.titulo}» debe ser un número entero.`;
    }
    const corte = (b['corte'] ?? '').trim();
    if (this.clave === 'antiguedad' && corte && this.hoy && corte.slice(0, 10) > this.hoy)
      return 'La fecha de corte no puede ser futura.';
    if (this.clave === 'antiguedad' && b['tipo'] === 'cobrar' && !this.puedeCobrar())
      return 'No tienes permiso para la antigüedad por cobrar.';
    if (REPORTES_DE_TRASPASOS.has(this.clave) && this.hoy) {
      for (const k of ['desde', 'hasta']) {
        const v = (b[k] ?? '').trim();
        if (v && v > this.hoy) return 'La fecha del periodo no puede ser futura.';
      }
    }
    if (b['desde'] && b['hasta'] && b['desde'] > b['hasta'])
      return 'La fecha final es anterior a la inicial.';
    return null;
  }

  /** Solo los filtros con valor y visibles: lo vedado por permiso nunca viaja. */
  private construir(): Filtros {
    const b = this.borrador();
    const f: Filtros = {};
    for (const x of this.filtros()) {
      const v = (b[x.clave] ?? '').trim();
      if (v) f[x.clave] = v;
    }
    return f;
  }

  protected async consultar(): Promise<void> {
    const mal = this.validar();
    this.errorDeFiltros.set(mal);
    if (mal) return;
    this.aplicado = this.construir();
    void this.router.navigate([], {
      relativeTo: this.ruta,
      queryParams: {
        ...this.aplicado,
        ...(this.ordenPedido() ? { orden: this.ordenPedido() } : {}),
      },
      replaceUrl: true,
    });
    await this.pedir(1);
  }

  protected irALista(): void {
    void this.router.navigateByUrl('/reportes');
  }

  protected reintentar(): void {
    void (this.respuesta() || this.error()
      ? this.pedir(this.respuesta()?.pagina ?? 1)
      : this.consultar());
  }

  private ordenPedido(): string | null {
    const o = this.orden();
    return o && claveVisibleEn(this.clave, claveDeOrden(o), this.conCosto()) ? o : null;
  }

  private async pedir(pagina: number): Promise<void> {
    const mia = ++this.numero;
    this.cargando.set(true);
    this.error.set(null);
    this.desactualizado.set(false);
    const r = await this.api.consultar({
      reporte: this.clave,
      filtros: this.aplicado,
      orden: this.ordenPedido(),
      pagina,
      tamano: POR_PAGINA,
    });
    // Un resultado que ya no corresponde al filtro de la pantalla no se muestra (criterio 4).
    if (mia !== this.numero) return;
    this.cargando.set(false);
    if (r.ok) {
      this.respuesta.set(r.valor);
    } else {
      // Nunca una cifra vieja ni un cero por un error.
      this.respuesta.set(null);
      this.error.set(r.error);
    }
  }

  protected ordenar(clave: string): void {
    if (!claveVisibleEn(this.clave, clave, this.conCosto())) return;
    const o = this.orden();
    this.orden.set(o === clave ? `-${clave}` : o === `-${clave}` ? null : clave);
    void this.pedir(1);
  }

  protected irA(pagina: number): void {
    void this.pedir(pagina);
  }

  protected cambiarPagina(delta: -1 | 1): void {
    const r = this.respuesta();
    if (!r || this.cargando()) return;
    const paginas = Math.max(1, Math.ceil(r.total / r.tamano));
    const destino = r.pagina + delta;
    if (destino >= 1 && destino <= paginas) void this.pedir(destino);
  }

  protected vacio(r: RespuestaDeReporte): string {
    return r.periodo
      ? `No hay movimientos del ${periodoEnPalabras(r.periodo.desde, r.periodo.hasta)}.`
      : 'No hay registros con estos filtros.';
  }

  protected generado(r: RespuestaDeReporte): string {
    return formatearValor('fechaHora', r.generadoEn);
  }

  protected async exportar(formato: FormatoDeExportacion): Promise<void> {
    const mal = this.validar();
    this.errorDeFiltros.set(mal);
    if (mal || this.exportando()) return;
    this.exportando.set(true);
    const mia = this.vista;
    const clave = this.clave;
    const titulo = this.definicion()?.titulo ?? clave;
    // H-2: el archivo se pide como la consulta (sin página ni tamaño) y con el mismo orden.
    const orden = this.ordenPedido();
    const r = await this.api.exportar(
      clave,
      orden ? { ...this.construir(), orden } : this.construir(),
      formato,
    );
    const vigente = mia === this.vista;
    if (vigente) this.exportando.set(false);
    if (!r.ok) {
      if (vigente) this.error.set(r.error);
      else this.notificaciones.mostrar(`No se pudo exportar «${titulo}»: ${r.error.mensaje}`);
      return;
    }
    if (vigente) this.error.set(null);
    if (r.valor.tipo === 'archivo') {
      descargarArchivo(r.valor.archivo, r.valor.nombre);
      this.notificaciones.mostrar(
        vigente ? `Se descargó ${r.valor.nombre}` : `Se descargó ${r.valor.nombre}, de «${titulo}»`,
      );
    } else if (vigente) {
      this.notificaciones.mostrar('Se está preparando. Lo encuentra en «Mis exportaciones».');
      this.verExportaciones();
    } else {
      this.notificaciones.mostrar(
        `«${titulo}» se está preparando. Lo encuentra en «Mis exportaciones».`,
      );
    }
  }

  protected verExportaciones(): void {
    this.superposicion.abrirPanel(ExportacionesPanel, {
      titulo: 'Mis exportaciones',
      ancho: 'amplio',
    });
  }

  protected async abrirDocumento(f: FilaDeReporte): Promise<void> {
    if (!this.puedeAbrir() || !f.documentoId) return;
    const { DocumentoDetalle } = await import('../ventas/documentos');
    this.superposicion.abrirPanel(DocumentoDetalle, {
      titulo: 'Documento',
      datos: { id: f.documentoId },
      ancho: 'amplio',
    });
  }
}
