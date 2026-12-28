import {
  ChangeDetectionStrategy,
  Component,
  Injector,
  effect,
  inject,
  untracked,
} from '@angular/core';
import { Location } from '@angular/common';
import { Router } from '@angular/router';
import { NotificacionServicio } from '@ui/notificacion/notificacion.servicio';
import type { SuperposicionServicio } from '@ui/superposicion/superposicion.servicio';
import { ConexionServicio } from '@nucleo/conexion/conexion.servicio';
import { ENTORNO } from '@nucleo/configuracion/entorno';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { DispositivoServicio } from '@nucleo/dispositivo/dispositivo.servicio';
import { EquipoServicio } from '@nucleo/dispositivo/equipo.servicio';
import { ActivarPc } from './activar-pc/activar-pc';
import { AutorizarEquipo } from './autorizar-equipo/autorizar-equipo';
import { Cascaron } from './cascaron/cascaron';
import { EquipoNoAutorizado } from './equipo-no-autorizado/equipo-no-autorizado';
import { InicioSesion } from './inicio-sesion/inicio-sesion';

/**
 * Raíz: sin sesión, el inicio de sesión; con sesión activa o bloqueada, el cascarón. Es el mismo
 * cascarón en ambos casos, para que el bloqueo no destruya lo capturado. Al cerrar o vencer la
 * sesión (401 sin renovación, terminal rechazada) vuelve al inicio de sesión. El cascarón se carga
 * con `@defer` al abrir la sesión: el paquete inicial solo necesita lo del inicio de sesión (IT-016,
 * bundle). Con la bandera `pcConParDeClaves`, una PC sin identidad ve «Activar esta computadora» en
 * lugar del inicio (IT-017). Al cerrar la sesión la dirección vuelve al inicio: la siguiente persona no entra a la
 * pantalla en la que estaba la anterior (IT-029).
 *
 * IT-850 (misma bandera): al abrir se pregunta al servidor por el equipo. Autorizado: el inicio de sesión aunque no
 * haya identidad en el navegador, y la llave del método anterior, si la hay, se borra. Suspendido, revocado o no
 * reconocido: su explicación, sin inicio ni activación. Sin certificado o con un fallo: el flujo de siempre, con la
 * activación en el navegador (ADR-018 decisión 11).
 */
@Component({
  selector: 'app-root',
  imports: [ActivarPc, AutorizarEquipo, Cascaron, EquipoNoAutorizado, InicioSesion],
  template: `
    @if (sesion.conAcceso()) {
      @defer (on immediate) {
        <app-cascaron />
      } @placeholder {
        <p class="cargando" role="status">Cargando…</p>
      } @loading {
        <p class="cargando" role="status">Cargando…</p>
      }
    } @else if (enAutorizarEquipo && !equipo.autorizado()) {
      @defer (on immediate) {
        <app-autorizar-equipo />
      }
    } @else if (equipo.consultando()) {
      <p class="cargando" role="status">Cargando…</p>
    } @else if (!equipo.autorizado() && (equipo.bloqueado() || dispositivo.requiereActivacion())) {
      @if (equipo.bloqueado() || equipo.sinCertificadoConfirmado()) {
        @defer (on immediate) {
          <app-equipo-no-autorizado
            [motivo]="equipo.bloqueado()"
            [compacto]="!equipo.bloqueado()"
          />
        }
      }
      @if (!equipo.bloqueado()) {
        <app-activar-pc />
      }
    } @else if (equipo.autorizado() || !dispositivo.cargando()) {
      <app-inicio-sesion />
    }
  `,
  styles: `
    :host {
      display: block;
      min-height: 100vh;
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
  protected readonly equipo = inject(EquipoServicio);
  /** La llave del método anterior se retira una sola vez por arranque (si falla, en el siguiente). */
  private retirada = false;

  private readonly router = inject(Router);
  /** IT-855: un teléfono sin autorizar abre `/autorizar-equipo`; sin sesión no hay `router-outlet` que la muestre. */
  protected readonly enAutorizarEquipo =
    inject(ENTORNO).banderas?.pcConParDeClaves === true &&
    /^\/autorizar-equipo(?=$|[?#])/.test(inject(Location).path());
  private readonly injector = inject(Injector);
  /**
   * El servicio de superposiciones viene con el cascarón (carga diferida): importarlo aquí lo metería en el paquete
   * inicial. Se obtiene en cuanto hay sesión, mucho antes de que haga falta cerrar algo.
   */
  private superposicion: SuperposicionServicio | null = null;
  /** Si hay que impedir que se abra algo (salida, bloqueo o reautenticación). */
  private bloqueo = false;
  private pidiendo = false;
  private readonly notificaciones = inject(NotificacionServicio);

  constructor() {
    inject(ConexionServicio).iniciar();
    // Equipo del método anterior autorizado de nuevo por su certificado: su llave de IndexedDB ya no hace falta, pero
    // solo se retira cuando el servidor ya abrió una sesión sin el desafío (Q-011): si aún lo exigiera, la PC
    // conservaría su única entrada.
    effect(() => {
      if (
        this.equipo.autorizado() &&
        this.sesion.entroSinDesafio() &&
        this.dispositivo.estado() === 'activada' &&
        !this.retirada
      ) {
        this.retirada = true;
        untracked(() => void this.dispositivo.retirarIdentidadAnterior());
      }
    });
    let hubo = false;
    let fuera = false;
    let usuarioPrevio: string | null = null;
    effect(() => {
      const estado = this.sesion.estado();
      const usuario = this.sesion.usuario();
      untracked(() => {
        const salida = estado === 'sin-sesion' || estado === 'terminal-no-autorizada';
        if (!salida) {
          hubo = true;
          if (!this.superposicion && !this.pidiendo) this.pedirSuperposicion();
        }
        // TODA salida (cierre, PC revocada o suspendida, otro usuario): nada de lo abierto queda sobre la pantalla de
        // acceso, ni siquiera un diálogo de confirmación; y nada que llegue tarde abre otra cosa (IT-029).
        if (salida && hubo) {
          // Primero se bloquea y después se cierra: un suscriptor que, al cerrarse su panel, intente abrir otro recibe una
          // referencia ya cerrada y no deja nada sobre la pantalla de acceso (IT-030, revisión de IT-029).
          fuera = true;
          this.bloqueo = true;
          this.superposicion?.bloquear(true);
          this.superposicion?.cerrarTodo();
          this.notificaciones.limpiar();
        }
        if (usuarioPrevio && usuario && usuario !== usuarioPrevio) this.superposicion?.cerrarTodo();
        usuarioPrevio = estado === 'sin-sesion' ? null : (usuario ?? usuarioPrevio);
        if (estado === 'activa') fuera = false;
        // Con la pantalla bloqueada o por reautenticar el contenido ya abierto queda inaccesible (lo cubre el cascarón);
        // aquí además no se abre nada nuevo.
        this.bloqueo = fuera || estado === 'bloqueada' || estado === 'reautenticacion';
        this.superposicion?.bloquear(this.bloqueo);
        if (estado === 'sin-sesion' && hubo) {
          hubo = false;
          void this.router.navigateByUrl('/', { replaceUrl: true });
        }
      });
    });
  }

  /** Trae el servicio de superposiciones (carga diferida). Si la carga falla, lo reintenta una vez más tarde. */
  private pedirSuperposicion(intento = 1): void {
    this.pidiendo = true;
    import('@ui/superposicion/superposicion.servicio')
      .then((m) => {
        const servicio = this.injector.get(m.SuperposicionServicio);
        servicio.bloquear(this.bloqueo);
        this.superposicion = servicio;
        this.pidiendo = false;
      })
      .catch(() => {
        this.pidiendo = false;
        if (intento < 3)
          setTimeout(
            () => !this.superposicion && this.pedirSuperposicion(intento + 1),
            2000 * intento,
          );
      });
  }
}
