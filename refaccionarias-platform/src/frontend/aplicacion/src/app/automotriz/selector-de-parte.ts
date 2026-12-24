import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  model,
  signal,
} from '@angular/core';
import { AutomotrizServicio } from '@nucleo/automotriz';
import { Busqueda, OpcionSelector, Selector } from '@ui/pesados';

/**
 * Elige una parte de referencia buscándola en el servidor (puede haber cientos de miles: no se descarga la lista). Una
 * búsqueda por número o descripción llena el selector; `semilla` es la parte que ya estaba elegida. Las partes de
 * referencia solo se crean al cargar una versión del catálogo: aquí solo se leen (SPEC-AUT-001 §5.1).
 */
@Component({
  selector: 'app-selector-de-parte',
  imports: [Busqueda, Selector],
  template: `
    <ui-busqueda
      [etiqueta]="'Buscar ' + etiqueta().toLowerCase()"
      marcador="Número de parte o descripción"
      (buscar)="buscar($event)"
      (accion)="buscar($event)"
    />
    <ui-selector
      [etiqueta]="etiqueta()"
      [marcador]="todos() ?? 'Elige una parte'"
      [opciones]="opciones()"
      [error]="error()"
      [(valor)]="valor"
    />
  `,
  styles: ':host { display: flex; flex-direction: column; gap: var(--space-2); }',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SelectorDeParte {
  readonly etiqueta = input('Parte de referencia');
  readonly valor = model<string | null>(null);
  readonly error = input<string | null>(null);
  readonly semilla = input<OpcionSelector | null>(null);
  /** Diseño 2026-12 (pedido de Will): en un filtro, primera opción que lo quita (p. ej. «Todas las partes»). */
  readonly todos = input<string | null>(null);

  private readonly api = inject(AutomotrizServicio);
  private readonly encontradas = signal<OpcionSelector[]>([]);
  private numero = 0;
  protected readonly opciones = computed<OpcionSelector<string | null>[]>(() => {
    const s = this.semilla();
    const lista = this.encontradas();
    const con = s && !lista.some((o) => o.valor === s.valor) ? [s, ...lista] : lista;
    const t = this.todos();
    return t ? [{ valor: null, etiqueta: t }, ...con] : con;
  });

  protected async buscar(q: string): Promise<void> {
    if (!q.trim()) return;
    const mia = ++this.numero;
    const r = await this.api.listarPartesDeReferencia({ pagina: 1, tamano: 20, q: q.trim() });
    if (mia !== this.numero || !r.ok) return;
    this.encontradas.set(
      r.valor.datos.map((p) => ({
        valor: p.id,
        etiqueta: [p.numero, p.descripcion, p.marcaParte].filter(Boolean).join(' · '),
      })),
    );
  }
}
