import { ChangeDetectionStrategy, Component, effect, inject, untracked } from '@angular/core';
import { Router } from '@angular/router';
import { ConexionServicio } from '@nucleo/conexion/conexion.servicio';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { DispositivoServicio } from '@nucleo/dispositivo/dispositivo.servicio';
import { ActivarPc } from './activar-pc/activar-pc';
import { Cascaron } from './cascaron/cascaron';
import { InicioSesion } from './inicio-sesion/inicio-sesion';

/**
 * Raíz: sin sesión, el inicio de sesión; con sesión activa o bloqueada, el cascarón. Es el mismo
 * cascarón en ambos casos, para que el bloqueo no destruya lo capturado. Al cerrar o vencer la
 * sesión (401 sin renovación, terminal rechazada) vuelve al inicio de sesión. El cascarón se carga
 * con `@defer` al abrir la sesión: el paquete inicial solo necesita lo del inicio de sesión (IT-016,
 * bundle). Con la bandera `pcConParDeClaves`, una PC sin identidad ve «Activar esta computadora» en
 * lugar del inicio (IT-017). Al cerrar la sesión la dirección vuelve al inicio: la siguiente persona no entra a la
 * pantalla en la que estaba la anterior (IT-029).
 */
@Component({
  selector: 'app-root',
  imports: [ActivarPc, Cascaron, InicioSesion],
  template: `
    @if (sesion.conAcceso()) {
      @defer (on immediate) {
        <app-cascaron />
      } @placeholder {
        <p class="cargando" role="status">Cargando…</p>
      } @loading {
        <p class="cargando" role="status">Cargando…</p>
      }
    } @else if (dispositivo.requiereActivacion()) {
      <app-activar-pc />
    } @else if (!dispositivo.cargando()) {
      <app-inicio-sesion />
    }
  `,
  styles: `
    :host {
      display: block;
      height: 100%;
    }
    .cargando {
      margin: 0;
      padding: var(--space-4);
      color: var(--text-2);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class App {
  protected readonly sesion = inject(SesionServicio);
  protected readonly dispositivo = inject(DispositivoServicio);

  private readonly router = inject(Router);

  constructor() {
    inject(ConexionServicio).iniciar();
    let hubo = false;
    effect(() => {
      const conAcceso = this.sesion.conAcceso();
      untracked(() => {
        if (conAcceso) hubo = true;
        else if (hubo) {
          hubo = false;
          void this.router.navigateByUrl('/', { replaceUrl: true });
        }
      });
    });
  }
}
