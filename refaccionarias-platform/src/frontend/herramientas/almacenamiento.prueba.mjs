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
      'bibliotecas/nucleo/tema/preferencia-comprobante.ts',
      'bibliotecas/nucleo/tema/tema.servicio.ts',
    ]);
  });

  describe('IndexedDB, la única excepción de la identidad de la PC (IT-017, criterio 5)', () => {
    const RUTA = 'bibliotecas/nucleo/dispositivo/almacen-identidad.ts';
    const almacen = archivos.find((a) => a.ruta === RUTA);

    it('solo un archivo tiene la excepción de indexedDB, y solo para indexedDB', () => {
      const deIdentidad = EXCEPCIONES_POR_API.filter((e) => e.apis.includes('indexedDB'));
      expect(deIdentidad).toHaveLength(1);
      expect(deIdentidad[0].apis).toEqual(['indexedDB']);
      expect(deIdentidad[0].ruta.test(RUTA)).toBe(true);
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

  describe('localStorage, la excepción del diario común de envíos (IT-033, IT-038; SPEC-POS-001 §5.1)', () => {
    const RUTA = 'bibliotecas/nucleo/comun/diario-de-envios.ts';
    const diario = archivos.find((a) => a.ruta === RUTA);
    const entradas = (ruta, nombre) => {
      const texto = archivos.find((a) => a.ruta === ruta)?.texto ?? '';
      const interfaz =
        new RegExp(`export interface ${nombre}[^{]*\\{([\\s\\S]*?)\\n\\}`).exec(texto)?.[1] ?? '';
      return [...interfaz.matchAll(/readonly (\w+):/g)].map((m) => m[1]);
    };

    it('solo un archivo tiene la excepción de localStorage y sessionStorage: el diario común (cobros y compras no tocan el navegador)', () => {
      // Aparte del arranque de las pruebas (que solo vacía el almacenamiento y no entra en la compilación).
      const arranque = 'aplicacion/src/pruebas/arranque.ts';
      const deDiario = EXCEPCIONES_POR_API.filter(
        (e) => e.apis.includes('localStorage') && !e.ruta.test(arranque),
      );
      expect(deDiario).toHaveLength(1);
      expect(deDiario[0].apis).toEqual(['localStorage', 'sessionStorage']);
      expect(deDiario[0].ruta.test(RUTA)).toBe(true);
      expect(EXCEPCIONES_POR_API.filter((e) => e.ruta.test(arranque))).toHaveLength(1);
      expect(EXCEPCIONES_POR_API).toHaveLength(3);
      for (const otro of [
        'bibliotecas/nucleo/pos/diario-de-cobro.ts',
        'bibliotecas/nucleo/compras/diario-de-compras.ts',
      ]) {
        expect(buscarAlmacenamiento('localStorage.setItem("x", "y")', otro)).toHaveLength(1);
      }
    });

    it('el diario existe, usa localStorage y la herramienta lo permite', () => {
      expect(diario).toBeDefined();
      expect(/\blocalStorage\b/.test(diario.texto)).toBe(true);
      expect(buscarAlmacenamiento(diario.texto, RUTA)).toEqual([]);
    });

    it('en ese archivo siguen prohibidos indexedDB, cookies y caché', () => {
      for (const api of ['indexedDB', 'document.cookie', "caches.open('x')"]) {
        expect(buscarAlmacenamiento(`${diario.texto}\n${api}.x;`, RUTA).length).toBeGreaterThan(0);
      }
    });

    it('localStorage y sessionStorage siguen prohibidos en cualquier otro archivo (también en la identidad de la pestaña)', () => {
      for (const ruta of [
        'bibliotecas/nucleo/comun/pestana.ts',
        'bibliotecas/nucleo/pos/pos.servicio.ts',
        'bibliotecas/nucleo/sesion/sesion.servicio.ts',
        'aplicacion/src/app/ventas/venta-mostrador.ts',
      ]) {
        expect(buscarAlmacenamiento('localStorage.setItem("x", "y")', ruta)).toHaveLength(1);
        expect(buscarAlmacenamiento('sessionStorage.setItem("x", "y")', ruta)).toHaveLength(1);
      }
    });

    it('lo que se guarda son solo identificadores: sin tokens, importes, productos ni datos de tarjeta', () => {
      const base = entradas(RUTA, 'EntradaBase');
      expect(
        [
          ...base,
          ...entradas('bibliotecas/nucleo/pos/diario-de-cobro.ts', 'EntradaDeDiario'),
        ].sort(),
      ).toEqual(['clave', 'documentoId', 'dueno', 'latido', 'pagoIds', 'tipo', 'usuarioId']);
      expect(
        [
          ...base,
          ...entradas(
            'bibliotecas/nucleo/compras/diario-de-compras.ts',
            'EntradaDeDiarioDeCompras',
          ),
        ].sort(),
      ).toEqual(['clave', 'compraId', 'dueno', 'latido', 'operacionId', 'tipo', 'usuarioId']);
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
