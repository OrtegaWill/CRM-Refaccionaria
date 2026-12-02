import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  untracked,
} from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import {
  ActivatedRoute,
  NavigationEnd,
  Router,
  RouterLink,
  RouterLinkActive,
  RouterOutlet,
} from '@angular/router';
import { filter, map } from 'rxjs';
import { ENTORNO, SesionServicio, tienePermiso } from '@nucleo';
import { Boton, EstadoVacio } from '@ui';
import type { DatosDeSubseccion } from './rutas';

/**
 * Marco de `/clientes` y `/catalogo` (IT-024): el menú de subsecciones según los permisos de la sesión
 * (una sin permiso no se muestra) y el lugar de la elegida. Al entrar a la raíz de la sección va a la
 * primera disponible. Los datos (título y subsecciones) vienen de la ruta.
 */
@Component({
  selector: 'app-seccion-con-subsecciones',
  imports: [Boton, EstadoVacio, RouterLink, RouterLinkActive, RouterOutlet],
  template: `
    <h1 class="titulo">{{ titulo }}</h1>
    @if (subsecciones().length > 0) {
      <nav class="subsecciones" [attr.aria-label]="'Subsecciones de ' + titulo">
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
        [titulo]="'No tienes subsecciones de ' + titulo + ' disponibles'"
        descripcion="Pide al administrador los permisos que necesites."
      >
        <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
      </ui-estado-vacio>
    }
  `,
  styleUrl: '../administracion/administracion.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SeccionConSubsecciones {
  protected readonly sesion = inject(SesionServicio);
  private readonly router = inject(Router);
  private readonly datos = inject(ActivatedRoute).snapshot.data as {
    titulo: string;
    subsecciones: readonly DatosDeSubseccion[];
    raiz?: string;
  };

  protected readonly titulo = this.datos.titulo;
  private readonly banderas = inject(ENTORNO).banderas;
  protected readonly subsecciones = computed(() =>
    this.datos.subsecciones
      .filter((s) => !s.bandera || this.banderas?.[s.bandera] === true)
      .filter((s) =>
        s.condicion
          ? s.condicion(this.sesion.permisos())
          : tienePermiso(this.sesion.permisos(), s.permiso),
      ),
  );

  /** La dirección vigente: pulsar en el menú la sección donde ya se está vuelve a pedir la raíz (IT-035, H3). */
  private readonly direccion = toSignal(
    this.router.events.pipe(
      filter((e) => e instanceof NavigationEnd),
      map(() => this.router.url),
    ),
    { initialValue: this.router.url },
  );

  constructor() {
    effect(() => {
      const primera = this.subsecciones()[0];
      this.direccion();
      if (!primera) return;
      untracked(() => {
        const ruta = this.router.url.split(/[?#]/)[0].replace(/\/+$/, '');
        const raiz =
          this.datos.raiz ?? (this.router.url.startsWith('/clientes') ? '/clientes' : '/catalogo');
        if (ruta === raiz) void this.router.navigate([raiz, primera.ruta], { replaceUrl: true });
      });
    });
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
