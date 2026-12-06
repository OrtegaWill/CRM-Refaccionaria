import { describe, expect, it } from 'vitest';
import { archivosDe } from './archivos.mjs';

/**
 * El paquete inicial no debe cargar lo que solo usan las pantallas de carga diferida (IT-016, bundle).
 * Un barril (`@ui`, `@nucleo`) re-exporta módulos con efectos (los componentes y servicios de Angular),
 * y el empaquetador los deja en el paquete inicial aunque nadie los use ahí. Por eso:
 * - el código del arranque y del inicio de sesión importa por ruta directa, no por el barril;
 * - los componentes pesados (`@ui/pesados`) y la administración de CORE (`@nucleo/administracion`)
 *   solo se importan desde código de carga diferida.
 * La medida real es la advertencia de presupuesto de `npm run build` (500 kB).
 */
const ARRANQUE = [
  'aplicacion/src/app/app.ts',
  'aplicacion/src/app/app.config.ts',
  'aplicacion/src/app/app.routes.ts',
  'aplicacion/src/app/guardias/guardias.ts',
  // IT-024: las rutas y los permisos de TER y CAT van en el paquete inicial; las pantallas se cargan al entrar.
  'aplicacion/src/app/ter-cat/rutas.ts',
  'aplicacion/src/app/ter-cat/permisos.ts',
  // IT-030: las rutas y los permisos de INV van en el paquete inicial; las pantallas se cargan al entrar.
  'aplicacion/src/app/inventarios/rutas.ts',
  'aplicacion/src/app/inventarios/permisos.ts',
  // IT-032: las rutas, los permisos y la sección de la unidad de AUT van en el paquete inicial; las pantallas, no.
  'aplicacion/src/app/automotriz/rutas.ts',
  'aplicacion/src/app/automotriz/permisos.ts',
  'aplicacion/src/app/automotriz/seccion-de-unidad.ts',
  // IT-033: las rutas y los permisos de VEN y POS van en el paquete inicial; las pantallas se cargan al entrar.
  'aplicacion/src/app/ventas/rutas.ts',
  'aplicacion/src/app/ventas/permisos.ts',
  // IT-038: las rutas y los permisos de COM y FIN van en el paquete inicial; las pantallas se cargan al entrar.
  'aplicacion/src/app/compras/rutas.ts',
  'aplicacion/src/app/compras/permisos.ts',
  'aplicacion/src/app/credito/rutas.ts',
  'aplicacion/src/app/credito/permisos.ts',
  // IT-061: las rutas y los permisos de CRM van en el paquete inicial; las pantallas se cargan al entrar.
  'aplicacion/src/app/crm/rutas.ts',
  'aplicacion/src/app/crm/permisos.ts',
  'aplicacion/src/app/inicio/rutas.ts',
  // IT-073: las rutas y los permisos de FIS van en el paquete inicial; las pantallas se cargan al entrar.
  'aplicacion/src/app/fiscal/rutas.ts',
  'aplicacion/src/app/fiscal/permisos.ts',
  'aplicacion/src/app/terceros/secciones-de-unidad.ts',
  'aplicacion/src/app/inicio-sesion/inicio-sesion.ts',
  'aplicacion/src/app/activar-pc/activar-pc.ts',
  'bibliotecas/nucleo/dispositivo/dispositivo.servicio.ts',
  'aplicacion/src/main.ts',
  'bibliotecas/nucleo/sesion/sesion.interceptor.ts',
  'bibliotecas/nucleo/sesion/sesion.servicio.ts',
  // IT-020: el interceptor del 428 y el presentador van en el paquete inicial; el diálogo se carga al primer 428.
  'bibliotecas/nucleo/autorizacion/autorizacion.interceptor.ts',
  'aplicacion/src/app/autorizacion/presentador.ts',
];
const DIFERIDO = [
  /^aplicacion\/src\/app\/cascaron\//,
  /^aplicacion\/src\/app\/autorizacion\/(?!presentador\.ts$)/,
  /^aplicacion\/src\/app\/archivos\//,
  /^aplicacion\/src\/app\/administracion\//,
  /^aplicacion\/src\/app\/muestra\//,
  /^aplicacion\/src\/pruebas\//,
  /^aplicacion\/src\/app\/terceros\/(?!secciones-de-unidad\.ts$)/,
  /^aplicacion\/src\/app\/catalogo\//,
  /^aplicacion\/src\/app\/ter-cat\/(?!rutas\.ts$|permisos\.ts$)/,
  /^aplicacion\/src\/app\/inventarios\/(?!rutas\.ts$|permisos\.ts$)/,
  /^aplicacion\/src\/app\/automotriz\/(?!rutas\.ts$|permisos\.ts$|seccion-de-unidad\.ts$)/,
  /^aplicacion\/src\/app\/ventas\/(?!rutas\.ts$|permisos\.ts$)/,
  /^aplicacion\/src\/app\/compras\/(?!rutas\.ts$|permisos\.ts$)/,
  /^aplicacion\/src\/app\/credito\/(?!rutas\.ts$|permisos\.ts$)/,
  /^aplicacion\/src\/app\/crm\/(?!rutas\.ts$|permisos\.ts$)/,
  /^aplicacion\/src\/app\/inicio\/(?!rutas\.ts$)/,
  /^aplicacion\/src\/app\/reportes\/(?!rutas\.ts$|permisos\.ts$)/,
  /^aplicacion\/src\/app\/fiscal\/(?!rutas\.ts$|permisos\.ts$)/,
  /^aplicacion\/src\/app\/taller\/(?!rutas\.ts$|permisos\.ts$)/,
];
const importaDe = (texto, origen) =>
  new RegExp(`from\\s+['"]${origen.replace('/', '\\/')}['"]`).test(texto);

describe('El paquete inicial no arrastra lo diferido (IT-016, bundle)', () => {
  const archivos = archivosDe(['aplicacion/src', 'bibliotecas'], ['.ts']);

  for (const ruta of ARRANQUE) {
    it(`${ruta} no importa los barriles @ui ni @nucleo`, () => {
      const a = archivos.find((x) => x.ruta === ruta);
      expect(a, `existe ${ruta}`).toBeDefined();
      expect(importaDe(a.texto, '@ui')).toBe(false);
      expect(importaDe(a.texto, '@nucleo')).toBe(false);
    });
  }

  // IT-019: el inicio de sesión importó una pantalla que usa los barriles y el paquete inicial pasó de 431 a 558 kB.
  for (const ruta of ARRANQUE) {
    it(`${ruta} no importa pantallas diferibles ni la traducción de errores de administración`, () => {
      const a = archivos.find((x) => x.ruta === ruta);
      expect(a.texto).not.toMatch(
        /from\s+['"][^'"]*(terminal-no-autorizada|administracion\.errores)['"]/,
      );
    });
  }

  for (const origen of [
    '@ui/pesados',
    '@nucleo/administracion',
    '@nucleo/dispositivo',
    '@nucleo/control',
    '@nucleo/terceros',
    '@nucleo/catalogo',
    '@nucleo/inventarios',
    '@nucleo/automotriz',
    '@nucleo/ventas',
    '@nucleo/pos',
    '@nucleo/crm',
    '@nucleo/fiscal',
  ]) {
    it(`${origen} solo se importa desde código diferido`, () => {
      const fuera = archivos
        .filter((a) => importaDe(a.texto, origen))
        .map((a) => a.ruta)
        .filter((r) => !DIFERIDO.some((d) => d.test(r)));
      expect(fuera).toEqual([]);
    });
  }

  // IT-020: el diálogo de autorización se carga solo al primer 428, nunca con el paquete inicial.
  it('IT-020: presentador.ts no importa el diálogo, la superposición ni el servicio de autorizaciones (solo con import())', () => {
    const a = archivos.find((x) => x.ruta === 'aplicacion/src/app/autorizacion/presentador.ts');
    const estaticas = [
      ...a.texto.matchAll(/^\s*import\s+(?!type\b)[^;]*?from\s+['"]([^'"]+)['"]/gms),
    ].map((m) => m[1]);
    expect(estaticas.filter((r) => r !== '@angular/core')).toEqual([]);
  });

  it('IT-020: el interceptor del 428 no importa el servicio de autorizaciones ni la traducción de errores', () => {
    const a = archivos.find(
      (x) => x.ruta === 'bibliotecas/nucleo/autorizacion/autorizacion.interceptor.ts',
    );
    expect(a.texto).not.toMatch(
      /from\s+['"][^'"]*(autorizaciones\.servicio|administracion|control)/,
    );
  });

  it('el barril @ui no re-exporta los componentes pesados', () => {
    const indice = archivos.find((a) => a.ruta === 'bibliotecas/ui/index.ts').texto;
    for (const p of ['tabla', 'selector', 'busqueda', 'segmentado', 'pestanas', 'contador']) {
      expect(indice).not.toContain(`./${p}/${p}`);
    }
  });

  it('el barril @nucleo no re-exporta la administración de CORE ni el control (IT-020)', () => {
    const indice = archivos.find((a) => a.ruta === 'bibliotecas/nucleo/index.ts').texto;
    expect(indice).not.toContain('./administracion/');
    expect(indice).not.toContain('./control/');
    expect(indice).not.toContain('./terceros/');
    expect(indice).not.toContain('./catalogo/');
    expect(indice).not.toContain('./inventarios/');
    expect(indice).not.toContain('./automotriz/');
    expect(indice).not.toContain('autorizaciones.servicio');
  });
});
