import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { Boton, EstadoVacio } from '@ui';
import { PaletaServicio } from '../paleta/paleta.servicio';

/**
 * Lugar de las pantallas que aún no existen (POS y administración: entregas posteriores). Evita
 * que el riel lleve a una ruta rota; no tiene lógica de negocio. La siguiente acción es abrir la
 * paleta de comandos.
 */
@Component({
  selector: 'app-pantalla-pendiente',
  imports: [Boton, EstadoVacio],
  template: `
    <h1 class="titulo">{{ titulo }}</h1>
    @if (esInicio) {
      <ui-estado-vacio
        variante="sin-datos"
        titulo="Elige una sección del menú"
        descripcion="Usa el menú de la izquierda o la paleta de comandos para empezar."
      >
        <button uiBoton accion type="button" (click)="paleta.abrir()">
          Abrir la paleta de comandos
        </button>
      </ui-estado-vacio>
    } @else {
      <ui-estado-vacio variante="sin-datos" titulo="Esta pantalla llega en una entrega posterior">
        <button uiBoton accion type="button" (click)="paleta.abrir()">
          Abrir la paleta de comandos
        </button>
      </ui-estado-vacio>
    }
  `,
  styles: '.titulo { margin: 0 0 var(--space-4); font: var(--text-title); }',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PantallaPendiente {
  protected readonly paleta = inject(PaletaServicio);
  protected readonly titulo = inject(ActivatedRoute).snapshot.data['titulo'] ?? 'Inicio';
  /** El inicio no anuncia entregas futuras (IT-035, H5): dice cómo empezar. */
  protected readonly esInicio = this.titulo === 'Inicio';
}
