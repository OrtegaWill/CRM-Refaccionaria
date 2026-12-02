import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { Boton, Campo, DATOS_SUPERPOSICION, RefSuperposicion, SuperposicionServicio } from '@ui';

export interface DatosDeMotivo {
  readonly titulo: string;
  readonly mensaje: string;
  readonly textoConfirmar: string;
  /** Sin motivo no se habilita la acción (inactivar, bloquear, desactivar, cambiar condiciones). */
  readonly obligatorio: boolean;
  readonly destructiva?: boolean;
}

/**
 * Diálogo que pide el motivo de una acción sensible (BR-CORE-003: bloquear, inactivar y cambiar
 * condiciones guardan el motivo en bitácora). Se cierra con el motivo escrito; Esc o «Cancelar» cierran sin
 * resultado y quien lo abrió no llama al servidor.
 */
@Component({
  selector: 'app-motivo',
  imports: [Boton, Campo],
  template: `
    <form class="formulario" novalidate (submit)="confirmar($event)">
      <p class="texto" data-mensaje>{{ datos.mensaje }}</p>
      <ui-campo etiqueta="Motivo" [(valor)]="motivo" [error]="error()" />
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(undefined)">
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
  styleUrl: '../administracion/compartido/estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Motivo {
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeMotivo;
  protected readonly ref = inject<RefSuperposicion<string>>(RefSuperposicion);
  protected readonly motivo = signal('');
  protected readonly error = signal<string | null>(null);
  protected readonly habilitada = computed(() => !this.datos.obligatorio || !!this.motivo().trim());

  protected confirmar(evento: Event): void {
    evento.preventDefault();
    if (!this.habilitada()) {
      this.error.set('Escribe el motivo.');
      return;
    }
    this.ref.cerrar(this.motivo().trim());
  }
}

/** Pide el motivo; devuelve el texto escrito (puede ser vacío si no es obligatorio) o `null` si cancelaron. */
export async function pedirMotivo(
  superposicion: SuperposicionServicio,
  datos: DatosDeMotivo,
): Promise<string | null> {
  const ref = superposicion.abrirDialogo<string, DatosDeMotivo>(Motivo, {
    titulo: datos.titulo,
    datos,
    rol: 'alertdialog',
  });
  const r = await firstValueFrom(ref.cerrado);
  return r === undefined ? null : r;
}
