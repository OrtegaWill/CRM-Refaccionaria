import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
} from '@angular/core';
import { NavigationEnd, Router } from '@angular/router';
import { LucideBell } from '@lucide/angular';
import { ContadorDeAvisosServicio } from '@nucleo/avisos';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { Boton, SuperposicionServicio } from '@ui';
import { filter } from 'rxjs';
import { BandejaDeAvisos } from './bandeja-de-avisos';

/**
 * Campana del encabezado (SPEC-CORE-003 §6.2). El número lo da el servidor y se refresca al abrir y al cambiar de
 * pantalla; no hay empuje. Con el contador en cero no se muestra número. El nombre accesible incluye la cuenta.
 */
@Component({
  selector: 'app-campana-de-avisos',
  imports: [Boton],
  template: `
    <button
      uiBoton
      type="button"
      variante="fantasma"
      data-campana
      [soloIcono]="true"
      [icono]="icono"
      [attr.aria-label]="nombre()"
      aria-haspopup="dialog"
      (click)="abrir()"
    ></button>
    @if (noLeidos() > 0) {
      <span class="contador" data-contador aria-hidden="true">{{ noLeidos() }}</span>
    }
  `,
  styles: `
    :host {
      position: relative;
      display: inline-flex;
    }
    .contador {
      position: absolute;
      top: 0;
      right: 0;
      min-width: var(--space-4);
      padding: 0 var(--space-1);
      border-radius: var(--radius-pill);
      background: var(--danger);
      color: var(--bg);
      font: var(--text-small);
      font-weight: 600;
      text-align: center;
      pointer-events: none;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CampanaDeAvisos {
  private readonly contador = inject(ContadorDeAvisosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly router = inject(Router);
  protected readonly icono = LucideBell;

  protected readonly noLeidos = computed(() => this.contador.resumen()?.noLeidos ?? 0);
  protected readonly nombre = computed(() => {
    const n = this.noLeidos();
    const c = this.contador.resumen()?.criticosNoLeidos ?? 0;
    if (n === 0) return 'Avisos, sin avisos nuevos';
    const base = `Avisos, ${n === 1 ? '1 sin leer' : `${n} sin leer`}`;
    return c > 0 ? `${base}, ${c === 1 ? '1 crítico' : `${c} críticos`}` : base;
  });

  constructor() {
    // Con sesión activa, se pide al abrir y en cada cambio de pantalla; sin sesión no queda número.
    effect((alLimpiar) => {
      if (this.sesion.estado() !== 'activa' || this.sesion.debeCambiarContrasena()) {
        this.contador.olvidar();
        return;
      }
      void this.contador.refrescar();
      const s = this.router.events
        .pipe(filter((e) => e instanceof NavigationEnd))
        .subscribe(() => void this.contador.refrescar());
      alLimpiar(() => s.unsubscribe());
    });
    inject(DestroyRef).onDestroy(() => this.contador.olvidar());
  }

  protected abrir(): void {
    this.superposicion.abrirPanel(BandejaDeAvisos, {
      titulo: 'Avisos',
      releer: () => void this.contador.refrescar(),
    });
  }
}
