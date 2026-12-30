// IT-1150 (parte B): la función de captura del manual (`navegador/captura-manual.mjs`), el descubrimiento de capítulos y las
// comprobaciones comunes del recorrido `manual`. Corre en Node, sin navegador: la página y el documento son de mentira y
// `lib.mjs` (que lee `/pw/siembra.json` dentro del contenedor) se reemplaza.
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { afterAll, beforeEach, describe, expect, it, vi } from 'vitest';
import { resultados } from './comun.mjs';
import { nuevoTokenDeTerminal } from './entorno-real.mjs';
import {
  PREFIJO_TERMINAL_DEL_RECORRIDO,
  capitulosPedidos,
  comprobar,
  comprobarCapturas,
  descubrirCapitulos,
  entornoDesechable,
  exigirEntornoDesechable,
  preparar,
  problemasDelTexto,
} from './manual.mjs';
import {
  PERFILES,
  RAIZ,
  capturaManual,
  carpetaDeImagenes,
  medidasDePng,
  registro,
  rutaCoincide,
  sinExtension,
} from './navegador/captura-manual.mjs';
import { recorrerCapitulos, siembraDeCapitulo } from './navegador/manual.mjs';

const lib = vi.hoisted(() => ({
  sinDesbordeHorizontal: vi.fn(async () => {}),
  observado: { datos: {} },
}));
vi.mock('./navegador/lib.mjs', () => lib);

const temporal = mkdtempSync(join(tmpdir(), 'manual-prueba-'));
afterAll(() => rmSync(temporal, { recursive: true, force: true }));

/** La cabecera de un PNG de `ancho`×`alto` (lo que lee `medidasDePng`), con algo de relleno. */
function png(ancho, alto) {
  const b = Buffer.alloc(40);
  Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]).copy(b, 0);
  b.writeUInt32BE(13, 8);
  b.write('IHDR', 12, 'ascii');
  b.writeUInt32BE(ancho, 16);
  b.writeUInt32BE(alto, 20);
  return b;
}

/** Documento de mentira: clases del elemento raíz, texto visible y lo que se pide para el estilo sin cursor. */
function documento({
  clases = ['theme-dark'],
  texto = 'Venta de mostrador\nTotal $0.00',
  ocupado = false,
} = {}) {
  const raiz = new Set(clases);
  const estilos = new Map();
  globalThis.document = {
    documentElement: {
      classList: {
        contains: (c) => raiz.has(c),
        add: (c) => raiz.add(c),
        remove: (...cs) => cs.forEach((c) => raiz.delete(c)),
      },
    },
    body: { innerText: texto },
    fonts: { ready: Promise.resolve() },
    querySelector: (sel) => (ocupado && sel === '[aria-busy="true"]' ? {} : null),
    getElementById: (id) => estilos.get(id) ?? null,
    createElement: () => {
      const e = { id: '', textContent: '', remove: () => estilos.delete(e.id) };
      return e;
    },
    head: { appendChild: (e) => estilos.set(e.id, e) },
  };
  return { raiz, estilos };
}

/** Página de mentira a 1280×720 (el tamaño con el que `entrar` de lib.mjs abre la sesión). */
function pagina({ url = 'http://127.0.0.1:5000/venta', imagen } = {}) {
  let viewport = { width: 1280, height: 720 };
  const p = {
    llamadas: [],
    url: () => url,
    viewportSize: () => viewport,
    setViewportSize: async (v) => {
      p.llamadas.push(['setViewportSize', v]);
      viewport = v;
    },
    emulateMedia: async (m) => p.llamadas.push(['emulateMedia', m]),
    evaluate: async (fn, arg) => fn(arg),
    waitForTimeout: async () => {},
    waitForLoadState: async () => {},
    waitForFunction: async (fn) => {
      if (!fn()) throw new Error('Timeout');
    },
    screenshot: async (o) => {
      p.llamadas.push(['screenshot', o]);
      return imagen ?? png(viewport.width, viewport.height);
    },
  };
  return p;
}

beforeEach(() => {
  registro.length = 0;
  resultados.length = 0;
  lib.sinDesbordeHorizontal.mockClear();
});

describe('capturaManual: perfiles', () => {
  it('escritorio es 1366×768 y escritorio-grande 1920×1080; no hay otros', () => {
    expect(PERFILES.escritorio).toEqual({ width: 1366, height: 768 });
    expect(PERFILES['escritorio-grande']).toEqual({ width: 1920, height: 1080 });
    expect(Object.keys(PERFILES)).toEqual(['escritorio', 'escritorio-grande']);
  });

  it('sin perfil usa escritorio: la ventana pasa a 1366×768 y el PNG mide eso', async () => {
    documento();
    const p = pagina();
    const c = await capturaManual(p, {
      ruta: '/venta',
      nombre: '01-venta-vacia',
      carpeta: temporal,
    });
    expect(p.llamadas).toContainEqual(['setViewportSize', { width: 1366, height: 768 }]);
    expect(c).toMatchObject({ perfil: 'escritorio', ancho: 1366, alto: 768 });
  });

  it('escritorio-grande cambia la ventana a 1920×1080', async () => {
    documento();
    const p = pagina();
    const c = await capturaManual(p, {
      perfil: 'escritorio-grande',
      nombre: '02-venta-grande',
      carpeta: temporal,
    });
    expect(p.llamadas).toContainEqual(['setViewportSize', { width: 1920, height: 1080 }]);
    expect(c).toMatchObject({ ancho: 1920, alto: 1080 });
  });

  it('un perfil que no existe se rechaza (móvil y tema oscuro no son de esta función)', async () => {
    documento();
    await expect(
      capturaManual(pagina(), { perfil: 'iphone', nombre: '01-a', carpeta: temporal }),
    ).rejects.toThrow(/perfil «iphone» desconocido/);
  });
});

describe('capturaManual: archivos y estado de la pantalla', () => {
  it('guarda el PNG y junto a él el .txt con el texto visible', async () => {
    documento({ texto: 'Existencias\nAlmacén principal' });
    const c = await capturaManual(pagina({ url: 'http://x/existencias/saldos' }), {
      perfil: 'escritorio',
      ruta: '/existencias/saldos',
      nombre: '01-existencias-lista.png',
      carpeta: temporal,
    });
    expect(c.archivo).toBe(join(temporal, '01-existencias-lista.png'));
    expect(readFileSync(join(temporal, '01-existencias-lista.png')).subarray(0, 4)).toEqual(
      png(1366, 768).subarray(0, 4),
    );
    expect(readFileSync(join(temporal, '01-existencias-lista.txt'), 'utf8')).toBe(
      'Existencias\nAlmacén principal\n',
    );
    expect(c.texto).toBe('Existencias\nAlmacén principal');
    expect(registro.map((x) => x.nombre)).toEqual(['01-existencias-lista']);
  });

  it('solo tema claro: quita el oscuro, pide colorScheme light y sin animaciones ni cursor de texto', async () => {
    const { raiz } = documento({ clases: ['theme-dark'] });
    const p = pagina();
    await capturaManual(p, { nombre: '03-tema', carpeta: temporal });
    expect([...raiz]).toEqual(['theme-light']);
    expect(p.llamadas).toContainEqual([
      'emulateMedia',
      { colorScheme: 'light', reducedMotion: 'reduce' },
    ]);
    expect(p.llamadas.find((l) => l[0] === 'screenshot')[1]).toMatchObject({
      animations: 'disabled',
      caret: 'hide',
    });
  });

  it('oculta el cursor durante la captura y quita el estilo después', async () => {
    const { estilos } = documento();
    const p = pagina();
    let duranteLaCaptura = null;
    const original = p.screenshot;
    p.screenshot = async (o) => {
      duranteLaCaptura = [...estilos.values()].map((e) => e.textContent).join('');
      return original(o);
    };
    await capturaManual(p, { nombre: '04-cursor', carpeta: temporal });
    expect(duranteLaCaptura).toMatch(/cursor: none/);
    expect(duranteLaCaptura).toMatch(/caret-color: transparent/);
    expect(estilos.size).toBe(0);
  });

  it('revisa el desborde con sinDesbordeHorizontal de lib.mjs', async () => {
    documento();
    const p = pagina();
    await capturaManual(p, { nombre: '05-desborde', carpeta: temporal });
    expect(lib.sinDesbordeHorizontal).toHaveBeenCalledWith(p, `manual ${temporal}/05-desborde`);
  });

  it('si la pantalla sigue cargando, falla y no escribe nada', async () => {
    documento({ texto: 'Cargando…' });
    await expect(
      capturaManual(pagina(), { nombre: '06-cargando', carpeta: temporal }),
    ).rejects.toThrow(/siguió cargando/);
    documento({ ocupado: true });
    await expect(
      capturaManual(pagina(), { nombre: '06-ocupado', carpeta: temporal }),
    ).rejects.toThrow(/siguió cargando/);
    expect(registro).toHaveLength(0);
  });

  it('si la página no está en la ruta pedida, falla (la pantalla no se alcanzó con clics)', async () => {
    documento();
    await expect(
      capturaManual(pagina({ url: 'http://x/caja/turno' }), {
        ruta: '/venta',
        nombre: '07-otra',
        carpeta: temporal,
      }),
    ).rejects.toThrow(/está en \/caja\/turno y no en \/venta/);
  });

  it('el nombre sigue NN-<pantalla>-<estado>', async () => {
    documento();
    for (const malo of ['venta-vacia', '1-venta', '01-Venta', '01-venta_vacia', '01-demo/x'])
      await expect(capturaManual(pagina(), { nombre: malo, carpeta: temporal })).rejects.toThrow(
        /NN-<pantalla>-<estado>/,
      );
  });
});

describe('capturaManual: piezas puras', () => {
  it('la carpeta del capítulo va bajo /fotos/manual-usuario/<carpeta>/imagenes; una absoluta se usa tal cual', () => {
    expect(RAIZ).toBe('/fotos/manual-usuario');
    expect(carpetaDeImagenes('existencias')).toBe('/fotos/manual-usuario/existencias/imagenes');
    expect(carpetaDeImagenes('conteos-y-ajustes')).toBe(
      '/fotos/manual-usuario/conteos-y-ajustes/imagenes',
    );
    expect(carpetaDeImagenes('/fotos/humo-manual/')).toBe('/fotos/humo-manual');
    expect(() => carpetaDeImagenes('../fuera')).toThrow(/carpeta/);
    expect(() => carpetaDeImagenes('')).toThrow(/carpeta/);
  });

  it('la ruta se compara sin consulta ni barra final, con :parametros', () => {
    expect(rutaCoincide('/venta', 'http://x/venta')).toBe(true);
    expect(rutaCoincide('/venta', 'http://x/venta/?a=1#b')).toBe(true);
    expect(rutaCoincide('/existencias/conteos/:id', 'http://x/existencias/conteos/0193-ab')).toBe(
      true,
    );
    expect(rutaCoincide('/existencias/conteos/:id', 'http://x/existencias/conteos')).toBe(false);
    expect(rutaCoincide('/venta', 'http://x/ventas/documentos')).toBe(false);
  });

  it('lee el tamaño del PNG de su cabecera; lo que no es PNG da null', () => {
    expect(medidasDePng(png(1366, 768))).toEqual({ ancho: 1366, alto: 768 });
    expect(medidasDePng(Buffer.from('no es png, es texto suficientemente largo'))).toBeNull();
    expect(sinExtension('01-a.png')).toBe('01-a');
  });
});

describe('descubrimiento de capítulos', () => {
  const dir = join(temporal, 'recorrido');
  mkdirSync(join(dir, 'navegador'), { recursive: true });
  for (const f of [
    'manual-caja.mjs',
    'manual-caja.prueba.mjs',
    'manual-inventarios.mjs',
    'manual.mjs',
    'navegador/manual-caja.mjs',
    'navegador/manual-inventarios.mjs',
    'navegador/manual.mjs',
    'navegador/captura-manual.mjs',
  ])
    writeFileSync(join(dir, f), '');

  it('encuentra manual-<m>.mjs con su navegador/manual-<m>.mjs, en orden, sin las pruebas', () => {
    expect(descubrirCapitulos(dir)).toEqual(['caja', 'inventarios']);
  });

  it('un capítulo con una sola mitad es un error que dice cuál falta', () => {
    writeFileSync(join(dir, 'manual-ventas.mjs'), '');
    writeFileSync(join(dir, 'navegador', 'manual-reportes.mjs'), '');
    expect(() => descubrirCapitulos(dir)).toThrow(
      /falta: navegador\/manual-ventas\.mjs, manual-reportes\.mjs/,
    );
    rmSync(join(dir, 'manual-ventas.mjs'));
    rmSync(join(dir, 'navegador', 'manual-reportes.mjs'));
  });

  it('en el repositorio, el de humo está y está completo', () => {
    expect(descubrirCapitulos()).toContain('humo');
  });

  it('--capitulo elige; sin él van todos; un nombre que no existe es error', () => {
    const hay = ['caja', 'inventarios', 'ventas'];
    expect(capitulosPedidos(['manual'], hay)).toEqual(hay);
    expect(capitulosPedidos(['manual', '--capitulo', 'ventas,caja,ventas'], hay)).toEqual([
      'ventas',
      'caja',
    ]);
    expect(() => capitulosPedidos(['manual', '--capitulo', 'caja,taller'], hay)).toThrow(
      /desconocido: taller/,
    );
    expect(() => capitulosPedidos(['manual', '--capitulo'], hay)).toThrow(/pide/);
    expect(() => capitulosPedidos(['--capitulo', '--capturas'], hay)).toThrow(/pide/);
  });
});

/** El entorno que levanta `recorrido.mjs`: API local, terminal de desarrollo y carpeta temporal. */
const DESECHABLE = {
  api: 'http://127.0.0.1:41234/api/v1',
  tokenTerminal: nuevoTokenDeTerminal(),
  carpeta: '/tmp/recorrido-x',
};

describe('la guarda del entorno desechable (antes de sembrarManual)', () => {
  it('acepta el de recorrido.mjs y su prefijo es el de entorno-real.mjs', () => {
    expect(nuevoTokenDeTerminal().startsWith(PREFIJO_TERMINAL_DEL_RECORRIDO)).toBe(true);
    expect(entornoDesechable(DESECHABLE)).toEqual([]);
    expect(() => exigirEntornoDesechable(DESECHABLE)).not.toThrow();
  });

  it('rechaza un central, otra terminal o un estado sin carpeta', () => {
    expect(
      entornoDesechable({ ...DESECHABLE, api: 'https://central.refaccionaria.mx/api/v1' }),
    ).toHaveLength(1);
    expect(entornoDesechable({ ...DESECHABLE, tokenTerminal: 'terminal-sucursal-1' })).toHaveLength(
      1,
    );
    expect(entornoDesechable({ ...DESECHABLE, carpeta: undefined })).toHaveLength(1);
    expect(entornoDesechable(undefined)).toHaveLength(3);
    expect(() => exigirEntornoDesechable({})).toThrow(/^Manual: .*entorno desechable/);
  });

  it.each([
    ['un central', { ...DESECHABLE, api: 'https://central.refaccionaria.mx/api/v1' }],
    ['otra terminal', { ...DESECHABLE, tokenTerminal: 'terminal-sucursal-1' }],
    ['sin carpeta temporal', { ...DESECHABLE, carpeta: undefined }],
  ])('preparar se niega en %s sin sembrar ni cargar capítulos', async (_que, estado) => {
    const sembrar = vi.fn(async () => ({}));
    const cargar = vi.fn(async () => ({}));
    const c = { llamar: vi.fn(), exigir: vi.fn(), iniciarSesion: vi.fn() };
    await expect(
      preparar(c, {}, { estado, argv: ['manual', '--capitulo', 'humo'], sembrar, cargar }),
    ).rejects.toThrow(/entorno desechable/);
    expect(sembrar).not.toHaveBeenCalled();
    expect(cargar).not.toHaveBeenCalled();
    expect(c.llamar).not.toHaveBeenCalled();
    expect(c.exigir).not.toHaveBeenCalled();
    expect(c.iniciarSesion).not.toHaveBeenCalled();
  });
});

describe('preparar del recorrido manual', () => {
  it('siembra con sembrar-manual (llena la s del orquestador) y junta lo de cada capítulo; uno que falla no tumba a los demás', async () => {
    const s = {};
    const estado = { ...DESECHABLE, contrasenaTemporal: 'temporal' };
    const sembrar = vi.fn(async () => ({
      admin: 'token',
      claveAdmin: 'clave',
      cajero: { acceso: 'cajero1' },
      usuarios: { cajero1: { acceso: 'cajero1' } },
      negocio: { sucursal: 'Refaccionaria Sucursal Centro' },
      avisos: [],
    }));
    const capitulos = {
      humo: { preparar: async () => ({ propio: 1 }) },
    };
    const extra = await preparar('cliente', s, {
      estado,
      argv: ['manual', '--capitulo', 'humo'],
      sembrar,
      cargar: async (m) => capitulos[m],
    });
    expect(sembrar).toHaveBeenCalledWith('cliente', { contrasenaTemporal: 'temporal' });
    expect(s).toMatchObject({ claveAdmin: 'clave', cajero: { acceso: 'cajero1' } });
    expect(extra).toMatchObject({
      capitulos: ['humo'],
      porCapitulo: { humo: { propio: 1 } },
      fallidos: {},
      usuarios: { cajero1: { acceso: 'cajero1' } },
    });

    capitulos.humo = {
      preparar: async () => {
        throw new Error('sin turno');
      },
    };
    const mal = await preparar(
      'cliente',
      {},
      {
        estado,
        argv: ['manual', '--capitulo', 'humo'],
        sembrar,
        cargar: async (m) => capitulos[m],
      },
    );
    expect(mal.capitulos).toEqual([]);
    expect(mal.fallidos).toEqual({ humo: 'sin turno' });
  });
});

describe('guion del recorrido manual', () => {
  it('cada capítulo recibe la siembra común más la suya y se le anotan sus capturas; el que falla se anota', async () => {
    documento();
    const vistos = {};
    const capitulos = {
      a: {
        recorrer: async ({ siembra, capitulo, datos }) => {
          vistos.a = siembra;
          datos.visto = capitulo;
          await capturaManual(pagina(), { nombre: '01-uno', carpeta: temporal });
          await capturaManual(pagina(), { nombre: '02-dos', carpeta: temporal });
        },
      },
      b: {
        recorrer: async () => {
          await capturaManual(pagina(), { nombre: '01-tres', carpeta: temporal });
          throw new Error('no se encontró el botón');
        },
      },
    };
    const datos = {};
    await recorrerCapitulos({
      siembra: { api: 'x', capitulos: ['a', 'b'], porCapitulo: { a: { api: 'propia', y: 2 } } },
      cargar: async (m) => capitulos[m],
      datos,
    });
    expect(vistos.a).toEqual({ api: 'propia', capitulos: ['a', 'b'], y: 2 });
    expect(datos.capitulos.a.capturas.map((x) => x.nombre)).toEqual(['01-uno', '02-dos']);
    expect(datos.capitulos.a.capturas[0]).not.toHaveProperty('archivo');
    expect(datos.capitulos.a).toMatchObject({ error: null, datos: { visto: 'a' } });
    expect(datos.capitulos.b.capturas.map((x) => x.nombre)).toEqual(['01-tres']);
    expect(datos.capitulos.b.error).toBe('no se encontró el botón');
    expect(siembraDeCapitulo({ a: 1, porCapitulo: {} }, 'z')).toEqual({ a: 1 });
  });
});

describe('comprobaciones comunes', () => {
  const buena = {
    carpeta: 'caja',
    nombre: '01-abrir-turno',
    perfil: 'escritorio',
    ancho: 1366,
    alto: 768,
    bytes: 900,
    texto: 'Abrir turno\nCaja uno',
  };
  const fallas = () => resultados.filter((r) => !r.ok).map((r) => r.nombre);

  it('una captura correcta pasa todo', () => {
    comprobarCapturas('caja', [buena]);
    expect(fallas()).toEqual([]);
  });

  it('falla si no hay capturas, si el tamaño no es el del perfil, sin texto, con palabra prohibida o con correo', () => {
    comprobarCapturas('vacio', []);
    comprobarCapturas('caja', [
      { ...buena, nombre: '02-chica', ancho: 1280, alto: 720 },
      { ...buena, nombre: '03-sin-texto', texto: '  ' },
      { ...buena, nombre: '04-prohibida', texto: 'Sucursal de Demostración' },
      { ...buena, nombre: '05-correo', texto: 'Correo: alguien@dominio.mx' },
      { ...buena, nombre: '05-correo', texto: 'repetida' },
    ]);
    expect(fallas()).toEqual([
      'Manual vacio: tomó capturas',
      'Manual caja: ninguna captura repetida',
      'Manual caja · caja/02-chica: mide 1366×768 (escritorio)',
      'Manual caja · caja/03-sin-texto: trae su texto visible',
      'Manual caja · caja/04-prohibida: sin palabras prohibidas en pantalla',
      'Manual caja · caja/05-correo: sin correos en pantalla',
    ]);
    expect(problemasDelTexto('modo PRUEBAS y ejemplos')).toEqual({
      prohibidas: ['ejemplo', 'modo pruebas'],
      correo: null,
    });
  });

  it('comprobar cuenta los avisos de la siembra, el capítulo fallido y llama al comprobar del capítulo con sus datos', async () => {
    const propio = vi.fn();
    const v = {
      consola: [],
      http5xx: [],
      respuestas404: [],
      desbordes: [],
      tapados: [],
      datos: {
        capitulos: {
          caja: { error: null, capturas: [buena], datos: { turno: 'abierto' } },
        },
      },
    };
    await comprobar({
      c: 'c',
      s: 's',
      v,
      extra: {
        capitulos: ['caja'],
        fallidos: { ventas: 'sin productos' },
        porCapitulo: { caja: { cajaId: 1 } },
        avisosDeSiembra: ['cotización: 422'],
      },
      estado: 'e',
      cargar: async () => ({ comprobar: propio }),
    });
    expect(fallas()).toEqual([
      'Manual: avisos de la siembra',
      'Manual ventas: la preparación del capítulo llegó al final',
    ]);
    expect(propio).toHaveBeenCalledWith(
      expect.objectContaining({
        extra: { cajaId: 1 },
        capitulo: 'caja',
        v: expect.objectContaining({ datos: { turno: 'abierto', capturas: [buena] } }),
      }),
    );
  });
});
