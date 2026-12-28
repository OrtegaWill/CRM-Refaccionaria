import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { esMayor } from '@nucleo/comun/decimal';
import type { EnvioResuelto } from '@nucleo/comun/envio-congelado';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { MENSAJE_COMA, formatearImporte, leerImporte } from '@nucleo/comun/importe';
import { MONEDA } from '@nucleo/formato/formato';
import { AVISO_SIN_PESTANA_AL_COMPROBAR } from '@nucleo/comun/operacion-con-diario';
import { PosServicio } from '@nucleo/pos';
import type { FormaDePago } from '@nucleo/pos';
import { AnticiposServicio, DevolucionesServicio, MENSAJES_ANTICIPO } from '@nucleo/ventas';
import type {
  AnticipoConMovimientos,
  AnticipoDevuelto,
  ErrorDeApi,
  PagosReembolsables,
  ReembolsoDeAnticipo,
  ResultadoApi,
} from '@nucleo/ventas';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { Segmentado, Selector } from '@ui/pesados';
import { MENSAJE_SIN_MOTIVOS } from '../compras/comun-com';
import { capturaDeLaSesion, guardarCierreDelPanel } from '../inventarios/captura-sesion';
import { mostrarFecha } from '../ter-cat/comun';
import { abrirComprobante } from './comprobante';
import {
  DatosDeOperacion,
  MotivosDeVenta,
  OperacionDeDinero,
  sondaDeOperacion,
} from './operacion-de-dinero';
import { PERMISOS_VEN } from './permisos';
import { aPeticion, repartirReembolso } from './reembolsos';

export interface DatosDelAnticipo {
  readonly anticipoId: string;
}

type Modo = 'dinero' | 'saldoFavor';
type Respuesta = ResultadoApi<AnticipoDevuelto> | ResultadoApi<ReembolsoDeAnticipo>;

const TIPO_DE_MOTIVO = 'devolucionAnticipo';
/** «Ya estaba registrada»: un envío anterior sí llegó. */
const YA_REGISTRADA = new Set(['ven.devolucion.ya_registrada', 'pos.pago.ya_registrado']);
const SE_RELEE = new Set([
  'core.version_obsoleta',
  'ven.anticipo.saldo_insuficiente',
  'pos.reembolso.excede_pagado',
  'pos.reembolso.orden_no_valido',
]);

/**
 * Un anticipo, sus movimientos y su devolución (IT-101; SPEC-VEN-003 §5.1, «Devolver»): en dinero por `POST /pos/reembolsos`
 * o a saldo a favor por `POST /ven/anticipos/{id}/devolver`. La autorización la pide el servidor (428, la atiende el
 * interceptor). Con la respuesta perdida no sale nada más: se repite ese mismo envío o se consulta; el dinero no se devuelve
 * dos veces, ni después de recargar.
 */
@Component({
  selector: 'app-anticipo-detalle',
  imports: [Aviso, Boton, Campo, Segmentado, Selector],
  template: `
    <div class="formulario">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-anticipo>{{ e.mensaje }}</ui-aviso>
      }
      @if (devuelto(); as t) {
        <ui-aviso tono="correcto" titulo="Devolución registrada" data-devuelto>
          {{ t }}
          @if (reembolsoNuevo()) {
            <button uiBoton type="button" data-imprimir-reembolso (click)="imprimirReembolso()">
              Imprimir comprobante de reembolso
            </button>
          }
        </ui-aviso>
      }
      @if (op.sinPestana()) {
        <ui-aviso tono="peligro" data-sin-pestana>{{ avisoSinPestana }}</ui-aviso>
      }
      @for (r of op.recuperadas(); track r.operacionId) {
        <ui-aviso tono="advertencia" data-recuperada>
          @switch (r.existe) {
            @case ('si') {
              Una devolución anterior sin confirmar sí quedó registrada. No la repitas.
              @if (puedeCaja() && r.pagoIds.length > 0) {
                <button
                  uiBoton
                  type="button"
                  data-imprimir-recuperado
                  (click)="imprimirRecuperado(r.operacionId, r.pagoIds)"
                >
                  Imprimir comprobante de reembolso
                </button>
              }
            }
            @case ('no') {
              Una devolución anterior sin confirmar no quedó registrada.
            }
            @default {
              No se pudo saber si una devolución anterior quedó registrada. No devuelvas de nuevo.
              <button uiBoton type="button" data-consultar-anterior (click)="consultarAnteriores()">
                Consultar
              </button>
            }
          }
        </ui-aviso>
      }
      @if (op.fase() === 'por-confirmar' || op.fase() === 'no-registrada') {
        <ui-aviso
          tono="advertencia"
          [titulo]="
            op.fase() === 'no-registrada'
              ? 'La devolución no quedó registrada'
              : 'No sabemos si la devolución quedó registrada'
          "
          data-por-confirmar
        >
          @if (op.hayEnvio) {
            No la captures de nuevo: repite con los mismos datos o consulta.
            <button
              uiBoton
              type="button"
              variante="primario"
              data-reintentar
              (click)="reintentar()"
            >
              Reintentar con los mismos datos
            </button>
            <button uiBoton type="button" data-consultar (click)="consultar()">
              Consultar si ya se registró
            </button>
          } @else {
            El servidor confirmó que no la recibió: puedes capturarla de nuevo.
          }
          @if (op.fase() === 'no-registrada') {
            <button uiBoton type="button" data-cancelar-envio (click)="op.cancelarEnvio()">
              Cancelar el envío
            </button>
          }
        </ui-aviso>
      }
      @if (op.fase() === 'otra-pestana') {
        <ui-aviso tono="advertencia" data-otra-pestana>
          Otra pestaña tiene una devolución de este anticipo en curso.
          <button uiBoton type="button" (click)="consultar()">Comprobar de nuevo</button>
        </ui-aviso>
      }
      @if (anticipo(); as a) {
        <dl class="resumen">
          <dt>Cliente</dt>
          <dd>{{ a.cliente.nombre }}</dd>
          <dt>Importe</dt>
          <dd data-importe>{{ importe(a.importe) }}</dd>
          <dt>Aplicado</dt>
          <dd data-aplicado>{{ importe(a.aplicado) }}</dd>
          <dt>Devuelto</dt>
          <dd data-ya-devuelto>{{ importe(a.devuelto) }}</dd>
          <dt>Saldo</dt>
          <dd data-saldo>{{ importe(a.saldo) }}</dd>
        </dl>
        @if (a.aplicaciones.length > 0) {
          <ul class="resultados" data-movimientos>
            @for (m of a.aplicaciones; track m.aplicacionId) {
              <li>
                {{ fecha(m.creadoEn) }} ·
                {{
                  m.tipo === 'devolucion'
                    ? 'Devolución'
                    : m.compensaAId
                      ? 'Aplicación revertida'
                      : 'Aplicación'
                }}
                · {{ importe(m.importe) }}
              </li>
            }
          </ul>
        }
        @if (esMayor(a.saldo, 0)) {
          <ui-segmentado
            etiqueta="Cómo se devuelve"
            [opciones]="modos()"
            [valor]="modo()"
            (valorChange)="cambiarModo($event)"
          />
          <ui-campo
            etiqueta="Importe a devolver"
            [valor]="texto()"
            [error]="errorImporte()"
            [deshabilitado]="op.fase() !== 'libre'"
            (valorChange)="texto.set($event)"
          />
          @if (motivos.sinMotivos()) {
            <ui-aviso tono="advertencia" data-sin-motivos>{{ sinMotivos }}</ui-aviso>
          }
          <ui-selector
            etiqueta="Motivo de la devolución"
            marcador="Elige un motivo"
            [opciones]="opcionesDeMotivo()"
            [deshabilitado]="op.fase() !== 'libre'"
            [(valor)]="motivoId"
          />
          <ui-campo
            etiqueta="Observaciones"
            [(valor)]="observaciones"
            [deshabilitado]="op.fase() !== 'libre'"
          />
          @for (r of plan()?.renglones ?? []; track r.compensaAPagoId) {
            <p class="texto" data-reembolso>{{ r.descripcion }}: {{ importe(r.importe) }}</p>
            @if (pideReferencia(r.formaPagoId)) {
              <ui-campo
                [etiqueta]="'Referencia del reembolso (' + r.descripcion + ')'"
                [valor]="referencias()[r.pagoId] ?? ''"
                [error]="errorDeReferencia(r.pagoId)"
                [deshabilitado]="op.fase() !== 'libre'"
                (valorChange)="ponerReferencia(r.pagoId, $event)"
              />
            }
          }
          @if (bloqueoDeCaja(); as b) {
            <p class="error-campo" role="alert" data-bloqueo-caja>{{ b }}</p>
          }
        }
        <div class="acciones">
          @if (puedeCaja()) {
            <button uiBoton type="button" data-reimprimir (click)="reimprimir()">
              Reimprimir comprobante
            </button>
            @if (huboReembolso() && !reembolsoNuevo()) {
              <button uiBoton type="button" data-reimprimir-reembolso (click)="imprimirReembolso()">
                Reimprimir comprobante de reembolso
              </button>
            }
          }
          <button uiBoton type="button" variante="fantasma" (click)="ref.intentarCerrar()">
            Cerrar
          </button>
          @if (esMayor(a.saldo, 0)) {
            <button
              uiBoton
              type="button"
              variante="primario"
              data-devolver
              [disabled]="!puedeDevolver()"
              (click)="devolver()"
            >
              Devolver
            </button>
          }
        </div>
      } @else if (!error()) {
        <p class="texto" role="status">Leyendo el anticipo…</p>
      }
    </div>
  `,
  styleUrls: [
    '../ter-cat/estilos.css',
    './estilos.css',
    '../../../../bibliotecas/ui/panel/panel-detalle.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AnticipoDetalle {
  private readonly datos = inject(DATOS_SUPERPOSICION) as DatosDelAnticipo;
  protected readonly ref = inject<RefSuperposicion<void>>(RefSuperposicion);
  private readonly api = inject(AnticiposServicio);
  private readonly dev = inject(DevolucionesServicio);
  private readonly pos = inject(PosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);

  protected readonly op = new OperacionDeDinero<Respuesta>(
    () => this.sesion.usuario(),
    (d) => this.consultaDeRegistro(d),
    sondaDeOperacion(inject(DevolucionesServicio)),
  );
  protected readonly avisoSinPestana = AVISO_SIN_PESTANA_AL_COMPROBAR;
  protected readonly motivos = new MotivosDeVenta((t) => this.dev.listarMotivos(t), TIPO_DE_MOTIVO);
  protected readonly sinMotivos = MENSAJE_SIN_MOTIVOS;
  protected readonly esMayor = esMayor;

  protected readonly anticipo = signal<AnticipoConMovimientos | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly devuelto = signal<string | null>(null);
  protected readonly puedeCaja = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_VEN.cobrar),
  );
  protected readonly modos = computed(() => [
    ...(this.puedeCaja() ? [{ valor: 'dinero' as Modo, etiqueta: 'En dinero' }] : []),
    { valor: 'saldoFavor' as Modo, etiqueta: 'A saldo a favor' },
  ]);
  protected readonly modo = signal<Modo>(this.puedeCaja() ? 'dinero' : 'saldoFavor');
  protected readonly texto = signal('');
  protected readonly motivoId = signal<string | null>(null);
  protected readonly observaciones = signal('');
  protected readonly referencias = signal<Readonly<Record<string, string>>>({});
  /**
   * Motivo y observaciones con los que salió la última devolución registrada: tras registrarla se quedan en pantalla, pero
   * ya no son una captura a medias (IT-1056).
   */
  private registradaCon: { motivoId: string | null; observaciones: string } = {
    motivoId: null,
    observaciones: '',
  };
  private readonly caja = signal<PagosReembolsables | null>(null);
  private readonly formas = signal<readonly FormaDePago[]>([]);

  /** El reembolso recién registrado aquí: su primera impresión no es copia. */
  protected readonly reembolsoNuevo = signal(false);
  private reembolsoImpreso = false;
  private pagosDelReembolsoNuevo: readonly string[] = [];
  protected readonly huboReembolso = computed(
    () => this.anticipo()?.aplicaciones.some((m) => esMayor(m.reembolsado, 0)) === true,
  );

  protected reimprimir(): void {
    abrirComprobante(this.superposicion, this.datos.anticipoId, true, 'anticipo');
  }

  protected imprimirReembolso(): void {
    const copia = !this.reembolsoNuevo() || this.reembolsoImpreso;
    this.reembolsoImpreso = true;
    // De un reembolso anterior no se conocen sus pagos: va entero como copia.
    const pagoIds = this.reembolsoNuevo() ? this.pagosDelReembolsoNuevo : undefined;
    abrirComprobante(this.superposicion, this.datos.anticipoId, copia, 'reembolso', pagoIds);
  }

  private readonly recuperadosImpresos = new Set<string>();

  /** Lo recuperado tras recargar nunca se pudo imprimir: la primera impresión no es copia. */
  protected imprimirRecuperado(operacion: string, pagoIds: readonly string[]): void {
    const copia = this.recuperadosImpresos.has(operacion);
    this.recuperadosImpresos.add(operacion);
    abrirComprobante(this.superposicion, this.datos.anticipoId, copia, 'reembolso', pagoIds);
  }

  /** Se genera una vez y sobrevive a los rechazos definitivos: nada se registró con él. */
  private devolucionId = uuidV7();
  private readonly idsDePago = new Map<string, string>();

  protected readonly opcionesDeMotivo = computed(() =>
    this.motivos.lista().map((m) => ({ valor: m.id, etiqueta: m.descripcion || m.clave })),
  );

  private readonly importeValido = computed<number | null>(() => {
    const a = this.anticipo();
    const n = leerImporte(this.texto());
    return a && n !== null && esMayor(n, 0) && !esMayor(n, a.saldo) ? n : null;
  });
  protected readonly errorImporte = computed<string | null>(() => {
    const t = this.texto().trim();
    if (t === '' || this.importeValido() !== null) return null;
    if (t.includes(',')) return MENSAJE_COMA;
    const n = leerImporte(t);
    return n === null || !esMayor(n, 0)
      ? 'Escribe un importe mayor que cero, con punto decimal.'
      : (MENSAJES_ANTICIPO['ven.anticipo.saldo_insuficiente'] ?? null);
  });

  /** Lo que se devuelve en dinero, repartido entre los pagos del anticipo en el orden en que se cobraron. */
  protected readonly plan = computed(() => {
    const n = this.importeValido();
    const c = this.caja();
    if (this.modo() !== 'dinero' || n === null || !c) return null;
    const r = repartirReembolso(c.pagos, n, () => '');
    return {
      ...r,
      renglones: r.renglones.map((x) => ({ ...x, pagoId: this.idDePago(x.compensaAPagoId) })),
    };
  });

  protected readonly bloqueoDeCaja = computed<string | null>(() => {
    if (this.modo() !== 'dinero') return null;
    const t = this.caja()?.turnoActual;
    if (t && !t.abierto) return MENSAJES_ANTICIPO['BR-POS-001'] ?? null;
    if (t?.deDiaAnterior) return MENSAJES_ANTICIPO['pos.turno.de_dia_anterior'] ?? null;
    const p = this.plan();
    return p && esMayor(p.faltante, 0)
      ? 'No se puede devolver en dinero más de lo que se pagó en caja por este anticipo.'
      : null;
  });

  private readonly faltanReferencias = computed(() =>
    (this.plan()?.renglones ?? []).some(
      (r) => this.pideReferencia(r.formaPagoId) && !(this.referencias()[r.pagoId] ?? '').trim(),
    ),
  );

  protected readonly puedeDevolver = computed(
    () =>
      this.op.fase() === 'libre' &&
      !this.op.recuperadas().some((r) => r.existe === 'desconocido') &&
      this.importeValido() !== null &&
      this.motivoId() !== null &&
      (this.modo() === 'saldoFavor' ||
        (this.plan() !== null && this.bloqueoDeCaja() === null && !this.faltanReferencias())),
  );

  constructor() {
    // Una devolución a medias no se pierde sin preguntar (IT-1056, como la cancelación y el retiro).
    guardarCierreDelPanel(
      this.ref,
      () =>
        this.op.fase() !== 'libre' ||
        this.texto().trim() !== '' ||
        this.observaciones().trim() !== this.registradaCon.observaciones ||
        this.motivoId() !== this.registradaCon.motivoId ||
        Object.values(this.referencias()).some((r) => r.trim() !== ''),
    );
    // Mientras sale o se consulta no se cierra: la respuesta debe llegar aquí.
    const guardia = this.ref.guardia;
    this.ref.guardia = () =>
      this.op.fase() !== 'enviando' &&
      this.op.fase() !== 'consultando' &&
      (guardia ? guardia() : true);
    capturaDeLaSesion(
      () => this.op.ocupada,
      () => this.op.descartar(),
    );
    inject(DestroyRef).onDestroy(() => this.op.descartar());
    void this.abrir();
  }

  protected importe(n: number): string {
    return formatearImporte(n, this.anticipo()?.moneda ?? MONEDA);
  }
  protected fecha(iso: string): string {
    return mostrarFecha(iso);
  }
  protected cambiarModo(m: Modo | null): void {
    if (m !== null && this.op.fase() === 'libre') this.modo.set(m);
  }
  protected pideReferencia(formaPagoId: string): boolean {
    return (
      this.formas().find((f) => f.id === formaPagoId || f.clave === formaPagoId)
        ?.requiereReferencia === true
    );
  }
  /** Con importe y motivo, la referencia es lo único que falta: se dice en su campo (diseno-interfaz.md §4). */
  protected errorDeReferencia(pagoId: string): string | null {
    return this.op.fase() === 'libre' &&
      this.motivoId() !== null &&
      !(this.referencias()[pagoId] ?? '').trim()
      ? 'Escribe la referencia del reembolso.'
      : null;
  }
  protected ponerReferencia(pagoId: string, v: string): void {
    this.referencias.update((m) => ({ ...m, [pagoId]: v }));
  }
  private idDePago(compensaAPagoId: string): string {
    let id = this.idsDePago.get(compensaAPagoId);
    if (!id) this.idsDePago.set(compensaAPagoId, (id = uuidV7()));
    return id;
  }

  /** Con reembolso, el pago negativo; a saldo a favor, la devolución entre los movimientos del anticipo. */
  private async consultaDeRegistro(d: DatosDeOperacion): Promise<ResultadoApi<unknown>> {
    if (d.pagoIds[0]) return this.dev.consultarPago(d.pagoIds[0]);
    const r = await this.api.obtener(d.documentoId);
    if (!r.ok) return r;
    return r.valor.aplicaciones.some((m) => m.aplicacionId === d.operacionId)
      ? r
      : { ok: false, error: { clase: 'no-existe', mensaje: '', recargar: false } };
  }

  /** Primero lo que quedó sin resolver y después el saldo: así lo que se lee ya incluye lo que sí se registró. */
  private async abrir(): Promise<void> {
    await this.op.recuperar(this.datos.anticipoId);
    await this.leer();
  }

  private async leer(): Promise<void> {
    const r = await this.api.obtener(this.datos.anticipoId);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.anticipo.set(r.valor);
    if (!this.puedeCaja() || !esMayor(r.valor.saldo, 0)) return;
    const [pagos, formas] = await Promise.all([
      this.api.pagosReembolsables(this.datos.anticipoId),
      this.pos.listarFormasDePago(),
    ]);
    if (formas.ok) this.formas.set(formas.valor);
    if (pagos.ok) this.caja.set(pagos.valor);
    else {
      this.caja.set(null);
      this.error.set(pagos.error);
    }
  }

  protected async devolver(): Promise<void> {
    const a = this.anticipo();
    const importe = this.importeValido();
    const motivoId = this.motivoId();
    if (!a || importe === null || !motivoId || !this.puedeDevolver()) return;
    this.error.set(null);
    this.devuelto.set(null);
    this.reembolsoNuevo.set(false);
    const observaciones = this.observaciones().trim();
    const base = { motivoId, ...(observaciones ? { observaciones } : {}), version: a.version };
    const renglones = this.plan()?.renglones ?? [];
    const operacion: DatosDeOperacion = {
      tipo: 'devolucionAnticipo',
      operacionId: this.devolucionId,
      documentoId: a.id,
      pagoIds: renglones.map((r) => r.pagoId),
    };
    if (this.modo() === 'dinero') {
      const cuerpo = {
        tipo: 'anticipo' as const,
        operacionId: this.devolucionId,
        anticipoId: a.id,
        ...base,
        reembolsos: aPeticion(renglones, this.referencias()),
      };
      await this.alResolver(await this.op.enviar(operacion, (k) => this.api.reembolsar(cuerpo, k)));
      return;
    }
    const cuerpo = { devolucionId: this.devolucionId, importe, ...base };
    await this.alResolver(
      await this.op.enviar(operacion, (k) => this.api.devolverASaldoFavor(a.id, cuerpo, k)),
    );
  }

  protected async reintentar(): Promise<void> {
    await this.alResolver(await this.op.reintentar());
  }

  protected async consultar(): Promise<void> {
    if ((await this.op.consultar()) === 'si')
      await this.registrada('La devolución ya estaba registrada.');
  }

  protected async consultarAnteriores(): Promise<void> {
    await this.op.consultarRecuperadas();
    await this.leer();
  }

  private async registrada(texto: string): Promise<void> {
    this.devuelto.set(texto);
    this.registradaCon = {
      motivoId: this.motivoId(),
      observaciones: this.observaciones().trim(),
    };
    this.devolucionId = uuidV7();
    this.idsDePago.clear();
    this.referencias.set({});
    this.texto.set('');
    await this.leer();
  }

  private async alResolver(e: EnvioResuelto<DatosDeOperacion, Respuesta> | null): Promise<void> {
    if (!e || e.destino === 'por-confirmar') return;
    const r = e.resultado;
    if (r.ok) {
      const v = 'resultado' in r.valor ? r.valor.resultado : r.valor;
      this.reembolsoImpreso = false;
      this.pagosDelReembolsoNuevo = e.datos.pagoIds;
      this.reembolsoNuevo.set(this.puedeCaja() && esMayor(v.reembolsado, 0));
      await this.registrada(
        v.reembolsado > 0
          ? `Se devolvieron ${this.importe(v.reembolsado)} en dinero.`
          : `Quedaron ${this.importe(v.saldoFavorGenerado)} como saldo a favor.`,
      );
      return;
    }
    if (YA_REGISTRADA.has(r.error.codigo ?? '')) {
      await this.registrada('La devolución ya estaba registrada.');
      return;
    }
    this.error.set(r.error);
    if (SE_RELEE.has(r.error.codigo ?? '')) await this.leer();
  }
}
