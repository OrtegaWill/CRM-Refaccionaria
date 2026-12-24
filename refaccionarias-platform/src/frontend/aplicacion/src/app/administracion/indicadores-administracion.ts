import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { ENTORNO, SesionServicio, tienePermiso } from '@nucleo';
import { AdministracionServicio } from '@nucleo/administracion';
import { AutorizacionesServicio } from '@nucleo/control';
import { DispositivosServicio } from '@nucleo/dispositivo';
import { puedeAutorizar } from './compartido/permisos';

interface Indicador {
  readonly id: string;
  readonly titulo: string;
  readonly cifra: string;
  readonly nota: string;
  readonly acento?: boolean;
}

const ORDEN = ['usuarios', 'pcs', 'autorizaciones'];
const plural = (n: number, uno: string, varios: string) => (n === 1 ? uno : varios);

/**
 * Indicadores arriba de «Usuarios» (diseño 2026-12, prototipo aprobado): usuarios activos, PCs autorizadas y
 * autorizaciones pendientes. Solo cuenta lo que el servidor ya da (`tamano=1`), con el permiso y la bandera de cada lista;
 * lo que no se puede pedir no se pinta y un fallo lo deja fuera, sin aviso. El respaldo ya lo dice la cabecera.
 */
@Component({
  selector: 'app-indicadores-administracion',
  template: `
    @if (indicadores().length > 0) {
      <section
        class="indicadores"
        aria-label="Indicadores de administración"
        data-indicadores-administracion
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
export class IndicadoresAdministracion {
  private readonly sesion = inject(SesionServicio);
  private readonly banderas = inject(ENTORNO).banderas;
  private readonly administracion = inject(AdministracionServicio);
  private readonly dispositivos = inject(DispositivosServicio);
  private readonly autorizaciones = inject(AutorizacionesServicio);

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
    const permisos = this.sesion.permisos();
    await Promise.all([
      tienePermiso(permisos, 'core.usuario.administrar') ? this.usuarios() : null,
      this.banderas?.pcConParDeClaves === true &&
      tienePermiso(permisos, 'syn.dispositivo.administrar')
        ? this.pcs()
        : null,
      this.banderas?.core002 === true && puedeAutorizar(permisos) ? this.pendientes() : null,
    ]);
  }

  private async usuarios(): Promise<void> {
    const r = await this.administracion.listarUsuarios({ pagina: 1, tamano: 1, estado: 'activo' });
    if (!r.ok) return;
    const n = r.valor.total;
    this.poner({
      id: 'usuarios',
      titulo: 'Usuarios activos',
      cifra: String(n),
      nota: plural(n, 'puede entrar al sistema', 'pueden entrar al sistema'),
      acento: true,
    });
  }

  private async pcs(): Promise<void> {
    const r = await this.dispositivos.listar({ pagina: 1, tamano: 1, estado: 'activa' });
    if (!r.ok) return;
    const n = r.valor.total;
    this.poner({
      id: 'pcs',
      titulo: 'PCs autorizadas',
      cifra: String(n),
      nota: plural(n, 'PC activa', 'PCs activas'),
    });
  }

  private async pendientes(): Promise<void> {
    const r = await this.autorizaciones.listar({ estado: 'pendiente', pagina: 1, tamano: 1 });
    if (!r.ok) return;
    const n = r.valor.total;
    this.poner({
      id: 'autorizaciones',
      titulo: 'Autorizaciones pendientes',
      cifra: String(n),
      nota: n === 0 ? 'nada por resolver' : plural(n, 'espera tu decisión', 'esperan tu decisión'),
    });
  }
}
