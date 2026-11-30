import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { LucideMoon, LucideSun } from '@lucide/angular';
import { TemaServicio } from '@nucleo';
import { Boton } from '@ui';

/**
 * Marco vacío del cascarón (IT-002, T4): barra superior, riel, área de trabajo y barra de estado,
 * con las medidas de estructura de tokens.css. Sin sesión, sin menú real y sin datos: el menú por
 * permisos y el servicio de atajos llegan con el cascarón completo (paso 7 de SPEC-CORE-001).
 */
@Component({
  selector: 'app-cascaron',
  imports: [RouterOutlet, Boton],
  templateUrl: './cascaron.html',
  styleUrl: './cascaron.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Cascaron {
  protected readonly tema = inject(TemaServicio);

  protected readonly iconoTema = computed(() =>
    this.tema.tema() === 'claro' ? LucideMoon : LucideSun,
  );
  protected readonly etiquetaTema = computed(() =>
    this.tema.tema() === 'claro' ? 'Cambiar a tema oscuro' : 'Cambiar a tema claro',
  );
}
