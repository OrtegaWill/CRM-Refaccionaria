import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  effect,
  inject,
  input,
  model,
  signal,
  untracked,
} from '@angular/core';
import { TercerosServicio } from '@nucleo/terceros';
import type { ErrorDeApi, Unidad } from '@nucleo/terceros';
import { Aviso, Boton, Campo } from '@ui';
import { Selector } from '@ui/pesados';

/** Cuántas unidades se traen: si el cliente tiene más, se ofrece buscarlas en el servidor. */
export const TAMANO_DE_UNIDADES = 50;

const etiquetaDe = (u: Unidad): string =>
  u.descripcion ? `${u.identificador} · ${u.descripcion}` : u.identificador;

/**
 * La unidad del cliente que se guarda con la cotización (SPEC-VEN-002 §5.1, duda T9) y que viaja con la venta
 * (SPEC-VEN-004 §5; si el cliente la exige, el servidor responde 422 `ven.unidad.requerida` y aquí se enseña). Es la unidad genérica de TER: esta
 * pantalla no sabe qué es. Solo se ofrecen las activas del cliente; quien decide si es válida es el servidor.
 */
@Component({
  selector: 'app-unidad-de-cotizacion',
  imports: [Aviso, Boton, Campo, Selector],
  template: `
    <div class="formulario" data-unidad>
      @if (error(); as e) {
        <ui-aviso tono="advertencia" data-error-unidades>
          No se pudieron consultar las unidades. {{ e.mensaje }}
          <button uiBoton type="button" data-reintentar-unidades (click)="cargar()">
            Reintentar
          </button>
        </ui-aviso>
      }
      @if (hayMas() || texto()) {
        <ui-campo etiqueta="Buscar unidad" [valor]="texto()" (valorChange)="buscar($event)" />
      }
      <ui-selector
        [etiqueta]="etiqueta()"
        marcador="Sin unidad"
        [opciones]="opciones()"
        [valor]="valor() ?? ''"
        [error]="errorDeUnidad()"
        [deshabilitado]="deshabilitado()"
        (valorChange)="elegir($event)"
      />
      @if (sinUnidades()) {
        <p class="texto" data-sin-unidades>El cliente no tiene unidades registradas.</p>
      }
    </div>
  `,
  styleUrls: ['../administracion/compartido/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UnidadDeCotizacion {
  readonly clienteId = input.required<string>();
  readonly valor = model<string | null>(null);
  readonly errorDeUnidad = input<string | null>(null);
  readonly deshabilitado = input(false);
  /** En la venta no se sabe si el cliente la exige (IT-612 D1): no se le llama opcional. */
  readonly etiqueta = input('Unidad del cliente (opcional)');

  private readonly elemento = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly api = inject(TercerosServicio);
  private readonly lista = signal<readonly Unidad[]>([]);
  private readonly total = signal<number | null>(null);
  /** La unidad elegida cuando no viene en la lista (dada de baja, o más allá de la primera página). */
  private readonly suelta = signal<Unidad | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly texto = signal('');
  private numero = 0;

  protected readonly hayMas = computed(() => (this.total() ?? 0) > this.lista().length);
  protected readonly sinUnidades = computed(() => this.total() === 0 && !this.texto());
  protected readonly opciones = computed(() => {
    const elegida = this.suelta();
    const lista = this.lista();
    const extra =
      elegida && elegida.id === this.valor() && !lista.some((u) => u.id === elegida.id)
        ? [elegida]
        : [];
    return [
      { valor: '', etiqueta: 'Sin unidad' },
      ...[...extra, ...lista].map((u) => ({
        valor: u.id,
        etiqueta: u.estado === 'activa' ? etiquetaDe(u) : `${etiquetaDe(u)} (dada de baja)`,
      })),
    ];
  });

  constructor() {
    effect(() => {
      this.clienteId();
      untracked(() => {
        this.texto.set('');
        this.lista.set([]);
        this.total.set(null);
        this.suelta.set(null);
        void this.cargar();
      });
    });
  }

  /** Lleva el foco al selector (el 422 de la unidad se corrige aquí). */
  enfocar(): void {
    this.elemento.nativeElement.querySelector<HTMLElement>('[role="combobox"]')?.focus();
  }

  protected elegir(v: string | null): void {
    const elegida = this.lista().find((u) => u.id === v);
    if (elegida) this.suelta.set(elegida);
    this.valor.set(v || null);
  }

  protected buscar(q: string): void {
    this.texto.set(q);
    void this.cargar();
  }

  /** Una respuesta vieja (otro cliente u otra búsqueda) no pisa a la nueva. */
  protected async cargar(): Promise<void> {
    const mio = ++this.numero;
    const clienteId = this.clienteId();
    const q = this.texto().trim();
    const r = await this.api.listarUnidades({
      pagina: 1,
      tamano: TAMANO_DE_UNIDADES,
      clienteId,
      estado: 'activa',
      ...(q ? { q } : {}),
    });
    if (mio !== this.numero) return;
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.error.set(null);
    this.lista.set(r.valor.datos);
    this.total.set(r.valor.total);
    const v = this.valor();
    if (v && !r.valor.datos.some((u) => u.id === v) && this.suelta()?.id !== v) {
      const una = await this.api.obtenerUnidad(v);
      if (mio === this.numero && una.ok) this.suelta.set(una.valor);
    }
  }
}
