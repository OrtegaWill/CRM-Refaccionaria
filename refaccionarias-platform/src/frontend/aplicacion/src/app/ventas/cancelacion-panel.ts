import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { SesionServicio } from '@nucleo';
import { ENTORNO } from '@nucleo/configuracion/entorno';
import { esMayor } from '@nucleo/comun/decimal';
import type { EnvioResuelto } from '@nucleo/comun/envio-congelado';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { formatearImporte } from '@nucleo/comun/importe';
import { MENSAJE_VENCIDO_SIN_ENCONTRAR } from '@nucleo/comun/llamar-api';
import { AVISO_SIN_PESTANA_AL_COMPROBAR } from '@nucleo/comun/operacion-con-diario';
import { PosServicio } from '@nucleo/pos';
import type { FormaDePago } from '@nucleo/pos';
import { DevolucionesServicio, VentasServicio } from '@nucleo/ventas';
import type {
  DocumentoDetalle,
  ErrorDeApi,
  PagoReembolsable,
  ReembolsoRegistrado,
  VentaCancelada,
} from '@nucleo/ventas';
import { Aviso, Boton, Campo, SuperposicionServicio } from '@ui';
import { Selector } from '@ui/pesados';
import { AvisoOperacion } from '../compras/aviso-operacion';
import { MENSAJE_SIN_MOTIVOS } from '../compras/comun-com';
import { capturaDeLaSesion } from '../inventarios/captura-sesion';
import { abrirComprobante } from './comprobante';
import { ReembolsosPorVer } from './reembolsos-por-ver';
import { TEXTO_OTRA_PESTANA } from './devolucion-panel';
import {
  DatosDeOperacion,
  MotivosDeVenta,
  OperacionDeDinero,
  consultaDeOperacion,
} from './operacion-de-dinero';
import { RenglonDeReembolso, aPeticion, reembolsarTodo } from './reembolsos';

type Resultado = Awaited<ReturnType<DevolucionesServicio['cancelar']>>;
type ResultadoCaja = Awaited<ReturnType<DevolucionesServicio['reembolsar']>>;

export const TIPO_DE_MOTIVO_CANCELACION = 'cancelacionVenta';

/**
 * Cancelar una venta completa, con motivo (IT-042; SPEC-VEN-003 §5.1, «Cancelar»; BR-VEN-009). Sin dinero de caja que devolver
 * va por `POST /ven/documentos/{id}/cancelar`; con él, por `POST /pos/reembolsos`, a cada pago en su misma forma y hasta lo
 * reembolsable. **El importe de cada reembolso es el que dice el servidor** (`pagos-reembolsables`); la pantalla no calcula.
 * Una respuesta perdida jamás devuelve el dinero dos veces: el envío queda congelado (misma clave) y el diario recuerda el
 * identificador de la cancelación y de sus pagos.
 */
@Component({
  selector: 'app-cancelacion-panel',
  providers: [ReembolsosPorVer],
  imports: [Aviso, AvisoOperacion, Boton, Campo, Selector],
  template: `
    @if (confirmada(); as id) {
      <div class="cuadro" data-cancelada>
        <ui-aviso tono="correcto" titulo="Venta cancelada">
          La cancelación de <code>{{ doc().folio }}</code> sí quedó registrada: no se devolvió
          dinero otra vez.
        </ui-aviso>
        <div class="acciones">
          <button uiBoton type="button" data-imprimir-reembolso (click)="imprimirReembolso(id)">
            Imprimir comprobante de reembolso
          </button>
          <button uiBoton type="button" variante="primario" data-listo (click)="cerrarConfirmada()">
            Listo
          </button>
        </div>
      </div>
    } @else if (resultado(); as r) {
      <div class="cuadro" data-cancelada>
        <ui-aviso tono="correcto" titulo="Venta cancelada">
          Folio <code>{{ r.folio }}</code>: {{ importe(r.importeCancelado) }}.
          @if (r.reembolsado !== undefined && mayorQueCero(r.reembolsado)) {
            <span data-reembolsado>Se reembolsó {{ importe(r.reembolsado) }} en caja.</span>
          }
          @if (r.anticiposRegresados !== undefined && mayorQueCero(r.anticiposRegresados)) {
            <span data-anticipos-regresados
              >Regresó {{ importe(r.anticiposRegresados) }} al saldo de anticipos.</span
            >
          }
        </ui-aviso>
        <div class="acciones">
          @if (anticiposEncendidos && r.reembolsado !== undefined && mayorQueCero(r.reembolsado)) {
            <button
              uiBoton
              type="button"
              data-imprimir-reembolso
              (click)="imprimirReembolso(r.cancelacionId)"
            >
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
        @if (op.vencida() && op.fase() === 'por-confirmar') {
          <ui-aviso tono="advertencia" data-vencido>{{ mensajeVencido }}</ui-aviso>
        }
        <app-aviso-operacion
          que="cancelación"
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
                ? 'Una cancelación anterior sí quedó registrada: no se devolvió dinero otra vez.'
                : r.existe === 'no'
                  ? 'Una cancelación anterior no llegó a registrarse; puedes capturarla de nuevo.'
                  : 'No se pudo comprobar una cancelación anterior: solo se puede consultar, no repetir. No se captura otra cancelación hasta saberlo; sin red puedes seguir con otra operación.'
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
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
        }
        <p class="texto">
          Se cancela toda la venta <code>{{ doc().folio }}</code> por {{ importe(doc().total) }}.
          Las piezas regresan al inventario y el dinero cobrado se devuelve en la misma forma de
          pago.
        </p>
        @if (leyendoPagos()) {
          <p class="texto" role="status" data-leyendo-pagos>Leyendo los pagos de la venta…</p>
        }
        @if (errorDePagos(); as e) {
          <ui-aviso tono="peligro" data-error-pagos>
            No se pudieron leer los pagos; sin ellos no se puede cancelar. {{ e.mensaje }}
            <button uiBoton type="button" data-reintentar-pagos (click)="leerPagos()">
              Reintentar
            </button>
          </ui-aviso>
        }
        @if (plan(); as p) {
          <section class="cuadro" aria-label="Reembolso en caja" data-reembolso>
            <h4>Reembolso en caja</h4>
            @for (r of p; track r.pagoId) {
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
          </section>
        }
        <ui-selector
          etiqueta="Motivo de la cancelación"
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
            variante="destructivo"
            data-cancelar-venta
            [disabled]="!puedeCancelar()"
            (click)="cancelar()"
          >
            Cancelar la venta
          </button>
        </div>
      </div>
    }
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
    './estilos-correcciones.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CancelacionPanel implements OnInit {
  readonly doc = input.required<DocumentoDetalle>();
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
    TIPO_DE_MOTIVO_CANCELACION,
  );
  protected readonly sinMotivos = MENSAJE_SIN_MOTIVOS;
  protected readonly avisoSinPestana = AVISO_SIN_PESTANA_AL_COMPROBAR;
  /** IT-244, ciclo 2: tras un vencimiento solo se repite el mismo envío. */
  protected readonly mensajeVencido = MENSAJE_VENCIDO_SIN_ENCONTRAR;
  protected readonly textoOtraPestana = TEXTO_OTRA_PESTANA;
  protected readonly op = new OperacionDeDinero<Resultado | ResultadoCaja>(
    () => this.sesion.usuario(),
    consultaDeOperacion(this.ventas, this.api, this.porVer),
  );

  protected readonly motivoId = signal<string | null>(null);
  protected readonly observaciones = signal('');
  protected readonly errorMotivo = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly resultado = signal<VentaCancelada | null>(null);
  /** La cancelación con reembolso en caja que se confirmó por «Consultar»: su identificador. */
  protected readonly confirmada = signal<string | null>(null);
  private enviadaConCaja = false;
  protected readonly referencias = signal<Record<string, string>>({});
  protected readonly erroresDeReferencia = signal<Record<string, string>>({});
  private readonly pagos = signal<readonly PagoReembolsable[] | null>(null);
  private readonly formas = signal<readonly FormaDePago[]>([]);
  protected readonly leyendoPagos = signal(false);
  protected readonly errorDePagos = signal<ErrorDeApi | null>(null);
  private turno: { abierto: boolean; deDiaAnterior: boolean } | null = null;

  /** Estables mientras no se registre nada con ellos: un reintento nunca estrena identificadores. */
  private cancelacionId = uuidV7();
  private readonly idsDePago = new Map<string, string>();

  protected readonly importe = (n: number) => formatearImporte(n, this.doc().moneda);
  protected readonly mayorQueCero = (n: number) => esMayor(n, 0);
  protected readonly bloqueado = computed(() => this.op.fase() !== 'libre');
  protected readonly opcionesDeMotivo = computed(() =>
    this.motivos.lista().map((m) => ({ valor: m.id, etiqueta: m.descripcion || m.clave })),
  );

  /** Un reembolso por pago, cada uno hasta lo reembolsable que dijo el servidor; ninguno se calcula aquí. */
  protected readonly plan = computed<readonly RenglonDeReembolso[] | null>(() => {
    const p = this.pagos();
    if (p === null) return null;
    const r = reembolsarTodo(p, () => '').renglones;
    return r.length === 0
      ? null
      : r.map((x) => ({ ...x, pagoId: this.idDePago(x.compensaAPagoId) }));
  });
  protected readonly puedeCancelar = computed(
    () => !this.bloqueado() && this.pagos() !== null && !this.motivos.sinMotivos(),
  );

  /** Se está enviando o consultando: cerrar ahora perdería el folio y lo reembolsado. */
  ocupado(): boolean {
    const fase = this.op.fase();
    return fase === 'enviando' || fase === 'consultando';
  }

  /** Hay algo capturado o sin resolver que se perdería de la pantalla al cerrar. */
  conCaptura(): boolean {
    return (
      this.resultado() === null &&
      this.confirmada() === null &&
      (this.op.fase() !== 'libre' ||
        this.motivoId() !== null ||
        Object.values(this.referencias()).some((v) => v.trim() !== '') ||
        this.observaciones().trim() !== '')
    );
  }

  constructor() {
    capturaDeLaSesion(
      () => this.bloqueado(),
      () => this.op.descartar(),
    );
  }

  ngOnInit(): void {
    void this.iniciar();
  }

  private async iniciar(): Promise<void> {
    void this.leerPagos();
    const r = await this.op.recuperar(this.doc().id);
    if (r.some((x) => x.existe === 'si')) this.recargar.emit();
  }

  protected async leerPagos(): Promise<void> {
    if (this.leyendoPagos()) return;
    this.leyendoPagos.set(true);
    this.errorDePagos.set(null);
    const [pagos, formas] = await Promise.all([
      this.api.pagosReembolsables(this.doc().id),
      this.pos.listarFormasDePago(),
    ]);
    this.leyendoPagos.set(false);
    if (formas.ok) this.formas.set(formas.valor);
    if (pagos.ok) {
      this.pagos.set(pagos.valor.pagos);
      this.turno = pagos.valor.turnoActual;
    } else this.errorDePagos.set(pagos.error);
  }

  private idDePago(compensaAPagoId: string): string {
    let id = this.idsDePago.get(compensaAPagoId);
    if (!id) {
      id = uuidV7();
      this.idsDePago.set(compensaAPagoId, id);
    }
    return id;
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

  protected async cancelar(): Promise<void> {
    if (!this.puedeCancelar()) return;
    this.error.set(null);
    const motivoId = this.motivoId();
    this.errorMotivo.set(motivoId ? null : 'Elige el motivo.');
    if (!motivoId) return;
    const observaciones = this.observaciones().trim();
    const base = {
      motivoId,
      ...(observaciones ? { observaciones } : {}),
      version: this.doc().version,
    };
    const renglones = this.plan();

    if (renglones !== null) {
      if (this.turno && !this.turno.abierto) {
        this.error.set(
          this.local(
            'BR-POS-001',
            'No tienes un turno abierto. Ábrelo en Caja para devolver dinero.',
          ),
        );
        return;
      }
      if (this.turno?.deDiaAnterior) {
        this.error.set(
          this.local(
            'pos.turno.de_dia_anterior',
            'Tu turno es de un día anterior. Haz el corte en Caja y abre uno nuevo antes de devolver dinero.',
          ),
        );
        return;
      }
      const faltaRef: Record<string, string> = {};
      for (const r of renglones)
        if (this.pideReferencia(r) && !(this.referencias()[r.pagoId] ?? '').trim())
          faltaRef[r.pagoId] = 'Escribe la referencia del reembolso.';
      this.erroresDeReferencia.set(faltaRef);
      if (Object.keys(faltaRef).length > 0) return;
      const datos: DatosDeOperacion = {
        tipo: 'cancelacion',
        operacionId: this.cancelacionId,
        documentoId: this.doc().id,
        pagoIds: renglones.map((r) => r.pagoId),
      };
      const cuerpo = {
        tipo: 'cancelacion' as const,
        operacionId: this.cancelacionId,
        documentoId: this.doc().id,
        ...base,
        reembolsos: aPeticion(renglones, this.referencias()),
      };
      this.enviadaConCaja = true;
      this.pagosEnviados = datos.pagoIds;
      await this.alResolver(await this.op.enviar(datos, (k) => this.api.reembolsar(cuerpo, k)));
      return;
    }
    const datos: DatosDeOperacion = {
      tipo: 'cancelacion',
      operacionId: this.cancelacionId,
      documentoId: this.doc().id,
      pagoIds: [],
    };
    const cuerpo = { cancelacionId: this.cancelacionId, ...base };
    this.enviadaConCaja = false;
    await this.alResolver(
      await this.op.enviar(datos, (k) => this.api.cancelar(this.doc().id, cuerpo, k)),
    );
  }

  private local(codigo: string, mensaje: string): ErrorDeApi {
    return { clase: 'regla', codigo, mensaje, recargar: false };
  }

  protected async reintentar(): Promise<void> {
    await this.alResolver(await this.op.reintentar());
  }

  /** Vuelve a preguntar por lo que quedó sin saberse al recargar: si sí quedó, la pantalla se pone al día. */
  protected async consultarAnteriores(): Promise<void> {
    await this.op.consultarRecuperadas();
    if (this.op.recuperadas().some((r) => r.existe === 'si')) this.recargar.emit();
  }

  /** `si`: el servidor sí la registró; se muestra el registro y **no se devuelve de nuevo**. */
  protected async consultar(): Promise<void> {
    if ((await this.op.consultar()) === 'si') this.mostrarConfirmada();
  }

  /** Registrada sin la respuesta de su envío: con dinero de caja se ofrece el comprobante antes de cerrar. */
  private mostrarConfirmada(): void {
    if (this.anticiposEncendidos && this.enviadaConCaja) {
      // Se avisa a la página hasta «Listo»: releer antes quitaría el panel sin ofrecer el comprobante.
      this.confirmada.set(this.cancelacionId);
      return;
    }
    this.cerrarConfirmada();
  }

  protected cerrarConfirmada(): void {
    this.recargar.emit();
    this.terminar.emit();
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
        'resultado' in v ? ((v as ReembolsoRegistrado).resultado as VentaCancelada) : v,
      );
      this.cancelacionId = uuidV7();
      this.idsDePago.clear();
      return;
    }
    const codigo = r.error.codigo;
    // «Ya estaba registrada»: un envío anterior sí llegó. Es un éxito, nunca una segunda cancelación.
    if (yaRegistrada(r)) {
      this.mostrarConfirmada();
      return;
    }
    if (codigo === 'core.version_obsoleta') this.recargar.emit();
    // Había dinero que devolver y la pantalla no lo sabía: se vuelve a leer lo reembolsable, con otro intento.
    if (codigo === 'ven.operacion.requiere_caja') {
      this.pagos.set(null);
      await this.leerPagos();
    }
    this.error.set(r.error);
  }
}

/** El servidor dice que quedó: lo respondió ahora o contesta que un envío anterior ya la había registrado. */
function yaRegistrada(r: Resultado | ResultadoCaja): boolean {
  if (r.ok) return true;
  const codigo = r.error.codigo;
  return codigo === 'ven.cancelacion.ya_registrada' || codigo === 'pos.pago.ya_registrado';
}

/** Lo mismo sin esa clave. */
function quitar<T>(m: Record<string, T>, clave: string): Record<string, T> {
  return Object.fromEntries(Object.entries(m).filter(([k]) => k !== clave));
}
