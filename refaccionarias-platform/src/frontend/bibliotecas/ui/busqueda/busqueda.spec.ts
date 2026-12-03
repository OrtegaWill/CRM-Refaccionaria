import { Component, viewChild } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '../pruebas/axe';
import { textoDeEstilos } from '../pruebas/estilos';
import { Busqueda, TamanoBusqueda } from './busqueda';

@Component({
  imports: [Busqueda],
  template: `
    <ui-busqueda
      etiqueta="Buscar en la lista"
      marcador="Código o descripción"
      [tamano]="tamano"
      [atajo]="atajo"
      [retardo]="retardo"
      [deshabilitado]="deshabilitado"
      [(valor)]="valor"
      (buscar)="buscadas.push($event)"
      (accion)="acciones.push($event)"
    />
  `,
})
class Anfitrion {
  readonly busqueda = viewChild.required(Busqueda);
  tamano: TamanoBusqueda = 'lista';
  atajo: string | null = null;
  retardo = 250;
  deshabilitado = false;
  valor = '';
  buscadas: string[] = [];
  acciones: string[] = [];
}

function montar(ajuste: (a: Anfitrion) => void = () => undefined) {
  const f = TestBed.createComponent(Anfitrion);
  ajuste(f.componentInstance);
  f.detectChanges();
  const input: HTMLInputElement = f.nativeElement.querySelector('input');
  const escribir = (texto: string) => {
    input.value = texto;
    input.dispatchEvent(new Event('input'));
    f.detectChanges();
  };
  const enter = () => {
    input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    f.detectChanges();
  };
  return { f, input, escribir, enter, a: f.componentInstance };
}

describe('Busqueda (IT-006 T3, criterio 6; diseno-interfaz.md §4 y §5)', () => {
  afterEach(() => vi.useRealTimers());

  for (const tamano of ['principal', 'lista'] as TamanoBusqueda[]) {
    it(`tamaño ${tamano}: se marca, tiene etiqueta accesible, icono decorativo y axe sin violaciones`, async () => {
      const { f, input } = montar((a) => (a.tamano = tamano));
      expect(f.nativeElement.querySelector('ui-busqueda').getAttribute('data-tamano')).toBe(tamano);
      const label: HTMLLabelElement = f.nativeElement.querySelector('label');
      expect(label.htmlFor).toBe(input.id);
      expect(label.textContent).toContain('Buscar en la lista');
      expect(input.type).toBe('search');
      expect(f.nativeElement.querySelector('.control svg')?.getAttribute('aria-hidden')).toBe(
        'true',
      );
      expect(await violacionesAxe(f.nativeElement)).toEqual([]);
    });
  }

  it('los altos de 52 y 34 px salen de --control-search y --control-search-sm', () => {
    montar();
    const css = textoDeEstilos();
    expect(css).toMatch(/height:\s*var\(--control-search-sm\)/);
    expect(css).toMatch(/height:\s*var\(--control-search\)/);
  });

  it('rótulo de tecla: muestra el atajo y lo declara con aria-keyshortcuts', async () => {
    const { f, input } = montar((a) => (a.atajo = 'F2'));
    expect(f.nativeElement.querySelector('kbd')?.textContent).toContain('F2');
    expect(input.getAttribute('aria-keyshortcuts')).toBe('F2');
    expect(await violacionesAxe(f.nativeElement)).toEqual([]);
  });

  it('sin atajo no dibuja el rótulo', () => {
    const { f, input } = montar();
    expect(f.nativeElement.querySelector('kbd')).toBeNull();
    expect(input.hasAttribute('aria-keyshortcuts')).toBe(false);
  });

  it('retardo: emite una sola vez, al terminar de escribir, con el último texto', () => {
    vi.useFakeTimers();
    const { escribir, a } = montar((x) => (x.retardo = 300));
    escribir('b');
    vi.advanceTimersByTime(200);
    escribir('bu');
    vi.advanceTimersByTime(200);
    escribir('buj');
    expect(a.buscadas).toEqual([]);
    vi.advanceTimersByTime(299);
    expect(a.buscadas).toEqual([]);
    vi.advanceTimersByTime(1);
    expect(a.buscadas).toEqual(['buj']);
    expect(a.valor).toBe('buj');
  });

  it('retardo 0: emite en cada pulsación', () => {
    const { escribir, a } = montar((x) => (x.retardo = 0));
    escribir('a');
    escribir('ab');
    expect(a.buscadas).toEqual(['a', 'ab']);
  });

  it('no repite el mismo texto seguido', () => {
    vi.useFakeTimers();
    const { escribir, a } = montar();
    escribir('x');
    vi.advanceTimersByTime(250);
    escribir('xy');
    escribir('x');
    vi.advanceTimersByTime(250);
    expect(a.buscadas).toEqual(['x']);
  });

  it('Enter: emite la acción con el texto actual y cancela el retardo pendiente', () => {
    vi.useFakeTimers();
    const { escribir, enter, a } = montar();
    escribir('7501234567890');
    enter();
    expect(a.acciones).toEqual(['7501234567890']);
    vi.advanceTimersByTime(1000);
    expect(a.buscadas).toEqual([]);
  });

  it('Enter cuenta como emitido: volver al texto anterior después de Enter vuelve a emitir', () => {
    vi.useFakeTimers();
    const { a, escribir, enter } = montar((x) => (x.retardo = 300));
    escribir('ab');
    vi.advanceTimersByTime(300);
    expect(a.buscadas).toEqual(['ab']);
    // «abc» queda con el retardo pendiente y Enter lo actúa: lo último actuado es «abc», no «ab».
    escribir('abc');
    enter();
    escribir('ab');
    vi.advanceTimersByTime(300);
    expect(a.acciones).toEqual(['abc']);
    expect(a.buscadas).toEqual(['ab', 'ab']);
  });

  it('Enter y después el mismo texto: no se vuelve a emitir lo que ya se actuó', () => {
    const { a, escribir, enter } = montar();
    escribir('xyz');
    enter();
    escribir('xyz');
    expect(a.buscadas).toEqual([]);
    expect(a.acciones).toEqual(['xyz']);
  });

  it('Enter con la búsqueda vacía emite texto vacío (la pantalla decide)', () => {
    const { enter, a } = montar();
    enter();
    expect(a.acciones).toEqual(['']);
  });

  it('limpiar: aparece solo con texto, borra, emite vacío de inmediato y devuelve el foco', async () => {
    const { f, input, escribir, a } = montar();
    expect(f.nativeElement.querySelector('button')).toBeNull();
    escribir('filtro');
    const boton: HTMLButtonElement = f.nativeElement.querySelector('button');
    expect(boton.getAttribute('aria-label')).toBe('Limpiar búsqueda');
    expect(await violacionesAxe(f.nativeElement)).toEqual([]);
    vi.useFakeTimers();
    boton.click();
    f.detectChanges();
    expect(a.valor).toBe('');
    expect(input.value).toBe('');
    expect(a.buscadas).toEqual(['']);
    expect(document.activeElement).toBe(input);
    expect(f.nativeElement.querySelector('button')).toBeNull();
    vi.advanceTimersByTime(1000);
    expect(a.buscadas).toEqual(['']);
  });

  it('foco: el campo recibe el foco y su estilo usa --primary y --focus-soft', async () => {
    const { f, input } = montar();
    input.focus();
    expect(document.activeElement).toBe(input);
    const css = textoDeEstilos();
    expect(css).toMatch(/:focus-within\s*\{[^}]*var\(--primary\)/);
    expect(css).toMatch(/:focus-within\s*\{[^}]*var\(--focus-soft\)/);
    // Un solo anillo: el del contenedor. Un segundo contorno en el campo se veía doble (IT-049, recorrido).
    expect(css).not.toMatch(/input[^{]*:focus-visible/);
    expect(await violacionesAxe(f.nativeElement)).toEqual([]);
  });

  it('enfocar(): pasa el foco al campo', () => {
    const { f, input } = montar();
    f.componentInstance.busqueda().enfocar();
    expect(document.activeElement).toBe(input);
  });

  it('deshabilitado: el campo no se edita, no hay botón de limpiar y axe no marca violaciones', async () => {
    const { f, input } = montar((a) => {
      a.deshabilitado = true;
      a.valor = 'algo';
    });
    expect(input.disabled).toBe(true);
    expect(f.nativeElement.querySelector('button')).toBeNull();
    expect(await violacionesAxe(f.nativeElement)).toEqual([]);
  });

  it('al destruirse cancela el retardo pendiente', () => {
    vi.useFakeTimers();
    const { f, escribir, a } = montar();
    escribir('pendiente');
    f.destroy();
    vi.advanceTimersByTime(1000);
    expect(a.buscadas).toEqual([]);
  });
});
