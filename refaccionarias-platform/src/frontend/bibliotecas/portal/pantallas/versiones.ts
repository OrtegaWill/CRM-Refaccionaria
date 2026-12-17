import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { formatearFechaHora, formatearMoneda, formatearNumero } from '@nucleo/formato/formato';
import { Aviso } from '@ui/aviso/aviso';
import { Boton } from '@ui/boton/boton';
import { EstadoVacio } from '@ui/estado-vacio/estado-vacio';
import { Esqueleto } from '@ui/esqueleto/esqueleto';
import { OrganizacionServicio } from '../organizacion.servicio';
import { CODIGO_PERMISO_DENEGADO } from '../portal.mensajes';
import { VersionesServicio } from '../versiones.servicio';
import {
  AMBITOS_DE_VERSION,
  MENSAJE_DIFERENCIAS_SIN_PERMISO,
  MENSAJE_VERSIONES_SIN_PERMISO,
  MENSAJE_VERSION_NO_EXISTE,
  SECCIONES_DE_VERSION,
  textoDeEstadoEnSucursal,
} from '../versiones.tipos';
import type {
  DiferenciasDelBorrador,
  PrecioQueCambia,
  PoliticaQueCambia,
  LimitesDePolitica,
  VersionDelPortal,
  VersionEnSucursal,
} from '../versiones.tipos';
import { ESTILOS_PORTAL } from './estilos';
import { PublicarVersion, RestaurarVersion } from './publicar-version';

const TAMANO = 25;

/**
 * Versiones y «qué cambia» del borrador (enmienda de la política de precios F5a; IT-706), solo lectura: lista paginada de
 * versiones con su estado por sucursal, y las diferencias del borrador contra la última versión. El servidor aplica alcance,
 * permiso y costo: `costoReferencia` solo se muestra si viene. Deja el hueco `[publicar]` y expone la huella, la base y los
 * faltantes de la última carga (`diferencias`) para IT-707.
 */
@Component({
  selector: 'app-portal-versiones',
  imports: [Aviso, Boton, EstadoVacio, Esqueleto, PublicarVersion, RestaurarVersion],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [
    ESTILOS_PORTAL,
    `
      .tarjeta {
        max-width: 64rem;
      }
      h2,
      h3,
      p,
      dd {
        margin: 0;
      }
      dl {
        display: grid;
        grid-template-columns: repeat(auto-fit, minmax(12rem, 1fr));
        gap: var(--space-3);
        margin: 0;
      }
      dd,
      p,
      li {
        overflow-wrap: anywhere;
      }
      .fila {
        flex-direction: column;
      }
      .seleccion {
        display: flex;
        flex-direction: column;
        gap: var(--space-1);
      }
      select {
        min-height: 2.75rem;
        padding: var(--space-2);
        border: 1px solid var(--border);
        border-radius: var(--radius-md);
        background: inherit;
        color: inherit;
        font: inherit;
      }
      .pie {
        display: flex;
        flex-wrap: wrap;
        align-items: center;
        gap: var(--space-3);
      }
      .panel {
        display: flex;
        flex-direction: column;
        gap: var(--space-3);
        padding: var(--space-4);
        border: 1px solid var(--border);
        border-radius: var(--radius-md);
      }
      .panel h2:focus-visible {
        outline: 2px solid var(--focus-ring, currentColor);
        outline-offset: 2px;
      }
    `,
  ],
  template: `
    <section class="tarjeta" aria-labelledby="portal-versiones">
      <h1 id="portal-versiones">Versiones</h1>
      <div class="seleccion">
        <label for="portal-versiones-empresa">Empresa</label>
        <select id="portal-versiones-empresa" (change)="filtrarEmpresa($event)">
          <option value="" [selected]="!empresa()">Según tu sesión</option>
          @for (e of empresas(); track e.id) {
            <option [value]="e.id" [selected]="e.id === empresa()">{{ e.nombre }}</option>
          }
        </select>
      </div>
      <div class="seleccion">
        <label for="portal-versiones-ambito">Ámbito</label>
        <select id="portal-versiones-ambito" (change)="filtrarAmbito($event)">
          @for (a of ambitos; track a[0]) {
            <option [value]="a[0]" [selected]="a[0] === ambito()">{{ a[1] }}</option>
          }
        </select>
      </div>
      <div class="acciones">
        <button data-actualizar uiBoton type="button" (click)="cargarTodo()">Actualizar</button>
      </div>

      <h2>Versiones publicadas</h2>
      @if (cargando()) {
        <ui-esqueleto texto="Cargando las versiones" />
      } @else if (error(); as texto) {
        <ui-estado-vacio
          variante="error"
          titulo="No se pudieron cargar las versiones"
          [descripcion]="texto"
        >
          <button uiBoton accion type="button" (click)="consultarDeNuevo()">
            Consultar de nuevo
          </button>
        </ui-estado-vacio>
      } @else if (versiones().length === 0) {
        <ui-estado-vacio titulo="Todavía no hay versiones publicadas">
          <button uiBoton accion type="button" (click)="consultarDeNuevo()">
            Consultar de nuevo
          </button>
        </ui-estado-vacio>
      } @else {
        <ul class="lista" aria-label="Versiones publicadas">
          @for (v of versiones(); track v.numero) {
            <li class="fila" data-version [attr.data-numero]="v.numero">
              <h3>Versión {{ v.numero }}</h3>
              <dl>
                <div>
                  <dt>Publicada</dt>
                  <dd>{{ fecha(v.publicadaEn) }}</dd>
                </div>
                <div>
                  <dt>Nota</dt>
                  <dd>{{ v.nota || 'sin nota' }}</dd>
                </div>
                <div>
                  <dt>Tamaño</dt>
                  <dd>{{ numero(v.tamano) }} bytes</dd>
                </div>
                @if (v.restauradaDe !== null) {
                  <div>
                    <dt>Restaurada de</dt>
                    <dd>versión {{ v.restauradaDe }}</dd>
                  </div>
                }
              </dl>
              <div class="acciones">
                <button
                  uiBoton
                  type="button"
                  data-sucursales
                  [attr.aria-label]="'Ver sucursales de la versión ' + v.numero"
                  (click)="abrir(v)"
                >
                  Ver sucursales
                </button>
              </div>
              <app-portal-restaurar-version
                [numero]="v.numero"
                [ambito]="diferencias()?.ambito ?? ''"
                [empresaId]="diferencias()?.empresaId ?? ''"
                (restaurada)="cargarTodo()"
              />
            </li>
          }
        </ul>
        <nav class="pie" aria-label="Paginación de las versiones">
          <button
            uiBoton
            type="button"
            variante="fantasma"
            data-anterior
            [attr.aria-disabled]="pagina() <= 1"
            (click)="ir(pagina() - 1)"
          >
            Anterior
          </button>
          <span aria-live="polite" data-conteo>{{ pagina() }} de {{ paginas() }}</span>
          <button
            uiBoton
            type="button"
            variante="fantasma"
            data-siguiente
            [attr.aria-disabled]="pagina() >= paginas()"
            (click)="ir(pagina() + 1)"
          >
            Siguiente
          </button>
          <span data-total>{{ total() }} en total</span>
        </nav>
      }

      @if (seleccion(); as s) {
        <section
          class="panel"
          data-panel
          aria-labelledby="portal-versiones-panel"
          tabindex="-1"
          (keydown.escape)="cerrar()"
        >
          <h2 id="portal-versiones-panel" tabindex="-1" data-titulo-panel>
            Sucursales de la versión {{ s.numero }}
          </h2>
          @if (cargandoPanel()) {
            <ui-esqueleto texto="Cargando las sucursales" />
          } @else if (errorPanel(); as texto) {
            <ui-aviso tono="peligro" data-aviso-panel>{{ texto }}</ui-aviso>
          } @else if (sucursales().length === 0) {
            <p data-sin-sucursales>No hay sucursales visibles para esta versión.</p>
          } @else {
            <ul class="lista" aria-label="Estado por sucursal">
              @for (x of sucursales(); track x.sucursalId) {
                <li class="fila" data-sucursal [attr.data-estado]="x.estado ?? 'sin_noticias'">
                  <span>{{ x.nombre }}</span>
                  <span data-estado>{{ estadoTexto(x) }}</span>
                  @if (x.actualizadoEn) {
                    <span>{{ fecha(x.actualizadoEn) }}</span>
                  }
                </li>
              }
            </ul>
          }
          <div class="acciones">
            <button uiBoton type="button" variante="fantasma" data-cerrar (click)="cerrar()">
              Cerrar sucursales
            </button>
          </div>
        </section>
      }

      <h2>Qué cambia</h2>
      @if (cargandoDif()) {
        <ui-esqueleto texto="Cargando lo que cambia" />
      } @else if (errorDif(); as texto) {
        <ui-aviso tono="peligro" data-aviso-diferencias>{{ texto }}</ui-aviso>
      } @else if (diferencias(); as d) {
        <p data-base>
          @if (d.base; as b) {
            Contra la versión {{ b.numero }}, publicada {{ fecha(b.publicadaEn) }}.
          } @else {
            Primera publicación.
          }
        </p>
        @if (d.faltantes.length > 0) {
          <ui-aviso tono="peligro" titulo="Faltan datos para publicar" data-faltantes>
            <ul>
              @for (f of d.faltantes; track f.campo + f.mensaje) {
                <li data-faltante>{{ f.campo }}: {{ f.mensaje }}</li>
              }
            </ul>
          </ui-aviso>
        }
        <ul class="lista" aria-label="Resumen por sección">
          @for (s of d.secciones; track s.seccion) {
            <li class="fila" data-seccion>
              <h3>{{ seccionTexto(s.seccion) }}</h3>
              <span data-resumen
                >{{ s.resumen.altas }} altas, {{ s.resumen.cambios }} cambios,
                {{ s.resumen.bajas }} bajas</span
              >
            </li>
          }
        </ul>
        @if (d.cat; as c) {
          <p data-proporcion>
            Precios que cambian: {{ porcentaje(c.proporcionDePreciosQueCambian) }}
          </p>
          <h3>Conceptos nuevos</h3>
          @if (c.conceptosNuevos.length === 0) {
            <p>Ninguno.</p>
          } @else {
            <ul class="lista" aria-label="Conceptos nuevos">
              @for (k of c.conceptosNuevos; track k.id) {
                <li class="fila" data-concepto-nuevo>
                  <span>{{ k.codigo }} · {{ k.nombre }}</span>
                  @if (k.costoReferencia !== undefined && k.costoReferencia !== null) {
                    <span data-costo>Costo de referencia: {{ moneda(k.costoReferencia) }}</span>
                  }
                </li>
              }
            </ul>
          }
          <h3>Conceptos desactivados</h3>
          @if (c.conceptosDesactivados.length === 0) {
            <p>Ninguno.</p>
          } @else {
            <ul class="lista" aria-label="Conceptos desactivados">
              @for (k of c.conceptosDesactivados; track k.id) {
                <li class="fila" data-concepto-desactivado>
                  <span>{{ k.codigo }} · {{ k.nombre }}</span>
                  @if (k.costoReferencia !== undefined && k.costoReferencia !== null) {
                    <span data-costo>Costo de referencia: {{ moneda(k.costoReferencia) }}</span>
                  }
                </li>
              }
            </ul>
          }
          <h3>Precios</h3>
          @if (c.precios.length === 0) {
            <p>Ningún precio cambia.</p>
          } @else {
            <ul class="lista" aria-label="Precios que cambian">
              @for (p of c.precios; track p.conceptoId + p.listaPrecioId) {
                <li class="fila" data-precio>
                  <span>{{ conceptoDe(p) }} · lista {{ p.listaPrecioId }}</span>
                  <span data-cambio
                    >{{ importe(p.anterior) }} → {{ importe(p.nuevo) }}
                    {{ variacion(p.variacionPct) }}</span
                  >
                  @if (p.vigenteDesde) {
                    <span>desde {{ fecha(p.vigenteDesde) }}</span>
                  }
                </li>
              }
            </ul>
            @if (c.pagina.totalPrecios > c.precios.length) {
              <p data-recorte>Se muestran {{ c.precios.length }} de {{ c.pagina.totalPrecios }}.</p>
            }
          }
          <h3>Políticas de precio</h3>
          @if (c.politicas.length === 0) {
            <p>Ninguna política cambia.</p>
          } @else {
            <ul class="lista" aria-label="Políticas que cambian">
              @for (p of c.politicas; track p.listaPrecioId + (p.categoriaId ?? '')) {
                <li class="fila" data-politica>
                  <span>{{ politicaDe(p) }}</span>
                  <span data-politica-cambio
                    >{{ limites(p.antes) }} → {{ limites(p.despues) }}, desde
                    {{ fecha(p.vigenteDesde) }}</span
                  >
                </li>
              }
            </ul>
          }
        } @else if (d.secciones.length > 0) {
          <p data-solo-resumen>Este ámbito solo muestra el resumen.</p>
        }
      }
      <div data-publicar>
        <ng-content select="[publicar]" />
        @if (diferencias(); as d) {
          <app-portal-publicar-version
            [empresaId]="d.empresaId"
            [ambito]="d.ambito"
            [huella]="d.huellaDelBorrador"
            [base]="d.base"
            [faltantes]="d.faltantes"
            [proporcion]="d.cat?.proporcionDePreciosQueCambian ?? null"
            [precios]="d.cat?.pagina?.totalPrecios ?? null"
            (publicada)="cargarTodo()"
            (recargar)="cargarTodo()"
          />
        }
      </div>
    </section>
  `,
})
export class VersionesDelPortal {
  private readonly servicio = inject(VersionesServicio);
  private readonly org = inject(OrganizacionServicio);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly fecha = formatearFechaHora;
  protected readonly numero = (v: number) => formatearNumero(v);
  protected readonly moneda = (v: number) => formatearMoneda(v);
  protected readonly estadoTexto = textoDeEstadoEnSucursal;
  protected readonly ambitos = Object.entries(AMBITOS_DE_VERSION);

  protected readonly versiones = signal<readonly VersionDelPortal[]>([]);
  protected readonly cargando = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly empresa = signal('');
  protected readonly ambito = signal('empresa');
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  protected readonly paginas = computed(() => Math.max(1, Math.ceil(this.total() / TAMANO)));

  /** Última carga de «qué cambia»: IT-707 lee de aquí `huellaDelBorrador`, `base` y `faltantes`. */
  readonly diferencias = signal<DiferenciasDelBorrador | null>(null);
  protected readonly cargandoDif = signal(true);
  protected readonly errorDif = signal<string | null>(null);

  protected readonly seleccion = signal<VersionDelPortal | null>(null);
  protected readonly sucursales = signal<readonly VersionEnSucursal[]>([]);
  protected readonly cargandoPanel = signal(false);
  protected readonly errorPanel = signal<string | null>(null);

  private readonly nombresDeEmpresa = signal<ReadonlyMap<string, string>>(new Map());
  protected readonly empresas = computed(() =>
    [...this.nombresDeEmpresa()]
      .map(([id, nombre]) => ({ id, nombre }))
      .sort((a, b) => a.nombre.localeCompare(b.nombre, 'es')),
  );

  /** Solo la respuesta de la última lectura pedida se aplica. */
  private lectura = 0;
  private lecturaDif = 0;
  private lecturaPanel = 0;
  private focoPrevio: number | null = null;

  constructor() {
    void this.cargarEmpresas();
    void this.cargarTodo();
  }

  private async cargarEmpresas(): Promise<void> {
    const e = await this.org.empresas();
    if (e.ok) this.nombresDeEmpresa.set(new Map(e.valor.map((x) => [x.id, x.razonSocial])));
  }

  protected seccionTexto(s: string): string {
    return SECCIONES_DE_VERSION[s] ?? s;
  }

  protected conceptoDe(p: PrecioQueCambia): string {
    return p.concepto ? `${p.concepto.codigo} · ${p.concepto.nombre}` : p.conceptoId;
  }

  protected importe(v: number | null): string {
    return v === null ? 'sin precio' : this.moneda(v);
  }

  /** La variación ya viene en porcentaje (12.5 es 12.5 %), con signo explícito. */
  protected variacion(v: number | null): string {
    if (v === null) return '';
    return `(${v > 0 ? '+' : ''}${formatearNumero(v, 2)} %)`;
  }

  /** La proporción viene como fracción de 0 a 1: 0.25 es 25 %. */
  protected porcentaje(fraccion: number): string {
    return `${formatearNumero(Math.round(fraccion * 10000) / 100, 2)} %`;
  }

  protected politicaDe(p: PoliticaQueCambia): string {
    return `Lista ${p.listaPrecioId}, ${p.categoriaId ? 'categoría ' + p.categoriaId : 'toda la lista'}`;
  }

  protected limites(l: LimitesDePolitica | null): string {
    return l === null
      ? 'sin política'
      : `${formatearNumero(l.min, 2)} % a ${formatearNumero(l.max, 2)} %, ${l.activa ? 'activa' : 'inactiva'}`;
  }

  protected filtrarEmpresa(evento: Event): void {
    this.empresa.set((evento.target as HTMLSelectElement).value);
    this.reiniciar();
  }

  protected filtrarAmbito(evento: Event): void {
    this.ambito.set((evento.target as HTMLSelectElement).value);
    this.reiniciar();
  }

  private reiniciar(): void {
    this.pagina.set(1);
    this.cerrarSinFoco();
    void this.cargarTodo();
  }

  protected ir(pagina: number): void {
    if (pagina < 1 || pagina > this.paginas() || pagina === this.pagina()) return;
    this.pagina.set(pagina);
    void this.cargar();
  }

  /** El botón del estado vacío desaparece al cargar: el foco pasa antes a «Actualizar». */
  protected consultarDeNuevo(): void {
    this.anfitrion.nativeElement.querySelector<HTMLElement>('[data-actualizar]')?.focus();
    void this.cargarTodo();
  }

  protected cargarTodo(): Promise<void> {
    return Promise.all([this.cargar(), this.cargarDiferencias()]).then(() => undefined);
  }

  private mensajeDe(r: { codigo?: string; estado: number; mensaje: string }, sinPermiso: string) {
    return r.codigo === CODIGO_PERMISO_DENEGADO
      ? sinPermiso
      : r.estado === 404
        ? MENSAJE_VERSION_NO_EXISTE
        : r.mensaje;
  }

  protected async cargar(): Promise<void> {
    const lectura = ++this.lectura;
    this.cargando.set(true);
    const r = await this.servicio.listar({
      empresaId: this.empresa(),
      ambito: this.ambito(),
      pagina: this.pagina(),
      tamano: TAMANO,
    });
    if (lectura !== this.lectura) return;
    this.cargando.set(false);
    if (!r.ok) {
      this.versiones.set([]);
      this.total.set(0);
      this.error.set(this.mensajeDe(r.error, MENSAJE_VERSIONES_SIN_PERMISO));
      return;
    }
    this.error.set(null);
    this.versiones.set(r.valor.datos);
    this.total.set(r.valor.total);
  }

  private async cargarDiferencias(): Promise<void> {
    const lectura = ++this.lecturaDif;
    this.cargandoDif.set(true);
    const r = await this.servicio.diferencias({
      empresaId: this.empresa(),
      ambito: this.ambito(),
      pagina: 1,
      tamano: TAMANO,
    });
    if (lectura !== this.lecturaDif) return;
    this.cargandoDif.set(false);
    if (!r.ok) {
      this.diferencias.set(null);
      this.errorDif.set(this.mensajeDe(r.error, MENSAJE_DIFERENCIAS_SIN_PERMISO));
      return;
    }
    this.errorDif.set(null);
    this.diferencias.set(r.valor);
  }

  protected async abrir(version: VersionDelPortal): Promise<void> {
    const lectura = ++this.lecturaPanel;
    this.focoPrevio = version.numero;
    this.seleccion.set(version);
    this.sucursales.set([]);
    this.errorPanel.set(null);
    this.cargandoPanel.set(true);
    setTimeout(() =>
      this.anfitrion.nativeElement.querySelector<HTMLElement>('[data-titulo-panel]')?.focus(),
    );
    const r = await this.servicio.sucursales(version.numero, {
      empresaId: this.empresa(),
      ambito: this.ambito(),
    });
    if (lectura !== this.lecturaPanel) return;
    this.cargandoPanel.set(false);
    if (r.ok) this.sucursales.set(r.valor.elementos);
    else this.errorPanel.set(this.mensajeDe(r.error, MENSAJE_VERSIONES_SIN_PERMISO));
  }

  private cerrarSinFoco(): void {
    this.lecturaPanel++;
    this.seleccion.set(null);
    this.sucursales.set([]);
    this.focoPrevio = null;
  }

  protected cerrar(): void {
    const numero = this.focoPrevio;
    this.cerrarSinFoco();
    setTimeout(() => {
      const fila = Array.from(
        this.anfitrion.nativeElement.querySelectorAll<HTMLElement>('[data-version]'),
      ).find((f) => f.dataset['numero'] === String(numero));
      (
        fila?.querySelector<HTMLElement>('[data-sucursales]') ??
        this.anfitrion.nativeElement.querySelector<HTMLElement>('[data-actualizar]')
      )?.focus();
    });
  }
}
