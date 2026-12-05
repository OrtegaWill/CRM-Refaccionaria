import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  input,
  OnInit,
  output,
  signal,
  untracked,
} from '@angular/core';
import { SesionServicio } from '@nucleo';
import { ENTORNO } from '@nucleo/configuracion/entorno';
import { esIgual, esMayor, formatearCantidad, leerDecimal, restar } from '@nucleo/comun/decimal';
import type { EnvioResuelto } from '@nucleo/comun/envio-congelado';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { MENSAJE_COMA, formatearImporte } from '@nucleo/comun/importe';
import { AVISO_SIN_PESTANA_AL_COMPROBAR } from '@nucleo/comun/operacion-con-diario';
import { PosServicio } from '@nucleo/pos';
import type { FormaDePago } from '@nucleo/pos';
import { DevolucionesServicio, VentasServicio } from '@nucleo/ventas';
import type {
  AutorizacionPrevista,
  CalculoDeDevolucion,
  DestinoDeDevolucion,
  DevolucionRegistrada,
  DocumentoDetalle,
  ErrorDeApi,
  PagoReembolsable,
  ReembolsoRegistrado,
  ResolucionDeDevolucion,
} from '@nucleo/ventas';
import { Aviso, Boton, Campo, SuperposicionServicio } from '@ui';
import { Segmentado, Selector } from '@ui/pesados';
import type { OpcionSelector } from '@ui/pesados';
import { AvisoOperacion } from '../compras/aviso-operacion';
import { MENSAJE_SIN_MOTIVOS } from '../compras/comun-com';
import { AlmacenesDeInv } from '../inventarios/almacenes.servicio';
import { capturaDeLaSesion } from '../inventarios/captura-sesion';
import { abrirComprobante } from './comprobante';
import { ReembolsosPorVer } from './reembolsos-por-ver';
import {
  DatosDeOperacion,
  MotivosDeVenta,
  OperacionDeDinero,
  consultaDeOperacion,
  sondaDeOperacion,
} from './operacion-de-dinero';
import { RenglonDeReembolso, aPeticion, repartirReembolso } from './reembolsos';

type Resultado = Awaited<ReturnType<DevolucionesServicio['registrarDevolucion']>>;
type ResultadoCaja = Awaited<ReturnType<DevolucionesServicio['reembolsar']>>;

export const TIPO_DE_MOTIVO_DEVOLUCION = 'devolucionVenta';
const DESTINOS: readonly OpcionSelector<DestinoDeDevolucion>[] = [
  { valor: 'vendible', etiqueta: 'Regresa a la venta' },
  { valor: 'noVendible', etiqueta: 'No vendible' },
  { valor: 'noReingresa', etiqueta: 'No reingresa' },
];
const SOLO_NO_REINGRESA: readonly OpcionSelector<DestinoDeDevolucion>[] = [DESTINOS[2]];
const RESOLUCIONES = [
  { valor: 'reembolso' as ResolucionDeDevolucion, etiqueta: 'Reembolso' },
  { valor: 'saldoFavor' as ResolucionDeDevolucion, etiqueta: 'Saldo a favor' },
];
const PAUSA_DE_CALCULO_MS = 250;
const CODIGOS_DE_ALMACEN = ['ven.almacen.no_definido', 'ven.devolucion.destino_no_valido'];
export const TEXTO_OTRA_PESTANA =
  'Termina o resuelve eso allá antes de capturar algo nuevo de este documento: si no, el dinero podría devolverse dos veces.';

/** Lo que el servidor pedirá antes de aceptar la devolución, dicho en palabras (DEC-137: toda solicitud dice qué se autoriza). */
export function textoDeAutorizacion(a: AutorizacionPrevista): string {
  if (a.accion === 'ven.devolucion.autorizar')
    return `Otra persona debe autorizar la devolución de ${formatearImporte(a.valorSolicitado)}.`;
  if (a.accion === 'ven.devolucion.autorizar_fuera_de_plazo')
    return `Está fuera de plazo (${formatearCantidad(a.valorSolicitado)} días de retraso): además hace falta la autorización de un nivel superior.`;
  return `Hace falta una autorización (${a.accion}).`;
}

/**
 * Devolver, completa o en partes (IT-042; SPEC-VEN-003 §5.1; BR-VEN-010, BR-VEN-013). **La pantalla no calcula cuánto se
 * devuelve** (criterio 1): cada cambio pide `/ven/devoluciones/calcular` y lo que se muestra y se manda es lo del servidor;
 * solo se manda lo esperado (línea, cantidad, destino). Una línea no pasa de lo que queda (criterio 3). El dinero sale de
 * caja por `POST /pos/reembolsos`, en la misma forma de pago, y una respuesta perdida jamás devuelve el dinero dos veces
 * (criterio 2): el envío queda congelado y solo se repite ese mismo.
 */
@Component({
  selector: 'app-devolucion-panel',
  providers: [ReembolsosPorVer],
  imports: [Aviso, AvisoOperacion, Boton, Campo, Segmentado, Selector],
  template: `
    <p class="solo-lector" aria-live="polite" data-anuncio-devolucion>{{ anuncio() }}</p>
    @if (sinDetalle(); as id) {
      <div class="cuadro" data-devuelta>
        <ui-aviso tono="correcto" titulo="Devolución registrada">
          La devolución sí quedó registrada y no se devolvió dinero otra vez, pero no se pudo leer
          su detalle.
        </ui-aviso>
        <div class="acciones">
          <button uiBoton type="button" data-imprimir-reembolso (click)="imprimirReembolso(id)">
            Imprimir comprobante de reembolso
          </button>
          <button uiBoton type="button" variante="primario" data-listo (click)="terminar.emit()">
            Listo
          </button>
        </div>
      </div>
    } @else if (resultado(); as r) {
      <div class="cuadro" data-devuelta>
        <ui-aviso tono="correcto" titulo="Devolución registrada">
          Folio <code>{{ r.folio }}</code>: {{ importe(r.importeDevolucion) }}.
          @if (r.reembolso !== undefined && mayorQueCero(r.reembolso)) {
            <span data-reembolsado>Se reembolsó {{ importe(r.reembolso) }} en caja.</span>
          }
          @if (r.saldoFavor) {
            <span data-saldo-favor>Saldo a favor: {{ importe(r.saldoFavor.importe) }}.</span>
          }
          @if (mayorQueCero(r.desglose.aAnticipos)) {
            <span data-anticipos-regresados
              >Regresó {{ importe(r.desglose.aAnticipos) }} al saldo de anticipos.</span
            >
          }
          @if (r.devueltoTotal) {
            <span data-devuelto-total>Ya se devolvió todo lo vendido.</span>
          }
        </ui-aviso>
        <div class="acciones">
          @if (
            anticiposEncendidos &&
            (confirmadaConCaja() === r.id ||
              (r.reembolso !== undefined && mayorQueCero(r.reembolso)))
          ) {
            <button uiBoton type="button" data-imprimir-reembolso (click)="imprimirReembolso(r.id)">
              Imprimir comprobante de reembolso
            </button>
          }
          <button uiBoton type="button" variante="primario" data-listo (click)="terminar.emit()">
            Listo
          </button>
        </div>
      </div>
    } @else {
      <div class="pagina-correccion">
        @if (motivos.error(); as e) {
          <ui-aviso tono="peligro" data-error-motivos>{{ e.mensaje }}</ui-aviso>
        } @else if (motivos.sinMotivos()) {
          <ui-aviso tono="advertencia" data-sin-motivos>{{ sinMotivos }}</ui-aviso>
        }
        @if (op.sinPestana()) {
          <ui-aviso tono="peligro" data-sin-pestana>{{ avisoSinPestana }}</ui-aviso>
        }
        <app-aviso-operacion
          que="devolución"
          [fase]="op.fase()"
          [puedeRepetir]="op.hayEnvio"
          [textoOtraPestana]="textoOtraPestana"
          (reintentar)="reintentar()"
          (consultar)="consultar()"
          (cancelar)="op.cancelarEnvio()"
        />
        @for (r of op.recuperadas(); track r.operacionId) {
          <ui-aviso tono="informacion" data-recuperada>
            {{
              r.existe === 'si'
                ? 'Una devolución anterior sí quedó registrada: no se devolvió dinero otra vez.'
                : r.existe === 'no'
                  ? 'Una devolución anterior no llegó a registrarse; puedes capturarla de nuevo.'
                  : 'No se pudo comprobar una devolución anterior: solo se puede consultar, no repetir. No se captura otra devolución hasta saberlo; sin red puedes seguir con otra operación.'
            }}
            @if (r.existe === 'desconocido') {
              <button uiBoton type="button" data-consultar-anterior (click)="consultarAnteriores()">
                Consultar si ya se registró
              </button>
            }
            @if (anticiposEncendidos && r.existe === 'si' && r.pagoIds.length > 0) {
              <button
                uiBoton
                type="button"
                data-imprimir-recuperado
                (click)="imprimirReembolso(r.operacionId)"
              >
                Imprimir comprobante de reembolso
              </button>
            }
          </ui-aviso>
        }
        @if (leyendoDetalle()) {
          <p class="texto" role="status" data-leyendo-detalle>
            Leyendo el detalle de la devolución registrada…
          </p>
        }
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
        }
        @if (topes().length > 0) {
          <ui-aviso
            tono="advertencia"
            titulo="Otra caja ya devolvió parte de esta venta"
            data-topes
          >
            <ul class="lista-aviso">
              @for (t of topes(); track t.lineaId) {
                <li>
                  {{ nombre(t.lineaId) }}: vendida {{ cant(t.vendida) }}, ya devuelta
                  {{ cant(t.devuelta) }}, solo
                  {{ esIgual0(t.devolvible) ? 'no queda nada' : 'queda ' + cant(t.devolvible) }}.
                  @if (!esIgual0(t.devolvible)) {
                    <button
                      uiBoton
                      type="button"
                      variante="fantasma"
                      data-usar-lo-que-queda
                      [attr.aria-label]="'Devolver solo lo que queda de ' + nombre(t.lineaId)"
                      (click)="usarLoQueQueda(t.lineaId, t.devolvible)"
                    >
                      Devolver solo lo que queda
                    </button>
                  }
                </li>
              }
            </ul>
          </ui-aviso>
        }
        <table class="tabla-simple tabla-devolucion" aria-label="Líneas de la venta" data-lineas>
          <thead>
            <tr>
              <th scope="col">Producto y destino de la pieza</th>
              <th scope="col" class="cifra">Vendida</th>
              <th scope="col" class="cifra">Ya devuelta</th>
              <th scope="col" class="cifra">Queda</th>
              <th scope="col" class="cifra">Devolver</th>
              <th scope="col" class="cifra">Se devuelve</th>
            </tr>
          </thead>
          <tbody>
            @for (l of doc().lineas; track l.id) {
              <tr data-linea [attr.data-linea-id]="l.id">
                <td>
                  <code>{{ l.codigo }}</code> {{ l.descripcion }}
                  <ui-selector
                    [etiqueta]="'Destino de ' + l.descripcion"
                    marcador="Elige el destino"
                    [opciones]="opcionesDeDestino(l.id)"
                    [valor]="destinos()[l.id] ?? null"
                    [deshabilitado]="bloqueado()"
                    [error]="erroresDeDestino()[l.id] ?? null"
                    (valorChange)="ponerDestino(l.id, $event)"
                  />
                  @if (almacenPedido(l.id); as tipo) {
                    <ui-selector
                      [etiqueta]="'Almacén de regreso de ' + l.descripcion"
                      marcador="Elige el almacén"
                      [opciones]="opcionesDeAlmacen(tipo)"
                      [valor]="almacenesElegidos()[l.id] ?? null"
                      [deshabilitado]="bloqueado()"
                      (valorChange)="ponerAlmacen(l.id, $event)"
                    />
                    @if (almacenes.cargando()) {
                      <p class="texto" role="status">Leyendo los almacenes…</p>
                    } @else if (almacenes.error(); as e) {
                      <ui-aviso tono="peligro" data-error-almacenes>
                        No se pudieron leer los almacenes. {{ e.mensaje }}
                        <button
                          uiBoton
                          type="button"
                          data-reintentar-almacenes
                          (click)="leerAlmacenes()"
                        >
                          Reintentar
                        </button>
                      </ui-aviso>
                    } @else if (opcionesDeAlmacen(tipo).length === 0) {
                      <ui-aviso tono="advertencia" data-sin-almacenes>
                        No hay un almacén activo para ese destino. Avisa al administrador.
                      </ui-aviso>
                    }
                  }
                </td>
                <td class="cifra">{{ cant(l.cantidad) }}</td>
                <td class="cifra">{{ cant(l.cantidadDevuelta ?? 0) }}</td>
                <td class="cifra" data-queda>{{ cant(quedaDe(l.id)) }}</td>
                <td class="cifra">
                  <input
                    class="entrada-cantidad"
                    type="text"
                    inputmode="decimal"
                    data-devolver
                    [attr.aria-label]="'Cantidad a devolver de ' + l.descripcion"
                    [attr.aria-invalid]="erroresDeCantidad()[l.id] ? 'true' : null"
                    [attr.aria-describedby]="erroresDeCantidad()[l.id] ? 'err-' + l.id : null"
                    [disabled]="bloqueado()"
                    [value]="cantidades()[l.id] ?? ''"
                    (input)="poner(l.id, $any($event.target).value)"
                  />
                  @if (erroresDeCantidad()[l.id]; as e) {
                    <span
                      class="error-campo"
                      role="alert"
                      [id]="'err-' + l.id"
                      data-error-cantidad
                      >{{ e }}</span
                    >
                  }
                </td>
                <td class="cifra" data-importe-linea>{{ importeDeLinea(l.id) }}</td>
              </tr>
            }
          </tbody>
        </table>
        <ui-segmentado
          etiqueta="Qué se hace con el dinero"
          [opciones]="resoluciones"
          [valor]="resolucion()"
          (valorChange)="cambiarResolucion($event)"
        />
        @if (calculando()) {
          <p class="texto" role="status" data-calculando>Calculando…</p>
        }
        @if (errorDeCalculo(); as e) {
          <ui-aviso tono="peligro" data-error-calculo>{{ e.mensaje }}</ui-aviso>
        }
        @if (vigente(); as c) {
          <section class="cuadro" aria-label="Lo que calculó el servidor" data-calculo>
            <p class="total-destacado">
              Se devuelve
              <strong data-importe-devolucion>{{ importe(c.importeDevolucion) }}</strong>
            </p>
            <dl class="resumen" data-desglose>
              @if (mayorQueCero(c.desglose.absorbidoPorSaldoPendiente)) {
                <dt>Lo que aún no se cobraba de la venta</dt>
                <dd>{{ importe(c.desglose.absorbidoPorSaldoPendiente) }}</dd>
              }
              @if (mayorQueCero(c.desglose.absorbidoPorCredito)) {
                <dt>Se descuenta de lo que debe a crédito</dt>
                <dd>{{ importe(c.desglose.absorbidoPorCredito) }}</dd>
              }
              @if (mayorQueCero(c.desglose.aPagosDeCaja)) {
                <dt>
                  {{
                    resolucion() === 'reembolso' ? 'Se devuelve en caja' : 'Pasa a saldo a favor'
                  }}
                </dt>
                <dd data-a-caja>{{ importe(c.desglose.aPagosDeCaja) }}</dd>
              }
              @if (mayorQueCero(c.desglose.aAnticipos)) {
                <dt>Regresa a anticipos</dt>
                <dd data-a-anticipos>{{ importe(c.desglose.aAnticipos) }}</dd>
              }
              @if (mayorQueCero(c.desglose.aSaldoFavorAplicado)) {
                <dt>Regresa a su saldo a favor</dt>
                <dd>{{ importe(c.desglose.aSaldoFavorAplicado) }}</dd>
              }
            </dl>
            @if (c.fueraDePlazo) {
              <ui-aviso tono="advertencia" data-fuera-de-plazo>
                Han pasado {{ c.diasTranscurridos }} días de la venta y el plazo es de
                {{ c.plazoDias }}. Hace falta una autorización de nivel superior.
              </ui-aviso>
            }
            @for (m of c.advertencias ?? []; track m.codigo) {
              <ui-aviso tono="informacion" data-advertencia>{{ m.mensaje }}</ui-aviso>
            }
            @if (c.requiereAutorizacion.length > 0) {
              <ui-aviso
                tono="informacion"
                titulo="Antes de registrar se pedirá"
                data-autorizaciones
              >
                <ul class="lista-aviso">
                  @for (a of c.requiereAutorizacion; track a.accion) {
                    <li>{{ textoDeAutorizacion(a) }}</li>
                  }
                </ul>
              </ui-aviso>
            }
          </section>
        }
        @if (leyendoPagos()) {
          <p class="texto" role="status" data-leyendo-pagos>Leyendo los pagos de la venta…</p>
        }
        @if (errorDePagos(); as e) {
          <ui-aviso tono="peligro" data-error-pagos>
            No se pudieron leer los pagos; sin ellos no se puede reembolsar. {{ e.mensaje }}
            <button uiBoton type="button" data-reintentar-pagos (click)="reintentarPagos()">
              Reintentar
            </button>
          </ui-aviso>
        }
        @if (plan(); as p) {
          <section class="cuadro" aria-label="Reembolso en caja" data-reembolso>
            <h4>Reembolso en caja</h4>
            <p class="texto">
              El dinero se devuelve en la misma forma de pago con la que se cobró.
            </p>
            @for (r of p.renglones; track r.pagoId) {
              <div class="renglon-reembolso" data-renglon-reembolso>
                <span
                  >{{ r.descripcion }}: <strong>{{ importe(r.importe) }}</strong></span
                >
                @if (pideReferencia(r)) {
                  <ui-campo
                    [etiqueta]="'Referencia del reembolso con ' + r.descripcion"
                    [valor]="referencias()[r.pagoId] ?? ''"
                    [error]="erroresDeReferencia()[r.pagoId] ?? null"
                    [deshabilitado]="bloqueado()"
                    (valorChange)="ponerReferencia(r.pagoId, $event)"
                  />
                }
              </div>
            }
            @if (esMayor0(p.faltante)) {
              <ui-aviso tono="peligro" data-no-alcanza>
                Lo reembolsable de los pagos no alcanza para {{ importe(p.faltante) }} de lo que hay
                que devolver. No se puede registrar así: elige «Saldo a favor» o avisa a un
                supervisor.
              </ui-aviso>
            }
          </section>
        }
        <ui-selector
          etiqueta="Motivo de la devolución"
          marcador="Elige un motivo"
          [opciones]="opcionesDeMotivo()"
          [error]="errorMotivo()"
          [deshabilitado]="bloqueado()"
          [(valor)]="motivoId"
        />
        <ui-campo
          etiqueta="Observaciones (opcional)"
          [(valor)]="observaciones"
          [deshabilitado]="bloqueado()"
        />
        <div class="acciones">
          <button
            uiBoton
            type="button"
            variante="primario"
            data-registrar
            [disabled]="!puedeRegistrar()"
            (click)="devolver()"
          >
            Registrar la devolución
          </button>
        </div>
      </div>
    }
  `,
  styles: [
    '.solo-lector { position: absolute; width: 1px; height: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; }',
  ],
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
    './estilos-correcciones.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DevolucionPanel implements OnInit {
  readonly doc = input.required<DocumentoDetalle>();
  /** Otra caja cambió el documento (409 o `BR-VEN-013`): la página lo vuelve a leer. */
  readonly recargar = output<void>();
  readonly terminar = output<void>();

  private readonly api = inject(DevolucionesServicio);
  private readonly ventas = inject(VentasServicio);
  private readonly pos = inject(PosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly porVer = inject(ReembolsosPorVer);
  /** Los `pagoId` del último envío con caja de este panel: el comprobante de su resultado marca solo esos. */
  private pagosEnviados: readonly string[] | undefined;
  private readonly superposicion = inject(SuperposicionServicio);
  protected readonly anticiposEncendidos = inject(ENTORNO).banderas?.anticipos === true;
  /** La primera impresión no es copia; toda otra es reimpresión y queda en bitácora. */
  private readonly reembolsosImpresos = new Set<string>();

  protected imprimirReembolso(operacion: string): void {
    const copia = this.reembolsosImpresos.has(operacion);
    this.reembolsosImpresos.add(operacion);
    this.porVer.marcarAbierto(this.doc().id);
    // Lo recuperado trae sus pagos; lo demás es el resultado del último envío de este panel.
    const pagoIds =
      this.op.recuperadas().find((r) => r.operacionId === operacion)?.pagoIds ?? this.pagosEnviados;
    abrirComprobante(this.superposicion, this.doc().id, copia, 'reembolsoVenta', pagoIds);
  }

  protected readonly motivos = new MotivosDeVenta(
    (t) => this.api.listarMotivos(t),
    TIPO_DE_MOTIVO_DEVOLUCION,
  );
  protected readonly sinMotivos = MENSAJE_SIN_MOTIVOS;
  protected readonly op = new OperacionDeDinero<Resultado | ResultadoCaja>(
    () => this.sesion.usuario(),
    consultaDeOperacion(this.ventas, this.api, this.porVer),
    sondaDeOperacion(this.api),
  );
  protected readonly resoluciones = RESOLUCIONES;

  protected readonly cantidades = signal<Record<string, string>>({});
  protected readonly destinos = signal<Record<string, DestinoDeDevolucion | null>>({});
  protected readonly resolucion = signal<ResolucionDeDevolucion>('reembolso');
  protected readonly motivoId = signal<string | null>(null);
  protected readonly observaciones = signal('');
  protected readonly errorMotivo = signal<string | null>(null);
  protected readonly erroresDeDestino = signal<Record<string, string>>({});
  protected readonly almacenes = inject(AlmacenesDeInv);
  /** Las líneas para las que el servidor pidió indicar el almacén de regreso, y el elegido (D-2). */
  private readonly pidenAlmacen = signal<Record<string, true>>({});
  protected readonly almacenesElegidos = signal<Record<string, string>>({});
  private lineasEnviadas: readonly { readonly lineaId: string }[] = [];
  protected readonly referencias = signal<Record<string, string>>({});
  protected readonly erroresDeReferencia = signal<Record<string, string>>({});
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly topes = signal<
    readonly { lineaId: string; vendida: number; devuelta: number; devolvible: number }[]
  >([]);
  protected readonly resultado = signal<DevolucionRegistrada | null>(null);

  /** Devolución con reembolso en caja confirmada sin la respuesta del envío: la consulta puede no traer el importe. */
  protected readonly confirmadaConCaja = signal<string | null>(null);
  protected readonly sinDetalle = signal<string | null>(null);
  private enviadaConCaja = false;

  protected readonly calculo = signal<CalculoDeDevolucion | null>(null);
  protected readonly calculando = signal(false);
  /** Una sola frase para el lector de pantalla; vacía mientras se calcula (diseno-interfaz.md §9). */
  protected readonly anuncio = computed(() => {
    const c = this.calculando() ? null : this.vigente();
    return c ? `Se devuelve ${this.importe(c.importeDevolucion)}` : '';
  });
  protected readonly errorDeCalculo = signal<ErrorDeApi | null>(null);
  private readonly pagos = signal<readonly PagoReembolsable[] | null>(null);
  private readonly formas = signal<readonly FormaDePago[]>([]);
  protected readonly leyendoPagos = signal(false);
  protected readonly errorDePagos = signal<ErrorDeApi | null>(null);
  /** Hay dinero que devolver en caja: sin los pagos leídos no se registra nada. */
  private readonly faltanLosPagos = computed(() => {
    const c = this.vigente();
    return (
      c !== null &&
      this.resolucion() === 'reembolso' &&
      esMayor(c.desglose.aResolver, 0) &&
      this.plan() === null
    );
  });

  /** El identificador de la operación se genera una vez y sobrevive a los rechazos definitivos: nada se registró con él. */
  private devolucionId = uuidV7();
  private readonly idsDePago = new Map<string, string>();
  private numero = 0;
  private pausa: ReturnType<typeof setTimeout> | null = null;

  protected readonly cant = formatearCantidad;
  protected readonly importe = (n: number) => formatearImporte(n, this.doc().moneda);
  protected readonly textoDeAutorizacion = textoDeAutorizacion;
  protected readonly esIgual0 = (n: number) => esIgual(n, 0);
  protected readonly esMayor0 = (n: number) => esMayor(n, 0);
  protected readonly mayorQueCero = (n: number) => esMayor(n, 0);
  /** Ya registrada y leyendo su detalle: la captura sigue siendo la de esa devolución y no se puede volver a enviar. */
  protected readonly leyendoDetalle = signal(false);
  protected readonly bloqueado = computed(
    () => this.op.fase() !== 'libre' || this.leyendoDetalle(),
  );

  /** Lo que queda por devolver de una línea según el documento que se leyó; el tope firme lo da el servidor. */
  protected quedaDe(lineaId: string): number {
    const l = this.doc().lineas.find((x) => x.id === lineaId);
    return l ? restar(l.cantidad, l.cantidadDevuelta ?? 0) : 0;
  }

  /** Cantidad válida escrita en una línea, o un mensaje. Vacío y cero no son una devolución. */
  protected readonly lecturas = computed(() => {
    const salida: Record<string, { n: number | null; error: string | null }> = {};
    for (const l of this.doc().lineas) {
      const t = (this.cantidades()[l.id] ?? '').trim();
      if (t === '') continue;
      const n = leerDecimal(t);
      if (n === null) {
        salida[l.id] = {
          n: null,
          error: t.includes(',')
            ? MENSAJE_COMA
            : 'Escribe la cantidad con punto decimal (hasta cuatro decimales).',
        };
      } else if (esMayor(n, this.quedaDe(l.id))) {
        const q = this.quedaDe(l.id);
        salida[l.id] = {
          n: null,
          error: esIgual(q, 0)
            ? 'No queda nada por devolver de esta línea.'
            : `Solo queda ${formatearCantidad(q)} por devolver.`,
        };
      } else salida[l.id] = { n, error: null };
    }
    return salida;
  });
  protected readonly erroresDeCantidad = computed(() => {
    const e: Record<string, string> = {};
    for (const [id, v] of Object.entries(this.lecturas())) if (v.error) e[id] = v.error;
    return e;
  });
  /** Las líneas con una cantidad válida mayor que cero. */
  private readonly lineasParaCalcular = computed(() =>
    this.doc()
      .lineas.map((l) => ({ l, n: this.lecturas()[l.id]?.n ?? null }))
      .filter((x): x is { l: (typeof x)['l']; n: number } => x.n !== null && esMayor(x.n, 0)),
  );

  /** El almacén elegido para una línea, solo si su destino regresa la pieza. */
  private conAlmacen(lineaId: string): { almacenId?: string } {
    const almacenId = this.almacenPedido(lineaId) ? this.almacenesElegidos()[lineaId] : undefined;
    return almacenId ? { almacenId } : {};
  }

  /** Lo que se le pide al servidor: línea, cantidad, destino y, si lo pidió, el almacén. Ningún importe. */
  private readonly peticion = computed(() => {
    if (Object.keys(this.erroresDeCantidad()).length > 0) return null;
    const ls = this.lineasParaCalcular();
    if (ls.length === 0) return null;
    return {
      documentoId: this.doc().id,
      lineas: ls.map(({ l, n }) => {
        const destino = this.destinos()[l.id];
        return {
          lineaId: l.id,
          cantidad: n,
          ...(destino ? { destino } : {}),
          ...this.conAlmacen(l.id),
        };
      }),
      resolucion: this.resolucion(),
    };
  });
  private readonly huella = computed(() => JSON.stringify(this.peticion()));
  private huellaCalculada = signal<string | null>(null);
  /** El cálculo que corresponde a lo que hay en pantalla; uno viejo no se muestra ni se usa. */
  protected readonly vigente = computed(() =>
    this.huellaCalculada() === this.huella() && this.peticion() !== null ? this.calculo() : null,
  );

  protected readonly plan = computed(() => {
    const c = this.vigente();
    const p = this.pagos();
    if (!c || p === null || this.resolucion() !== 'reembolso' || !esMayor(c.desglose.aResolver, 0))
      return null;
    const r = repartirReembolso(p, c.desglose.aResolver, () => '');
    // Un id estable por pago: la referencia que se escribe se guarda con él y es la misma que viaja al registrar (IT-054).
    return {
      ...r,
      renglones: r.renglones.map((x) => ({
        ...x,
        pagoId: this.idsDePago.get(x.compensaAPagoId) ?? this.fijarId(x.compensaAPagoId),
      })),
    };
  });

  protected readonly opcionesDeMotivo = computed(() =>
    this.motivos.lista().map((m) => ({ valor: m.id, etiqueta: m.descripcion || m.clave })),
  );

  protected readonly avisoSinPestana = AVISO_SIN_PESTANA_AL_COMPROBAR;
  protected readonly textoOtraPestana = TEXTO_OTRA_PESTANA;

  /** Al abrir: lo que el diario dejó sin resolver de este documento se consulta, no se repite. */
  private async recuperar(): Promise<void> {
    const r = await this.op.recuperar(this.doc().id);
    if (r.some((x) => x.existe === 'si')) this.recargar.emit();
  }

  ngOnInit(): void {
    void this.recuperar();
  }

  /** Se está enviando o consultando: cerrar ahora perdería el folio y lo reembolsado. */
  ocupado(): boolean {
    const fase = this.op.fase();
    return this.leyendoDetalle() || fase === 'enviando' || fase === 'consultando';
  }

  /** Hay algo capturado o sin resolver que se perdería de la pantalla al cerrar. */
  conCaptura(): boolean {
    return (
      this.resultado() === null &&
      this.sinDetalle() === null &&
      (this.op.fase() !== 'libre' ||
        Object.values(this.cantidades()).some((v) => v.trim() !== '') ||
        this.observaciones().trim() !== '')
    );
  }

  constructor() {
    capturaDeLaSesion(
      () => this.bloqueado() || Object.values(this.cantidades()).some((v) => v.trim() !== ''),
      () => {
        this.cantidades.set({});
        this.pidenAlmacen.set({});
        this.almacenesElegidos.set({});
        this.op.descartar();
      },
    );
    effect(() => {
      const p = this.peticion();
      this.huella();
      untracked(() => this.programar(p));
    });
    inject(DestroyRef).onDestroy(() => {
      if (this.pausa !== null) clearTimeout(this.pausa);
      this.numero++;
    });
  }

  // ---- captura ----

  protected nombre(lineaId: string): string {
    const l = this.doc().lineas.find((x) => x.id === lineaId);
    return l ? `${l.codigo} · ${l.descripcion}` : lineaId;
  }

  protected poner(lineaId: string, v: string): void {
    this.cantidades.update((m) => ({ ...m, [lineaId]: v }));
    this.topes.set([]);
  }

  protected ponerDestino(lineaId: string, v: DestinoDeDevolucion | null): void {
    // Otro destino es otro tipo de almacén: se vuelve a lo que decida el servidor.
    if (this.destinos()[lineaId] !== v) {
      this.pidenAlmacen.update((m) => quitar(m, lineaId));
      this.almacenesElegidos.update((m) => quitar(m, lineaId));
    }
    this.destinos.update((m) => ({ ...m, [lineaId]: v }));
    this.erroresDeDestino.update((m) => quitar(m, lineaId));
  }

  /** El tipo de almacén que hay que pedir en la línea, o nada. */
  protected almacenPedido(lineaId: string): 'vendible' | 'noVendible' | null {
    const destino = this.destinos()[lineaId];
    return this.pidenAlmacen()[lineaId] && destino && destino !== 'noReingresa' ? destino : null;
  }

  protected opcionesDeAlmacen(tipo: 'vendible' | 'noVendible'): readonly OpcionSelector<string>[] {
    return this.almacenes
      .activos()
      .filter((a) => a.tipo === tipo)
      .map((a) => ({ valor: a.id, etiqueta: `${a.clave} · ${a.nombre}` }));
  }

  protected ponerAlmacen(lineaId: string, v: string | null): void {
    this.almacenesElegidos.update((m) =>
      v === null ? quitar(m, lineaId) : { ...m, [lineaId]: v },
    );
  }

  /**
   * El servidor señala en `lineas[i].almacenId`, por posición en lo enviado, que falta el almacén o que el de regreso
   * (también el del parámetro) no es del tipo del destino.
   */
  private pedirAlmacen(e: ErrorDeApi, enviadas: readonly { readonly lineaId: string }[]): void {
    const detalle = e.cuerpo?.['detalle'];
    if (!CODIGOS_DE_ALMACEN.includes(e.codigo ?? '') || !Array.isArray(detalle)) return;
    let pedido = false;
    for (const d of detalle as readonly { campo?: unknown }[]) {
      const i = /^lineas\[(\d+)\]\.almacenId$/.exec(String(d?.campo))?.[1];
      const lineaId = i === undefined ? undefined : enviadas[Number(i)]?.lineaId;
      if (!lineaId) continue;
      pedido = true;
      this.pidenAlmacen.update((m) => ({ ...m, [lineaId]: true }));
    }
    if (pedido) void this.leerAlmacenes();
  }

  /** Se leen de nuevo cada vez: uno elegido que dejó de estar activo se descarta. */
  protected async leerAlmacenes(): Promise<void> {
    await this.almacenes.invalidar();
    if (this.almacenes.error() || this.bloqueado()) return;
    const activos = this.almacenes.activos();
    this.almacenesElegidos.update((m) => {
      const quedan = Object.entries(m).filter(([lineaId, id]) =>
        activos.some((a) => a.id === id && a.tipo === this.destinos()[lineaId]),
      );
      return quedan.length === Object.keys(m).length ? m : Object.fromEntries(quedan);
    });
  }

  protected opcionesDeDestino(lineaId: string): readonly OpcionSelector<DestinoDeDevolucion>[] {
    const l = this.doc().lineas.find((x) => x.id === lineaId);
    // Sin almacén de salida es un concepto sin existencias: no hay pieza que regresar (D-3).
    return !l?.almacenId || l.surtidaPorOrigen === true ? SOLO_NO_REINGRESA : DESTINOS;
  }

  protected cambiarResolucion(v: ResolucionDeDevolucion | null): void {
    if (v !== null && !this.bloqueado()) this.resolucion.set(v);
  }

  protected usarLoQueQueda(lineaId: string, devolvible: number): void {
    this.poner(lineaId, String(devolvible));
  }

  protected importeDeLinea(lineaId: string): string {
    const l = this.vigente()?.lineas.find((x) => x.lineaId === lineaId);
    return l ? this.importe(l.importe) : '';
  }

  protected pideReferencia(r: RenglonDeReembolso): boolean {
    return (
      this.formas().find((f) => f.id === r.formaPagoId || f.clave === r.formaPagoId)
        ?.requiereReferencia === true
    );
  }

  protected ponerReferencia(pagoId: string, v: string): void {
    this.referencias.update((m) => ({ ...m, [pagoId]: v }));
    this.erroresDeReferencia.update((m) => quitar(m, pagoId));
  }

  // ---- cálculo del servidor ----

  /** Pide el cálculo tras una pausa corta; solo la última respuesta se pinta (una vieja no pisa a una nueva). */
  private programar(p: ReturnType<typeof this.peticion>): void {
    if (this.pausa !== null) clearTimeout(this.pausa);
    const mio = ++this.numero;
    this.errorDeCalculo.set(null);
    this.errorDePagos.set(null);
    this.leyendoPagos.set(false);
    if (p === null) {
      this.calculando.set(false);
      this.calculo.set(null);
      this.huellaCalculada.set(null);
      return;
    }
    this.calculando.set(true);
    const huella = JSON.stringify(p);
    this.pausa = setTimeout(() => void this.calcular(p, huella, mio), PAUSA_DE_CALCULO_MS);
  }

  private async calcular(
    p: NonNullable<ReturnType<typeof this.peticion>>,
    huella: string,
    mio: number,
  ): Promise<void> {
    const r = await this.api.calcular(p);
    if (mio !== this.numero) return;
    this.calculando.set(false);
    if (r.ok) {
      this.calculo.set(r.valor);
      this.huellaCalculada.set(huella);
      this.topes.set([]);
      if (this.resolucion() === 'reembolso' && esMayor(r.valor.desglose.aResolver, 0))
        await this.cargarPagos(mio);
      return;
    }
    this.calculo.set(null);
    this.huellaCalculada.set(null);
    this.pedirAlmacen(r.error, p.lineas);
    this.alRechazar(r.error);
  }

  protected async reintentarPagos(): Promise<void> {
    await this.cargarPagos(this.numero);
  }

  /** Solo la lectura del cálculo vigente cuenta; mientras corre o si falla no hay pagos, y no se puede registrar. */
  private async cargarPagos(mio: number): Promise<void> {
    this.pagos.set(null);
    this.errorDePagos.set(null);
    this.leyendoPagos.set(true);
    const [pagos, formas] = await Promise.all([
      this.api.pagosReembolsables(this.doc().id),
      this.pos.listarFormasDePago(),
    ]);
    if (mio !== this.numero) return;
    this.leyendoPagos.set(false);
    if (formas.ok) this.formas.set(formas.valor);
    if (pagos.ok) {
      this.pagos.set(pagos.valor.pagos);
      this.turno = pagos.valor.turnoActual;
    } else this.errorDePagos.set(pagos.error);
  }

  private turno: { abierto: boolean; deDiaAnterior: boolean } | null = null;

  /** `BR-VEN-013` trae lo que queda; un 409 de versión pide volver a leer. En los dos se explica y no se reenvía. */
  private alRechazar(e: ErrorDeApi): void {
    if (e.codigo === 'BR-VEN-013') {
      const lineas = e.cuerpo?.['lineas'];
      this.topes.set(Array.isArray(lineas) ? (lineas as never) : []);
      this.errorDeCalculo.set(null);
      this.recargar.emit();
      return;
    }
    if (e.codigo === 'core.version_obsoleta') this.recargar.emit();
    this.errorDeCalculo.set(e);
  }

  // ---- envío ----

  protected readonly puedeRegistrar = computed(
    () =>
      !this.bloqueado() &&
      !this.calculando() &&
      this.vigente() !== null &&
      !this.motivos.sinMotivos() &&
      !this.faltanLosPagos() &&
      (this.plan() === null || !esMayor(this.plan()?.faltante ?? 0, 0)),
  );

  protected async devolver(): Promise<void> {
    const c = this.vigente();
    if (!c || !this.puedeRegistrar()) return;
    this.error.set(null);
    const motivoId = this.motivoId();
    this.errorMotivo.set(motivoId ? null : 'Elige el motivo.');
    const sinDestino: Record<string, string> = {};
    for (const l of c.lineas)
      if (!this.destinos()[l.lineaId]) sinDestino[l.lineaId] = 'Elige el destino de la pieza.';
    this.erroresDeDestino.set(sinDestino);
    if (!motivoId || Object.keys(sinDestino).length > 0) return;

    const lineas = c.lineas.map((l) => ({
      lineaId: l.lineaId,
      cantidad: l.cantidad,
      destino: this.destinos()[l.lineaId] as DestinoDeDevolucion,
      ...this.conAlmacen(l.lineaId),
    }));
    this.lineasEnviadas = lineas;
    const observaciones = this.observaciones().trim();
    const base = { motivoId, ...(observaciones ? { observaciones } : {}), version: c.version };

    const plan = this.plan();
    if (plan !== null) {
      if (this.turno && !this.turno.abierto) {
        this.error.set(this.mensaje('BR-POS-001'));
        return;
      }
      if (this.turno?.deDiaAnterior) {
        this.error.set(this.mensaje('pos.turno.de_dia_anterior'));
        return;
      }
      // Un id por pago, estable mientras no se registre nada con él.
      const renglones = plan.renglones.map((r) => ({
        ...r,
        pagoId: this.idsDePago.get(r.compensaAPagoId) ?? this.fijarId(r.compensaAPagoId),
      }));
      const faltaRef: Record<string, string> = {};
      for (const r of renglones)
        if (this.pideReferencia(r) && !(this.referencias()[r.pagoId] ?? '').trim())
          faltaRef[r.pagoId] = 'Escribe la referencia del reembolso.';
      this.erroresDeReferencia.set(faltaRef);
      if (Object.keys(faltaRef).length > 0) return;
      const reembolsos = aPeticion(renglones, this.referencias());
      const datos: DatosDeOperacion = {
        tipo: 'devolucion',
        operacionId: this.devolucionId,
        documentoId: this.doc().id,
        pagoIds: renglones.map((r) => r.pagoId),
      };
      const cuerpo = {
        tipo: 'devolucion' as const,
        operacionId: this.devolucionId,
        documentoId: this.doc().id,
        ...base,
        lineas,
        reembolsos,
      };
      this.enviadaConCaja = true;
      this.pagosEnviados = datos.pagoIds;
      await this.alResolver(await this.op.enviar(datos, (k) => this.api.reembolsar(cuerpo, k)));
      return;
    }
    const datos: DatosDeOperacion = {
      tipo: 'devolucion',
      operacionId: this.devolucionId,
      documentoId: this.doc().id,
      pagoIds: [],
    };
    const cuerpo = {
      devolucionId: this.devolucionId,
      documentoId: this.doc().id,
      lineas,
      resolucion: this.resolucion(),
      ...base,
    };
    this.enviadaConCaja = false;
    await this.alResolver(
      await this.op.enviar(datos, (k) => this.api.registrarDevolucion(cuerpo, k)),
    );
  }

  private fijarId(compensaAPagoId: string): string {
    const id = uuidV7();
    this.idsDePago.set(compensaAPagoId, id);
    return id;
  }

  private mensaje(codigo: string): ErrorDeApi {
    return { clase: 'regla', codigo, mensaje: MENSAJES_LOCALES[codigo] ?? codigo, recargar: false };
  }

  protected async reintentar(): Promise<void> {
    await this.alResolver(await this.op.reintentar());
  }

  /** Vuelve a preguntar por lo que quedó sin saberse al recargar. */
  protected async consultarAnteriores(): Promise<void> {
    await this.op.consultarRecuperadas();
  }

  /** `si`: el servidor sí lo registró; se muestra el registro y **no se devuelve de nuevo**. */
  protected async consultar(): Promise<void> {
    if ((await this.op.consultar()) !== 'si') return;
    await this.mostrarRegistrada();
  }

  private async mostrarRegistrada(): Promise<void> {
    const id = this.devolucionId;
    // No se vuelve a liberar: lo que sigue es el resultado, el aviso sin detalle o el cierre del panel.
    this.leyendoDetalle.set(true);
    const r = await this.api.obtenerDevolucion(id);
    if (this.enviadaConCaja) this.confirmadaConCaja.set(r.ok ? r.valor.id : id);
    if (r.ok) this.resultado.set(r.valor);
    else if (this.anticiposEncendidos && this.enviadaConCaja) this.sinDetalle.set(id);
    else this.terminar.emit();
    this.nuevaOperacion();
  }

  private nuevaOperacion(): void {
    this.devolucionId = uuidV7();
    this.idsDePago.clear();
  }

  private async alResolver(
    e: EnvioResuelto<DatosDeOperacion, Resultado | ResultadoCaja> | null,
  ): Promise<void> {
    if (!e || e.destino === 'por-confirmar') return;
    const r = e.resultado;
    // Con dinero de caja ya confirmado, su comprobante queda por ver aunque se cierre sin imprimir (IT-166, C7).
    if (e.datos.pagoIds.length > 0 && yaRegistrada(r))
      this.porVer.recordar(e.datos.documentoId, e.datos.pagoIds);
    if (r.ok) {
      const v = r.valor;
      this.resultado.set(
        'resultado' in v ? ((v as ReembolsoRegistrado).resultado as DevolucionRegistrada) : v,
      );
      this.nuevaOperacion();
      return;
    }
    const codigo = r.error.codigo;
    // «Ya estaba registrada»: un envío anterior sí llegó. Es un éxito: se muestra el registro, nunca una segunda devolución.
    if (yaRegistrada(r)) {
      await this.mostrarRegistrada();
      return;
    }
    if (codigo === 'BR-VEN-013' || codigo === 'core.version_obsoleta') {
      this.alRechazar(r.error);
      this.error.set(r.error);
      this.huellaCalculada.set(null);
      return;
    }
    if (codigo === 'ven.devolucion.reembolso_distinto') this.huellaCalculada.set(null);
    // El almacén dejó de servir entre el cálculo y el envío: se pide en la línea y se vuelve a calcular.
    if (CODIGOS_DE_ALMACEN.includes(codigo ?? '')) {
      this.pedirAlmacen(r.error, this.lineasEnviadas);
      this.huellaCalculada.set(null);
      this.programar(this.peticion());
    }
    // Había dinero que devolver y la pantalla no lo sabía: se vuelve a calcular y a leer los pagos.
    if (codigo === 'ven.operacion.requiere_caja') {
      this.huellaCalculada.set(null);
      this.programar(this.peticion());
    }
    this.error.set(r.error);
  }
}

const MENSAJES_LOCALES: Readonly<Record<string, string>> = {
  'BR-POS-001': 'No tienes un turno abierto. Ábrelo en Caja para devolver dinero.',
  'pos.turno.de_dia_anterior':
    'Tu turno es de un día anterior. Haz el corte en Caja y abre uno nuevo antes de devolver dinero.',
};

/** El servidor dice que quedó: lo respondió ahora o contesta que un envío anterior ya la había registrado. */
function yaRegistrada(r: Resultado | ResultadoCaja): boolean {
  if (r.ok) return true;
  const codigo = r.error.codigo;
  return codigo === 'ven.devolucion.ya_registrada' || codigo === 'pos.pago.ya_registrado';
}

/** Lo mismo sin esa clave. */
function quitar<T>(m: Record<string, T>, clave: string): Record<string, T> {
  return Object.fromEntries(Object.entries(m).filter(([k]) => k !== clave));
}
