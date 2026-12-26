import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import {
  ActivatedRoute,
  Router,
  RouterLink,
  RouterLinkActive,
  RouterOutlet,
} from '@angular/router';
import { Aviso } from '@ui/aviso/aviso';
import { Boton } from '@ui/boton/boton';
import { PortalServicio } from '../portal.servicio';
import { SesionDelPortal } from '../sesion-del-portal';
import { ESTILOS_PORTAL } from './estilos';
import { FormularioSegundoFactor } from './formulario-segundo-factor';

/**
 * Marco de las pantallas del portal. Lleva el menú de la sesión completa (cuenta y administración, IT-644), la salida y la confirmación del
 * segundo factor que piden las acciones delicadas (`portal.sesion.confirmar`): mientras se confirma, la pantalla de
 * abajo queda inerte; Escape cancela y el foco vuelve a donde estaba.
 */
@Component({
  selector: 'app-portal-marco',
  imports: [Aviso, Boton, FormularioSegundoFactor, RouterLink, RouterLinkActive, RouterOutlet],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [
    ESTILOS_PORTAL,
    `
      .barra {
        display: flex;
        flex-wrap: wrap;
        align-items: center;
        justify-content: space-between;
        gap: var(--space-3);
        padding: var(--space-3) var(--space-4);
        border-bottom: 1px solid var(--border);
      }
      nav ul {
        display: flex;
        flex-wrap: wrap;
        gap: var(--space-3);
        list-style: none;
        margin: 0;
        padding: 0;
      }
    `,
  ],
  template: `
    <header class="barra">
      <span>Portal</span>
      @if (sesion.nivel() === 'completa') {
        <nav aria-label="Portal">
          <ul>
            <li>
              <a routerLink="empresas" routerLinkActive="activo" ariaCurrentWhenActive="page"
                >Empresas</a
              >
            </li>
            <li>
              <a routerLink="sucursales" routerLinkActive="activo" ariaCurrentWhenActive="page"
                >Sucursales</a
              >
            </li>
            <li>
              <a
                routerLink="politica-de-precios"
                routerLinkActive="activo"
                ariaCurrentWhenActive="page"
                >Política de precios</a
              >
            </li>
            <li>
              <a routerLink="estado" routerLinkActive="activo" ariaCurrentWhenActive="page"
                >Estado de las sucursales</a
              >
            </li>
            <li>
              <a routerLink="revisiones" routerLinkActive="activo" ariaCurrentWhenActive="page"
                >Cola de revisión</a
              >
            </li>
            <li>
              <a routerLink="altas-urgentes" routerLinkActive="activo" ariaCurrentWhenActive="page"
                >Altas urgentes</a
              >
            </li>
            <li>
              <a routerLink="auditoria" routerLinkActive="activo" ariaCurrentWhenActive="page"
                >Auditoría</a
              >
            </li>
            <li>
              <a routerLink="existencias" routerLinkActive="activo" ariaCurrentWhenActive="page"
                >Existencia en red</a
              >
            </li>
            <li>
              <a routerLink="pcs-y-ordenes" routerLinkActive="activo" ariaCurrentWhenActive="page"
                >PCs y órdenes</a
              >
            </li>
            <li>
              <a routerLink="emergencia" routerLinkActive="activo" ariaCurrentWhenActive="page"
                >Emergencia</a
              >
            </li>
            <li>
              <a routerLink="versiones" routerLinkActive="activo" ariaCurrentWhenActive="page"
                >Versiones</a
              >
            </li>
            <li>
              <a routerLink="invitar" routerLinkActive="activo" ariaCurrentWhenActive="page"
                >Invitar administrador</a
              >
            </li>
            <li>
              <a routerLink="invitaciones" routerLinkActive="activo" ariaCurrentWhenActive="page"
                >Invitaciones</a
              >
            </li>
            <li>
              <a routerLink="factores" routerLinkActive="activo" ariaCurrentWhenActive="page"
                >Mis factores</a
              >
            </li>
            <li>
              <a routerLink="sesiones" routerLinkActive="activo" ariaCurrentWhenActive="page"
                >Mis sesiones</a
              >
            </li>
            <li>
              <a routerLink="codigos" routerLinkActive="activo" ariaCurrentWhenActive="page"
                >Códigos de recuperación</a
              >
            </li>
          </ul>
        </nav>
      }
      @if (sesion.nivel() !== 'fuera') {
        <button uiBoton type="button" data-salir [disabled]="saliendo()" (click)="salir()">
          Salir
        </button>
      }
    </header>
    @if (errorSalir(); as texto) {
      <ui-aviso tono="peligro">{{ texto }}</ui-aviso>
    }
    @if (sesion.confirmando()) {
      <section
        role="dialog"
        aria-modal="true"
        aria-label="Repetir el segundo factor"
        data-confirmacion
        (keydown.escape)="cancelar()"
      >
        <app-portal-formulario-segundo-factor titulo="Repite tu segundo factor para continuar">
          <button uiBoton type="button" variante="fantasma" (click)="cancelar()">Cancelar</button>
        </app-portal-formulario-segundo-factor>
      </section>
    }
    <main [attr.inert]="sesion.confirmando() ? '' : null">
      <router-outlet />
    </main>
  `,
})
export class MarcoDelPortal {
  protected readonly sesion = inject(SesionDelPortal);
  private readonly portal = inject(PortalServicio);
  private readonly router = inject(Router);
  private readonly ruta = inject(ActivatedRoute);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly saliendo = signal(false);
  protected readonly errorSalir = signal<string | null>(null);
  private focoPrevio: HTMLElement | null = null;

  constructor() {
    effect(() => {
      const r = this.sesion.redireccion();
      if (r) untracked(() => void this.router.navigate([r.destino], { relativeTo: this.ruta }));
    });
    effect(() => {
      if (this.sesion.confirmando()) {
        const activo = this.anfitrion.nativeElement.ownerDocument.activeElement;
        this.focoPrevio = activo instanceof HTMLElement ? activo : null;
      } else if (this.focoPrevio) {
        const previo = this.focoPrevio;
        this.focoPrevio = null;
        setTimeout(() => previo.focus());
      }
    });
    inject(DestroyRef).onDestroy(() => this.sesion.cancelarConfirmacion());
  }

  protected cancelar(): void {
    this.sesion.cancelarConfirmacion();
  }

  protected async salir(): Promise<void> {
    if (this.saliendo()) return;
    this.saliendo.set(true);
    this.errorSalir.set(null);
    const r = await this.portal.salir();
    this.saliendo.set(false);
    if (r.ok || this.sesion.nivel() === 'fuera')
      await this.router.navigate(['entrar'], { relativeTo: this.ruta });
    else this.errorSalir.set(r.error.mensaje);
  }
}
