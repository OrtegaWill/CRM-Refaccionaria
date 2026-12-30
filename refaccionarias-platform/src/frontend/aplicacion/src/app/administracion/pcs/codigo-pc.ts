import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { formatearFechaHora } from '@nucleo';
import { Aviso, Boton, DATOS_SUPERPOSICION, NotificacionServicio, RefSuperposicion } from '@ui';

/**
 * Cajita de un solo uso: quien abre el diálogo deja aquí el código y el diálogo lo toma y la vacía de
 * inmediato. Así el código no queda en los datos de la superposición ni en la pantalla que lo abrió.
 */
export interface SecretoDeUnaVez {
  valor: string | null;
}

export interface DatosDeCodigo {
  readonly nombre: string;
  readonly venceEn: string;
  readonly secreto: SecretoDeUnaVez;
  /**
   * IT-851 e IT-1064: una PC del método nuevo, o una PC nueva (pendiente), usa el código en el programa de
   * autorización de Windows (`autorizar-equipo`), no en la página.
   */
  readonly enGuion?: boolean;
  /** IT-1118: teléfono o tableta; el código se escribe en `/autorizar-equipo`. */
  readonly enMovil?: boolean;
}

/**
 * Muestra el código de activación UNA sola vez, con su vencimiento (IT-017, criterio 6; SPEC-SYN-001
 * §7: 8 dígitos, un solo uso, 15 minutos). Vive solo en una señal de este componente: al cerrarse
 * (Listo, Esc, fondo o cierre de sesión) se vacía y no queda en el estado de ninguna pantalla ni en
 * ningún almacenamiento del navegador.
 */
@Component({
  selector: 'app-codigo-pc',
  imports: [Aviso, Boton],
  template: `
    <div class="formulario">
      <ui-aviso tono="advertencia" titulo="Anótelo ahora">
        Este código no se vuelve a mostrar.
        @if (datos.enMovil) {
          Escríbalo en el teléfono o tableta <strong>{{ datos.nombre }}</strong>: abra ahí la
          dirección del sistema seguida de <em>/autorizar-equipo</em> (en iPhone o iPad con Safari;
          en Android con Chrome). Antes, el equipo debe confiar en el servidor de la sucursal.
        } @else if (datos.enGuion) {
          Escríbalo en <strong>{{ datos.nombre }}</strong> al correr el programa
          <em>autorizar-equipo</em> (lo explica la guía «Autorizar equipos»).
        } @else {
          Escríbalo en <strong>{{ datos.nombre }}</strong>, en la pantalla «Activar esta
          computadora».
        }
        Se usa una sola vez.
      </ui-aviso>
      <output class="secreto" data-codigo aria-label="Código de activación">{{ codigo() }}</output>
      <p class="texto" data-vencimiento>Vence el {{ vence }}.</p>
      @if (aviso(); as texto) {
        <p class="texto" role="status">{{ texto }}</p>
      }
      <div class="acciones">
        <button uiBoton type="button" (click)="copiar()">Copiar</button>
        <button uiBoton type="button" variante="primario" (click)="ref.cerrar()">Listo</button>
      </div>
    </div>
  `,
  styleUrl: '../compartido/estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CodigoPc {
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeCodigo;
  protected readonly ref = inject(RefSuperposicion);
  private readonly notificaciones = inject(NotificacionServicio);

  protected readonly codigo = signal(this.datos.secreto.valor ?? '');
  protected readonly aviso = signal<string | null>(null);
  protected readonly vence = formatearFechaHora(this.datos.venceEn);

  constructor() {
    this.datos.secreto.valor = null;
    inject(DestroyRef).onDestroy(() => this.codigo.set(''));
  }

  protected async copiar(): Promise<void> {
    try {
      await navigator.clipboard.writeText(this.codigo());
      this.notificaciones.mostrar('Código copiado');
    } catch {
      this.aviso.set('No se pudo copiar de forma automática: anótelo a mano.');
    }
  }
}
