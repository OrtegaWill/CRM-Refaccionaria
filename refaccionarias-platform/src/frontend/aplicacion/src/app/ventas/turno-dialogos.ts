import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { INTERVALO_DEL_LATIDO_MS, crearDiario, esTexto } from '@nucleo/comun/diario-de-envios';
import type { EntradaBase } from '@nucleo/comun/diario-de-envios';
import type { ResultadoApi } from '@nucleo/comun/llamar-api';
import {
  AVISO_SIN_PESTANA_AL_COMPROBAR,
  OperacionConDiario,
} from '@nucleo/comun/operacion-con-diario';
import { MENSAJE_COMA, formatearImporte, leerImporte } from '@nucleo/comun/importe';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { IntentoLogico } from '@nucleo/idempotencia/idempotencia';
import { PosServicio } from '@nucleo/pos';
import type {
  Corte,
  DatosDeCorte,
  ErrorDeApi,
  MovimientoDeCaja,
  RespuestaDeCorte,
  TipoDeMovimiento,
  Turno,
} from '@nucleo/pos';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { Segmentado, Selector } from '@ui/pesados';
import { FormasDePago, MENSAJE_SIN_MOTIVOS_DE_CAJA, MotivosDeCaja } from './catalogos-pos';
import { PERMISOS_VEN } from './permisos';
import { Declaracion, declaradoDe, enterPasaAlSiguiente } from './declaracion';
import { guardarCierreDelPanel } from '../inventarios/captura-sesion';
import { confirmar } from '../administracion/compartido/confirmacion';

// ---------------------------------------------------------------------------------------------------------------------
// Movimiento de caja
// ---------------------------------------------------------------------------------------------------------------------

const TIPOS: readonly { valor: TipoDeMovimiento; etiqueta: string }[] = [
  { valor: 'entrada', etiqueta: 'Entrada' },
  { valor: 'salida', etiqueta: 'Salida' },
  { valor: 'retiro', etiqueta: 'Retiro' },
];

/**
 * Diario de los movimientos de caja sin respuesta (IT-156, H1; L27). Como el de cobros y el de dinero: **solo
 * identificadores** (la clave, el `movimientoId` y el turno), ningún importe, tipo ni motivo. Permite, al abrir otro
 * movimiento o tras recargar, preguntar si el anterior quedó registrado en lugar de registrarlo dos veces.
 */
interface EntradaDeMovimiento extends EntradaBase {
  readonly movimientoId: string;
  readonly turnoId: string;
}
interface DatosDelMovimiento {
  readonly movimientoId: string;
  readonly turnoId: string;
}
const diarioDeMovimientos = crearDiario<EntradaDeMovimiento>({
  claveDeAlmacen: 'pos.diario-de-movimientos',
  idDe: (e) => e.movimientoId,
  validar: (x) => esTexto(x['movimientoId'], 64) && esTexto(x['turnoId'], 64),
});
const aEntrada = (e: EntradaDeMovimiento) => ({
  id: e.movimientoId,
  dueno: e.dueno,
  clave: e.clave,
  latido: e.latido,
  enviadoEn: e.enviadoEn,
  datos: { movimientoId: e.movimientoId, turnoId: e.turnoId },
});
/** ¿Esta persona tiene algún movimiento de caja sin confirmar, de cualquier pestaña? Con alguno no se cierra el turno. */
export const movimientosPendientesDe = (usuarioId: string): boolean =>
  diarioDeMovimientos.pendientesDe(usuarioId).length > 0;
export const AVISO_SIN_DIARIO_DE_MOVIMIENTOS =
  'No se registró el movimiento: este navegador no puede guardar el diario de movimientos y, si se pierde la respuesta, no se sabría si quedó. Libere espacio de almacenamiento y recargue la página.';
const AVISO_SIN_PERMISO_DE_RETIRO =
  'Un retiro o una salida de caja necesita el permiso de autorizar retiros. Pida a un supervisor o gerente que lo registre, o registre una entrada.';
const ANTERIOR_NO_REGISTRADO =
  'Un movimiento anterior sin respuesta no quedó registrado. Si todavía hace falta, captúrelo de nuevo.';
const NO_EXISTE = {
  ok: false,
  error: { clase: 'no-existe', mensaje: '', recargar: false },
} as const;
const SIN_DIARIO: ErrorDeApi = {
  clase: 'regla',
  mensaje: AVISO_SIN_DIARIO_DE_MOVIMIENTOS,
  recargar: false,
};
/** Páginas de 200 que se leen como máximo para encontrar un movimiento (10 000 movimientos en un turno). */
const MAXIMO_DE_PAGINAS = 50;
const SIN_SABER = {
  ok: false,
  error: { clase: 'servidor', mensaje: '', recargar: false },
} as const;

/**
 * Entrada, salida o retiro de efectivo del turno (SPEC-POS-001 §5.1). Lleva su identificador (`movimientoId`) y no se edita
 * ni se borra: un movimiento mal capturado se corrige con el contrario. Los motivos son del negocio: sin ninguno no se guarda.
 * Una salida mayor que el efectivo la rechaza el servidor sin revelar cuánto hay. Con la respuesta perdida (IT-156, H1) el
 * envío queda congelado: solo sale ese mismo cuerpo con la misma clave, o se consulta en la lista del turno si quedó.
 */
@Component({
  selector: 'app-movimiento-dialogo',
  imports: [Aviso, Boton, Campo, Segmentado, Selector],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (motivos.sinMotivos()) {
        <ui-aviso tono="advertencia" data-sin-motivos>
          {{ sinMotivos }}
          <button uiBoton type="button" data-reintentar-motivos (click)="motivos.recargar()">
            Volver a consultar
          </button>
        </ui-aviso>
      } @else if (motivos.error(); as e) {
        <ui-aviso tono="peligro">
          {{ e.mensaje }}
          <button uiBoton type="button" data-reintentar-motivos (click)="motivos.recargar()">
            Reintentar
          </button>
        </ui-aviso>
      }
      @if (sinPermisoDeRetiro()) {
        <ui-aviso tono="advertencia" data-sin-permiso-de-retiro>{{
          avisoSinPermisoDeRetiro
        }}</ui-aviso>
      }
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-movimiento>{{ e.mensaje }}</ui-aviso>
      }
      @if (aviso(); as a) {
        <ui-aviso tono="correcto" data-ya-registrado>{{ a }}</ui-aviso>
      }
      @if (op.sinPestana()) {
        <ui-aviso tono="peligro" data-sin-pestana>{{ avisoSinPestana }}</ui-aviso>
      }
      @switch (op.fase()) {
        @case ('por-confirmar') {
          <ui-aviso tono="advertencia" titulo="No sabemos si se registró" data-por-confirmar>
            No se recibió respuesta. No lo captures de nuevo.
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
          </ui-aviso>
        }
        @case ('no-registrada') {
          <ui-aviso
            tono="advertencia"
            titulo="El movimiento no quedó registrado"
            data-no-registrada
          >
            @if (op.hayEnvio) {
              <button uiBoton type="button" data-repetir (click)="reintentar()">Repetirlo</button>
            }
            <button uiBoton type="button" data-descartar (click)="capturarDeNuevo()">
              Capturar de nuevo
            </button>
          </ui-aviso>
        }
        @case ('otra-pestana') {
          <ui-aviso tono="informacion" data-otra-pestana>
            Otra pestaña está registrando un movimiento de este turno.
            <button uiBoton type="button" (click)="consultar()">Comprobar de nuevo</button>
          </ui-aviso>
        }
      }
      @if (anteriorNoRegistrado()) {
        <ui-aviso tono="advertencia" data-anterior-no-registrado>
          {{ anteriorNoRegistradoTexto }}
          <button
            uiBoton
            type="button"
            data-confirmar-nuevo
            (click)="anteriorNoRegistrado.set(false)"
          >
            Entendido, capturar otro
          </button>
        </ui-aviso>
      }
      @if (dudosa()) {
        <ui-aviso tono="advertencia" data-dudosa>
          No se pudo comprobar un movimiento anterior. No se registra otro hasta saberlo.
          <button uiBoton type="button" data-consultar-anterior (click)="consultarAnteriores()">
            Consultar si ya se registró
          </button>
        </ui-aviso>
      }
      <ui-segmentado
        etiqueta="Tipo de movimiento"
        [opciones]="tipos"
        [valor]="tipo()"
        (valorChange)="cambiarTipo($event)"
      />
      <ui-campo etiqueta="Importe" [(valor)]="importe" [error]="errores()['importe'] ?? null" />
      <ui-selector
        etiqueta="Motivo"
        marcador="Elija un motivo"
        [opciones]="motivos.opciones()"
        [error]="errores()['motivo'] ?? null"
        [(valor)]="motivoId"
      />
      <ui-campo etiqueta="Observaciones (opcional)" [(valor)]="observaciones" />
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.intentarCerrar()">
          Cancelar
        </button>
        <button
          uiBoton
          type="submit"
          variante="primario"
          data-guardar-movimiento
          [disabled]="bloqueado() || motivos.sinMotivos() || sinPermisoDeRetiro()"
        >
          Registrar
        </button>
      </div>
    </form>
  `,
  styleUrl: './estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MovimientoDialogo {
  private readonly datos = inject(DATOS_SUPERPOSICION) as { turnoId: string };
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly api = inject(PosServicio);
  private readonly sesion = inject(SesionServicio);
  protected readonly motivos = inject(MotivosDeCaja);
  protected readonly sinMotivos = MENSAJE_SIN_MOTIVOS_DE_CAJA;
  protected readonly avisoSinPestana = AVISO_SIN_PESTANA_AL_COMPROBAR;
  protected readonly tipos = TIPOS;
  protected readonly tipo = signal<TipoDeMovimiento>('retiro');
  protected readonly avisoSinPermisoDeRetiro = AVISO_SIN_PERMISO_DE_RETIRO;
  /** Retiros y salidas piden pos.movimiento.autorizar_retiro (SPEC-POS-001 N7, DEC-234; provisional). Ocultar es comodidad: el servidor decide. */
  private readonly puedeAutorizarRetiros = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_VEN.autorizarRetiro),
  );
  protected readonly sinPermisoDeRetiro = computed(
    () =>
      this.sesion.permisosListos() && !this.puedeAutorizarRetiros() && this.tipo() !== 'entrada',
  );
  protected readonly importe = signal('');
  protected readonly motivoId = signal<string | null>(null);
  protected readonly observaciones = signal('');
  protected readonly errores = signal<Readonly<Record<string, string>>>({});
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly aviso = signal<string | null>(null);
  protected readonly recuperando = signal(true);
  /** El diario recuperó uno que el servidor no tiene: se dice y se confirma antes de capturar otro. */
  protected readonly anteriorNoRegistrado = signal(false);
  protected readonly anteriorNoRegistradoTexto = ANTERIOR_NO_REGISTRADO;
  private readonly superposicion = inject(SuperposicionServicio);
  /** Lo que devolvió el diario al anotar este envío: sin anotar, el primero no sale. */
  private anotado = false;
  private movimientoId = uuidV7();

  protected readonly op = new OperacionConDiario<
    DatosDelMovimiento,
    ResultadoApi<MovimientoDeCaja>
  >({
    usuarioId: () => this.sesion.usuario(),
    consulta: (d) => this.estaRegistrado(d),
    // H8 (DEC-214): ante un 404 se sondea la ruta de movimientos del turno con la clave de la entrada.
    sonda: (d, clave) => this.api.sondar({ tipo: 'movimiento', turnoId: d.turnoId }, clave),
    idDe: (d) => d.movimientoId,
    grupoDe: (d) => d.turnoId,
    claseDe: () => 'movimiento',
    anotar: (usuarioId, d, clave) => {
      this.anotado = diarioDeMovimientos.anotar({ usuarioId, clave, ...d });
    },
    renovarLatido: (id) => diarioDeMovimientos.renovarLatido(id),
    sinResolver: (u, t) =>
      diarioDeMovimientos.sinResolver(u, Date.now(), (e) => e.turnoId === t).map(aEntrada),
    deOtraPestana: (u, t) =>
      diarioDeMovimientos.deOtraPestana(u, Date.now(), (e) => e.turnoId === t).map(aEntrada),
    tomar: (id, ahora, abandonada) => diarioDeMovimientos.tomar(id, ahora, abandonada),
    resolver: (id) => diarioDeMovimientos.resolver(id),
    intervaloDelLatidoMs: INTERVALO_DEL_LATIDO_MS,
  });
  protected readonly dudosa = computed(() =>
    this.op.recuperadas().some((r) => r.existe === 'desconocido'),
  );
  /** Mientras algo está en el aire (este envío o uno anterior sin saber) no sale otro movimiento. */
  protected readonly bloqueado = computed(
    () =>
      this.recuperando() ||
      this.op.fase() !== 'libre' ||
      this.dudosa() ||
      this.anteriorNoRegistrado(),
  );

  constructor() {
    void this.motivos.asegurar();
    inject(DestroyRef).onDestroy(() => this.op.descartar());
    guardarCierreDelPanel(
      this.ref,
      () =>
        this.op.fase() !== 'libre' ||
        this.importe().trim() !== '' ||
        this.observaciones().trim() !== '',
    );
    // Mientras sale o se consulta no se cierra: la respuesta debe llegar aquí (como en el corte).
    const guardia = this.ref.guardia;
    this.ref.guardia = () =>
      this.op.fase() !== 'enviando' &&
      this.op.fase() !== 'consultando' &&
      (guardia ? guardia() : true);
    void this.iniciar();
  }

  protected cambiarTipo(t: TipoDeMovimiento | null): void {
    if (t && !this.bloqueado()) this.tipo.set(t);
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.bloqueado()) return;
    const n = leerImporte(this.importe());
    const e: Record<string, string> = {};
    if (n === null || n === 0)
      e['importe'] = this.importe().includes(',')
        ? MENSAJE_COMA
        : 'Escriba un importe mayor que cero, con punto decimal y dos decimales como máximo.';
    if (!this.motivoId()) e['motivo'] = 'Elija el motivo del movimiento.';
    this.errores.set(e);
    if (Object.keys(e).length) return;
    this.error.set(null);
    this.aviso.set(null);
    // El cuerpo se fija aquí: lo que se reintenta es exactamente esto, aunque después se edite la captura.
    const cuerpo = {
      movimientoId: this.movimientoId,
      tipo: this.tipo(),
      importe: n as number,
      motivoId: this.motivoId() as string,
      ...(this.observaciones().trim() ? { observaciones: this.observaciones().trim() } : {}),
    };
    const turnoId = this.datos.turnoId;
    if (!diarioDeMovimientos.disponible()) {
      this.error.set(SIN_DIARIO);
      return;
    }
    this.anotado = false;
    // Una vez que salió, el reintento no depende de poder reescribir el diario: la anotación ya está.
    let salio = false;
    await this.resolver(
      await this.op.enviar({ movimientoId: cuerpo.movimientoId, turnoId }, (k) => {
        // Sin anotar en el diario (lleno, otra pestaña, sin sesión) no sale: una respuesta perdida no se recuperaría.
        if (!this.anotado && !salio)
          return Promise.resolve({ ok: false as const, error: SIN_DIARIO });
        salio = true;
        return this.api.registrarMovimiento(turnoId, cuerpo, k);
      }),
    );
  }

  protected async reintentar(): Promise<void> {
    await this.resolver(await this.op.reintentar());
  }

  protected async consultar(): Promise<void> {
    if ((await this.op.consultar()) === 'si') this.ref.cerrar(true);
  }

  protected async capturarDeNuevo(): Promise<void> {
    if (
      !(await confirmar(this.superposicion, {
        titulo: 'Capturar otro movimiento',
        mensaje:
          'El movimiento sin respuesta no quedó registrado. Capture otro solo si todavía hace falta.',
        textoConfirmar: 'Capturar otro',
      }))
    )
      return;
    this.op.cancelarEnvio();
    this.movimientoId = uuidV7();
  }

  protected async consultarAnteriores(): Promise<void> {
    await this.op.consultarRecuperadas();
    this.avisarRecuperadas();
  }

  private async iniciar(): Promise<void> {
    await this.op.recuperar(this.datos.turnoId);
    this.avisarRecuperadas();
    this.recuperando.set(false);
  }

  private avisarRecuperadas(): void {
    if (this.op.recuperadas().some((r) => r.existe === 'no')) this.anteriorNoRegistrado.set(true);
    if (this.op.recuperadas().some((r) => r.existe === 'si'))
      this.aviso.set(
        'Un movimiento anterior sin respuesta sí quedó registrado: revise los movimientos del turno antes de capturar otro.',
      );
  }

  /**
   * ¿Está en la lista del turno? Se leen todas sus páginas (un turno puede pasar de 200 movimientos, IT-267). Si la lista
   * cambia de tamaño a media lectura o no se termina de leer, no se sabe: no se da por no registrado.
   */
  private async estaRegistrado(d: DatosDelMovimiento): Promise<ResultadoApi<unknown>> {
    let total: number | null = null;
    let vistos = 0;
    for (let pagina = 1; pagina <= MAXIMO_DE_PAGINAS; pagina++) {
      const r = await this.api.listarMovimientos(d.turnoId, pagina);
      if (!r.ok) return r;
      if (r.valor.datos.some((m) => m.id === d.movimientoId)) return r;
      if (total !== null && r.valor.total !== total) return SIN_SABER;
      total = r.valor.total;
      vistos += r.valor.datos.length;
      if (vistos >= total) return NO_EXISTE;
      if (r.valor.datos.length === 0) return SIN_SABER;
    }
    return SIN_SABER;
  }

  private async resolver(e: Awaited<ReturnType<MovimientoDialogo['op']['enviar']>>): Promise<void> {
    if (!e || e.destino === 'por-confirmar') return;
    if (e.resultado.ok) this.ref.cerrar(true);
    else this.error.set(e.resultado.error);
  }
}

// ---------------------------------------------------------------------------------------------------------------------
// Arqueo
// ---------------------------------------------------------------------------------------------------------------------

const CODIGO_ARQUEO_REGISTRADO = 'pos.arqueo.ya_registrado';
const MENSAJE_ARQUEO_REGISTRADO =
  'El arqueo anterior sí quedó guardado, con lo que usted había contado entonces; el cambio no se guardó. ' +
  'Para registrar el conteo que está en pantalla, vuelva a pulsar «Registrar arqueo».';

/**
 * Arqueo a ciegas (FR-POS-007): se cuenta y se declara por forma de pago, sin ver cuánto debería haber, ni en la pantalla ni
 * en la respuesta. No cierra nada y se puede repetir; cada uno se guarda y queda en bitácora.
 */
@Component({
  selector: 'app-arqueo-dialogo',
  imports: [Aviso, Boton, Declaracion],
  template: `
    <form class="formulario" novalidate (keydown)="enter($event)" (submit)="guardar($event)">
      <ui-aviso tono="informacion">
        El arqueo es a ciegas: cuente lo que hay y escríbalo. No verá cuánto debería haber hasta
        cerrar el turno.
      </ui-aviso>
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-arqueo>{{ e.mensaje }}</ui-aviso>
      }
      @if (listo()) {
        <ui-aviso tono="correcto" data-arqueo-registrado>Arqueo registrado.</ui-aviso>
      }
      <app-declaracion [(textos)]="textos" [mostrarErrores]="intentado()" />
      <div class="acciones">
        <button
          uiBoton
          type="button"
          variante="fantasma"
          data-cerrar-arqueo
          [disabled]="guardando()"
          (click)="ref.intentarCerrar()"
        >
          {{ listo() ? 'Cerrar' : 'Cancelar' }}
        </button>
        <button
          uiBoton
          type="submit"
          variante="primario"
          data-guardar-arqueo
          [disabled]="guardando() || formas.lista().length === 0"
        >
          Registrar arqueo
        </button>
      </div>
    </form>
  `,
  styleUrl: './estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ArqueoDialogo {
  private readonly datos = inject(DATOS_SUPERPOSICION) as { turnoId: string };
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly api = inject(PosServicio);
  protected readonly formas = inject(FormasDePago);
  protected readonly textos = signal<Readonly<Record<string, string>>>({});
  protected readonly intentado = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly guardando = signal(false);
  protected readonly listo = signal(false);
  protected readonly enter = enterPasaAlSiguiente;
  private arqueoId = uuidV7();
  private readonly intento = new IntentoLogico();

  constructor() {
    guardarCierreDelPanel(this.ref, () =>
      Object.values(this.textos()).some((t) => t.trim() !== ''),
    );
    // A media petición no se cierra: la respuesta del arqueo debe llegar aquí.
    const guardia = this.ref.guardia;
    this.ref.guardia = () => !this.guardando() && (guardia ? guardia() : true);
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.guardando()) return;
    this.intentado.set(true);
    const declarado = declaradoDe(this.formas.lista(), this.textos());
    if (!declarado) return;
    this.guardando.set(true);
    this.error.set(null);
    const cuerpo = { arqueoId: this.arqueoId, declarado };
    const r = await this.intento.ejecutar(cuerpo, (k) =>
      this.api.hacerArqueo(this.datos.turnoId, cuerpo, k),
    );
    this.guardando.set(false);
    if (r.ok) {
      // Un arqueo nuevo es otro registro: otro identificador. El anterior ya quedó guardado.
      this.listo.set(true);
      this.arqueoId = uuidV7();
      this.textos.set({});
    } else if (r.error.codigo === CODIGO_ARQUEO_REGISTRADO) {
      // Se perdió la respuesta de un envío que sí se guardó y lo de ahora ya no entra con ese identificador. La captura se
      // conserva: con uno nuevo, otro envío lo registra como otro arqueo.
      this.arqueoId = uuidV7();
      this.error.set({ ...r.error, mensaje: MENSAJE_ARQUEO_REGISTRADO });
    } else this.error.set(r.error);
  }
}

// ---------------------------------------------------------------------------------------------------------------------
// Corte
// ---------------------------------------------------------------------------------------------------------------------

export interface DatosDeCorteDialogo {
  readonly turno: Turno;
  /** El corte lo hace un supervisor sobre el turno de otra persona: el motivo es obligatorio (DEC-149). */
  readonly ajeno?: boolean;
  /** El corte quedó, no se sabe en qué quedó el turno o ya estaba cortado: quien abrió el diálogo vuelve a leer al cerrarlo. */
  readonly alQuedarEnDuda?: () => void;
}

const CODIGO_MOTIVO_REQUERIDO = 'pos.turno.motivo_requerido';
const MAXIMO_DEL_MOTIVO = 300;

const CODIGO_CORTE_REGISTRADO = 'pos.corte.ya_registrado';

/**
 * Cierre del turno con corte a ciegas (BR-POS-003, FR-POS-007). Antes del cierre no hay esperado en ninguna parte; la
 * respuesta del cierre trae lo esperado y las diferencias, y recién entonces se muestran. Una diferencia sobre la tolerancia
 * pide la autorización de un supervisor: el diálogo de autorización la atiende y reenvía con la misma clave; si queda
 * pendiente, se dice y se repite con los mismos datos (mismo `corteId`).
 */
@Component({
  selector: 'app-corte-dialogo',
  imports: [Aviso, Boton, Campo, Declaracion],
  template: `
    @if (resultado(); as r) {
      <div class="formulario" data-corte-cerrado>
        @if (yaEstaba()) {
          <ui-aviso tono="informacion" data-corte-ya-estaba>
            Ese corte ya estaba registrado: estos son los importes que quedaron guardados.
          </ui-aviso>
        }
        <ui-aviso tono="correcto" titulo="Turno cerrado">
          El corte quedó registrado. Esto es lo que había que tener y lo que usted contó.
        </ui-aviso>
        <table class="tabla-simple">
          <caption class="texto">
            Esperado, contado y diferencia por forma de pago
          </caption>
          <thead>
            <tr>
              <th scope="col">Forma de pago</th>
              <th scope="col" class="cifra">Esperado</th>
              <th scope="col" class="cifra">Contado</th>
              <th scope="col" class="cifra">Diferencia</th>
            </tr>
          </thead>
          <tbody>
            @for (f of filas(r.corte); track f.clave) {
              <tr>
                <th scope="row">{{ f.nombre }}</th>
                <td class="cifra">{{ importe(f.esperado) }}</td>
                <td class="cifra">{{ importe(f.declarado) }}</td>
                <td class="cifra" data-diferencia>{{ importe(f.diferencia) }}</td>
              </tr>
            }
          </tbody>
        </table>
        @if (r.corte.realizadoPor.id !== r.turno.cajero.id) {
          <p class="texto" data-corte-ajeno>
            Turno de {{ r.turno.cajero.nombre }}. Lo cerró {{ r.corte.realizadoPor.nombre }}.
            @if (r.corte.motivo) {
              Motivo: {{ r.corte.motivo }}
            }
          </p>
        }
        @for (a of r.advertencias ?? []; track a.codigo) {
          <ui-aviso tono="advertencia" data-advertencia-corte>
            @if (a.codigo === 'pos.corte.pendientes_de_cobro') {
              Usted dejó {{ a.cantidad }} documentos pendientes de cobro. Cóbrelos o cancélelos con
              autorización.
            } @else {
              {{ a.mensaje ?? a.codigo }}
            }
          </ui-aviso>
        }
        <div class="acciones">
          <button
            uiBoton
            type="button"
            variante="primario"
            data-cerrar-corte
            (click)="ref.cerrar(r)"
          >
            Listo
          </button>
        </div>
      </div>
    } @else {
      <form class="formulario" novalidate (keydown)="enter($event)" (submit)="cerrar($event)">
        <ui-aviso tono="advertencia">
          Al cerrar el turno ya no podrá cobrar con él. Cuente lo que hay por forma de pago y
          escríbalo: no verá cuánto debería haber hasta que cierre.
        </ui-aviso>
        @if (datos.ajeno) {
          <ui-aviso tono="informacion" data-corte-de-otro>
            Va a cerrar el turno de {{ datos.turno.cajero.nombre }}. Queda registrado que lo cerró
            usted y el motivo que escriba.
          </ui-aviso>
          <ui-campo
            etiqueta="Motivo del corte (obligatorio)"
            [(valor)]="motivo"
            [error]="errorMotivo()"
          />
        }
        @if (pendienteDeAutorizar()) {
          <ui-aviso tono="advertencia" data-corte-pendiente>
            Otra persona debe autorizar este corte. Cuando lo autorice, vuelva a cerrar con los
            mismos datos.
          </ui-aviso>
        }
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error-corte>{{ e.mensaje }}</ui-aviso>
        }
        <app-declaracion [(textos)]="textos" [mostrarErrores]="intentado()" />
        <ui-campo etiqueta="Observaciones (opcional)" [(valor)]="observaciones" />
        <div class="acciones">
          <button
            uiBoton
            type="button"
            variante="fantasma"
            [disabled]="guardando()"
            (click)="ref.intentarCerrar()"
          >
            Cancelar
          </button>
          <button
            uiBoton
            type="submit"
            variante="destructivo"
            data-cerrar-turno
            [disabled]="guardando() || formas.lista().length === 0"
          >
            {{ guardando() ? 'Cerrando…' : 'Cerrar turno' }}
          </button>
        </div>
      </form>
    }
  `,
  styleUrl: './estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CorteDialogo {
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeCorteDialogo;
  protected readonly ref = inject<RefSuperposicion<RespuestaDeCorte>>(RefSuperposicion);
  private readonly api = inject(PosServicio);
  protected readonly formas = inject(FormasDePago);
  protected readonly textos = signal<Readonly<Record<string, string>>>({});
  protected readonly observaciones = signal('');
  protected readonly motivo = signal('');
  protected readonly errorMotivo = signal<string | null>(null);
  protected readonly intentado = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly guardando = signal(false);
  protected readonly pendienteDeAutorizar = signal(false);
  protected readonly resultado = signal<RespuestaDeCorte | null>(null);
  protected readonly yaEstaba = signal(false);
  protected readonly importe = (n: number) => formatearImporte(n);
  protected readonly enter = enterPasaAlSiguiente;
  private readonly superposicion = inject(SuperposicionServicio);
  private confirmando = false;
  private corteId = uuidV7();
  private readonly intento = new IntentoLogico();

  /** El esperado solo existe después del cierre: esta tabla se arma con la respuesta del cierre y de ninguna otra parte. */
  protected readonly filas = (c: Corte) =>
    c.declarado.map((d) => ({
      clave: d.formaPagoId,
      nombre:
        this.formas.lista().find((f) => f.clave === d.formaPagoId)?.descripcion ?? d.formaPagoId,
      declarado: d.importe,
      esperado: c.esperado.find((e) => e.formaPagoId === d.formaPagoId)?.importe ?? 0,
      diferencia: c.diferencia.find((x) => x.formaPagoId === d.formaPagoId)?.importe ?? 0,
    }));

  constructor() {
    // Con el corte ya registrado lo contado no es una captura pendiente (IT-340).
    guardarCierreDelPanel(
      this.ref,
      () => this.resultado() === null && Object.values(this.textos()).some((t) => t.trim() !== ''),
    );
    // Mientras se cierra no se cierra el diálogo: la respuesta del corte debe llegar aquí.
    const guardia = this.ref.guardia;
    this.ref.guardia = () => !this.guardando() && (guardia ? guardia() : true);
  }

  protected async cerrar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.guardando() || this.confirmando) return;
    this.intentado.set(true);
    const declarado = declaradoDe(this.formas.lista(), this.textos());
    const motivo = this.motivo().trim();
    this.errorMotivo.set(
      this.datos.ajeno && !motivo
        ? 'Escriba el motivo del corte.'
        : motivo.length > MAXIMO_DEL_MOTIVO
          ? `El motivo admite hasta ${MAXIMO_DEL_MOTIVO} caracteres.`
          : null,
    );
    if (!declarado || this.errorMotivo()) return;
    // IT-958: se marca antes de esperar la confirmación; si no, un segundo Enter pasa y sale una segunda petición.
    this.guardando.set(true);
    let aceptado = false;
    try {
      aceptado = await this.confirmarVacias();
    } finally {
      if (!aceptado) this.guardando.set(false);
    }
    if (!aceptado) return;
    this.error.set(null);
    this.pendienteDeAutorizar.set(false);
    const cuerpo = {
      corteId: this.corteId,
      declarado,
      ...(this.observaciones().trim() ? { observaciones: this.observaciones().trim() } : {}),
      ...(this.datos.ajeno ? { motivo } : {}),
      version: this.datos.turno.version,
    };
    const r = await this.intento.ejecutar(cuerpo, (k) =>
      this.api.hacerCorte(this.datos.turno.id, cuerpo, k),
    );
    if (r.ok) {
      this.guardando.set(false);
      this.resultado.set(r.valor);
      // Cerrado con Esc o la X no hay resultado: quien abrió tiene que releer igual (IT-340).
      this.datos.alQuedarEnDuda?.();
      return;
    }
    const dudoso =
      r.error.clase === 'sin-red' ||
      r.error.clase === 'servidor' ||
      r.error.codigo === CODIGO_CORTE_REGISTRADO;
    if (dudoso) {
      this.datos.alQuedarEnDuda?.();
      const quedo = await this.comoQuedo(cuerpo, r.error);
      if (quedo) {
        this.guardando.set(false);
        return;
      }
    }
    this.guardando.set(false);
    if (r.error.clase === 'autorizacion') this.pendienteDeAutorizar.set(true);
    else if (r.error.codigo === CODIGO_MOTIVO_REQUERIDO)
      this.error.set({ ...r.error, mensaje: 'Escriba el motivo del corte.' });
    else if (r.error.clase === 'no-existe' && this.datos.ajeno)
      this.error.set({
        ...r.error,
        mensaje:
          'No puede cerrar ese turno: ya no existe o no está a su alcance. Actualice la lista.',
      });
    else if (r.error.codigo === CODIGO_CORTE_REGISTRADO)
      this.error.set({
        ...r.error,
        mensaje: 'Ese corte ya estaba registrado. Cierre este diálogo para ver el turno.',
      });
    else this.error.set(r.error);
  }

  /** Cerrar el turno no se deshace (diseno-interfaz.md §5): una forma sin llenar se nombra antes de declararla en cero. */
  private async confirmarVacias(): Promise<boolean> {
    const vacias = this.formas.lista().filter((f) => !(this.textos()[f.clave] ?? '').trim());
    if (vacias.length === 0) return true;
    this.confirmando = true;
    try {
      return await confirmar(this.superposicion, {
        titulo: 'Cerrar turno con formas sin contar',
        mensaje: `Sin importe: ${vacias.map((f) => f.descripcion).join(', ')}. Se declarará cero. Al cerrar el turno ya no podrá cobrar con él.`,
        textoConfirmar: 'Cerrar turno',
        destructiva: true,
      });
    } finally {
      this.confirmando = false;
    }
  }

  /**
   * Tras una respuesta perdida o un corte repetido se pregunta cómo quedó el turno. Con el turno cerrado se muestra el corte
   * guardado: el que trae el 409 o, si no, el que devuelve el mismo envío con la misma clave (no registra otro). `false`:
   * sigue abierto o no se pudo saber, y se queda el error.
   */
  private async comoQuedo(cuerpo: DatosDeCorte, e: ErrorDeApi): Promise<boolean> {
    const guardado = (x: ErrorDeApi) => x.cuerpo?.['corte'] as Corte | undefined;
    let corte = guardado(e);
    const t = await this.api.obtenerTurno(this.datos.turno.id);
    if (!corte) {
      if (!t.ok || t.valor.estado !== 'cerrado') return false;
      const otra = await this.intento.ejecutar(cuerpo, (k) =>
        this.api.hacerCorte(this.datos.turno.id, cuerpo, k),
      );
      if (otra.ok) {
        this.resultado.set(otra.valor);
        return true;
      }
      corte = guardado(otra.error);
      if (!corte) {
        this.error.set({
          ...otra.error,
          mensaje:
            'El turno ya está cerrado, pero no se pudo leer el corte. Cierre este diálogo para ver el turno.',
        });
        return true;
      }
    }
    this.yaEstaba.set(true);
    this.resultado.set({ corte, turno: t.ok ? t.valor : this.datos.turno });
    return true;
  }
}
