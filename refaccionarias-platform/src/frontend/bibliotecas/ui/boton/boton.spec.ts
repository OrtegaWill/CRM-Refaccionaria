import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { LucidePlus, LucideTrash } from '@lucide/angular';
import { violacionesAxe } from '../pruebas/axe';
import { textoDeEstilos } from '../pruebas/estilos';
import { Boton, TamanoBoton, VarianteBoton } from './boton';

@Component({
  imports: [Boton],
  template: `
    <button
      uiBoton
      [variante]="variante"
      [tamano]="tamano"
      [disabled]="deshabilitado"
      (click)="clics = clics + 1"
    >
      Guardar
    </button>
  `,
})
class Anfitrion {
  variante: VarianteBoton = 'secundario';
  tamano: TamanoBoton = 'normal';
  deshabilitado = false;
  clics = 0;
}

@Component({
  imports: [Boton],
  template: `<button uiBoton [soloIcono]="true" [icono]="icono" [attr.aria-label]="etiqueta">
    Texto oculto
  </button>`,
})
class AnfitrionSoloIcono {
  icono = LucideTrash;
  etiqueta: string | null = null;
}

@Component({
  imports: [Boton],
  template: `<button uiBoton [icono]="icono">Agregar</button>`,
})
class AnfitrionConIcono {
  icono: typeof LucidePlus | typeof LucideTrash = LucidePlus;
}

function montar(ajuste: (a: Anfitrion) => void = () => undefined) {
  const f = TestBed.createComponent(Anfitrion);
  ajuste(f.componentInstance);
  f.detectChanges();
  const boton: HTMLButtonElement = f.nativeElement.querySelector('button');
  return { f, boton };
}

/** Estados de botón de diseno-interfaz.md §4. */
describe('Boton (IT-002, criterio 6; diseno-interfaz.md §4)', () => {
  for (const v of ['primario', 'secundario', 'fantasma', 'destructivo'] as VarianteBoton[]) {
    it(`variante ${v}: se marca y no tiene violaciones de axe`, async () => {
      const { f, boton } = montar((a) => (a.variante = v));
      expect(boton.getAttribute('data-variante')).toBe(v);
      expect(await violacionesAxe(f.nativeElement)).toEqual([]);
    });
  }

  for (const t of ['compacto', 'normal', 'tactil', 'principal'] as TamanoBoton[]) {
    it(`tamaño ${t}: se marca y no tiene violaciones de axe`, async () => {
      const { f, boton } = montar((a) => (a.tamano = t));
      expect(boton.getAttribute('data-tamano')).toBe(t);
      expect(await violacionesAxe(f.nativeElement)).toEqual([]);
    });
  }

  it('deshabilitado: no recibe clics y axe no marca violaciones', async () => {
    const { f, boton } = montar((a) => (a.deshabilitado = true));
    boton.click();
    expect(boton.disabled).toBe(true);
    expect(f.componentInstance.clics).toBe(0);
    expect(await violacionesAxe(f.nativeElement)).toEqual([]);
  });

  it('habilitado: responde al clic', () => {
    const { f, boton } = montar();
    boton.click();
    expect(f.componentInstance.clics).toBe(1);
  });

  it('foco: se puede enfocar con teclado y el estilo de foco usa el token --focus', async () => {
    const { f, boton } = montar();
    boton.focus();
    expect(document.activeElement).toBe(boton);
    expect(textoDeEstilos()).toMatch(/:focus-visible[^}]*var\(--focus\)/);
    expect(await violacionesAxe(f.nativeElement)).toEqual([]);
  });

  it('con icono y texto: el icono es decorativo (aria-hidden) y el texto da el nombre', async () => {
    const f = TestBed.createComponent(AnfitrionConIcono);
    f.detectChanges();
    const svg = f.nativeElement.querySelector('button svg');
    expect(svg).not.toBeNull();
    expect(svg.getAttribute('aria-hidden')).toBe('true');
    expect(await violacionesAxe(f.nativeElement)).toEqual([]);
  });

  // IT-882 (DEC-317): el icono se dibuja como datos, sin LucideDynamicIcon; cada icono conserva su clase de Lucide.
  for (const [nombre, icono] of [
    ['plus', LucidePlus],
    ['trash', LucideTrash],
  ] as const) {
    it(`con icono ${nombre}: el SVG lleva lucide-${nombre} y sus trazos (IT-882)`, () => {
      const f = TestBed.createComponent(AnfitrionConIcono);
      f.componentInstance.icono = icono;
      f.detectChanges();
      const svg: SVGElement = f.nativeElement.querySelector('button svg');
      expect(svg.classList[0]).toBe('lucide');
      expect(svg.classList.contains(`lucide-${nombre}`)).toBe(true);
      expect(svg.getAttribute('width')).toBe('1.15em');
      expect(svg.getAttribute('viewBox')).toBe('0 0 24 24');
      expect(svg.querySelectorAll('path').length).toBe(icono.icon.node.length);
    });
  }

  it('solo icono con aria-label: pasa y axe no marca violaciones', async () => {
    const f = TestBed.createComponent(AnfitrionSoloIcono);
    f.componentInstance.etiqueta = 'Eliminar línea';
    f.detectChanges();
    expect(await violacionesAxe(f.nativeElement)).toEqual([]);
  });

  it('solo icono sin aria-label: falla (diseno-interfaz.md §4)', () => {
    const f = TestBed.createComponent(AnfitrionSoloIcono);
    expect(() => f.detectChanges()).toThrowError(/aria-label/);
  });

  it('un botón con solo icono sin nombre accesible lo detecta también axe (button-name)', async () => {
    const cont = document.createElement('div');
    cont.innerHTML = '<button><svg aria-hidden="true"></svg></button>';
    document.body.appendChild(cont);
    const v = await violacionesAxe(cont);
    cont.remove();
    expect(v.some((x) => x.startsWith('button-name'))).toBe(true);
  });
  it('hover del primario: fondo y borde --primary-hover con texto --on-primary (SC-005, M-8)', () => {
    montar((a) => (a.variante = 'primario'));
    const css = textoDeEstilos();
    const regla = css.match(/data-variante=["']?primario["']?[^{}]*:hover[^{}]*\{([^}]*)\}/);
    expect(regla, 'debe existir la regla de hover del primario').not.toBeNull();
    expect(regla![1]).toMatch(/background:\s*var\(--primary-hover\)/);
    expect(regla![1]).toMatch(/border-color:\s*var\(--primary-hover\)/);
    // El texto no cambia en hover: sigue el --on-primary de la regla base del primario.
    expect(regla![1]).not.toMatch(/(?<!-)color:/);
    expect(css).toMatch(
      /data-variante=["']?primario["']?[^{}]*\{[^}]*color:\s*var\(--on-primary\)/,
    );
  });
});
