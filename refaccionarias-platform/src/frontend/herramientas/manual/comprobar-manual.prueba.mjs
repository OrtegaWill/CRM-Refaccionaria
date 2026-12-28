// IT-1150: cada regla del guion del manual con su caso bueno y su caso malo (carpetas de `fixtures/`).
import { readFileSync } from 'node:fs';
import { spawnSync } from 'node:child_process';
import { describe, expect, it } from 'vitest';
import { rutaDe } from '../rutas.mjs';
import {
  PALABRAS_PROHIBIDAS,
  SECCIONES_DE_CAPITULO,
  COLUMNAS_DE_PANTALLA,
  comprobar,
  palabraProhibida,
  rutasDeLaAplicacion,
} from './comprobar-manual.mjs';

const carpeta = (nombre) => rutaDe(`fixtures/${nombre}`, import.meta.url);
const errores = (nombre, opciones) =>
  comprobar(carpeta(nombre), opciones).errores.map((e) => `${e.regla} ${e.archivo}:${e.linea}`);
const MANUAL = rutaDe('../../../../docs/manual-usuario', import.meta.url);

describe('comprobar-manual', () => {
  it('el caso bueno pasa sin errores ni avisos', () => {
    expect(comprobar(carpeta('buena'))).toEqual({ errores: [], avisos: [] });
  });

  it('la lista de palabras prohibidas es la de las reglas del manual', () => {
    expect(PALABRAS_PROHIBIDAS).toEqual([
      'ejemplo',
      'demo',
      'demostración',
      'sandbox',
      'example',
      'ficticio',
      'lorem',
      'de prueba',
      'modo pruebas',
      'ambiente de pruebas',
    ]);
    for (const p of PALABRAS_PROHIBIDAS) expect(palabraProhibida(`Esto: ${p}.`)).not.toBeNull();
    for (const t of ['DEMO', 'Ejemplos', 'demo.cajero', 'a@example.com', 'Unos clientes ficticias'])
      expect(palabraProhibida(t)).not.toBeNull();
    expect(palabraProhibida('Una demora en la prueba a fondo')).toBeNull();
  });

  it('regla 1: en el texto, sin distinguir mayúsculas ni acentos', () => {
    expect(errores('mala/1-palabra')).toEqual(['1 nota.md:3']);
    expect(errores('mala/1-acento')).toEqual(['1 nota.md:3']);
  });

  it('regla 1: en el texto visible de las capturas y en los nombres de archivo', () => {
    expect(errores('mala/1-texto-visible')).toEqual(['1 01-venta/imagenes/01-venta-lista.txt:1']);
    expect(errores('buena', { textos: carpeta('mala/1-texto-visible') })).toHaveLength(1);
    expect(errores('mala/1-nombre')).toEqual(['1 ejemplos.md:0']);
  });

  it('regla 2: imagen citada que falta (aviso en borrador) e imagen huérfana', () => {
    expect(errores('mala/2-falta')).toEqual(['2 nota.md:3']);
    const borrador = comprobar(carpeta('mala/2-falta'), { borrador: true });
    expect(borrador.errores).toEqual([]);
    expect(borrador.avisos).toHaveLength(1);
    expect(errores('mala/2-huerfana', { borrador: true })).toEqual(['2 imagenes/01-suelta.png:0']);
  });

  it('regla 3: la ruta citada existe en la aplicación', () => {
    expect(errores('mala/3-ruta')).toEqual(['3 nota.md:3']);
    const rutas = rutasDeLaAplicacion();
    for (const r of [
      '/venta',
      '/caja/turno',
      '/clientes/terceros/:id',
      '/catalogo/buscar',
      '/administracion/pcs',
    ])
      expect(rutas).toContain(r);
    expect(rutas).not.toContain('/ventas/inexistente');
  });

  it('regla 4: enlaces y anclas', () => {
    expect(errores('mala/4-enlace')).toEqual(['4 nota.md:3', '4 nota.md:3']);
  });

  it('regla 5: permiso declarado y mensaje idéntico', () => {
    expect(errores('mala/5-permiso')).toEqual(['5 nota.md:3']);
    expect(errores('mala/5-texto')).toEqual(['5 nota.md:3']);
    expect(errores('mala/5-codigo')).toEqual(['5 nota.md:3']);
  });

  it('regla 6: secciones del capítulo y tabla de la referencia', () => {
    expect(errores('mala/6-capitulo')).toHaveLength(SECCIONES_DE_CAPITULO.length - 1);
    expect(errores('mala/6-referencia')).toEqual(['6 01-venta/referencia-venta.md:1']);
  });

  it('regla 6: coincide con las plantillas', () => {
    const plantilla = (n) => readFileSync(`${MANUAL}/${n}`, 'utf8');
    const secciones = [...plantilla('PLANTILLA-CAPITULO.md').matchAll(/^## (.+?)\r?$/gm)];
    expect(secciones.map((m) => m[1])).toEqual(SECCIONES_DE_CAPITULO);
    const tabla = plantilla('PLANTILLA-PANTALLA.md').replace(/ *\| */g, '|');
    expect(tabla).toContain(`|${COLUMNAS_DE_PANTALLA.join('|')}|`);
  });

  it('regla 7: multisucursal y taller quedan fuera', () => {
    expect(errores('mala/7-excluida')).toEqual(['7 nota.md:3', '7 nota.md:3']);
  });

  it('la carpeta del manual pasa y la orden sale con 0; una mala, con 1', () => {
    const correr = (c) =>
      spawnSync(process.execPath, [rutaDe('comprobar-manual.mjs', import.meta.url), c]).status;
    expect(comprobar(MANUAL).errores).toEqual([]);
    expect(correr(MANUAL)).toBe(0);
    expect(correr(carpeta('mala/3-ruta'))).toBe(1);
  });
});
