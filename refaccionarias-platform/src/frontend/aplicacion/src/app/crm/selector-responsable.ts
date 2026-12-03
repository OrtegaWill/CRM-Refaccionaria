import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  model,
  signal,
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

  constructor() {
    void this.buscar('');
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
    if (r.ok) {
      this.falla.set(null);
      for (const p of r.valor.datos) this.vistos.set(p.id, p);
      this.encontrados.set(r.valor.datos);
    } else {
      this.falla.set(r.error.mensaje);
    }
  }
}
