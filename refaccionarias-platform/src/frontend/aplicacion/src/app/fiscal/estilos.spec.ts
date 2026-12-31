import { ChangeDetectionStrategy, Component, ViewEncapsulation } from '@angular/core';
import { TestBed } from '@angular/core/testing';

/** IT-916: el encabezado fijo de `.desplazable` (Fiscal) queda sobre las filas con la escala de capas de tokens.css. */
@Component({
  selector: 'app-prueba-desplazable',
  template: `<div class="desplazable">
    <table class="tabla-simple">
      <thead>
        <tr>
          <th>Clave</th>
        </tr>
      </thead>
      <tbody>
        <tr>
          <td>Uno</td>
        </tr>
      </tbody>
    </table>
  </div>`,
  // Sin encapsular, para que los tokens de :root de tokens.css lleguen al documento de la prueba.
  styleUrls: ['../../../../bibliotecas/ui/tokens/tokens.css', './estilos.css'],
  encapsulation: ViewEncapsulation.None,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
class PruebaDesplazable {}

describe('Fiscal: encabezado fijo de .desplazable (IT-916)', () => {
  it('el encabezado tiene una capa definida, no auto', () => {
    const f = TestBed.createComponent(PruebaDesplazable);
    f.detectChanges();
    document.body.appendChild(f.nativeElement);
    const th = (f.nativeElement as HTMLElement).querySelector('thead th') as HTMLElement;
    const estilo = getComputedStyle(th);
    expect(estilo.position).toBe('sticky');
    expect(estilo.zIndex).not.toBe('auto');
    expect(estilo.zIndex).toBe('2');
  });
});
