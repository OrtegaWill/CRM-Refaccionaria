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
import { esMayor, formatearCantidad, leerDecimal } from '@nucleo/comun/decimal';
import { formatearImporte } from '@nucleo/comun/importe';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { tienePermiso } from '@nucleo/sesion/permisos';
import type { OrdenDetalle } from '@nucleo/taller';
import { Aviso, Boton, Insignia } from '@ui';
import { ActividadesServicio } from './actividades.servicio';
import { CierreServicio } from './cierre.servicio';
import { MENSAJES_CIERRE } from './cierre.mensajes';
import type {
  CerrarOrden,
  CondicionDeCierre,
  CondicionesDeCierre,
  ConsumoNoCobrado,
  LineaDeCierre,
  OrdenCerrada,
  TotalesDeCierre,
} from './cierre.tipos';
import { EnvioDeOrden, IdDeCaptura, MENSAJE_POR_CONFIRMAR, esConflicto } from './envio-tal';
import { CLASIFICACIONES } from './etiquetas';
import { PERMISOS_TAL } from './permisos';
import { SurtidoServicio } from './surtido.servicio';
import type { Clasificacion, LineaDeOrden } from './surtido.tipos';

/** A dónde lleva una condición pendiente; la ficha lo resuelve. */
export type DestinoDeCierre = 'trabajo' | 'presupuesto' | 'asignar' | 'calidad';

interface Captura {
  readonly cantidad: string;
  readonly clasificacion: '' | Clasificacion;
  readonly motivo: string;
}

const TEXTOS: Readonly<Record<string, { cumple: string; falla: string }>> = {
  'lineas-sin-resolver': { cumple: 'Líneas resueltas', falla: 'Hay líneas sin resolver' },
  'actividades-abiertas': { cumple: 'Actividades terminadas', falla: 'Hay actividades abiertas' },
  'reservas-vivas': { cumple: 'Sin reservas pendientes', falla: 'Hay reservas sin surtir' },
  'calidad-sin-aprobar': { cumple: 'Calidad aprobada', falla: 'Falta aprobar la calidad' },
  'complementario-pendiente': {
    cumple: 'Sin trabajo adicional por autorizar',
    falla: 'Hay trabajo adicional por autorizar',
  },
  'consumo-sin-clasificar': {
    cumple: 'Consumo clasificado',
    falla: 'Hay consumo sin clasificar',
  },
  'concepto-no-vendible': {
    cumple: 'Todo se puede vender',
    falla: 'Hay algo que no se puede vender',
  },
};

/**
 * Cierre técnico (SPEC-TAL-004 §6.1 puntos 5 y 6). La pantalla no calcula importes: enseña los del servidor y envía como
 * `totalEsperado` el que enseñó. Sin vista previa de lo no cobrado, el nuevo total llega en el 422
 * `ven.calculo.desactualizado` y se confirma de nuevo; nunca se reenvía solo.
 */
@Component({
  selector: 'app-taller-cierre',
  imports: [Aviso, Boton, Insignia],
  template: `
    <div class="paso" role="group" aria-label="Cerrar la orden">
      @if (errorDeLectura(); as e) {
        <ui-aviso tono="peligro" data-error-lectura>{{ e }}</ui-aviso>
      }
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-cierre>{{ e }}</ui-aviso>
      }
      @if (envio.porConfirmar()) {
        <ui-aviso tono="advertencia" data-por-confirmar>
          {{ mensajePorConfirmar }}
          <button
            uiBoton
            type="button"
            data-repetir-envio
            [disabled]="envio.sinServidor()"
            (click)="envio.reintentar()"
          >
            Repetir envío
          </button>
        </ui-aviso>
      }

      @if (cerrada(); as c) {
        <ui-aviso tono="correcto" data-cerrada>
          @if (c.documento; as d) {
            Orden cerrada. Documento {{ d.folio }}.
          } @else {
            Orden cerrada sin cobro.
          }
        </ui-aviso>
        @if (verImportes() && c.documento; as d) {
          @if (d.total !== undefined) {
            <dl class="totales" data-resultado-importes>
              <dt>Total</dt>
              <dd class="total">{{ importe(d.total) }}</dd>
              <dt>Saldo por pagar</dt>
              <dd>{{ importe(d.saldoPorPagar) }}</dd>
            </dl>
          }
        }
        @if (c.advertencias.includes(anticipoPorDevolver)) {
          <ui-aviso tono="advertencia" data-anticipo-devolver>
            Queda anticipo con saldo: se devuelve por caja.
          </ui-aviso>
        }
      } @else if (datos(); as d) {
        <h3>Condiciones de cierre</h3>
        <ul class="lista" data-condiciones>
          @for (c of d.condiciones; track c.condicion) {
            <li [attr.data-condicion]="c.condicion">
              <ui-insignia
                [tono]="c.cumple ? 'correcto' : 'peligro'"
                [texto]="c.cumple ? 'Cumple' : 'Falta'"
              />
              <span>{{ texto(c) }}</span>
              @if (!c.cumple) {
                @if (detalle(c); as t) {
                  <span data-detalle>{{ t }}</span>
                }
                @if (destino(c); as x) {
                  <button
                    uiBoton
                    type="button"
                    class="grande"
                    [attr.data-ir]="x.destino"
                    (click)="ir.emit(x.destino)"
                  >
                    {{ x.etiqueta }}
                  </button>
                }
              }
            </li>
          }
        </ul>

        <h3>Qué se cobra</h3>
        <ul class="lista tarjetas" data-lineas>
          @for (l of d.lineas; track l.lineaId) {
            <li class="tarjeta" [attr.data-linea]="l.lineaId">
              <strong>{{ nombre(l.lineaId) }}</strong>
              <dl class="totales">
                <dt>Autorizada</dt>
                <dd data-autorizada>{{ numero(l.autorizada) }}</dd>
                <dt>Consumida</dt>
                <dd data-consumida>{{ numero(l.consumida) }}</dd>
                <dt>A cobrar</dt>
                <dd data-a-cobrar>{{ numero(l.aCobrar) }}</dd>
                <dt>No cobrada</dt>
                <dd data-no-cobrada>{{ numero(l.noCobrada) }}</dd>
                @if (verImportes() && l.importe !== undefined) {
                  <dt>Importe</dt>
                  <dd data-importe>{{ importe(l.importe) }}</dd>
                }
              </dl>
              @if (admiteNoCobrar(l)) {
                @if (capturas()[l.lineaId]; as f) {
                  <fieldset class="solo-escritorio">
                    <legend>No cobrar (hasta {{ numero(l.aCobrar) }})</legend>
                    <div class="rejilla">
                      <div class="campo-nativo">
                        <label [for]="'nc-cantidad-' + l.lineaId">Cantidad</label>
                        <input
                          [id]="'nc-cantidad-' + l.lineaId"
                          data-cantidad
                          inputmode="decimal"
                          [value]="f.cantidad"
                          [disabled]="envio.ocupado()"
                          (input)="capturar(l.lineaId, { cantidad: $any($event.target).value })"
                        />
                      </div>
                      <div class="campo-nativo">
                        <label [for]="'nc-clase-' + l.lineaId">Clasificación</label>
                        <select
                          [id]="'nc-clase-' + l.lineaId"
                          data-clasificacion
                          [disabled]="envio.ocupado()"
                          (change)="
                            capturar(l.lineaId, { clasificacion: $any($event.target).value })
                          "
                        >
                          <option value="">Elija</option>
                          @for (c of clasificaciones; track c.valor) {
                            <option [value]="c.valor" [selected]="f.clasificacion === c.valor">
                              {{ c.etiqueta }}
                            </option>
                          }
                        </select>
                      </div>
                      <div class="campo-nativo">
                        <label [for]="'nc-motivo-' + l.lineaId">Motivo</label>
                        <input
                          [id]="'nc-motivo-' + l.lineaId"
                          data-motivo
                          maxlength="300"
                          [value]="f.motivo"
                          [disabled]="envio.ocupado()"
                          (input)="capturar(l.lineaId, { motivo: $any($event.target).value })"
                        />
                      </div>
                    </div>
                    <button
                      uiBoton
                      type="button"
                      data-cobrar-todo
                      [disabled]="envio.ocupado()"
                      (click)="quitar(l.lineaId)"
                    >
                      Sí cobrar
                    </button>
                  </fieldset>
                } @else {
                  <button
                    uiBoton
                    type="button"
                    class="grande solo-escritorio"
                    data-no-cobrar
                    [disabled]="envio.ocupado()"
                    (click)="capturar(l.lineaId, {})"
                  >
                    No cobrar…
                  </button>
                }
              }
            </li>
          } @empty {
            <li>No hay líneas que cobrar.</li>
          }
        </ul>

        @if (nuevoTotal()) {
          <ui-aviso tono="advertencia" data-nuevo-total>Revisa el nuevo total.</ui-aviso>
        }
        @if (verImportes()) {
          @if (totales(); as t) {
            <dl class="totales" data-totales>
              <dt>Subtotal</dt>
              <dd>{{ importe(t.subtotal) }}</dd>
              <dt>Impuestos</dt>
              <dd>{{ importe(t.impuestos) }}</dd>
              <dt>Total</dt>
              <dd class="total" data-total>{{ importe(t.total) }}</dd>
              @if (!nuevoCalculo() && d.porPagar !== undefined) {
                <dt>Por pagar</dt>
                <dd data-por-pagar>{{ importe(d.porPagar) }}</dd>
              }
            </dl>
          }
          @if (!nuevoCalculo() && d.anticipos?.length) {
            <h3>Anticipos</h3>
            <ul class="lista" data-anticipos>
              @for (a of d.anticipos; track a.anticipoId) {
                <li>
                  {{ a.folio }}: saldo {{ importe(a.saldo) }}, se aplica {{ importe(a.aAplicar) }}
                  @if (sobra(a.saldo, a.aAplicar)) {
                    <ui-insignia tono="advertencia" texto="Queda saldo: se devuelve por caja" />
                  }
                </li>
              }
            </ul>
          }
        }

        <div class="solo-escritorio paso">
          @if (errorCaptura(); as e) {
            <p class="error-campo" role="alert" data-error-captura>{{ e }}</p>
          }
          @if (esperandoAutorizacion()) {
            <ui-aviso tono="advertencia" data-esperando-autorizacion>
              Esperando autorización. Cuando esté resuelta, vuelva a cerrar.
            </ui-aviso>
          }
          @if (!puedeCerrar()) {
            <p data-sin-permiso>Quien puede cerrar la orden es otra persona.</p>
          } @else if (totalEsperado() === null) {
            <p data-sin-total>Hay cobro: para cerrar se necesita ver los importes.</p>
          } @else {
            @if (hayCapturas() && !nuevoCalculo()) {
              <p data-pide-autorizacion>
                Lo no cobrado pide autorización. Si el total cambia, se enseña antes de cerrar.
              </p>
            }
            <div class="acciones">
              <button
                uiBoton
                type="button"
                variante="primario"
                class="grande"
                data-cerrar
                [disabled]="envio.bloqueado() || releyendo() || !d.cumple"
                (click)="cerrar()"
              >
                {{ etiquetaDeCierre() }}
              </button>
            </div>
          }
        </div>
      } @else if (releyendo()) {
        <p data-cargando>Cargando las condiciones…</p>
      }
      @if (!cerrada()) {
        <button
          uiBoton
          type="button"
          data-actualizar
          [disabled]="releyendo() || envio.ocupado()"
          (click)="cargar()"
        >
          Actualizar
        </button>
      }
    </div>
  `,
  styleUrls: ['./estilos.css', './ficha.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CierreDeLaOrden {
  readonly orden = input.required<OrdenDetalle>();
  readonly cambiada = output<number | null>();
  readonly ir = output<DestinoDeCierre>();

  private readonly api = inject(CierreServicio);
  private readonly surtido = inject(SurtidoServicio);
  private readonly actividadesApi = inject(ActividadesServicio);
  private readonly sesion = inject(SesionServicio);
  readonly envio = new EnvioDeOrden();
  private readonly cierreId = new IdDeCaptura();

  protected readonly mensajePorConfirmar = MENSAJE_POR_CONFIRMAR;
  protected readonly clasificaciones = CLASIFICACIONES;
  protected readonly numero = formatearCantidad;
  protected readonly anticipoPorDevolver = 'tal.cierre.anticipo_por_devolver';

  protected readonly datos = signal<CondicionesDeCierre | null>(null);
  protected readonly releyendo = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly errorDeLectura = signal<string | null>(null);
  protected readonly errorCaptura = signal<string | null>(null);
  protected readonly esperandoAutorizacion = signal(false);
  protected readonly nuevoTotal = signal(false);
  /** El total con lo no cobrado, tal como lo mandó el servidor en el 422; se descarta al cambiar la captura. */
  protected readonly nuevoCalculo = signal<TotalesDeCierre | null>(null);
  protected readonly capturas = signal<Readonly<Record<string, Captura>>>({});
  protected readonly cerrada = signal<OrdenCerrada | null>(null);
  private readonly lineasDeOrden = signal<readonly LineaDeOrden[]>([]);
  private readonly nombresDeActividad = signal<Readonly<Record<string, string>>>({});
  private consulta = 0;
  private versionLeida: number | null = null;

  protected readonly verImportes = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_TAL.importes),
  );
  protected readonly puedeCerrar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_TAL.cerrar),
  );
  protected readonly hayCapturas = computed(() => Object.keys(this.capturas()).length > 0);
  protected readonly totales = computed(() => this.nuevoCalculo() ?? this.datos()?.documento);
  /**
   * El total que se mostró; `null` si no se puede saber (sin permiso de importes y con algo que cobrar). Sin nada que
   * cobrar es cero.
   */
  protected readonly totalEsperado = computed<number | null>(() => {
    const d = this.datos();
    if (!d) return null;
    if (this.verImportes()) return this.totales()?.total ?? null;
    return d.lineas.some((l) => l.aCobrar > 0) ? null : 0;
  });
  protected readonly etiquetaDeCierre = computed(() => {
    const total = this.totalEsperado() ?? 0;
    if (this.hayCapturas() && !this.nuevoCalculo()) return 'Cerrar con lo no cobrado';
    return total > 0
      ? `Cerrar y generar documento por ${formatearImporte(total)}`
      : 'Cerrar sin cobro';
  });

  constructor() {
    effect(() => {
      const version = this.orden().version;
      untracked(() => {
        if (this.cerrada() || this.envio.ocupado() || version === this.versionLeida) return;
        this.versionLeida = version;
        void this.cargar();
      });
    });
  }

  /** El documento que generó el cierre se canceló: se quita el resultado y se leen de nuevo las condiciones. */
  reabrir(): void {
    if (!this.cerrada()) return;
    this.cerrada.set(null);
    this.capturas.set({});
    this.descartarCalculo();
    this.error.set(null);
    this.versionLeida = this.orden().version;
    void this.cargar();
  }

  async cargar(): Promise<void> {
    const mia = ++this.consulta;
    const ordenId = this.orden().id;
    this.releyendo.set(true);
    this.errorDeLectura.set(null);
    const r = await this.api.condiciones(ordenId);
    if (mia !== this.consulta) return;
    if (!r.ok) {
      this.releyendo.set(false);
      this.versionLeida = null;
      this.errorDeLectura.set(r.error.mensaje);
      return;
    }
    const nombres = await this.surtido.lineas(ordenId);
    if (mia !== this.consulta) return;
    if (nombres.ok) this.lineasDeOrden.set(nombres.valor.elementos);
    if (r.valor.condiciones.some((c) => !c.cumple && c.actividades?.length)) {
      const a = await this.actividadesApi.actividades(ordenId);
      if (mia !== this.consulta) return;
      if (a.ok)
        this.nombresDeActividad.set(
          Object.fromEntries(a.valor.elementos.map((x) => [x.id, x.descripcion])),
        );
    }
    this.datos.set(r.valor);
    this.releyendo.set(false);
    if (r.valor.version > this.orden().version) {
      this.versionLeida = r.valor.version;
      this.cambiada.emit(r.valor.version);
    }
  }

  protected importe(n: number | undefined): string {
    return n === undefined ? '' : formatearImporte(n);
  }

  protected sobra(saldo: number, aAplicar: number): boolean {
    return esMayor(saldo, aAplicar);
  }

  protected nombre(lineaId: string): string {
    const l = this.lineasDeOrden().find((x) => x.lineaId === lineaId);
    return l ? `${l.codigo} · ${l.descripcion}` : 'Línea de la orden';
  }

  protected texto(c: CondicionDeCierre): string {
    const t = TEXTOS[c.condicion];
    return t ? (c.cumple ? t.cumple : t.falla) : c.condicion;
  }

  protected detalle(c: CondicionDeCierre): string {
    if (c.codigo) return MENSAJES_CIERRE[c.codigo] ?? c.codigo;
    if (c.ronda) return `La ronda ${c.ronda} no pasó.`;
    if (c.lineas?.length) return c.lineas.map((id) => this.nombre(id)).join(', ');
    if (c.actividades?.length)
      return c.actividades.map((id) => this.nombresDeActividad()[id] ?? 'Actividad').join(', ');
    return '';
  }

  protected destino(c: CondicionDeCierre): { destino: DestinoDeCierre; etiqueta: string } | null {
    const acciones = this.orden().acciones;
    switch (c.condicion) {
      case 'actividades-abiertas':
        return acciones.includes('asignar')
          ? { destino: 'asignar', etiqueta: 'Ir a la actividad' }
          : null;
      case 'calidad-sin-aprobar':
        return acciones.includes('registrarCalidad')
          ? { destino: 'calidad', etiqueta: 'Ir a calidad' }
          : null;
      case 'complementario-pendiente':
        return this.verImportes()
          ? { destino: 'presupuesto', etiqueta: 'Ir al presupuesto' }
          : null;
      case 'lineas-sin-resolver': {
        const propuesta = this.lineasDeOrden().some(
          (l) => c.lineas?.includes(l.lineaId) && l.estado === 'propuesta',
        );
        return propuesta && this.verImportes()
          ? { destino: 'presupuesto', etiqueta: 'Ir al presupuesto' }
          : { destino: 'trabajo', etiqueta: 'Ir a las refacciones' };
      }
      case 'reservas-vivas':
      case 'consumo-sin-clasificar':
        return { destino: 'trabajo', etiqueta: 'Ir a las refacciones' };
      default:
        return null;
    }
  }

  protected admiteNoCobrar(l: LineaDeCierre): boolean {
    return (
      this.puedeCerrar() && l.tipo === 'refaccion' && l.estado === 'realizada' && l.aCobrar > 0
    );
  }

  protected capturar(lineaId: string, cambio: Partial<Captura>): void {
    const vacia: Captura = { cantidad: '', clasificacion: '', motivo: '' };
    this.capturas.update((c) => ({ ...c, [lineaId]: { ...(c[lineaId] ?? vacia), ...cambio } }));
    this.descartarCalculo();
  }

  protected quitar(lineaId: string): void {
    this.capturas.update((c) =>
      Object.fromEntries(Object.entries(c).filter(([id]) => id !== lineaId)),
    );
    this.descartarCalculo();
  }

  private descartarCalculo(): void {
    this.nuevoCalculo.set(null);
    this.nuevoTotal.set(false);
    this.esperandoAutorizacion.set(false);
    this.errorCaptura.set(null);
  }

  /** Las capturas como las espera el servidor, o el primer error. */
  private consumos(): { consumos: ConsumoNoCobrado[] } | { error: string } {
    const consumos: ConsumoNoCobrado[] = [];
    for (const l of this.datos()?.lineas ?? []) {
      const f = this.capturas()[l.lineaId];
      if (!f) continue;
      const nombre = this.nombre(l.lineaId);
      const n = leerDecimal(f.cantidad);
      if (n === null || n <= 0)
        return { error: `${nombre}: escriba una cantidad mayor que cero, con punto decimal.` };
      if (esMayor(n, l.aCobrar))
        return { error: `${nombre}: no pasa de ${formatearCantidad(l.aCobrar)} (BR-TAL-021).` };
      if (!f.clasificacion) return { error: `${nombre}: elija la clasificación.` };
      if (!f.motivo.trim()) return { error: `${nombre}: escriba el motivo.` };
      consumos.push({
        lineaId: l.lineaId,
        cantidad: n,
        clasificacion: f.clasificacion,
        motivo: f.motivo.trim(),
      });
    }
    return { consumos };
  }

  protected cerrar(): void {
    const total = this.totalEsperado();
    if (this.envio.bloqueado() || this.releyendo() || total === null || !this.datos()?.cumple)
      return;
    const c = this.consumos();
    if ('error' in c) return this.errorCaptura.set(c.error);
    const ordenId = this.orden().id;
    const captura = {
      consumosNoCobrados: c.consumos,
      totalEsperado: total,
      version: this.orden().version,
    };
    const cuerpo: CerrarOrden = {
      cierreId: this.cierreId.de([ordenId, captura]),
      ...captura,
    };
    this.error.set(null);
    this.errorCaptura.set(null);
    this.nuevoTotal.set(false);
    this.esperandoAutorizacion.set(false);
    void this.envio.enviar(
      (k) => this.api.cerrar(ordenId, cuerpo, k),
      async (r) => {
        if (r.ok) {
          this.cierreId.olvidar();
          this.cerrada.set(r.valor);
          this.cambiada.emit(r.valor.version);
          return;
        }
        const e = r.error;
        if (e.clase === 'autorizacion') return this.esperandoAutorizacion.set(true);
        if (e.codigo === 'ven.calculo.desactualizado') {
          await this.cargar();
          this.nuevoTotal.set(true);
          if (cuerpo.consumosNoCobrados.length && this.verImportes()) {
            // Sin cálculo en la respuesta no queda nada que cobrar.
            const x = e.cuerpo?.['calculo'] as { totales: TotalesDeCierre } | null | undefined;
            this.nuevoCalculo.set(x?.totales ?? { subtotal: 0, impuestos: 0, total: 0 });
          }
          return;
        }
        this.error.set(e.mensaje);
        if (esConflicto(e)) this.cambiada.emit(null);
        if (esConflicto(e) || e.codigo === 'BR-TAL-011' || e.codigo === 'BR-TAL-021')
          await this.cargar();
      },
    );
  }
}
