import { describe, expect, it } from 'vitest';
import { archivosDe } from './archivos.mjs';
import { buscarAlmacenamiento, esExcepcion, EXCEPCIONES_POR_API } from './almacenamiento.mjs';

describe('Los tokens nunca van al almacenamiento del navegador (IT-012, criterio 2)', () => {
  const archivos = archivosDe(['bibliotecas/nucleo', 'aplicacion/src'], ['.ts', '.html']);

  it('hay código de nucleo y de la aplicación que revisar', () => {
    expect(archivos.length).toBeGreaterThan(20);
    expect(archivos.some((a) => a.ruta.includes('nucleo/sesion/sesion.servicio.ts'))).toBe(true);
  });

  for (const a of archivos.filter((x) => !esExcepcion(x.ruta))) {
    it(`${a.ruta} no usa localStorage, sessionStorage, indexedDB, cookies ni caché`, () => {
      expect(buscarAlmacenamiento(a.texto, a.ruta)).toEqual([]);
    });
  }

  it('solo el tema (preferencia visual) tiene permiso de guardar algo', () => {
    const permitidos = archivos.filter((x) => esExcepcion(x.ruta)).map((x) => x.ruta);
    expect(permitidos.sort()).toEqual([
      'aplicacion/src/index.html',
      'bibliotecas/nucleo/tema/tema.servicio.ts',
    ]);
  });

  describe('IndexedDB, la única excepción de la identidad de la PC (IT-017, criterio 5)', () => {
    const RUTA = 'bibliotecas/nucleo/dispositivo/almacen-identidad.ts';
    const almacen = archivos.find((a) => a.ruta === RUTA);

    it('solo un archivo tiene la excepción, y solo para indexedDB', () => {
      expect(EXCEPCIONES_POR_API).toHaveLength(1);
      expect(EXCEPCIONES_POR_API[0].apis).toEqual(['indexedDB']);
      expect(EXCEPCIONES_POR_API[0].ruta.test(RUTA)).toBe(true);
    });

    it('el almacén de la identidad existe, usa indexedDB y la herramienta lo permite', () => {
      expect(almacen).toBeDefined();
      expect(/\bindexedDB\b/.test(almacen.texto)).toBe(true);
      expect(buscarAlmacenamiento(almacen.texto, RUTA)).toEqual([]);
    });

    it('en ese mismo archivo siguen prohibidos localStorage, sessionStorage, cookies y caché', () => {
      for (const api of ['localStorage', 'sessionStorage', 'document.cookie', "caches.open('x')"]) {
        const texto = `${almacen.texto}\n${api}.x;`;
        expect(buscarAlmacenamiento(texto, RUTA).length).toBeGreaterThan(0);
      }
    });

    it('indexedDB sigue prohibido en cualquier otro archivo', () => {
      for (const ruta of [
        'bibliotecas/nucleo/dispositivo/dispositivo.servicio.ts',
        'bibliotecas/nucleo/sesion/sesion.servicio.ts',
        'aplicacion/src/app/app.ts',
      ]) {
        expect(buscarAlmacenamiento('indexedDB.open("x")', ruta).map((h) => h.api)).toEqual([
          'indexedDB',
        ]);
      }
      // Con la ruta del almacén no cuenta, pero con otro nombre parecido sí.
      expect(
        buscarAlmacenamiento('indexedDB.open("x")', 'bibliotecas/nucleo/dispositivo/otro.ts'),
      ).toHaveLength(1);
    });

    it('lo que se guarda no tiene lugar para tokens, permisos ni contraseñas', () => {
      const interfaz =
        /export interface IdentidadPc \{([\s\S]*?)\n\}/.exec(almacen.texto)?.[1] ?? '';
      const campos = [...interfaz.matchAll(/readonly (\w+):/g)].map((m) => m[1]);
      expect(campos.sort()).toEqual(['dispositivoId', 'par', 'sucursal', 'tipo']);
      expect(almacen.texto).not.toMatch(/\btoken\b|contrasena|permiso/i);
    });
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
