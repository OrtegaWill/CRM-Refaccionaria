import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { LucideSearch, LucideX } from '@lucide/angular';
import { violacionesAxe } from '../pruebas/axe';
import { textoDeEstilos } from '../pruebas/estilos';
import { Campo } from './campo';

@Component({
  imports: [Campo],
  template: `
    <ui-campo
      etiqueta="Nombre"
      [(valor)]="valor"
      [error]="error"
      [deshabilitado]="deshabilitado"
      [icono]="icono"
      [autocompletado]="autocompletado"
      marcador="Nombre o razón social"
    />
  `,
})
class Anfitrion {
  valor = '';
  error: string | null = null;
  deshabilitado = false;
  icono: typeof LucideSearch | typeof LucideX | null = null;
  autocompletado: string | null = null;
}

function montar(ajuste: (a: Anfitrion) => void = () => undefined) {
  const f = TestBed.createComponent(Anfitrion);
  ajuste(f.componentInstance);
  f.detectChanges();
  const input: HTMLInputElement = f.nativeElement.querySelector('input');
  return { f, input };
}

describe('Campo (IT-002, criterio 6; diseno-interfaz.md §4)', () => {
  it('normal: la etiqueta va arriba y está enlazada al input; axe sin violaciones', async () => {
    const { f, input } = montar();
    const label: HTMLLabelElement = f.nativeElement.querySelector('label');
    expect(label.textContent).toContain('Nombre');
    expect(label.htmlFor).toBe(input.id);
    expect(input.getAttribute('aria-invalid')).toBeNull();
    expect(await violacionesAxe(f.nativeElement)).toEqual([]);
  });

  it('escribir actualiza el valor enlazado', () => {
    const { f, input } = montar();
    input.value = 'Transportes del Sur';
    input.dispatchEvent(new Event('input'));
    f.detectChanges();
    expect(f.componentInstance.valor).toBe('Transportes del Sur');
  });

  it('foco: el input recibe el foco y el estilo usa los tokens --primary y --focus-soft', async () => {
    const { f, input } = montar();
    input.focus();
    expect(document.activeElement).toBe(input);
    const css = textoDeEstilos();
    expect(css).toMatch(/input[^{]*:focus\s*\{[^}]*var\(--primary\)/);
    expect(css).toMatch(/input[^{]*:focus\s*\{[^}]*var\(--focus-soft\)/);
    expect(await violacionesAxe(f.nativeElement)).toEqual([]);
  });

  it('error: muestra el mensaje debajo, marca aria-invalid y lo enlaza con aria-describedby', async () => {
    const { f, input } = montar((a) => (a.error = 'Escribe el nombre para registrar al cliente.'));
    const mensaje: HTMLElement = f.nativeElement.querySelector('.error');
    expect(mensaje.textContent).toContain('Escribe el nombre para registrar al cliente.');
    expect(mensaje.getAttribute('role')).toBe('alert');
    expect(input.getAttribute('aria-invalid')).toBe('true');
    expect(input.getAttribute('aria-describedby')).toBe(mensaje.id);
    // El mensaje queda después del control (debajo).
    expect(input.compareDocumentPosition(mensaje) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(await violacionesAxe(f.nativeElement)).toEqual([]);
  });

  it('deshabilitado: el input queda deshabilitado y axe no marca violaciones', async () => {
    const { f, input } = montar((a) => (a.deshabilitado = true));
    expect(input.disabled).toBe(true);
    expect(await violacionesAxe(f.nativeElement)).toEqual([]);
  });

  it('con icono al inicio: muestra el icono decorativo antes del input', async () => {
    const { f, input } = montar((a) => (a.icono = LucideSearch));
    const svg = f.nativeElement.querySelector('.control svg');
    expect(svg).not.toBeNull();
    expect(svg.getAttribute('aria-hidden')).toBe('true');
    expect(svg.compareDocumentPosition(input) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(await violacionesAxe(f.nativeElement)).toEqual([]);
  });

  // IT-882 (DEC-317): el icono se dibuja como datos, sin LucideDynamicIcon; cada icono conserva su clase de Lucide.
  for (const [nombre, icono] of [
    ['search', LucideSearch],
    ['x', LucideX],
  ] as const) {
    it(`con icono ${nombre}: el SVG lleva lucide-${nombre} y sus trazos (IT-882)`, () => {
      const { f } = montar((a) => (a.icono = icono));
      const svg: SVGElement = f.nativeElement.querySelector('.control svg');
      expect(svg.classList[0]).toBe('lucide');
      expect(svg.classList.contains(`lucide-${nombre}`)).toBe(true);
      expect(svg.getAttribute('height')).toBe('1.15em');
      expect(svg.children.length).toBe(icono.icon.node.length);
    });
  }

  it('IT-973: autocompletado se refleja en el atributo autocomplete del control', () => {
    const { input } = montar((a) => (a.autocompletado = 'new-password'));
    expect(input.getAttribute('autocomplete')).toBe('new-password');
  });

  it('IT-973: sin autocompletado no se emite el atributo (ni «undefined» ni vacío)', () => {
    expect(montar().input.hasAttribute('autocomplete')).toBe(false);
    expect(montar((a) => (a.autocompletado = '')).input.hasAttribute('autocomplete')).toBe(false);
  });

  it('dos campos tienen identificadores distintos', () => {
    const a = montar().input.id;
    const b = montar().input.id;
    expect(a).not.toBe(b);
  });
});
