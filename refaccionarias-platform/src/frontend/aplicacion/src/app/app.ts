import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { ConexionServicio } from '@nucleo/conexion/conexion.servicio';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { Cascaron } from './cascaron/cascaron';
import { InicioSesion } from './inicio-sesion/inicio-sesion';

/**
 * Raíz: sin sesión, el inicio de sesión; con sesión activa o bloqueada, el cascarón. Es el mismo
 * cascarón en ambos casos, para que el bloqueo no destruya lo capturado. Al cerrar o vencer la
 * sesión (401 sin renovación, terminal rechazada) vuelve al inicio de sesión. El cascarón se carga
 * con `@defer` al abrir la sesión: el paquete inicial solo necesita lo del inicio de sesión (IT-016, bundle).
 */
@Component({
  selector: 'app-root',
  imports: [Cascaron, InicioSesion],
  template: `
    @if (sesion.conAcceso()) {
      @defer (on immediate) {
        <app-cascaron />
      }
    } @else {
      <app-inicio-sesion />
    }
  `,
  styles: ':host { display: block; height: 100%; }',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class App {
  protected readonly sesion = inject(SesionServicio);

  constructor() {
    inject(ConexionServicio).iniciar();
  }
}
