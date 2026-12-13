import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  inject,
  signal,
} from '@angular/core';
import { IntentoLogico, SesionServicio, tienePermiso } from '@nucleo';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { formatearImporte } from '@nucleo/comun/importe';
import { FiscalServicio, errorDeCampo } from '@nucleo/fiscal';
import type {
  Comprobante,
  ErrorDeApi,
  Faltante,
  FaltanteDeClave,
  PeticionDeComprobante,
  Preparacion,
  ReceptorFiscal,
  Revision,
  ValorDeCatalogo,
} from '@nucleo/fiscal';
import { TercerosServicio } from '@nucleo/terceros';
import { VentasServicio } from '@nucleo/ventas';
import type { DocumentoDetalle } from '@nucleo/ventas';
import {
  Aviso,
  Boton,
  DATOS_SUPERPOSICION,
  Esqueleto,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { PERMISOS_TER } from '../ter-cat/permisos';
import { CampoDeClave, hoy } from './campo-de-clave';
import { INTERVALOS_FISCALES, repetir, sigueEnMovimiento } from './comprobante-comun';
import { ComprobanteVista } from './comprobante-vista';
import { ElegirReceptor, ReceptorElegido, esPublicoEnGeneral } from './elegir-receptor';
import { PERMISOS_FIS } from './permisos';
import { DatosDeFormularioDeReceptor, FormularioDeReceptor } from './receptor-formulario';

export interface DatosDeFacturar {
  readonly documentoId: string;
}

/** Sin respuesta definitiva: el envío queda congelado y solo se repite igual o se consulta (L27). */
const SIN_RESPUESTA = new Set(['sin-red', 'servidor', 'sesion']);

/** Pausa al escribir el uso antes de volver a pedir la vista previa (cada consulta descifra la llave). */
const ESPERA_DE_VISTA_PREVIA = 400;

/** Quién resuelve cada faltante de `GET /preparacion` (punto 17). */
const QUIEN_RESUELVE: Readonly<Record<string, string>> = {
  emisor: 'Quien administra el emisor, en Administración, Configuración fiscal.',
  lugarExpedicion: 'Quien administra el emisor, en Administración, Configuración fiscal.',
  certificado: 'Quien administra el emisor, en Administración, Configuración fiscal.',
  proveedor: 'Quien administra el emisor.',
  catalogos: 'Quien instala la sucursal: carga los catálogos del SAT.',
  formasPago: 'Quien administra las claves, en Administración, Configuración fiscal.',
  impuestos: 'Quien administra las claves, en Administración, Configuración fiscal.',
};

const CAMPOS_FALTANTES: Readonly<Record<string, string>> = {
  claveProducto: 'clave de producto o servicio',
  claveUnidad: 'clave de unidad',
  objetoImpuesto: 'objeto de impuesto',
  impuesto: 'impuesto',
};

const ORIGENES: Readonly<Record<string, string>> = {
  forma: 'forma de pago',
  saldoFavor: 'saldo a favor',
  anticipo: 'anticipo',
};

const PREFIJO_IMPUESTO = 'impuesto:';

/** El servidor manda `impuesto:<clave>` cuando falta la clave de un impuesto de la línea (BR-FIS-005). */
function describirCampo(c: string): string {
  if (c.startsWith(PREFIJO_IMPUESTO)) return `impuesto «${c.slice(PREFIJO_IMPUESTO.length)}»`;
  return CAMPOS_FALTANTES[c] ?? c;
}

function describirFaltante(f: FaltanteDeClave): string {
  if (f.origen !== undefined) {
    const forma = f.forma ? ` «${f.forma}»` : '';
    return `Sin clave del SAT: ${ORIGENES[f.origen] ?? f.origen}${forma}.`;
  }
  const campos = (f.faltan ?? []).map(describirCampo).join(', ');
  return `Línea ${f.linea} (${f.codigo}): falta ${campos}.`;
}

/**
 * Facturar una venta (IT-091; SPEC-FIS-001 §6.1 puntos 6, 11 y 17). La forma de pago la deduce el servidor; solo se pide
 * cuando responde `fis.forma_pago.requerida`. No espera al proveedor: la factura entra a la cola y el diálogo se puede
 * cerrar. Con la respuesta perdida el envío queda congelado (misma clave, mismo cuerpo) y se recupera con
 * `GET /comprobantes/{comprobanteId}`. Sin datos fiscales la venta no se bloquea (BR-FIS-001).
 */
@Component({
  selector: 'app-facturar-dialogo',
  imports: [Aviso, Boton, CampoDeClave, ComprobanteVista, ElegirReceptor, Esqueleto],
  template: `
    <div class="formulario">
      @if (cargando()) {
        <ui-esqueleto tipo="lineas" [cantidad]="4" texto="Preparando la factura" />
      } @else if (errorDeCarga(); as e) {
        <ui-aviso tono="peligro" data-error-carga>
          {{ e.mensaje }}
          <button uiBoton type="button" (click)="cargar()">Reintentar</button>
        </ui-aviso>
      } @else if (comprobante(); as c) {
        @if (yaExistia()) {
          <ui-aviso tono="informacion" data-ya-facturada>
            Esta venta ya tiene comprobante: no se generó otro.
          </ui-aviso>
        }
        <app-comprobante-vista [comprobante]="c" />
        <div class="acciones">
          @if (c.estado === 'rechazado') {
            <button uiBoton type="button" data-corregir (click)="corregir()">Corregir datos</button>
          }
          <button uiBoton type="button" variante="primario" data-cerrar (click)="ref.cerrar()">
            Cerrar
          </button>
        </div>
      } @else if (sinRespuesta()) {
        <ui-aviso tono="advertencia" titulo="No llegó la respuesta del servidor" data-sin-respuesta>
          No se sabe si la factura quedó registrada. No cambies los datos: consulta, o repite el
          mismo envío; no se factura dos veces.
        </ui-aviso>
        @if (nota(); as n) {
          <p class="ayuda" role="status" data-nota>{{ n }}</p>
        }
        <div class="acciones">
          @if (puedeConsultar()) {
            <button
              uiBoton
              type="button"
              data-consultar
              [disabled]="ocupado()"
              (click)="consultar()"
            >
              Consultar si quedó registrada
            </button>
          }
          <button
            uiBoton
            type="button"
            variante="primario"
            data-repetir
            [disabled]="ocupado()"
            (click)="repetirEnvio()"
          >
            Repetir el mismo envío
          </button>
        </div>
      } @else if (preparacion(); as p) {
        @if (!p.lista) {
          <ui-aviso tono="advertencia" titulo="Todavía no se puede facturar" data-preparacion>
            Se puede seguir vendiendo.
          </ui-aviso>
          <ul class="lista-simple" data-faltantes>
            @for (f of p.faltantes; track f.codigo) {
              <li>
                <span>{{ f.mensaje }}</span>
                <span>{{ quien(f) }}</span>
              </li>
            }
          </ul>
        } @else if (venta(); as v) {
          <dl class="resumen">
            <dt>Venta</dt>
            <dd data-venta>{{ v.folio }} · {{ v.cliente.nombre }}</dd>
            <dt>Total de la venta</dt>
            <dd data-total-venta>{{ importe(v) }}</dd>
          </dl>
          @if (esPublico()) {
            @if (elegido(); as q) {
              <p class="texto" data-elegido>
                Se factura a <strong>{{ q.nombre }}</strong>
              </p>
              <div class="acciones">
                <button
                  uiBoton
                  type="button"
                  variante="fantasma"
                  data-cambiar-receptor
                  [disabled]="ocupado()"
                  (click)="cambiarReceptor()"
                >
                  Cambiar receptor
                </button>
              </div>
            } @else {
              <ui-aviso tono="informacion" titulo="Venta a público en general" data-publico>
                Elige a quién se factura. Si nadie la pide, irá a la factura global.
              </ui-aviso>
              <app-elegir-receptor (elegido)="elegirReceptor($event)" />
            }
          }
          @if (esPublico() && !elegido()) {
            <div class="acciones">
              <button
                uiBoton
                type="button"
                variante="fantasma"
                data-a-la-global
                (click)="ref.cerrar()"
              >
                Irá a la global
              </button>
            </div>
          } @else if (receptor(); as r) {
            <dl class="resumen" data-receptor>
              <dt>RFC</dt>
              <dd>{{ r.rfc }}</dd>
              <dt>Nombre</dt>
              <dd>{{ r.nombre }}</dd>
              <dt>Régimen y código postal</dt>
              <dd>{{ r.regimenFiscal }} · {{ r.codigoPostal }}</dd>
            </dl>
            <div class="acciones">
              <button
                uiBoton
                type="button"
                variante="fantasma"
                data-editar-datos
                (click)="capturar()"
              >
                Editar datos fiscales
              </button>
            </div>
            @if (revision(); as previa) {
              <section class="seccion" aria-label="Vista previa" data-vista-previa>
                @if (previa.conceptos.length) {
                  <div class="desplazable">
                    <table class="tabla-simple" aria-label="Conceptos de la factura">
                      <thead>
                        <tr>
                          <th scope="col">Clave</th>
                          <th scope="col">Descripción</th>
                          <th scope="col">Cantidad</th>
                          <th scope="col">Valor unitario</th>
                          <th scope="col">Importe</th>
                        </tr>
                      </thead>
                      <tbody>
                        @for (c of previa.conceptos; track c.numero) {
                          <tr>
                            <td>{{ c.claveProdServ }} · {{ c.claveUnidad }}</td>
                            <td>{{ c.descripcion }}</td>
                            <td>{{ c.cantidad }}</td>
                            <td>{{ pesos(c.valorUnitario) }}</td>
                            <td>{{ pesos(c.importe) }}</td>
                          </tr>
                        }
                      </tbody>
                    </table>
                  </div>
                  <dl class="resumen" data-importes>
                    <dt>Subtotal</dt>
                    <dd>{{ pesos(previa.subtotal) }}</dd>
                    <dt>Descuento</dt>
                    <dd>{{ pesos(previa.descuento) }}</dd>
                    <dt>Impuestos</dt>
                    <dd>{{ pesos(previa.impuestos) }}</dd>
                    <dt>Total de la factura</dt>
                    <dd>{{ pesos(previa.total) }}</dd>
                    @if (previa.ajuste) {
                      <dt>Ajuste de centavos</dt>
                      <dd>{{ pesos(previa.ajuste) }}</dd>
                    }
                  </dl>
                }
                @if (impedimentos().length) {
                  <ui-aviso tono="advertencia" titulo="Hay algo que impide facturar">
                    <ul class="lista-simple" data-impedimentos>
                      @for (i of impedimentos(); track $index) {
                        <li>{{ i }}</li>
                      }
                    </ul>
                  </ui-aviso>
                }
              </section>
            } @else if (sinVistaPrevia()) {
              <ui-aviso tono="advertencia" data-sin-vista-previa>
                No se pudo preparar la vista previa. Al facturar se valida todo.
              </ui-aviso>
            }
            <form class="formulario" novalidate (submit)="facturar($event)">
              <app-campo-de-clave
                etiqueta="Uso del CFDI"
                catalogo="c_UsoCFDI"
                [valor]="uso()"
                (valorChange)="cambiarUso($event)"
                [error]="errorDeUso()"
              />
              @if (opciones().length) {
                <fieldset class="seccion" data-formas>
                  <legend>Forma de pago (elige una)</legend>
                  @for (o of opciones(); track o) {
                    <label class="casilla-fila">
                      <input
                        type="radio"
                        name="forma-pago-fiscal"
                        [value]="o"
                        [checked]="forma() === o"
                        (change)="elegirForma(o)"
                      />
                      {{ o }} {{ descripciones()[o] ?? '' }}
                    </label>
                  }
                </fieldset>
              }
              @if (error(); as e) {
                <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
              }
              @if (detalles().length) {
                <ul class="lista-simple" data-detalles>
                  @for (d of detalles(); track $index) {
                    <li>{{ d }}</li>
                  }
                </ul>
              }
              <div class="acciones">
                <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar()">
                  Cancelar
                </button>
                <button
                  uiBoton
                  type="submit"
                  variante="primario"
                  data-facturar
                  [disabled]="ocupado()"
                >
                  Facturar
                </button>
              </div>
            </form>
          } @else {
            <ui-aviso
              tono="advertencia"
              [titulo]="'Faltan los datos fiscales del ' + (esPublico() ? 'receptor' : 'cliente')"
              data-sin-datos
            >
              La venta no se bloquea: sin datos fiscales irá a la factura global.
            </ui-aviso>
            <div class="acciones">
              <button
                uiBoton
                type="button"
                variante="fantasma"
                data-a-la-global
                (click)="ref.cerrar()"
              >
                Irá a la global
              </button>
              @if (receptorId()) {
                <button
                  uiBoton
                  type="button"
                  variante="primario"
                  data-capturar
                  (click)="capturar()"
                >
                  Capturar datos fiscales
                </button>
              }
            </div>
          }
        }
      }
    </div>
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FacturarDialogo {
  private readonly api = inject(FiscalServicio);
  private readonly ventas = inject(VentasServicio);
  private readonly terceros = inject(TercerosServicio);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly inyector = inject(Injector);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  protected readonly ref = inject<RefSuperposicion<void>>(RefSuperposicion);
  private readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeFacturar;
  private readonly intento = new IntentoLogico();
  private comprobanteId = uuidV7();
  /** El cuerpo enviado sin respuesta definitiva: es el único que se puede repetir. */
  private enviado: PeticionDeComprobante | null = null;
  private usoPropuesto = '';
  private enfocarElegido = false;
  private readonly espera = inject(INTERVALOS_FISCALES).vistaPrevia ?? ESPERA_DE_VISTA_PREVIA;
  private pendiente: ReturnType<typeof setTimeout> | undefined;
  /** Solo vale la respuesta de la última vista previa pedida. */
  private numeroDeVista = 0;
  /** Se retiró la vista previa y la nueva todavía no se pide. */
  private vistaPorPedir = false;

  protected readonly cargando = signal(true);
  protected readonly errorDeCarga = signal<ErrorDeApi | null>(null);
  protected readonly preparacion = signal<Preparacion | null>(null);
  protected readonly venta = signal<DocumentoDetalle | null>(null);
  protected readonly receptor = signal<ReceptorFiscal | null>(null);
  /** El cliente de la venta es el «público en general»: se factura a quien la pide (F15). */
  protected readonly esPublico = signal(false);
  protected readonly elegido = signal<ReceptorElegido | null>(null);
  /** A quién se factura: el cliente de la venta o, en la del público, el elegido. */
  protected readonly receptorId = computed(() =>
    this.esPublico() ? (this.elegido()?.id ?? null) : (this.venta()?.cliente.id ?? null),
  );
  protected readonly uso = signal('');
  protected readonly forma = signal('');
  protected readonly opciones = signal<readonly string[]>([]);
  protected readonly descripciones = signal<Readonly<Record<string, string>>>({});
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly errorDeUso = signal<string | null>(null);
  protected readonly detalles = signal<readonly string[]>([]);
  protected readonly ocupado = signal(false);
  protected readonly sinRespuesta = signal(false);
  protected readonly nota = signal<string | null>(null);
  protected readonly comprobante = signal<Comprobante | null>(null);
  protected readonly yaExistia = signal(false);
  protected readonly revision = signal<Revision | null>(null);
  protected readonly sinVistaPrevia = signal(false);
  protected readonly impedimentos = signal<readonly string[]>([]);
  protected readonly puedeConsultar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_FIS.consultar),
  );

  constructor() {
    void this.cargar();
    const detener = repetir(
      inject(INTERVALOS_FISCALES).dialogo,
      () => {
        const c = this.comprobante();
        return c !== null && sigueEnMovimiento(c.estado) && this.puedeConsultar();
      },
      () => this.refrescar(),
    );
    inject(DestroyRef).onDestroy(() => {
      detener();
      this.descartarVista();
    });
  }

  protected quien(f: Faltante): string {
    return QUIEN_RESUELVE[f.codigo] ?? 'Quien administra la facturación.';
  }

  protected importe(v: DocumentoDetalle): string {
    return formatearImporte(v.total, v.moneda);
  }

  protected async cargar(): Promise<void> {
    this.descartarVista();
    this.cargando.set(true);
    this.errorDeCarga.set(null);
    const [p, v] = await Promise.all([
      this.api.obtenerPreparacion(),
      this.ventas.obtenerDocumento(this.datos.documentoId),
    ]);
    if (!p.ok || !v.ok) {
      this.cargando.set(false);
      this.errorDeCarga.set(!p.ok ? p.error : !v.ok ? v.error : null);
      return;
    }
    let publico = false;
    // Sin permiso para consultar terceros no se puede saber: queda como una venta a su cliente.
    if (
      p.valor.lista &&
      v.valor.cliente.id &&
      tienePermiso(this.sesion.permisos(), PERMISOS_TER.consultar)
    ) {
      const t = await esPublicoEnGeneral(this.terceros, v.valor.cliente.id);
      if (t.ok) publico = t.valor;
      else if (t.error.clase !== 'no-existe' && t.error.clase !== 'permiso') {
        this.cargando.set(false);
        this.errorDeCarga.set(t.error);
        return;
      }
    }
    const destinatario = publico ? this.elegido()?.id : v.valor.cliente.id;
    let receptor: ReceptorFiscal | null = null;
    if (p.valor.lista && destinatario) {
      const r = await this.api.obtenerReceptor(destinatario);
      if (r.ok) receptor = r.valor;
      else if (r.error.clase !== 'no-existe') {
        this.cargando.set(false);
        this.errorDeCarga.set(r.error);
        return;
      }
    }
    this.preparacion.set(p.valor);
    this.venta.set(v.valor);
    // El uso elegido a mano se respeta; el que venía de los datos fiscales sigue al nuevo habitual.
    if (!this.uso() || this.uso() === this.usoPropuesto) {
      this.uso.set(receptor?.usoHabitual ?? '');
    }
    this.usoPropuesto = receptor?.usoHabitual ?? '';
    this.esPublico.set(publico);
    this.receptor.set(receptor);
    this.cargando.set(false);
    if (this.enfocarElegido) this.enfocar('[data-cambiar-receptor]');
    if (p.valor.lista && receptor) await this.previsualizar();
  }

  protected async elegirReceptor(elegido: ReceptorElegido): Promise<void> {
    this.elegido.set(elegido);
    this.limpiarErrores();
    this.enfocarElegido = true;
    await this.cargar();
  }

  /** Vuelve a la búsqueda; nada de lo revisado para el anterior se conserva. */
  protected cambiarReceptor(): void {
    this.descartarVista();
    this.elegido.set(null);
    this.receptor.set(null);
    if (this.uso() === this.usoPropuesto) this.uso.set('');
    this.usoPropuesto = '';
    this.revision.set(null);
    this.sinVistaPrevia.set(false);
    this.impedimentos.set([]);
    this.limpiarErrores();
  }

  /** El control con el foco desaparece al elegir: el foco pasa a lo que lo sustituye. */
  private enfocar(selector: string): void {
    this.enfocarElegido = false;
    afterNextRender(
      () => this.anfitrion.nativeElement.querySelector<HTMLElement>(selector)?.focus(),
      { injector: this.inyector },
    );
  }

  private paraOtro(): { receptorTerceroId?: string } {
    const q = this.esPublico() ? this.elegido() : null;
    return q ? { receptorTerceroId: q.id } : {};
  }

  protected pesos(v: number | null | undefined): string {
    return v === null || v === undefined ? '' : formatearImporte(v, 'MXN');
  }

  /** La vista previa depende del uso: mientras se escribe se retira la anterior y se pide al dejar de escribir. */
  protected cambiarUso(uso: string): void {
    this.uso.set(uso);
    this.errorDeUso.set(null);
    this.programarVista();
  }

  protected elegirForma(forma: string): void {
    this.forma.set(forma);
    this.programarVista(0);
  }

  private programarVista(ms = this.espera): void {
    this.descartarVista();
    this.vistaPorPedir = true;
    this.revision.set(null);
    this.sinVistaPrevia.set(false);
    this.impedimentos.set([]);
    this.pendiente = setTimeout(() => {
      if (!this.ocupado() && !this.comprobante() && !this.sinRespuesta()) {
        void this.previsualizar();
      }
    }, ms);
  }

  private descartarVista(): void {
    clearTimeout(this.pendiente);
    this.numeroDeVista++;
  }

  /**
   * La forma empatada se ofrece en el formulario y un uso sin elegir se pide al facturar: ninguno se repite en la lista.
   * Si la venta ya está facturada, se abre su comprobante.
   */
  private async previsualizar(): Promise<void> {
    this.vistaPorPedir = false;
    this.revision.set(null);
    this.sinVistaPrevia.set(false);
    this.impedimentos.set([]);
    const numero = ++this.numeroDeVista;
    const uso = this.uso().trim();
    const r = await this.api.revisar({
      documentoId: this.datos.documentoId,
      ...this.paraOtro(),
      ...(uso ? { usoCfdi: uso } : {}),
      ...(this.forma() ? { formaPago: this.forma() } : {}),
    });
    if (numero !== this.numeroDeVista || this.comprobante() || this.sinRespuesta()) return;
    if (!r.ok) {
      this.sinVistaPrevia.set(true);
      return;
    }
    const amparado = r.valor.impedimentos.find((i) => i.comprobanteId)?.comprobanteId;
    if (amparado && this.puedeConsultar()) {
      const existente = await this.api.obtenerComprobante(amparado);
      if (numero !== this.numeroDeVista) return;
      if (existente.ok) {
        this.mostrar(existente.valor, true);
        return;
      }
    }
    // El servidor manda: si dice que no hay datos válidos, una fila guardada no cuenta (la del «público en general», DEC-209).
    if (r.valor.impedimentos.some((i) => i.codigo === 'BR-FIS-001')) {
      this.receptor.set(null);
      return;
    }
    this.revision.set(r.valor);
    const lista: string[] = [];
    for (const i of r.valor.impedimentos) {
      if (i.opciones) {
        this.opciones.set(i.opciones);
        await this.describirFormas();
        if (numero !== this.numeroDeVista) return;
      } else if (i.campo === 'usoCfdi') {
        if (uso) this.errorDeUso.set(i.mensaje);
      } else {
        lista.push(i.mensaje, ...(i.lineas ?? []).map(describirFaltante));
      }
    }
    this.impedimentos.set(lista);
  }

  protected capturar(): void {
    const v = this.venta();
    const terceroId = this.receptorId();
    if (!v || !terceroId) return;
    const ref = this.superposicion.abrirPanel<boolean, DatosDeFormularioDeReceptor>(
      FormularioDeReceptor,
      {
        titulo: this.esPublico() ? 'Datos fiscales del receptor' : 'Datos fiscales del cliente',
        datos: { terceroId, cliente: this.elegido()?.nombre ?? v.cliente.nombre },
      },
    );
    ref.cerrado.subscribe((guardado) => {
      if (guardado) {
        this.limpiarErrores();
        void this.cargar();
      }
    });
  }

  protected async facturar(evento: Event): Promise<void> {
    evento.preventDefault();
    const v = this.venta();
    const r = this.receptor();
    if (!v || !r || this.ocupado()) return;
    this.limpiarErrores();
    const uso = this.uso().trim();
    if (!uso) {
      this.errorDeUso.set('Elige el uso del CFDI.');
      return;
    }
    if (this.opciones().length && !this.forma()) {
      this.error.set({ clase: 'regla', mensaje: 'Elige la forma de pago.', recargar: false });
      return;
    }
    await this.enviar({
      comprobanteId: this.comprobanteId,
      documentoId: this.datos.documentoId,
      ...this.paraOtro(),
      usoCfdi: uso,
      ...(this.forma() ? { formaPago: this.forma() } : {}),
      versionDocumento: v.version,
      versionReceptor: r.version,
    });
  }

  protected async repetirEnvio(): Promise<void> {
    if (this.enviado && !this.ocupado()) await this.enviar(this.enviado);
  }

  /** Recupera una respuesta perdida sin volver a enviar. */
  protected async consultar(): Promise<void> {
    if (this.ocupado()) return;
    this.ocupado.set(true);
    this.nota.set(null);
    const r = await this.api.obtenerComprobante(this.comprobanteId);
    this.ocupado.set(false);
    if (r.ok) this.mostrar(r.valor, false);
    else if (r.error.clase === 'no-existe') {
      this.nota.set('Todavía no aparece registrada. Puedes repetir el mismo envío.');
    } else this.nota.set(r.error.mensaje);
  }

  /** Tras un rechazo la venta quedó libre: es otra factura, con identificador nuevo y datos recién leídos. */
  protected corregir(): void {
    this.comprobanteId = uuidV7();
    this.comprobante.set(null);
    this.yaExistia.set(false);
    this.limpiarErrores();
    void this.cargar();
  }

  private async enviar(cuerpo: PeticionDeComprobante): Promise<void> {
    this.ocupado.set(true);
    this.nota.set(null);
    this.enviado = cuerpo;
    const r = await this.intento.ejecutar(cuerpo, (k) => this.api.facturar(cuerpo, k));
    this.ocupado.set(false);
    if (r.ok) {
      this.mostrar(r.valor.comprobante, r.valor.yaExistia);
      return;
    }
    const e = r.error;
    if (SIN_RESPUESTA.has(e.clase) || e.codigo === 'core.idempotencia.en_proceso') {
      this.sinRespuesta.set(true);
      return;
    }
    this.sinRespuesta.set(false);
    this.enviado = null;
    await this.explicar(e);
    // La pausa venció, o aún corre, mientras se facturaba: tras el rechazo se pide la vista previa que faltaba.
    if (this.vistaPorPedir && !this.comprobante() && this.receptor()) {
      this.descartarVista();
      await this.previsualizar();
    }
  }

  private async explicar(e: ErrorDeApi): Promise<void> {
    const cuerpo = e.cuerpo ?? {};
    if (e.codigo === 'BR-FIS-002' && cuerpo['comprobante']) {
      this.mostrar(cuerpo['comprobante'] as Comprobante, true);
      return;
    }
    if (e.codigo === 'BR-FIS-001') {
      this.receptor.set(null);
      return;
    }
    if (e.clase === 'version') {
      this.error.set({
        ...e,
        mensaje:
          'La venta o los datos fiscales cambiaron. Se volvieron a leer: revísalos y factura de nuevo.',
      });
      await this.cargar();
      return;
    }
    this.error.set(e);
    this.errorDeUso.set(errorDeCampo(e, 'usoCfdi'));
    const lineas = (cuerpo['lineas'] as readonly FaltanteDeClave[] | undefined) ?? [];
    const faltantes = (cuerpo['faltantes'] as readonly Faltante[] | undefined) ?? [];
    this.detalles.set([
      ...lineas.map(describirFaltante),
      ...faltantes.map((f) => `${f.mensaje} ${this.quien(f)}`),
    ]);
    if (e.codigo === 'fis.forma_pago.requerida') {
      const opciones = (cuerpo['opciones'] as readonly string[] | undefined) ?? [];
      this.opciones.set(opciones);
      this.forma.set('');
      await this.describirFormas();
    }
  }

  /** Solo la descripción de cada clave ofrecida; si el catálogo no responde, quedan las claves. */
  private async describirFormas(): Promise<void> {
    const contexto = await this.sesion.contextoDeSesion();
    const r = await this.api.buscarEnCatalogo('c_FormaPago', {
      q: '',
      vigenteEn: hoy(contexto?.sucursal.zonaHoraria),
      pagina: 1,
      tamano: 200,
    });
    if (!r.ok) return;
    this.descripciones.set(
      Object.fromEntries(r.valor.datos.map((v: ValorDeCatalogo) => [v.clave, v.descripcion])),
    );
  }

  private mostrar(c: Comprobante, yaExistia: boolean): void {
    this.sinRespuesta.set(false);
    this.enviado = null;
    this.yaExistia.set(yaExistia);
    this.comprobante.set(c);
  }

  private async refrescar(): Promise<void> {
    const actual = this.comprobante();
    if (!actual) return;
    const r = await this.api.obtenerComprobante(actual.id);
    if (r.ok && this.comprobante()?.id === actual.id) this.comprobante.set(r.valor);
  }

  private limpiarErrores(): void {
    this.error.set(null);
    this.errorDeUso.set(null);
    this.detalles.set([]);
    this.nota.set(null);
  }
}
