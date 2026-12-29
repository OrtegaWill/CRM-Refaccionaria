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
import { AVISO_SIN_PESTANA, pestanaDisponible } from '@nucleo/comun/operacion-con-diario';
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
import { PosServicio, cobroDeOtraPestanaDe, cobroSinResolverDe } from '@nucleo/pos';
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
import {
  ControladorDeCobro,
  MENSAJE_COBRO_ANTERIOR_SIN_RESOLVER,
  MENSAJE_COBRO_EN_OTRA_PESTANA,
} from '../ventas/cobro';
import { EnvioSinRespuesta } from '../ventas/envio-sin-respuesta';
import { adaptadorDePos } from './adaptador-de-pos';
import { importeFin, MENSAJE_SIN_MOTIVOS, TIPO_DE_MOTIVO_REVERSA } from './comun-fin';

/** H8 (DEC-214, C4): `revertirAbono` sale a `POST /pos/reembolsos`; la sonda va a esa misma ruta, no a `/pos/cobros`. */
const REVERSA_SALE_A_REEMBOLSOS = { tipo: 'reembolso' } as const;

/** Prefijo de la entrada del diario de una reversa de abono (IT-285): distinto del cobro del propio abono, que usa su `id`. */
const PREFIJO_DE_REVERSA = 'rev:';

/**
 * La entrada del diario de cobros de la reversa de un abono, **una por abono y persona** (IT-285). Así, al reabrir la reversa
 * de ese abono se encuentra el envío anterior sin resolver y no sale otro hasta saber qué pasó con él. La persona va como
 * resumen corto (FNV-1a de 32 bits) para no pasar del tamaño que admite el diario (64): la reversa de otra persona no pisa
 * la anotación de quien envió primero (IT-192).
 */
export function entradaDeReversa(abonoId: string, usuarioId: string): string {
  let h = 0x811c9dc5;
  for (let i = 0; i < usuarioId.length; i++) {
    h ^= usuarioId.charCodeAt(i);
    h = Math.imul(h, 0x01000193) >>> 0;
  }
  return `${PREFIJO_DE_REVERSA}${abonoId}:${h.toString(16).padStart(8, '0')}`;
}

/** ¿La entrada del diario es la reversa de un abono? Las de antes de IT-285 se reconocen por su ruta (`/pos/reembolsos`). */
export const esEntradaDeReversa = (e: { documentoId: string; ruta?: string }): boolean =>
  e.documentoId.startsWith(PREFIJO_DE_REVERSA) || e.ruta === 'reembolso';

export const AVISO_REVERSA_CONSULTANDO =
  'Había una reversa de este abono sin confirmar. Consultando si quedó registrada…';
export const AVISO_REVERSA_SIN_RESOLVER =
  'Hay una reversa anterior de este abono de la que no se sabe si quedó registrada. No la repitas: consulta primero si ya se registró.';
export const AVISO_REVERSA_EN_OTRA_PESTANA =
  'La reversa de este abono está en curso en otra pestaña. Termínala allí antes de revertir aquí.';
export const AVISO_REVERSA_NO_QUEDO =
  'La reversa anterior no quedó registrada: no se devolvió dinero. Puedes revertir el abono.';

/**
 * El aviso de la reversa de un abono liquidado con descuento (SPEC-FIN-001 §15.7, IT-1246 punto 8): la reversa también
 * revierte el descuento y por caja solo se devuelve lo cobrado en dinero.
 */
export const avisoDeReversaConDescuento = (
  d: { readonly importe: number },
  moneda?: string,
): string =>
  `Este abono se liquidó con un descuento de ${importeFin(d.importe, moneda)}. Al revertirlo también se revierte el descuento: cada documento vuelve al saldo que tenía antes del abono y solo se devuelve lo cobrado en dinero.`;

/** Los avisos del controlador que hablan de un «cobro», dichos de la reversa (IT-290, C1). */
const DICHO_DE_LA_REVERSA: ReadonlyMap<string, string> = new Map([
  [MENSAJE_COBRO_EN_OTRA_PESTANA, AVISO_REVERSA_EN_OTRA_PESTANA],
  [MENSAJE_COBRO_ANTERIOR_SIN_RESOLVER, AVISO_REVERSA_SIN_RESOLVER],
]);
const comoReversa = (e: ErrorDeApi): ErrorDeApi => ({
  ...e,
  mensaje: DICHO_DE_LA_REVERSA.get(e.mensaje) ?? e.mensaje,
});

/**
 * Reversa de un abono registrado por error (IT-038; SPEC-FIN-001 §5.1, BR-FIN-003; SPEC-VEN-003 §5.1, `tipo: "abono"`). **Es
 * total**: se revierte el abono entero; uno por una cantidad equivocada se revierte y se vuelve a capturar. Devuelve el dinero
 * por caja, en la misma forma de pago en que entró y en el turno de quien atiende; cada pago se devuelve hasta lo que el
 * servidor dice que es reembolsable. Exige la autorización de la reversa (428, que atiende el interceptor). Con la respuesta
 * perdida no se devuelve otra vez: se repite el mismo envío o se consulta si el dinero ya salió.
 *
 * Al abrirla (IT-285): si quedó una reversa de ese abono sin resolver (recarga, salir y volver), se avisa, se consulta y, ante un
 * 404, se sondea `/pos/reembolsos` con su clave (DEC-214). Mientras no se sepa, «Revertir abono» queda bloqueado.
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
        @if (aviso(); as t) {
          <ui-aviso tono="advertencia" data-aviso-anterior role="status">{{ t }}</ui-aviso>
        }
        <app-envio-sin-respuesta
          [reversa]="true"
          [controlador]="controlador"
          (resuelta)="alResolverAnterior($event)"
        />
        @if (descuento(); as d) {
          <ui-aviso tono="advertencia" data-aviso-descuento>
            {{ avisoDeDescuento(d, datos.abono.moneda) }}
          </ui-aviso>
        }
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
  /** Lo que se dice de una reversa anterior de este abono (IT-285). */
  protected readonly aviso = signal<string | null>(null);
  private readonly revisando = signal(false);
  private readonly enOtraPestana = signal(false);
  /** Bloqueado con un envío en curso y con una reversa anterior de este abono sin resolver (IT-285). */
  protected readonly bloqueado = computed(
    () =>
      this.controlador.fase() !== 'captura' ||
      this.revisando() ||
      this.enOtraPestana() ||
      this.controlador.sinConfirmar().length > 0,
  );
  protected importe = importeFin;
  /** El descuento por liquidación del abono (SPEC-FIN-001 §15.7), solo si lo hubo: la reversa también lo revierte. */
  protected readonly descuento = computed(() => {
    const d = this.datos.abono.descuento;
    return d && esMayor(d.importe, 0) ? d : null;
  });
  protected readonly avisoDeDescuento = avisoDeReversaConDescuento;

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
      this.aviso.set(null);
      this.revisando.set(false);
      this.enOtraPestana.set(false);
      this.cortar();
      // Identificadores nuevos: con los de antes, la reversa de la persona siguiente reescribiría la anotación de la anterior.
      this.operacionId = uuidV7();
      this.pagoIds.clear();
      // La persona que entra puede tener su propia reversa de este abono sin resolver.
      void this.revisarAnterior();
    });
    guardarCierreDelPanel(this.ref, this.hayCaptura);
    inject(DestroyRef).onDestroy(() => this.cortar());
    void this.revisarAnterior();
  }

  /** La entrada del diario de esta reversa para quien atiende; sin persona no se anota nada (el controlador no deja salir). */
  private entrada(): string {
    return entradaDeReversa(this.datos.abono.id, this.sesion.usuario() ?? '');
  }

  /**
   * Al abrir (o al entrar otra persona): una reversa anterior de este abono que quedó sin respuesta se consulta y, con 404, se
   * sondea con su clave (DEC-214, R4). «Sí»: ya se revirtió y no se repite. «No»: se puede revertir. Lo demás queda apartado y
   * bloquea hasta consultarlo. La que tiene en curso otra pestaña viva no se toca.
   */
  private async revisarAnterior(): Promise<void> {
    const vigencia = this.vigencia;
    const usuario = this.sesion.usuario();
    if (!usuario) return;
    const disponible = await pestanaDisponible();
    if (vigencia !== this.vigencia) return;
    if (!disponible) {
      this.aviso.set(AVISO_SIN_PESTANA);
      return;
    }
    const id = entradaDeReversa(this.datos.abono.id, usuario);
    if (cobroDeOtraPestanaDe(usuario, id)) {
      this.enOtraPestana.set(true);
      this.aviso.set(AVISO_REVERSA_EN_OTRA_PESTANA);
      return;
    }
    const previa = cobroSinResolverDe(usuario, id);
    if (!previa) return;
    this.revisando.set(true);
    this.aviso.set(AVISO_REVERSA_CONSULTANDO);
    await this.controlador.recuperar(previa);
    if (vigencia !== this.vigencia) return;
    this.revisando.set(false);
    const f = this.controlador.fase();
    if (f === 'registrado') {
      this.aviso.set(null);
    } else if (f === 'no-registrado') {
      this.controlador.cancelarEnvio();
      this.aviso.set(AVISO_REVERSA_NO_QUEDO);
    } else {
      this.aviso.set(
        this.controlador.sinConfirmar().length > 0 ? AVISO_REVERSA_SIN_RESOLVER : null,
      );
    }
  }

  protected alResolverAnterior(x: { existe: 'si' | 'no' }): void {
    if (x.existe === 'si') {
      this.aviso.set(null);
      void this.terminar();
    } else this.aviso.set(AVISO_REVERSA_NO_QUEDO);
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
    // SPEC-FIN-001 §5.1 (IT-285): la reversa lleva la versión del abono que se consultó; sin ella no se envía.
    const version = this.datos.abono.version;
    if (version === undefined) {
      this.error.set({
        clase: 'regla',
        mensaje:
          'No se pudo leer la versión del abono. Cierra y vuelve a abrir la lista de abonos.',
        recargar: false,
      });
      return;
    }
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
      version,
    };
    this.controlador.nuevaVenta();
    this.cuerpo = cuerpo;
    // El «documento» del controlador es la entrada de esta reversa (abono y persona, IT-285); sus pagos, los reembolsos: así el
    // diario y la consulta usan `GET /pos/pagos`, y al reabrir se encuentra lo que quedó sin resolver de este abono.
    this.aviso.set(null);
    await this.controlador.cobrarDocumento({
      documentoTipo: 'ven.documento',
      documentoId: this.entrada(),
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
    this.error.set(comoReversa(e));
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
