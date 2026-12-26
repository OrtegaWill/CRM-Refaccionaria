import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  effect,
  inject,
  input,
  model,
  signal,
  untracked,
} from '@angular/core';
import { ReportesServicio } from '@nucleo/reportes';
import type { OpcionDeFiltro } from '@nucleo/reportes';
import { OpcionSelector, Selector } from '@ui/pesados';

/**
 * Elige una persona, caja, categoría, marca o almacén de lo que el servidor ofrece para ese reporte y ese periodo
 * (`GET /rep/{reporte}/opciones/{filtro}`; SPEC-REP-001 §6.1, precisiones). Nadie escribe un identificador. La búsqueda se
 * hace en el servidor y la opción elegida se conserva aunque otra búsqueda ya no la traiga.
 */
/** Vacía (sin periodo) o `AAAA-MM-DD`: lo único que el servidor acepta como `desde` y `hasta`. */
const fechaCompletaOVacia = (v: string): boolean => v === '' || /^\d{4}-\d{2}-\d{2}$/.test(v);

@Component({
  selector: 'app-selector-de-filtro',
  imports: [Selector],
  template: `
    <!-- Diseño 2026-12 (pedido de Will): un solo combo; se escribe y salen las coincidencias del servidor. -->
    <ui-selector
      [etiqueta]="etiqueta()"
      marcador="Todos"
      [opciones]="lista()"
      [buscable]="true"
      [filtrarLocal]="false"
      [textoSinResultados]="buscando() ? 'Buscando…' : 'Sin coincidencias'"
      [valor]="valor()"
      (valorChange)="valor.set($event ?? '')"
      (escribe)="programarBusqueda($event)"
    />
    @if (falla()) {
      <p class="ayuda" role="alert" data-error-opciones>{{ falla() }}</p>
    }
  `,
  styles: ':host { display: flex; flex-direction: column; gap: var(--space-2); }',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SelectorDeFiltro {
  readonly reporte = input.required<string>();
  readonly filtro = input.required<string>();
  readonly etiqueta = input.required<string>();
  readonly desde = input('');
  readonly hasta = input('');
  readonly valor = model<string>('');

  private readonly api = inject(ReportesServicio);
  private readonly encontradas = signal<readonly OpcionDeFiltro[]>([]);
  private readonly elegida = signal<OpcionDeFiltro | null>(null);
  protected readonly falla = signal<string | null>(null);
  private q = '';
  private numero = 0;

  protected readonly lista = computed<OpcionSelector[]>(() => {
    const e = this.elegida();
    const base = this.encontradas().map((o) => ({ valor: o.id, etiqueta: o.nombre }));
    const conElegida =
      e && e.id === this.valor() && !base.some((o) => o.valor === e.id)
        ? [{ valor: e.id, etiqueta: e.nombre }, ...base]
        : base;
    // Mientras se escribe, «Todos» no va primero: Enter elige la primera coincidencia.
    return [...(this.q ? [] : [{ valor: '', etiqueta: 'Todos' }]), ...conElegida];
  });

  constructor() {
    inject(DestroyRef).onDestroy(() => {
      if (this.espera !== null) clearTimeout(this.espera);
    });
    // Con otro reporte o periodo las opciones son otras: se piden de nuevo.
    effect(() => {
      this.reporte();
      this.filtro();
      this.desde();
      this.hasta();
      untracked(() => void this.pedir());
    });
    effect(() => {
      const id = this.valor();
      untracked(() => {
        const o = this.encontradas().find((x) => x.id === id);
        if (o) this.elegida.set(o);
        else if (!id) this.elegida.set(null);
        // Al elegir, la próxima vez que se abra muestra otra vez «Todos» y los primeros, no lo último buscado.
        if (this.q) this.buscar('');
      });
    });
  }

  protected readonly buscando = signal(false);
  private espera: ReturnType<typeof setTimeout> | null = null;

  /** Espera a que se deje de escribir un momento antes de preguntar al servidor. */
  protected programarBusqueda(q: string): void {
    if (this.espera !== null) clearTimeout(this.espera);
    this.buscando.set(true);
    this.espera = setTimeout(() => {
      this.espera = null;
      this.buscar(q);
    }, 250);
  }

  protected buscar(q: string): void {
    this.q = q.trim();
    void this.pedir();
  }

  private async pedir(): Promise<void> {
    const mio = ++this.numero;
    // Un periodo a medio escribir («2026-1») no es una fecha: el servidor lo rechazaría con 400. Se espera a que esté completo.
    if (!fechaCompletaOVacia(this.desde()) || !fechaCompletaOVacia(this.hasta())) {
      this.buscando.set(false);
      return;
    }
    const r = await this.api.opciones(this.reporte(), this.filtro(), {
      desde: this.desde(),
      hasta: this.hasta(),
      q: this.q,
    });
    if (mio !== this.numero) return;
    this.buscando.set(false);
    if (r.ok) {
      this.falla.set(null);
      this.encontradas.set(r.valor.datos);
    } else {
      this.falla.set(r.error.mensaje);
    }
  }
}
