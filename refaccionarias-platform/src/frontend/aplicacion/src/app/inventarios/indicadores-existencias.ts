import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { hoyEnZona } from '@nucleo/comun/hoy-en-zona';
import { InventariosServicio } from '@nucleo/inventarios';
import { importe } from './comun-inv';
import { PERMISOS_INV } from './permisos';

interface Indicador {
  readonly id: string;
  readonly titulo: string;
  readonly cifra: string;
  readonly nota: string;
  readonly acento?: boolean;
}

const ORDEN = ['productos', 'resurtir', 'negativos', 'valor'];

/**
 * Indicadores arriba de la lista de existencias (diseño 2026-12, prototipo aprobado): productos con existencia, por
 * resurtir, negativos pendientes y valor del inventario. Solo lee lo que INV ya da, con el permiso de cada consulta; el
 * valor pide además `cat.costo.consultar`. Lo que no se puede pedir no se pinta y un fallo lo deja fuera, sin aviso.
 */
@Component({
  selector: 'app-indicadores-existencias',
  template: `
    @if (indicadores().length > 0) {
      <section class="indicadores" aria-label="Indicadores de existencias" data-indicadores-inv>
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
export class IndicadoresExistencias {
  private readonly sesion = inject(SesionServicio);
  private readonly api = inject(InventariosServicio);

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
    if (!this.puede(PERMISOS_INV.consultar)) return;
    await Promise.all([this.productos(), this.resurtir(), this.negativos(), this.valor()]);
  }

  private async productos(): Promise<void> {
    const r = await this.api.listarSaldos({ pagina: 1, tamano: 1, soloConExistencia: true });
    if (!r.ok) return;
    this.poner({
      id: 'productos',
      titulo: 'Con existencia',
      cifra: String(r.valor.total),
      nota: r.valor.total === 1 ? 'producto por almacén' : 'productos por almacén',
      acento: true,
    });
  }

  private async resurtir(): Promise<void> {
    const r = await this.api.listarResurtido({ pagina: 1, tamano: 1 });
    if (!r.ok) return;
    this.poner({
      id: 'resurtir',
      titulo: 'Por resurtir',
      cifra: String(r.valor.total),
      nota: 'en o bajo el punto de reorden',
    });
  }

  private async negativos(): Promise<void> {
    const r = await this.api.listarNegativos({ pagina: 1, tamano: 1, estado: 'pendiente' });
    if (!r.ok) return;
    this.poner({
      id: 'negativos',
      titulo: 'Negativos pendientes',
      cifra: String(r.valor.total),
      nota: 'se regularizan con la siguiente entrada',
    });
  }

  private async valor(): Promise<void> {
    if (!this.puede(PERMISOS_INV.costo)) return;
    const c = await this.sesion.contextoDeSesion();
    const hoy = hoyEnZona(c?.sucursal.zonaHoraria);
    if (!hoy) return;
    const r = await this.api.obtenerValuacion({ pagina: 1, tamano: 1, fecha: hoy });
    if (!r.ok) return;
    this.poner({
      id: 'valor',
      titulo: 'Valor del inventario',
      cifra: importe(r.valor.valorTotal, r.valor.moneda),
      nota: 'a costo promedio, hoy',
    });
  }
}
