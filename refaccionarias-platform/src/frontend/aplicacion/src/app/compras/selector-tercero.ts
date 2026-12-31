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
    @if (combo()) {
      <!-- Diseño 2026-12 (pedido de Will): un solo combo; se escribe y salen las coincidencias del servidor. -->
      <ui-selector
        [etiqueta]="etiqueta()"
        [marcador]="todos() ?? 'Escriba nombre, teléfono o identificador'"
        [opciones]="opcionesCombo()"
        [error]="error()"
        [buscable]="true"
        [filtrarLocal]="false"
        [textoSinResultados]="buscando() ? 'Buscando…' : 'Sin coincidencias'"
        [(valor)]="valor"
        (escribe)="programarBusqueda($event)"
      />
    } @else {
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
    }
    @if (falla()) {
      <p class="ayuda" role="alert" data-error-busqueda>{{ falla() }}</p>
    }
  `,
  styles: ':host { display: flex; flex-direction: column; gap: var(--space-2); }',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SelectorTercero {
  readonly etiqueta = input('Proveedor');
  readonly marcador = input('Busque y elija');
  readonly rol = input<RolDeTercero>('proveedor');
  readonly valor = model<string | null>(null);
  readonly error = input<string | null>(null);
  readonly elegido = output<Tercero | null>();
  /**
   * Un solo combo con búsqueda (diseño 2026-12): al escribir busca en el servidor y muestra las coincidencias; al abrir,
   * los primeros activos. Sin él, el buscador y la lista por separado de siempre.
   */
  readonly combo = input(false, { transform: booleanAttribute });
  /** En el combo, primera opción que deja el filtro sin tercero (p. ej. «Todos los clientes»). */
  readonly todos = input<string | null>(null);
  /** Para consultar (no para operar): ofrece también los inactivos, como la búsqueda de siempre de esa pantalla. */
  readonly todosLosEstados = input(false, { transform: booleanAttribute });
  /** Para consultar (no para operar): un tercero bloqueado se puede elegir; sigue marcado como bloqueado. */
  readonly bloqueadosElegibles = input(false, { transform: booleanAttribute });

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
        deshabilitada: bloqueado && !this.bloqueadosElegibles(),
      };
    }),
  );

  /** El tercero elegido se queda entre las opciones aunque una búsqueda nueva no lo traiga. */
  private readonly actual = signal<Tercero | null>(null);
  protected readonly buscando = signal(false);
  /** Lo escrito en el combo; se olvida al elegir. */
  private readonly texto = signal('');
  private espera: ReturnType<typeof setTimeout> | null = null;
  private cargadoInicial = false;

  protected readonly opcionesCombo = computed<OpcionSelector<string | null>[]>(() => {
    const lista: OpcionSelector<string | null>[] = [];
    const t = this.todos();
    // Mientras se escribe, primero las coincidencias: así Enter elige la primera y no «Todos».
    if (t && !this.texto().trim()) lista.push({ valor: null, etiqueta: t });
    const actual = this.actual();
    const vistos = new Set<string>();
    if (actual && actual.id === this.valor()) {
      lista.push({ valor: actual.id, etiqueta: actual.nombre });
      vistos.add(actual.id);
    }
    for (const o of this.opciones()) if (!vistos.has(o.valor)) lista.push(o);
    return lista;
  });

  constructor() {
    effect(() => {
      const id = this.valor();
      untracked(() => {
        const t = this.encontrados().find((x) => x.id === id) ?? null;
        if (t || id === null) this.actual.set(t);
        this.elegido.emit(t);
        // Al elegir, la próxima vez que se abra muestra otra vez «Todos» y los primeros, no lo último buscado.
        if (this.combo() && this.texto()) {
          this.texto.set('');
          void this.buscar('', true);
        }
      });
    });
    effect(() => {
      if (!this.combo() || this.cargadoInicial) return;
      this.cargadoInicial = true;
      untracked(() => void this.buscar('', true));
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
      void this.buscar(q, true);
    }, 250);
  }

  protected async buscar(q: string, vacioPermitido = false): Promise<void> {
    if (!q.trim() && !vacioPermitido) return;
    const mio = ++this.numero;
    this.buscando.set(true);
    const r = await this.api.listarTerceros({
      pagina: 1,
      tamano: 20,
      ...(q.trim() ? { q: q.trim() } : {}),
      rol: this.rol(),
      ...(this.todosLosEstados() ? {} : { estado: 'activo' as const }),
    });
    if (mio !== this.numero) return;
    this.buscando.set(false);
    if (r.ok) {
      this.falla.set(null);
      this.encontrados.set(r.valor.datos);
    } else {
      this.falla.set(r.error.mensaje);
    }
  }
}
