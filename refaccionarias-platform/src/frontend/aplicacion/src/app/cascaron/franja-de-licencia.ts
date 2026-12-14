import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  untracked,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { ENTORNO, SesionServicio, tienePermiso } from '@nucleo';
import { Aviso } from '@ui';
import { PERMISO_PARAMETROS } from '../administracion/compartido/permisos';
import { EstadoDeLicencia } from '../administracion/licencia/estado-de-licencia';

/**
 * Franja de aviso de licencia (IT-630; SPEC-SYN-004 §7 y §11): solo para quien tiene `core.parametro.editar` y solo
 * si hay avisos. Sin el permiso no se pide nada. Se consulta una vez al abrir la sesión, sin sondeo (D1). El texto
 * del servidor, con el contacto, se pinta como texto plano.
 */
@Component({
  selector: 'app-franja-de-licencia',
  imports: [Aviso, RouterLink],
  template: `
    @if (visible()) {
      <ui-aviso data-franja-licencia tono="advertencia" titulo="Licencia">
        @for (a of estado.avisos(); track $index) {
          <span class="mensaje">{{ a.mensaje }}</span>
        }
        <a routerLink="/administracion/licencia">Ver la licencia</a>
      </ui-aviso>
    }
  `,
  styles: `
    :host {
      display: block;
      flex: none;
      margin-bottom: var(--space-4);
    }
    :host:empty {
      display: none;
    }
    .mensaje {
      display: block;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FranjaDeLicencia {
  private readonly sesion = inject(SesionServicio);
  private readonly habilitada = inject(ENTORNO).banderas?.core002 === true;
  protected readonly estado = inject(EstadoDeLicencia);
  private consultadoPara: string | null = null;

  private readonly conPermiso = computed(
    () => this.habilitada && tienePermiso(this.sesion.permisos(), PERMISO_PARAMETROS),
  );
  protected readonly visible = computed(() => this.conPermiso() && this.estado.avisos().length > 0);

  constructor() {
    effect(() => {
      const usuario =
        this.conPermiso() &&
        this.sesion.estado() === 'activa' &&
        !this.sesion.debeCambiarContrasena()
          ? this.sesion.usuario()
          : null;
      untracked(() => {
        // Bloquear y desbloquear no vuelve a preguntar; cambiar de usuario sí.
        if (usuario === null || usuario === this.consultadoPara) return;
        this.consultadoPara = usuario;
        this.estado.olvidar();
        void this.estado.consultar();
      });
    });
    inject(DestroyRef).onDestroy(() => this.estado.olvidar());
  }
}
