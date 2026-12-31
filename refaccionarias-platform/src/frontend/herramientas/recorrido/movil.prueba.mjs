// IT-1128: el recorrido «movil» deja exactamente las capturas de la guía (tres perfiles × seis pantallas) y no menciona datos
// reales. Corre en Node, sin navegador: `navegador/movil.mjs` no importa Playwright al cargarse.
import { mkdtempSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { afterAll, describe, expect, it } from 'vitest';
import { rutaDe } from '../rutas.mjs';
import { CODIGO_EQUIVOCADO, EQUIPOS } from './movil.mjs';
import {
  CARPETA,
  CONTEXTO_COMUN,
  PANTALLAS,
  PERFILES,
  capturar,
  capturasEsperadas,
  nombreDeCaptura,
} from './navegador/movil.mjs';

const POR_PERFIL = (perfil) => [
  `01-${perfil}-entrada`,
  `02-${perfil}-codigo-no-valido`,
  `03-${perfil}-entrega`,
  `04-${perfil}-tras-cerrar`,
  `05-${perfil}-otro-navegador`,
  `06-${perfil}-sin-bandera`,
];

describe('capturas del recorrido movil', () => {
  it('la lista exacta: tres perfiles, seis pantallas cada uno, en orden', () => {
    expect(capturasEsperadas()).toEqual(['iphone', 'android', 'tableta'].flatMap(POR_PERFIL));
    expect(capturasEsperadas()).toHaveLength(18);
    for (const perfil of ['iphone', 'android', 'tableta'])
      expect(capturasEsperadas().filter((n) => n.split('-')[1] === perfil)).toHaveLength(6);
  });

  it('nombres fijos NN-<perfil>-<pantalla>, sin repetidos', () => {
    const nombres = capturasEsperadas();
    expect(new Set(nombres).size).toBe(nombres.length);
    for (const n of nombres) expect(n).toMatch(/^0[1-6]-(iphone|android|tableta)-[a-z-]+$/);
    expect(nombreDeCaptura(3, 'android', 'entrega')).toBe('03-android-entrega');
    expect(PANTALLAS).toHaveLength(6);
  });

  it('los perfiles: iPhone en WebKit, Android en Chromium, tableta vertical y más grande', () => {
    expect(Object.keys(PERFILES)).toEqual(['iphone', 'android', 'tableta']);
    expect(PERFILES.iphone.motor).toBe('webkit');
    expect(PERFILES.android.motor).toBe('chromium');
    const { width, height } = PERFILES.tableta.contexto.viewport;
    expect(height).toBeGreaterThan(width);
    for (const telefono of [PERFILES.iphone, PERFILES.android]) {
      expect(telefono.contexto.viewport.width).toBeLessThan(500);
      expect(width).toBeGreaterThan(telefono.contexto.viewport.width);
    }
    for (const p of Object.values(PERFILES)) {
      expect(p.contexto).toMatchObject({ isMobile: true, hasTouch: true });
      expect(p.agenteOtroNavegador).not.toBe(p.contexto.userAgent);
    }
  });

  it('las cadenas de agente llevan a lo que la pantalla detecta (detectarEquipo de IT-855)', () => {
    // Su navegador: iPhone/iPad con Safari, Android con Chrome. El otro: CriOS en iOS, Samsung Internet en Android.
    expect(PERFILES.iphone.contexto.userAgent).toMatch(/iPhone.*Safari\//);
    expect(PERFILES.tableta.contexto.userAgent).toMatch(/iPad.*Safari\//);
    expect(PERFILES.android.contexto.userAgent).toMatch(/Android.*Chrome\//);
    for (const p of [PERFILES.iphone, PERFILES.tableta]) {
      expect(p.contexto.userAgent).not.toMatch(/CriOS|FxiOS|EdgiOS/);
      expect(p.agenteOtroNavegador).toMatch(/CriOS\//);
    }
    expect(PERFILES.android.contexto.userAgent).not.toMatch(/SamsungBrowser|EdgA\/|; wv\)/);
    expect(PERFILES.android.agenteOtroNavegador).toMatch(/SamsungBrowser\//);
  });

  it('cada perfil tiene su equipo inventado; el código equivocado tiene la forma de uno bueno', () => {
    expect(Object.keys(EQUIPOS)).toEqual(Object.keys(PERFILES));
    expect(EQUIPOS.tableta.tipo).toBe('tableta');
    expect(EQUIPOS.iphone.tipo).toBe('movil');
    expect(EQUIPOS.android.tipo).toBe('movil');
    for (const e of Object.values(EQUIPOS)) expect(e.nombre).toMatch(/^Recorrido /);
    expect(CODIGO_EQUIVOCADO).toMatch(/^\d{8}$/);
  });
});

describe('ninguna mención de datos reales', () => {
  const fuentes = ['movil.mjs', 'navegador/movil.mjs'].map((f) => [
    f,
    readFileSync(rutaDe(f, import.meta.url), 'utf8'),
  ]);
  const PROHIBIDO = [
    ['correo', /[\w.+-]+@[\w-]+\.[a-z]{2,}/i],
    ['dominio', /\b[\w-]+\.(com|mx|net|org|io|app|dev|cloud)\b/i],
    ['dirección web', /https?:\/\/(?!127\.0\.0\.1[:/`'])/],
    ['RFC', /\b[A-ZÑ&]{3,4}\d{6}[A-Z\d]{3}\b/],
    ['teléfono', /\b\d{10}\b/],
    // Las versiones de navegador («Chrome/126.0.0.0») van tras una barra: no son direcciones.
    ['IP que no es la local', /(?<![/\d.])(?!127\.0\.0\.1\b)\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3}\b/],
    ['personas o negocio', /Ortega|Bella Queen|nivelamas/i],
  ];
  for (const [archivo, texto] of fuentes)
    for (const [que, patron] of PROHIBIDO)
      it(`${archivo}: sin ${que}`, () => {
        expect(texto.match(patron)?.[0] ?? null).toBeNull();
      });
});

describe('capturar (reutilizable para cualquier ruta y perfil)', () => {
  const carpeta = mkdtempSync(join(tmpdir(), 'capturar-'));
  afterAll(() => rmSync(carpeta, { recursive: true, force: true }));

  /** Un navegador de Playwright de mentira que anota lo que se le pide. */
  function navegadorFalso(registro) {
    return {
      newContext: async (opciones) => {
        registro.contextos.push(opciones);
        const p = {
          goto: async (url) => registro.visitas.push(url),
          evaluate: async () => true,
          screenshot: async (o) => registro.capturas.push(o),
          context: () => ({ close: async () => {} }),
        };
        return { newPage: async () => p };
      },
    };
  }

  it('abre el perfil en su motor, va a la ruta y escribe <carpeta>/<nombre>.png', async () => {
    const reg = { contextos: [], visitas: [], capturas: [] };
    const otro = { contextos: [], visitas: [], capturas: [] };
    const pasos = [];
    const { pagina, archivo } = await capturar({
      perfil: PERFILES.iphone,
      ruta: '/ventas',
      nombre: '01-iphone-ventas',
      carpeta,
      base: 'http://127.0.0.1:1',
      navegadores: { webkit: navegadorFalso(reg), chromium: navegadorFalso(otro) },
      pasos: async (p) => pasos.push(p),
    });
    expect(otro.contextos).toHaveLength(0);
    expect(reg.contextos).toEqual([{ ...CONTEXTO_COMUN, ...PERFILES.iphone.contexto }]);
    expect(reg.visitas).toEqual(['http://127.0.0.1:1/ventas']);
    expect(pasos).toEqual([pagina]);
    expect(archivo).toBe(`${carpeta}/01-iphone-ventas.png`);
    expect(reg.capturas).toEqual([{ path: archivo, animations: 'disabled', caret: 'hide' }]);

    // Seguir en la misma página: no abre otro contexto ni vuelve a la ruta.
    await capturar({ perfil: PERFILES.iphone, ruta: '/ventas', nombre: '02', carpeta, pagina });
    expect(reg.contextos).toHaveLength(1);
    expect(reg.visitas).toHaveLength(1);
    expect(reg.capturas.at(-1).path).toBe(`${carpeta}/02.png`);
  });

  it('otro agente para el mismo aparato, y sin el navegador de su motor no captura', async () => {
    const reg = { contextos: [], visitas: [], capturas: [] };
    await capturar({
      perfil: PERFILES.android,
      ruta: '/autorizar-equipo',
      nombre: 'x',
      carpeta,
      navegadores: { chromium: navegadorFalso(reg) },
      agente: PERFILES.android.agenteOtroNavegador,
    });
    expect(reg.contextos[0].userAgent).toBe(PERFILES.android.agenteOtroNavegador);
    expect(reg.contextos[0].viewport).toEqual(PERFILES.android.contexto.viewport);
    await expect(
      capturar({ perfil: PERFILES.tableta, ruta: '/', nombre: 'y', carpeta, navegadores: {} }),
    ).rejects.toThrow(/webkit/);
  });

  it('las capturas del recorrido van a la carpeta que se copia a docs/guias/imagenes', () => {
    expect(CARPETA).toBe('/fotos/guias/imagenes');
  });
});
