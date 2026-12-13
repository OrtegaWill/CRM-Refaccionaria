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
import { Aviso, Boton } from '@ui';
import { CierreServicio } from './cierre.servicio';
import type {
  CobroComplementario,
  ComplementarioGenerado,
  LineaDeCierre,
  TotalesDeCierre,
} from './cierre.tipos';
import { EnvioDeOrden, IdDeCaptura, MENSAJE_POR_CONFIRMAR, esConflicto } from './envio-tal';
import { PERMISOS_TAL } from './permisos';
import { SurtidoServicio } from './surtido.servicio';
import type { LineaDeOrden } from './surtido.tipos';

interface Linea {
  readonly lineaId: string;
  /** Lo consumido y no cobrado; quien decide es el servidor. */
  readonly maximo: number;
}

const pendiente = (l: LineaDeCierre): number =>
  esMayor(l.noCobrada, l.consumida) ? l.consumida : l.noCobrada;

/**
 * Cobro complementario (SPEC-TAL-004 §6.1 punto 6, «Después del cierre»; DEC-266). La pantalla no calcula importes y no
 * hay consulta previa del total: «Calcular total» envía la captura con `totalEsperado` 0 y el servidor contesta, sin
 * escribir, `ven.calculo.desactualizado` con su cálculo. Ese total se enseña y es el único que se envía al cobrar; si
 * cambia, se vuelve a enseñar y nunca se reenvía solo. Siempre pide autorización (428).
 */
@Component({
  selector: 'app-taller-complementario',
  imports: [Aviso, Boton],
  template: `
    <div class="paso" role="group" aria-label="Cobro complementario">
      <h3>Cobro complementario</h3>
      @if (errorDeLectura(); as e) {
        <ui-aviso tono="peligro" data-error-lectura>{{ e }}</ui-aviso>
      }
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-complementario>{{ e }}</ui-aviso>
      }
      @if (principalCancelado() && puedeCobrar()) {
        <button
          uiBoton
          type="button"
          class="grande solo-escritorio"
          data-volver-a-cerrar
          [disabled]="envio.ocupado()"
          (click)="volverACerrar.emit()"
        >
          Volver a cerrar
        </button>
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

      @if (generado(); as g) {
        <ui-aviso tono="correcto" data-generado
          >Documento {{ g.documento.folio }} generado.</ui-aviso
        >
        @if (verImportes() && g.documento.total !== undefined) {
          <dl class="totales" data-resultado-importes>
            <dt>Total</dt>
            <dd class="total">{{ importe(g.documento.total) }}</dd>
            <dt>Saldo por pagar</dt>
            <dd>{{ importe(g.documento.saldoPorPagar) }}</dd>
          </dl>
        }
        @if (g.advertencias.includes(anticipoPorDevolver)) {
          <ui-aviso tono="advertencia" data-anticipo-devolver>
            Queda anticipo con saldo: se devuelve por caja.
          </ui-aviso>
        }
      } @else if (lineas(); as ls) {
        @if (!ls.length) {
          <p data-sin-consumo>No hay consumo sin cobrar.</p>
        } @else if (!puedeCobrar()) {
          <p data-sin-permiso>Quien puede hacer este cobro es otra persona.</p>
        } @else if (!verImportes()) {
          <p data-sin-total>Para hacer este cobro se necesita ver los importes.</p>
        } @else {
          <div class="solo-escritorio paso">
            <ul class="lista tarjetas" data-lineas>
              @for (l of ls; track l.lineaId) {
                <li class="tarjeta" [attr.data-linea]="l.lineaId">
                  <div class="campo-nativo">
                    <label [for]="'co-cantidad-' + l.lineaId">
                      {{ nombre(l.lineaId) }}: cantidad a cobrar (hasta {{ numero(l.maximo) }})
                    </label>
                    <input
                      [id]="'co-cantidad-' + l.lineaId"
                      data-cantidad
                      inputmode="decimal"
                      [value]="capturas()[l.lineaId] ?? ''"
                      [disabled]="envio.ocupado()"
                      (input)="capturar(l.lineaId, $any($event.target).value)"
                    />
                  </div>
                </li>
              }
            </ul>
            @if (errorCaptura(); as e) {
              <p class="error-campo" role="alert" data-error-captura>{{ e }}</p>
            }
            @if (nuevoTotal()) {
              <ui-aviso tono="advertencia" data-nuevo-total>Revisa el nuevo total.</ui-aviso>
            }
            @if (totales(); as t) {
              <dl class="totales" data-totales>
                <dt>Subtotal</dt>
                <dd>{{ importe(t.subtotal) }}</dd>
                <dt>Impuestos</dt>
                <dd>{{ importe(t.impuestos) }}</dd>
                <dt>Total</dt>
                <dd class="total" data-total>{{ importe(t.total) }}</dd>
              </dl>
            }
            @if (esperandoAutorizacion()) {
              <ui-aviso tono="advertencia" data-esperando-autorizacion>
                Esperando autorización. Cuando esté resuelta, vuelva a cobrar.
              </ui-aviso>
            }
            @if (!sinImporte()) {
              <p>Este cobro siempre pide autorización.</p>
              <div class="acciones">
                @if (totales(); as t) {
                  <button
                    uiBoton
                    type="button"
                    variante="primario"
                    class="grande"
                    data-cobrar
                    [disabled]="envio.bloqueado() || releyendo()"
                    (click)="enviar(t.total)"
                  >
                    Cobrar {{ importe(t.total) }}
                  </button>
                } @else {
                  <button
                    uiBoton
                    type="button"
                    variante="primario"
                    class="grande"
                    data-calcular
                    [disabled]="envio.bloqueado() || releyendo()"
                    (click)="enviar(null)"
                  >
                    Calcular total
                  </button>
                }
              </div>
            }
          </div>
        }
      } @else if (releyendo()) {
        <p data-cargando>Cargando lo consumido…</p>
      }
      @if (!generado()) {
        <button
          uiBoton
          type="button"
          data-actualizar-complementario
          [disabled]="releyendo() || envio.ocupado()"
          (click)="cargar()"
        >
          Actualizar lo consumido
        </button>
      }
    </div>
  `,
  styleUrls: ['./estilos.css', './ficha.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ComplementarioDeLaOrden {
  readonly orden = input.required<OrdenDetalle>();
  readonly cambiada = output<number | null>();
  readonly volverACerrar = output<void>();

  private readonly api = inject(CierreServicio);
  private readonly surtido = inject(SurtidoServicio);
  private readonly sesion = inject(SesionServicio);
  readonly envio = new EnvioDeOrden();
  private readonly cierreId = new IdDeCaptura();

  protected readonly mensajePorConfirmar = MENSAJE_POR_CONFIRMAR;
  protected readonly numero = formatearCantidad;
  protected readonly anticipoPorDevolver = 'tal.cierre.anticipo_por_devolver';

  protected readonly lineas = signal<readonly Linea[] | null>(null);
  protected readonly releyendo = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly errorDeLectura = signal<string | null>(null);
  protected readonly errorCaptura = signal<string | null>(null);
  protected readonly principalCancelado = signal(false);
  protected readonly esperandoAutorizacion = signal(false);
  protected readonly nuevoTotal = signal(false);
  /** Lo capturado no tiene importe: no se ofrece cobrar ni volver a calcular hasta que cambie. */
  protected readonly sinImporte = signal(false);
  /** El cálculo del servidor para la captura actual; se descarta al cambiarla o al releer. */
  protected readonly totales = signal<TotalesDeCierre | null>(null);
  protected readonly capturas = signal<Readonly<Record<string, string>>>({});
  protected readonly generado = signal<ComplementarioGenerado | null>(null);
  private readonly lineasDeOrden = signal<readonly LineaDeOrden[]>([]);
  private consulta = 0;
  private versionLeida: number | null = null;

  protected readonly verImportes = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_TAL.importes),
  );
  protected readonly puedeCobrar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_TAL.cerrar),
  );

  constructor() {
    effect(() => {
      const version = this.orden().version;
      untracked(() => {
        if (this.generado() || this.envio.ocupado() || version === this.versionLeida) return;
        this.versionLeida = version;
        // Tras el nuevo cierre cambia la versión y el aviso del principal cancelado ya no vale.
        if (this.principalCancelado()) {
          this.error.set(null);
          this.principalCancelado.set(false);
        }
        void this.cargar();
      });
    });
  }

  async cargar(): Promise<void> {
    const mia = ++this.consulta;
    const ordenId = this.orden().id;
    this.releyendo.set(true);
    this.errorDeLectura.set(null);
    this.descartarTotal();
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
    this.lineas.set(
      r.valor.lineas
        .filter((l) => l.tipo === 'refaccion' && l.estado === 'realizada' && pendiente(l) > 0)
        .map((l) => ({ lineaId: l.lineaId, maximo: pendiente(l) })),
    );
    this.releyendo.set(false);
    if (r.valor.version > this.orden().version) {
      this.versionLeida = r.valor.version;
      this.cambiada.emit(r.valor.version);
    }
  }

  protected importe(n: number | undefined): string {
    return n === undefined ? '' : formatearImporte(n);
  }

  protected nombre(lineaId: string): string {
    const l = this.lineasDeOrden().find((x) => x.lineaId === lineaId);
    return l ? `${l.codigo} · ${l.descripcion}` : 'Línea de la orden';
  }

  protected capturar(lineaId: string, valor: string): void {
    this.capturas.update((c) => ({ ...c, [lineaId]: valor }));
    this.descartarTotal();
  }

  private descartarTotal(): void {
    if (this.sinImporte()) {
      this.sinImporte.set(false);
      this.error.set(null);
    }
    this.totales.set(null);
    this.nuevoTotal.set(false);
    this.esperandoAutorizacion.set(false);
    this.errorCaptura.set(null);
  }

  /** Las líneas con cantidad, como las espera el servidor, o el primer error. */
  private pedidas(): { lineas: CobroComplementario['lineas'] } | { error: string } {
    const lineas: { lineaId: string; cantidad: number }[] = [];
    for (const l of this.lineas() ?? []) {
      const texto = (this.capturas()[l.lineaId] ?? '').trim();
      if (!texto) continue;
      const nombre = this.nombre(l.lineaId);
      const n = leerDecimal(texto);
      if (n === null || n <= 0)
        return { error: `${nombre}: escriba una cantidad mayor que cero, con punto decimal.` };
      if (esMayor(n, l.maximo))
        return { error: `${nombre}: no pasa de ${formatearCantidad(l.maximo)} (BR-TAL-021).` };
      lineas.push({ lineaId: l.lineaId, cantidad: n });
    }
    return lineas.length ? { lineas } : { error: 'Escriba cuánto se cobra.' };
  }

  /** `mostrado` nulo: solo se pide el total. */
  protected enviar(mostrado: number | null): void {
    if (this.envio.bloqueado() || this.releyendo()) return;
    const p = this.pedidas();
    if ('error' in p) return this.errorCaptura.set(p.error);
    const ordenId = this.orden().id;
    const captura = { lineas: p.lineas, version: this.orden().version };
    const cuerpo: CobroComplementario = {
      cierreId: this.cierreId.de([ordenId, captura]),
      lineas: captura.lineas,
      totalEsperado: mostrado ?? 0,
      version: captura.version,
    };
    this.error.set(null);
    this.errorCaptura.set(null);
    this.principalCancelado.set(false);
    this.nuevoTotal.set(false);
    this.esperandoAutorizacion.set(false);
    void this.envio.enviar(
      (k) => this.api.complementario(ordenId, cuerpo, k),
      async (r) => {
        if (r.ok) {
          this.cierreId.olvidar();
          this.generado.set(r.valor);
          this.cambiada.emit(r.valor.version);
          return;
        }
        const e = r.error;
        if (e.clase === 'autorizacion') return this.esperandoAutorizacion.set(true);
        const calculo = e.cuerpo?.['calculo'] as { totales: TotalesDeCierre } | null | undefined;
        if (e.codigo === 'ven.calculo.desactualizado' && calculo) {
          this.totales.set(calculo.totales);
          this.nuevoTotal.set(mostrado !== null);
          return;
        }
        this.totales.set(null);
        this.sinImporte.set(e.codigo === 'tal.cobro_complementario.sin_importe');
        if (esConflicto(e) || e.codigo === 'tal.cobro_complementario.excede') {
          await this.cargar();
          if (e.clase === 'version') this.cambiada.emit(null);
        }
        this.error.set(e.mensaje);
        this.principalCancelado.set(e.codigo === 'tal.cobro_complementario.principal_cancelado');
      },
    );
  }
}
