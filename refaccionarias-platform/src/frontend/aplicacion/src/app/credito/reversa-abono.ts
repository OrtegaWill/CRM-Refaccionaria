import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { SesionServicio } from '@nucleo';
import { esMayor } from '@nucleo/comun/decimal';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { FinanzasServicio } from '@nucleo/finanzas';
import type {
  Abono,
  ErrorDeApi,
  PagoReembolsable,
  PagosReembolsables,
  ReembolsoDeAbono,
  ReversaDeAbonoPeticion,
  ReversaDeAbonoRegistrada,
} from '@nucleo/finanzas';
import { PosServicio } from '@nucleo/pos';
import { VentasServicio } from '@nucleo/ventas';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { Selector } from '@ui/pesados';
import { capturaDeLaSesion, guardarCierreDelPanel } from '../inventarios/captura-sesion';
import { ControladorDeCobro } from '../ventas/cobro';
import { EnvioSinRespuesta } from '../ventas/envio-sin-respuesta';
import { adaptadorDePos } from './adaptador-de-pos';
import { importeFin, MENSAJE_SIN_MOTIVOS, TIPO_DE_MOTIVO_REVERSA } from './comun-fin';

/** H8 (DEC-214, C4): `revertirAbono` sale a `POST /pos/reembolsos`; la sonda va a esa misma ruta, no a `/pos/cobros`. */
const REVERSA_SALE_A_REEMBOLSOS = { tipo: 'reembolso' } as const;

/**
 * Reversa de un abono registrado por error (IT-038; SPEC-FIN-001 §5.1, BR-FIN-003; SPEC-VEN-003 §5.1, `tipo: "abono"`). **Es
 * total**: se revierte el abono entero; uno por una cantidad equivocada se revierte y se vuelve a capturar. Devuelve el dinero
 * por caja, en la misma forma de pago en que entró y en el turno de quien atiende; cada pago se devuelve hasta lo que el
 * servidor dice que es reembolsable. Exige la autorización de la reversa (428, que atiende el interceptor). Con la respuesta
 * perdida no se devuelve otra vez: se repite el mismo envío o se consulta si el dinero ya salió.
 */
@Component({
  selector: 'app-reversa-abono',
  imports: [Aviso, Boton, Campo, EnvioSinRespuesta, Selector],
  template: `
    <form class="formulario" novalidate (submit)="revertir($event)">
      @if (hecho(); as h) {
        <ui-aviso tono="correcto" titulo="Abono revertido" data-revertido>
          El abono {{ datos.abono.folio }} quedó revertido y el dinero se devolvió.
          @for (d of h.reabiertos; track d.documentoPorCobrarId) {
            <span data-reabierto>Documento reabierto con saldo {{ importe(d.saldo) }}. </span>
          }
        </ui-aviso>
        <div class="acciones">
          <button uiBoton type="button" variante="primario" data-listo (click)="ref.cerrar(true)">
            Listo
          </button>
        </div>
      } @else {
        @if (errorPagos(); as e) {
          <ui-aviso tono="peligro" data-error-pagos>
            {{ e.mensaje }}
            <button uiBoton type="button" (click)="cargarPagos()">Reintentar</button>
          </ui-aviso>
        }
        @if (motivos.error(); as e) {
          <ui-aviso tono="peligro" data-error-motivos>{{ e.mensaje }}</ui-aviso>
        } @else if (motivos.sinMotivos()) {
          <ui-aviso tono="advertencia" data-sin-motivos>{{ sinMotivos }}</ui-aviso>
        }
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            @if (reembolsable() !== null) {
              Reembolsable en ese pago: {{ importe(reembolsable() ?? 0) }}.
            }
          </ui-aviso>
        }
        <app-envio-sin-respuesta [controlador]="controlador" />
        @if (pagos(); as p) {
          @if (!p.turnoActual.abierto) {
            <ui-aviso tono="advertencia" data-sin-turno>
              No tienes un turno abierto: el dinero se devuelve de tu caja. Abre tu turno en Caja.
            </ui-aviso>
          } @else if (p.turnoActual.deDiaAnterior) {
            <ui-aviso tono="advertencia" data-turno-anterior>
              Tu turno es de un día anterior. Haz el corte y abre uno nuevo antes de devolver
              dinero.
            </ui-aviso>
          }
          <p class="texto">
            Se revierte el abono completo: se reabren los documentos a los que se aplicó y se
            devuelve el dinero en la misma forma de pago.
          </p>
          <table class="tabla-simple" aria-label="Pagos del abono" data-pagos>
            <thead>
              <tr>
                <th scope="col">Pago</th>
                <th scope="col" class="cifra">Se devuelve</th>
                <th scope="col">Folio de aprobación</th>
              </tr>
            </thead>
            <tbody>
              @for (x of p.pagos; track x.pagoId) {
                <tr data-pago>
                  <td>{{ x.descripcion }}</td>
                  <td class="cifra">{{ importe(x.reembolsable) }}</td>
                  <td>
                    @if (x.referencia) {
                      <ui-campo
                        [etiqueta]="'Folio de aprobación de la devolución (' + x.descripcion + ')'"
                        [valor]="referencias()[x.pagoId] ?? ''"
                        [error]="erroresDeReferencia()[x.pagoId] ?? null"
                        [deshabilitado]="bloqueado()"
                        (valorChange)="ponerReferencia(x.pagoId, $event)"
                      />
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        } @else if (!errorPagos()) {
          <p class="texto" role="status">Cargando los pagos del abono…</p>
        }
        <ui-selector
          etiqueta="Motivo de la reversa"
          marcador="Elige un motivo"
          [opciones]="motivos.opciones()"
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
            variante="fantasma"
            data-cancelar
            (click)="ref.intentarCerrar(false)"
          >
            Cancelar
          </button>
          <button
            uiBoton
            type="submit"
            variante="destructivo"
            data-revertir
            [disabled]="bloqueado() || !pagos() || motivos.sinMotivos()"
          >
            Revertir abono
          </button>
        </div>
      }
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ReversaAbono {
  private readonly api = inject(FinanzasServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as { abono: Abono };
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  protected readonly motivos = new MotivosDeFinanzas(this.api, TIPO_DE_MOTIVO_REVERSA);
  protected readonly sinMotivos = MENSAJE_SIN_MOTIVOS;

  /** El dinero que sale de caja se envía como un cobro: congelado, con diario y consulta por el pago negativo. */
  protected readonly controlador = new ControladorDeCobro(
    adaptadorDePos(
      inject(PosServicio),
      async (_cuerpoDelCobro, k) => {
        // El controlador solo necesita saber el documento y los pagos para su diario; lo que viaja es la reversa congelada.
        const vigencia = this.vigencia;
        const r = await this.api.revertirAbono(this.cuerpo as ReversaDeAbonoPeticion, k);
        // Descartada mientras volaba: los documentos reabiertos no se le enseñan a quien venga después.
        if (r.ok && vigencia === this.vigencia) this.respuesta = r.valor;
        return r;
      },
      REVERSA_SALE_A_REEMBOLSOS,
    ),
    inject(VentasServicio),
    () => this.sesion.usuario(),
  );
  private operacionId = uuidV7();
  /** El cuerpo de la reversa, fijado al primer envío: un reintento repite exactamente este. */
  private cuerpo: ReversaDeAbonoPeticion | null = null;
  private respuesta: ReversaDeAbonoRegistrada | null = null;
  /** Cambia al salir la sesión y al destruirse (IT-185). */
  private vigencia = 0;
  /** Un identificador por pago devuelto, generado una vez. */
  private readonly pagoIds = new Map<string, string>();

  protected readonly pagos = signal<PagosReembolsables | null>(null);
  protected readonly errorPagos = signal<ErrorDeApi | null>(null);
  protected readonly motivoId = signal<string | null>(null);
  protected readonly observaciones = signal('');
  protected readonly referencias = signal<Record<string, string>>({});
  protected readonly erroresDeReferencia = signal<Record<string, string>>({});
  protected readonly errorMotivo = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly reembolsable = signal<number | null>(null);
  protected readonly hecho = signal<{
    reabiertos: readonly { documentoPorCobrarId: string; saldo: number }[];
  } | null>(null);
  protected readonly bloqueado = computed(() => this.controlador.fase() !== 'captura');
  protected importe = importeFin;

  private readonly hayCaptura = () =>
    this.controlador.sinRespuesta || (this.hecho() === null && this.motivoId() !== null);

  constructor() {
    void this.cargarPagos();
    // El dinero ya salió, por la respuesta o por la consulta de «¿ya se registró?»: se termina una sola vez.
    effect(() => {
      if (this.controlador.fase() === 'registrado') untracked(() => void this.terminar());
    });
    capturaDeLaSesion(this.hayCaptura, () => {
      this.motivoId.set(null);
      this.observaciones.set('');
      this.referencias.set({});
      this.error.set(null);
      this.reembolsable.set(null);
      this.hecho.set(null);
      this.cortar();
      // Identificadores nuevos: con los de antes, la reversa de la persona siguiente reescribiría la anotación de la anterior.
      this.operacionId = uuidV7();
      this.pagoIds.clear();
    });
    guardarCierreDelPanel(this.ref, this.hayCaptura);
    inject(DestroyRef).onDestroy(() => this.cortar());
  }

  private cortar(): void {
    this.vigencia++;
    this.respuesta = null;
    this.controlador.descartar();
  }

  protected async cargarPagos(): Promise<void> {
    const r = await this.api.pagosReembolsablesDeAbono(this.datos.abono.id);
    if (r.ok) {
      this.pagos.set(r.valor);
      this.errorPagos.set(null);
    } else this.errorPagos.set(r.error);
  }

  protected ponerReferencia(pagoId: string, v: string): void {
    this.referencias.update((m) => ({ ...m, [pagoId]: v }));
  }

  protected async revertir(evento: Event): Promise<void> {
    evento.preventDefault();
    const p = this.pagos();
    if (!p || this.bloqueado()) return;
    this.error.set(null);
    this.reembolsable.set(null);
    this.errorMotivo.set(this.motivoId() ? null : 'Elige el motivo.');
    const errores: Record<string, string> = {};
    const reembolsos: ReembolsoDeAbono[] = [];
    for (const x of p.pagos as readonly PagoReembolsable[]) {
      // Lo que se devuelve de cada pago es lo que el servidor dice que es reembolsable: la pantalla no lo calcula.
      if (!esMayor(x.reembolsable, 0)) continue;
      const referencia = (this.referencias()[x.pagoId] ?? '').trim();
      if (x.referencia && !referencia)
        errores[x.pagoId] = 'Escribe el folio de aprobación de la terminal.';
      let pagoId = this.pagoIds.get(x.pagoId);
      if (!pagoId) this.pagoIds.set(x.pagoId, (pagoId = uuidV7()));
      reembolsos.push({
        pagoId,
        compensaAPagoId: x.pagoId,
        formaPagoId: x.formaPagoId,
        importe: x.reembolsable,
        ...(x.referencia && referencia ? { referencia } : {}),
      });
    }
    this.erroresDeReferencia.set(errores);
    const motivoId = this.motivoId();
    if (!motivoId || Object.keys(errores).length > 0) return;
    if (reembolsos.length === 0) {
      this.error.set({
        clase: 'regla',
        mensaje: 'Ese abono ya no tiene dinero que devolver.',
        recargar: false,
      });
      return;
    }
    const observaciones = this.observaciones().trim();
    const cuerpo: ReversaDeAbonoPeticion = {
      tipo: 'abono',
      abonoId: this.datos.abono.id,
      operacionId: this.operacionId,
      motivoId,
      ...(observaciones ? { observaciones } : {}),
      reembolsos,
      ...(this.datos.abono.version !== undefined ? { version: this.datos.abono.version } : {}),
    };
    this.controlador.nuevaVenta();
    this.cuerpo = cuerpo;
    // El «documento» del controlador es la operación; sus pagos, los reembolsos: así el diario y la consulta usan `GET /pos/pagos`.
    await this.controlador.cobrarDocumento({
      documentoTipo: 'ven.documento',
      documentoId: this.operacionId,
      pagos: reembolsos.map((r) => ({
        pagoId: r.pagoId,
        formaPagoId: r.formaPagoId,
        importe: r.importe,
      })),
    });
    await this.alResponder();
  }

  private async alResponder(): Promise<void> {
    if (this.controlador.fase() === 'registrado') return;
    const e = this.controlador.error();
    if (!e) return;
    if (e.codigo === 'fin.abono.ya_revertido' || e.codigo === 'pos.pago.ya_registrado') {
      this.controlador.cancelarEnvio();
      await this.terminar();
      return;
    }
    this.error.set(e);
    const r = e.cuerpo?.['reembolsable'];
    if (typeof r === 'number') this.reembolsable.set(r);
  }

  private async terminar(): Promise<void> {
    if (this.hecho()) return;
    this.controlador.nuevaVenta();
    this.notificaciones.mostrar('Abono revertido');
    this.hecho.set({ reabiertos: this.respuesta?.resultado.documentosReabiertos ?? [] });
  }
}

/** Los motivos activos de un tipo del catálogo `motivos` (duda N5): sin ninguno, la pantalla lo dice y no deja guardar. */
class MotivosDeFinanzas {
  readonly lista = signal<readonly { id: string; clave: string; descripcion: string }[]>([]);
  readonly error = signal<ErrorDeApi | null>(null);
  readonly cargado = signal(false);
  readonly opciones = computed(() =>
    this.lista().map((m) => ({ valor: m.id, etiqueta: m.descripcion || m.clave })),
  );
  readonly sinMotivos = computed(
    () => this.cargado() && this.error() === null && this.opciones().length === 0,
  );

  constructor(
    private readonly api: FinanzasServicio,
    private readonly tipo: string,
  ) {
    void this.leer();
  }

  private async leer(): Promise<void> {
    const r = await this.api.listarMotivos(this.tipo);
    this.cargado.set(true);
    if (r.ok) this.lista.set(r.valor);
    else this.error.set(r.error);
  }
}
