import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { CrmServicio, PendientesCrmServicio } from '@nucleo/crm';
import type { Pendientes } from '@nucleo/crm';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { puedeLeerCrm, puedeVerElEmbudo } from './permisos';

interface Indicador {
  readonly id: string;
  readonly titulo: string;
  readonly cifra: string;
  readonly nota: string;
  readonly acento?: boolean;
}

const ORDEN = ['hoy', 'vencidas', 'por-vencer', 'oportunidades'];
const plural = (n: number, uno: string, varios: string) => (n === 1 ? uno : varios);

/**
 * Indicadores arriba de «Por seguir» y «Mis tareas» (diseño 2026-12, prototipo aprobado): mis tareas de hoy y vencidas y
 * documentos por vencer (los mismos datos de «Mis pendientes» y del número del menú, sin pedirlos otra vez) y oportunidades
 * abiertas (con permiso para ver el embudo).
 * Solo cuenta lo que CRM ya da, con el permiso de cada lista; lo que no se puede pedir no se pinta y un fallo lo deja
 * fuera, sin aviso.
 */
@Component({
  selector: 'app-indicadores-seguimiento',
  template: `
    @if (indicadores().length > 0) {
      <section class="indicadores" aria-label="Indicadores de seguimiento" data-indicadores-crm>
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
export class IndicadoresSeguimiento {
  private readonly sesion = inject(SesionServicio);
  private readonly api = inject(CrmServicio);

  private readonly pendientes = inject(PendientesCrmServicio);

  private readonly sueltos = signal<Readonly<Record<string, Indicador>>>({});
  protected readonly indicadores = computed(() => {
    const d = puedeLeerCrm(this.sesion.permisos()) ? this.pendientes.datos() : null;
    const i = { ...this.sueltos(), ...(d ? deLosPendientes(d) : {}) };
    return ORDEN.map((k) => i[k]).filter((x) => !!x);
  });

  constructor() {
    if (puedeVerElEmbudo(this.sesion.permisos())) void this.oportunidades();
  }

  private poner(i: Indicador): void {
    this.sueltos.update((x) => ({ ...x, [i.id]: i }));
  }

  private async oportunidades(): Promise<void> {
    const r = await this.api.listarOportunidades({ pagina: 1, tamano: 1, estado: 'abierta' });
    if (!r.ok) return;
    const n = r.valor.total;
    this.poner({
      id: 'oportunidades',
      titulo: 'Oportunidades abiertas',
      cifra: String(n),
      nota: plural(n, 'oportunidad en curso', 'oportunidades en curso'),
    });
  }
}

function deLosPendientes(d: Pendientes): Record<string, Indicador> {
  const n = d.documentos.reduce((a, x) => a + x.porVencer, 0);
  return {
    hoy: {
      id: 'hoy',
      titulo: 'Mis tareas de hoy',
      cifra: String(d.paraHoy),
      nota:
        d.paraHoy === 0 ? 'nada para hoy' : plural(d.paraHoy, 'tarea para hoy', 'tareas para hoy'),
      acento: true,
    },
    vencidas: {
      id: 'vencidas',
      titulo: 'Tareas vencidas',
      cifra: String(d.vencidas),
      nota:
        d.vencidas === 0 ? 'todo al día' : plural(d.vencidas, 'pasó su fecha', 'pasaron su fecha'),
    },
    'por-vencer': {
      id: 'por-vencer',
      titulo: 'Documentos por vencer',
      cifra: String(n),
      nota: plural(n, 'documento por seguir pronto', 'documentos por seguir pronto'),
    },
  };
}
