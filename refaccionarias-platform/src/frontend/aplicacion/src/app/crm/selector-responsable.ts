import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  booleanAttribute,
  computed,
  effect,
  inject,
  input,
  model,
  signal,
  untracked,
} from '@angular/core';
import { CrmServicio, type Persona } from '@nucleo/crm';
import { Busqueda, OpcionSelector, Selector } from '@ui/pesados';

/**
 * Elige a la persona responsable buscándola en el servidor (`GET /crm/responsables?q=`, SPEC-CRM-001 §6.1, punto 5):
 * no se descarga la lista completa. Al abrir pide la primera página; al buscar, la que coincide. La persona ya elegida se
 * conserva aunque una búsqueda nueva no la traiga. Una respuesta vieja no pisa a una más nueva.
 */
@Component({
  selector: 'app-selector-responsable',
  imports: [Busqueda, Selector],
  template: `
    @if (combo()) {
      <!-- Diseño 2026-12 (pedido de Will): un solo combo; se escribe y salen las coincidencias del servidor. -->
      <ui-selector
        [etiqueta]="etiqueta()"
        [marcador]="todos() ?? 'Escribe el nombre'"
        [opciones]="opcionesCombo()"
        [error]="error()"
        [deshabilitado]="deshabilitado()"
        [buscable]="true"
        [filtrarLocal]="false"
        [textoSinResultados]="buscando() ? 'Buscando…' : 'Sin coincidencias'"
        [(valor)]="valor"
        (escribe)="programarBusqueda($event)"
      />
    } @else {
      <ui-busqueda
        [etiqueta]="'Buscar ' + etiqueta().toLowerCase()"
        marcador="Nombre"
        (buscar)="buscar($event)"
        (accion)="buscar($event)"
      />
      <ui-selector
        [etiqueta]="etiqueta()"
        [marcador]="marcador()"
        [opciones]="opciones()"
        [error]="error()"
        [deshabilitado]="deshabilitado()"
        [(valor)]="valor"
      />
    }
    @if (falla()) {
      <p class="ayuda" role="alert" data-error-responsables>{{ falla() }}</p>
    }
  `,
  styles: ':host { display: flex; flex-direction: column; gap: var(--space-2); }',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SelectorResponsable {
  readonly etiqueta = input('Responsable');
  readonly marcador = input('Elija una persona');
  readonly error = input<string | null>(null);
  readonly deshabilitado = input(false);
  readonly valor = model<string | null>(null);
  /** Un solo combo con búsqueda (diseño 2026-12); sin él, el buscador y la lista por separado de siempre. */
  readonly combo = input(false, { transform: booleanAttribute });
  /** En el combo, primera opción que deja el filtro sin persona (p. ej. «Todas las personas»). */
  readonly todos = input<string | null>(null);

  private readonly api = inject(CrmServicio);
  private readonly encontrados = signal<readonly Persona[]>([]);
  private readonly vistos = new Map<string, Persona>();
  protected readonly falla = signal<string | null>(null);
  private numero = 0;

  protected readonly opciones = computed<OpcionSelector[]>(() => {
    const lista = this.encontrados();
    const elegido = this.valor();
    const extra =
      elegido && !lista.some((p) => p.id === elegido) ? this.vistos.get(elegido) : undefined;
    return [...(extra ? [extra] : []), ...lista].map((p) => ({ valor: p.id, etiqueta: p.nombre }));
  });

  protected readonly buscando = signal(false);
  /** Lo escrito en el combo: mientras hay texto, «Todos» no va primero (Enter elige la primera coincidencia). */
  private readonly texto = signal('');
  private espera: ReturnType<typeof setTimeout> | null = null;

  protected readonly opcionesCombo = computed<OpcionSelector<string | null>[]>(() => {
    const t = this.todos();
    return [
      ...(t && !this.texto().trim() ? [{ valor: null, etiqueta: t }] : []),
      ...this.opciones(),
    ];
  });

  constructor() {
    void this.buscar('');
    effect(() => {
      this.valor();
      untracked(() => {
        // Al elegir, la próxima vez que se abra muestra otra vez «Todos» y los primeros, no lo último buscado.
        if (this.combo() && this.texto()) {
          this.texto.set('');
          void this.buscar('');
        }
      });
    });
    inject(DestroyRef).onDestroy(() => {
      if (this.espera !== null) clearTimeout(this.espera);
    });
  }

  /** Espera a que se deje de escribir un momento antes de preguntar al servidor. */
  protected programarBusqueda(q: string): void {
    this.texto.set(q);
    if (this.espera !== null) clearTimeout(this.espera);
    this.buscando.set(true);
    this.espera = setTimeout(() => {
      this.espera = null;
      void this.buscar(q);
    }, 250);
  }

  protected async buscar(q: string): Promise<void> {
    const mio = ++this.numero;
    const texto = q.trim();
    const r = await this.api.listarResponsables({
      pagina: 1,
      tamano: 20,
      ...(texto ? { q: texto } : {}),
    });
    if (mio !== this.numero) return;
    this.buscando.set(false);
    if (r.ok) {
      this.falla.set(null);
      for (const p of r.valor.datos) this.vistos.set(p.id, p);
      this.encontrados.set(r.valor.datos);
    } else {
      this.falla.set(r.error.mensaje);
    }
  }
}
