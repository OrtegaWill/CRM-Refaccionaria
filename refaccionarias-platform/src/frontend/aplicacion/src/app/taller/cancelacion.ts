import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  output,
  signal,
} from '@angular/core';
import { esMayor, formatearCantidad, leerDecimal } from '@nucleo/comun/decimal';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { tienePermiso } from '@nucleo/sesion/permisos';
import type { OrdenDetalle } from '@nucleo/taller';
import { Aviso, Boton } from '@ui';
import { EnvioDeOrden, MENSAJE_POR_CONFIRMAR, esConflicto } from './envio-tal';
import { CLASIFICACIONES } from './etiquetas';
import { PERMISOS_TAL } from './permisos';
import { PresupuestoServicio } from './presupuesto.servicio';
import { leerRefacciones } from './refacciones-lectura';
import { SurtidoServicio } from './surtido.servicio';
import type { Clasificacion, LineaSinClasificar } from './surtido.tipos';

export const MOTIVO_DE_CANCELACION = { minimo: 5, maximo: 300 } as const;

export type ModoDeCancelacion = 'cancelar' | 'clasificar';

interface Fila {
  readonly lineaId: string;
  readonly codigo: string;
  readonly maximo: number;
  readonly cantidad: string;
  readonly clasificacion: '' | Clasificacion;
  readonly motivo: string;
}

/**
 * Cancelar la orden (SPEC-TAL-004 §6.1 punto 9). Con refacciones entregadas sin devolver ni clasificar el servidor no
 * cancela (BR-TAL-017): aquí se enseñan y se clasifica lo que no puede regresar; después se vuelve a pedir la
 * cancelación. No muestra importes.
 */
@Component({
  selector: 'app-taller-cancelacion',
  imports: [Aviso, Boton],
  template: `
    <div class="tarjeta" role="group" aria-label="Cancelar la orden">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-cancelacion>{{ e }}</ui-aviso>
      }
      @if (envio.porConfirmar()) {
        <ui-aviso tono="advertencia" data-por-confirmar>
          {{ mensajePorConfirmar }}
          <button uiBoton type="button" data-repetir-envio (click)="envio.reintentar()">
            Repetir envío
          </button>
        </ui-aviso>
      }
      @if (hecho(); as h) {
        <ui-aviso tono="correcto" data-hecho>{{ h }}</ui-aviso>
      }

      @if (vista() === 'cancelar') {
        <form class="paso" data-formulario-cancelacion (submit)="cancelar($event)">
          <h3>Cancelar la orden {{ orden().folio }}</h3>
          <p>Se sueltan las reservas. Lo entregado se devuelve o se clasifica antes.</p>
          @if (sinClasificar(); as ls) {
            <ui-aviso tono="advertencia" data-sin-clasificar>
              <ul class="lista">
                @for (l of ls; track l.lineaId) {
                  <li>
                    {{ l.codigo }}: entregada {{ numero(l.consumida) }}, sin clasificar
                    {{ numero(l.sinClasificar) }}
                  </li>
                }
              </ul>
              Devuelva las piezas en «Refacciones» o clasifique las que no puedan regresar.
              <button uiBoton type="button" data-clasificar (click)="clasificarPendientes(ls)">
                Clasificar lo que no regresa
              </button>
            </ui-aviso>
          }
          @if (folios(); as f) {
            <p data-anticipos>Anticipos con saldo: {{ f.join(', ') }}.</p>
          }
          <div class="campo-nativo">
            <label for="cancelacion-motivo">Motivo de la cancelación</label>
            <textarea
              id="cancelacion-motivo"
              data-motivo
              [maxLength]="motivoMaximo"
              [value]="motivo()"
              (input)="motivo.set($any($event.target).value)"
            ></textarea>
          </div>
          @if (errorCaptura(); as e) {
            <p class="error-campo" role="alert" data-error-captura>{{ e }}</p>
          }
          <div class="acciones">
            <button
              uiBoton
              type="submit"
              variante="destructivo"
              class="grande"
              data-confirmar-cancelacion
              [disabled]="envio.ocupado()"
            >
              Cancelar la orden
            </button>
            <button
              uiBoton
              type="button"
              data-cerrar-cancelacion
              [disabled]="envio.ocupado()"
              (click)="cerrar.emit()"
            >
              No cancelar
            </button>
          </div>
        </form>
      } @else {
        <form class="paso" data-formulario-clasificacion (submit)="clasificar($event)">
          <h3>Refacciones que no regresan</h3>
          <p>No mueve inventario: la pieza ya salió. Pide autorización.</p>
          @if (filas(); as fs) {
            @for (f of fs; track f.lineaId; let i = $index) {
              <fieldset [attr.data-fila]="f.lineaId">
                <legend>{{ f.codigo }} (hasta {{ numero(f.maximo) }})</legend>
                <div class="campo-nativo">
                  <label [for]="'clasificacion-' + i">Clasificación</label>
                  <select
                    [id]="'clasificacion-' + i"
                    data-clasificacion
                    (change)="cambiar(i, { clasificacion: $any($event.target).value })"
                  >
                    <option value="">Dejar sin clasificar</option>
                    @for (c of clasificaciones; track c.valor) {
                      <option [value]="c.valor" [selected]="f.clasificacion === c.valor">
                        {{ c.etiqueta }}
                      </option>
                    }
                  </select>
                </div>
                <div class="campo-nativo">
                  <label [for]="'cantidad-' + i">Cantidad</label>
                  <input
                    [id]="'cantidad-' + i"
                    data-cantidad
                    inputmode="decimal"
                    [value]="f.cantidad"
                    (input)="cambiar(i, { cantidad: $any($event.target).value })"
                  />
                </div>
                <div class="campo-nativo">
                  <label [for]="'motivo-' + i">Motivo</label>
                  <input
                    [id]="'motivo-' + i"
                    data-motivo-linea
                    maxlength="300"
                    [value]="f.motivo"
                    (input)="cambiar(i, { motivo: $any($event.target).value })"
                  />
                </div>
              </fieldset>
            } @empty {
              <p data-sin-consumo>No hay refacciones entregadas que clasificar.</p>
            }
          } @else {
            <p data-cargando>Cargando las refacciones…</p>
          }
          @if (errorCaptura(); as e) {
            <p class="error-campo" role="alert" data-error-captura>{{ e }}</p>
          }
          <div class="acciones">
            <button
              uiBoton
              type="submit"
              variante="primario"
              class="grande"
              data-confirmar-clasificacion
              [disabled]="envio.ocupado() || !filas()?.length"
            >
              Clasificar
            </button>
            <button
              uiBoton
              type="button"
              data-cerrar-cancelacion
              [disabled]="envio.ocupado()"
              (click)="cerrar.emit()"
            >
              Cerrar
            </button>
          </div>
        </form>
      }
    </div>
  `,
  styleUrls: ['./estilos.css', './ficha.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CancelacionDeLaOrden {
  readonly orden = input.required<OrdenDetalle>();
  readonly modo = input<ModoDeCancelacion>('cancelar');
  readonly cancelada = output<OrdenDetalle>();
  readonly cambiada = output<number | null>();
  readonly cerrar = output<void>();

  private readonly api = inject(SurtidoServicio);
  private readonly presupuestos = inject(PresupuestoServicio);
  private readonly sesion = inject(SesionServicio);
  readonly envio = new EnvioDeOrden();

  protected readonly mensajePorConfirmar = MENSAJE_POR_CONFIRMAR;
  protected readonly motivoMaximo = MOTIVO_DE_CANCELACION.maximo;
  protected readonly clasificaciones = CLASIFICACIONES;
  protected readonly numero = formatearCantidad;

  protected readonly vista = linkedSignal<ModoDeCancelacion>(() => this.modo());
  protected readonly motivo = signal('');
  protected readonly filas = signal<readonly Fila[] | null>(null);
  protected readonly sinClasificar = signal<readonly LineaSinClasificar[] | null>(null);
  protected readonly folios = signal<readonly string[] | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly errorCaptura = signal<string | null>(null);
  protected readonly hecho = signal<string | null>(null);

  private readonly soloClasificar = computed(() => this.modo() === 'clasificar');

  constructor() {
    queueMicrotask(() => {
      if (this.soloClasificar()) void this.leerConsumidas();
    });
  }

  private async leerConsumidas(): Promise<void> {
    const r = await leerRefacciones(this.presupuestos, this.api, this.orden().id, {
      importes: tienePermiso(this.sesion.permisos(), PERMISOS_TAL.importes),
      entregar: tienePermiso(this.sesion.permisos(), PERMISOS_TAL.entregarRefaccion),
    });
    if (r.tipo === 'error') return this.error.set(r.mensaje);
    if (r.tipo === 'sin-fuente')
      return this.error.set('Su usuario no puede ver las refacciones de esta orden.');
    this.filas.set(
      r.lineas
        .filter((l) => l.consumida > 0)
        .map((l) => this.fila(l.lineaId, l.codigo, l.consumida)),
    );
  }

  private fila(lineaId: string, codigo: string, maximo: number): Fila {
    return { lineaId, codigo, maximo, cantidad: String(maximo), clasificacion: '', motivo: '' };
  }

  protected clasificarPendientes(lineas: readonly LineaSinClasificar[]): void {
    this.filas.set(lineas.map((l) => this.fila(l.lineaId, l.codigo, l.sinClasificar)));
    this.errorCaptura.set(null);
    this.error.set(null);
    this.hecho.set(null);
    this.vista.set('clasificar');
  }

  protected cambiar(i: number, cambio: Partial<Fila>): void {
    this.filas.update((fs) => fs!.map((f, j) => (j === i ? { ...f, ...cambio } : f)));
  }

  protected cancelar(evento: Event): void {
    evento.preventDefault();
    if (this.envio.ocupado()) return;
    const motivo = this.motivo().trim();
    const falta =
      motivo.length < MOTIVO_DE_CANCELACION.minimo
        ? `Escriba el motivo, de ${MOTIVO_DE_CANCELACION.minimo} a ${MOTIVO_DE_CANCELACION.maximo} caracteres.`
        : null;
    this.errorCaptura.set(falta);
    if (falta) return;
    const ordenId = this.orden().id;
    const cuerpo = { motivo, version: this.orden().version };
    this.error.set(null);
    this.hecho.set(null);
    this.folios.set(null);
    this.sinClasificar.set(null);
    void this.envio.enviar(
      (k) => this.api.cancelar(ordenId, cuerpo, k),
      (r) => {
        if (r.ok) {
          this.cancelada.emit(r.valor);
          return;
        }
        this.error.set(r.error.mensaje);
        const x = r.error.cuerpo ?? {};
        if (r.error.codigo === 'BR-TAL-017' && Array.isArray(x['lineas']))
          this.sinClasificar.set(x['lineas'] as LineaSinClasificar[]);
        if (r.error.codigo === 'tal.orden.anticipo_pendiente' && Array.isArray(x['folios']))
          this.folios.set(x['folios'] as string[]);
        if (esConflicto(r.error)) this.cambiada.emit(null);
      },
    );
  }

  protected clasificar(evento: Event): void {
    evento.preventDefault();
    const filas = this.filas();
    if (!filas || this.envio.ocupado()) return;
    const elegidas = filas.filter((f) => f.clasificacion);
    let falta: string | null = elegidas.length ? null : 'Clasifique al menos una refacción.';
    for (const f of elegidas) {
      const n = leerDecimal(f.cantidad);
      if (n === null || n <= 0)
        falta = `${f.codigo}: escriba una cantidad mayor que cero, con punto decimal.`;
      else if (esMayor(n, f.maximo))
        falta = `${f.codigo}: no pasa de ${formatearCantidad(f.maximo)} (BR-TAL-021).`;
      else if (!f.motivo.trim()) falta = `${f.codigo}: escriba el motivo.`;
    }
    this.errorCaptura.set(falta);
    if (falta) return;
    const ordenId = this.orden().id;
    const cuerpo = {
      consumos: elegidas.map((f) => ({
        lineaId: f.lineaId,
        cantidad: leerDecimal(f.cantidad)!,
        clasificacion: f.clasificacion as Clasificacion,
        motivo: f.motivo.trim(),
      })),
      version: this.orden().version,
    };
    this.error.set(null);
    void this.envio.enviar(
      (k) => this.api.clasificarConsumo(ordenId, cuerpo, k),
      (r) => {
        if (r.ok) {
          this.cambiada.emit(r.valor.version);
          this.sinClasificar.set(null);
          this.filas.set(null);
          this.hecho.set('Consumo clasificado. Pida de nuevo la cancelación.');
          this.vista.set('cancelar');
          return;
        }
        this.error.set(r.error.mensaje);
        if (esConflicto(r.error)) this.cambiada.emit(null);
      },
    );
  }
}
