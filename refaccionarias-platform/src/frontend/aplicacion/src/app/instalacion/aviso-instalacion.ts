import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { Insignia } from '@ui';
import { InstalacionServicio, MarcaDeInstalacion } from './instalacion.servicio';

export const PERMISO_AVISO_SAT = 'core.sucursal.administrar';
export const TEXTO_DEMO = 'Base de demostración';
export const TEXTO_SAT = 'Catálogos SAT pendientes';

/** Avisos de la barra superior sobre la instalación (IT-490, DEC-257 y DEC-258). */
@Component({
  selector: 'app-aviso-instalacion',
  imports: [Insignia],
  template: `
    @if (demo()) {
      <ui-insignia data-aviso-demo tono="advertencia" [texto]="textoDemo" />
    }
    @if (sat()) {
      <ui-insignia data-aviso-sat tono="advertencia" [texto]="textoSat" />
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AvisoInstalacion {
  private readonly api = inject(InstalacionServicio);
  private readonly sesion = inject(SesionServicio);

  protected readonly textoDemo = TEXTO_DEMO;
  protected readonly textoSat = TEXTO_SAT;
  protected readonly marca = signal<MarcaDeInstalacion | null>(null);
  protected readonly demo = computed(() => this.marca()?.tipo === 'demo');
  // El endpoint es solo de sesión: el aviso de SAT se oculta por permiso en el cliente, sin pedir nada que dé 403.
  protected readonly sat = computed(
    () =>
      this.marca()?.catalogos === 'pendientes' &&
      tienePermiso(this.sesion.permisos(), PERMISO_AVISO_SAT),
  );
  private consulta = 0;

  constructor() {
    inject(DestroyRef).onDestroy(() => this.consulta++);
    effect(() => {
      if (!this.sesion.permisosListos() || this.sesion.debeCambiarContrasena()) return;
      untracked(() => void this.consultar());
    });
  }

  private async consultar(): Promise<void> {
    const mia = ++this.consulta;
    const m = await this.api.consultar();
    if (mia === this.consulta) this.marca.set(m);
  }
}
