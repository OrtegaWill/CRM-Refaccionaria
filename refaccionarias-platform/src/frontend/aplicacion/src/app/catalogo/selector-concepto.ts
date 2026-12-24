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
import { Aviso, Boton } from '@ui';
import { Busqueda, OpcionSelector, Selector } from '@ui/pesados';

/**
 * Elige un concepto buscándolo en el servidor (hay decenas de miles: no se descarga la lista). Una búsqueda por
 * código, código de barras o texto llena el selector; `semilla` es el concepto que ya estaba elegido. El elegido no
 * desaparece al buscar otra cosa: quien captura ve siempre lo que se va a usar (IT-315).
 */
@Component({
  selector: 'app-selector-concepto',
  imports: [Aviso, Boton, Busqueda, Selector],
  template: `
    <ui-busqueda
      [etiqueta]="'Buscar ' + etiqueta().toLowerCase()"
      marcador="Código, código de barras o nombre"
      (buscar)="buscar($event)"
      (accion)="buscar($event)"
    />
    <ui-selector
      [etiqueta]="etiqueta()"
      [marcador]="todos() ?? 'Elige un concepto'"
      [opciones]="opciones()"
      [error]="error()"
      [(valor)]="valor"
    />
    @if (fallo(); as f) {
      <ui-aviso tono="peligro" data-error-busqueda>
        {{ f.mensaje }}
        <button uiBoton type="button" data-reintentar-busqueda (click)="buscar(f.q)">
          Reintentar
        </button>
      </ui-aviso>
    }
    @if (sinResultados(); as q) {
      <p class="sin-resultados" role="status" data-sin-resultados>
        Sin resultados para «{{ q }}». Prueba con otro código o nombre.
      </p>
    }
  `,
  styles:
    ':host { display: flex; flex-direction: column; gap: var(--space-2); } .sin-resultados { margin: 0; }',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SelectorConcepto {
  readonly etiqueta = input('Concepto');
  readonly valor = model<string | null>(null);
  readonly error = input<string | null>(null);
  readonly semilla = input<OpcionSelector | null>(null);
  /** Diseño 2026-12 (pedido de Will): en un filtro, primera opción que lo quita (p. ej. «Todos los productos»). */
  readonly todos = input<string | null>(null);

  protected readonly fallo = signal<{ q: string; mensaje: string } | null>(null);
  protected readonly sinResultados = signal<string | null>(null);

  private readonly api = inject(CatalogoServicio);
  private readonly encontrados = signal<OpcionSelector[]>([]);
  /** La opción elegida cuando llegaron otros resultados que no la traen. */
  private readonly conservada = signal<OpcionSelector | null>(null);
  /** Número de la última búsqueda: la respuesta de una anterior no se aplica. */
  private ultima = 0;

  protected readonly opciones = computed<OpcionSelector<string | null>[]>(() => {
    let lista = this.encontrados();
    const c = this.conservada();
    for (const extra of [c && c.valor === this.valor() ? c : null, this.semilla()]) {
      if (extra && !lista.some((o) => o.valor === extra.valor)) lista = [extra, ...lista];
    }
    const t = this.todos();
    return t ? [{ valor: null, etiqueta: t }, ...lista] : lista;
  });

  protected async buscar(q: string): Promise<void> {
    const mia = ++this.ultima;
    this.fallo.set(null);
    this.sinResultados.set(null);
    const texto = q.trim();
    if (!texto) return;
    const r = await this.api.listarConceptos({ pagina: 1, tamano: 20, q: texto });
    if (mia !== this.ultima) return;
    // Se toma al llegar la respuesta: pudo elegirse algo mientras se buscaba.
    const elegida = this.opciones().find((o) => o.valor !== null && o.valor === this.valor());
    this.conservada.set(elegida ? (elegida as OpcionSelector) : null);
    if (!r.ok) {
      this.encontrados.set([]);
      this.fallo.set({ q: texto, mensaje: r.error.mensaje });
      return;
    }
    this.encontrados.set(
      r.valor.datos.map((c) => ({ valor: c.id, etiqueta: `${c.codigo} · ${c.nombre}` })),
    );
    if (r.valor.datos.length === 0) this.sinResultados.set(texto);
  }
}
