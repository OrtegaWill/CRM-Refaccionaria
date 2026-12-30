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
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, map } from 'rxjs';
import { Banderas, ENTORNO, PermisoConcedido, SesionServicio, tienePermiso } from '@nucleo';
import { Boton, EstadoVacio } from '@ui';
import { PERMISOS_FIS, puedeConfigurarFiscal } from '../fiscal/permisos';
import { FaltaParaVender } from './falta-para-vender';
import {
  PERMISO_BITACORA,
  PERMISO_CATALOGOS,
  PERMISO_EXPORTACIONES,
  PERMISO_MODULOS,
  PERMISO_PARAMETROS,
  PERMISO_SERIES,
  puedeAutorizar,
} from './compartido/permisos';

interface Subseccion {
  readonly ruta: string;
  readonly titulo: string;
  /** El permiso exacto que la habilita, o una condición sobre los permisos de la sesión. */
  readonly permiso: string | ((permisos: readonly PermisoConcedido[]) => boolean);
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
  // SPEC-CORE-002 (IT-020): todas detrás de la bandera `core002`, apagada hasta que exista su servidor.
  { ruta: 'autorizaciones', titulo: 'Autorizaciones', permiso: puedeAutorizar, bandera: 'core002' },
  { ruta: 'bitacora', titulo: 'Bitácora', permiso: PERMISO_BITACORA, bandera: 'core002' },
  // IT-892 (SPEC-REP-001 §6.1 punto 4): las exportaciones de toda la empresa, solo para ver; con la interfaz de REP.
  {
    ruta: 'exportaciones',
    titulo: 'Exportaciones',
    permiso: PERMISO_EXPORTACIONES,
    bandera: 'rep',
  },
  { ruta: 'parametros', titulo: 'Parámetros', permiso: PERMISO_PARAMETROS, bandera: 'core002' },
  { ruta: 'catalogos', titulo: 'Catálogos', permiso: PERMISO_CATALOGOS, bandera: 'core002' },
  { ruta: 'series', titulo: 'Series de folios', permiso: PERMISO_SERIES, bandera: 'core002' },
  { ruta: 'modulos', titulo: 'Módulos', permiso: PERMISO_MODULOS, bandera: 'core002' },
  // IT-630 (SPEC-SYN-004): ver la licencia; cargar un archivo exige además `core.modulo.habilitar`.
  { ruta: 'licencia', titulo: 'Licencia', permiso: PERMISO_PARAMETROS, bandera: 'core002' },
  // IT-709 (SPEC-SYN-002 §8.5): confirmar o rechazar una versión de precios en espera.
  { ruta: 'versiones-en-espera', titulo: 'Versiones en espera', permiso: 'syn.version.confirmar' },
  // IT-1324 (SPEC-SYN-002 §8.9): pedir la firma del salto de folios de una restauración.
  { ruta: 'saltos-de-folios', titulo: 'Saltos de folios', permiso: 'syn.salto_folios.solicitar' },
  {
    ruta: 'fiscal',
    titulo: 'Configuración fiscal',
    permiso: puedeConfigurarFiscal,
    bandera: 'fis',
  },
  // IT-120: factura global y cola, cada una con su permiso exacto, el mismo de su guardia.
  {
    ruta: 'factura-global',
    titulo: 'Factura global',
    permiso: PERMISOS_FIS.global,
    bandera: 'fis',
  },
  {
    ruta: 'cola-fiscal',
    titulo: 'Cola y pendientes',
    permiso: PERMISOS_FIS.consultar,
    bandera: 'fis',
  },
];

/** Diseño 2026-12: las pestañas de Administración, como en el prototipo. */
export const PRINCIPALES_ADMINISTRACION: readonly string[] = [
  'usuarios',
  'pcs',
  'autorizaciones',
  'bitacora',
];

/**
 * Sección Administración (`/administracion`, IT-016): un menú de subsecciones según los permisos de la
 * sesión (una sin permiso no se muestra) y el lugar de la subsección elegida. El servidor sigue siendo
 * la autoridad: ocultar es comodidad, no seguridad. Al entrar a `/administracion` va a la primera
 * subsección disponible.
 */
@Component({
  selector: 'app-administracion',
  imports: [Boton, EstadoVacio, FaltaParaVender, RouterLink, RouterLinkActive, RouterOutlet],
  template: `
    <!-- Diseño 2026-12 (prototipo aprobado): el título y las pestañas en una fila; las demás, en «Más opciones». -->
    <div class="cabecera-seccion">
      <h1 class="titulo">Administración</h1>
      @if (subsecciones().length > 0) {
        <nav class="subsecciones" aria-label="Subsecciones de administración">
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
    @if (banderaCore002 && sesion.permisosListos()) {
      <app-falta-para-vender />
    }
    @if (subsecciones().length > 0) {
      <router-outlet />
    } @else if (sesion.permisosListos()) {
      <ui-estado-vacio
        variante="sin-datos"
        titulo="No tiene subsecciones de administración disponibles"
        descripcion="Pida al administrador los permisos que necesite."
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
  protected readonly banderaCore002 = this.banderas?.core002 === true;

  protected readonly subsecciones = computed(() =>
    SUBSECCIONES.filter(
      (s) =>
        (s.bandera === undefined || this.banderas?.[s.bandera] === true) &&
        (typeof s.permiso === 'string'
          ? tienePermiso(this.sesion.permisos(), s.permiso)
          : s.permiso(this.sesion.permisos())),
    ),
  );

  /**
   * Diseño 2026-12 (prototipo): Usuarios, PCs, Autorizaciones y Bitácora van como pestañas, en ese orden; las demás en «Más
   * opciones». La subsección abierta siempre se ve como pestaña, aunque esté en «Más opciones».
   */
  protected readonly masAbierto = signal(false);
  private readonly abierta = computed(() => {
    const url = (this.direccion() ?? '').split(/[?#]/)[0];
    return this.subsecciones().find(
      (s) => url.endsWith('/' + s.ruta) || url.includes('/' + s.ruta + '/'),
    );
  });
  protected readonly visibles = computed(() => {
    const abierta = this.abierta();
    const lugar = (r: string) =>
      PRINCIPALES_ADMINISTRACION.includes(r)
        ? PRINCIPALES_ADMINISTRACION.indexOf(r)
        : PRINCIPALES_ADMINISTRACION.length;
    return this.subsecciones()
      .filter((s) => PRINCIPALES_ADMINISTRACION.includes(s.ruta) || s === abierta)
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

  constructor() {
    // En la raíz de la sección se va a la primera subsección disponible, también cuando se vuelve a ella.
    effect(() => {
      const primera = this.subsecciones()[0];
      this.direccion();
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
