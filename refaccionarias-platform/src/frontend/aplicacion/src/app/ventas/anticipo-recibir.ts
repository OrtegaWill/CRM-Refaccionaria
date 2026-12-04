import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { esMayor } from '@nucleo/comun/decimal';
import { MENSAJE_COMA, leerImporte } from '@nucleo/comun/importe';
import { MENSAJES_ANTICIPO } from '@nucleo/ventas';
import { Boton, Campo, RefSuperposicion, SuperposicionServicio } from '@ui';
import type { ClienteElegido } from './carrito';
import { DialogoDeCliente, ResultadoDeCliente } from './dialogos-venta';

export interface AnticipoCapturado {
  readonly cliente: ClienteElegido;
  readonly importe: number;
  readonly observaciones?: string;
}

/**
 * Datos del anticipo antes de cobrarlo (IT-101; SPEC-VEN-003 §5.1, «Recibir»): cliente identificado e importe. El origen es
 * opaco y esta pantalla no lo captura; el cobro y el cambio los pide después el diálogo de cobro (DEC-188).
 */
@Component({
  selector: 'app-anticipo-recibir',
  imports: [Boton, Campo],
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

  private readonly importe = computed(() => {
    const n = leerImporte(this.texto());
    return n !== null && esMayor(n, 0) ? n : null;
  });
  protected readonly errorImporte = computed(() => {
    const t = this.texto().trim();
    if (t === '' || this.importe() !== null) return null;
    return t.includes(',') ? MENSAJE_COMA : 'Escribe un importe mayor que cero, con punto decimal.';
  });
  protected readonly listo = computed(() => this.cliente() !== null && this.importe() !== null);

  protected elegirCliente(): void {
    const ref = this.superposicion.abrirDialogo<ResultadoDeCliente>(DialogoDeCliente, {
      titulo: 'Cliente',
    });
    ref.cerrado.subscribe((r) => {
      if (!r) return;
      this.cliente.set(r.cliente);
      this.errorCliente.set(
        r.cliente ? null : (MENSAJES_ANTICIPO['ven.anticipo.cliente_no_identificado'] ?? null),
      );
    });
  }

  protected continuar(evento: Event): void {
    evento.preventDefault();
    const cliente = this.cliente();
    const importe = this.importe();
    if (!cliente || importe === null) return;
    const observaciones = this.observaciones().trim();
    this.ref.cerrar({ cliente, importe, ...(observaciones ? { observaciones } : {}) });
  }
}
