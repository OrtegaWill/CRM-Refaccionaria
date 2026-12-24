import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { formatearImporte } from '@nucleo/comun/importe';
import { hoyEnZona } from '@nucleo/comun/hoy-en-zona';
import { ENTORNO } from '@nucleo/configuracion/entorno';
import { ReportesServicio } from '@nucleo/reportes';
import { moduloAdmitido } from '@nucleo/sesion/permisos';
import { CotizacionesServicio, VentasServicio } from '@nucleo/ventas';
import { PERMISOS_REP } from '../reportes/permisos';
import { PERMISOS_VEN, cualquiera } from './permisos';

interface Indicador {
  readonly id: string;
  readonly titulo: string;
  readonly cifra: string;
  readonly nota: string;
  readonly acento?: boolean;
}

const numero = (v: unknown): number => {
  const n = typeof v === 'number' ? v : Number(v);
  return Number.isFinite(n) ? n : 0;
};
const plural = (n: number, uno: string, varios: string) => `${n} ${n === 1 ? uno : varios}`;

/**
 * Indicadores arriba de la lista de ventas (diseño 2026-12, prototipo aprobado): vendido hoy, ticket promedio, pendientes
 * de cobro y cotizaciones abiertas. Solo lee lo que el sistema ya da, cada uno con su bandera y su permiso; lo que no se
 * puede pedir no se pinta y un fallo lo deja fuera, sin aviso.
 */
@Component({
  selector: 'app-indicadores-ventas',
  template: `
    @if (indicadores().length > 0) {
      <section class="indicadores" aria-label="Indicadores de ventas" data-indicadores-ventas>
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
  styleUrl: './indicadores-ventas.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class IndicadoresVentas {
  private readonly sesion = inject(SesionServicio);
  private readonly banderas = inject(ENTORNO).banderas ?? {};
  private readonly reportes = inject(ReportesServicio);
  private readonly ventas = inject(VentasServicio);
  private readonly cotizaciones = inject(CotizacionesServicio);

  private readonly sueltos = signal<Readonly<Record<string, Indicador>>>({});
  protected readonly indicadores = computed(() => {
    const i = this.sueltos();
    return ['vendido', 'promedio', 'pendientes', 'cotizaciones']
      .map((k) => i[k])
      .filter((x) => !!x);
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
    await Promise.all([this.vendidoHoy(), this.pendientes(), this.cotizacionesAbiertas()]);
  }

  private async vendidoHoy(): Promise<void> {
    const todas = this.puede(PERMISOS_REP.ventas);
    if (this.banderas.rep !== true || !moduloAdmitido(this.sesion.modulosDeLaPc(), 'rep')) return;
    if (!todas && !this.puede(PERMISOS_REP.ventasPropias)) return;
    const c = await this.sesion.contextoDeSesion();
    const hoy = hoyEnZona(c?.sucursal.zonaHoraria);
    if (!hoy) return;
    const r = await this.reportes.consultar({
      reporte: 'ventas',
      filtros: { desde: hoy, hasta: hoy },
      pagina: 1,
      tamano: 1,
    });
    if (!r.ok) return;
    const n = numero(r.valor.totales['documentos']);
    const neta = numero(r.valor.totales['ventaNeta']);
    this.poner({
      id: 'vendido',
      titulo: todas ? 'Vendido hoy' : 'Tus ventas de hoy',
      cifra: formatearImporte(neta, r.valor.moneda),
      nota: plural(n, 'venta', 'ventas'),
      acento: true,
    });
    this.poner({
      id: 'promedio',
      titulo: 'Ticket promedio',
      cifra: formatearImporte(n > 0 ? Math.round((neta / n) * 100) / 100 : 0, r.valor.moneda),
      nota: 'hoy',
    });
  }

  private async pendientes(): Promise<void> {
    if (!cualquiera(PERMISOS_VEN.vender, PERMISOS_VEN.consultarVentas)(this.sesion.permisos()))
      return;
    const r = await this.ventas.listarDocumentos({ pagina: 1, tamano: 1, pendienteDeCobro: true });
    if (!r.ok) return;
    this.poner({
      id: 'pendientes',
      titulo: 'Pendientes de cobro',
      cifra: String(r.valor.total),
      nota: r.valor.total === 1 ? 'documento' : 'documentos',
    });
  }

  private async cotizacionesAbiertas(): Promise<void> {
    if (this.banderas.cotizaciones !== true || !this.puede(PERMISOS_VEN.cotizar)) return;
    const [abiertas, porVencer] = await Promise.all([
      this.cotizaciones.listar({ pagina: 1, tamano: 1, estado: 'abierta' }),
      this.cotizaciones.listar({ pagina: 1, tamano: 1, porVencer: true }),
    ]);
    if (!abiertas.ok) return;
    this.poner({
      id: 'cotizaciones',
      titulo: 'Cotizaciones abiertas',
      cifra: String(abiertas.valor.total),
      nota: porVencer.ok
        ? plural(porVencer.valor.total, 'vence hoy o mañana', 'vencen hoy o mañana')
        : 'abiertas',
    });
  }
}
