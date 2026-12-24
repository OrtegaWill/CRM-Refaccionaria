import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { hoyEnZona } from '@nucleo/comun/hoy-en-zona';
import { FinanzasServicio } from '@nucleo/finanzas';
import { PorPagarServicio } from './comun-fin';
import { PERMISOS_FIN } from './permisos';

interface Indicador {
  readonly id: string;
  readonly titulo: string;
  readonly cifra: string;
  readonly nota: string;
  readonly acento?: boolean;
}

const ORDEN = ['cobrar', 'vencido', 'pagar', 'abonos'];
const plural = (n: number, uno: string, varios: string) => (n === 1 ? uno : varios);

/** `AAAA-MM-DD` más `dias` días, en el calendario (sin horas ni zona). */
export function sumarDias(fecha: string, dias: number): string {
  const [a, m, d] = fecha.split('-').map(Number);
  return new Date(Date.UTC(a, m - 1, d + dias)).toISOString().slice(0, 10);
}

/**
 * Indicadores arriba de «Por cobrar» (diseño 2026-12, prototipo aprobado): documentos por cobrar, cuántos están vencidos,
 * documentos por pagar que vencen en los próximos 7 días y abonos del mes. Solo cuenta lo que FIN ya da, con el permiso de
 * cada pantalla; lo que no se puede pedir no se pinta y un fallo lo deja fuera, sin aviso.
 */
@Component({
  selector: 'app-indicadores-credito',
  template: `
    @if (indicadores().length > 0) {
      <section
        class="indicadores"
        aria-label="Indicadores de crédito y cobranza"
        data-indicadores-fin
      >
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
export class IndicadoresCredito {
  private readonly sesion = inject(SesionServicio);
  private readonly fin = inject(FinanzasServicio);
  private readonly porPagar = inject(PorPagarServicio);

  private readonly sueltos = signal<Readonly<Record<string, Indicador>>>({});
  protected readonly indicadores = computed(() => {
    const i = this.sueltos();
    return ORDEN.map((k) => i[k]).filter((x) => !!x);
  });

  constructor() {
    void this.cargar();
  }

  private puede(...p: string[]): boolean {
    return p.some((x) => tienePermiso(this.sesion.permisos(), x));
  }

  private poner(i: Indicador): void {
    this.sueltos.update((x) => ({ ...x, [i.id]: i }));
  }

  private async cargar(): Promise<void> {
    // Con solo «abono» se consulta un cliente a la vez: los totales de cartera piden el permiso de crédito.
    const cobrar = this.puede(PERMISOS_FIN.credito);
    const pagar = this.puede(PERMISOS_FIN.cxpAdministrar, PERMISOS_FIN.cxpConsultar);
    const abonos = this.puede(PERMISOS_FIN.abono);
    if (!cobrar && !pagar && !abonos) return;
    const c = await this.sesion.contextoDeSesion();
    const hoy = hoyEnZona(c?.sucursal.zonaHoraria);
    await Promise.all([
      cobrar ? this.porCobrar() : null,
      cobrar ? this.vencido() : null,
      pagar && hoy ? this.pagarPronto(hoy) : null,
      abonos && hoy ? this.abonosDelMes(hoy) : null,
    ]);
  }

  private async porCobrar(): Promise<void> {
    const r = await this.fin.listarPorCobrar({ pagina: 1, tamano: 1, estado: 'abierto' });
    if (!r.ok) return;
    const n = r.valor.total;
    this.poner({
      id: 'cobrar',
      titulo: 'Por cobrar',
      cifra: String(n),
      nota: plural(n, 'documento con saldo', 'documentos con saldo'),
      acento: true,
    });
  }

  private async vencido(): Promise<void> {
    const r = await this.fin.listarPorCobrar({
      pagina: 1,
      tamano: 1,
      estado: 'abierto',
      vencidos: true,
    });
    if (!r.ok) return;
    const n = r.valor.total;
    this.poner({
      id: 'vencido',
      titulo: 'Vencido',
      cifra: String(n),
      nota:
        n === 0
          ? 'nada vencido'
          : plural(n, 'documento pasó su plazo', 'documentos pasaron su plazo'),
    });
  }

  private async pagarPronto(hoy: string): Promise<void> {
    const r = await this.porPagar.listar({
      pagina: 1,
      tamano: 1,
      estado: 'abierto',
      venceHasta: sumarDias(hoy, 7),
    });
    if (!r.ok) return;
    const n = r.valor.total;
    this.poner({
      id: 'pagar',
      titulo: 'Por pagar en 7 días',
      cifra: String(n),
      nota: 'vencen a más tardar en 7 días',
    });
  }

  private async abonosDelMes(hoy: string): Promise<void> {
    const r = await this.fin.listarAbonos({
      pagina: 1,
      tamano: 1,
      desde: hoy.slice(0, 8) + '01',
      hasta: hoy,
    });
    if (!r.ok) return;
    const n = r.valor.total;
    this.poner({
      id: 'abonos',
      titulo: 'Abonos del mes',
      cifra: String(n),
      nota: plural(n, 'abono registrado', 'abonos registrados'),
    });
  }
}
