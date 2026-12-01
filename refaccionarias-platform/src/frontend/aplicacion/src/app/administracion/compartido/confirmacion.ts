import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { Boton, Campo, DATOS_SUPERPOSICION, RefSuperposicion, SuperposicionServicio } from '@ui';

export interface DatosDeConfirmacion {
  readonly titulo: string;
  readonly mensaje: string;
  readonly textoConfirmar: string;
  /** La acción es destructiva o irreversible: el botón es rojo y el foco cae en «Cancelar». */
  readonly destructiva?: boolean;
  /** Confirmación reforzada: hay que escribir este texto para habilitar la acción (por ejemplo, la baja). */
  readonly palabraClave?: string;
}

/**
 * Diálogo de confirmación de una acción (diseno-interfaz.md §4 y §9). Se cierra con `true` solo al
 * confirmar; Esc, el fondo, «Cancelar» y la X cierran sin resultado y quien lo abrió no llama al servidor.
 */
@Component({
  selector: 'app-confirmacion',
  imports: [Boton, Campo],
  template: `
    <form class="formulario" novalidate (submit)="confirmar($event)">
      <p class="texto" data-mensaje>{{ datos.mensaje }}</p>
      @if (datos.palabraClave) {
        <ui-campo [etiqueta]="etiquetaClave()" [(valor)]="escrito" />
      }
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(false)">
          Cancelar
        </button>
        <button
          uiBoton
          type="submit"
          [variante]="datos.destructiva ? 'destructivo' : 'primario'"
          [disabled]="!habilitada()"
        >
          {{ datos.textoConfirmar }}
        </button>
      </div>
    </form>
  `,
  styleUrl: './estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Confirmacion {
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeConfirmacion;
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  protected readonly escrito = signal('');
  protected readonly etiquetaClave = computed(
    () => `Escribe «${this.datos.palabraClave}» para confirmar`,
  );
  protected readonly habilitada = computed(
    () => !this.datos.palabraClave || this.escrito().trim() === this.datos.palabraClave,
  );

  protected confirmar(evento: Event): void {
    evento.preventDefault();
    if (this.habilitada()) this.ref.cerrar(true);
  }
}

/** Abre la confirmación y dice si la persona confirmó. Cancelar, Esc o el fondo devuelven `false`. */
export async function confirmar(
  superposicion: SuperposicionServicio,
  datos: DatosDeConfirmacion,
): Promise<boolean> {
  const ref = superposicion.abrirDialogo<boolean, DatosDeConfirmacion>(Confirmacion, {
    titulo: datos.titulo,
    datos,
    rol: 'alertdialog',
  });
  return (await firstValueFrom(ref.cerrado)) === true;
}
