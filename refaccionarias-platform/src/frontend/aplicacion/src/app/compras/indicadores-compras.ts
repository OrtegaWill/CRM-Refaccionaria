import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio } from '@nucleo';
import { ComprasServicio } from '@nucleo/compras';
import { CotizacionesServicio } from './cotizacion.servicio';
import { OrdenesServicio } from './orden.servicio';
import { PERMISOS_COM as P, con, cualquiera, todos } from './permisos';
import { SugerenciaDeCompraServicio } from './sugerencia';

interface Indicador {
  readonly id: string;
  readonly titulo: string;
  readonly cifra: string;
  readonly nota: string;
  readonly acento?: boolean;
}

const ORDEN = ['recibir', 'sugerencia', 'ordenes', 'cotizaciones'];
const plural = (n: number, uno: string, varios: string) => (n === 1 ? uno : varios);

/**
 * Indicadores arriba de la lista de compras (diseño 2026-12, prototipo aprobado): compras por recibir, sugerencia de
 * compra, órdenes enviadas y cotizaciones vigentes. Solo lee lo que COM ya da, con el permiso de cada pantalla; lo que no
 * se puede pedir no se pinta y un fallo lo deja fuera, sin aviso.
 */
@Component({
  selector: 'app-indicadores-compras',
  template: `
    @if (indicadores().length > 0) {
      <section class="indicadores" aria-label="Indicadores de compras" data-indicadores-com>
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
export class IndicadoresCompras {
  private readonly sesion = inject(SesionServicio);
  private readonly compras = inject(ComprasServicio);
  private readonly sugerencia = inject(SugerenciaDeCompraServicio);
  private readonly ordenes = inject(OrdenesServicio);
  private readonly cotizaciones = inject(CotizacionesServicio);

  private readonly sueltos = signal<Readonly<Record<string, Indicador>>>({});
  protected readonly indicadores = computed(() => {
    const i = this.sueltos();
    return ORDEN.map((k) => i[k]).filter((x) => !!x);
  });

  constructor() {
    void this.cargar();
  }

  private poner(i: Indicador): void {
    this.sueltos.update((x) => ({ ...x, [i.id]: i }));
  }

  private async cargar(): Promise<void> {
    const p = this.sesion.permisos();
    await Promise.all([
      cualquiera(P.compra, P.recibir)(p) ? this.porRecibir() : null,
      con(P.compra)(p) ? this.sugeridos() : null,
      con(P.compra)(p) ? this.enviadas() : null,
      todos(P.compra, P.costo)(p) ? this.vigentes() : null,
    ]);
  }

  private async porRecibir(): Promise<void> {
    const r = await this.compras.listarCompras({ pagina: 1, tamano: 1, pendientesDeRecibir: true });
    if (!r.ok) return;
    const n = r.valor.total;
    this.poner({
      id: 'recibir',
      titulo: 'Por recibir',
      cifra: String(n),
      nota: plural(n, 'compra con piezas pendientes', 'compras con piezas pendientes'),
      acento: true,
    });
  }

  private async sugeridos(): Promise<void> {
    const r = await this.sugerencia.listar({ pagina: 1, tamano: 1, almacenId: null });
    if (!r.ok) return;
    const n = r.valor.total;
    this.poner({
      id: 'sugerencia',
      titulo: 'Sugerencia de compra',
      cifra: String(n),
      nota: plural(n, 'producto por resurtir', 'productos por resurtir'),
    });
  }

  private async enviadas(): Promise<void> {
    const r = await this.ordenes.listar({ pagina: 1, tamano: 1, estado: 'enviada' });
    if (!r.ok) return;
    const n = r.valor.total;
    this.poner({
      id: 'ordenes',
      titulo: 'Órdenes enviadas',
      cifra: String(n),
      nota: plural(n, 'espera mercancía del proveedor', 'esperan mercancía del proveedor'),
    });
  }

  private async vigentes(): Promise<void> {
    const r = await this.cotizaciones.listar({ pagina: 1, tamano: 1, vigentes: true });
    if (!r.ok) return;
    const n = r.valor.total;
    this.poner({
      id: 'cotizaciones',
      titulo: 'Cotizaciones vigentes',
      cifra: String(n),
      nota: 'de proveedores, para comparar',
    });
  }
}
