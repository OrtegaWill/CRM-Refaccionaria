import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { formatearCantidad } from '@nucleo/comun/decimal';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { formatearImporte } from '@nucleo/comun/importe';
import { VentasServicio } from '@nucleo/ventas';
import type { BuscadorDeMostrador, LineaCalculada, ResultadoDeMostrador } from '@nucleo/ventas';
import type { ErrorDeApi } from '@nucleo/pos';
import { Aviso, Boton, DATOS_SUPERPOSICION, RefSuperposicion } from '@ui';
import { Busqueda } from '@ui/pesados';

export interface DatosDeConsultaDePrecio {
  readonly buscador: BuscadorDeMostrador;
  /** El cliente del ticket: el precio que calcula el servidor puede depender de él. */
  readonly clienteId?: string;
}

interface Precio {
  readonly linea: LineaCalculada;
  readonly total: number;
  readonly moneda: string;
}

/**
 * Consulta de precio en el mostrador (`F4`, FR-POS-009 y DEC-194): busca un producto y muestra lo que calcula el servidor para
 * una pieza. Solo lee: no toca el ticket, no reserva y la pantalla no calcula ningún importe.
 */
@Component({
  selector: 'app-dialogo-precio',
  imports: [Aviso, Boton, Busqueda],
  template: `
    <div class="formulario">
      <ui-busqueda
        etiqueta="Producto a consultar"
        marcador="Código de barras, número de parte o texto"
        [(valor)]="texto"
        [retardo]="250"
        (buscar)="buscar($event)"
        (accion)="consultarPrimero($event)"
      />
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-precio>{{ e.mensaje }}</ui-aviso>
      }
      @if (sinResultados()) {
        <p class="texto" role="status">No hay resultados para ese dato.</p>
      }
      @if (resultados().length > 0) {
        <ul class="resultados">
          @for (r of resultados(); track r.conceptoId) {
            <li>
              <span
                ><code>{{ r.codigo }}</code> {{ r.nombre }}</span
              >
              <button
                uiBoton
                type="button"
                [attr.aria-label]="'Ver precio de ' + r.nombre"
                (click)="consultar(r)"
              >
                Ver precio
              </button>
            </li>
          }
        </ul>
      }
      <div aria-live="polite">
        @if (precio(); as p) {
          <p class="texto">
            <code>{{ p.linea.codigo }}</code> {{ p.linea.nombre }}
          </p>
          <dl>
            <dt>Precio de lista</dt>
            <dd>
              {{ importe(p.linea.precioLista) }}
              @if (p.linea.origenPrecio === 'sucursal') {
                <span class="origen-precio" data-origen-precio>Precio de sucursal</span>
              }
            </dd>
            @if (p.linea.descuento.porcentaje) {
              <dt>Descuento</dt>
              <dd>{{ p.linea.descuento.porcentaje }} %</dd>
            }
            <dt>Total por {{ p.linea.unidad.nombre }}, con impuestos ({{ p.moneda }})</dt>
            <dd data-precio-total>{{ importe(p.total) }}</dd>
            @if (p.linea.existencia; as x) {
              <dt>Disponible</dt>
              <dd>{{ cantidad(x.disponible) }}</dd>
            }
          </dl>
        }
      </div>
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar()">Cerrar</button>
      </div>
    </div>
  `,
  styleUrl: './estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DialogoDePrecio {
  protected readonly ref = inject<RefSuperposicion<void>>(RefSuperposicion);
  private readonly datos = inject<DatosDeConsultaDePrecio>(DATOS_SUPERPOSICION);
  private readonly api = inject(VentasServicio);

  protected readonly texto = signal('');
  protected readonly resultados = signal<readonly ResultadoDeMostrador[]>([]);
  protected readonly sinResultados = signal(false);
  protected readonly precio = signal<Precio | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly importe = formatearImporte;
  protected readonly cantidad = formatearCantidad;
  /** Solo la respuesta de lo último que se pidió se pinta. */
  private numero = 0;

  protected async buscar(q: string): Promise<void> {
    await this.pedir(q);
  }

  protected async consultarPrimero(q: string): Promise<void> {
    const primero = (await this.pedir(q))?.[0];
    if (primero) await this.consultar(primero);
  }

  protected async consultar(r: ResultadoDeMostrador): Promise<void> {
    const mio = ++this.numero;
    this.precio.set(null);
    this.error.set(null);
    const c = await this.api.calcular({
      ...(this.datos.clienteId ? { clienteId: this.datos.clienteId } : {}),
      lineas: [{ lineaId: uuidV7(), conceptoId: r.conceptoId, cantidad: 1 }],
      incluirExistencia: true,
    });
    if (mio !== this.numero) return;
    if (!c.ok) {
      this.error.set(c.error);
      return;
    }
    const linea = c.valor.lineas[0];
    if (linea) this.precio.set({ linea, total: c.valor.totales.total, moneda: c.valor.moneda });
  }

  private async pedir(q: string): Promise<readonly ResultadoDeMostrador[] | null> {
    const mio = ++this.numero;
    this.precio.set(null);
    this.error.set(null);
    this.sinResultados.set(false);
    this.resultados.set([]);
    if (!q.trim()) return null;
    const r = await this.datos.buscador.buscar(q);
    if (mio !== this.numero) return null;
    if (!r.ok) {
      this.error.set(r.error);
      return null;
    }
    this.resultados.set(r.valor.datos);
    this.sinResultados.set(r.valor.datos.length === 0);
    return r.valor.datos;
  }
}
