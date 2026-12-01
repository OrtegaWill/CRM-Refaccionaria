import { describe, expect, it } from 'vitest';
import { archivosDe } from './archivos.mjs';
import { buscarAlmacenamiento, esExcepcion } from './almacenamiento.mjs';

describe('Los tokens nunca van al almacenamiento del navegador (IT-012, criterio 2)', () => {
  const archivos = archivosDe(['bibliotecas/nucleo', 'aplicacion/src'], ['.ts', '.html']);

  it('hay código de nucleo y de la aplicación que revisar', () => {
    expect(archivos.length).toBeGreaterThan(20);
    expect(archivos.some((a) => a.ruta.includes('nucleo/sesion/sesion.servicio.ts'))).toBe(true);
  });

  for (const a of archivos.filter((x) => !esExcepcion(x.ruta))) {
    it(`${a.ruta} no usa localStorage, sessionStorage, indexedDB, cookies ni caché`, () => {
      expect(buscarAlmacenamiento(a.texto)).toEqual([]);
    });
  }

  it('solo el tema (preferencia visual) tiene permiso de guardar algo', () => {
    const permitidos = archivos.filter((x) => esExcepcion(x.ruta)).map((x) => x.ruta);
    expect(permitidos.sort()).toEqual([
      'aplicacion/src/index.html',
      'bibliotecas/nucleo/tema/tema.servicio.ts',
    ]);
  });

  describe('el detector', () => {
    const casos = [
      ["localStorage.setItem('token', t);", 'localStorage'],
      ["window.sessionStorage.setItem('t', t)", 'sessionStorage'],
      ["const db = indexedDB.open('x');", 'indexedDB'],
      ["document.cookie = 'sesion=' + t;", 'cookie'],
      ['const a: Storage = this.documento.defaultView.localStorage;', 'Storage'],
      ["await caches.open('tokens')", 'caches'],
    ];
    for (const [codigo, api] of casos) {
      it(`marca ${api}`, () => {
        expect(buscarAlmacenamiento(codigo).map((h) => h.api)).toContain(api);
      });
    }
    it('no marca comentarios que lo nombran ni texto sin relación', () => {
      const texto = [
        '// nunca en localStorage',
        '/* ni sessionStorage',
        '   ni cookies */',
        '<!-- localStorage -->',
        'const URL = "https://ejemplo.mx/localidad";',
        'class Almacen {}',
      ].join('\n');
      expect(buscarAlmacenamiento(texto)).toEqual([]);
    });
    it('indica la línea', () => {
      expect(buscarAlmacenamiento('a\nb\nlocalStorage.clear()')[0].linea).toBe(3);
    });
  });
});
