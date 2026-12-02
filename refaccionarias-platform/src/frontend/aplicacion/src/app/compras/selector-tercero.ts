import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  model,
  output,
  signal,
  untracked,
} from '@angular/core';
import { TercerosServicio } from '@nucleo/terceros';
import type { RolDeTercero, Tercero } from '@nucleo/terceros';
import { Busqueda, OpcionSelector, Selector } from '@ui/pesados';

/**
 * Elige un proveedor o un cliente buscándolo en el servidor (IT-038): no se descarga la lista. Solo ofrece terceros activos
 * del rol pedido. Un proveedor bloqueado para compras aparece, pero no se puede elegir (BR-TER-002): el bloqueo es de TER y
 * el servidor lo vuelve a validar. `elegido` entrega el tercero completo para quien necesita su nombre.
 */
@Component({
  selector: 'app-selector-tercero',
  imports: [Busqueda, Selector],
  template: `
    <ui-busqueda
      [etiqueta]="'Buscar ' + etiqueta().toLowerCase()"
      marcador="Nombre, teléfono o identificador"
      (buscar)="buscar($event)"
      (accion)="buscar($event)"
    />
    <ui-selector
      [etiqueta]="etiqueta()"
      [marcador]="marcador()"
      [opciones]="opciones()"
      [error]="error()"
      [(valor)]="valor"
    />
    @if (falla()) {
      <p class="ayuda" role="alert" data-error-busqueda>{{ falla() }}</p>
    }
  `,
  styles: ':host { display: flex; flex-direction: column; gap: var(--space-2); }',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SelectorTercero {
  readonly etiqueta = input('Proveedor');
  readonly marcador = input('Busca y elige');
  readonly rol = input<RolDeTercero>('proveedor');
  readonly valor = model<string | null>(null);
  readonly error = input<string | null>(null);
  readonly elegido = output<Tercero | null>();

  private readonly api = inject(TercerosServicio);
  private readonly encontrados = signal<readonly Tercero[]>([]);
  protected readonly falla = signal<string | null>(null);
  private numero = 0;

  protected readonly opciones = computed<OpcionSelector[]>(() =>
    this.encontrados().map((t) => {
      const bloqueado = this.rol() === 'proveedor' ? t.bloqueadoCompras : t.bloqueadoVentas;
      return {
        valor: t.id,
        etiqueta: bloqueado ? `${t.nombre} · bloqueado` : t.nombre,
        deshabilitada: bloqueado,
      };
    }),
  );

  constructor() {
    effect(() => {
      const id = this.valor();
      untracked(() => this.elegido.emit(this.encontrados().find((t) => t.id === id) ?? null));
    });
  }

  protected async buscar(q: string): Promise<void> {
    if (!q.trim()) return;
    const mio = ++this.numero;
    const r = await this.api.listarTerceros({
      pagina: 1,
      tamano: 20,
      q: q.trim(),
      rol: this.rol(),
      estado: 'activo',
    });
    if (mio !== this.numero) return;
    if (r.ok) {
      this.falla.set(null);
      this.encontrados.set(r.valor.datos);
    } else {
      this.falla.set(r.error.mensaje);
    }
  }
}
