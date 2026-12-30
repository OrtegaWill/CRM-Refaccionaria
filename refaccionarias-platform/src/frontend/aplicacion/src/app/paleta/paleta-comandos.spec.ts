import { Component } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ComandosServicio } from '@nucleo';
import { SuperposicionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import { PaletaServicio } from './paleta.servicio';

/** IT-1030: la paleta de comandos (Ctrl K) por teclado, foco, aria y estado vacío (diseno-interfaz.md §7 y §9). */
@Component({ template: `<button id="abre">Abrir la paleta</button>` })
class Pantalla {}

/** jsdom no calcula geometría: el CDK ignora como "no visibles" los controles sin ella. */
function simularGeometria() {
  const original = Object.getOwnPropertyDescriptor(HTMLElement.prototype, 'offsetWidth');
  Object.defineProperty(HTMLElement.prototype, 'offsetWidth', {
    configurable: true,
    get: () => 1,
  });
  return () => {
    if (original) Object.defineProperty(HTMLElement.prototype, 'offsetWidth', original);
    else delete (HTMLElement.prototype as unknown as Record<string, unknown>)['offsetWidth'];
  };
}

function teclear(tecla: string, opciones: KeyboardEventInit = {}) {
  const evento = new KeyboardEvent('keydown', {
    key: tecla,
    keyCode: tecla === 'Escape' ? 27 : 0,
    bubbles: true,
    cancelable: true,
    ...opciones,
  });
  (document.activeElement ?? document.body).dispatchEvent(evento);
  return evento;
}

describe('Paleta de comandos (IT-1030)', () => {
  let restaurar: () => void;
  let f: ComponentFixture<Pantalla>;
  let ejecutados: { id: string; foco: string | null; abiertos: number }[];

  const dialogos = () => document.querySelectorAll('.cdk-overlay-container [role="dialog"]');
  const entrada = () =>
    document.querySelector('.cdk-overlay-container input[role="combobox"]') as HTMLInputElement;
  const opciones = () =>
    Array.from(document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="option"]'));
  const titulos = () => opciones().map((o) => o.querySelector('.titulo')?.textContent?.trim());
  const activa = () => opciones().filter((o) => o.getAttribute('aria-selected') === 'true');
  const vacio = () => document.querySelector('.cdk-overlay-container [role="status"]');
  const estable = async () => {
    f.detectChanges();
    await f.whenStable();
    f.detectChanges();
  };
  const abrir = async () => {
    TestBed.inject(PaletaServicio).abrir();
    await estable();
  };
  const escribir = async (texto: string) => {
    const e = entrada();
    e.value = texto;
    e.dispatchEvent(new Event('input', { bubbles: true }));
    await estable();
  };
  const pulsar = async (tecla: string, opciones?: KeyboardEventInit) => {
    const evento = teclear(tecla, opciones);
    await estable();
    return evento;
  };

  beforeEach(() => {
    restaurar = simularGeometria();
    f = TestBed.createComponent(Pantalla);
    f.detectChanges();
    ejecutados = [];
    const comando = (id: string, titulo: string, grupo: string) => ({
      id,
      titulo,
      grupo,
      ejecutar: () =>
        ejecutados.push({
          id,
          foco: document.activeElement?.id ?? null,
          abiertos: dialogos().length,
        }),
    });
    TestBed.inject(ComandosServicio).registrar(
      comando('prueba.alfa', 'Abrir alfa', 'Ir a'),
      comando('prueba.beta', 'Abrir beta', 'Ir a'),
      comando('prueba.gama', 'Bloquear gama', 'Sesión'),
    );
    (f.nativeElement.querySelector('#abre') as HTMLButtonElement).focus();
  });

  afterEach(() => {
    TestBed.inject(SuperposicionServicio).cerrarTodo();
    restaurar();
  });

  it('abrir deja el foco en la entrada, con todos los comandos y el primero activo', async () => {
    await abrir();
    expect(dialogos()).toHaveLength(1);
    expect(document.activeElement).toBe(entrada());
    expect(titulos()).toEqual(['Abrir alfa', 'Abrir beta', 'Bloquear gama']);
    expect(activa().map((o) => o.querySelector('.titulo')?.textContent?.trim())).toEqual([
      'Abrir alfa',
    ]);
  });

  it('aria-activedescendant y aria-selected apuntan siempre a la misma opción', async () => {
    await abrir();
    for (const tecla of ['ArrowDown', 'ArrowDown', 'ArrowUp', 'End', 'Home']) {
      await pulsar(tecla);
      const seleccionadas = activa();
      expect(seleccionadas).toHaveLength(1);
      expect(entrada().getAttribute('aria-activedescendant')).toBe(seleccionadas[0].id);
      expect(entrada().getAttribute('aria-controls')).toBe(
        document.querySelector('.cdk-overlay-container [role="listbox"]')?.id,
      );
    }
  });

  it('ArrowDown y ArrowUp dan la vuelta; Home y End van a los extremos', async () => {
    await abrir();
    const titulo = () => activa()[0].querySelector('.titulo')?.textContent?.trim();
    await pulsar('ArrowUp');
    expect(titulo()).toBe('Bloquear gama');
    await pulsar('ArrowDown');
    expect(titulo()).toBe('Abrir alfa');
    await pulsar('ArrowDown');
    await pulsar('ArrowDown');
    expect(titulo()).toBe('Bloquear gama');
    await pulsar('ArrowDown');
    expect(titulo()).toBe('Abrir alfa');
    await pulsar('End');
    expect(titulo()).toBe('Bloquear gama');
    await pulsar('Home');
    expect(titulo()).toBe('Abrir alfa');
  });

  it('las flechas no mueven el cursor de la entrada (preventDefault)', async () => {
    await abrir();
    expect((await pulsar('ArrowDown')).defaultPrevented).toBe(true);
    expect((await pulsar('Home')).defaultPrevented).toBe(true);
  });

  it('escribir filtra por título o grupo y vuelve la opción activa a la primera', async () => {
    await abrir();
    await pulsar('End');
    await escribir('abrir');
    expect(titulos()).toEqual(['Abrir alfa', 'Abrir beta']);
    expect(activa()[0].querySelector('.titulo')?.textContent?.trim()).toBe('Abrir alfa');
    await pulsar('ArrowDown');
    await escribir('ir a');
    expect(titulos()).toEqual(['Abrir alfa', 'Abrir beta']);
    expect(activa()[0].querySelector('.titulo')?.textContent?.trim()).toBe('Abrir alfa');
    await escribir('sesion');
    expect(titulos()).toEqual(['Bloquear gama']);
  });

  it('Enter ejecuta el comando activo después de cerrar, con el foco ya devuelto', async () => {
    await abrir();
    await pulsar('ArrowDown');
    await pulsar('Enter');
    expect(ejecutados).toEqual([{ id: 'prueba.beta', foco: 'abre', abiertos: 0 }]);
    expect(dialogos()).toHaveLength(0);
    expect(document.activeElement?.id).toBe('abre');
  });

  it('un clic en una opción también la ejecuta después de cerrar', async () => {
    await abrir();
    opciones()[2].click();
    await estable();
    expect(ejecutados).toEqual([{ id: 'prueba.gama', foco: 'abre', abiertos: 0 }]);
  });

  it('sin coincidencias: role=status con lo escrito, sin activedescendant, y Enter no ejecuta nada', async () => {
    await abrir();
    await escribir('zzz inexistente');
    expect(opciones()).toHaveLength(0);
    expect(vacio()?.textContent).toContain('«zzz inexistente»');
    expect(entrada().hasAttribute('aria-activedescendant')).toBe(false);
    await pulsar('Enter');
    expect(ejecutados).toEqual([]);
    expect(dialogos()).toHaveLength(1);
    await pulsar('ArrowDown');
    expect(opciones()).toHaveLength(0);
  });

  it('con resultados no hay mensaje de vacío', async () => {
    await abrir();
    expect(vacio()).toBeNull();
  });

  it('Esc cierra sin ejecutar y devuelve el foco', async () => {
    await abrir();
    await pulsar('Escape');
    expect(dialogos()).toHaveLength(0);
    expect(ejecutados).toEqual([]);
    expect(document.activeElement?.id).toBe('abre');
  });

  it('Ctrl K con la paleta abierta la cierra sin ejecutar', async () => {
    await abrir();
    await pulsar('k', { ctrlKey: true });
    expect(dialogos()).toHaveLength(0);
    expect(ejecutados).toEqual([]);
  });

  it('abrir dos veces abre una sola; tras cerrar se puede abrir otra vez', async () => {
    await abrir();
    await abrir();
    expect(dialogos()).toHaveLength(1);
    await pulsar('Escape');
    expect(dialogos()).toHaveLength(0);
    await abrir();
    expect(dialogos()).toHaveLength(1);
    expect(document.activeElement).toBe(entrada());
    expect(entrada().value).toBe('');
  });

  it('axe sin violaciones, con resultados y sin ellos', async () => {
    await abrir();
    const contenedor = document.querySelector('.cdk-overlay-container') as HTMLElement;
    expect(await violacionesAxe(contenedor)).toEqual([]);
    await escribir('zzz');
    expect(await violacionesAxe(contenedor)).toEqual([]);
  });
});
