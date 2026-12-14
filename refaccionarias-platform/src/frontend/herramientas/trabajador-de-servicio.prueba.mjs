// IT-615 (SPEC-SYN-005 §11 paso 1 y T-01; ADR-015 punto 6): el trabajador de servicio escrito a mano y su
// registro en main.ts. sw.js corre en un contexto aislado con caché, red y temporizador ficticios.
import { readFileSync } from 'node:fs';
import { stripTypeScriptTypes } from 'node:module';
import vm from 'node:vm';
import { describe, expect, it, vi } from 'vitest';
import { MARCA_DE_HUELLA } from './precarga.mjs';
import { rutaDe } from './rutas.mjs';

const ORIGEN = 'https://sucursal.ejemplo.test';
const codigoSw = readFileSync(rutaDe('../aplicacion/public/sw.js', import.meta.url), 'utf8');
const textoMain = readFileSync(rutaDe('../aplicacion/src/main.ts', import.meta.url), 'utf8');

const respuesta = (cuerpo, status = 200) => new Response(cuerpo, { status });
const html = (cuerpo) =>
  new Response(cuerpo, { status: 200, headers: { 'content-type': 'text/html; charset=utf-8' } });

/** Caché ficticia con la semántica que usa el trabajador . */
function cachesFicticias(redFetch) {
  const almacen = new Map();
  const abrir = (nombre) => {
    if (!almacen.has(nombre)) almacen.set(nombre, new Map());
    const m = almacen.get(nombre);
    return {
      match: async (url) => m.get(typeof url === 'string' ? url : url.url)?.clone(),
      put: async (url, r) => void m.set(typeof url === 'string' ? url : url.url, r),
    };
  };
  return {
    almacen,
    api: {
      open: async (n) => abrir(n),
      keys: async () => [...almacen.keys()],
      delete: async (n) => almacen.delete(n),
    },
  };
}

/**
 * Carga sw.js sellado con `huella`. `red(url, pedido)` decide cada respuesta (puede lanzar o no resolver
 * nunca). `temporizadorInmediato` hace que la espera de la navegación venza al instante.
 */
function cargarTrabajador({ huella = 'h-nueva', red, temporizadorInmediato = false } = {}) {
  const pedidosALaRed = [];
  const redFetch = async (pedido, opciones) => {
    const url = typeof pedido === 'string' ? pedido : pedido.url;
    pedidosALaRed.push({ url, opciones });
    return red(url, pedido);
  };
  const caches = cachesFicticias(redFetch);
  const esperas = [];
  const manejadores = {};
  const contexto = {
    addEventListener: (tipo, fn) => (manejadores[tipo] = fn),
    registration: { scope: `${ORIGEN}/` },
    location: { origin: ORIGEN },
    caches: caches.api,
    fetch: redFetch,
    Request: class {
      constructor(url, init) {
        this.url = url;
        Object.assign(this, init);
      }
    },
    Response,
    URL,
    console,
    setTimeout: (fn, ms) => {
      esperas.push(ms);
      return setTimeout(fn, temporizadorInmediato ? 0 : ms);
    },
    clearTimeout,
  };
  contexto.self = contexto;
  vm.createContext(contexto);
  vm.runInContext(codigoSw.replaceAll(MARCA_DE_HUELLA, huella), contexto);

  const ciclo = async (tipo) => {
    const promesas = [];
    manejadores[tipo]({ waitUntil: (p) => promesas.push(p) });
    await Promise.all(promesas);
  };
  /** Devuelve la respuesta o `undefined` si el trabajador no intercepta. */
  const pedir = async (ruta, { method = 'GET', mode = 'cors' } = {}) => {
    let interceptada;
    const request = { url: new URL(ruta, `${ORIGEN}/`).href, method, mode };
    manejadores.fetch({ request, respondWith: (p) => (interceptada = p) });
    return interceptada === undefined ? undefined : await interceptada;
  };
  return { caches, ciclo, pedir, pedidosALaRed, esperas };
}

/** Un servidor de la sucursal ficticio con la compilación `huella`. */
function servidor(huella, archivos = ['index.html', 'main-AAA.js', 'chunk-DIFERIDO.js']) {
  return (url) => {
    const ruta = new URL(url).pathname.slice(1);
    if (ruta === 'precarga.json') return respuesta(JSON.stringify({ huella, archivos }));
    if (ruta === 'index.html') return html(`indice ${huella}`);
    if (archivos.includes(ruta)) return respuesta(`archivo ${ruta}`);
    return respuesta(`red ${ruta}`);
  };
}

async function instalado({ huella = 'h-nueva', ...opciones } = {}) {
  let caida = false;
  const vivo = servidor(huella);
  const t = cargarTrabajador({
    huella,
    ...opciones,
    red: (url, p) => {
      if (caida === 'error') throw new TypeError('Failed to fetch');
      if (caida === 'lento') return new Promise(() => {});
      if (caida === '503') return respuesta('caido', 503);
      return (opciones.red ?? vivo)(url, p);
    },
  });
  await t.ciclo('install');
  await t.ciclo('activate');
  t.pedidosALaRed.length = 0;
  t.caer = (modo) => (caida = modo);
  return t;
}

describe('Trabajador de servicio: instalación y versiones (IT-615)', () => {
  it('guarda la lista completa en la caché de su huella', async () => {
    const t = await instalado();
    const cache = t.caches.almacen.get('aplicacion-h-nueva');
    expect([...cache.keys()].sort()).toEqual(
      ['chunk-DIFERIDO.js', 'index.html', 'main-AAA.js'].map((a) => `${ORIGEN}/${a}`),
    );
  });

  it('completa o nada: si un archivo falla, la instalación falla y no queda caché', async () => {
    const vivo = servidor('h-nueva');
    const t = cargarTrabajador({
      red: (url, p) => (url.endsWith('chunk-DIFERIDO.js') ? respuesta('no', 404) : vivo(url, p)),
    });
    await expect(t.ciclo('install')).rejects.toThrow();
    expect([...t.caches.almacen.keys()]).toEqual([]);
  });

  it('un archivo ausente (el servidor responde index.html con 200) hace fallar toda la instalación', async () => {
    const vivo = servidor('h-nueva');
    const t = cargarTrabajador({
      red: (url, p) => (url.endsWith('chunk-DIFERIDO.js') ? html('indice') : vivo(url, p)),
    });
    await expect(t.ciclo('install')).rejects.toThrow(/text\/html/);
    expect([...t.caches.almacen.keys()]).toEqual([]);
  });

  it('una precarga.json de otra compilación no se instala', async () => {
    const t = cargarTrabajador({ huella: 'h-nueva', red: servidor('h-otra') });
    await expect(t.ciclo('install')).rejects.toThrow(/otra compilación/);
    expect(t.caches.almacen.size).toBe(0);
  });

  it('mutación 4: la versión nueva usa otra caché y al activar borra las anteriores (no las ajenas)', async () => {
    const t = cargarTrabajador({ huella: 'h-nueva', red: servidor('h-nueva') });
    t.caches.almacen.set('aplicacion-h-vieja', new Map());
    t.caches.almacen.set('otra-cosa', new Map());
    await t.ciclo('install');
    expect(t.caches.almacen.has('aplicacion-h-vieja')).toBe(true);
    await t.ciclo('activate');
    expect([...t.caches.almacen.keys()].sort()).toEqual(['aplicacion-h-nueva', 'otra-cosa']);
  });

  it('D2: sin skipWaiting ni clients.claim', () => {
    expect(codigoSw).not.toMatch(/skipWaiting\(|clients\.claim\(/);
  });
});

describe('Trabajador de servicio: peticiones (IT-615)', () => {
  it('mutación 5: con el servidor vivo la navegación sale de la red, no del índice guardado', async () => {
    const t = await instalado();
    const r = await t.pedir('/ventas/nueva', { mode: 'navigate' });
    expect(await r.text()).toBe('red ventas/nueva');
  });

  it('mutación 2: sin red, una ruta de navegación abre con el índice guardado', async () => {
    const t = await instalado();
    t.caer('error');
    const r = await t.pedir('/ventas/nueva', { mode: 'navigate' });
    expect(await r.text()).toBe('indice h-nueva');
  });

  it('mutación 2: con 5xx también abre el índice guardado', async () => {
    const t = await instalado();
    t.caer('503');
    const r = await t.pedir('/inventario', { mode: 'navigate' });
    expect(r.status).toBe(200);
    expect(await r.text()).toBe('indice h-nueva');
  });

  it('D3: si la red tarda más de 5 s, abre el índice guardado', async () => {
    const t = await instalado({ temporizadorInmediato: true });
    t.caer('lento');
    const r = await t.pedir('/caja', { mode: 'navigate' });
    expect(await r.text()).toBe('indice h-nueva');
    expect(t.esperas).toContain(5000);
  });

  it('los archivos de la lista salen primero de la caché, sin ir a la red', async () => {
    const t = await instalado();
    t.caer('error');
    const r = await t.pedir('/chunk-DIFERIDO.js');
    expect(await r.text()).toBe('archivo chunk-DIFERIDO.js');
    expect(t.pedidosALaRed).toEqual([]);
  });

  it('mutación 1: /api nunca se intercepta, aunque haya algo guardado con esa dirección', async () => {
    const t = await instalado();
    t.caches.almacen
      .get('aplicacion-h-nueva')
      .set(`${ORIGEN}/api/cat/conceptos`, respuesta('viejo'));
    for (const ruta of ['/api', '/api/cat/conceptos', '/api/core/sesiones/permisos'])
      expect(await t.pedir(ruta)).toBeUndefined();
    expect(await t.pedir('/api/ven/ventas', { mode: 'navigate' })).toBeUndefined();
  });

  it('mutación 1: nada se guarda en ejecución (ni /api ni otros archivos)', async () => {
    const t = await instalado();
    const antes = [...t.caches.almacen.get('aplicacion-h-nueva').keys()];
    await t.pedir('/api/cat/conceptos');
    const r = await t.pedir('/banderas.json');
    expect(await r.text()).toBe('red banderas.json');
    expect([...t.caches.almacen.get('aplicacion-h-nueva').keys()]).toEqual(antes);
    expect(t.caches.almacen.size).toBe(1);
  });

  it('no intercepta escrituras ni otros orígenes', async () => {
    const t = await instalado();
    for (const method of ['POST', 'PUT', 'PATCH', 'DELETE'])
      expect(await t.pedir('/index.html', { method })).toBeUndefined();
    expect(await t.pedir('https://otro.ejemplo.test/main-AAA.js')).toBeUndefined();
  });
});

describe('Registro en main.ts (IT-615)', () => {
  const fragmento = textoMain.match(
    /\/\/ <registrar-trabajador>[\s\S]*?\n([\s\S]*?)\/\/ <\/registrar-trabajador>/,
  )?.[1];
  const registrarTrabajador = new Function(
    'console',
    `${stripTypeScriptTypes(fragmento ?? '')}\nreturn registrarTrabajador;`,
  )({ warn: () => {} });
  const ventana = (serviceWorker, readyState = 'complete') => ({
    navigator: { serviceWorker },
    document: { readyState },
    addEventListener: vi.fn(),
  });

  it('el arranque se lanza antes del registro y no depende de él', () => {
    expect(fragmento).toBeDefined();
    const arranque = textoMain.indexOf('configuracionDeArranque(appConfig');
    const llamada = textoMain.indexOf('registrarTrabajador(globalThis.window, isDevMode())');
    expect(arranque).toBeGreaterThan(-1);
    expect(llamada).toBeGreaterThan(arranque);
  });

  it('registra sw.js fuera de desarrollo y no en desarrollo', () => {
    const register = vi.fn(() => Promise.resolve());
    registrarTrabajador(ventana({ register }), true);
    expect(register).not.toHaveBeenCalled();
    registrarTrabajador(ventana({ register }), false);
    expect(register).toHaveBeenCalledWith('sw.js', { scope: './' });
  });

  it('espera a que la página cargue para registrar', () => {
    const register = vi.fn(() => Promise.resolve());
    const v = ventana({ register }, 'loading');
    registrarTrabajador(v, false);
    expect(register).not.toHaveBeenCalled();
    expect(v.addEventListener).toHaveBeenCalledWith('load', expect.any(Function), { once: true });
    v.addEventListener.mock.calls[0][1]();
    expect(register).toHaveBeenCalled();
  });

  it('mutación 6: un fallo al registrar no lanza ni deja un rechazo sin atender', async () => {
    const sinAtender = vi.fn();
    process.on('unhandledRejection', sinAtender);
    try {
      expect(() =>
        registrarTrabajador(
          ventana({
            register: () => {
              throw new Error('SecurityError');
            },
          }),
          false,
        ),
      ).not.toThrow();
      expect(() =>
        registrarTrabajador(
          ventana({ register: () => Promise.reject(new Error('sin HTTPS')) }),
          false,
        ),
      ).not.toThrow();
      const rota = { document: { readyState: 'complete' } };
      Object.defineProperty(rota, 'navigator', {
        get: () => {
          throw new Error('sin navegador');
        },
      });
      expect(() => registrarTrabajador(rota, false)).not.toThrow();
      expect(() => registrarTrabajador(undefined, false)).not.toThrow();
      expect(() => registrarTrabajador(ventana(undefined), false)).not.toThrow();
      await new Promise((r) => setTimeout(r, 10));
      expect(sinAtender).not.toHaveBeenCalled();
    } finally {
      process.off('unhandledRejection', sinAtender);
    }
  });
});
