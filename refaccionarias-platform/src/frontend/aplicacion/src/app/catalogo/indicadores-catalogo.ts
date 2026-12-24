import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { CatalogoServicio } from '@nucleo/catalogo';
import { PERMISOS_CAT } from '../ter-cat/permisos';

interface Indicador {
  readonly id: string;
  readonly titulo: string;
  readonly cifra: string;
  readonly nota: string;
  readonly acento?: boolean;
}

const ORDEN = ['productos', 'servicios', 'inactivos', 'listas'];
const plural = (n: number, uno: string, varios: string) => (n === 1 ? uno : varios);

/**
 * Indicadores arriba de la lista de conceptos (diseño 2026-12, prototipo aprobado): productos y servicios (sin los
 * inactivos), conceptos inactivos y listas de precios activas. Solo lee lo que CAT ya da, con el permiso de cada consulta; lo que no se puede
 * pedir no se pinta y un fallo lo deja fuera, sin aviso.
 */
@Component({
  selector: 'app-indicadores-catalogo',
  template: `
    @if (indicadores().length > 0) {
      <section class="indicadores" aria-label="Indicadores del catálogo" data-indicadores-cat>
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
export class IndicadoresCatalogo {
  private readonly sesion = inject(SesionServicio);
  private readonly api = inject(CatalogoServicio);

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
    if (!this.puede(PERMISOS_CAT.consultarConceptos)) return;
    await Promise.all([
      // Sin estado, el servidor cuenta todos menos los inactivos: así se dice.
      this.contar('productos', 'Productos', { tipo: 'producto' }, () => 'sin contar los inactivos'),
      this.contar('servicios', 'Servicios', { tipo: 'servicio' }, () => 'sin contar los inactivos'),
      this.contar('inactivos', 'Inactivos', { estado: 'inactivo' }, () => 'no aparecen al vender'),
      this.puede(PERMISOS_CAT.consultarPrecios) ? this.listas() : null,
    ]);
  }

  private async contar(
    id: string,
    titulo: string,
    filtro: { tipo?: 'producto' | 'servicio'; estado?: 'inactivo' },
    nota: (n: number) => string,
  ): Promise<void> {
    const r = await this.api.listarConceptos({ pagina: 1, tamano: 1, ...filtro });
    if (!r.ok) return;
    const n = r.valor.total;
    this.poner({ id, titulo, cifra: String(n), nota: nota(n), acento: id === 'productos' });
  }

  private async listas(): Promise<void> {
    const r = await this.api.listarListas({ pagina: 1, tamano: 1, activa: true });
    if (!r.ok) return;
    const n = r.valor.total;
    this.poner({
      id: 'listas',
      titulo: 'Listas de precios',
      cifra: String(n),
      nota: plural(n, 'lista activa', 'listas activas'),
    });
  }
}
