import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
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
 * Diseño 2026-12 (prototipo aprobado): las pestañas principales de cada sección, por su raíz; las demás van en «Más
 * opciones». Viven aquí, en la carga diferida, y no en las rutas, para no crecer el paquete inicial.
 */
export const PRINCIPALES: Readonly<Record<string, readonly string[]>> = {
  '/ventas': ['documentos', 'cotizaciones', 'devoluciones', 'facturas'],
  '/existencias': ['saldos', 'ajustes', 'traspasos', 'conteos', 'resurtido'],
  '/compras': ['directas', 'sugerencia', 'ordenes', 'comparacion'],
  '/catalogo': ['conceptos', 'vehiculos', 'listas', 'importacion'],
  '/credito': ['por-cobrar', 'clientes', 'por-pagar', 'abonos'],
  '/clientes': ['terceros', 'unidades', 'consumos'],
  '/seguimiento': ['cotizaciones', 'tareas', 'oportunidades', 'embudo'],
  '/taller': ['tablero', 'ordenes', 'tecnicos-bahias', 'surtido'],
};

/**
 * Marco de `/clientes` y `/catalogo` (IT-024): el menú de subsecciones según los permisos de la sesión
 * (una sin permiso no se muestra) y el lugar de la elegida. Al entrar a la raíz de la sección va a la
 * primera disponible. Los datos (título y subsecciones) vienen de la ruta.
 */
@Component({
  selector: 'app-seccion-con-subsecciones',
  imports: [Boton, EstadoVacio, RouterLink, RouterLinkActive, RouterOutlet],
  template: `
    <!-- Diseño 2026-12: el título y las pestañas en una sola fila, como en el prototipo. -->
    <div class="cabecera-seccion">
      <h1 class="titulo">{{ titulo }}</h1>
      @if (subsecciones().length > 0) {
        <nav class="subsecciones" [attr.aria-label]="'Subsecciones de ' + titulo">
          <ul>
            @for (s of visibles(); track s.ruta) {
              <li>
                <a [routerLink]="s.ruta" routerLinkActive="activa" ariaCurrentWhenActive="page">{{
                  s.titulo
                }}</a>
              </li>
            }
            @if (otras().length > 0) {
              <li class="mas">
                <button
                  type="button"
                  class="mas-opciones"
                  data-mas-opciones
                  aria-haspopup="true"
                  [attr.aria-expanded]="masAbierto()"
                  (click)="masAbierto.set(!masAbierto())"
                  (keydown.escape)="masAbierto.set(false)"
                >
                  Más opciones
                </button>
                @if (masAbierto()) {
                  <ul class="menu-mas" data-menu-mas>
                    @for (s of otras(); track s.ruta) {
                      <li>
                        <a
                          [routerLink]="s.ruta"
                          (click)="masAbierto.set(false)"
                          (keydown.escape)="masAbierto.set(false)"
                          >{{ s.titulo }}</a
                        >
                      </li>
                    }
                  </ul>
                }
              </li>
            }
          </ul>
        </nav>
      }
    </div>
    @if (subsecciones().length > 0) {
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
    principales?: readonly string[];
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

  /**
   * Diseño 2026-12: con pestañas principales (las de `PRINCIPALES` para su raíz, o `principales` en la ruta), esas van como
   * pestañas y las demás en «Más opciones», como en el prototipo. La subsección abierta siempre se ve como pestaña, aunque
   * esté en «Más opciones». Sin ellas, todas son pestañas, como siempre.
   */
  protected readonly masAbierto = signal(false);
  private readonly principales =
    this.datos.principales ?? PRINCIPALES[this.datos.raiz ?? this.raizPorDireccion()];
  private readonly abierta = computed(() => {
    const url = (this.direccion() ?? '').split(/[?#]/)[0];
    return this.subsecciones().find(
      (s) => url.endsWith('/' + s.ruta) || url.includes('/' + s.ruta + '/'),
    );
  });
  protected readonly visibles = computed(() => {
    if (!this.principales) return this.subsecciones();
    const p = this.principales;
    const abierta = this.abierta();
    // En el orden del prototipo (Catálogo: Por vehículo va segunda); la abierta de «Más opciones», al final.
    const lugar = (r: string) => (p.includes(r) ? p.indexOf(r) : p.length);
    return this.subsecciones()
      .filter((s) => p.includes(s.ruta) || s === abierta)
      .sort((a, b) => lugar(a.ruta) - lugar(b.ruta));
  });
  protected readonly otras = computed(() => {
    const visibles = this.visibles();
    return this.subsecciones().filter((s) => !visibles.includes(s));
  });

  /** La dirección vigente: pulsar en el menú la sección donde ya se está vuelve a pedir la raíz (IT-035, H3). */
  private readonly direccion = toSignal(
    this.router.events.pipe(
      filter((e) => e instanceof NavigationEnd),
      map(() => this.router.url),
    ),
    { initialValue: this.router.url },
  );

  /** `/clientes` y `/catalogo` no traen su raíz en la ruta: sale de la dirección. */
  private raizPorDireccion(): string {
    return this.router.url.startsWith('/clientes') ? '/clientes' : '/catalogo';
  }

  constructor() {
    effect(() => {
      const primera = this.subsecciones()[0];
      this.direccion();
      if (!primera) return;
      untracked(() => {
        const ruta = this.router.url.split(/[?#]/)[0].replace(/\/+$/, '');
        const raiz = this.datos.raiz ?? this.raizPorDireccion();
        if (ruta === raiz) void this.router.navigate([raiz, primera.ruta], { replaceUrl: true });
      });
    });
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
