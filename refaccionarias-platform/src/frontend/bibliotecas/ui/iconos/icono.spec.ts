import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import {
  LucideBell,
  LucideDynamicIcon,
  LucideLock,
  LucideLogOut,
  LucideMoon,
  LucidePlus,
  LucideSearch,
  LucideSun,
  LucideTrash,
  LucideX,
  type LucideIconInput,
} from '@lucide/angular';
import { ICONO_ADVERTENCIA, ICONO_CORRECTO } from './iconos-de-aviso';
import { Icono, IconoUi } from './icono';

@Component({
  imports: [Icono, LucideDynamicIcon],
  template: `
    <span class="lucide-ref"
      ><svg [lucideIcon]="icono()" size="1.15em" aria-hidden="true"></svg
    ></span>
    <span class="propio"><svg [uiIcono]="propio" size="1.15em" aria-hidden="true"></svg></span>
  `,
})
class Anfitrion {
  readonly icono = signal<LucideIconInput>(LucidePlus);
  // Los iconos de la aplicación son componentes o datos, nunca nombres sueltos: el mismo valor sirve a los dos.
  get propio(): IconoUi {
    return this.icono() as IconoUi;
  }
}

/** Elemento con sus atributos ordenados, sin los que agrega Angular: lo que decide cómo se pinta. */
function forma(el: Element): string {
  const atributos = Array.from(el.attributes)
    .filter((a) => !a.name.startsWith('_ng') && !a.name.startsWith('ng-'))
    .map((a) => `${a.name}=${a.value}`)
    .sort();
  const hijos = Array.from(el.children).map(forma);
  return `${el.namespaceURI}|${el.localName}[${atributos.join(',')}](${hijos.join(';')})`;
}

function montar(icono: LucideIconInput) {
  const f = TestBed.createComponent(Anfitrion);
  f.componentInstance.icono.set(icono);
  f.detectChanges();
  const ref: SVGElement = f.nativeElement.querySelector('.lucide-ref svg');
  const propio: SVGElement = f.nativeElement.querySelector('.propio svg');
  return { f, ref, propio };
}

// Los iconos que hoy reciben `ui-boton` y `ui-campo` en la aplicación, más dos de `ui-aviso` (datos con alias).
const CASOS: Record<string, LucideIconInput> = {
  plus: LucidePlus,
  search: LucideSearch,
  trash: LucideTrash,
  x: LucideX,
  bell: LucideBell,
  lock: LucideLock,
  'log-out': LucideLogOut,
  moon: LucideMoon,
  sun: LucideSun,
  'circle-check': ICONO_CORRECTO,
  'triangle-exclamation-point': ICONO_ADVERTENCIA,
};

describe('Icono como datos (IT-882, DEC-317)', () => {
  for (const [nombre, icono] of Object.entries(CASOS)) {
    it(`${nombre}: el SVG es el mismo que dibuja LucideDynamicIcon (atributos, clases e hijos)`, () => {
      const { ref, propio } = montar(icono);
      expect(propio.classList.contains(`lucide-${nombre}`)).toBe(true);
      expect(propio.children.length).toBeGreaterThan(0);
      expect(forma(propio)).toBe(forma(ref));
    });
  }

  it('al cambiar el icono cambia el dibujo y no quedan trazos del anterior', () => {
    const { f, ref, propio } = montar(LucideMoon);
    f.componentInstance.icono.set(LucideSun);
    f.detectChanges();
    expect(propio.classList.contains('lucide-sun')).toBe(true);
    expect(propio.classList.contains('lucide-moon')).toBe(false);
    expect(forma(propio)).toBe(forma(ref));
  });
});
