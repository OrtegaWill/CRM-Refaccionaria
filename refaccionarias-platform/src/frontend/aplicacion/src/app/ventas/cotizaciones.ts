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
import { CampoFecha, validarPeriodo } from '../administracion/compartido/campo-fecha';
import { DOCUMENT } from '@angular/common';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { firstValueFrom, map } from 'rxjs';
import { ENTORNO, SesionServicio, moduloAdmitido, tienePermiso } from '@nucleo';
import { formatearCantidad } from '@nucleo/comun/decimal';
import { formatearImporte } from '@nucleo/comun/importe';
import { IntentoLogico } from '@nucleo/idempotencia/idempotencia';
import { CotizacionesServicio } from '@nucleo/ventas';
import type {
  Cotizacion,
  ElementoDeCotizacion,
  ErrorDeApi,
  EstadoDeCotizacion,
} from '@nucleo/ventas';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  Insignia,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { Selector } from '@ui/pesados';
import { TercerosServicio } from '@nucleo/terceros';
import { PERMISOS_CRM } from '../crm/permisos';
import type { DatosDelPanelDeRegistro } from '../crm/panel-registro';
import { MENSAJE_SIN_MOTIVOS } from '../compras/comun-com';
import { ListaInv } from '../inventarios/lista-inv';
import { mostrarFecha } from '../ter-cat/comun';
import { SelectorTercero } from '../compras/selector-tercero';
import { descargarPdfDeCotizacion } from './cotizacion-flujo';
import { MotivosDeVenta } from './operacion-de-dinero';
import { PERMISOS_VEN } from './permisos';
import { PERMISOS_TER } from '../ter-cat/permisos';

/** El tipo del catálogo `motivos` con el que se cierra una cotización como perdida (SPEC-VEN-002 §5.1). */
export const TIPO_DE_MOTIVO_PERDIDA = 'perdidaCotizacion';

type FiltroDeEstado = '' | EstadoDeCotizacion;
/** Con «Todas» al principio para poder quitar el filtro después de elegir un estado (pedido de Will, 2026-12). */
const ESTADOS: readonly { valor: FiltroDeEstado; etiqueta: string }[] = [
  { valor: '', etiqueta: 'Todas' },
  { valor: 'abierta', etiqueta: 'Abiertas' },
  { valor: 'vencida', etiqueta: 'Vencidas' },
  { valor: 'convertida', etiqueta: 'Convertidas' },
  { valor: 'perdida', etiqueta: 'Perdidas' },
];
const TEXTO_DE_ESTADO: Readonly<Record<EstadoDeCotizacion, string>> = {
  abierta: 'Abierta',
  vencida: 'Vencida',
  convertida: 'Convertida',
  perdida: 'Perdida',
};
const TONO_DE_ESTADO = {
  abierta: 'correcto',
  vencida: 'advertencia',
  convertida: 'informacion',
  perdida: 'neutra',
} as const;

/** El detalle de una cotización: lo que copió el servidor al cotizar. Con sus acciones según estado y permisos. */
@Component({
  selector: 'app-cotizacion-detalle',
  imports: [Aviso, Boton, Campo, Insignia, Selector],
  template: `
    <div class="formulario">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-detalle>{{ e.mensaje }}</ui-aviso>
      }
      @if (cot(); as c) {
        <p class="fila-acciones">
          <ui-insignia [tono]="tono(c.estado)" [texto]="texto(c.estado)" data-estado />
          <span data-vigencia>Vigente hasta {{ c.vigenteHasta }}</span>
        </p>
        <dl class="resumen">
          <dt>Folio</dt>
          <dd data-folio>{{ c.folio }}</dd>
          <dt>Cliente</dt>
          <dd>{{ c.cliente.nombre }}</dd>
          @if (unidad(); as u) {
            <dt>Unidad del cliente</dt>
            <dd data-unidad-detalle>{{ u }}</dd>
          }
          @if (c.contextoDeBusqueda; as x) {
            <dt>Contexto de la búsqueda</dt>
            <dd data-contexto-detalle>{{ x.texto }}</dd>
          }
          <dt>Creada por</dt>
          <dd>{{ c.creadaPor.nombre }} · {{ fecha(c.creadaEn) }}</dd>
        </dl>
        <table class="tabla-simple" data-lineas-detalle>
          <caption class="texto">
            Líneas de la cotización
          </caption>
          <thead>
            <tr>
              <th scope="col">Producto</th>
              <th scope="col" class="cifra">Cantidad</th>
              <th scope="col" class="cifra">Pendiente</th>
              <th scope="col" class="cifra">Importe</th>
            </tr>
          </thead>
          <tbody>
            @for (l of c.lineas; track l.id) {
              <tr>
                <td>
                  <code>{{ l.codigo }}</code> {{ l.descripcion }}
                  @if (l.origenPrecio === 'sucursal') {
                    <span data-origen-precio>Precio de sucursal</span>
                  }
                </td>
                <td class="cifra">{{ cantidad(l.cantidad) }} {{ l.unidad.clave }}</td>
                <td class="cifra">{{ cantidad(l.pendiente) }}</td>
                <td class="cifra">{{ importe(c, l.importe) }}</td>
              </tr>
            }
          </tbody>
        </table>
        <dl class="resumen">
          <dt>Subtotal</dt>
          <dd>{{ importe(c, c.subtotal) }}</dd>
          <dt>Impuestos</dt>
          <dd>{{ importe(c, c.impuestos) }}</dd>
          <dt>Total</dt>
          <dd data-total-cotizacion>{{ importe(c, c.total) }}</dd>
        </dl>
        @if (c.conversiones.length > 0) {
          <p class="texto" data-conversiones>
            Ventas hechas con ella:
            @for (v of c.conversiones; track v.documentoId) {
              <code>{{ v.folio }}</code>
              {{ ' ' }}
            }
          </p>
        }
        @if (c.perdida; as p) {
          <p class="texto" data-perdida>
            Perdida: {{ p.motivo.descripcion }}
            @if (p.comentario) {
              · {{ p.comentario }}
            }
          </p>
        }
        @if (perdiendo()) {
          @if (motivos.error(); as e) {
            <ui-aviso tono="peligro" data-error-motivos>{{ e.mensaje }}</ui-aviso>
          } @else if (motivos.sinMotivos()) {
            <ui-aviso tono="advertencia" data-sin-motivos>{{ sinMotivos }}</ui-aviso>
          }
          <ui-selector
            etiqueta="Motivo por el que se pierde"
            marcador="Elige un motivo"
            [opciones]="opcionesDeMotivo()"
            [error]="errorMotivo()"
            [(valor)]="motivoId"
          />
          <ui-campo etiqueta="Comentario (opcional, hasta 300 letras)" [(valor)]="comentario" />
          <div class="acciones">
            <button uiBoton type="button" variante="fantasma" (click)="perdiendo.set(false)">
              No marcarla
            </button>
            <button
              uiBoton
              type="button"
              variante="destructivo"
              data-confirmar-perdida
              [disabled]="motivos.sinMotivos() || enviando()"
              (click)="perder(c)"
            >
              Marcar como perdida
            </button>
          </div>
        } @else {
          <div class="acciones">
            @if (puedePdf()) {
              <button uiBoton type="button" data-pdf (click)="pdf(c)">Descargar PDF</button>
            }
            @if (puedeSeguimiento()) {
              <button uiBoton type="button" data-seguimiento (click)="seguimiento(c)">
                Registrar seguimiento
              </button>
            }
            @if (puedeEditar(c)) {
              <button uiBoton type="button" data-editar (click)="irA('editarCotizacion', c)">
                Editar
              </button>
            }
            @if (puedeConvertir(c)) {
              <button
                uiBoton
                type="button"
                variante="primario"
                data-convertir
                (click)="irA('cotizacion', c)"
              >
                Convertir en venta
              </button>
            }
            @if (puedePerder(c)) {
              <button uiBoton type="button" data-perder (click)="perdiendo.set(true)">
                Marcar como perdida
              </button>
            }
          </div>
        }
      }
    </div>
  `,
  styleUrls: [
    '../ter-cat/estilos.css',
    './estilos.css',
    '../../../../bibliotecas/ui/panel/panel-detalle.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CotizacionDetalle {
  private readonly datos = inject(DATOS_SUPERPOSICION) as { id: string };
  private readonly ref = inject<RefSuperposicion<unknown>>(RefSuperposicion, { optional: true });
  private readonly api = inject(CotizacionesServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly router = inject(Router);
  private readonly documento = inject(DOCUMENT);
  private readonly intento = new IntentoLogico();
  protected readonly cot = signal<Cotizacion | null>(null);
  private readonly terceros = inject(TercerosServicio);
  /** Cómo se identifica la unidad guardada; sin permiso de consultar terceros no se pide. */
  protected readonly unidad = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly perdiendo = signal(false);
  protected readonly enviando = signal(false);
  protected readonly motivoId = signal<string | null>(null);
  protected readonly comentario = signal('');
  protected readonly errorMotivo = signal<string | null>(null);
  protected readonly motivos = new MotivosDeVenta(
    (t) => this.api.listarMotivos(t),
    TIPO_DE_MOTIVO_PERDIDA,
  );
  protected readonly sinMotivos = MENSAJE_SIN_MOTIVOS;
  protected readonly opcionesDeMotivo = computed(() =>
    this.motivos.lista().map((m) => ({ valor: m.id, etiqueta: m.descripcion || m.clave })),
  );
  protected readonly cantidad = formatearCantidad;
  protected readonly fecha = mostrarFecha;
  protected readonly texto = (e: EstadoDeCotizacion) => TEXTO_DE_ESTADO[e];
  protected readonly tono = (e: EstadoDeCotizacion) => TONO_DE_ESTADO[e];

  constructor() {
    void this.cargar();
  }

  private tiene(permiso: string): boolean {
    return tienePermiso(this.sesion.permisos(), permiso);
  }
  private readonly crmEncendido = inject(ENTORNO).banderas?.crm === true;
  private readonly superposicion = inject(SuperposicionServicio);
  /** IT-061: «Registrar seguimiento» solo con la bandera `crm`, el permiso de registrar y el módulo admitido en esta PC. */
  protected puedeSeguimiento(): boolean {
    return (
      this.crmEncendido &&
      this.tiene(PERMISOS_CRM.registrar) &&
      moduloAdmitido(this.sesion.modulosDeLaPc(), 'crm')
    );
  }
  /** Abre el panel de registro con el cliente y la cotización ya puestos (SPEC-CRM-001 §6.1, punto 10). */
  protected async seguimiento(c: Cotizacion): Promise<void> {
    const { PanelDeRegistro } = await import('../crm/panel-registro');
    // Un solo panel a la vez: el de la cotización se cierra y el de registro toma su lugar.
    this.ref?.cerrar();
    const ref = this.superposicion.abrirPanel<unknown, DatosDelPanelDeRegistro>(PanelDeRegistro, {
      titulo: 'Registrar seguimiento',
      datos: {
        tercero: { id: c.cliente.id, nombre: c.cliente.nombre },
        relacionado: { tipo: 'ven.cotizacion', id: c.id, folio: c.folio },
      },
    });
    await firstValueFrom(ref.cerrado);
  }
  protected puedePdf(): boolean {
    return this.tiene(PERMISOS_VEN.cotizar);
  }
  protected puedeEditar(c: Cotizacion): boolean {
    return (
      c.estado === 'abierta' && c.conversiones.length === 0 && this.tiene(PERMISOS_VEN.cotizar)
    );
  }
  protected puedeConvertir(c: Cotizacion): boolean {
    return (c.estado === 'abierta' || c.estado === 'vencida') && this.tiene(PERMISOS_VEN.vender);
  }
  protected puedePerder(c: Cotizacion): boolean {
    return (c.estado === 'abierta' || c.estado === 'vencida') && this.tiene(PERMISOS_VEN.cotizar);
  }

  protected async cargar(): Promise<void> {
    const r = await this.api.obtener(this.datos.id);
    if (r.ok) {
      this.cot.set(r.valor);
      this.error.set(null);
      await this.cargarUnidad(r.valor);
    } else this.error.set(r.error);
  }

  private async cargarUnidad(c: Cotizacion): Promise<void> {
    if (!c.unidadId || !this.tiene(PERMISOS_TER.consultar)) return;
    const r = await this.terceros.obtenerUnidad(c.unidadId);
    this.unidad.set(r.ok ? r.valor.identificador : 'No se pudo consultar la unidad');
  }

  protected importe(c: Cotizacion, n: number): string {
    return formatearImporte(n, c.moneda);
  }

  /** Editar y convertir se hacen en el mostrador: allí está el ticket, y allí se avisa antes de convertir. */
  protected irA(parametro: 'cotizacion' | 'editarCotizacion', c: Cotizacion): void {
    this.ref?.cerrar();
    void this.router.navigate(['/venta'], { queryParams: { [parametro]: c.id } });
  }

  protected async pdf(c: Cotizacion): Promise<void> {
    this.error.set(await descargarPdfDeCotizacion(this.api, c.id, c.folio, this.documento));
  }

  protected async perder(c: Cotizacion): Promise<void> {
    const motivoId = this.motivoId();
    if (!motivoId) {
      this.errorMotivo.set('Elige el motivo por el que se pierde la cotización.');
      return;
    }
    this.errorMotivo.set(null);
    this.enviando.set(true);
    const texto = this.comentario().trim();
    const cuerpo = {
      motivoId,
      ...(texto ? { comentario: texto.slice(0, 300) } : {}),
      version: c.version,
    };
    const r = await this.intento.ejecutar(cuerpo, (k) => this.api.perder(c.id, cuerpo, k));
    this.enviando.set(false);
    if (r.ok) {
      this.cot.set(r.valor);
      this.perdiendo.set(false);
      this.error.set(null);
    } else {
      this.error.set(r.error);
      if (r.error.recargar || r.error.codigo === 'core.version_obsoleta') await this.cargar();
    }
  }
}

/**
 * Cotizaciones (IT-042; SPEC-VEN-002 §5.1): la lista con filtros y el detalle. Quien no tiene
 * `ven.cotizacion.consultar_todas` solo ve las suyas: el servidor lo decide y la pantalla no ofrece ver las demás.
 */
@Component({
  selector: 'app-cotizaciones',
  imports: [Boton, Campo, Insignia, ListaInv, Selector, SelectorTercero, CampoFecha],
  template: `
    <app-lista-inv
      titulo="Cotizaciones"
      etiquetaTabla="Cotizaciones"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para consultar cotizaciones"
      [revision]="revision()"
      [habilitada]="fechasValidas()"
      [mensajeSinFiltro]="periodo().aviso"
      tituloVacio="No hay cotizaciones con esos filtros"
      descripcionVacio="Cambia los filtros o guarda una cotización desde el mostrador."
      elementos="cotizaciones"
      (activar)="ver($event)"
    >
      <div filtros class="herramientas">
        <ui-campo etiqueta="Folio" [(valor)]="folio" />
        <app-selector-tercero
          etiqueta="Cliente"
          rol="cliente"
          combo
          todos="Todos los clientes"
          [(valor)]="clienteId"
        />
        <ui-selector
          etiqueta="Estado"
          marcador="Todas"
          [opciones]="estados"
          [valor]="estado()"
          (valorChange)="cambiarEstado($event)"
        />
        <app-campo-fecha
          etiqueta="Desde (AAAA-MM-DD)"
          [(valor)]="desde"
          [error]="periodo().desde"
        />
        <app-campo-fecha
          etiqueta="Hasta (AAAA-MM-DD)"
          [(valor)]="hasta"
          [error]="periodo().hasta"
        />
        <label class="casilla-fila">
          <input
            class="casilla"
            type="checkbox"
            data-por-vencer
            [checked]="porVencer()"
            (change)="porVencer.set($any($event.target).checked)"
          />
          Por vencer
        </label>
        @if (veTodas()) {
          <label class="casilla-fila">
            <input
              class="casilla"
              type="checkbox"
              data-solo-mias
              [checked]="soloMias()"
              (change)="soloMias.set($any($event.target).checked)"
            />
            Solo las mías
          </label>
        } @else {
          <p class="texto" data-solo-las-suyas>Aquí ves solo las cotizaciones que tú creaste.</p>
        }
      </div>
    </app-lista-inv>
    <ng-template #celdaEstado let-c>
      <ui-insignia [tono]="tono(c.estado)" [texto]="texto(c.estado)" />
    </ng-template>
    <ng-template #celdaAcciones let-c>
      <button
        tamano="compacto"
        uiBoton
        type="button"
        variante="fantasma"
        [attr.aria-label]="'Ver cotización ' + c.folio"
        (click)="ver(c)"
      >
        Ver
      </button>
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Cotizaciones {
  private readonly api = inject(CotizacionesServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly ruta = inject(ActivatedRoute);
  /** IT-061: `?id=` abre ese panel (el enlace «Abrir cotización» de seguimiento). */
  private readonly idDeLaDireccion = toSignal(
    this.ruta.queryParamMap.pipe(map((p) => p.get('id'))),
    { initialValue: this.ruta.snapshot.queryParamMap.get('id') },
  );
  private abierta: string | null = null;
  /** Con la bandera `crm` apagada la dirección no abre nada: todo queda como antes de IT-061. */
  private readonly abrePorDireccion = inject(ENTORNO).banderas?.crm === true;

  constructor() {
    effect(() => {
      const id = this.idDeLaDireccion();
      if (!this.abrePorDireccion || !id || id === this.abierta || !this.puedeVer()) return;
      this.abierta = id;
      untracked(() => this.abrirPorId(id));
    });
  }

  protected readonly puedeVer = computed(
    () =>
      tienePermiso(this.sesion.permisos(), PERMISOS_VEN.cotizar) ||
      tienePermiso(this.sesion.permisos(), PERMISOS_VEN.cotizacionesTodas),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly veTodas = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_VEN.cotizacionesTodas),
  );
  protected readonly estados = ESTADOS;
  protected readonly estado = signal<FiltroDeEstado>('');
  protected readonly folio = signal('');
  protected readonly clienteId = signal<string | null>(null);
  protected readonly desde = signal('');
  protected readonly hasta = signal('');
  protected readonly porVencer = signal(false);
  protected readonly soloMias = signal(false);
  /** Fechas (pedido de Will, 2026-12): reales y en orden; el error va junto al campo y con error no se consulta. */
  protected readonly periodo = computed(() => validarPeriodo(this.desde(), this.hasta()));
  protected readonly fechasValidas = computed(() => this.periodo().valido);
  protected readonly revision = computed(
    () =>
      `${this.estado()}|${this.folio()}|${this.clienteId() ?? ''}|${this.desde()}|${this.hasta()}|${this.porVencer()}|${this.soloMias()}`,
  );
  protected readonly texto = (e: EstadoDeCotizacion) => TEXTO_DE_ESTADO[e];
  protected readonly tono = (e: EstadoDeCotizacion) => TONO_DE_ESTADO[e];
  private readonly celdaEstado =
    viewChild<TemplateRef<{ $implicit: ElementoDeCotizacion }>>('celdaEstado');
  private readonly celdaAcciones =
    viewChild<TemplateRef<{ $implicit: ElementoDeCotizacion }>>('celdaAcciones');

  protected readonly columnas = computed(() => [
    { clave: 'folio', encabezado: 'Folio', valor: (c: ElementoDeCotizacion) => c.folio },
    {
      clave: 'cliente',
      encabezado: 'Cliente',
      peso: 2,
      valor: (c: ElementoDeCotizacion) => c.cliente.nombre,
    },
    {
      clave: 'total',
      encabezado: 'Total',
      tipo: 'cifra' as const,
      valor: (c: ElementoDeCotizacion) => formatearImporte(c.total),
    },
    { clave: 'estado', encabezado: 'Estado', plantilla: this.celdaEstado() },
    {
      clave: 'vigencia',
      encabezado: 'Vigente hasta',
      valor: (c: ElementoDeCotizacion) => c.vigenteHasta,
    },
    {
      clave: 'creada',
      encabezado: 'Creada por',
      valor: (c: ElementoDeCotizacion) => `${c.creadaPor.nombre} · ${mostrarFecha(c.creadaEn)}`,
    },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaAcciones() },
  ]);
  protected readonly claveFila = (c: ElementoDeCotizacion) => c.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listar({
      ...p,
      ...(this.folio().trim() ? { folio: this.folio().trim() } : {}),
      ...(this.clienteId() ? { clienteId: this.clienteId() as string } : {}),
      estado: this.estado() || null,
      ...(this.porVencer() ? { porVencer: true } : {}),
      ...(this.desde().trim() ? { desde: this.desde().trim() } : {}),
      ...(this.hasta().trim() ? { hasta: this.hasta().trim() } : {}),
      // Quien no ve todas no manda el filtro: el servidor ya le muestra solo las suyas.
      ...(this.veTodas() && this.soloMias() && this.sesion.usuario()
        ? { creadaPor: this.sesion.usuario() as string }
        : {}),
    });

  protected cambiarEstado(v: FiltroDeEstado | null): void {
    this.estado.set(v ?? '');
  }

  private abrirPorId(id: string): void {
    this.superposicion.abrirPanel(CotizacionDetalle, {
      titulo: 'Cotización',
      datos: { id },
      ancho: 'amplio',
    });
  }

  protected ver(c: ElementoDeCotizacion): void {
    this.superposicion.abrirPanel(CotizacionDetalle, {
      titulo: `Cotización ${c.folio}`,
      datos: { id: c.id },
      ancho: 'amplio',
    });
  }
}
