import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { esMayor, esMenor, formatearCantidad, leerDecimal } from '@nucleo/comun/decimal';
import { formatearFechaHora, formatearMoneda } from '@nucleo/formato/formato';
import { Aviso } from '@ui/aviso/aviso';
import { Boton } from '@ui/boton/boton';
import { Campo } from '@ui/campo/campo';
import { EstadoVacio } from '@ui/estado-vacio/estado-vacio';
import { Esqueleto } from '@ui/esqueleto/esqueleto';
import { Insignia } from '@ui/insignia/insignia';
import { OrganizacionServicio } from '../organizacion.servicio';
import { PoliticaDePreciosServicio } from '../politica-de-precios.servicio';
import {
  MENSAJE_ELIGE_LISTA,
  MENSAJE_FECHA_FORMATO,
  MENSAJE_MINIMO_BAJO,
  MENSAJE_MINIMO_MAYOR,
  MENSAJE_POLITICA_GUARDADA,
  MENSAJE_POLITICA_SIN_CAMBIOS,
  MENSAJE_POLITICA_SIN_CONFIRMAR,
  MENSAJE_POLITICA_SOLO_LECTURA,
  MENSAJE_PORCENTAJE_FORMATO,
  MENSAJE_PORCENTAJE_OBLIGATORIO,
  MOTIVOS_FUERA_DE_POLITICA,
  TEXTO_BORRADOR,
  TEXTO_CATEGORIA_GANA,
} from '../politica-de-precios.tipos';
import type {
  AltaDePolitica,
  CambioDePolitica,
  PoliticaDePrecioSucursal,
  PrecioDeSucursalConocido,
  PrecioFueraDePolitica,
} from '../politica-de-precios.tipos';
import {
  CODIGO_PERMISO_DENEGADO,
  CODIGO_VERSION_OBSOLETA,
  MENSAJE_SIN_PERMISO_LISTA,
} from '../portal.mensajes';
import type { ErrorDelPortal } from '../portal.tipos';
import { ESTILOS_PORTAL } from './estilos';

const TAMANO = 25;
/** Al releer tras un 409 se busca la fila en la primera página de su lista: una lista tiene pocas políticas. */
const TAMANO_RELECTURA = 200;

type Formulario =
  | { readonly modo: 'alta' }
  | { readonly modo: 'cambio'; readonly actual: PoliticaDePrecioSucursal };

type VistaDePrecios =
  | { readonly tipo: 'conocidos'; readonly datos: readonly PrecioDeSucursalConocido[] }
  | { readonly tipo: 'fuera'; readonly datos: readonly PrecioFueraDePolitica[] };

type Seccion = 'politica' | 'precios';

type CampoDelFormulario = 'lista' | 'categoria' | 'minimo' | 'maximo' | 'desde';

/** Del campo del servidor al de la pantalla. */
const CAMPOS_DEL_SERVIDOR: Readonly<Record<string, CampoDelFormulario>> = {
  listaPrecioId: 'lista',
  categoriaId: 'categoria',
  variacionMinPct: 'minimo',
  variacionMaxPct: 'maximo',
  vigenteDesde: 'desde',
};

/** Un porcentaje con signo y punto decimal (hasta cuatro decimales); la coma no se acepta. `null` si no lo es. */
export function leerPorcentaje(texto: string): number | null {
  const t = texto.trim();
  const negativo = t.startsWith('-');
  const v = leerDecimal(negativo ? t.slice(1) : t);
  if (v === null) return null;
  return negativo ? -v : v;
}

/** `AAAA-MM-DD` o `AAAA-MM-DD HH:mm` en hora local, a ISO; `null` si no es una fecha real. */
export function aFechaIso(texto: string): string | null {
  const m = /^(\d{4})-(\d{2})-(\d{2})(?:[ T](\d{2}):(\d{2}))?$/.exec(texto.trim());
  if (!m) return null;
  const [, a, mes, d, h = '0', min = '0'] = m;
  const f = new Date(Number(a), Number(mes) - 1, Number(d), Number(h), Number(min));
  const real =
    f.getFullYear() === Number(a) &&
    f.getMonth() === Number(mes) - 1 &&
    f.getDate() === Number(d) &&
    f.getHours() === Number(h) &&
    f.getMinutes() === Number(min);
  return real ? f.toISOString() : null;
}

function mostrarFecha(iso: string): string {
  const f = new Date(iso);
  if (Number.isNaN(f.getTime())) return '';
  const dos = (n: number) => String(n).padStart(2, '0');
  return `${f.getFullYear()}-${dos(f.getMonth() + 1)}-${dos(f.getDate())} ${dos(f.getHours())}:${dos(f.getMinutes())}`;
}

/**
 * Política de precios del portal (SPEC-CAT-002 §5 y §6; SPEC-SYN-003 §6 «Política de precios»; IT-708). Pestaña «Política»:
 * tabla por lista y categoría con nombres, alta y cambio con mínimo y máximo obligatorios y sin valores por omisión (DP-26).
 * Pestaña «Precios de sucursal», solo lectura (DV2-10): sucursal obligatoria y «solo fuera de política» según el borrador.
 * Nunca se pide ni se muestra costo. Sin permisos en el cliente: decide el 403 del servidor ([NV], como IT-689).
 */
@Component({
  selector: 'app-portal-politica-de-precios',
  imports: [Aviso, Boton, Campo, EstadoVacio, Esqueleto, Insignia],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [
    ESTILOS_PORTAL,
    `
      .tarjeta {
        max-width: 64rem;
      }
      h2,
      p {
        margin: 0;
      }
      .seleccion {
        display: flex;
        flex-direction: column;
        gap: var(--space-1);
      }
      .casilla {
        display: flex;
        align-items: center;
        gap: var(--space-2);
        min-height: 2.75rem;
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
      .contenedor-tabla {
        overflow-x: auto;
      }
      table {
        width: 100%;
        border-collapse: collapse;
      }
      caption {
        text-align: start;
        padding-block-end: var(--space-2);
      }
      th,
      td {
        text-align: start;
        padding: var(--space-2);
        border-bottom: 1px solid var(--border);
        overflow-wrap: anywhere;
      }
      .numero {
        text-align: end;
        font-variant-numeric: tabular-nums;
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
      .pestanas {
        display: flex;
        gap: var(--space-2);
        border-bottom: 1px solid var(--border);
      }
      [role='tab'] {
        min-height: 2.75rem;
        padding: var(--space-2) var(--space-3);
        border: 0;
        border-bottom: 3px solid transparent;
        background: inherit;
        color: inherit;
        font: inherit;
        cursor: pointer;
      }
      [role='tab'][aria-selected='true'] {
        border-bottom-color: currentColor;
        font-weight: 600;
      }
      .seccion {
        display: flex;
        flex-direction: column;
        gap: var(--space-4);
        padding-block-start: var(--space-4);
      }
    `,
  ],
  template: `
    <section class="tarjeta" aria-labelledby="portal-politica">
      <h1 id="portal-politica" tabindex="-1">Política de precios</h1>
      <ui-aviso tono="informacion" data-borrador>{{ textoBorrador }}</ui-aviso>
      @if (empresas().length > 1) {
        <div class="seleccion">
          <label for="portal-politica-empresa">Empresa</label>
          <select id="portal-politica-empresa" (change)="elegirEmpresa($event)">
            @for (e of empresas(); track e.id) {
              <option [value]="e.id" [selected]="e.id === empresa()">{{ e.nombre }}</option>
            }
          </select>
        </div>
      }
      <div role="tablist" aria-label="Secciones de la política de precios" class="pestanas">
        @for (p of pestanas; track p.clave; let i = $index) {
          <button
            type="button"
            role="tab"
            [id]="'portal-politica-pestana-' + p.clave"
            aria-controls="portal-politica-panel"
            [attr.aria-selected]="pestana() === p.clave"
            [tabIndex]="pestana() === p.clave ? 0 : -1"
            (click)="pestana.set(p.clave)"
            (keydown)="teclaEnPestanas($event, i)"
          >
            {{ p.etiqueta }}
          </button>
        }
      </div>
      <div
        role="tabpanel"
        id="portal-politica-panel"
        [attr.aria-labelledby]="'portal-politica-pestana-' + pestana()"
      >
        @if (pestana() === 'precios') {
          <div class="seccion" data-seccion-precios>
            <div class="seleccion">
              <label for="portal-politica-sucursal">Sucursal (obligatoria)</label>
              <select id="portal-politica-sucursal" (change)="elegirSucursal($event)">
                <option value="" [selected]="!sucursal()">Elige la sucursal</option>
                @for (s of sucursales(); track s.id) {
                  <option [value]="s.id" [selected]="s.id === sucursal()">{{ s.nombre }}</option>
                }
              </select>
            </div>
            <label class="casilla">
              <input
                type="checkbox"
                data-solo-fuera
                [checked]="soloFuera()"
                (change)="cambiarSoloFuera($event)"
              />
              Solo fuera de política (según el borrador)
            </label>
            @if (!sucursal()) {
              <p data-sin-sucursal>Elige una sucursal para ver sus precios.</p>
            } @else if (cargandoPrecios()) {
              <ui-esqueleto texto="Cargando los precios de la sucursal" />
            } @else if (errorPrecios(); as texto) {
              <ui-estado-vacio
                variante="error"
                titulo="No se pudieron cargar los precios de la sucursal"
                [descripcion]="texto"
              >
                <button uiBoton accion type="button" (click)="consultarPreciosDeNuevo()">
                  Consultar de nuevo
                </button>
              </ui-estado-vacio>
            } @else if (vista(); as v) {
              @if (v.datos.length === 0) {
                <ui-estado-vacio
                  [titulo]="
                    v.tipo === 'fuera'
                      ? 'No hay precios fuera de política'
                      : 'La sucursal no tiene precios propios conocidos'
                  "
                >
                  <button uiBoton accion type="button" (click)="consultarPreciosDeNuevo()">
                    Consultar de nuevo
                  </button>
                </ui-estado-vacio>
              } @else {
                <ul class="lista" aria-label="Precios de la sucursal">
                  @if (v.tipo === 'conocidos') {
                    @for (p of v.datos; track p.id) {
                      <li class="fila" data-precio>
                        <span>{{ p.concepto.codigo }} · {{ p.concepto.nombre }}</span>
                        <span>{{ nombreLista(p.listaPrecioId) }}</span>
                        <span>{{ moneda(p.importe) }}, desde {{ fecha(p.vigenteDesde) }}</span>
                        <span data-conocido>conocido el {{ fecha(p.conocidoEn) }}</span>
                      </li>
                    }
                  } @else {
                    @for (p of v.datos; track p.id) {
                      <li class="fila" data-precio data-fuera>
                        <span>{{ p.concepto.codigo }} · {{ p.concepto.nombre }}</span>
                        <span>{{ nombreLista(p.listaPrecioId) }}</span>
                        <span>{{ moneda(p.importe) }}, desde {{ fecha(p.vigenteDesde) }}</span>
                        <span data-motivo>{{ motivoDe(p.motivo) }}</span>
                        @if (p.rango; as r) {
                          <span data-rango
                            >rango de {{ moneda(r.minimo) }} a {{ moneda(r.maximo) }}</span
                          >
                        }
                        @if (p.precioEmpresa !== null && p.precioEmpresa !== undefined) {
                          <span>precio de la empresa {{ moneda(p.precioEmpresa) }}</span>
                        }
                      </li>
                    }
                  }
                </ul>
                <nav class="pie" aria-label="Paginación de los precios de la sucursal">
                  <button
                    uiBoton
                    type="button"
                    variante="fantasma"
                    data-anterior-precios
                    [attr.aria-disabled]="paginaPrecios() <= 1"
                    (click)="irPrecios(paginaPrecios() - 1)"
                  >
                    Anterior
                  </button>
                  <span aria-live="polite">{{ paginaPrecios() }} de {{ paginasPrecios() }}</span>
                  <button
                    uiBoton
                    type="button"
                    variante="fantasma"
                    data-siguiente-precios
                    [attr.aria-disabled]="paginaPrecios() >= paginasPrecios()"
                    (click)="irPrecios(paginaPrecios() + 1)"
                  >
                    Siguiente
                  </button>
                </nav>
              }
            }
          </div>
        } @else {
          <div class="seccion" data-seccion-politica>
            <p>{{ textoCategoriaGana }}</p>
            @if (soloLectura()) {
              <ui-aviso tono="advertencia" data-solo-lectura>{{ textoSoloLectura }}</ui-aviso>
            }
            @if (guardada()) {
              <ui-aviso tono="correcto" data-guardada>{{ textoGuardada }}</ui-aviso>
            }
            <div class="seleccion">
              <label for="portal-politica-filtro-lista">Lista de precios</label>
              <select id="portal-politica-filtro-lista" (change)="filtrarLista($event)">
                <option value="" [selected]="!filtroLista()">Todas las listas</option>
                @for (l of listas(); track l.id) {
                  <option [value]="l.id" [selected]="l.id === filtroLista()">{{ l.nombre }}</option>
                }
              </select>
            </div>
            <div class="acciones">
              <button data-actualizar uiBoton type="button" (click)="cargar()">Actualizar</button>
              @if (!soloLectura()) {
                <button data-nueva uiBoton variante="primario" type="button" (click)="abrirAlta()">
                  Nueva política
                </button>
              }
            </div>
            @if (formulario(); as f) {
              <section
                class="panel"
                data-formulario
                aria-labelledby="portal-politica-formulario"
                tabindex="-1"
                (keydown.escape)="cancelar()"
              >
                <h2 id="portal-politica-formulario" tabindex="-1" data-titulo-formulario>
                  @if (f.modo === 'cambio') {
                    Cambiar la política de {{ nombreLista(f.actual.listaPrecioId) }},
                    {{ nombreCategoria(f.actual.categoriaId) }}
                  } @else {
                    Nueva política
                  }
                </h2>
                @if (avisoFormulario(); as texto) {
                  <ui-aviso tono="peligro" data-aviso-formulario>{{ texto }}</ui-aviso>
                }
                @if (f.modo === 'alta') {
                  <div class="seleccion">
                    <label for="portal-politica-lista">Lista de precios</label>
                    <select
                      id="portal-politica-lista"
                      data-campo-lista
                      [disabled]="congelado() !== null"
                      [attr.aria-invalid]="errores()['lista'] ? 'true' : null"
                      [attr.aria-describedby]="
                        errores()['lista'] ? 'portal-politica-lista-error' : null
                      "
                      (change)="fLista.set(valorDe($event))"
                    >
                      <option value="" [selected]="!fLista()">Elige la lista</option>
                      @for (l of listas(); track l.id) {
                        <option [value]="l.id" [selected]="l.id === fLista()">
                          {{ l.nombre }}
                        </option>
                      }
                    </select>
                    @if (errores()['lista']; as e) {
                      <p class="error" id="portal-politica-lista-error" role="alert">{{ e }}</p>
                    }
                  </div>
                  <div class="seleccion">
                    <label for="portal-politica-categoria">Categoría</label>
                    <select
                      id="portal-politica-categoria"
                      [disabled]="congelado() !== null"
                      [attr.aria-invalid]="errores()['categoria'] ? 'true' : null"
                      (change)="fCategoria.set(valorDe($event))"
                    >
                      <option value="" [selected]="!fCategoria()">Toda la lista</option>
                      @for (c of categorias(); track c.id) {
                        <option [value]="c.id" [selected]="c.id === fCategoria()">
                          {{ c.nombre }}
                        </option>
                      }
                    </select>
                    @if (errores()['categoria']; as e) {
                      <p class="error" role="alert">{{ e }}</p>
                    }
                  </div>
                }
                <ui-campo
                  data-campo-minimo
                  etiqueta="Variación mínima (%)"
                  [(valor)]="fMinimo"
                  [error]="errores()['minimo'] ?? null"
                  [deshabilitado]="congelado() !== null"
                />
                <ui-campo
                  data-campo-maximo
                  etiqueta="Variación máxima (%)"
                  [(valor)]="fMaximo"
                  [error]="errores()['maximo'] ?? null"
                  [deshabilitado]="congelado() !== null"
                />
                <label class="casilla">
                  <input
                    type="checkbox"
                    data-campo-activa
                    [checked]="fActiva()"
                    [disabled]="congelado() !== null"
                    (change)="fActiva.set(marcada($event))"
                  />
                  Activa
                </label>
                <ui-campo
                  data-campo-desde
                  etiqueta="Vigente desde (AAAA-MM-DD HH:mm; vacío: de inmediato)"
                  [(valor)]="fDesde"
                  [error]="errores()['desde'] ?? null"
                  [deshabilitado]="congelado() !== null"
                />
                <div class="acciones">
                  <button
                    uiBoton
                    variante="primario"
                    type="button"
                    data-guardar
                    [attr.aria-disabled]="guardando()"
                    (click)="guardar()"
                  >
                    {{ congelado() ? 'Reintentar el mismo envío' : 'Guardar en el borrador' }}
                  </button>
                  <button
                    uiBoton
                    variante="fantasma"
                    type="button"
                    data-cancelar
                    (click)="cancelar()"
                  >
                    Cancelar
                  </button>
                </div>
              </section>
            }
            @if (cargando()) {
              <ui-esqueleto texto="Cargando las políticas" />
            } @else if (error(); as texto) {
              <ui-estado-vacio
                variante="error"
                titulo="No se pudieron cargar las políticas"
                [descripcion]="texto"
                data-error-lista
              >
                <button uiBoton accion type="button" (click)="consultarDeNuevo()">
                  Consultar de nuevo
                </button>
              </ui-estado-vacio>
            } @else if (politicas().length === 0) {
              <ui-estado-vacio titulo="No hay políticas de precio de sucursal" data-vacio>
                <button uiBoton accion type="button" (click)="consultarDeNuevo()">
                  Consultar de nuevo
                </button>
              </ui-estado-vacio>
            } @else {
              <div class="contenedor-tabla">
                <table data-tabla-politicas>
                  <caption>
                    Políticas por lista y categoría
                  </caption>
                  <thead>
                    <tr>
                      <th scope="col">Lista</th>
                      <th scope="col">Categoría</th>
                      <th scope="col" class="numero">Mínimo</th>
                      <th scope="col" class="numero">Máximo</th>
                      <th scope="col">Estado</th>
                      <th scope="col">Vigente desde</th>
                      @if (!soloLectura()) {
                        <th scope="col">Acción</th>
                      }
                    </tr>
                  </thead>
                  <tbody>
                    @for (p of politicas(); track p.id) {
                      <tr data-politica [attr.data-id]="p.id">
                        <td>{{ nombreLista(p.listaPrecioId) }}</td>
                        <td>{{ nombreCategoria(p.categoriaId) }}</td>
                        <td class="numero">{{ pct(p.variacionMinPct) }}</td>
                        <td class="numero">{{ pct(p.variacionMaxPct) }}</td>
                        <td>
                          <ui-insignia
                            [tono]="p.activa ? 'correcto' : 'neutra'"
                            [texto]="p.activa ? 'Activa' : 'Inactiva'"
                          />
                        </td>
                        <td>{{ fecha(p.vigenteDesde) }}</td>
                        @if (!soloLectura()) {
                          <td>
                            <button
                              uiBoton
                              type="button"
                              data-cambiar
                              [attr.aria-label]="
                                'Cambiar la política de ' +
                                nombreLista(p.listaPrecioId) +
                                ', ' +
                                nombreCategoria(p.categoriaId)
                              "
                              (click)="abrirCambio(p)"
                            >
                              Cambiar
                            </button>
                          </td>
                        }
                      </tr>
                    }
                  </tbody>
                </table>
              </div>
              <nav class="pie" aria-label="Paginación de las políticas">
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
                <span aria-live="polite">{{ pagina() }} de {{ paginas() }}</span>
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
                <span>{{ total() }} en total</span>
              </nav>
            }
          </div>
        }
      </div>
    </section>
  `,
})
export class PoliticaDePreciosDelPortal {
  private readonly servicio = inject(PoliticaDePreciosServicio);
  private readonly org = inject(OrganizacionServicio);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly fecha = formatearFechaHora;
  protected readonly moneda = (v: number) => formatearMoneda(v);
  protected readonly pct = (v: number) => `${formatearCantidad(v)} %`;
  protected readonly textoBorrador = TEXTO_BORRADOR;
  protected readonly textoCategoriaGana = TEXTO_CATEGORIA_GANA;
  protected readonly textoSoloLectura = MENSAJE_POLITICA_SOLO_LECTURA;
  protected readonly textoGuardada = MENSAJE_POLITICA_GUARDADA;
  protected readonly pestanas: readonly { clave: Seccion; etiqueta: string }[] = [
    { clave: 'politica', etiqueta: 'Política' },
    { clave: 'precios', etiqueta: 'Precios de sucursal' },
  ];
  protected readonly pestana = signal<Seccion>('politica');

  protected readonly empresas = signal<readonly { id: string; nombre: string }[]>([]);
  protected readonly empresa = signal('');
  private readonly nombresDeLista = signal<ReadonlyMap<string, string>>(new Map());
  private readonly nombresDeCategoria = signal<ReadonlyMap<string, string>>(new Map());
  protected readonly listas = computed(() =>
    [...this.nombresDeLista()].map(([id, nombre]) => ({ id, nombre })),
  );
  protected readonly categorias = computed(() =>
    [...this.nombresDeCategoria()].map(([id, nombre]) => ({ id, nombre })),
  );

  // Pestaña «Política».
  protected readonly politicas = signal<readonly PoliticaDePrecioSucursal[]>([]);
  protected readonly cargando = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly filtroLista = signal('');
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  protected readonly paginas = computed(() => Math.max(1, Math.ceil(this.total() / TAMANO)));
  protected readonly soloLectura = signal(false);
  protected readonly guardada = signal(false);

  protected readonly formulario = signal<Formulario | null>(null);
  protected readonly fLista = signal('');
  protected readonly fCategoria = signal('');
  protected readonly fMinimo = signal('');
  protected readonly fMaximo = signal('');
  protected readonly fActiva = signal(true);
  protected readonly fDesde = signal('');
  private fechaMostrada = '';
  protected readonly errores = signal<Partial<Record<CampoDelFormulario, string>>>({});
  protected readonly avisoFormulario = signal<string | null>(null);
  protected readonly guardando = signal(false);
  /** Cuerpo de un envío sin respuesta: se repite igual hasta que un 2xx, 409 o 422 lo resuelva (L27). */
  protected readonly congelado = signal<AltaDePolitica | CambioDePolitica | null>(null);
  private focoPrevio: string | null = null;

  // Pestaña «Precios de sucursal».
  protected readonly sucursales = signal<readonly { id: string; nombre: string }[]>([]);
  protected readonly sucursal = signal('');
  protected readonly soloFuera = signal(false);
  protected readonly vista = signal<VistaDePrecios | null>(null);
  protected readonly cargandoPrecios = signal(false);
  protected readonly errorPrecios = signal<string | null>(null);
  protected readonly paginaPrecios = signal(1);
  protected readonly totalPrecios = signal(0);
  protected readonly paginasPrecios = computed(() =>
    Math.max(1, Math.ceil(this.totalPrecios() / TAMANO)),
  );

  /** Solo la respuesta de la última lectura pedida se aplica. */
  private lectura = 0;
  private lecturaPrecios = 0;
  private lecturaNombres = 0;

  constructor() {
    void this.iniciar();
  }

  /** Pestañas propias (la guarda del paquete inicial no lista el portal): flechas, Inicio y Fin mueven y eligen. */
  protected teclaEnPestanas(e: KeyboardEvent, i: number): void {
    const n = this.pestanas.length;
    const destino =
      e.key === 'ArrowRight'
        ? (i + 1) % n
        : e.key === 'ArrowLeft'
          ? (i - 1 + n) % n
          : e.key === 'Home'
            ? 0
            : e.key === 'End'
              ? n - 1
              : -1;
    const p = this.pestanas[destino];
    if (!p) return;
    e.preventDefault();
    this.pestana.set(p.clave);
    setTimeout(() => this.enfocar(`#portal-politica-pestana-${p.clave}`));
  }

  private async iniciar(): Promise<void> {
    const r = await this.org.empresas();
    if (r.ok) {
      this.empresas.set(r.valor.map((e) => ({ id: e.id, nombre: e.razonSocial })));
      this.empresa.set(r.valor[0]?.id ?? '');
    }
    void this.cargarNombres();
    void this.cargar();
  }

  private empresaPedida(): string | undefined {
    return this.empresa() || undefined;
  }

  protected nombreLista(id: string): string {
    return this.nombresDeLista().get(id) ?? id;
  }

  protected nombreCategoria(id: string | null): string {
    return id === null ? 'Toda la lista' : (this.nombresDeCategoria().get(id) ?? id);
  }

  protected motivoDe(m: string): string {
    return MOTIVOS_FUERA_DE_POLITICA[m] ?? m;
  }

  protected valorDe(evento: Event): string {
    return (evento.target as HTMLSelectElement).value;
  }

  protected marcada(evento: Event): boolean {
    return (evento.target as HTMLInputElement).checked;
  }

  private async cargarNombres(): Promise<void> {
    const lectura = ++this.lecturaNombres;
    const empresa = this.empresaPedida();
    const [l, c, s] = await Promise.all([
      this.servicio.listas(empresa),
      this.servicio.categorias(empresa),
      this.org.sucursales(empresa),
    ]);
    if (lectura !== this.lecturaNombres) return;
    this.nombresDeLista.set(l.ok ? new Map(l.valor.map((x) => [x.id, x.nombre])) : new Map());
    this.nombresDeCategoria.set(c.ok ? new Map(c.valor.map((x) => [x.id, x.nombre])) : new Map());
    this.sucursales.set(
      s.ok
        ? s.valor
            .map((x) => ({ id: x.id, nombre: x.nombre }))
            .sort((a, b) => a.nombre.localeCompare(b.nombre, 'es'))
        : [],
    );
  }

  protected elegirEmpresa(evento: Event): void {
    this.empresa.set(this.valorDe(evento));
    this.filtroLista.set('');
    this.pagina.set(1);
    this.sucursal.set('');
    this.vista.set(null);
    // El «solo lectura» es de la empresa que lo dio: la nueva se prueba con su propio permiso.
    this.soloLectura.set(false);
    this.cerrarFormulario(false);
    void this.cargarNombres();
    void this.cargar();
  }

  protected filtrarLista(evento: Event): void {
    this.filtroLista.set(this.valorDe(evento));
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

  protected consultarPreciosDeNuevo(): void {
    this.enfocar('#portal-politica-sucursal');
    void this.cargarPrecios();
  }

  protected async cargar(): Promise<void> {
    const lectura = ++this.lectura;
    this.cargando.set(true);
    const r = await this.servicio.politicas({
      empresaId: this.empresaPedida(),
      listaPrecioId: this.filtroLista() || undefined,
      pagina: this.pagina(),
      tamano: TAMANO,
    });
    if (lectura !== this.lectura) return;
    this.cargando.set(false);
    if (!r.ok) {
      // Un 403 no es una lista vacía (mutación 4).
      this.politicas.set([]);
      this.total.set(0);
      this.error.set(
        r.error.codigo === CODIGO_PERMISO_DENEGADO ? MENSAJE_SIN_PERMISO_LISTA : r.error.mensaje,
      );
      return;
    }
    this.error.set(null);
    this.politicas.set(r.valor.datos);
    this.total.set(r.valor.total);
  }

  protected abrirAlta(): void {
    if (this.soloLectura()) return;
    this.focoPrevio = null;
    this.prepararFormulario({ modo: 'alta' });
    // DP-26: sin valores por omisión para mínimo y máximo.
    this.fLista.set(this.filtroLista());
    this.fCategoria.set('');
    this.fMinimo.set('');
    this.fMaximo.set('');
    this.fActiva.set(true);
    this.fDesde.set('');
    this.fechaMostrada = '';
    setTimeout(() => this.enfocar('[data-campo-lista]'));
  }

  protected abrirCambio(p: PoliticaDePrecioSucursal): void {
    if (this.soloLectura()) return;
    this.focoPrevio = p.id;
    this.prepararFormulario({ modo: 'cambio', actual: p });
    this.llenarCon(p);
    setTimeout(() => this.enfocar('[data-campo-minimo] input'));
  }

  private prepararFormulario(f: Formulario): void {
    this.formulario.set(f);
    this.errores.set({});
    this.avisoFormulario.set(null);
    this.congelado.set(null);
    this.guardada.set(false);
  }

  private llenarCon(p: PoliticaDePrecioSucursal): void {
    this.fMinimo.set(String(p.variacionMinPct));
    this.fMaximo.set(String(p.variacionMaxPct));
    this.fActiva.set(p.activa);
    this.fechaMostrada = mostrarFecha(p.vigenteDesde);
    this.fDesde.set(this.fechaMostrada);
  }

  protected cancelar(): void {
    if (this.guardando()) return;
    this.cerrarFormulario(true);
  }

  private cerrarFormulario(devolverFoco: boolean): void {
    if (!this.formulario()) return;
    const id = this.focoPrevio;
    this.formulario.set(null);
    this.congelado.set(null);
    this.focoPrevio = null;
    if (devolverFoco) setTimeout(() => this.devolverFoco(id));
  }

  /** Al botón «Cambiar» de la fila, o a «Nueva política», o a «Actualizar». */
  private devolverFoco(id: string | null): void {
    const fila = Array.from(
      this.anfitrion.nativeElement.querySelectorAll<HTMLElement>('[data-politica]'),
    ).find((f) => f.dataset['id'] === id);
    (
      fila?.querySelector<HTMLElement>('[data-cambiar]') ??
      this.anfitrion.nativeElement.querySelector<HTMLElement>('[data-nueva]') ??
      this.anfitrion.nativeElement.querySelector<HTMLElement>('[data-actualizar]')
    )?.focus();
  }

  /** Valida y arma el cuerpo; `null` si hay errores o no hay cambios. */
  private armar(f: Formulario): AltaDePolitica | CambioDePolitica | null {
    const errores: Partial<Record<CampoDelFormulario, string>> = {};
    if (f.modo === 'alta' && !this.fLista()) errores.lista = MENSAJE_ELIGE_LISTA;
    const min = this.porcentaje(this.fMinimo(), 'minimo', errores);
    const max = this.porcentaje(this.fMaximo(), 'maximo', errores);
    if (min !== null && max !== null) {
      if (esMenor(min, -100)) errores.minimo = MENSAJE_MINIMO_BAJO;
      else if (esMayor(min, max)) errores.minimo = MENSAJE_MINIMO_MAYOR;
    }
    const texto = this.fDesde().trim();
    const tocada = texto !== this.fechaMostrada && texto !== '';
    const desde = tocada ? aFechaIso(texto) : undefined;
    if (desde === null) errores.desde = MENSAJE_FECHA_FORMATO;
    this.errores.set(errores);
    if (Object.keys(errores).length || min === null || max === null || desde === null) {
      setTimeout(() => this.enfocarPrimerError());
      return null;
    }
    if (f.modo === 'alta') {
      return {
        listaPrecioId: this.fLista(),
        ...(this.fCategoria() ? { categoriaId: this.fCategoria() } : {}),
        variacionMinPct: min,
        variacionMaxPct: max,
        activa: this.fActiva(),
        ...(desde ? { vigenteDesde: desde } : {}),
      };
    }
    const a = f.actual;
    const cambios = {
      ...(esMayor(min, a.variacionMinPct) || esMenor(min, a.variacionMinPct)
        ? { variacionMinPct: min }
        : {}),
      ...(esMayor(max, a.variacionMaxPct) || esMenor(max, a.variacionMaxPct)
        ? { variacionMaxPct: max }
        : {}),
      ...(this.fActiva() !== a.activa ? { activa: this.fActiva() } : {}),
      ...(desde ? { vigenteDesde: desde } : {}),
    };
    if (!Object.keys(cambios).length) {
      this.avisoFormulario.set(MENSAJE_POLITICA_SIN_CAMBIOS);
      return null;
    }
    return {
      listaPrecioId: a.listaPrecioId,
      ...(a.categoriaId ? { categoriaId: a.categoriaId } : {}),
      version: a.version,
      ...cambios,
    };
  }

  private porcentaje(
    texto: string,
    campo: 'minimo' | 'maximo',
    errores: Partial<Record<CampoDelFormulario, string>>,
  ): number | null {
    if (!texto.trim()) {
      errores[campo] = MENSAJE_PORCENTAJE_OBLIGATORIO;
      return null;
    }
    const v = leerPorcentaje(texto);
    if (v === null) errores[campo] = MENSAJE_PORCENTAJE_FORMATO;
    return v;
  }

  protected async guardar(): Promise<void> {
    const f = this.formulario();
    if (!f || this.guardando() || this.soloLectura()) return;
    this.avisoFormulario.set(null);
    const cuerpo = this.congelado() ?? this.armar(f);
    if (!cuerpo) return;
    this.guardando.set(true);
    const r = await this.servicio.fijar(this.empresaPedida(), cuerpo);
    this.guardando.set(false);
    if (this.formulario() !== f) {
      void this.cargar();
      return;
    }
    if (r.ok) {
      const id = this.focoPrevio;
      this.cerrarFormulario(false);
      this.guardada.set(true);
      await this.cargar();
      setTimeout(() => this.devolverFoco(id));
      return;
    }
    await this.alFallar(f, cuerpo, r.error);
  }

  private async alFallar(
    f: Formulario,
    cuerpo: AltaDePolitica | CambioDePolitica,
    e: ErrorDelPortal,
  ): Promise<void> {
    if (e.estado === 0 || e.estado === -1) {
      this.congelado.set(cuerpo);
      this.avisoFormulario.set(MENSAJE_POLITICA_SIN_CONFIRMAR);
      return;
    }
    this.congelado.set(null);
    if (e.codigo === CODIGO_PERMISO_DENEGADO) {
      this.soloLectura.set(true);
      this.cerrarFormulario(false);
      setTimeout(() => this.enfocar('#portal-politica'));
      return;
    }
    if (e.codigo === CODIGO_VERSION_OBSOLETA || e.estado === 409) {
      await this.releerFila(f, cuerpo, e.mensaje);
      return;
    }
    if (e.estado === 422 && e.campos) {
      const errores: Partial<Record<CampoDelFormulario, string>> = {};
      const sueltos: string[] = [];
      for (const [campo, texto] of Object.entries(e.campos)) {
        const propio = CAMPOS_DEL_SERVIDOR[campo];
        if (propio && (f.modo === 'alta' || (propio !== 'lista' && propio !== 'categoria')))
          errores[propio] = texto;
        else sueltos.push(texto);
      }
      this.errores.set(errores);
      if (sueltos.length) this.avisoFormulario.set(`${e.mensaje} ${sueltos.join(' ')}`);
      setTimeout(() => this.enfocarPrimerError());
      return;
    }
    this.avisoFormulario.set(e.mensaje);
  }

  /**
   * 409: no se reenvía. Se vuelve a leer la fila de esa lista y categoría y se avisa; lo escrito por el usuario se conserva
   * y la nueva `version` queda lista para guardar otra vez (L27). En un alta que otra persona ganó, pasa a cambio.
   */
  private async releerFila(
    f: Formulario,
    cuerpo: AltaDePolitica | CambioDePolitica,
    mensaje: string,
  ): Promise<void> {
    void this.cargar();
    const r = await this.servicio.politicas({
      empresaId: this.empresaPedida(),
      listaPrecioId: cuerpo.listaPrecioId,
      pagina: 1,
      tamano: TAMANO_RELECTURA,
    });
    if (this.formulario() !== f) return;
    const categoria = cuerpo.categoriaId ?? null;
    const nueva = r.ok
      ? r.valor.datos.find(
          (p) => p.listaPrecioId === cuerpo.listaPrecioId && p.categoriaId === categoria,
        )
      : undefined;
    if (!nueva) {
      this.avisoFormulario.set(r.ok ? mensaje : r.error.mensaje);
      return;
    }
    const minimo = this.fMinimo();
    const maximo = this.fMaximo();
    const activa = this.fActiva();
    const desde = this.fDesde();
    const desdeTocada = desde.trim() !== this.fechaMostrada;
    this.formulario.set({ modo: 'cambio', actual: nueva });
    this.focoPrevio = nueva.id;
    this.fechaMostrada = mostrarFecha(nueva.vigenteDesde);
    this.fMinimo.set(minimo);
    this.fMaximo.set(maximo);
    this.fActiva.set(activa);
    this.fDesde.set(desdeTocada ? desde : this.fechaMostrada);
    this.avisoFormulario.set(
      `${mensaje} Ahora: mínimo ${this.pct(nueva.variacionMinPct)}, máximo ${this.pct(nueva.variacionMaxPct)}, ${nueva.activa ? 'activa' : 'inactiva'}.`,
    );
  }

  // Pestaña «Precios de sucursal».

  protected elegirSucursal(evento: Event): void {
    this.sucursal.set(this.valorDe(evento));
    this.paginaPrecios.set(1);
    void this.cargarPrecios();
  }

  protected cambiarSoloFuera(evento: Event): void {
    this.soloFuera.set(this.marcada(evento));
    this.paginaPrecios.set(1);
    void this.cargarPrecios();
  }

  protected irPrecios(pagina: number): void {
    if (pagina < 1 || pagina > this.paginasPrecios() || pagina === this.paginaPrecios()) return;
    this.paginaPrecios.set(pagina);
    void this.cargarPrecios();
  }

  private async cargarPrecios(): Promise<void> {
    const lectura = ++this.lecturaPrecios;
    const sucursalId = this.sucursal();
    if (!sucursalId) {
      this.vista.set(null);
      this.cargandoPrecios.set(false);
      return;
    }
    this.cargandoPrecios.set(true);
    const filtro = {
      empresaId: this.empresaPedida(),
      sucursalId,
      pagina: this.paginaPrecios(),
      tamano: TAMANO,
    };
    const fuera = this.soloFuera();
    const r = fuera
      ? await this.servicio.preciosFueraDePolitica(filtro)
      : await this.servicio.preciosConocidos(filtro);
    if (lectura !== this.lecturaPrecios) return;
    this.cargandoPrecios.set(false);
    if (!r.ok) {
      this.vista.set(null);
      this.totalPrecios.set(0);
      this.errorPrecios.set(
        r.error.codigo === CODIGO_PERMISO_DENEGADO ? MENSAJE_SIN_PERMISO_LISTA : r.error.mensaje,
      );
      return;
    }
    this.errorPrecios.set(null);
    this.totalPrecios.set(r.valor.total);
    this.vista.set(
      fuera
        ? { tipo: 'fuera', datos: r.valor.datos as readonly PrecioFueraDePolitica[] }
        : { tipo: 'conocidos', datos: r.valor.datos as readonly PrecioDeSucursalConocido[] },
    );
  }

  private enfocarPrimerError(): void {
    const e = this.errores();
    const selector = e.lista
      ? '[data-campo-lista]'
      : e.minimo
        ? '[data-campo-minimo] input'
        : e.maximo
          ? '[data-campo-maximo] input'
          : e.desde
            ? '[data-campo-desde] input'
            : null;
    if (selector) this.enfocar(selector);
  }

  private enfocar(selector: string): void {
    this.anfitrion.nativeElement.querySelector<HTMLElement>(selector)?.focus();
  }
}
