import { describe, expect, it } from 'vitest';
import { archivosDe } from './archivos.mjs';
import {
  botonesSinNombre,
  camposSinEtiqueta,
  camposUiSinEtiqueta,
  encabezadosSinScope,
  erroresSinAnuncio,
  tablasSinNombre,
} from './accesibilidad.mjs';

/**
 * IT-673 y IT-768: accesibilidad de todas las pantallas de la aplicación (no solo ventas e
 * inventarios), revisada sobre la fuente de las plantillas (en línea en los `.ts`). Campos con
 * etiqueta, botones de icono con nombre, errores anunciados, tablas con `th scope` y nombre. Los
 * detectores viven en `accesibilidad.mjs` y buscan por patrón (cualquier clase `error*`).
 */

export function plantillasSucursal() {
  return archivosDe(['aplicacion/src/app'], ['.ts']).filter((p) => p.texto.includes('template'));
}

/** IT-1401: las plantillas en archivo aparte (`.html`) de la aplicación y de `bibliotecas/ui`. */
export function plantillasHtml() {
  return archivosDe(['aplicacion/src/app', 'bibliotecas/ui'], ['.html']);
}

function revisarAccesibilidad(texto) {
  expect(camposSinEtiqueta(texto)).toEqual([]);
  expect(camposUiSinEtiqueta(texto)).toEqual([]);
  expect(botonesSinNombre(texto)).toEqual([]);
  expect(encabezadosSinScope(texto)).toEqual([]);
  expect(tablasSinNombre(texto)).toEqual([]);
  expect(erroresSinAnuncio(texto)).toEqual([]);
}

describe('Accesibilidad de la aplicación de sucursal (IT-673, ampliada por IT-768)', () => {
  const plantillas = plantillasSucursal();

  it('hay plantillas que revisar en toda la aplicación', () => {
    expect(plantillas.length).toBeGreaterThanOrEqual(250);
  });

  for (const p of plantillas) {
    it(`${p.ruta}: campos, botones, errores y tablas accesibles`, () => {
      revisarAccesibilidad(p.texto);
    });
  }

  it('los detectores marcan lo que se quitó', () => {
    expect(camposSinEtiqueta('<input type="text" />')).toHaveLength(1);
    expect(camposSinEtiqueta('<label>X <input type="text" /></label>')).toHaveLength(0);
    expect(camposSinEtiqueta('<input aria-label="X" />')).toHaveLength(0);
    expect(camposSinEtiqueta('<label [attr.for]="a"></label><input [id]="a" />')).toHaveLength(0);
    expect(camposSinEtiqueta('<label [attr.for]="a"></label><input [id]="b" />')).toHaveLength(1);
    expect(botonesSinNombre('<button uiBoton><svg [lucideIcon]="i"></svg></button>')).toHaveLength(
      1,
    );
    expect(botonesSinNombre('<button aria-label="C"><svg></svg></button>')).toHaveLength(0);
    expect(botonesSinNombre('<button>Guardar</button>')).toHaveLength(0);
    expect(camposUiSinEtiqueta('<ui-campo [valor]="v" />')).toHaveLength(1);
    expect(camposUiSinEtiqueta('<ui-campo etiqueta="A" />')).toHaveLength(0);
    expect(encabezadosSinScope('<th>A</th>')).toHaveLength(1);
    expect(encabezadosSinScope('<th scope="col">A</th>')).toHaveLength(0);
    expect(tablasSinNombre('<table><tr><th>A</th></tr></table>')).toHaveLength(1);
    expect(tablasSinNombre('<table aria-label="X"><tr></tr></table>')).toHaveLength(0);
    expect(tablasSinNombre('<table><caption>X</caption></table>')).toHaveLength(0);
    expect(erroresSinAnuncio('<p class="error-campo" data-x>{{ m }}</p>')).toHaveLength(1);
    expect(erroresSinAnuncio('<span class="error-cobro x">t</span>')).toHaveLength(1);
    expect(erroresSinAnuncio('<p class="error-campo" role="alert">t</p>')).toHaveLength(0);
  });
});

describe('Accesibilidad de las plantillas .html (IT-1401)', () => {
  const plantillas = plantillasHtml();

  it('hay plantillas .html que revisar en la aplicación y en bibliotecas/ui', () => {
    expect(plantillas.length).toBeGreaterThanOrEqual(30);
  });

  for (const p of plantillas) {
    it(`${p.ruta}: campos, botones, errores y tablas accesibles`, () => {
      revisarAccesibilidad(p.texto);
    });
  }
});
