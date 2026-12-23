import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { formatearFechaHora, formatearMoneda } from '@nucleo/formato/formato';
import { Aviso } from '@ui/aviso/aviso';
import { Boton } from '@ui/boton/boton';
import { EstadoVacio } from '@ui/estado-vacio/estado-vacio';
import { Esqueleto } from '@ui/esqueleto/esqueleto';
import { Insignia } from '@ui/insignia/insignia';
import { AltasUrgentesServicio } from '../altas-urgentes.servicio';
import type { AltaUrgente } from '../altas-urgentes.tipos';
import { OrganizacionServicio } from '../organizacion.servicio';
import {
  CODIGO_PERMISO_DENEGADO,
  ESTADOS_DE_ALTA_URGENTE,
  MENSAJE_ALTA_NO_EXISTE,
  MENSAJE_SIN_PERMISO_LISTA,
  MOTIVOS_DE_ALTA_URGENTE,
} from '../portal.mensajes';
import { ESTILOS_PORTAL } from './estilos';
import { ResolverAltaUrgente } from './resolver-alta-urgente';

const TAMANO = 25;

/**
 * Altas urgentes (SPEC-SYN-003 §6 fila «Altas urgentes»; IT-687, IT-815): lista paginada con filtros de empresa,
 * sucursal y motivo, y detalle en un panel de la misma pantalla con «Adoptar» y «Unir» (`resolver-alta-urgente.ts`). El servidor aplica alcance, permiso
 * y costo: `costoReferencia` solo se muestra si viene. Nombres de sucursal y empresa: como en la cola de revisión (D1).
 */
@Component({
  selector: 'app-portal-altas-urgentes',
  imports: [Aviso, Boton, EstadoVacio, Esqueleto, Insignia, ResolverAltaUrgente],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [
    ESTILOS_PORTAL,
    `
      .tarjeta {
        max-width: 56rem;
      }
      .fila {
        flex-direction: column;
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
      p {
        overflow-wrap: anywhere;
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
    <section class="tarjeta" aria-labelledby="portal-altas">
      <h1 id="portal-altas">Altas urgentes</h1>
      <div class="seleccion">
        <label for="portal-altas-empresa">Empresa</label>
        <select id="portal-altas-empresa" (change)="filtrarEmpresa($event)">
          <option value="" [selected]="!empresa()">Todas las empresas</option>
          @for (e of empresas(); track e.id) {
            <option [value]="e.id" [selected]="e.id === empresa()">{{ e.nombre }}</option>
          }
        </select>
      </div>
      <div class="seleccion">
        <label for="portal-altas-sucursal">Sucursal</label>
        <select id="portal-altas-sucursal" (change)="filtrarSucursal($event)">
          <option value="" [selected]="!sucursal()">Todas las sucursales</option>
          @for (s of sucursales(); track s.id) {
            <option [value]="s.id" [selected]="s.id === sucursal()">{{ s.nombre }}</option>
          }
        </select>
      </div>
      <div class="seleccion">
        <label for="portal-altas-motivo">Motivo</label>
        <select id="portal-altas-motivo" (change)="filtrarMotivo($event)">
          <option value="" [selected]="!motivo()">Todos los motivos</option>
          @for (m of motivos; track m[0]) {
            <option [value]="m[0]" [selected]="m[0] === motivo()">{{ m[1] }}</option>
          }
        </select>
      </div>
      <div class="acciones">
        <button data-actualizar uiBoton type="button" (click)="cargar()">Actualizar</button>
      </div>
      @if (cargando()) {
        <ui-esqueleto texto="Cargando las altas urgentes" />
      } @else if (error(); as texto) {
        <ui-estado-vacio
          variante="error"
          titulo="No se pudieron cargar las altas urgentes"
          [descripcion]="texto"
        >
          <button uiBoton accion type="button" (click)="consultarDeNuevo()">
            Consultar de nuevo
          </button>
        </ui-estado-vacio>
      } @else if (altas().length === 0) {
        <ui-estado-vacio titulo="No hay altas urgentes por revisar">
          <button uiBoton accion type="button" (click)="consultarDeNuevo()">
            Consultar de nuevo
          </button>
        </ui-estado-vacio>
      } @else {
        <ul class="lista" aria-label="Altas urgentes">
          @for (a of altas(); track a.id) {
            <li class="fila" data-alta [attr.data-id]="a.id">
              <h2>{{ a.codigo }} · {{ a.nombre }}</h2>
              <ui-insignia
                [tono]="a.revisionEstado === 'por_revisar' ? 'advertencia' : 'neutra'"
                [texto]="estadoDe(a.revisionEstado)"
              />
              <dl>
                <div>
                  <dt>Sucursal</dt>
                  <dd>{{ nombreSucursal(a.sucursalId) }}</dd>
                </div>
                <div>
                  <dt>Categoría</dt>
                  <dd>{{ a.categoriaNombre ?? 'sin categoría' }}</dd>
                </div>
                <div>
                  <dt>Precio abierto</dt>
                  <dd>
                    @if (a.precio; as p) {
                      {{ moneda(p.importe) }}, desde {{ fecha(p.vigenteDesde) }}
                    } @else {
                      sin precio abierto
                    }
                  </dd>
                </div>
                <div>
                  <dt>Motivo</dt>
                  <dd>{{ motivoDe(a.revisionMotivo) }}</dd>
                </div>
                <div>
                  <dt>Fecha de alta</dt>
                  <dd>{{ fecha(a.creadoEn) }}</dd>
                </div>
              </dl>
              <div class="acciones">
                <button
                  uiBoton
                  type="button"
                  data-detalle
                  [attr.aria-label]="'Ver detalle de ' + a.codigo + ' ' + a.nombre"
                  (click)="abrir(a)"
                >
                  Ver detalle
                </button>
              </div>
            </li>
          }
        </ul>
        <nav class="pie" aria-label="Paginación de las altas urgentes">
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
          aria-labelledby="portal-altas-detalle"
          tabindex="-1"
          (keydown.escape)="cerrar()"
        >
          <h2 id="portal-altas-detalle" tabindex="-1" data-titulo-panel>
            Detalle de {{ s.codigo }} · {{ s.nombre }}
          </h2>
          @if (cargandoDetalle()) {
            <ui-esqueleto texto="Cargando el detalle" />
          } @else if (errorDetalle(); as texto) {
            <ui-aviso tono="peligro" data-aviso-detalle>{{ texto }}</ui-aviso>
          } @else if (detalle(); as d) {
            <dl>
              <div>
                <dt>Estado de revisión</dt>
                <dd>{{ estadoDe(d.revisionEstado) }}</dd>
              </div>
              <div>
                <dt>Nota</dt>
                <dd>{{ d.nota ?? 'sin nota' }}</dd>
              </div>
              @if (d.costoReferencia !== undefined && d.costoReferencia !== null) {
                <div data-costo>
                  <dt>Costo de referencia</dt>
                  <dd>{{ moneda(d.costoReferencia) }}</dd>
                </div>
              }
            </dl>
            <h3>Choca con</h3>
            @if (d.chocaCon.length === 0) {
              <p>No choca con ningún concepto.</p>
            } @else {
              <ul class="lista" aria-label="Conceptos con los que choca">
                @for (c of d.chocaCon; track c.conceptoId + c.por + c.valor) {
                  <li class="fila" data-choque>
                    <span>{{ c.codigo }} · {{ c.nombre }}</span>
                    <span
                      >{{ c.por === 'codigoBarras' ? 'Código de barras' : 'Código' }}:
                      {{ c.valor }}</span
                    >
                  </li>
                }
              </ul>
            }
            <app-portal-resolver-alta
              [alta]="d"
              (releer)="releerDetalle()"
              (resuelta)="cargar(true)"
            />
          }
          <div class="acciones">
            <button uiBoton type="button" variante="fantasma" data-cerrar (click)="cerrar()">
              Cerrar detalle
            </button>
          </div>
        </section>
      }
    </section>
  `,
})
export class AltasUrgentesDelPortal {
  private readonly servicio = inject(AltasUrgentesServicio);
  private readonly org = inject(OrganizacionServicio);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly fecha = formatearFechaHora;
  protected readonly moneda = (v: number) => formatearMoneda(v);
  protected readonly motivos = Object.entries(MOTIVOS_DE_ALTA_URGENTE);

  protected readonly altas = signal<readonly AltaUrgente[]>([]);
  protected readonly cargando = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly empresa = signal('');
  protected readonly sucursal = signal('');
  protected readonly motivo = signal('');
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  protected readonly paginas = computed(() => Math.max(1, Math.ceil(this.total() / TAMANO)));

  protected readonly seleccion = signal<AltaUrgente | null>(null);
  protected readonly detalle = signal<AltaUrgente | null>(null);
  protected readonly cargandoDetalle = signal(false);
  protected readonly errorDetalle = signal<string | null>(null);

  private readonly nombres = signal<ReadonlyMap<string, string>>(new Map());
  private readonly nombresDeEmpresa = signal<ReadonlyMap<string, string>>(new Map());
  /** Lo visto en la lista filtra aunque no haya permiso para consultar el estado o las empresas. */
  private readonly vistasSucursales = signal<ReadonlySet<string>>(new Set());
  private readonly vistasEmpresas = signal<ReadonlySet<string>>(new Set());
  protected readonly sucursales = computed(() =>
    [...new Set([...this.nombres().keys(), ...this.vistasSucursales()])]
      .map((id) => ({ id, nombre: this.nombreSucursal(id) }))
      .sort((a, b) => a.nombre.localeCompare(b.nombre, 'es')),
  );
  protected readonly empresas = computed(() =>
    [...new Set([...this.nombresDeEmpresa().keys(), ...this.vistasEmpresas()])]
      .map((id) => ({ id, nombre: this.nombresDeEmpresa().get(id) ?? id }))
      .sort((a, b) => a.nombre.localeCompare(b.nombre, 'es')),
  );

  /** Solo la respuesta de la última lectura pedida se aplica. */
  private lectura = 0;
  private lecturaDetalle = 0;
  private focoPrevio: string | null = null;

  constructor() {
    void this.cargarNombres();
    void this.cargar();
  }

  protected nombreSucursal(id: string): string {
    return this.nombres().get(id) ?? id;
  }

  protected estadoDe(e: string): string {
    return ESTADOS_DE_ALTA_URGENTE[e] ?? e;
  }

  protected motivoDe(m: string | null): string {
    return m ? (MOTIVOS_DE_ALTA_URGENTE[m] ?? m) : 'sin motivo';
  }

  private async cargarNombres(): Promise<void> {
    const [s, e] = await Promise.all([this.org.estadosDeSucursales(), this.org.empresas()]);
    if (s.ok) this.nombres.set(new Map(s.valor.map((x) => [x.sucursalId, x.nombre])));
    if (e.ok) this.nombresDeEmpresa.set(new Map(e.valor.map((x) => [x.id, x.razonSocial])));
  }

  protected filtrarEmpresa(evento: Event): void {
    this.empresa.set((evento.target as HTMLSelectElement).value);
    this.pagina.set(1);
    void this.cargar();
  }

  protected filtrarSucursal(evento: Event): void {
    this.sucursal.set((evento.target as HTMLSelectElement).value);
    this.pagina.set(1);
    void this.cargar();
  }

  protected filtrarMotivo(evento: Event): void {
    this.motivo.set((evento.target as HTMLSelectElement).value);
    this.pagina.set(1);
    void this.cargar();
  }

  protected ir(pagina: number): void {
    if (pagina < 1 || pagina > this.paginas() || pagina === this.pagina()) return;
    this.pagina.set(pagina);
    void this.cargar();
  }

  /** El botón del estado vacío desaparece al cargar: el foco pasa antes a «Actualizar». */
  protected consultarDeNuevo(): void {
    this.enfocar('[data-actualizar]');
    void this.cargar();
  }

  /** `silencioso`: tras resolver una alta la lista se relee sin quitarla ni mover el foco. */
  protected async cargar(silencioso = false): Promise<void> {
    const lectura = ++this.lectura;
    if (!silencioso) this.cargando.set(true);
    const r = await this.servicio.listar({
      empresaId: this.empresa(),
      sucursalId: this.sucursal(),
      motivo: this.motivo(),
      pagina: this.pagina(),
      tamano: TAMANO,
    });
    if (lectura !== this.lectura) return;
    this.cargando.set(false);
    if (!r.ok) {
      this.altas.set([]);
      this.total.set(0);
      this.error.set(
        r.error.codigo === CODIGO_PERMISO_DENEGADO ? MENSAJE_SIN_PERMISO_LISTA : r.error.mensaje,
      );
      return;
    }
    this.error.set(null);
    this.altas.set(r.valor.datos);
    this.total.set(r.valor.total);
    this.vistasSucursales.update((v) => new Set([...v, ...r.valor.datos.map((x) => x.sucursalId)]));
    this.vistasEmpresas.update((v) => new Set([...v, ...r.valor.datos.map((x) => x.empresaId)]));
  }

  protected async abrir(alta: AltaUrgente): Promise<void> {
    const lectura = ++this.lecturaDetalle;
    this.focoPrevio = alta.id;
    this.seleccion.set(alta);
    this.detalle.set(null);
    this.errorDetalle.set(null);
    this.cargandoDetalle.set(true);
    setTimeout(() => this.enfocar('[data-titulo-panel]'));
    const r = await this.servicio.una(alta.id);
    if (lectura !== this.lecturaDetalle) return;
    this.cargandoDetalle.set(false);
    if (r.ok) {
      this.detalle.set(r.valor);
    } else {
      this.errorDetalle.set(
        r.error.estado === 404
          ? MENSAJE_ALTA_NO_EXISTE
          : r.error.codigo === CODIGO_PERMISO_DENEGADO
            ? MENSAJE_SIN_PERMISO_LISTA
            : r.error.mensaje,
      );
    }
  }

  /** Relee el detalle abierto sin vaciarlo: el formulario de resolver conserva lo capturado. */
  protected async releerDetalle(): Promise<void> {
    const alta = this.seleccion();
    if (!alta) return;
    const lectura = ++this.lecturaDetalle;
    const r = await this.servicio.una(alta.id);
    if (lectura !== this.lecturaDetalle) return;
    if (r.ok) this.detalle.set(r.valor);
    else if (r.error.estado === 404) this.errorDetalle.set(MENSAJE_ALTA_NO_EXISTE);
  }

  protected cerrar(): void {
    this.lecturaDetalle++;
    const id = this.focoPrevio;
    this.seleccion.set(null);
    this.detalle.set(null);
    this.focoPrevio = null;
    setTimeout(() => {
      const fila = Array.from(
        this.anfitrion.nativeElement.querySelectorAll<HTMLElement>('[data-alta]'),
      ).find((f) => f.dataset['id'] === id);
      (
        fila?.querySelector<HTMLElement>('[data-detalle]') ??
        this.anfitrion.nativeElement.querySelector<HTMLElement>('[data-actualizar]')
      )?.focus();
    });
  }

  private enfocar(selector: string): void {
    this.anfitrion.nativeElement.querySelector<HTMLElement>(selector)?.focus();
  }
}
