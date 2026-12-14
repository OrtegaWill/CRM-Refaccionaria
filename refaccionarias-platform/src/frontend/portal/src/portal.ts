import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';

/** Raíz del portal: las rutas de la biblioteca `portal` se montan en `/`. */
@Component({
  selector: 'app-portal',
  imports: [RouterOutlet],
  template: '<router-outlet />',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Portal {}
