import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { formatearFechaHora } from '@nucleo/formato/formato';
import { Boton } from '@ui/boton/boton';
import { EstadoVacio } from '@ui/estado-vacio/estado-vacio';
import { Esqueleto } from '@ui/esqueleto/esqueleto';
import { ESTADOS_DE_CONEXION } from '../alta-de-pc.tipos';
import { ExistenciasServicio } from '../existencias.servicio';
import {
  CODIGO_EXISTENCIAS_NO_EXISTE,
  CODIGO_EXISTENCIAS_SIN_PERMISO,
  LARGO_MINIMO_DE_BUSQUEDA,
  MENSAJE_EXISTENCIAS_EMPRESA,
  MENSAJE_EXISTENCIAS_FALLO,
  MENSAJE_EXISTENCIAS_NO_EXISTE,
  MENSAJE_EXISTENCIAS_Q,
  MENSAJE_EXISTENCIAS_RED,
  MENSAJE_EXISTENCIAS_SIN_PERMISO,
  TAMANO_DE_EXISTENCIAS,
  TEXTO_HAY,
  TEXTO_NO_HAY,
  TEXTO_SIN_CONEXION_REGISTRADA,
  TEXTO_SIN_DATO,
  TEXTO_ULTIMA_CONEXION,
  TITULO_FRESCURA,
} from '../existencias.tipos';
import type { ConceptoEnRed, FrescuraDeSucursal, SucursalDeExistencia } from '../existencias.tipos';
import { OrganizacionServicio } from '../organizacion.servicio';
import type { Empresa, Sucursal } from '../organizacion.tipos';
import { ESTILOS_PORTAL } from './estilos';

/** Orden de los campos para llevar el foco al primero con error. */
const ORDEN = ['empresaId', 'q'];

/** Filtros de la última búsqueda pedida: la paginación reusa estos, no lo que se escribe después. */
interface Busqueda {
  readonly q: string;
  readonly empresaId: string;
  readonly sucursalId: string;
}

interface Celda {
  readonly sucursalId: string;
  readonly texto: string;
  readonly fecha: string;
}

/** Encabezado de una sucursal: `marca` solo si su estado no es «Al día». */
interface Columna {
  readonly id: string;
  readonly nombre: string;
  readonly marca: string;
}

/** Una línea de la lista de frescura, ya con sus textos. */
interface LineaDeFrescura {
  readonly sucursalId: string;
  readonly nombre: string;
  readonly estado: string;
  readonly ultima: string;
}

/** El estado en texto; uno desconocido se muestra tal cual. */
function textoDeEstado(estado: string): string {
  const conocido: string | undefined = ESTADOS_DE_CONEXION[estado];
  return conocido ?? estado;
}

interface Fila {
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly celdas: readonly Celda[];
}

/** Disponible con número; sin número, «Hay» o «No hay» según `hayExistencia`; sin dato, «Sin dato» (nunca cero). */
function textoDeCelda(s: SucursalDeExistencia | undefined): string {
  if (!s) return TEXTO_SIN_DATO;
  if (typeof s.disponible === 'number') return String(s.disponible);
  if (s.hayExistencia === true) return TEXTO_HAY;
  if (s.hayExistencia === false) return TEXTO_NO_HAY;
  return TEXTO_SIN_DATO;
}

/**
 * Existencia en red del portal (SPEC-SYN-003 §6 y §7.4; IT-744): busca conceptos por texto y muestra, por sucursal, el
 * disponible con la fecha de su dato. Solo lectura. Los errores se deciden por el `codigo` del cuerpo, no por el estado.
 */
@Component({
  selector: 'app-portal-existencias',
  imports: [Boton, EstadoVacio, Esqueleto],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [
    ESTILOS_PORTAL,
    `
      .tarjeta {
        max-width: 72rem;
      }
      h1,
      p {
        margin: 0;
      }
      .filtros {
        display: grid;
        grid-template-columns: repeat(auto-fit, minmax(14rem, 1fr));
        gap: var(--space-3);
      }
      .campo {
        display: flex;
        flex-direction: column;
        gap: var(--space-1);
      }
      select,
      input {
        min-height: 2.75rem;
        padding: var(--space-2);
        border: 1px solid var(--border);
        border-radius: var(--radius-md);
        background: inherit;
        color: inherit;
        font: inherit;
      }
      .error-campo {
        color: var(--danger, inherit);
      }
      .tabla {
        overflow-x: auto;
      }
      table {
        border-collapse: collapse;
        min-width: 100%;
      }
      th,
      td {
        padding: var(--space-2);
        border-bottom: 1px solid var(--border);
        text-align: left;
        overflow-wrap: anywhere;
        vertical-align: top;
      }
      /* El concepto se queda fijo al desplazar la tabla en teléfono. */
      .fija {
        position: sticky;
        left: 0;
        background: Canvas;
        min-width: 10rem;
      }
      small {
        display: block;
        opacity: 0.75;
      }
      .frescura {
        display: flex;
        flex-direction: column;
        gap: var(--space-2);
      }
      .frescura h2 {
        margin: 0;
        font-size: inherit;
      }
      .lista-frescura {
        display: flex;
        flex-wrap: wrap;
        gap: var(--space-3);
        margin: 0;
        padding: 0;
        list-style: none;
      }
      .pie {
        display: flex;
        flex-wrap: wrap;
        align-items: center;
        gap: var(--space-3);
      }
    `,
  ],
  template: `
    <section class="tarjeta" aria-labelledby="portal-existencias">
      <h1 id="portal-existencias">Existencia en red</h1>
      <form class="filtros" novalidate (submit)="buscar($event)">
        @if (empresas().length > 1) {
          <div class="campo">
            <label for="ex-empresaId">Empresa</label>
            <select
              id="ex-empresaId"
              data-campo="empresaId"
              [attr.aria-invalid]="errores()['empresaId'] ? 'true' : null"
              [attr.aria-describedby]="errores()['empresaId'] ? 'ex-empresaId-error' : null"
              (change)="elegirEmpresa($event)"
            >
              <option value="" [selected]="!empresa()">Elija una empresa</option>
              @for (e of empresas(); track e.id) {
                <option [value]="e.id" [selected]="e.id === empresa()">{{ e.razonSocial }}</option>
              }
            </select>
            @if (errores()['empresaId']; as t) {
              <span id="ex-empresaId-error" class="error-campo" role="alert">{{ t }}</span>
            }
          </div>
        }
        <div class="campo">
          <label for="ex-q">Concepto (código o nombre)</label>
          <input
            id="ex-q"
            data-campo="q"
            type="search"
            autocomplete="off"
            [value]="q()"
            [attr.aria-invalid]="errores()['q'] ? 'true' : null"
            [attr.aria-describedby]="errores()['q'] ? 'ex-q-error' : null"
            (input)="q.set(valor($event))"
            (keydown.escape)="limpiar()"
          />
          @if (errores()['q']; as t) {
            <span id="ex-q-error" class="error-campo" role="alert">{{ t }}</span>
          }
        </div>
        <div class="campo">
          <label for="ex-sucursalId">Sucursal</label>
          <select id="ex-sucursalId" data-campo="sucursalId" (change)="sucursal.set(valor($event))">
            <option value="" [selected]="!sucursal()">Todas las sucursales</option>
            @for (s of sucursales(); track s.id) {
              <option [value]="s.id" [selected]="s.id === sucursal()">{{ s.nombre }}</option>
            }
          </select>
        </div>
        <div class="acciones">
          <button uiBoton type="submit" data-buscar>Buscar</button>
        </div>
      </form>

      <!-- La frescura llega también con la página vacía (contrato IT-761): no depende de que haya filas. -->
      @if (!cargando() && lineasDeFrescura().length) {
        <section class="frescura">
          <h2>{{ tituloFrescura }}</h2>
          <ul class="lista-frescura" aria-label="Qué tan al día están los datos" data-frescura>
            @for (l of lineasDeFrescura(); track l.sucursalId) {
              <li>
                <strong>{{ l.nombre }}</strong>
                <span data-estado>{{ l.estado }}</span>
                <span>{{ l.ultima }}</span>
              </li>
            }
          </ul>
        </section>
      }

      @if (cargando()) {
        <ui-esqueleto texto="Cargando las existencias" />
      } @else if (error(); as e) {
        <ui-estado-vacio
          variante="error"
          titulo="No se pudieron consultar las existencias"
          [descripcion]="e.texto"
          data-error-seccion
        >
          @if (e.reintentar) {
            <button uiBoton accion type="button" data-reintentar (click)="reintentar()">
              Reintentar
            </button>
          } @else {
            <button uiBoton accion type="button" data-de-nuevo (click)="enfocarBusqueda()">
              Cambiar la búsqueda
            </button>
          }
        </ui-estado-vacio>
      } @else if (!consultada()) {
        <ui-estado-vacio titulo="Escriba al menos 2 caracteres y busque un concepto">
          <button uiBoton accion type="button" data-de-nuevo (click)="enfocarBusqueda()">
            Escribir el concepto
          </button>
        </ui-estado-vacio>
      } @else if (filas().length === 0) {
        <ui-estado-vacio titulo="No hay conceptos con ese texto">
          <button uiBoton accion type="button" data-de-nuevo (click)="enfocarBusqueda()">
            Cambiar la búsqueda
          </button>
        </ui-estado-vacio>
      } @else {
        <div class="tabla">
          <table aria-label="Existencia en red por concepto y sucursal">
            <caption>
              Cada celda muestra la fecha y hora de su dato (hora de este equipo).
            </caption>
            <thead>
              <tr>
                <th scope="col" class="fija">Concepto</th>
                @for (c of columnas(); track c.id) {
                  <th scope="col">
                    {{ c.nombre }}
                    @if (c.marca) {
                      <small>{{ c.marca }}</small>
                    }
                  </th>
                }
              </tr>
            </thead>
            <tbody>
              @for (f of filas(); track f.conceptoId) {
                <tr data-concepto [attr.data-id]="f.conceptoId">
                  <th scope="row" class="fija">{{ f.codigo }} {{ f.nombre }}</th>
                  @for (c of f.celdas; track c.sucursalId) {
                    <td data-celda [attr.data-sucursal]="c.sucursalId">
                      {{ c.texto }}
                      @if (c.fecha) {
                        <small>{{ c.fecha }}</small>
                      }
                    </td>
                  }
                </tr>
              }
            </tbody>
          </table>
        </div>
        <nav class="pie" aria-label="Paginación de las existencias">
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
          <span data-total>{{ total() }} conceptos en total</span>
        </nav>
      }
    </section>
  `,
})
export class ExistenciasDelPortal {
  private readonly servicio = inject(ExistenciasServicio);
  private readonly org = inject(OrganizacionServicio);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);

  protected readonly empresas = signal<readonly Empresa[]>([]);
  protected readonly sucursales = signal<readonly Sucursal[]>([]);
  protected readonly empresa = signal('');
  protected readonly sucursal = signal('');
  protected readonly q = signal('');
  protected readonly errores = signal<Readonly<Record<string, string>>>({});

  protected readonly conceptos = signal<readonly ConceptoEnRed[]>([]);
  protected readonly cargando = signal(false);
  protected readonly consultada = signal(false);
  protected readonly error = signal<{ texto: string; reintentar: boolean } | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  protected readonly paginas = computed(() =>
    Math.max(1, Math.ceil(this.total() / TAMANO_DE_EXISTENCIAS)),
  );

  protected readonly tituloFrescura = TITULO_FRESCURA;
  /** Frescura de la última respuesta aplicada; cada búsqueda y cada página la reemplazan. */
  protected readonly frescura = signal<readonly FrescuraDeSucursal[]>([]);

  /** Columnas: las sucursales que trae la respuesta, en orden de aparición. */
  protected readonly columnas = computed<readonly Columna[]>(() => {
    const mapa = new Map<string, string>();
    for (const c of this.conceptos())
      for (const s of c.sucursales) if (!mapa.has(s.sucursalId)) mapa.set(s.sucursalId, s.nombre);
    return [...mapa].map(([id, nombre]) => {
      const f = this.frescura().find((x) => x.sucursalId === id);
      const marca = f && f.estado !== 'alDia' ? textoDeEstado(f.estado) : '';
      return { id, nombre, marca };
    });
  });

  /** Una línea por sucursal de la frescura. Sin nombre conocido: «Sucursal» y los 8 primeros caracteres del id. */
  protected readonly lineasDeFrescura = computed<readonly LineaDeFrescura[]>(() =>
    this.frescura().map((f) => {
      const enColumna = this.columnas().find((c) => c.id === f.sucursalId)?.nombre;
      const enCatalogo = this.sucursales().find((s) => s.id === f.sucursalId)?.nombre;
      const nombre = enColumna ?? enCatalogo ?? `Sucursal ${f.sucursalId.slice(0, 8)}`;
      const ultima = f.ultimaConexion
        ? `${TEXTO_ULTIMA_CONEXION}: ${formatearFechaHora(f.ultimaConexion)}`
        : TEXTO_SIN_CONEXION_REGISTRADA;
      return { sucursalId: f.sucursalId, nombre, estado: textoDeEstado(f.estado), ultima };
    }),
  );

  /** Una celda sin dato de la sucursal dice «Sin dato»: nunca se pinta como cero. */
  protected readonly filas = computed<readonly Fila[]>(() => {
    const cols = this.columnas();
    return this.conceptos().map((c) => ({
      conceptoId: c.conceptoId,
      codigo: c.codigo,
      nombre: c.nombre,
      celdas: cols.map((col) => {
        const s = c.sucursales.find((x) => x.sucursalId === col.id);
        return {
          sucursalId: col.id,
          texto: textoDeCelda(s),
          fecha: s ? formatearFechaHora(s.actualizadoEn) : '',
        };
      }),
    }));
  });

  /** Solo la respuesta de la última lectura pedida se aplica. */
  private lectura = 0;
  private buscado: Busqueda | null = null;

  constructor() {
    void this.iniciar();
  }

  protected valor(evento: Event): string {
    return (evento.target as HTMLInputElement | HTMLSelectElement).value;
  }

  private async iniciar(): Promise<void> {
    const r = await this.org.empresas();
    if (r.ok) this.empresas.set(r.valor);
    // Con una sola empresa el servidor la toma; con varias se espera a que se elija.
    if (!r.ok || r.valor.length <= 1) await this.cargarSucursales();
  }

  private async cargarSucursales(): Promise<void> {
    const r = await this.org.sucursales(this.empresa() || null);
    this.sucursales.set(r.ok ? r.valor : []);
  }

  protected async elegirEmpresa(evento: Event): Promise<void> {
    this.empresa.set(this.valor(evento));
    this.sucursal.set('');
    await this.cargarSucursales();
  }

  protected buscar(evento: Event): void {
    evento.preventDefault();
    void this.cargar();
  }

  protected reintentar(): void {
    void this.cargar();
  }

  protected ir(pagina: number): void {
    if (!this.buscado || pagina < 1 || pagina > this.paginas() || pagina === this.pagina()) return;
    this.pagina.set(pagina);
    void this.pedir(this.buscado, pagina);
  }

  /** Esc limpia el texto y el resultado; una respuesta que llegue después ya no se aplica. */
  protected limpiar(): void {
    ++this.lectura;
    this.q.set('');
    this.errores.set({});
    this.conceptos.set([]);
    this.total.set(0);
    this.frescura.set([]);
    this.pagina.set(1);
    this.consultada.set(false);
    this.error.set(null);
    this.cargando.set(false);
    this.buscado = null;
    this.enfocarBusqueda();
  }

  /** El botón del estado vacío desaparece: el foco pasa al campo de búsqueda antes. */
  protected enfocarBusqueda(): void {
    setTimeout(() => this.anfitrion.nativeElement.querySelector<HTMLElement>('#ex-q')?.focus());
  }

  /** Lo que falta se dice en el campo, sin llamar al servidor. */
  protected async cargar(): Promise<void> {
    const q = this.q().trim();
    const e: Record<string, string> = {};
    if (q.length < LARGO_MINIMO_DE_BUSQUEDA) e['q'] = MENSAJE_EXISTENCIAS_Q;
    if (this.empresas().length > 1 && !this.empresa()) e['empresaId'] = MENSAJE_EXISTENCIAS_EMPRESA;
    this.errores.set(e);
    if (Object.keys(e).length) {
      this.enfocarPrimerError(e);
      return;
    }
    this.pagina.set(1);
    await this.pedir({ q, empresaId: this.empresa(), sucursalId: this.sucursal() }, 1);
  }

  private async pedir(f: Busqueda, pagina: number): Promise<void> {
    const lectura = ++this.lectura;
    this.buscado = f;
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.servicio.buscar({
      q: f.q,
      empresaId: f.empresaId,
      sucursalId: f.sucursalId,
      pagina,
      tamano: TAMANO_DE_EXISTENCIAS,
    });
    if (lectura !== this.lectura) return;
    this.cargando.set(false);

    if (r.ok) {
      this.consultada.set(true);
      this.errores.set({});
      this.conceptos.set(r.valor.datos);
      this.total.set(r.valor.total);
      this.frescura.set(r.valor.frescura ?? []);
      return;
    }
    this.conceptos.set([]);
    this.total.set(0);
    this.frescura.set([]);
    const { estado, codigo, campos, mensaje } = r.error;
    if (campos && Object.keys(campos).length) {
      // Un 422 con campos (por ejemplo `q`) se dice en su campo; no es un resultado vacío.
      this.consultada.set(false);
      this.errores.set(campos);
      this.enfocarPrimerError(campos);
      return;
    }
    this.consultada.set(true);
    // Decide el código del cuerpo; el estado solo describe la red.
    if (codigo === CODIGO_EXISTENCIAS_SIN_PERMISO)
      this.error.set({ texto: MENSAJE_EXISTENCIAS_SIN_PERMISO, reintentar: false });
    else if (codigo === CODIGO_EXISTENCIAS_NO_EXISTE)
      this.error.set({ texto: MENSAJE_EXISTENCIAS_NO_EXISTE, reintentar: false });
    else
      this.error.set({
        texto: estado === 0 ? MENSAJE_EXISTENCIAS_RED : mensaje || MENSAJE_EXISTENCIAS_FALLO,
        reintentar: true,
      });
  }

  private enfocarPrimerError(campos: Readonly<Record<string, string>>): void {
    const primero = ORDEN.find((c) => campos[c]) ?? Object.keys(campos)[0];
    setTimeout(() =>
      this.anfitrion.nativeElement.querySelector<HTMLElement>(`[data-campo="${primero}"]`)?.focus(),
    );
  }
}
