import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  model,
  signal,
} from '@angular/core';
import { CatalogoServicio } from '@nucleo/catalogo';
import { Busqueda, OpcionSelector, Selector } from '@ui/pesados';

/**
 * Elige un concepto buscándolo en el servidor (hay decenas de miles: no se descarga la lista). Una búsqueda por
 * código, código de barras o texto llena el selector; `semilla` es el concepto que ya estaba elegido.
 */
@Component({
  selector: 'app-selector-concepto',
  imports: [Busqueda, Selector],
  template: `
    <ui-busqueda
      [etiqueta]="'Buscar ' + etiqueta().toLowerCase()"
      marcador="Código, código de barras o nombre"
      (buscar)="buscar($event)"
      (accion)="buscar($event)"
    />
    <ui-selector
      [etiqueta]="etiqueta()"
      marcador="Elige un concepto"
      [opciones]="opciones()"
      [error]="error()"
      [(valor)]="valor"
    />
  `,
  styles: ':host { display: flex; flex-direction: column; gap: var(--space-2); }',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SelectorConcepto {
  readonly etiqueta = input('Concepto');
  readonly valor = model<string | null>(null);
  readonly error = input<string | null>(null);
  readonly semilla = input<OpcionSelector | null>(null);

  private readonly api = inject(CatalogoServicio);
  private readonly encontrados = signal<OpcionSelector[]>([]);
  protected readonly opciones = computed(() => {
    const s = this.semilla();
    const lista = this.encontrados();
    return s && !lista.some((o) => o.valor === s.valor) ? [s, ...lista] : lista;
  });

  protected async buscar(q: string): Promise<void> {
    if (!q.trim()) return;
    const r = await this.api.listarConceptos({ pagina: 1, tamano: 20, q: q.trim() });
    if (r.ok) {
      this.encontrados.set(
        r.valor.datos.map((c) => ({ valor: c.id, etiqueta: `${c.codigo} · ${c.nombre}` })),
      );
    }
  }
}
