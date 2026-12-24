import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { TercerosServicio } from '@nucleo/terceros';
import type { RolDeTercero } from '@nucleo/terceros';
import { PERMISOS_TER } from '../ter-cat/permisos';

interface Indicador {
  readonly id: string;
  readonly titulo: string;
  readonly cifra: string;
  readonly nota: string;
  readonly acento?: boolean;
}

const ORDEN = ['clientes', 'proveedores', 'incompletos', 'unidades'];
const plural = (n: number, uno: string, varios: string) => (n === 1 ? uno : varios);

/**
 * Indicadores arriba de «Terceros» (diseño 2026-12, prototipo aprobado): clientes y proveedores activos, terceros con
 * datos incompletos y unidades registradas. Solo cuenta lo que TER ya da (`tamano=1`), con el permiso de cada lista; lo
 * que no se puede pedir no se pinta y un fallo lo deja fuera, sin aviso.
 */
@Component({
  selector: 'app-indicadores-terceros',
  template: `
    @if (indicadores().length > 0) {
      <section class="indicadores" aria-label="Indicadores de clientes" data-indicadores-ter>
        @for (k of indicadores(); track k.id) {
          <div class="indicador" [class.acento]="k.acento" [attr.data-indicador]="k.id">
            <span class="titulo">{{ k.titulo }}</span>
            <strong class="cifra">{{ k.cifra }}</strong>
            <small class="nota">{{ k.nota }}</small>
          </div>
        }
      </section>
    }
  `,
  styleUrl: '../ventas/indicadores-ventas.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class IndicadoresTerceros {
  private readonly sesion = inject(SesionServicio);
  private readonly api = inject(TercerosServicio);

  private readonly sueltos = signal<Readonly<Record<string, Indicador>>>({});
  protected readonly indicadores = computed(() => {
    const i = this.sueltos();
    return ORDEN.map((k) => i[k]).filter((x) => !!x);
  });

  constructor() {
    void this.cargar();
  }

  private puede(p: string): boolean {
    return tienePermiso(this.sesion.permisos(), p);
  }

  private poner(i: Indicador): void {
    this.sueltos.update((x) => ({ ...x, [i.id]: i }));
  }

  private async cargar(): Promise<void> {
    const terceros = this.puede(PERMISOS_TER.consultar);
    const unidades = this.puede(PERMISOS_TER.unidades);
    await Promise.all([
      terceros ? this.activos('cliente', 'clientes', 'Clientes activos') : null,
      terceros ? this.activos('proveedor', 'proveedores', 'Proveedores activos') : null,
      terceros ? this.incompletos() : null,
      unidades ? this.unidades() : null,
    ]);
  }

  private async activos(rol: RolDeTercero, id: string, titulo: string): Promise<void> {
    const r = await this.api.listarTerceros({ pagina: 1, tamano: 1, rol, estado: 'activo' });
    if (!r.ok) return;
    const n = r.valor.total;
    this.poner({
      id,
      titulo,
      cifra: String(n),
      nota:
        rol === 'cliente'
          ? plural(n, 'cliente con alta vigente', 'clientes con alta vigente')
          : plural(n, 'proveedor con alta vigente', 'proveedores con alta vigente'),
      acento: rol === 'cliente',
    });
  }

  private async incompletos(): Promise<void> {
    const r = await this.api.listarTerceros({ pagina: 1, tamano: 1, incompleto: true });
    if (!r.ok) return;
    const n = r.valor.total;
    this.poner({
      id: 'incompletos',
      titulo: 'Datos incompletos',
      cifra: String(n),
      nota: n === 0 ? 'todos completos' : plural(n, 'le falta algún dato', 'les falta algún dato'),
    });
  }

  private async unidades(): Promise<void> {
    const r = await this.api.listarUnidades({ pagina: 1, tamano: 1, estado: 'activa' });
    if (!r.ok) return;
    const n = r.valor.total;
    this.poner({
      id: 'unidades',
      titulo: 'Unidades registradas',
      cifra: String(n),
      nota: plural(n, 'unidad activa', 'unidades activas'),
    });
  }
}
