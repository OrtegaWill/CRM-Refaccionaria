import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { esMayor } from '@nucleo/comun/decimal';
import { MENSAJE_COMA, leerImporte } from '@nucleo/comun/importe';
import { ENTORNO } from '@nucleo/configuracion/entorno';
import { SesionServicio, tienePermiso } from '@nucleo';
import { TallerServicio } from '@nucleo/taller';
import type { OrdenResumen } from '@nucleo/taller';
import { MENSAJES_ANTICIPO } from '@nucleo/ventas';
import {
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  Insignia,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import type { ClienteElegido } from './carrito';
import { ORIGEN_ORDEN_DE_TALLER } from './cobro-dialogo';
import { DialogoDeCliente, ResultadoDeCliente } from './dialogos-venta';

export interface AnticipoCapturado {
  readonly cliente: ClienteElegido;
  readonly importe: number;
  readonly observaciones?: string;
  /** Van juntos o no van: la orden de taller a la que se liga el anticipo. */
  readonly origenTipo?: string;
  readonly origenId?: string;
}

export interface DatosDeAnticipoRecibir {
  /** Quien abre la enciende solo si envía `origenTipo` y `origenId` al cobrar: sin eso no se ofrece buscar la orden. */
  readonly conOrdenDeTaller?: boolean;
}

const ORDENES_POR_BUSQUEDA = 20;

/**
 * Datos del anticipo antes de cobrarlo (IT-101; SPEC-VEN-003 §5.1, «Recibir»): cliente identificado, importe y, de forma
 * opcional, la orden de taller buscada por folio (IT-569; SPEC-TAL-004 §6.1, T6). Solo se ofrecen órdenes abiertas del
 * cliente elegido. El cobro y el cambio los pide después el diálogo de cobro (DEC-188).
 */
@Component({
  selector: 'app-anticipo-recibir',
  imports: [Boton, Campo, Insignia],
  template: `
    <form class="formulario" novalidate (submit)="continuar($event)">
      <p class="texto">
        Cliente:
        <strong data-cliente>{{ cliente()?.nombre ?? 'sin elegir' }}</strong>
      </p>
      <button uiBoton type="button" data-elegir-cliente (click)="elegirCliente()">
        Elegir cliente
      </button>
      @if (errorCliente(); as e) {
        <p class="error-campo" role="alert" data-error-cliente>{{ e }}</p>
      }
      <ui-campo etiqueta="Importe del anticipo" [(valor)]="texto" [error]="errorImporte()" />
      <ui-campo etiqueta="Observaciones" [(valor)]="observaciones" />
      @if (conOrden()) {
        @if (orden(); as o) {
          <p class="texto" data-orden-elegida>
            <ui-insignia tono="informacion" texto="Taller" />
            Orden <strong>{{ o.folio }}</strong> · {{ o.unidad.identificador }}
          </p>
          <button uiBoton type="button" data-quitar-orden (click)="quitarOrden()">
            Quitar la orden
          </button>
        } @else {
          <ui-campo
            etiqueta="Folio de la orden de taller (opcional)"
            [valor]="folio()"
            [error]="errorOrden()"
            (valorChange)="escribirFolio($event)"
            (keydown.enter)="buscarOrden($event)"
          />
          <button
            uiBoton
            type="button"
            data-buscar-orden
            [disabled]="buscando() || folio().trim() === ''"
            (click)="buscarOrden($event)"
          >
            {{ buscando() ? 'Buscando…' : 'Buscar orden' }}
          </button>
          @for (o of encontradas(); track o.id) {
            <button uiBoton type="button" [attr.data-orden]="o.folio" (click)="elegirOrden(o)">
              Elegir {{ o.folio }} · {{ o.unidad.identificador }}
            </button>
          }
          @if (hayMas()) {
            <p class="texto" data-hay-mas>Hay más órdenes: escribe el folio completo.</p>
          }
        }
      }
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar()">Cancelar</button>
        <button uiBoton type="submit" variante="primario" data-continuar [disabled]="!listo()">
          Continuar al cobro
        </button>
      </div>
    </form>
  `,
  styleUrl: './estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AnticipoRecibir {
  protected readonly ref = inject<RefSuperposicion<AnticipoCapturado>>(RefSuperposicion);
  private readonly superposicion = inject(SuperposicionServicio);
  protected readonly cliente = signal<ClienteElegido | null>(null);
  protected readonly errorCliente = signal<string | null>(null);
  protected readonly texto = signal('');
  protected readonly observaciones = signal('');

  private readonly taller = inject(TallerServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly tallerEncendido = inject(ENTORNO).banderas?.taller === true;
  private readonly datos = inject(DATOS_SUPERPOSICION, {
    optional: true,
  }) as DatosDeAnticipoRecibir | null;
  protected readonly conOrden = computed(
    () =>
      this.datos?.conOrdenDeTaller === true &&
      this.tallerEncendido &&
      tienePermiso(this.sesion.permisos(), 'tal.orden.consultar'),
  );
  protected readonly folio = signal('');
  protected readonly orden = signal<OrdenResumen | null>(null);
  protected readonly encontradas = signal<readonly OrdenResumen[]>([]);
  protected readonly hayMas = signal(false);
  protected readonly buscando = signal(false);
  protected readonly errorOrden = signal<string | null>(null);
  /** Cambia con el cliente o el folio: la respuesta de una búsqueda anterior ya no vale. */
  private busqueda = 0;

  private readonly importe = computed(() => {
    const n = leerImporte(this.texto());
    return n !== null && esMayor(n, 0) ? n : null;
  });
  protected readonly errorImporte = computed(() => {
    const t = this.texto().trim();
    if (t === '' || this.importe() !== null) return null;
    return t.includes(',') ? MENSAJE_COMA : 'Escribe un importe mayor que cero, con punto decimal.';
  });
  /** Un folio escrito sin orden elegida no se descarta en silencio: se elige o se borra. */
  protected readonly listo = computed(
    () =>
      this.cliente() !== null &&
      this.importe() !== null &&
      (this.orden() !== null || this.folio().trim() === ''),
  );

  protected elegirCliente(): void {
    const ref = this.superposicion.abrirDialogo<ResultadoDeCliente>(DialogoDeCliente, {
      titulo: 'Cliente',
    });
    ref.cerrado.subscribe((r) => {
      if (!r) return;
      // La orden es de un cliente: con otro, se busca de nuevo.
      if (this.cliente() && r.cliente?.id !== this.cliente()?.id) this.quitarOrden();
      this.cliente.set(r.cliente);
      this.errorCliente.set(
        r.cliente ? null : (MENSAJES_ANTICIPO['ven.anticipo.cliente_no_identificado'] ?? null),
      );
    });
  }

  protected escribirFolio(texto: string): void {
    this.folio.set(texto);
    this.olvidarBusqueda();
  }

  protected quitarOrden(): void {
    this.orden.set(null);
    this.folio.set('');
    this.olvidarBusqueda();
  }

  private olvidarBusqueda(): void {
    this.busqueda++;
    this.encontradas.set([]);
    this.hayMas.set(false);
    this.buscando.set(false);
    this.errorOrden.set(null);
  }

  protected async buscarOrden(evento: Event): Promise<void> {
    evento.preventDefault();
    const q = this.folio().trim();
    if (q === '' || this.buscando()) return;
    const cliente = this.cliente();
    if (!cliente) {
      this.errorOrden.set('Elige primero el cliente.');
      return;
    }
    this.olvidarBusqueda();
    const esta = this.busqueda;
    this.buscando.set(true);
    const r = await this.taller.listarOrdenes({
      pagina: 1,
      tamano: ORDENES_POR_BUSQUEDA,
      q,
      abiertas: true,
    });
    if (esta !== this.busqueda) return;
    this.buscando.set(false);
    if (!r.ok) {
      this.errorOrden.set(r.error.mensaje);
      return;
    }
    // `q` también busca por cliente y unidad: aquí solo se busca por folio.
    // En `lista_entrega` la orden ya está cerrada: el anticipo solo se recibe hasta el cierre (SPEC-TAL-004).
    const porFolio = r.valor.datos.filter(
      (o) => o.estado !== 'lista_entrega' && o.folio.toLowerCase().includes(q.toLowerCase()),
    );
    const delCliente = porFolio.filter((o) => o.cliente.id === cliente.id);
    this.encontradas.set(delCliente);
    this.hayMas.set(r.valor.total > r.valor.datos.length);
    if (delCliente.length === 0) {
      this.errorOrden.set(
        porFolio.length > 0
          ? 'Esa orden es de otro cliente.'
          : 'No hay una orden abierta con ese folio.',
      );
    }
  }

  protected elegirOrden(o: OrdenResumen): void {
    this.olvidarBusqueda();
    this.orden.set(o);
  }

  protected continuar(evento: Event): void {
    evento.preventDefault();
    const cliente = this.cliente();
    const importe = this.importe();
    if (!cliente || importe === null || !this.listo()) return;
    const observaciones = this.observaciones().trim();
    const orden = this.orden();
    this.ref.cerrar({
      cliente,
      importe,
      ...(observaciones ? { observaciones } : {}),
      ...(orden ? { origenTipo: ORIGEN_ORDEN_DE_TALLER, origenId: orden.id } : {}),
    });
  }
}
