import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { formatearFechaHora } from '@nucleo';
import { Aviso, Boton, DATOS_SUPERPOSICION, NotificacionServicio, RefSuperposicion } from '@ui';

/**
 * Cajita de un solo uso: quien abre el diálogo deja aquí la contraseña y el diálogo la toma y la
 * vacía de inmediato. Así la temporal no queda en los datos de la superposición.
 */
export interface SecretoDeUnaVez {
  valor: string | null;
}

export interface DatosDeTemporal {
  readonly acceso: string;
  readonly venceEn: string | null;
  readonly secreto: SecretoDeUnaVez;
}

/**
 * Muestra la contraseña temporal UNA sola vez (IT-016, criterio 3; DEC-085). Vive solo en una señal
 * de este componente: al cerrarse (Listo, Esc, fondo o cierre de sesión) se vacía y no queda en el
 * estado de ninguna pantalla ni en ningún almacenamiento del navegador.
 */
@Component({
  selector: 'app-contrasena-temporal',
  imports: [Aviso, Boton],
  template: `
    <div class="formulario">
      <ui-aviso tono="advertencia" titulo="Cópiela ahora">
        Esta contraseña no se vuelve a mostrar. Entréguela a <strong>{{ datos.acceso }}</strong> en
        persona: tendrá que cambiarla al entrar.
      </ui-aviso>
      <output class="secreto" data-temporal aria-label="Contraseña temporal">{{
        contrasena()
      }}</output>
      @if (vence(); as texto) {
        <p class="texto" data-vencimiento>Vence el {{ texto }}.</p>
      }
      @if (aviso(); as texto) {
        <p class="texto" role="status">{{ texto }}</p>
      }
      <div class="acciones">
        <button uiBoton type="button" (click)="copiar()">Copiar</button>
        <button uiBoton type="button" variante="primario" (click)="ref.cerrar()">Listo</button>
      </div>
    </div>
  `,
  styleUrl: './estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ContrasenaTemporal {
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeTemporal;
  protected readonly ref = inject(RefSuperposicion);
  private readonly notificaciones = inject(NotificacionServicio);

  protected readonly contrasena = signal(this.datos.secreto.valor ?? '');
  protected readonly aviso = signal<string | null>(null);
  protected readonly vence = signal(
    this.datos.venceEn ? formatearFechaHora(this.datos.venceEn) : null,
  );

  constructor() {
    // La cajita queda vacía en cuanto se toma el valor, y la señal se vacía al destruir el diálogo.
    this.datos.secreto.valor = null;
    inject(DestroyRef).onDestroy(() => this.contrasena.set(''));
  }

  protected async copiar(): Promise<void> {
    try {
      await navigator.clipboard.writeText(this.contrasena());
      this.notificaciones.mostrar('Contraseña copiada');
    } catch {
      this.aviso.set('No se pudo copiar de forma automática: selecciónela y cópiela a mano.');
    }
  }
}
