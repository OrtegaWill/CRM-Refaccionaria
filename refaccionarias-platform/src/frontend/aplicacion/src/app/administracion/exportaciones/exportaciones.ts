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
import { SesionServicio, formatearFechaHora, tienePermiso } from '@nucleo';
import { AdministracionServicio } from '@nucleo/administracion';
import type { ErrorDeApi } from '@nucleo/comun/llamar-api';
import { ReportesServicio } from '@nucleo/reportes';
import type { EstadoDeExportacion } from '@nucleo/reportes';
import { Aviso, Boton, EstadoVacio, Insignia } from '@ui';
import type { TonoInsignia } from '@ui';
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
import { esFecha } from '../../inventarios/comun-inv';
import { CampoFecha, validarPeriodo } from '../compartido/campo-fecha';
import { PERMISO_EXPORTACIONES } from '../compartido/permisos';
import { PiePaginacion } from '../compartido/pie-paginacion';
import {
  ExportacionDeLaEmpresa,
  ExportacionesDeLaEmpresaServicio,
  FiltrosDeExportaciones,
} from './exportaciones.servicio';

/** El periodo con el que abre: los últimos 31 días, contando hoy. */
export const DIAS_INICIALES = 31;
/** El servidor no lee un periodo de más días (IT-892). */
export const DIAS_MAXIMOS = 366;

export const ETIQUETA_DE_ESTADO: Readonly<Record<EstadoDeExportacion, string>> = {
  pendiente: 'En espera',
  procesando: 'Preparándose',
  lista: 'Lista',
  fallida: 'Falló',
  caducada: 'Caducó',
};
const TONO: Readonly<Record<EstadoDeExportacion, TonoInsignia>> = {
  pendiente: 'neutra',
  procesando: 'informacion',
  lista: 'correcto',
  fallida: 'peligro',
  caducada: 'neutra',
};
const FORMATO: Readonly<Record<string, string>> = { xlsx: 'Hoja de cálculo', pdf: 'PDF' };
/** Nunca se muestra un identificador: sin el nombre, un texto neutro. */
export const SIN_NOMBRE = { usuario: 'Usuario no disponible', sucursal: 'Sucursal no disponible' };

const dosDigitos = (n: number) => String(n).padStart(2, '0');
/** `AAAA-MM-DD` de un día local. */
export function aFecha(d: Date): string {
  return `${d.getFullYear()}-${dosDigitos(d.getMonth() + 1)}-${dosDigitos(d.getDate())}`;
}
function diasEntre(desde: string, hasta: string): number {
  const [a, b] = [desde, hasta].map((t) => {
    const [y, m, d] = t.split('-').map(Number);
    return Date.UTC(y, m - 1, d);
  });
  return Math.round((b - a) / 86_400_000) + 1;
}

const VACIOS: FiltrosDeExportaciones = {
  desde: '',
  hasta: '',
  usuario: '',
  sucursal: '',
  estado: '',
  reporte: '',
};

/**
 * Administración > Exportaciones (IT-892; SPEC-REP-001 §6.1 punto 4): las exportaciones de reportes de toda la empresa, solo en
 * las sucursales donde se tiene `rep.exportaciones.administrar`. **Solo se ven**: no hay descarga, ni se muestran los filtros
 * con que se pidieron. Cada filtro tiene «Todos» y «Quitar filtros» vuelve a la lista sin filtrar. Los nombres de personas y
 * sucursales salen de Administración; sin ellos se muestra un texto neutro, nunca el identificador.
 */
@Component({
  selector: 'app-exportaciones-de-la-empresa',
  imports: [
    AjusteFilas,
    Aviso,
    Boton,
    CampoFecha,
    EstadoVacio,
    InterruptorFilas,
    Insignia,
    PiePaginacion,
    Selector,
    Tabla,
  ],
  template: `
    <section class="pagina" aria-labelledby="titulo-exportaciones">
      <header class="encabezado">
        <h2 id="titulo-exportaciones">Exportaciones</h2>
      </header>

      @if (sinPermiso()) {
        <ui-estado-vacio
          variante="error"
          titulo="No tienes permiso para ver las exportaciones de la empresa"
        >
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        <form class="herramientas" novalidate (submit)="consultar($event)">
          <app-campo-fecha etiqueta="Desde (AAAA-MM-DD)" [(valor)]="desde" [error]="errorDesde()" />
          <app-campo-fecha etiqueta="Hasta (AAAA-MM-DD)" [(valor)]="hasta" [error]="errorHasta()" />
          <ui-selector
            etiqueta="Usuario"
            marcador="Todos"
            [opciones]="opcionesUsuario()"
            [buscable]="true"
            [valor]="usuario()"
            (valorChange)="usuario.set($event ?? '')"
          />
          <ui-selector
            etiqueta="Sucursal"
            marcador="Todas"
            [opciones]="opcionesSucursal()"
            [valor]="sucursal()"
            (valorChange)="sucursal.set($event ?? '')"
          />
          <ui-selector
            etiqueta="Estado"
            marcador="Todos"
            [opciones]="opcionesEstado"
            [valor]="estado()"
            (valorChange)="estado.set($event ?? '')"
          />
          <ui-selector
            etiqueta="Reporte"
            marcador="Todos"
            [opciones]="opcionesReporte()"
            [buscable]="true"
            [valor]="reporte()"
            (valorChange)="reporte.set($event ?? '')"
          />
          @if (conFiltros()) {
            <button uiBoton type="button" data-quitar-filtros (click)="quitarFiltros()">
              Quitar filtros
            </button>
          }
          <button uiBoton type="submit" variante="primario" data-consultar [disabled]="cargando()">
            Consultar
          </button>
          <ui-interruptor-filas />
        </form>
        <p class="ayuda">
          Solo se ven: el archivo lo descarga quien lo pidió. Sin fechas se ven todas; con fechas,
          de
          {{ diasMaximos }} días como máximo.
        </p>

        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            <button uiBoton type="button" (click)="cargar()">Reintentar</button>
          </ui-aviso>
        }

        <div class="contenedor-tabla ajustada" uiAjusteFilas>
          <ui-tabla
            [ajustar]="filas.ajustar()"
            [desplazar]="!filas.ajustar()"
            etiqueta="Exportaciones de la empresa"
            [columnas]="columnas()"
            [filas]="datos()"
            [claveFila]="claveFila"
            [cargando]="cargando()"
            tituloVacio="No hay exportaciones con esos filtros"
            descripcionVacio="Cambia el periodo o quita filtros."
            varianteVacio="sin-resultados"
            accionVacio="Consultar de nuevo"
            (accionVacioElegida)="consultar()"
          />
        </div>
        <app-pie-paginacion
          [pagina]="pagina()"
          [total]="total()"
          [tamano]="filas.tamano()"
          [cargando]="cargando()"
          elementos="exportaciones"
          (ir)="irA($event)"
        />
      }
      <ng-template #celdaEstado let-e>
        <ui-insignia [tono]="tono(e.estado)" [texto]="etiquetaDeEstado(e.estado)" />
      </ng-template>
    </section>
  `,
  styleUrls: ['../compartido/estilos.css', '../compartido/estilos-control.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ExportacionesDeLaEmpresa {
  private readonly api = inject(ExportacionesDeLaEmpresaServicio);
  private readonly administracion = inject(AdministracionServicio);
  private readonly reportes = inject(ReportesServicio);
  private readonly router = inject(Router);
  private readonly sesion = inject(SesionServicio);

  protected readonly diasMaximos = DIAS_MAXIMOS;
  protected readonly filas = inject(FilasServicio);
  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISO_EXPORTACIONES),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());

  protected readonly desde = signal(
    aFecha(new Date(Date.now() - (DIAS_INICIALES - 1) * 86_400_000)),
  );
  protected readonly hasta = signal(aFecha(new Date()));
  protected readonly usuario = signal('');
  protected readonly sucursal = signal('');
  protected readonly estado = signal('');
  protected readonly reporte = signal('');

  private readonly periodo = computed(() => validarPeriodo(this.desde(), this.hasta()));
  /** Una sola fecha del par no se puede pedir: las dos o ninguna («Todos»). */
  private readonly falta = computed(() => {
    const d = this.desde().trim();
    const h = this.hasta().trim();
    return d && !h ? 'hasta' : h && !d ? 'desde' : null;
  });
  private readonly excede = computed(() => {
    const d = this.desde().trim();
    const h = this.hasta().trim();
    return esFecha(d) && esFecha(h) && h >= d && diasEntre(d, h) > DIAS_MAXIMOS;
  });
  protected readonly errorDesde = computed(
    () =>
      this.periodo().desde ??
      (this.falta() === 'desde' ? 'Escribe también esta fecha, o borra las dos.' : null),
  );
  protected readonly errorHasta = computed(
    () =>
      this.periodo().hasta ??
      (this.falta() === 'hasta'
        ? 'Escribe también esta fecha, o borra las dos.'
        : this.excede()
          ? `El periodo pasa de ${DIAS_MAXIMOS} días. Acórtalo o borra las dos fechas.`
          : null),
  );
  private readonly periodoValido = computed(
    () => this.periodo().valido && this.falta() === null && !this.excede(),
  );

  protected readonly conFiltros = computed(
    () =>
      !!(
        this.desde().trim() ||
        this.hasta().trim() ||
        this.usuario() ||
        this.sucursal() ||
        this.estado() ||
        this.reporte()
      ),
  );

  private readonly usuarios = signal<ReadonlyMap<string, string>>(new Map());
  private readonly sucursales = signal<ReadonlyMap<string, string>>(new Map());
  private readonly titulos = signal<ReadonlyMap<string, string>>(new Map());

  protected readonly opcionesUsuario = computed<OpcionSelector[]>(() => [
    { valor: '', etiqueta: 'Todos' },
    ...[...this.usuarios()].map(([valor, etiqueta]) => ({ valor, etiqueta })),
  ]);
  protected readonly opcionesSucursal = computed<OpcionSelector[]>(() => [
    { valor: '', etiqueta: 'Todas' },
    ...[...this.sucursales()].map(([valor, etiqueta]) => ({ valor, etiqueta })),
  ]);
  protected readonly opcionesEstado: OpcionSelector[] = [
    { valor: '', etiqueta: 'Todos' },
    ...(Object.entries(ETIQUETA_DE_ESTADO) as [EstadoDeExportacion, string][]).map(
      ([valor, etiqueta]) => ({ valor, etiqueta }),
    ),
  ];
  protected readonly opcionesReporte = computed<OpcionSelector[]>(() => [
    { valor: '', etiqueta: 'Todos' },
    ...[...this.titulos()]
      .map(([valor, etiqueta]) => ({ valor, etiqueta }))
      .sort((a, b) => a.etiqueta.localeCompare(b.etiqueta, 'es')),
  ]);

  protected readonly datos = signal<readonly ExportacionDeLaEmpresa[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);

  private readonly celdaEstado =
    viewChild<TemplateRef<{ $implicit: ExportacionDeLaEmpresa }>>('celdaEstado');
  protected readonly columnas = computed<ColumnaTabla<ExportacionDeLaEmpresa>[]>(() => {
    const usuarios = this.usuarios();
    const sucursales = this.sucursales();
    return [
      {
        clave: 'solicitadoEn',
        encabezado: 'Solicitada',
        valor: (e) => formatearFechaHora(e.solicitadoEn),
        peso: 2,
      },
      {
        clave: 'usuario',
        encabezado: 'Usuario',
        valor: (e) => usuarios.get(e.solicitoId) ?? SIN_NOMBRE.usuario,
        peso: 2,
      },
      {
        clave: 'sucursal',
        encabezado: 'Sucursal',
        valor: (e) => sucursales.get(e.sucursalId) ?? SIN_NOMBRE.sucursal,
        peso: 2,
      },
      { clave: 'titulo', encabezado: 'Reporte', peso: 3 },
      { clave: 'formato', encabezado: 'Formato', valor: (e) => FORMATO[e.formato] ?? e.formato },
      { clave: 'estado', encabezado: 'Estado', plantilla: this.celdaEstado() },
      {
        clave: 'venceEn',
        encabezado: 'Vence',
        valor: (e) => (e.venceEn ? formatearFechaHora(e.venceEn) : '—'),
        peso: 2,
      },
    ];
  });
  protected readonly claveFila = (e: ExportacionDeLaEmpresa) => e.id;
  protected readonly tono = (e: EstadoDeExportacion) => TONO[e];
  protected readonly etiquetaDeEstado = (e: EstadoDeExportacion) => ETIQUETA_DE_ESTADO[e];

  private consulta = 0;
  /** Los filtros de la última consulta: la paginación no usa lo que se está escribiendo. */
  private vigente: FiltrosDeExportaciones | null = null;

  constructor() {
    recargarAlCambiarTamano(() => {
      if (!this.puedeVer() || this.vigente === null) return;
      this.pagina.set(1);
      void this.cargar();
    });
    effect(() => {
      if (!this.puedeVer()) return;
      untracked(() => {
        if (this.vigente === null) this.consultar();
        void this.cargarNombres();
      });
    });
  }

  /** Personas, sucursales y títulos de reporte para los combos y las columnas. Si alguna falla, queda el texto neutro. */
  private async cargarNombres(): Promise<void> {
    const [u, s, r] = await Promise.all([
      this.administracion.listarUsuarios({ pagina: 1, tamano: 200, estado: null }),
      this.administracion.listarSucursales({ pagina: 1, tamano: 200 }),
      this.reportes.listar(),
    ]);
    if (u.ok) this.usuarios.set(new Map(u.valor.datos.map((x) => [x.id, x.nombre])));
    if (s.ok) this.sucursales.set(new Map(s.valor.datos.map((x) => [x.id, x.nombre])));
    if (r.ok) this.titulos.set(new Map(r.valor.datos.map((x) => [x.reporte, x.titulo])));
  }

  /** Todos los filtros a «Todos», también el periodo, y consulta de nuevo: se ve la lista sin filtrar. */
  protected quitarFiltros(): void {
    this.desde.set('');
    this.hasta.set('');
    this.usuario.set('');
    this.sucursal.set('');
    this.estado.set('');
    this.reporte.set('');
    this.consultar();
  }

  protected consultar(evento?: Event): void {
    evento?.preventDefault();
    if (!this.periodoValido()) return;
    this.vigente = {
      ...VACIOS,
      desde: this.desde().trim(),
      hasta: this.hasta().trim(),
      usuario: this.usuario(),
      sucursal: this.sucursal(),
      estado: this.estado(),
      reporte: this.reporte(),
    };
    this.pagina.set(1);
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    const f = this.vigente;
    if (!f) return;
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.listar(f, this.pagina(), this.filas.tamano());
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (r.ok) {
      this.datos.set(r.valor.datos);
      this.total.set(r.valor.total);
    } else {
      this.datos.set([]);
      this.total.set(0);
      this.error.set(r.error);
    }
  }

  protected irA(pagina: number): void {
    if (pagina < 1 || pagina === this.pagina()) return;
    this.pagina.set(pagina);
    void this.cargar();
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
