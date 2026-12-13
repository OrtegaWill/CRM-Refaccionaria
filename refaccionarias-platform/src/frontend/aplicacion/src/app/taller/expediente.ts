import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { ExpedienteContenido } from './expediente-contenido';

/** Ruta del expediente de una unidad (SPEC-TAL-001 §6.1 punto 8). */
@Component({
  selector: 'app-taller-expediente',
  imports: [ExpedienteContenido, RouterLink],
  template: `
    <section class="pagina" aria-labelledby="titulo-expediente">
      <header class="encabezado">
        <h2 id="titulo-expediente">Expediente de la unidad</h2>
        <a class="enlace-accion" routerLink="/taller/ordenes">Ver las órdenes</a>
      </header>
      <app-taller-expediente-contenido [unidadId]="id" />
    </section>
  `,
  styleUrls: ['./estilos.css', './ficha.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ExpedienteDeUnidad {
  protected readonly id = inject(ActivatedRoute).snapshot.paramMap.get('id') ?? '';
}
