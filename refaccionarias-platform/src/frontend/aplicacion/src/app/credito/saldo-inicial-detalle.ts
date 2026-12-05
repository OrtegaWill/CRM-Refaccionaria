import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  output,
  signal,
  untracked,
} from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { EnvioCongelado, EnvioResuelto } from '@nucleo/comun/envio-congelado';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { FinanzasServicio } from '@nucleo/finanzas';
import type { ErrorDeApi, MotivoDeFinanzas } from '@nucleo/finanzas';
import {
  Aviso,
  Boton,
  DATOS_SUPERPOSICION,
  Insignia,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { Selector } from '@ui/pesados';
import { capturaDeLaSesion, guardarCierreDelPanel } from '../inventarios/captura-sesion';
import { mostrarFecha } from '../ter-cat/comun';
import {
  CargaDeSaldos,
  ETIQUETA_DE_ADVERTENCIA,
  ETIQUETA_DE_CARGA,
  ETIQUETA_DE_PENDIENTE,
  EstadoDeCarga,
  MENSAJE_SIN_MOTIVOS,
  PartidaDeSaldoInicial,
  PendienteDeReversa,
  SaldosInicialesServicio,
  TIPO_DE_MOTIVO_REVERSA_SALDO,
  importeFin,
} from './comun-fin';
import { PERMISOS_FIN } from './permisos';

export const TAMANO_DE_DETALLE = 50;
/** Si el nombre no ha venido en ninguna página leída: nunca se muestra el identificador interno. */
export const CLIENTE_SIN_NOMBRE = 'Cliente no incluido en las páginas leídas';

export interface PartidaPorRevertir {
  readonly partida: PartidaDeSaldoInicial;
  readonly cliente: string | null;
}

export const TONO_DE_CARGA = {
  simulada: 'informacion',
  aplicada: 'correcto',
  fallida: 'peligro',
  revertida: 'neutra',
} as const satisfies Record<EstadoDeCarga, string>;

let siguiente = 0;

/**
 * Una carga de saldos iniciales (IT-225; SPEC-FIN-001 §14.4): totales, resumen por cliente, errores, advertencias y
 * partidas, que el servidor pagina con el mismo `pagina`. La pantalla no suma ni resta nada. Revertir una partida solo se
 * ofrece a quien le digan (`puedeRevertir`), en una carga aplicada y si la partida sigue viva; el servidor decide si ya
 * se tocó.
 */
@Component({
  selector: 'app-vista-carga',
  imports: [Aviso, Boton, Insignia],
  template: `
    @if (error(); as e) {
      <ui-aviso tono="peligro" data-error-carga>
        {{ e.mensaje }}
        <button uiBoton type="button" data-reintentar-carga (click)="leer()">Reintentar</button>
      </ui-aviso>
    }
    @if (carga(); as c) {
      <p class="insignias">
        <ui-insignia [tono]="tono(c.estado)" [texto]="etiqueta(c.estado)" />
      </p>
      <dl class="datos" data-totales>
        <dt>Archivo</dt>
        <dd>{{ c.nombreArchivo }}</dd>
        <dt>Fecha de corte</dt>
        <dd>{{ c.fechaCorte }}</dd>
        <dt>Filas</dt>
        <dd data-filas>
          {{ c.totalFilas }} en total, {{ c.filasCorrectas }} correctas, {{ c.filasConError }} con
          error, {{ c.filasConAdvertencia }} con advertencia
        </dd>
        <dt>Por cobrar</dt>
        <dd data-por-cobrar>{{ importe(c.importePorCobrar) }} en {{ c.partidasCargo }} cargos</dd>
        <dt>A favor</dt>
        <dd data-a-favor>{{ importe(c.importeAFavor) }} en {{ c.partidasFavor }} saldos a favor</dd>
        <dt>Clientes</dt>
        <dd>{{ c.clientes }}</dd>
        <dt>Cargó</dt>
        <dd>{{ c.creadoPor.nombre }} · {{ fecha(c.creadoEn) }}</dd>
        @if (c.reversa; as r) {
          <dt>Revertida</dt>
          <dd>{{ fecha(r.revertidaEn) }}</dd>
        }
      </dl>
      @if (c.resumenPorCliente?.length) {
        <h3>Resumen por cliente</h3>
        <table class="tabla-simple" aria-label="Resumen por cliente" data-resumen-clientes>
          <thead>
            <tr>
              <th scope="col">Cliente</th>
              <th scope="col">Clave</th>
              <th scope="col" class="cifra">Cargos</th>
              <th scope="col" class="cifra">Por cobrar</th>
              <th scope="col" class="cifra">Vencido</th>
              <th scope="col" class="cifra">A favor</th>
              <th scope="col" class="cifra">Límite</th>
              <th scope="col">Avisos</th>
            </tr>
          </thead>
          <tbody>
            @for (r of c.resumenPorCliente; track r.terceroId) {
              <tr data-cliente>
                <td>{{ r.nombre }}</td>
                <td>{{ r.clave }}</td>
                <td class="cifra">{{ r.partidasCargo }}</td>
                <td class="cifra">{{ importe(r.porCobrar) }}</td>
                <td class="cifra">{{ importe(r.vencido) }}</td>
                <td class="cifra">{{ importe(r.aFavor) }}</td>
                <td class="cifra">{{ importe(r.limite) }}</td>
                <td>{{ avisos(r.advertencias, r.excedido) }}</td>
              </tr>
            }
          </tbody>
        </table>
      }
      @if (c.errores?.length) {
        <h3>Errores por fila</h3>
        <table class="tabla-simple" aria-label="Errores por fila" data-errores>
          <thead>
            <tr>
              <th scope="col">Fila</th>
              <th scope="col">Columna</th>
              <th scope="col">Error</th>
            </tr>
          </thead>
          <tbody>
            @for (e of c.errores; track $index) {
              <tr data-fila-error>
                <td>{{ e.fila }}</td>
                <td>{{ e.columna ?? '' }}</td>
                <td>{{ e.mensaje }}</td>
              </tr>
            }
          </tbody>
        </table>
      }
      @if (c.advertencias?.length) {
        <h3>Advertencias (no impiden aplicar)</h3>
        <table class="tabla-simple" aria-label="Advertencias por fila" data-advertencias>
          <thead>
            <tr>
              <th scope="col">Fila</th>
              <th scope="col">Columna</th>
              <th scope="col">Advertencia</th>
            </tr>
          </thead>
          <tbody>
            @for (a of c.advertencias; track $index) {
              <tr data-fila-advertencia>
                <td>{{ a.fila }}</td>
                <td>{{ a.columna ?? '' }}</td>
                <td>{{ a.mensaje }}</td>
              </tr>
            }
          </tbody>
        </table>
      }
      @if (c.partidas?.length) {
        <h3>Partidas</h3>
        <table class="tabla-simple" aria-label="Partidas de la carga" data-partidas>
          <thead>
            <tr>
              <th scope="col">Fila</th>
              <th scope="col">Cliente</th>
              <th scope="col">Tipo</th>
              <th scope="col">Referencia</th>
              <th scope="col" class="cifra">Importe</th>
              <th scope="col" class="cifra">Saldo actual</th>
              <th scope="col">Reversa</th>
            </tr>
          </thead>
          <tbody>
            @for (p of c.partidas; track p.id) {
              <tr data-partida>
                <td>{{ p.fila }}</td>
                <td>{{ nombre(p.terceroId) }}</td>
                <td>{{ p.tipo === 'cargo' ? 'Cargo' : 'Saldo a favor' }}</td>
                <td>{{ p.referencia }}</td>
                <td class="cifra">{{ importe(p.importe) }}</td>
                <td class="cifra">{{ importe(p.saldoActual) }}</td>
                <td>
                  @if (p.revertida) {
                    Revertida
                  } @else if (puedeRevertir() && c.estado === 'aplicada') {
                    <button
                      uiBoton
                      type="button"
                      data-revertir-partida
                      [attr.aria-label]="'Revertir la partida ' + p.referencia"
                      (click)="pedirReversa(p)"
                    >
                      Revertir
                    </button>
                  }
                </td>
              </tr>
            }
          </tbody>
        </table>
      }
      @if (pagina() > 1 || haySiguiente()) {
        <nav class="acciones" [attr.aria-label]="'Páginas del detalle ' + numero">
          <span data-pagina>Página {{ pagina() }}</span>
          <button
            uiBoton
            type="button"
            data-anterior
            [disabled]="pagina() <= 1 || cargando()"
            (click)="irA(pagina() - 1)"
          >
            Anterior
          </button>
          <button
            uiBoton
            type="button"
            data-siguiente
            [disabled]="!haySiguiente() || cargando()"
            (click)="irA(pagina() + 1)"
          >
            Siguiente
          </button>
        </nav>
      }
    } @else if (!error()) {
      <p class="texto" role="status">Cargando la carga…</p>
    }
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class VistaDeCarga {
  private readonly api = inject(SaldosInicialesServicio);

  readonly cargaId = input.required<string>();
  /** Cambia para releer lo mismo (después de una reversa o de un conflicto). */
  readonly revision = input(0);
  readonly puedeRevertir = input(false);
  readonly leida = output<CargaDeSaldos>();
  readonly revertirPartida = output<PartidaPorRevertir>();

  protected readonly numero = ++siguiente;
  protected readonly carga = signal<CargaDeSaldos | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly cargando = signal(false);
  protected readonly pagina = signal(1);
  /** El servidor no manda el total de cada lista: hay otra página si alguna vino llena. */
  protected readonly haySiguiente = computed(() => {
    const c = this.carga();
    return [c?.resumenPorCliente, c?.partidas, c?.errores, c?.advertencias].some(
      (l) => (l?.length ?? 0) >= TAMANO_DE_DETALLE,
    );
  });
  /** Nombres ya leídos en esta carga: las partidas de una página pueden ser de clientes del resumen de otra. */
  private readonly nombres = signal<ReadonlyMap<string, string>>(new Map());
  private consulta = 0;
  private mostrada: string | null = null;

  protected importe = importeFin;
  protected fecha = mostrarFecha;
  protected etiqueta = (e: EstadoDeCarga) => ETIQUETA_DE_CARGA[e];
  protected tono = (e: EstadoDeCarga) => TONO_DE_CARGA[e];

  constructor() {
    effect(() => {
      const id = this.cargaId();
      this.revision();
      untracked(() => {
        if (id !== this.mostrada) {
          this.mostrada = id;
          this.carga.set(null);
          this.nombres.set(new Map());
          this.pagina.set(1);
        }
        void this.leer();
      });
    });
  }

  protected avisos(codigos: readonly string[], excedido: boolean): string {
    const lista = excedido && !codigos.includes('excede_limite') ? ['excede_limite'] : [];
    return [...codigos, ...lista].map((c) => ETIQUETA_DE_ADVERTENCIA[c] ?? c).join(', ');
  }

  protected nombre(terceroId: string): string {
    return this.nombres().get(terceroId) ?? CLIENTE_SIN_NOMBRE;
  }

  protected pedirReversa(partida: PartidaDeSaldoInicial): void {
    this.revertirPartida.emit({ partida, cliente: this.nombres().get(partida.terceroId) ?? null });
  }

  protected irA(p: number): void {
    if (p < 1) return;
    this.pagina.set(p);
    void this.leer();
  }

  protected async leer(): Promise<void> {
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.obtener(this.cargaId(), this.pagina(), TAMANO_DE_DETALLE);
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (!r.ok) {
      this.carga.set(null);
      this.error.set(r.error);
      return;
    }
    this.nombres.update(
      (m) =>
        new Map([
          ...m,
          ...(r.valor.resumenPorCliente ?? []).map((c) => [c.terceroId, c.nombre] as const),
        ]),
    );
    this.carga.set(r.valor);
    this.leida.emit(r.valor);
  }
}

interface Reversa {
  readonly destino: { readonly cargaId: string } | { readonly partidaId: string };
  readonly titulo: string;
  /** La versión que la persona tenía a la vista al pedir la reversa. */
  readonly version: number;
  readonly operacionId: string;
}

type Respuesta = Awaited<ReturnType<SaldosInicialesServicio['revertir']>>;

/** Con estos errores lo mostrado ya no vale: se vuelve a leer y no se reenvía nada. */
const OBLIGA_A_RELEER = new Set([
  'core.version_obsoleta',
  'fin.saldo_inicial.transicion_invalida',
  'fin.saldo_inicial.operacion_repetida',
  'fin.saldo_inicial.con_aplicaciones',
]);

/**
 * Detalle de una carga y sus reversas (IT-225; SPEC-FIN-001 §14.2 R9 y §14.4). La reversa de la carga solo se ofrece si
 * el servidor la trae en `acciones` y se tiene `fin.saldo_inicial.cargar`. Pide motivo del catálogo
 * `reversaSaldoInicial` (sin motivos configurados no se revierte: P-SI-7) y la autorización (428, que atiende el
 * interceptor). Con la respuesta perdida, el envío queda congelado y solo se repite igual (L27).
 */
@Component({
  selector: 'app-saldo-inicial-detalle',
  imports: [Aviso, Boton, Selector, VistaDeCarga],
  template: `
    <div class="formulario">
      @if (porConfirmar()) {
        <ui-aviso tono="advertencia" data-por-confirmar>
          No sabemos si se revirtió. Reintenta: se vuelve a enviar exactamente lo mismo.
          <button
            uiBoton
            type="button"
            data-reintentar
            [disabled]="ocupado()"
            (click)="reintentar()"
          >
            Reintentar
          </button>
        </ui-aviso>
      }
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          @if (pendientes().length) {
            <p>Revierte antes:</p>
            <ul data-pendientes>
              @for (p of pendientes(); track $index) {
                <li data-pendiente>{{ describir(p) }}</li>
              }
            </ul>
          }
        </ui-aviso>
      }
      @if (reversa(); as r) {
        <section class="formulario" aria-labelledby="titulo-reversa-saldo" data-reversa>
          <h3 id="titulo-reversa-saldo">{{ r.titulo }}</h3>
          <p class="texto">
            No se borra nada: se compensa con una reversa, que pide autorización. Solo procede si
            nadie ha aplicado nada sobre esos saldos.
          </p>
          @if (errorMotivos(); as e) {
            <ui-aviso tono="peligro" data-error-motivos>{{ e.mensaje }}</ui-aviso>
          } @else if (motivos()?.length === 0) {
            <ui-aviso tono="advertencia" data-sin-motivos>{{ sinMotivos }}</ui-aviso>
          }
          <ui-selector
            etiqueta="Motivo de la reversa"
            marcador="Elige un motivo"
            [opciones]="opciones()"
            [error]="errorMotivo()"
            [deshabilitado]="bloqueado()"
            [(valor)]="motivoId"
          />
          <div class="acciones">
            <button
              uiBoton
              type="button"
              variante="fantasma"
              data-cancelar-reversa
              [disabled]="bloqueado()"
              (click)="cancelar()"
            >
              Cancelar
            </button>
            <button
              uiBoton
              type="button"
              variante="destructivo"
              data-confirmar-reversa
              [disabled]="bloqueado() || !opciones().length"
              (click)="revertir()"
            >
              Revertir
            </button>
          </div>
        </section>
      }
      <app-vista-carga
        [cargaId]="datos.id"
        [revision]="revision()"
        [puedeRevertir]="tienePermisoPropio() && !bloqueado()"
        (leida)="carga.set($event)"
        (revertirPartida)="pedirDePartida($event)"
      />
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.intentarCerrar(false)">
          Cerrar
        </button>
        @if (puedeRevertirCarga()) {
          <button
            uiBoton
            type="button"
            variante="destructivo"
            data-revertir-carga
            [disabled]="bloqueado()"
            (click)="pedirDeCarga()"
          >
            Revertir la carga
          </button>
        }
      </div>
    </div>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SaldoInicialDetalle {
  private readonly api = inject(SaldosInicialesServicio);
  private readonly finanzas = inject(FinanzasServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as { id: string };
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly congelado = new EnvioCongelado<null, Respuesta>();
  protected readonly porConfirmar = this.congelado.porConfirmar;
  protected readonly sinMotivos = MENSAJE_SIN_MOTIVOS;

  protected readonly carga = signal<CargaDeSaldos | null>(null);
  protected readonly revision = signal(0);
  protected readonly reversa = signal<Reversa | null>(null);
  protected readonly motivoId = signal<string | null>(null);
  protected readonly motivos = signal<readonly MotivoDeFinanzas[] | null>(null);
  protected readonly errorMotivos = signal<ErrorDeApi | null>(null);
  protected readonly errorMotivo = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly pendientes = computed(
    () => (this.error()?.cuerpo?.['pendientes'] ?? []) as readonly PendienteDeReversa[],
  );
  protected readonly bloqueado = computed(() => this.ocupado() || this.porConfirmar());
  protected readonly opciones = computed(() =>
    (this.motivos() ?? []).map((m) => ({ valor: m.id, etiqueta: m.descripcion || m.clave })),
  );
  protected readonly tienePermisoPropio = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_FIN.saldoInicial),
  );
  protected readonly puedeRevertirCarga = computed(
    () => this.tienePermisoPropio() && !!this.carga()?.acciones?.includes('revertir'),
  );

  constructor() {
    capturaDeLaSesion(
      () => this.porConfirmar(),
      () => {
        this.congelado.descartar();
        this.cancelar();
        this.error.set(null);
        this.ocupado.set(false);
      },
    );
    guardarCierreDelPanel(this.ref, () => this.porConfirmar());
  }

  protected pedirDeCarga(): void {
    const c = this.carga();
    if (!c || !this.puedeRevertirCarga()) return;
    this.pedir({ cargaId: c.id }, 'Revertir toda la carga', c.version);
  }

  protected pedirDePartida({ partida: p, cliente }: PartidaPorRevertir): void {
    if (!this.tienePermisoPropio()) return;
    const de = cliente ? ` de ${cliente}` : '';
    this.pedir(
      { partidaId: p.id },
      `Revertir la partida ${p.referencia}${de} (${importeFin(p.saldoActual)})`,
      p.version,
    );
  }

  /** La referencia de la partida afectada solo se dice si está a la vista; su identificador no. */
  protected describir(p: PendienteDeReversa): string {
    const que = `${ETIQUETA_DE_PENDIENTE[p.origen.tipo] ?? p.origen.tipo} ${p.folio}, ${importeFin(p.importe)}`;
    const partida = this.carga()?.partidas?.find((x) => x.id === p.partidaId);
    return partida ? `${que} (partida ${partida.referencia})` : que;
  }

  private pedir(destino: Reversa['destino'], titulo: string, version: number): void {
    if (this.bloqueado()) return;
    this.error.set(null);
    this.errorMotivo.set(null);
    this.motivoId.set(null);
    this.reversa.set({ destino, titulo, version, operacionId: uuidV7() });
    void this.leerMotivos();
  }

  protected cancelar(): void {
    this.reversa.set(null);
    this.motivoId.set(null);
    this.errorMotivo.set(null);
  }

  private async leerMotivos(): Promise<void> {
    this.errorMotivos.set(null);
    const r = await this.finanzas.listarMotivos(TIPO_DE_MOTIVO_REVERSA_SALDO);
    if (r.ok) this.motivos.set(r.valor);
    else this.errorMotivos.set(r.error);
  }

  protected async revertir(): Promise<void> {
    const r = this.reversa();
    if (!r || this.bloqueado() || !this.tienePermisoPropio()) return;
    const motivoId = this.motivoId();
    this.errorMotivo.set(motivoId ? null : 'Elige el motivo.');
    if (!motivoId) return;
    this.error.set(null);
    this.ocupado.set(true);
    const cuerpo = { operacionId: r.operacionId, motivoId, version: r.version };
    this.resolver(
      await this.congelado.enviar(null, (k) => this.api.revertir(r.destino, cuerpo, k)),
    );
  }

  protected async reintentar(): Promise<void> {
    if (this.ocupado() || !this.porConfirmar()) return;
    this.error.set(null);
    this.ocupado.set(true);
    this.resolver(await this.congelado.reintentar());
  }

  private resolver(e: EnvioResuelto<null, Respuesta> | null): void {
    this.ocupado.set(false);
    if (!e || e.destino === 'por-confirmar') return;
    if (!e.resultado.ok) {
      this.error.set(e.resultado.error);
      if (OBLIGA_A_RELEER.has(e.resultado.error.codigo ?? '')) {
        this.cancelar();
        this.revision.update((n) => n + 1);
      }
      return;
    }
    this.cancelar();
    this.revision.update((n) => n + 1);
    this.notificaciones.mostrar('Reversa registrada');
  }
}
