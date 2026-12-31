import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { IntentoLogico, SesionServicio, tienePermiso } from '@nucleo';
import { EnvioCongelado, EnvioResuelto } from '@nucleo/comun/envio-congelado';
import { CatalogoServicio } from '@nucleo/catalogo';
import { InventariosServicio } from '@nucleo/inventarios';
import type { CapturaDeConteo, Conteo, ErrorDeApi, LineaDeConteo } from '@nucleo/inventarios';
import {
  Aviso,
  Boton,
  Campo,
  EstadoVacio,
  Insignia,
  NotificacionServicio,
  SuperposicionServicio,
} from '@ui';
import { Busqueda } from '@ui/pesados';
import { confirmar } from '../administracion/compartido/confirmacion';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { mostrarFecha } from '../ter-cat/comun';
import { pedirMotivo } from '../ter-cat/motivo';
import { AlmacenesDeInv } from './almacenes.servicio';
import { esIgual, esMayor, sumar } from '@nucleo/comun/decimal';
import {
  aCantidad,
  cantidad,
  conMensajeDeConflicto,
  errorDeCantidad,
  persona,
  textoDelCampo,
  vaciarCampo,
} from './comun-inv';
import { ETIQUETA_DE_CONTEO, TONO_DE_CONTEO } from './conteos';
import { capturaDeLaSesion } from './captura-sesion';
import { PERMISOS_INV } from './permisos';

export const TAMANO_DE_LINEAS = 50;

/**
 * Una captura por guardar, como INTENCIÓN y no como total (IT-030, revisión): «sumar N» (cada lectura del lector) o
 * «reemplazar por N» (una cantidad escrita). El total que viaja se calcula al enviar con la última lectura del servidor
 * (`base`): si otra persona guardó mientras tanto, lo sumado se recalcula y lo escrito pide confirmación.
 */
interface Pendiente {
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly modo: 'sumar' | 'reemplazar';
  /** Piezas por sumar, o el total que reemplaza. */
  readonly n: number;
  /** Lo contado que se vio por última vez en el servidor (0 si aún no se contaba). */
  readonly base: number;
  /** Lo que otra persona dejó en este producto cuando el modo es «reemplazar» y cambió; pide confirmar. */
  readonly conflicto: number | null;
}

/** Un producto hallado para una lectura, con lo contado que se vio en el servidor. */
type Producto = Pick<Pendiente, 'conceptoId' | 'codigo' | 'nombre' | 'base'>;

/** Una lectura que no entró a la captura: queda a la vista, con su código, hasta reintentarla o descartarla. */
interface NoAgregada {
  readonly id: number;
  readonly codigo: string;
  readonly reemplazo: number | undefined;
  readonly motivo: string;
}

type ResultadoDeCaptura = Awaited<ReturnType<InventariosServicio['capturarConteo']>>;

/** El total que se enviaría de un pendiente con la última lectura. */
const totalDe = (p: Pendiente): number => (p.modo === 'sumar' ? sumar(p.base, p.n) : p.n);

/**
 * Ficha de un conteo (IT-030; SPEC-INV-002 §5.1, FR-INV-008 a 010, AC-INV-07; DEC-127, punto 1).
 *
 * - **A ciegas (criterio 4):** mientras el conteo está `abierto` no se muestra existencia esperada, movimientos ni
 *   diferencia, aunque la respuesta los trajera.
 * - **Captura sin ratón:** un solo campo para el lector de código de barras o el teclado. Código y Enter; cantidad y
 *   Enter. Una captura nueva de un producto reemplaza la anterior (duda T3). «Guardar captura» envía **solo lo
 *   capturado** con una `Idempotency-Key` estable: un reintento tras un corte usa la misma clave.
 * - **Sin contar nunca es cero (criterio 5):** lo que no se capturó se ve como «Sin contar», no se envía y no genera
 *   diferencia (DEC-127). Un cero real se escribe y se envía como 0.
 * - **Corte por línea (H-46, DEC-226):** los movimientos se cuentan de la apertura a la captura vigente de cada línea; una
 *   línea sin contar no tiene movimientos ni diferencia. Si cerrar responde `inv.conteo.recaptura_requerida`, se nombran
 *   las líneas, que se vuelven a capturar (o se cancela el conteo).
 * - Cerrar calcula diferencias; autorizar (otra persona, no quien contó) genera un ajuste con sus movimientos; cancelar
 *   no tiene efecto. Todo con `version`.
 */
@Component({
  selector: 'app-conteo-detalle',
  imports: [Aviso, Boton, Busqueda, Campo, EstadoVacio, Insignia, PiePaginacion, RouterLink],
  template: `
    <section class="pagina" aria-labelledby="titulo-conteo">
      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tiene permiso para ver conteos">
          <button uiBoton accion type="button" routerLink="/existencias/conteos">
            Volver a conteos
          </button>
        </ui-estado-vacio>
      } @else if (conteo(); as c) {
        <header class="encabezado">
          <h2 id="titulo-conteo">Conteo {{ c.folio }}</h2>
          <span class="insignias">
            <ui-insignia [tono]="tono(c.estado)" [texto]="etiqueta(c.estado)" />
            <a routerLink="/existencias/conteos">Volver a conteos</a>
          </span>
        </header>
        <dl class="datos" data-datos>
          <dt>Almacén</dt>
          <dd>{{ almacenes.nombre(c.almacenId) }}</dd>
          <dt>Tipo</dt>
          <dd>{{ c.tipo === 'completo' ? 'Completo' : 'Cíclico' }}</dd>
          <dt>Abierto</dt>
          <dd>{{ persona(c.abiertoPor) }} · {{ fecha(c.abiertoEn) }}</dd>
          @if (c.cerradoEn) {
            <dt>Cerrado</dt>
            <dd>{{ persona(c.cerradoPor) }} · {{ fecha(c.cerradoEn) }}</dd>
          }
          @if (c.autorizadoEn) {
            <dt>Autorizado</dt>
            <dd>{{ persona(c.autorizadoPor) }} · {{ fecha(c.autorizadoEn) }}</dd>
          }
        </dl>
        @if (errorAccion(); as e) {
          <ui-aviso tono="peligro" data-error-accion>
            {{ e.mensaje }}
            @if (e.codigo === 'inv.conteo.producto_en_otro_conteo') {
              <span
                >{{
                  e.cuerpo?.['estado'] === 'cerrado' ? 'Autorice o cancele primero' : 'Revise'
                }}
                el conteo {{ e.cuerpo?.['conteoId'] }}.</span
              >
            }
            @if (sinCorte().length) {
              <ul data-recaptura>
                @for (l of sinCorte(); track l.lineaId) {
                  <li>
                    <code>{{ l.codigo || 'Producto sin código' }}</code>: falta volver a capturarlo.
                  </li>
                }
              </ul>
              <span
                >Vuelva a contar esos productos: de cada uno escriba la cantidad total contada (no
                sume lecturas a lo anterior), guarde la captura y cierre otra vez. Si no se pueden
                volver a contar, cancele el conteo.</span
              >
            }
            @if (ajustadasDespues().length) {
              <ul data-ajuste-posterior>
                @for (l of ajustadasDespues(); track l.lineaId) {
                  <li>{{ l.codigo }}: ya lo ajustó el conteo {{ l.folio }}.</li>
                }
              </ul>
              <span>Desmarque esas líneas y autorice las demás, o cancele y vuelva a contar.</span>
            }
          </ui-aviso>
        }
        @if (porConfirmar()) {
          <ui-aviso tono="advertencia" data-por-confirmar>
            No sabemos si se guardó la última captura. Reintente: se vuelve a enviar exactamente lo
            mismo. Mientras no se confirme no se puede guardar otra captura, cerrar, autorizar ni
            cancelar el conteo.
            <button
              uiBoton
              type="button"
              data-reintentar
              [disabled]="ocupado()"
              (click)="reintentarEnvio()"
            >
              Reintentar
            </button>
          </ui-aviso>
        }
        @if (ajuste(); as a) {
          <ui-aviso tono="correcto" data-ajuste
            >Se generó el ajuste {{ a.folio }} con las diferencias autorizadas.</ui-aviso
          >
        }
        @if (ciego()) {
          <ui-aviso tono="informacion" data-ciego>
            Conteo a ciegas: no se muestra la existencia esperada. Lo que no capture queda «Sin
            contar»; no se toma como cero.
          </ui-aviso>
        }

        @if (ciego() && puedeContar()) {
          <form
            class="formulario"
            novalidate
            (submit)="enviarCaptura($event)"
            aria-label="Captura del conteo"
            data-captura
          >
            <ui-campo
              #campoCodigo
              etiqueta="Código de barras o código del producto"
              marcador="Escanee o escriba y pulse Enter"
              [(valor)]="codigo"
              [error]="errorCodigo()"
            />
            <ui-campo
              #campoCantidad
              etiqueta="Cantidad contada (opcional)"
              marcador="Vacío: cada lectura suma una pieza"
              [(valor)]="cantidadTexto"
              [error]="errorCantidad()"
            />
            <p class="ayuda" data-ayuda-captura>
              Cada lectura del lector suma una pieza al total del producto. Si escribe una cantidad,
              reemplaza ese total. Lo que se guarda reemplaza lo contado antes. Cuente cada producto
              completo y guárdelo de una vez: sus movimientos se descuentan solo hasta el momento en
              que usted guarda.
            </p>
            <div class="acciones">
              <button uiBoton type="submit" variante="primario" data-agregar-captura>
                Agregar a la captura
              </button>
            </div>
            @if (leyendo() > 0) {
              <p class="ayuda" role="status" data-leyendo>Buscando lecturas: {{ leyendo() }}.</p>
            }
            @if (aviso()) {
              <p class="ayuda" role="status" data-aviso-captura>{{ aviso() }}</p>
            }
          </form>
          @for (n of noAgregadas(); track n.id) {
            <ui-aviso tono="peligro" data-no-agregada>
              El código {{ n.codigo }}
              @if (n.reemplazo !== undefined) {
                <span>(cantidad {{ cant(n.reemplazo) }})</span>
              }
              no se agregó. {{ n.motivo }}
              <button
                uiBoton
                type="button"
                data-reintentar-lectura
                [attr.aria-label]="'Reintentar el código ' + n.codigo"
                (click)="reintentarLectura(n)"
              >
                Reintentar
              </button>
              <button
                uiBoton
                type="button"
                variante="fantasma"
                data-descartar-lectura
                [attr.aria-label]="'Descartar el código ' + n.codigo"
                (click)="descartarLectura(n.id)"
              >
                Descartar
              </button>
            </ui-aviso>
          }
          @if (pendientes().length) {
            <section class="seccion" aria-labelledby="titulo-pendientes">
              <h3 id="titulo-pendientes">Por guardar</h3>
              <p class="ayuda" data-total-aviso>
                Estos totales son los que se enviarán y reemplazan lo contado antes de cada
                producto. Lo que usted suma se recalcula con lo último que guardó la otra persona.
              </p>
              <table class="tabla-simple" aria-label="Capturas por guardar" data-pendientes>
                <thead>
                  <tr>
                    <th scope="col">Código</th>
                    <th scope="col">Producto</th>
                    <th scope="col">Qué va a hacer</th>
                    <th scope="col" class="cifra">Total a guardar</th>
                    <th scope="col">Acciones</th>
                  </tr>
                </thead>
                <tbody>
                  @for (p of pendientes(); track p.conceptoId) {
                    <tr data-pendiente>
                      <td>
                        <code>{{ p.codigo }}</code>
                      </td>
                      <td>{{ p.nombre }}</td>
                      <td data-intencion>
                        {{ p.modo === 'sumar' ? 'Sumar ' : 'Reemplazar por ' }}{{ cant(p.n) }}
                        @if (p.conflicto !== null) {
                          <span class="ayuda" role="alert" data-conflicto>
                            La otra persona dejó {{ cant(p.conflicto) }} en este producto y usted va
                            a reemplazarlo por {{ cant(p.n) }}.
                          </span>
                        }
                      </td>
                      <td class="cifra">
                        <input
                          class="entrada-cantidad"
                          type="text"
                          inputmode="decimal"
                          data-total-pendiente
                          [attr.aria-label]="'Total a guardar de ' + p.nombre"
                          [value]="totalTexto(p)"
                          (change)="fijarTotal(p.conceptoId, $any($event.target).value)"
                        />
                      </td>
                      <td>
                        @if (p.conflicto !== null) {
                          <button
                            uiBoton
                            type="button"
                            data-confirmar-reemplazo
                            [attr.aria-label]="'Reemplazar por ' + cant(p.n) + ' lo de ' + p.nombre"
                            (click)="confirmarReemplazo(p.conceptoId)"
                          >
                            Reemplazar por {{ cant(p.n) }}
                          </button>
                        }
                        <button
                          uiBoton
                          type="button"
                          variante="fantasma"
                          [attr.aria-label]="'Quitar captura de ' + p.nombre"
                          (click)="quitarPendiente(p.conceptoId)"
                        >
                          Quitar
                        </button>
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
              <div class="acciones">
                <button
                  uiBoton
                  type="button"
                  variante="primario"
                  data-guardar
                  [disabled]="ocupado() || hayConflicto() || porConfirmar() || leyendo() > 0"
                  (click)="guardarCaptura()"
                >
                  Guardar captura
                </button>
              </div>
            </section>
          }
        }

        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            <button uiBoton type="button" (click)="cargar()">Reintentar</button>
          </ui-aviso>
        } @else {
          <section class="seccion" aria-labelledby="titulo-lineas">
            <h3 id="titulo-lineas">Productos del conteo</h3>
            <ui-busqueda
              etiqueta="Buscar en el conteo"
              marcador="Código, código de barras o nombre"
              [(valor)]="textoTabla"
              (buscar)="buscarEnConteo()"
              (accion)="buscarEnConteo()"
            />
            @if (lineas().length === 0) {
              <p class="texto" data-vacio>Este conteo no tiene productos en esta página.</p>
            } @else {
              <table class="tabla-simple" aria-label="Productos del conteo" data-lineas>
                <thead>
                  <tr>
                    @if (puedeAutorizar() && c.estado === 'cerrado') {
                      <th scope="col">Autorizar</th>
                    }
                    <th scope="col">Código</th>
                    <th scope="col">Producto</th>
                    <th scope="col" class="cifra">Contado</th>
                    @if (!ciego()) {
                      <th scope="col" class="cifra">Existencia al abrir</th>
                      <th scope="col" class="cifra">Movimientos hasta la captura</th>
                      <th scope="col" class="cifra">Diferencia</th>
                    }
                  </tr>
                </thead>
                <tbody>
                  @for (l of lineas(); track l.id) {
                    <tr data-linea>
                      @if (puedeAutorizar() && c.estado === 'cerrado') {
                        <td>
                          @if (hayDiferencia(l)) {
                            <input
                              class="casilla"
                              type="checkbox"
                              data-autorizar-linea
                              [attr.aria-label]="'Autorizar la diferencia de ' + l.nombre"
                              [checked]="!desmarcadas().has(l.id)"
                              (change)="alternarLinea(l.id, $any($event.target).checked)"
                            />
                          }
                        </td>
                      }
                      <td>
                        <code>{{ l.codigo }}</code>
                      </td>
                      <td>{{ l.nombre }}</td>
                      <td class="cifra" data-contado>
                        @if (sinContar(l)) {
                          <em>Sin contar</em>
                        } @else {
                          {{ cant(l.cantidadContada) }}
                        }
                      </td>
                      @if (!ciego()) {
                        <td class="cifra">{{ cant(l.existenciaFoto) }}</td>
                        <td class="cifra" data-movimientos>{{ movimientos(l) }}</td>
                        <td class="cifra" data-diferencia>
                          @if (sinContar(l)) {
                            <span>—</span>
                          } @else {
                            {{ conSigno(l.diferencia) }}
                          }
                        </td>
                      }
                    </tr>
                  }
                </tbody>
              </table>
              <app-pie-paginacion
                [pagina]="pagina()"
                [total]="total()"
                [tamano]="tamano"
                [cargando]="cargando()"
                elementos="productos"
                (ir)="irA($event)"
              />
            }
          </section>
        }

        <div class="acciones">
          @if (puedeContar() && c.estado === 'abierto') {
            <button
              uiBoton
              type="button"
              data-cerrar
              [disabled]="ocupado() || pendientes().length > 0 || porConfirmar() || sinTerminar()"
              (click)="cerrar()"
            >
              Cerrar conteo
            </button>
          }
          @if (puedeContar() && (c.estado === 'abierto' || c.estado === 'cerrado')) {
            <button
              uiBoton
              type="button"
              variante="destructivo"
              data-cancelar
              [disabled]="ocupado() || porConfirmar() || preparando()"
              (click)="cancelar()"
            >
              Cancelar conteo
            </button>
          }
          @if (puedeAutorizar() && c.estado === 'cerrado') {
            <button
              uiBoton
              type="button"
              variante="primario"
              data-autorizar
              [disabled]="ocupado() || porConfirmar() || nadaMarcado()"
              [attr.aria-busy]="preparando()"
              (click)="autorizar()"
            >
              Autorizar diferencias
            </button>
          }
        </div>
        @if (preparando()) {
          <p class="ayuda" role="status" data-preparando>
            Revisando las diferencias de todo el conteo…
          </p>
        }
        @if (pendientes().length > 0 && c.estado === 'abierto') {
          <p class="ayuda" data-ayuda-cerrar>Guarde la captura antes de cerrar el conteo.</p>
        }
      } @else if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          <button uiBoton type="button" (click)="cargar()">Reintentar</button>
        </ui-aviso>
      } @else {
        <p class="texto" role="status">Cargando conteo…</p>
      }
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ConteoDetalle {
  private readonly api = inject(InventariosServicio);
  private readonly catalogo = inject(CatalogoServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly almacenes = inject(AlmacenesDeInv);
  private readonly id = inject(ActivatedRoute).snapshot.paramMap.get('id') ?? '';
  /**
   * La captura enviada de la que no se sabe si se guardó queda congelada con su cuerpo, versión y clave exactos hasta tener
   * respuesta: lo único que sale es ese mismo envío. Lo capturado mientras tanto va aparte, en `pendientes`.
   */
  private readonly envio = new EnvioCongelado<
    readonly Pendiente[],
    ReturnType<InventariosServicio['capturarConteo']> extends Promise<infer R> ? R : never
  >();
  protected readonly porConfirmar = this.envio.porConfirmar;
  private readonly intentoCierre = new IntentoLogico();
  private readonly intentoAutorizar = new IntentoLogico();
  private readonly intentoCancelar = new IntentoLogico();

  protected readonly tamano = TAMANO_DE_LINEAS;
  protected readonly puedeContar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.contar),
  );
  protected readonly puedeAutorizar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.autorizarAjuste),
  );
  protected readonly sinPermiso = computed(
    () => this.sesion.permisosListos() && !this.puedeContar() && !this.puedeAutorizar(),
  );
  private readonly puedeBuscarConceptos = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.consultarConceptos),
  );

  protected readonly conteo = signal<Conteo | null>(null);
  protected readonly lineas = signal<readonly LineaDeConteo[]>([]);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly errorAccion = signal<ErrorDeApi | null>(null);
  /** H-46: las líneas capturadas sin corte de movimientos, que impiden cerrar. */
  protected readonly sinCorte = computed(() => {
    const e = this.errorAccion();
    const lineas = e?.codigo === 'inv.conteo.recaptura_requerida' ? e.cuerpo?.['lineas'] : null;
    return Array.isArray(lineas) ? (lineas as { lineaId: string; codigo: string }[]) : [];
  });
  /** R27-2: las líneas que otro conteo ya ajustó. */
  protected readonly ajustadasDespues = computed(() => {
    const e = this.errorAccion();
    const lineas = e?.codigo === 'inv.conteo.ajuste_posterior' ? e.cuerpo?.['lineas'] : null;
    return Array.isArray(lineas)
      ? (lineas as { lineaId: string; codigo: string; folio: string }[])
      : [];
  });
  protected readonly ocupado = signal(false);
  protected readonly ajuste = signal<{ id: string; folio: string } | null>(null);
  /** El conteo está abierto: se cuenta a ciegas y no se muestra nada de la existencia esperada. */
  protected readonly ciego = computed(() => this.conteo()?.estado === 'abierto');

  // captura
  protected readonly codigo = signal('');
  protected readonly cantidadTexto = signal('');
  /** Búsqueda dentro del conteo (`q`): código, código de barras o nombre, sin pedir el catálogo. */
  protected readonly textoTabla = signal('');
  protected readonly qTabla = signal('');
  protected readonly pendientes = signal<readonly Pendiente[]>([]);
  protected readonly errorCodigo = signal<string | null>(null);
  protected readonly errorCantidad = signal<string | null>(null);
  protected readonly aviso = signal<string | null>(null);
  /** Lecturas del lector que todavía se están buscando. */
  protected readonly leyendo = signal(0);
  protected readonly noAgregadas = signal<readonly NoAgregada[]>([]);
  protected readonly sinTerminar = computed(
    () => this.leyendo() > 0 || this.noAgregadas().length > 0,
  );
  /** Las lecturas se aplican una tras otra, en el orden en que se leyeron. */
  private cola: Promise<void> = Promise.resolve();
  /** Cambia cuando la captura se desecha: lo que seguía en vuelo ya no entra. */
  private epoca = 0;
  private numeroDeLectura = 0;
  /** La consulta de líneas más reciente: la respuesta de una anterior no se aplica. */
  private consulta = 0;
  private destruida = false;
  private readonly campoCodigo = viewChild('campoCodigo', { read: ElementRef });
  private readonly campoCantidad = viewChild('campoCantidad', { read: ElementRef });

  // autorización
  /** Las diferencias desmarcadas, por id de línea: se conservan al paginar y al buscar. */
  protected readonly desmarcadas = signal<ReadonlySet<string>>(new Set());
  /** Se está leyendo el conteo completo antes de pedir la confirmación. */
  protected readonly preparando = signal(false);
  /** Con todo el conteo a la vista y ninguna diferencia marcada no hay nada que autorizar. */
  protected readonly nadaMarcado = computed(
    () =>
      !this.qTabla() &&
      this.total() <= TAMANO_DE_LINEAS &&
      !this.lineas().some((l) => this.hayDiferencia(l) && !this.desmarcadas().has(l.id)),
  );

  protected etiqueta = (e: Conteo['estado']) => ETIQUETA_DE_CONTEO[e];
  protected tono = (e: Conteo['estado']) => TONO_DE_CONTEO[e];
  protected persona = persona;
  protected fecha = mostrarFecha;
  protected cant = cantidad;

  constructor() {
    void this.almacenes.asegurar();
    inject(DestroyRef).onDestroy(() => (this.destruida = true));
    capturaDeLaSesion(
      () => this.pendientes().length > 0 || this.porConfirmar() || this.sinTerminar(),
      () => {
        this.desecharLecturas();
        this.consulta++;
        this.desmarcadas.set(new Set());
        this.envio.descartar();
        this.pendientes.set([]);
        this.codigo.set('');
        this.cantidadTexto.set('');
        this.aviso.set(null);
        vaciarCampo(this.campoCodigo());
        vaciarCampo(this.campoCantidad());
        this.conteo.set(null);
        this.lineas.set([]);
      },
    );
    void this.cargar();
  }

  /** «Sin contar»: nunca se captura como cero (DEC-127). */
  protected sinContar(l: LineaDeConteo): boolean {
    return l.noContado === true || l.cantidadContada === null || l.cantidadContada === undefined;
  }

  protected hayDiferencia(l: LineaDeConteo): boolean {
    return !this.sinContar(l) && !esIgual(l.diferencia ?? 0, 0);
  }

  /** Sin contar, o sin corte, no hay movimientos que decir: un guion, nunca un cero. */
  protected movimientos(l: LineaDeConteo): string {
    const n = l.movimientosDurante ?? null;
    return this.sinContar(l) || n === null ? '—' : cantidad(n);
  }

  protected conSigno(n: number | null | undefined): string {
    if (n === undefined || n === null) return '—';
    return esMayor(n, 0) ? `+${cantidad(n)}` : cantidad(n);
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.obtenerConteo(this.id, {
      pagina: this.pagina(),
      tamano: TAMANO_DE_LINEAS,
      q: this.qTabla() || undefined,
    });
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.poner(r.valor);
  }

  private poner(c: Conteo): void {
    this.conteo.set(c);
    const lineas = c.lineas ?? [];
    this.lineas.set(lineas);
    this.total.set(c.totalLineas);
    this.reconciliar(lineas);
  }

  /**
   * Cada lectura del servidor (al cargar, buscar, paginar o tras un 409) actualiza lo que se sabe de lo contado: lo que se
   * suma se recalcula sobre la lectura nueva y lo que se reemplaza, si la otra persona lo cambió, queda en conflicto hasta
   * confirmar. Así nunca viaja un total viejo ni se pierden piezas.
   */
  private reconciliar(lineas: readonly LineaDeConteo[]): void {
    if (this.pendientes().length === 0) return;
    this.pendientes.update((l) =>
      l.map((p) => {
        const linea = lineas.find((x) => x.conceptoId === p.conceptoId);
        if (!linea) return p;
        const leida = linea.cantidadContada ?? 0;
        if (esIgual(leida, p.base)) return p;
        return p.modo === 'sumar'
          ? { ...p, base: leida }
          : { ...p, conflicto: esIgual(leida, p.n) ? null : leida };
      }),
    );
  }

  protected hayConflicto(): boolean {
    return this.pendientes().some((p) => p.conflicto !== null);
  }

  protected totalTexto(p: Pendiente): string {
    return String(totalDe(p));
  }

  /** Quien captura acepta reemplazar lo que dejó la otra persona. */
  protected confirmarReemplazo(conceptoId: string): void {
    this.pendientes.update((l) =>
      l.map((p) =>
        p.conceptoId === conceptoId && p.conflicto !== null
          ? { ...p, base: p.conflicto, conflicto: null }
          : p,
      ),
    );
  }

  protected buscarEnConteo(): void {
    this.qTabla.set(this.textoTabla().trim());
    this.pagina.set(1);
    void this.cargar();
  }

  protected irA(p: number): void {
    if (p < 1 || p === this.pagina()) return;
    this.pagina.set(p);
    void this.cargar();
  }

  // ---- captura con lector o teclado ----

  private enfocar(campo: ElementRef | undefined): void {
    setTimeout(() =>
      (campo?.nativeElement as HTMLElement | undefined)?.querySelector('input')?.focus(),
    );
  }

  protected enviarCaptura(evento: Event): void {
    evento.preventDefault();
    this.resolverCodigo();
  }

  /**
   * El producto del código: primero lo que ya se ve, luego el conteo mismo (`q`) y al final el catálogo, si hay permiso.
   * Una consulta que falla no es «no existe»: se devuelve su motivo.
   */
  private async buscarProducto(t: string): Promise<Producto | { readonly motivo: string }> {
    const minus = t.toLowerCase();
    const deLinea = (l: LineaDeConteo) => ({
      conceptoId: l.conceptoId,
      codigo: l.codigo,
      nombre: l.nombre,
      base: l.cantidadContada ?? 0,
    });
    const enPantalla = this.lineas().find((l) => l.codigo.toLowerCase() === minus);
    if (enPantalla) return deLinea(enPantalla);
    const r = await this.api.obtenerConteo(this.id, { pagina: 1, tamano: 5, q: t });
    if (!r.ok) return { motivo: r.error.mensaje };
    const l = r.valor.lineas ?? [];
    const hallada =
      l.find((x) => x.codigo.toLowerCase() === minus) ?? (l.length === 1 ? l[0] : undefined);
    if (hallada) return deLinea(hallada);
    if (this.puedeBuscarConceptos()) {
      const c = await this.catalogo.listarConceptos({ pagina: 1, tamano: 5, codigo: t });
      if (!c.ok) return { motivo: c.error.mensaje };
      const x =
        c.valor.datos.find(
          (y) =>
            y.codigo.toLowerCase() === minus ||
            y.codigos.some((k) => k.codigo.toLowerCase() === minus),
        ) ?? (c.valor.datos.length === 1 ? c.valor.datos[0] : undefined);
      // Un producto que no estaba en el conteo no tiene captura previa; su existencia al abrir la calcula el servidor.
      if (x) return { conceptoId: x.id, codigo: x.codigo, nombre: x.nombre, base: 0 };
    }
    return { motivo: 'No se encontró ese código. Revise el código o escanéelo de nuevo.' };
  }

  /**
   * Toma lo escrito y vacía los campos antes de buscar: el lector puede teclear el siguiente código sin esperar. Cada
   * lectura entra a la cola y agrega lo suyo (L29).
   */
  private resolverCodigo(): void {
    const t = textoDelCampo(this.campoCodigo(), this.codigo()).trim();
    const escrita = textoDelCampo(this.campoCantidad(), this.cantidadTexto()).trim();
    this.aviso.set(null);
    this.errorCantidad.set(null);
    if (!t) {
      this.errorCodigo.set('Escanee o escriba un código.');
      return;
    }
    const reemplazo = escrita ? aCantidad(escrita) : undefined;
    if (reemplazo === null) {
      this.errorCantidad.set(
        errorDeCantidad(escrita, 'Escriba una cantidad válida; el cero también se escribe.'),
      );
      return;
    }
    this.errorCodigo.set(null);
    vaciarCampo(this.campoCodigo());
    vaciarCampo(this.campoCantidad());
    this.codigo.set('');
    this.cantidadTexto.set('');
    this.enfocar(this.campoCodigo());
    this.encolar(t, reemplazo);
  }

  private encolar(codigo: string, reemplazo: number | undefined): void {
    const epoca = this.epoca;
    this.leyendo.update((n) => n + 1);
    // Un fallo inesperado no detiene la cola ni deja el contador de lecturas en marcha (IT-324).
    this.cola = this.cola.then(async () => {
      if (epoca !== this.epoca) return;
      try {
        const p = await this.buscarProducto(codigo).catch(() => ({ motivo: 'No se pudo buscar.' }));
        if (epoca !== this.epoca) return;
        if ('motivo' in p) {
          const id = ++this.numeroDeLectura;
          this.noAgregadas.update((l) => [...l, { id, codigo, reemplazo, motivo: p.motivo }]);
        } else {
          this.agregarLectura(p, reemplazo);
        }
      } catch {
        if (epoca !== this.epoca) return;
        const id = ++this.numeroDeLectura;
        this.noAgregadas.update((l) => [
          ...l,
          { id, codigo, reemplazo, motivo: 'No se pudo agregar la lectura.' },
        ]);
      } finally {
        if (epoca === this.epoca) this.leyendo.update((n) => n - 1);
      }
    });
  }

  protected reintentarLectura(n: NoAgregada): void {
    this.descartarLectura(n.id);
    this.encolar(n.codigo, n.reemplazo);
    this.enfocar(this.campoCodigo());
  }

  protected descartarLectura(id: number): void {
    this.noAgregadas.update((l) => l.filter((x) => x.id !== id));
    this.enfocar(this.campoCodigo());
  }

  /** La captura se desecha: lo que seguía en la cola ya no entra y la cola empieza de nuevo. */
  private desecharLecturas(): void {
    this.epoca++;
    this.cola = Promise.resolve();
    this.leyendo.set(0);
    this.noAgregadas.set([]);
  }

  /**
   * Cada lectura suma una pieza al total del producto en pantalla; escribir una cantidad la reemplaza (DEC-129, punto 10).
   * Al servidor viaja el total, que reemplaza lo contado antes: por eso el total por guardar se ve siempre.
   */
  private agregarLectura(p: Producto, reemplazo: number | undefined): void {
    const previa = this.pendientes().find((x) => x.conceptoId === p.conceptoId);
    let nuevo: Pendiente;
    if (reemplazo !== undefined) {
      nuevo = {
        conceptoId: p.conceptoId,
        codigo: p.codigo,
        nombre: p.nombre,
        modo: 'reemplazar',
        n: reemplazo,
        base: previa?.base ?? p.base,
        conflicto: previa?.conflicto ?? null,
      };
    } else if (previa) {
      // Otra lectura suma una pieza: «sumar» crece; «reemplazar» crece el total escrito.
      nuevo = {
        ...previa,
        n: sumar(previa.n, 1),
        base: previa.modo === 'sumar' ? p.base : previa.base,
      };
    } else {
      nuevo = {
        conceptoId: p.conceptoId,
        codigo: p.codigo,
        nombre: p.nombre,
        modo: 'sumar',
        n: 1,
        base: p.base,
        conflicto: null,
      };
    }
    this.pendientes.update((l) => [...l.filter((x) => x.conceptoId !== p.conceptoId), nuevo]);
    this.aviso.set(
      reemplazo !== undefined
        ? `${p.nombre}: el total a guardar es ${cantidad(totalDe(nuevo))} (reemplaza lo anterior).`
        : `${p.nombre}: total a guardar ${cantidad(totalDe(nuevo))}.`,
    );
  }

  /** Escribir un total en la tabla reemplaza el de ese producto. */
  protected fijarTotal(conceptoId: string, texto: string): void {
    const n = aCantidad(texto);
    if (n === null) {
      this.aviso.set(
        errorDeCantidad(texto, 'Escriba una cantidad válida; el cero también se escribe.'),
      );
      this.pendientes.update((l) => [...l]);
      return;
    }
    this.pendientes.update((l) =>
      l.map((p) => (p.conceptoId === conceptoId ? { ...p, modo: 'reemplazar' as const, n } : p)),
    );
    const p = this.pendientes().find((x) => x.conceptoId === conceptoId);
    this.aviso.set(p ? `${p.nombre}: el total a guardar es ${cantidad(n)}.` : null);
  }

  protected quitarPendiente(conceptoId: string): void {
    this.pendientes.update((l) => l.filter((p) => p.conceptoId !== conceptoId));
  }

  /**
   * Envía solo lo capturado, con el total calculado de la última lectura. Si otra persona guardó antes (409
   * `core.version_obsoleta`), NO se reenvía nada: se vuelve a leer, lo sumado se recalcula, lo escrito que la otra persona
   * cambió pide confirmación y quien captura guarda de nuevo con los totales nuevos.
   */
  protected async guardarCaptura(): Promise<void> {
    const c = this.conteo();
    if (!c || this.pendientes().length === 0 || this.ocupado() || this.hayConflicto()) return;
    if (this.porConfirmar() || this.leyendo() > 0) return;
    const congeladas = this.pendientes();
    const lineas: CapturaDeConteo[] = congeladas.map((p) => ({
      conceptoId: p.conceptoId,
      cantidad: totalDe(p),
    }));
    const { id, version } = c;
    // Lo que se envía sale de «por guardar»: lo que se capture desde aquí es un pendiente nuevo y aparte.
    this.pendientes.set([]);
    this.errorAccion.set(null);
    this.ocupado.set(true);
    const e = await this.envio.enviar(congeladas, (k) =>
      this.api.capturarConteo(id, lineas, version, k),
    );
    await this.alResolverEnvio(e);
  }

  /** Repite exactamente el envío congelado (misma clave, mismo cuerpo, misma versión). */
  protected async reintentarEnvio(): Promise<void> {
    if (this.ocupado() || !this.porConfirmar()) return;
    this.errorAccion.set(null);
    this.ocupado.set(true);
    await this.alResolverEnvio(await this.envio.reintentar());
  }

  private async alResolverEnvio(
    e: EnvioResuelto<readonly Pendiente[], ResultadoDeCaptura> | null,
  ): Promise<void> {
    if (!e) {
      this.ocupado.set(false);
      return;
    }
    if (e.destino === 'por-confirmar') {
      this.ocupado.set(false);
      return;
    }
    if (e.destino === 'aplicado') {
      this.ocupado.set(false);
      this.aviso.set(null);
      this.notificaciones.mostrar('Captura guardada');
      // La lectura nueva recalcula lo capturado mientras tanto; lo congelado ya está en ella y se descarta.
      await this.cargar();
      this.enfocar(this.campoCodigo());
      return;
    }
    // No se aplicó (409, 422…): lo congelado vuelve a ser pendiente, unido a lo capturado desde entonces.
    this.restaurar(e.datos);
    const error = (e.resultado as { ok: false; error: ErrorDeApi }).error;
    if (error.codigo === 'core.version_obsoleta') await this.releerTrasConflicto();
    this.ocupado.set(false);
    this.errorAccion.set(
      conMensajeDeConflicto(
        error,
        'Otra persona guardó cambios en este conteo mientras usted capturaba. Ya se volvió a leer: revise los totales (lo que usted sumó se recalculó) y guarde de nuevo.',
      ),
    );
  }

  /** Une lo que no se aplicó con lo capturado después: sumar con sumar suma; lo escrito manda sobre lo sumado. */
  private restaurar(congeladas: readonly Pendiente[]): void {
    this.pendientes.update((nuevas) => {
      const unidas = congeladas.map((f) => {
        const n = nuevas.find((x) => x.conceptoId === f.conceptoId);
        if (!n) return f;
        if (n.modo === 'reemplazar') return n;
        return { ...f, n: sumar(f.n, n.n) };
      });
      return [
        ...unidas,
        ...nuevas.filter((n) => !congeladas.some((f) => f.conceptoId === n.conceptoId)),
      ];
    });
  }

  /** Lee de nuevo lo contado de cada producto pendiente (aunque no esté en esta página) y después la página actual. */
  private async releerTrasConflicto(): Promise<void> {
    for (const p of this.pendientes()) {
      const r = await this.api.obtenerConteo(this.id, { pagina: 1, tamano: 5, q: p.codigo });
      if (r.ok) this.reconciliar(r.valor.lineas ?? []);
    }
    // La página actual va al final: deja la versión más nueva del conteo.
    await this.cargar();
  }

  // ---- cerrar, autorizar y cancelar ----

  protected async cerrar(): Promise<void> {
    const c = this.conteo();
    if (!c || this.ocupado() || this.pendientes().length > 0 || this.sinTerminar()) return;
    const si = await confirmar(this.superposicion, {
      titulo: 'Cerrar conteo',
      mensaje:
        'Al cerrar se calculan las diferencias contra la existencia al abrir, ajustada, línea por línea, por los movimientos ocurridos entre la apertura y la captura de cada línea. Lo vendido o recibido después de capturar no cambia la diferencia. Lo que no se contó queda «Sin contar» y no genera diferencia.',
      textoConfirmar: 'Cerrar conteo',
    });
    if (!si) return;
    await this.accion(
      () =>
        this.intentoCierre.ejecutar({ c: c.version }, (k) =>
          this.api.cerrarConteo(c.id, c.version, k),
        ),
      'Conteo cerrado',
    );
  }

  protected alternarLinea(id: string, marcada: boolean): void {
    this.desmarcadas.update((s) => {
      const n = new Set(s);
      if (marcada) n.delete(id);
      else n.add(id);
      return n;
    });
  }

  /**
   * Sin `lineaIds` se autorizan todas las diferencias; con ellos, solo esas y las demás se descartan sin ajuste. Por eso
   * se calcula sobre el conteo completo, no sobre la página o la búsqueda a la vista, y `lineaIds` solo se omite si no
   * hay ninguna diferencia desmarcada.
   */
  protected async autorizar(): Promise<void> {
    const c = this.conteo();
    if (!c || this.ocupado() || this.preparando() || this.nadaMarcado()) return;
    this.errorAccion.set(null);
    this.preparando.set(true);
    const leidas = await this.leerTodasLasLineas(c.version);
    this.preparando.set(false);
    // La pantalla se cerró o la persona cambió mientras se leía: no se pregunta nada.
    if (this.destruida || !this.conteo()) return;
    if (!leidas.ok) {
      this.errorAccion.set(leidas.error);
      if (leidas.error.codigo === 'core.version_obsoleta') await this.cargar();
      return;
    }
    const diferencias = leidas.lineas.filter((l) => this.hayDiferencia(l)).map((l) => l.id);
    const elegidas = diferencias.filter((id) => !this.desmarcadas().has(id));
    if (elegidas.length === 0) {
      this.errorAccion.set({
        clase: 'regla',
        mensaje: 'No hay ninguna diferencia marcada para autorizar en todo el conteo.',
        recargar: false,
      });
      return;
    }
    const descartadas = diferencias.length - elegidas.length;
    const todas = descartadas === 0;
    const motivo = await pedirMotivo(this.superposicion, {
      titulo: 'Autorizar diferencias',
      mensaje:
        `Contando todas las páginas del conteo, se autorizan ${elegidas.length} de ${diferencias.length} diferencias` +
        (todas ? '. ' : ` y ${descartadas} que usted desmarcó se descartan sin ajuste. `) +
        'Se genera un ajuste con un movimiento por cada diferencia autorizada. Las diferencias que usted no marcó se descartan sin ajuste. Quien contó no puede autorizar.',
      textoConfirmar: 'Autorizar diferencias',
      obligatorio: false,
    });
    if (motivo === null) return;
    const cuerpo = {
      ...(todas ? {} : { lineaIds: elegidas }),
      ...(motivo ? { motivo } : {}),
      version: c.version,
    };
    await this.accion(
      () =>
        this.intentoAutorizar.ejecutar(cuerpo, (k) => this.api.autorizarConteo(c.id, cuerpo, k)),
      'Diferencias autorizadas',
    );
  }

  /** Todas las líneas del conteo, sin búsqueda, y de la misma versión que se está autorizando. */
  private async leerTodasLasLineas(
    version: number,
  ): Promise<
    | { readonly ok: true; readonly lineas: readonly LineaDeConteo[] }
    | { readonly ok: false; readonly error: ErrorDeApi }
  > {
    const lineas: LineaDeConteo[] = [];
    for (let pagina = 1; ; pagina++) {
      const r = await this.api.obtenerConteo(this.id, { pagina, tamano: TAMANO_DE_LINEAS });
      if (!r.ok) return r;
      if (r.valor.version !== version) {
        return {
          ok: false,
          error: {
            clase: 'conflicto',
            codigo: 'core.version_obsoleta',
            mensaje:
              'El conteo cambió mientras usted lo revisaba. Ya se volvió a leer: revise las diferencias y autorice de nuevo.',
            recargar: false,
          },
        };
      }
      lineas.push(...(r.valor.lineas ?? []));
      if (pagina * TAMANO_DE_LINEAS >= r.valor.totalLineas) return { ok: true, lineas };
    }
  }

  protected async cancelar(): Promise<void> {
    const c = this.conteo();
    if (!c || this.ocupado() || this.preparando()) return;
    const motivo = await pedirMotivo(this.superposicion, {
      titulo: 'Cancelar conteo',
      mensaje: 'Un conteo cancelado no tiene ningún efecto sobre el inventario.',
      textoConfirmar: 'Cancelar conteo',
      obligatorio: true,
      destructiva: true,
    });
    if (!motivo) return;
    await this.accion(
      () =>
        this.intentoCancelar.ejecutar({ motivo, v: c.version }, (k) =>
          this.api.cancelarConteo(c.id, motivo, c.version, k),
        ),
      'Conteo cancelado',
    );
  }

  private async accion(
    llamada: () => ReturnType<InventariosServicio['cerrarConteo']>,
    exito: string,
  ): Promise<void> {
    this.errorAccion.set(null);
    this.ocupado.set(true);
    const r = await llamada();
    this.ocupado.set(false);
    if (!r.ok) {
      this.errorAccion.set(r.error);
      // H-46: lo siguiente es volver a contar; el lector queda listo.
      if (r.error.codigo === 'inv.conteo.recaptura_requerida') this.enfocar(this.campoCodigo());
      return;
    }
    this.notificaciones.mostrar(exito);
    this.ajuste.set(r.valor.ajuste ?? null);
    this.pendientes.set([]);
    this.desecharLecturas();
    await this.cargar();
  }
}
