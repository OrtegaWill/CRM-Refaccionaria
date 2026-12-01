import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  untracked,
} from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { Banderas, ENTORNO, SesionServicio, tienePermiso } from '@nucleo';
import { Boton, EstadoVacio } from '@ui';

interface Subseccion {
  readonly ruta: string;
  readonly titulo: string;
  readonly permiso: string;
  /** Solo se muestra con esta bandera encendida (IT-017). */
  readonly bandera?: keyof Banderas;
}

/** Subsecciones de Administración y el permiso de CORE que habilita cada una (IT-016, alcance 1). */
export const SUBSECCIONES: readonly Subseccion[] = [
  { ruta: 'usuarios', titulo: 'Usuarios', permiso: 'core.usuario.administrar' },
  { ruta: 'roles', titulo: 'Roles', permiso: 'core.rol.administrar' },
  { ruta: 'sucursales', titulo: 'Sucursales y empresa', permiso: 'core.sucursal.administrar' },
  {
    ruta: 'pcs',
    titulo: 'PCs',
    permiso: 'syn.dispositivo.administrar',
    bandera: 'pcConParDeClaves',
  },
];

/**
 * Sección Administración (`/administracion`, IT-016): un menú de subsecciones según los permisos de la
 * sesión (una sin permiso no se muestra) y el lugar de la subsección elegida. El servidor sigue siendo
 * la autoridad: ocultar es comodidad, no seguridad. Al entrar a `/administracion` va a la primera
 * subsección disponible.
 */
@Component({
  selector: 'app-administracion',
  imports: [Boton, EstadoVacio, RouterLink, RouterLinkActive, RouterOutlet],
  template: `
    <h1 class="titulo">Administración</h1>
    @if (subsecciones().length > 0) {
      <nav class="subsecciones" aria-label="Subsecciones de administración">
        <ul>
          @for (s of subsecciones(); track s.ruta) {
            <li>
              <a [routerLink]="s.ruta" routerLinkActive="activa" ariaCurrentWhenActive="page">{{
                s.titulo
              }}</a>
            </li>
          }
        </ul>
      </nav>
      <router-outlet />
    } @else if (sesion.permisosListos()) {
      <ui-estado-vacio
        variante="sin-datos"
        titulo="No tienes subsecciones de administración disponibles"
        descripcion="Pide al administrador los permisos que necesites."
      >
        <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
      </ui-estado-vacio>
    }
  `,
  styleUrl: './administracion.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Administracion {
  protected readonly sesion = inject(SesionServicio);
  private readonly router = inject(Router);
  private readonly banderas = inject(ENTORNO).banderas;

  protected readonly subsecciones = computed(() =>
    SUBSECCIONES.filter(
      (s) =>
        (s.bandera === undefined || this.banderas?.[s.bandera] === true) &&
        tienePermiso(this.sesion.permisos(), s.permiso),
    ),
  );

  constructor() {
    // En la raíz de la sección se va a la primera subsección disponible.
    effect(() => {
      const primera = this.subsecciones()[0];
      if (!primera) return;
      untracked(() => {
        const ruta = this.router.url.split(/[?#]/)[0].replace(/\/+$/, '');
        if (ruta === '/administracion') {
          void this.router.navigate(['/administracion', primera.ruta], { replaceUrl: true });
        }
      });
    });
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
